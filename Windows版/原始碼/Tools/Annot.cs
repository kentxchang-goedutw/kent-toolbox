using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace ToolBox.Tools;

public enum AK { Text, Image, Stamp, Rect, Ellipse, Line, Arrow, Pen, Highlight, Black, White }

/// <summary>放在頁面上的物件。座標是看到的畫面，左上角原點，單位 pt。</summary>
public class Annot
{
    public int Page; public AK Kind; public double X, Y, W, H;
    public string Text = "", Font = Fonts.Sans, Color = "#D64550"; public double Size = 16, Stroke = 2; public bool Bold;
    public byte[]? Image; public List<(double X, double Y)> Points = new();
    public Annot Clone() => (Annot)MemberwiseClone();
    public const double Asc = 0.88, Gap = 1.35;
    public string[] Lines => Text.Replace("\r", "").Split('\n');

    public void Draw(XGraphics g, double w, double h)
    {
        switch (Kind)
        {
            case AK.Text: { double y = Y + Size * Asc; foreach (var l in Lines) { Txt.Draw(g, l, Font, Size, Pdf.Brush(Color), X, y, 0, Bold); y += Size * Gap; } break; }
            case AK.Image: if (Image != null) { using var img = Pdf.Image(Image); g.DrawImage(img, X, Y, W, H); } break;
            case AK.Stamp:
                {
                    double t = Math.Max(1, Math.Min(W, H) * 0.05), r = Math.Min(W, H) * 0.25; var b = Pdf.Brush(Color);
                    g.DrawRoundedRectangle(new XPen(Pdf.Color(Color), t), X + t / 2, Y + t / 2, W - t, H - t, r, r);
                    double pad = t * 2.6; Txt.Box(g, Text, Font, H * 0.62, b, new XRect(X + pad, Y + pad * 0.6, W - pad * 2, H - pad * 1.2), 1, 1, true); break;
                }
            case AK.Rect: g.DrawRectangle(Pdf.Pen(Color, Stroke), X, Y, W, H); break;
            case AK.Ellipse: g.DrawEllipse(Pdf.Pen(Color, Stroke), X, Y, W, H); break;
            case AK.Highlight: g.DrawRectangle(Pdf.Brush(Color, 0.38), X, Y, W, H); break;
            case AK.Black: g.DrawRectangle(XBrushes.Black, X, Y, W, H); break;
            case AK.White: g.DrawRectangle(XBrushes.White, X, Y, W, H); break;
            case AK.Line or AK.Arrow:
                {
                    // Points[0] 起點、Points[1] 終點
                    if (Points.Count < 2) break; var (x1, y1) = Points[0]; var (x2, y2) = Points[1]; var p = Pdf.Pen(Color, Stroke); p.LineCap = XLineCap.Round; g.DrawLine(p, x1, y1, x2, y2);
                    if (Kind == AK.Arrow)
                    {
                        double a = Math.Atan2(y2 - y1, x2 - x1), L = Math.Max(9, Stroke * 4.5);
                        foreach (var s in new[] { -0.5, 0.5 }) g.DrawLine(p, x2, y2, x2 - L * Math.Cos(a + s), y2 - L * Math.Sin(a + s));
                    }
                    break;
                }
            case AK.Pen: if (Points.Count > 1) { var p = Pdf.Pen(Color, Stroke); p.LineCap = XLineCap.Round; p.LineJoin = XLineJoin.Round; g.DrawLines(p, Points.Select(q => new XPoint(q.X, q.Y)).ToArray()); } break;
        }
    }
}

public static class Raster
{
    /// <summary>
    /// 把指定頁面變成圖片並畫上遮蔽，底下的文字和圖片會真的消失；其他頁面保持原樣。
    /// 結果放進全新的文件，不會帶到原檔的書籤、附件或隱藏資料。
    /// </summary>
    public static byte[] Replace(byte[] data, Func<int, bool> hit, Func<int, SKBitmap, SKBitmap>? filter, Action<int, XGraphics, double, double>? draw, Action<double> step, int dpi = 200)
    {
        using var view = new PdfView(data); using var src = Pdf.Open(data, PdfDocumentOpenMode.Import); using var d = Pdf.New();
        for (int i = 0; i < src.PageCount; i++)
        {
            step((double)i / src.PageCount);
            if (!hit(i)) { d.AddPage(src.Pages[i]); continue; }
            var (w, h) = view.Size(i); var bmp = view.Render(i, dpi);
            if (filter != null) { var f = filter(i, bmp); if (f != bmp) { bmp.Dispose(); bmp = f; } }
            // 先在圖片上塗掉，再放進 PDF
            if (draw != null) { var f = Burn(bmp, i, w, h, draw); if (f != bmp) { bmp.Dispose(); bmp = f; } }
            using (bmp)
            {
                var page = Pdf.AddPage(d, w, h); using var g = XGraphics.FromPdfPage(page); using var img = Pdf.Image(Best(bmp)); g.DrawImage(img, 0, 0, w, h);
            }
        }
        Pdf.PruneXObjects(d);
        return Pdf.Bytes(d);
    }

