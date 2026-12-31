using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace ToolBox.Tools;

/// <summary>合併成冊：封面、目錄、附件編號、連續頁碼。</summary>
public class BinderTool : Tool
{
    readonly Check cover, toc, label, number, odd, marks, same; readonly Text title, sub; readonly Choice labelStyle;
    public BinderTool()
    {
        Id = "merge"; Name = "合併成冊"; Cat = Cat.行政; Icon = "folder-multiple"; Input = In.PdfList; Desc = "多份檔案合成一本，自動加封面、目錄、附件編號"; Keys = "合併 附件 會議資料 計畫 目錄 封面 裝訂 書籤 頁碼";
        Tip = "可以直接混放 PDF 和圖片。用上下箭頭調整順序。";
        cover = Add(new Check("加上封面")); title = Add(new Text("封面標題", "") { Placeholder = "例如：校務會議資料", When = () => cover.V, NoSave = true });
        sub = Add(new Text("封面下方文字", Units.RocDate(DateTime.Now), 3) { When = () => cover.V, NoSave = true });
        toc = Add(new Check("加上目錄頁")); label = Add(new Check("每份檔案右上角標「附件」編號"));
        labelStyle = Add(new Choice("編號樣式", "附件一", "附件1", "檔名") { When = () => label.V });
        number = Add(new Check("加上連續頁碼")); odd = Add(new Check("每份從單數頁開始（雙面列印）")); same = Add(new Check("全部統一成 A4"));
        marks = Add(new Check("用檔名建立書籤", true));
    }
    public override void Run(Job job)
    {
        using var d = Pdf.New(); var marksList = new List<BookmarkInfo>(); var entries = new List<(string Name, int Page)>(); int k = 0;
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count + 1, f.Name);
            var data = f.Data;
            if (same.V) { var r = new ResizeTool(); data = r.Convert(data, "A4", true, 0); }
            using var src = Pdf.Open(data, PdfDocumentOpenMode.Import); var pages = Ranges.Parse(f.Range, src.PageCount);
            if (odd.V && d.PageCount % 2 == 1) { var (bw, bh) = Pdf.Size(d.Pages[d.PageCount - 1]); Pdf.AddPage(d, bw, bh); }
            int start = d.PageCount; entries.Add((f.Name, start + 1));
            foreach (var p in pages) d.AddPage(src.Pages[p - 1]);
            if (label.V)
            {
                int no = entries.Count; var s = labelStyle.V == "檔名" ? f.Name : labelStyle.V == "附件1" ? $"附件{no}" : $"附件{Units.CnNum(no)}";
                Pdf.Stamp(d, d.Pages[start], (g, w, h) => { double tw = Txt.Width(g, s, Fonts.Sans, 12, true); var r = new XRect(w - tw - 40, 16, tw + 16, 22); g.DrawRectangle(Pdf.Pen("#333333", 0.8), XBrushes.White, r); Txt.Draw(g, s, Fonts.Sans, 12, XBrushes.Black, r.X + 8, r.Y + 15.5, 0, true); });
            }
            marksList.Add(new(f.Name, start + 1, 0));
            using var v = new PdfView(f.Data);
            foreach (var b in v.Bookmarks()) { int at = pages.IndexOf(b.Page); if (at >= 0) marksList.Add(new(b.Title, start + at + 1, b.Level + 1)); }
        }
        int body = d.PageCount;
        if (number.V) for (int i = 0; i < body; i++) { int n = i + 1; Pdf.Stamp(d, d.Pages[i], (g, w, h) => Txt.Draw(g, $"－ {n} －", Fonts.Sans, 10, Pdf.Brush("#333333"), w / 2, h - 20, 1)); }
        int front = 0; var (W, H) = Paper.Pt("A4");
        void Front(Action<XGraphics> draw) { var p = Pdf.AddPage(d, W, H); using (var g = XGraphics.FromPdfPage(p)) draw(g); d.Pages.MovePage(d.PageCount - 1, front++); }
        if (cover.V)
        {
            Front(g =>
            {
                Txt.Box(g, title.V.Trim() == "" ? "資料冊" : title.V, Fonts.Sans, 36, XBrushes.Black, new XRect(60, H * 0.22, W - 120, H * 0.28), 1, 1, true);
                Txt.Box(g, sub.V, Fonts.Sans, 17, Pdf.Brush("#333333"), new XRect(60, H * 0.68, W - 120, H * 0.18), 1, 1, false, 1.6);
            });
            if (odd.V) Front(_ => { });
        }
        if (toc.V)
        {
            const int per = 26; int n = entries.Count, sheets = (n + per - 1) / per;
            for (int s = 0; s < sheets; s++)
            {
                int ss = s;
                Front(g =>
                {
                    Txt.Draw(g, "目　錄", Fonts.Sans, 24, XBrushes.Black, W / 2, 84, 1, true); double y = 130;
                    for (int i = ss * per; i < Math.Min(n, (ss + 1) * per); i++, y += 25)
                    {
                        var pre = label.V && labelStyle.V != "檔名" ? (labelStyle.V == "附件1" ? $"附件{i + 1}　" : $"附件{Units.CnNum(i + 1)}　") : $"{i + 1}. ";
                        var pn = entries[i].Page.ToString(); double max = W - 160 - 40; var t = pre + entries[i].Name; while (Txt.Width(g, t, Fonts.Sans, 13) > max) t = t[..^2] + "…";
                        double tw = Txt.Draw(g, t, Fonts.Sans, 13, XBrushes.Black, 70, y); double pw = Txt.Draw(g, pn, Fonts.Sans, 13, XBrushes.Black, W - 70, y, 2);
                        var pen = Pdf.Pen("#8A8F98", 0.8); pen.DashStyle = XDashStyle.Dot; g.DrawLine(pen, 70 + tw + 6, y - 3, W - 70 - pw - 6, y - 3);
                    }
                });
            }
            if (odd.V && front % 2 == 1) Front(_ => { });
        }
        if (marks.V) Pdf.SetBookmarks(d, marksList.Select(b => b with { Page = b.Page + front }));
        Pdf.Dedupe(d); int pagesOut = d.PageCount;
        job.Write((cover.V && title.V.Trim() != "" ? title.V : job.Files.Count == 1 ? job.Files[0].Name + "_成冊" : "合併檔案") + ".pdf", Pdf.Bytes(d));
        job.Notes.Add($"{job.Files.Count} 份檔案，共 {pagesOut} 頁");
        if (toc.V && !number.V) job.Notes.Add("目錄頁碼從正文第 1 頁算起，建議同時勾選連續頁碼");
    }
}