    static SKBitmap Burn(SKBitmap b, int page, double w, double h, Action<int, XGraphics, double, double> draw)
    {
        // 用同一套繪圖程式畫在透明頁面，再疊到圖片上
        using var d = Pdf.New(); var p = Pdf.AddPage(d, w, h);
        using (var g = XGraphics.FromPdfPage(p)) { using var img = Pdf.Image(Img.Encode(b, ".png")); g.DrawImage(img, 0, 0, w, h); draw(page, g, w, h); }
        using var v = new PdfView(Pdf.Bytes(d)); var r = v.Render(0, b.Width / w * 72); b.Dispose(); return r;
    }

    /// <summary>文字稿用 PNG 比較清楚也比較小，照片用 JPEG。</summary>
    public static byte[] Best(SKBitmap b, int q = 85)
    {
        var jpg = Img.Encode(b, ".jpg", q);
        if (jpg.Length < 150_000) return jpg;
        var png = Img.Encode(b, ".png"); return png.Length < jpg.Length ? png : jpg;
    }

    public static byte[] All(byte[] data, Func<SKBitmap, SKBitmap>? filter, Action<double> step, int dpi, int quality)
    {
        using var v = new PdfView(data); using var d = Pdf.New();
        for (int i = 0; i < v.PageCount; i++)
        {
            step((double)i / v.PageCount); var (w, h) = v.Size(i); var b = v.Render(i, dpi);
            if (filter != null) { var f = filter(b); b.Dispose(); b = f; }
            using (b) { using var g = XGraphics.FromPdfPage(Pdf.AddPage(d, w, h)); using var img = Pdf.Image(quality >= 80 ? Best(b, quality) : Img.Encode(b, ".jpg", quality)); g.DrawImage(img, 0, 0, w, h); }
        }
        return Pdf.Bytes(d);
    }
}

public abstract class AnnotTool : Tool
{
    public List<Annot> Items = new();
    protected AnnotTool() { EditorKind = "annot"; MaxFiles = 1; }
}

public class SignTool : AnnotTool
{
    public SignTool()
    {
        Id = "sign"; Name = "簽名、蓋章、填寫"; Cat = Cat.行政; Icon = "stamper"; Desc = "手寫簽名、印章、打字填表、畫重點"; Keys = "簽名 蓋章 印章 填表 文字 標註 螢光筆 批改 箭頭 評語";
        Tip = "先選上方的工具，再到頁面上點一下或拖曳。";
        Add(new Note("簽名和印章會記住，下次可以直接使用。這是圖片簽名，不是有憑證的電子簽章。"));
    }
    public override string? NotReady(List<InputFile> f) => Items.Count == 0 ? "請到「編輯」加上文字、簽名或印章" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; using var d = Pdf.Open(f.Data);
        foreach (var grp in Items.GroupBy(a => a.Page)) if (grp.Key < d.PageCount) Pdf.Stamp(d, d.Pages[grp.Key], (g, w, h) => { foreach (var a in grp) a.Draw(g, w, h); });
        job.Write($"{f.Name}_已簽章.pdf", Pdf.Bytes(d));
    }
}