public class WatermarkTool : EachTool
{
    readonly Choice kind, font, layout, seal; readonly Text text; readonly FileOpt image; readonly ColorOpt color; readonly Num size, op, rot, scale, sealSize; readonly Pos pos; readonly Check behind; readonly Text pages;
    public WatermarkTool()
    {
        Id = "watermark"; Name = "浮水印與騎縫章"; Cat = Cat.行政; Icon = "water"; Suffix = "浮水印"; Desc = "「僅供報名使用」、校徽、騎縫章"; Keys = "浮水印 騎縫章 校徽 機密 影本 僅供 logo";
        kind = Add(new Choice("種類", "文字", "圖片", "騎縫章"));
        text = Add(new Text("文字", "僅供報名使用") { When = () => kind.V == "文字" || kind.V == "騎縫章" && seal.V == "用文字產生", Presets = new[] { ("僅供使用", "僅供報名使用"), ("影本", "與正本相符"), ("機密", "機密文件 請勿外流"), ("草稿", "草稿"), ("樣張", "樣張") } });
        seal = Add(new Choice("印章來源", "用文字產生", "圖片") { When = () => kind.V == "騎縫章" });
        image = Add(new FileOpt("選擇圖片（建議透明背景 PNG）") { When = () => kind.V == "圖片" || kind.V == "騎縫章" && seal.V == "圖片" });
        layout = Add(new Choice("排列", "整頁斜排", "單一位置") { When = () => kind.V != "騎縫章" }); pos = Add(new Pos("位置", 4) { When = () => kind.V != "騎縫章" && layout.V == "單一位置" });
        font = Add(new Choice("字體", Fonts.Names) { When = () => kind.V == "文字" }); size = Add(new Num("字的大小", 40, 8, 160, 2, "pt") { When = () => kind.V == "文字" });
        scale = Add(new Num("圖片寬度", 30, 5, 100, 5, "%") { When = () => kind.V == "圖片" }); sealSize = Add(new Num("印章大小", 45, 15, 120, 5, "mm") { When = () => kind.V == "騎縫章" });
        color = Add(new ColorOpt("顏色", "#D64550") { When = () => kind.V == "文字" || kind.V == "騎縫章" && seal.V == "用文字產生" });
        op = Add(new Num("濃淡", 22, 5, 100, 1, "%") { When = () => kind.V != "騎縫章" }); rot = Add(new Num("傾斜", 35, -90, 90, 5, "°") { When = () => kind.V != "騎縫章" });
        behind = Add(new Check("放在內容後面") { When = () => kind.V != "騎縫章", Hint = "掃描檔請不要勾選，會被整頁圖片蓋住" });
        pages = Add(new Text("套用頁面", "") { Placeholder = "空白＝全部", NoSave = true });
    }
    public override string? NotReady(List<InputFile> f) => image.When!() && image.V == null ? "請先選擇圖片" : kind.V == "文字" && text.V.Trim() == "" ? "請輸入浮水印文字" : null;
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        using var d = Pdf.Open(f.Data); var hit = Ranges.Parse(pages.V, d.PageCount, true);
        SKBitmap? pic = image.When!() ? Img.Load(image.V!)[0] : null;
        using var small = pic == null ? null : Img.Fit(pic, 1400); pic?.Dispose();
        if (kind.V == "騎縫章") { Seam(d, hit, small); return Pdf.Bytes(d); }
        var cache = new Dictionary<string, PdfDictionary>(); double o = op.V / 100; int n = 0;
        byte[]? png = small == null ? null : Fade(small, o);
        foreach (int p in hit)
        {
            step((double)n++ / hit.Count); var page = d.Pages[p - 1]; var (w, h) = Pdf.Size(page); var key = $"{w:F0}x{h:F0}";
            // 同尺寸的頁面共用一份浮水印，檔案不會變大
            if (!cache.TryGetValue(key, out var form)) cache[key] = form = Pdf.Drawing(d, w, h, (g, _, _) => Mark(g, w, h, png, small, o));
            Pdf.StampForm(page, form, behind.V);
        }
        return Pdf.Bytes(d);
    }
    static byte[] Fade(SKBitmap b, double o)
    {
        using var r = new SKBitmap(new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(r)) { c.Clear(SKColors.Transparent); using var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)(o * 255)) }; c.DrawBitmap(b, 0, 0, p); }
        return Img.Encode(r, ".png");
    }
    void Mark(XGraphics g, double w, double h, byte[]? png, SKBitmap? bmp, double o)
    {
        using var img = png == null ? null : Pdf.Image(png); double tw, th;
        if (img != null) { tw = w * scale.V / 100; th = tw * bmp!.Height / bmp.Width; } else { tw = Txt.Width(g, text.V, font.V, size.V, true); th = size.V; }
        void At(double x, double y)
        {
            var s = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(-rot.V);
            if (img != null) g.DrawImage(img, -tw / 2, -th / 2, tw, th); else Txt.Draw(g, text.V, font.V, size.V, Pdf.Brush(color.V, o), 0, th * 0.36, 1, true);
            g.Restore(s);
        }
        if (layout.V == "單一位置")
        {
            double a = rot.V * Math.PI / 180, bw = Math.Abs(tw * Math.Cos(a)) + Math.Abs(th * Math.Sin(a)), bh = Math.Abs(tw * Math.Sin(a)) + Math.Abs(th * Math.Cos(a)), m = 26;
            double px(int c) => c == 0 ? m + bw / 2 : c == 1 ? w / 2 : w - m - bw / 2; double py(int r) => r == 0 ? m + bh / 2 : r == 1 ? h / 2 : h - m - bh / 2;
            At(px(pos.V % 3), py(pos.V / 3)); return;
        }
        // 沿著傾斜方向排成一列一列，字太長也不會互相重疊
        var st = g.Save(); g.TranslateTransform(w / 2, h / 2); g.RotateTransform(-rot.V); double R = Math.Sqrt(w * w + h * h) / 2, dx = tw + Math.Max(50, th), dy = th + Math.Max(70, th * 1.6);
        for (double y = 0; y <= R + th; y = y <= 0 ? -y + dy : -y)
        {
            int ri = (int)Math.Round(y / dy);
            for (double x = -Math.Ceiling(R / dx) * dx + (Math.Abs(ri) % 2 == 1 ? dx / 2 : 0); x <= R + tw; x += dx)
                if (img != null) g.DrawImage(img, x - tw / 2, y - th / 2, tw, th); else Txt.Draw(g, text.V, font.V, size.V, Pdf.Brush(color.V, o), x, y + th * 0.36, 1, true);
        }
        g.Restore(st);
    }
    void Seam(PdfDocument d, List<int> hit, SKBitmap? pic)
    {
        if (hit.Count < 2) throw new UserError("騎縫章至少需要兩頁。");
        // 每枚印章最多跨 6 頁，頁數多時重複蓋，才不會切得太細
        double S = Paper.Mm(sealSize.V); const int span = 6; var groups = hit.Chunk(span).Select(c => c.ToList()).ToList();
        if (groups.Count > 1 && groups[^1].Count == 1) { groups[^1].Insert(0, groups[^2][^1]); groups[^2].RemoveAt(groups[^2].Count - 1); }
        byte[]? png = pic == null ? null : Img.Encode(pic, ".png"); double ratio = pic == null ? 1 : (double)pic.Width / pic.Height, sw = S * Math.Min(1, ratio), sh = S * Math.Min(1, 1 / ratio);
        foreach (var grp in groups)
            for (int i = 0; i < grp.Count; i++)
            {
                int k = i; double part = sw / grp.Count;
                Pdf.Stamp(d, d.Pages[grp[i] - 1], (g, w, h) =>
                {
                    var s = g.Save(); g.IntersectClip(new XRect(w - part, 0, part, h)); double x = w - part - k * part, y = (h - sh) / 2;
                    if (png != null) { using var img = Pdf.Image(png); g.DrawImage(img, x, y, sw, sh); }
                    else
                    {
                        double t = S * 0.045; g.DrawRectangle(Pdf.Pen(color.V, t, 0.85), x + t / 2, y + t / 2, S - t, S - t); var el = text.V.Where(c => !char.IsWhiteSpace(c)).ToArray(); if (el.Length == 0) el = "騎縫".ToCharArray();
                        int c = (int)Math.Ceiling(Math.Sqrt(el.Length)), r = (el.Length + c - 1) / c; double cw = (S - t * 4) / c, ch = (S - t * 4) / r;
                        for (int j = 0; j < el.Length; j++) Txt.Box(g, el[j].ToString(), Fonts.Sans, Math.Min(cw, ch) * 0.95, Pdf.Brush(color.V, 0.85), new XRect(x + t * 2 + (c - 1 - j / r) * cw, y + t * 2 + j % r * ch, cw, ch), 1, 1, true);
                    }
                    g.Restore(s);
                });
            }
    }
}

public class PageNumberTool : Tool
{
    readonly Text hl, hc, hr, fl, fc, fr; readonly Num start, skip, size, margin, digits; readonly Choice font; readonly ColorOpt color; readonly Check cont;
    public PageNumberTool()
    {
        Id = "pagenumber"; Name = "頁碼、頁首頁尾"; Cat = Cat.行政; Icon = "numeric"; Desc = "頁碼、班級座號姓名欄、文件流水號"; Keys = "頁碼 頁首 頁尾 班級 座號 姓名 流水號 編號 日期 貝茨";
        var vars = new[] { ("頁碼", "{頁}"), ("頁碼/總頁", "第 {頁} 頁，共 {總頁} 頁"), ("班級姓名", "＿＿年＿＿班 座號：＿＿ 姓名：＿＿＿＿＿"), ("檔名", "{檔名}"), ("日期", "{日期}"), ("流水號", "{流水號}") };
        Text T(string l, string v = "") => Add(new Text(l, v) { Presets = vars });
        fc = T("頁尾中間", "－ {頁} －"); fl = T("頁尾左邊"); fr = T("頁尾右邊"); hl = T("頁首左邊"); hc = T("頁首中間"); hr = T("頁首右邊");
        skip = Add(new Num("前面幾頁不加", 0, 0, 50, 1, "頁") { Hint = "封面、目錄不想編號時使用" }); start = Add(new Num("起始號碼", 1, 1, 99999));
        digits = Add(new Num("流水號位數", 4, 1, 10, 1, "位") { When = Serial }); cont = Add(new Check("多份檔案接續編號", true) { When = () => true });
        font = Add(new Choice("字體", Fonts.Names)); size = Add(new Num("字的大小", 11, 6, 40, 1, "pt")); margin = Add(new Num("離紙邊", 9, 3, 40, 1, "mm")); color = Add(new ColorOpt("顏色", "#333333"));
    }
    bool Serial() => new[] { hl, hc, hr, fl, fc, fr }.Any(t => t != null && t.V.Contains("{流水號}"));
    public override string? NotReady(List<InputFile> f) => new[] { hl, hc, hr, fl, fc, fr }.All(t => t.V.Trim() == "") ? "請至少填一個位置，或按「頁碼」等快速按鈕" : null;
    public override void Run(Job job)
    {
        int no = start.I, all = job.Files.Sum(f => Math.Max(0, f.Pages - skip.I)), k = 0;
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count, f.Name); using var d = Pdf.Open(f.Data); int body = Math.Max(1, d.PageCount - skip.I); if (!cont.V) no = start.I;
            for (int i = skip.I; i < d.PageCount; i++, no++)
            {
                int n = no;
                Pdf.Stamp(d, d.Pages[i], (g, w, h) =>
                {
                    string E(Text t) => t.V.Replace("{頁}", n.ToString()).Replace("{總頁}", (cont.V ? start.I - 1 + all : start.I - 1 + body).ToString()).Replace("{檔名}", f.Name).Replace("{日期}", Units.RocDate(DateTime.Now)).Replace("{流水號}", n.ToString().PadLeft(digits.I, '0'));
                    double m = Paper.Mm(margin.V), y0 = m + size.V * 0.86, y1 = h - m; var b = Pdf.Brush(color.V);
                    void D(Text t, double x, double y, int al) { if (t.V.Trim() == "") return; var s = E(t); double z = size.V, tw = Txt.Width(g, s, font.V, z); if (tw > w - m * 2) z *= (w - m * 2) / tw; Txt.Draw(g, s, font.V, z, b, x, y, al); }
                    D(hl, m, y0, 0); D(hc, w / 2, y0, 1); D(hr, w - m, y0, 2); D(fl, m, y1, 0); D(fc, w / 2, y1, 1); D(fr, w - m, y1, 2);
                });
            }
            Pdf.Dedupe(d); job.Write($"{f.Name}_頁碼.pdf", Pdf.Bytes(d));
        }
    }
}