public class RedactTool : AnnotTool
{
    readonly Text words; readonly Check id, phone, mail, birth, half; public readonly List<(string, int)> Found = new();
    public RedactTool()
    {
        Id = "redact"; Name = "個資遮蔽"; Cat = Cat.行政; Icon = "eye-off"; Desc = "自動找出身分證、電話、姓名並永久塗黑"; Keys = "個資 塗黑 遮蔽 身分證 電話 姓名 個人資料 馬賽克";
        Tip = "遮住的頁面會轉成圖片，底下的文字無法再被複製或還原。";
        id = Add(new Check("自動找身分證、居留證號", true)); phone = Add(new Check("自動找電話、手機", true)); mail = Add(new Check("自動找 Email", true)); birth = Add(new Check("自動找日期（生日）"));
        words = Add(new Text("要遮的姓名或文字（一行一個）", "", 4) { NoSave = true, Placeholder = "王小明\n信義路五段" });
        half = Add(new Check("姓名只遮中間字（王○明）") { When = () => words.Rows.Length > 0 });
        Add(new Note("掃描的文件沒有文字可以自動搜尋，請在「編輯」用滑鼠框選。輸出前請逐頁檢查。"));
    }
    public override void Run(Job job)
    {
        var f = job.Files[0]; var boxes = Items.ToList(); int auto = 0, noText = 0;
        var pats = new List<string>();
        if (id.V) pats.Add(@"(?<![A-Za-z0-9])[A-Za-z][ ]?[1289ABCDabcd][ ]?\d(?:[ ]?\d){7}(?!\d)");
        if (phone.V) { pats.Add(@"(?<!\d)09\d{2}[- ]?\d{3}[- ]?\d{3}(?!\d)"); pats.Add(@"(?<!\d)[(（]?0\d{1,3}[)）]?[- ]?\d{3,4}[- ]?\d{3,4}(?:\s?(?:#|轉|分機)\s?\d{1,5})?(?!\d)"); }
        if (mail.V) pats.Add(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}");
        if (birth.V) { pats.Add(@"(?<!\d)(?:民國\s?)?\d{2,4}\s?年\s?\d{1,2}\s?月\s?\d{1,2}\s?日"); pats.Add(@"(?<!\d)\d{2,4}[/.\-]\d{1,2}[/.\-]\d{1,2}(?!\d)"); }
        using (var v = new PdfView(f.Data))
            for (int p = 0; p < v.PageCount; p++)
            {
                job.Step(p, v.PageCount * 2, "尋找個資");
                var gl = v.Glyphs(p); if (gl.Count(c => !char.IsWhiteSpace(c.C)) < 5) { noText++; continue; }
                foreach (var pat in pats) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(new string(gl.Select(c => c.C).ToArray()), pat)) { Box(p, gl.GetRange(m.Index, m.Length)); auto++; }
                // 比對文字時忽略空白和換行
                var idx = Enumerable.Range(0, gl.Count).Where(i => !char.IsWhiteSpace(gl[i].C)).ToList(); var flat = new string(idx.Select(i => gl[i].C).ToArray());
                foreach (var word in words.Rows.Select(r => string.Concat(r.Where(c => !char.IsWhiteSpace(c)))))
                    for (int at = flat.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = flat.IndexOf(word, at + word.Length, StringComparison.OrdinalIgnoreCase))
                    {
                        int a = 0, n = word.Length; if (half.V && n is >= 2 and <= 4) { a = 1; n = Math.Max(1, n - 2); }
                        Box(p, Enumerable.Range(at + a, n).Select(i => gl[idx[i]]).ToList()); auto++;
                    }
            }
        void Box(int p, List<Glyph> g)
        {
            // 跨行時每一行各畫一塊
            var row = new List<Glyph>();
            foreach (var c in g.Append(new Glyph('\n', 0, 0, 0, 0)))
            {
                // 橫排看高度有沒有重疊，直排（或轉向的頁面）看左右有沒有重疊
                bool Near(Glyph q) => c.Y0 < q.Y1 && c.Y1 > q.Y0 || c.X0 < q.X1 && c.X1 > q.X0 && Math.Min(Math.Abs(c.Y0 - q.Y1), Math.Abs(q.Y0 - c.Y1)) < 6;
                bool brk = c.C == '\n' || row.Count > 0 && !char.IsWhiteSpace(c.C) && c.X1 > c.X0 && !row.Any(Near);
                if (brk && row.Count > 0)
                {
                    double x0 = row.Min(q => q.X0), x1 = row.Max(q => q.X1), y0 = row.Min(q => q.Y0), y1 = row.Max(q => q.Y1), pad = Math.Max(1.5, (y1 - y0) * 0.18);
                    boxes.Add(new Annot { Page = p, Kind = AK.Black, X = x0 - 1, Y = y0 - pad, W = x1 - x0 + 2, H = y1 - y0 + pad * 2 }); row.Clear();
                }
                if (c.C != '\n' && !char.IsWhiteSpace(c.C) && c.X1 > c.X0) row.Add(c);
            }
        }
        if (boxes.Count == 0) throw new UserError((noText > 0 ? "這份文件是掃描圖片，沒有文字可以自動搜尋。\n" : "沒有自動找到個資。\n") + "請到「編輯」用滑鼠框選要遮住的地方。");
        var by = boxes.GroupBy(b => b.Page).ToDictionary(g => g.Key, g => g.ToList());
        job.Write($"{f.Name}_已遮蔽.pdf", Raster.Replace(f.Data, by.ContainsKey, null, (i, g, w, h) => by[i].ForEach(b => b.Draw(g, w, h)), p => job.Step(0.5 + p / 2, 1, "永久塗黑")));
        job.Notes.Add($"自動找到 {auto} 處，手動框選 {Items.Count} 處，共遮蔽 {by.Count} 頁");
        if (noText > 0) job.Notes.Add($"⚠ 有 {noText} 頁沒有文字層（可能是掃描頁），請自行檢查");
    }
}