public class CompressTool : Tool
{
    readonly Choice mode; readonly Num target; readonly Check meta;
    public CompressTool()
    {
        Id = "compress"; Name = "縮小檔案"; Cat = Cat.行政; Icon = "zip-box"; Desc = "縮到指定 MB 以下，方便公文系統上傳"; Keys = "壓縮 縮小 上傳 限制 MB 公文 附件 太大 瘦身";
        mode = Add(new Choice("縮小方式", "指定大小", "清楚", "普通", "最小")); target = Add(new Num("縮到多大以下", 5, 0.2, 200, 0.5, "MB") { When = () => mode.V == "指定大小" });
        Add(new Note("只縮小圖片，文字保持清楚、仍可複製。真的縮不下去時，才會把整頁轉成圖片。"));
        meta = Add(new Check("合併重複的字型和圖片", true));
    }
    static readonly (int Dpi, int Q)[] Levels = { (200, 82), (150, 74), (120, 64), (96, 55), (72, 42) };
    public override void Run(Job job)
    {
        int k = 0;
        foreach (var f in job.Files)
        {
            int n = k++; job.Step(n, job.Files.Count, f.Name); long goal = mode.V == "指定大小" ? (long)(target.V * 1048576) : long.MaxValue; byte[]? best = null; bool raster = false;
            void S(double p) => job.Step(n + p, job.Files.Count, f.Name);
            if (f.Size <= goal && mode.V == "指定大小" && !f.WasEncrypted) { job.Write($"{f.Name}_縮小.pdf", f.Data); job.Notes.Add($"{f.Name}：原本就只有 {Units.Size(f.Size)}，不需要縮小"); continue; }
            var levels = mode.V switch { "清楚" => new[] { Levels[0] }, "普通" => new[] { Levels[1] }, "最小" => new[] { Levels[3] }, _ => Levels };
            for (int i = 0; i < levels.Length; i++) { var r = Shrink(f.Data, levels[i].Dpi, levels[i].Q, meta.V, p => S((i + p) / (levels.Length + 2))); if (best == null || r.Length < best.Length) best = r; if (best.Length <= goal) break; }
            // 還是太大才把整頁轉成圖片；如果轉了也達不到目標，就保留文字清楚的版本
            if (mode.V == "指定大小" && best!.Length > goal)
                foreach (var (dpi, q) in new[] { (130, 60), (100, 50), (72, 40) }) { var r = Raster.All(f.Data, null, p => S(0.7 + p * 0.3), dpi, q); if (r.Length <= goal) { best = r; raster = true; break; } }
            if (best!.Length >= f.Data.Length) { best = f.Data; raster = false; job.Notes.Add($"{f.Name}：已經很精簡，沒辦法再縮小"); }
            job.Write($"{f.Name}_縮小.pdf", best);
            job.Notes.Add($"{(job.Files.Count > 1 ? f.Name + "：" : "")}{Units.Size(f.Size)} → {Units.Size(best.Length)}（少了 {Math.Max(0, 100 - best.Length * 100.0 / Math.Max(1, f.Size)):F0}%）" + (raster ? "，頁面已轉成圖片" : ""));
            if (best.Length > goal) job.Notes.Add($"⚠ 縮不到 {target.V} MB，建議先用「拆分檔案」分成幾份");
        }
    }

    /// <summary>逐一重新壓縮文件裡的圖片，不動文字和版面。</summary>
    static byte[] Shrink(byte[] data, int dpi, int quality, bool dedupe, Action<double> step)
    {
        using var d = Pdf.Open(data); double side = d.Pages.Cast<PdfPage>().Max(p => { var (w, h) = Pdf.Size(p); return Math.Max(w, h); }); int max = (int)(side / 72 * dpi);
        var objs = d.Internals.GetAllObjects().OfType<PdfDictionary>().Where(o => o.Stream != null && o.Elements.GetName("/Subtype") == "/Image").ToList(); int i = 0;
        // 透明遮罩不能轉成 JPEG
        var masks = objs.Select(o => o.Elements.GetDictionary("/SMask")).Where(m => m != null).ToHashSet();
        foreach (var o in objs)
        {
            step((double)i++ / objs.Count); if (masks.Contains(o)) continue;
            try
            {
                using var b = Read(o); if (b == null) continue; bool gray = IsGray(b);
                using var small = Img.Fit(b, max); byte[] jpg;
                if (gray) { using var g = new SKBitmap(new SKImageInfo(small.Width, small.Height, SKColorType.Gray8, SKAlphaType.Opaque)); using (var c = new SKCanvas(g)) c.DrawBitmap(small, 0, 0); jpg = Img.Encode(g, ".jpg", quality); }
                else jpg = Img.Encode(small, ".jpg", quality);
                if (jpg.Length >= o.Stream!.Length * 0.95) continue;
                o.Stream.Value = jpg; o.Elements["/Filter"] = new PdfName("/DCTDecode"); o.Elements.Remove("/DecodeParms"); o.Elements.SetInteger("/Length", jpg.Length);
                o.Elements.SetInteger("/Width", small.Width); o.Elements.SetInteger("/Height", small.Height); o.Elements.SetInteger("/BitsPerComponent", 8);
                using var codec = SKCodec.Create(new SKMemoryStream(jpg)); o.Elements["/ColorSpace"] = new PdfName(codec.Info.ColorType == SKColorType.Gray8 ? "/DeviceGray" : "/DeviceRGB");
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        if (dedupe) Pdf.Dedupe(d);
        return Pdf.Bytes(d);
    }
    static bool IsGray(SKBitmap b) { var p = b.Pixels; for (int i = 0; i < p.Length; i += 7) if (Math.Abs(p[i].Red - p[i].Green) > 6 || Math.Abs(p[i].Green - p[i].Blue) > 6) return false; return true; }
    static SKBitmap? Read(PdfDictionary o)
    {
        if (o.Elements.ContainsKey("/Decode") || o.Elements.ContainsKey("/Mask") || o.Elements.GetBoolean("/ImageMask")) return null;
        int w = o.Elements.GetInteger("/Width"), h = o.Elements.GetInteger("/Height"); if (w < 64 || h < 64) return null;
        int comps = Comps(o); if (comps is not (1 or 3)) return null;
        var filter = o.Elements["/Filter"]; if (filter is PdfSharp.Pdf.Advanced.PdfReference r) filter = r.Value; if (filter is PdfArray a) { if (a.Elements.Count != 1) return null; filter = a.Elements[0]; }
        var name = (filter as PdfName)?.Value;
        if (name == "/DCTDecode") return SKBitmap.Decode(o.Stream!.Value);
        if (name is not ("/FlateDecode" or null) || o.Elements.GetInteger("/BitsPerComponent") != 8) return null;
        var raw = o.Stream!.UnfilteredValue; if (raw.Length < w * h * comps) return null;
        var px = new SKColor[w * h]; for (int i = 0; i < px.Length; i++) px[i] = comps == 1 ? new SKColor(raw[i], raw[i], raw[i]) : new SKColor(raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2]);
        return new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque)) { Pixels = px };
    }
    static int Comps(PdfDictionary o)
    {
        var cs = o.Elements["/ColorSpace"]; if (cs is PdfSharp.Pdf.Advanced.PdfReference r) cs = r.Value;
        if (cs is PdfName n) return n.Value switch { "/DeviceRGB" or "/RGB" => 3, "/DeviceGray" or "/G" => 1, _ => 0 };
        if (cs is PdfArray a && a.Elements.Count > 1) { var t = a.Elements.GetName(0); if (t == "/ICCBased") return a.Elements.GetDictionary(1)?.Elements.GetInteger("/N") ?? 0; if (t == "/CalRGB") return 3; if (t == "/CalGray") return 1; }
        return 0;
    }
}