public class CoverTool : AnnotTool
{
    readonly Check red, blue, teacher; readonly Num tol;
    public CoverTool()
    {
        Id = "cover"; Name = "遮答案做學生版"; Cat = Cat.教學; Icon = "eraser"; Desc = "紅字答案自動消失，或用白框蓋住"; Keys = "答案 學生版 教師版 考卷 紅字 遮住 空白卷 解答";
        Tip = "被遮住的答案會真的移除，學生無法複製出來。";
        red = Add(new Check("自動清除紅色的字", true)); blue = Add(new Check("自動清除藍色的字"));
        tol = Add(new Num("顏色範圍", 50, 10, 90, 10, "%") { Hint = "清不乾淨就調高，清太多就調低", When = () => red.V || blue.V });
        teacher = Add(new Check("同時輸出教師版（保留答案）", true));
    }
    public override string? NotReady(List<InputFile> f) => !red.V && !blue.V && Items.Count == 0 ? "請勾選自動清除，或到「編輯」框選要遮住的答案" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; bool auto = red.V || blue.V; var by = Items.GroupBy(b => b.Page).ToDictionary(g => g.Key, g => g.ToList()); int pages = 0;
        // 先找出真的有顏色答案的頁面，沒有的頁面保持原樣
        var hit = new HashSet<int>(by.Keys);
        if (auto) using (var v = new PdfView(f.Data)) for (int i = 0; i < v.PageCount; i++) { job.Step(i, v.PageCount * 3, "尋找答案"); using var b = v.Render(i, 60); if (Clean(b, true) > 2) hit.Add(i); }
        if (hit.Count == 0) throw new UserError("沒有找到紅色或藍色的答案。\n請到「編輯」用白框蓋住答案。"); pages = hit.Count;
        job.Write($"{f.Name}_學生版.pdf", Raster.Replace(f.Data, hit.Contains, auto ? (_, b) => { Clean(b, false); return b; } : null, by.Count == 0 ? null : (i, g, w, h) => { if (by.TryGetValue(i, out var l)) l.ForEach(a => a.Draw(g, w, h)); }, p => job.Step(0.33 + p * 0.67, 1, "製作學生版"), 220));
        if (teacher.V) { using var d = Pdf.Open(f.Data); Pdf.Stamp(d, d.Pages[0], (g, w, h) => Txt.Draw(g, "【教師版】", Fonts.Sans, 11, Pdf.Brush("#D64550"), w - 24, 24, 2, true)); job.Write($"{f.Name}_教師版.pdf", Pdf.Bytes(d)); }
        job.Notes.Add($"處理了 {pages} 頁");
    }
    int Clean(SKBitmap b, bool countOnly)
    {
        var px = b.Pixels; int n = 0; double min = 0.62 - tol.V / 100 * 0.6; var mark = countOnly ? null : new bool[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            var c = px[i]; int max = Math.Max(c.Red, Math.Max(c.Green, c.Blue)), lo = Math.Min(c.Red, Math.Min(c.Green, c.Blue)); if (max < 60 || max - lo < 18) continue;
            double sat = (max - lo) / (double)max; if (sat < min) continue;
            c.ToHsv(out float hue, out _, out _);
            if (red.V && (hue < 22 || hue > 330) || blue.V && hue is > 195 and < 260) { n++; if (mark != null) mark[i] = true; }
        }
        if (mark == null || n == 0) return n;
        // 連同邊緣的淡色一起清掉
        int w = b.Width, h = b.Height;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                if (mark[y * w + x])
                    for (int j = Math.Max(0, y - 2); j <= Math.Min(h - 1, y + 2); j++) for (int i = Math.Max(0, x - 2); i <= Math.Min(w - 1, x + 2); i++)
                        { var c = px[j * w + i]; int mx = Math.Max(c.Red, Math.Max(c.Green, c.Blue)), mn = Math.Min(c.Red, Math.Min(c.Green, c.Blue)); if (mark[j * w + i] || mx - mn > 3 || mn > 225) px[j * w + i] = SKColors.White; }
        b.Pixels = px; return n;
    }
}