/// <summary>活動照片排成成果冊，附說明欄。</summary>
public class PhotoBookTool : Tool
{
    readonly Text title, info, caps; readonly Choice per, dir, font, style; readonly Check crop; readonly Num q;
    public PhotoBookTool()
    {
        Id = "photobook"; Name = "活動照片成果冊"; Cat = Cat.行政; Icon = "image-multiple"; Input = In.Images; Desc = "照片自動排版加說明，成果報告直接交"; Keys = "照片 成果 活動 相片 報告 核銷 佐證 相簿";
        title = Add(new Text("標題", "") { Placeholder = "例如：115學年度校慶運動會 活動成果", NoSave = true }); info = Add(new Text("標題下方文字", "", 2) { Placeholder = "日期、地點、參加人數", NoSave = true });
        per = Add(new Choice("每頁幾張", "2", "4", "6", "8", "1") { V = "4" }); dir = Add(new Choice("紙張方向", "直式", "橫式"));
        caps = Add(new Text("照片說明（一行一張）", "", 6) { Placeholder = "開幕典禮\n大隊接力\n頒獎", NoSave = true });
        style = Add(new Choice("版面", "表格框線", "簡單無框")); crop = Add(new Check("照片填滿格子（會裁掉一點邊）")); font = Add(new Choice("字體", Fonts.Names));
        q = Add(new Num("照片畫質", 82, 40, 95, 5, "%"));
    }
    public override void Run(Job job)
    {
        using var d = Pdf.New(); int n = int.Parse(per.V), i = 0; var cap = caps.V.Replace("\r", "").TrimEnd().Split('\n'); var (W, H) = Paper.Pt("A4", dir.V == "橫式"); double m = 42;
        bool land = dir.V == "橫式"; var (cols, rows) = n switch { 1 => (1, 1), 2 => land ? (2, 1) : (1, 2), 4 => (2, 2), 6 => land ? (3, 2) : (2, 3), _ => land ? (4, 2) : (2, 4) };
        while (i < job.Files.Count)
        {
            using var g = XGraphics.FromPdfPage(Pdf.AddPage(d, W, H)); double y = m;
            if (title.V.Trim() != "") { double z = Txt.Box(g, title.V, font.V, 20, XBrushes.Black, new XRect(m, y, W - m * 2, 28), 1, 1, true); y += 34; }
            if (i == 0 && info.V.Trim() != "") { int l = Txt.Wrap(g, info.V, font.V, 12, W - m * 2).Count; Txt.Box(g, info.V, font.V, 12, Pdf.Brush("#333333"), new XRect(m, y, W - m * 2, l * 17), 1, 0); y += l * 17 + 8; }
            double gap = style.V == "表格框線" ? 0 : 12, cw = (W - m * 2 - gap * (cols - 1)) / cols, ch = (H - y - m - gap * (rows - 1)) / rows, capH = 26;
            for (int s = 0; s < n && i < job.Files.Count; s++, i++)
            {
                job.Step(i, job.Files.Count, "排版照片"); var r = new XRect(m + s % cols * (cw + gap), y + s / cols * (ch + gap), cw, ch); double pad = style.V == "表格框線" ? 6 : 0; var box = new XRect(r.X + pad, r.Y + pad, r.Width - pad * 2, r.Height - capH - pad * 2);
                using var raw = Img.Load(job.Files[i].Path)[0]; using var b = Img.Fit(raw, (int)(Math.Max(box.Width, box.Height) / 72 * 220)); SKBitmap use = b; double k;
                if (crop.V)
                {
                    double ar = box.Width / box.Height, br = (double)b.Width / b.Height; int nw = br > ar ? (int)(b.Height * ar) : b.Width, nh = br > ar ? b.Height : (int)(b.Width / ar);
                    use = new SKBitmap(nw, nh); using var c = new SKCanvas(use); c.Clear(SKColors.White); c.DrawBitmap(b, -(b.Width - nw) / 2f, -(b.Height - nh) / 2f);
                }
                k = Math.Min(box.Width / use.Width, box.Height / use.Height); double iw = use.Width * k, ih = use.Height * k;
                using (var img = Pdf.Image(Jpg(use, q.I))) g.DrawImage(img, box.X + (box.Width - iw) / 2, box.Y + (box.Height - ih) / 2, iw, ih); if (use != b) use.Dispose();
                var cr = new XRect(r.X + 6, r.Bottom - capH, r.Width - 12, capH - 2);
                if (style.V == "表格框線") { g.DrawRectangle(Pdf.Pen("#333333", 0.8), r); g.DrawLine(Pdf.Pen("#333333", 0.8), r.X, r.Bottom - capH, r.Right, r.Bottom - capH); }
                var text = i < cap.Length ? cap[i].Trim() : ""; if (text != "") Txt.Box(g, style.V == "表格框線" ? "說明：" + text : text, font.V, 12, XBrushes.Black, cr, style.V == "表格框線" ? 0 : 1);
                else if (style.V == "表格框線") Txt.Box(g, "說明：", font.V, 12, XBrushes.Black, cr);
            }
        }
        int pagesOut = d.PageCount; job.Write((title.V.Trim() == "" ? "活動照片成果" : title.V) + ".pdf", Pdf.Bytes(d)); job.Notes.Add($"{job.Files.Count} 張照片，共 {pagesOut} 頁");
    }
    public static byte[] Jpg(SKBitmap b, int q)
    {
        if (!Img.HasAlpha(b)) return Img.Encode(b, ".jpg", q);
        using var w = new SKBitmap(new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var c = new SKCanvas(w)) { c.Clear(SKColors.White); c.DrawBitmap(b, 0, 0); } return Img.Encode(w, ".jpg", q);
    }
}

/// <summary>有欄位的 PDF 表單：直接在左邊填，結果印在頁面上。</summary>
public class FormTool : Tool
{
    List<FormFieldInfo> _f = new(); readonly Dictionary<string, Opt> _o = new(); readonly Choice font; readonly ColorOpt color;
    public FormTool()
    {
        Id = "form"; Name = "填寫 PDF 表單"; Cat = Cat.行政; Icon = "form-select"; MaxFiles = 1; Desc = "填好欄位後鎖定，別人無法再修改"; Keys = "表單 填寫 欄位 申請表 鎖定";
        Tip = "PDF 沒有可填欄位時，請改用「簽名、蓋章、填寫」直接打字。"; font = new Choice("字體", Fonts.Names); color = new ColorOpt("文字顏色", "#333333");
    }
    public override void FilesChanged(List<InputFile> files)
    {
        Opts.Clear(); _o.Clear(); _f.Clear(); if (files.Count > 0) using (var v = new PdfView(files[0].Data)) _f = v.FormFields();
        foreach (var g in _f.Where(f => !f.ReadOnly).GroupBy(f => f.Name))
        {
            var f = g.First(); var l = f.Label != "" ? f.Label : f.Name == "" ? "欄位" : f.Name;
            Opt o = f.Type switch { 2 => new Check(l, f.Checked), 3 => new Choice(l, new[] { "（不選）" }.Concat(g.Select((_, i) => $"第 {i + 1} 個")).ToArray()) { V = g.Any(x => x.Checked) ? $"第 {g.ToList().FindIndex(x => x.Checked) + 1} 個" : "（不選）" }, 4 or 5 when f.Options.Count > 0 => new Choice(l, new[] { "" }.Concat(f.Options).Distinct().ToArray()) { V = f.Options.Contains(f.Value) ? f.Value : "" }, _ => new Text(l, f.Value, f.Multiline ? 3 : 1) };
            o.NoSave = true; _o[f.Name] = o; Opts.Add(o);
        }
        if (_f.Count > 0) { Opts.Add(font); Opts.Add(color); }
        RaiseOptsChanged();
    }
    public override string? NotReady(List<InputFile> f) => _f.Count == 0 ? "這份 PDF 沒有可以填寫的欄位。\n請改用「簽名、蓋章、填寫」，可以在任何位置打字。" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; byte[] data; using (var v = new PdfView(f.Data)) data = v.WithoutWidgets(); using var d = Pdf.Open(data); d.Internals.Catalog.Elements.Remove("/AcroForm");
        foreach (var grp in _f.GroupBy(x => x.Page))
            Pdf.Stamp(d, d.Pages[grp.Key], (g, w, h) =>
            {
                foreach (var x in grp)
                {
                    var r = new XRect(x.X + 2, x.Y, Math.Max(1, x.W - 4), x.H); var b = Pdf.Brush(color.V); _o.TryGetValue(x.Name, out var o);
                    void Tick() { var p = Pdf.Pen(color.V, Math.Max(1, x.H * 0.12)); g.DrawLines(p, new[] { new XPoint(x.X + x.W * .2, x.Y + x.H * .55), new XPoint(x.X + x.W * .42, x.Y + x.H * .78), new XPoint(x.X + x.W * .82, x.Y + x.H * .22) }); }
                    if (x.Type == 2) { g.DrawRectangle(Pdf.Pen("#666666", 0.6), x.X, x.Y, x.W, x.H); if (o is Check c ? c.V : x.Checked) Tick(); }
                    else if (x.Type == 3) { g.DrawEllipse(Pdf.Pen("#666666", 0.6), x.X, x.Y, x.W, x.H); int i = _f.Where(q => q.Name == x.Name).ToList().IndexOf(x) + 1; if (o is Choice c ? c.V == $"第 {i} 個" : x.Checked) g.DrawEllipse(b, x.X + x.W * .27, x.Y + x.H * .27, x.W * .46, x.H * .46); }
                    else { var s = o is Text t ? t.V : o is Choice c ? c.V : x.Value; if (s != "") Txt.Box(g, s, font.V, x.Multiline ? 12 : Math.Min(13, x.H * 0.72), b, r, 0, x.Multiline ? 0 : 1); }
                }
            });
        job.Write($"{f.Name}_已填寫.pdf", Pdf.Bytes(d));
    }
}
