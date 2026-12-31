using System.Text;
using System.Text.RegularExpressions;
using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace ToolBox.Tools;

public static class ConvertTools
{
    public static byte[] ImageToPdf(string path, string size, double marginMm, int q)
    {
        using var d = Pdf.New(); AddImage(d, path, size, marginMm, q, 0); return Pdf.Bytes(d);
    }
    public static void AddImage(PdfDocument d, string path, string size, double marginMm, int q, int rotate)
    {
        foreach (var b0 in Img.Load(path))
        {
            using var b = rotate == 0 ? b0 : Img.Rotate(b0, rotate); double m = Paper.Mm(marginMm), W, H;
            if (size == "配合圖片") { double k = 595.0 / Math.Min(b.Width, b.Height); W = b.Width * k + m * 2; H = b.Height * k + m * 2; } else (W, H) = Paper.Pt(size, b.Width > b.Height);
            double s = Math.Min((W - m * 2) / b.Width, (H - m * 2) / b.Height), w = b.Width * s, h = b.Height * s;
            using var g = XGraphics.FromPdfPage(Pdf.AddPage(d, W, H));
            // 線條圖、截圖用 PNG 較清楚；照片用 JPEG。解析度上限 300 dpi
            using var f = Img.Fit(b, (int)(Math.Max(w, h) / 72 * 300)); var data = Path.GetExtension(path).ToLowerInvariant() == ".png" ? Best(f, q) : PhotoBookTool.Jpg(f, q);
            using var img = Pdf.Image(data); g.DrawImage(img, (W - w) / 2, (H - h) / 2, w, h); if (b != b0) b0.Dispose();
        }
    }
    static byte[] Best(SKBitmap b, int q) { var j = PhotoBookTool.Jpg(b, q); var p = Img.Encode(b, ".png"); return p.Length < j.Length * 1.5 ? p : j; }
}

public class ImagesToPdfTool : Tool
{
    readonly Choice size, rot, fx; readonly Check one; readonly Num margin, q; readonly Text name;
    public ImagesToPdfTool()
    {
        Id = "img2pdf"; Name = "圖片轉 PDF"; Cat = Cat.轉換; Icon = "file-image"; Input = In.Images; Desc = "手機照片、掃描圖合成一份 PDF"; Keys = "照片 jpg png heic 圖片 合併 拍照 作業";
        Tip = "支援 iPhone 的 HEIC 照片，方向會自動轉正。"; size = Add(new Choice("紙張大小", "A4", "配合圖片", "A3", "B4", "B5")); margin = Add(new Num("邊界", 8, 0, 40, 1, "mm"));
        rot = Add(new Choice("全部旋轉", "不旋轉", "右轉 90°", "左轉 90°", "180°")); fx = Add(new Choice("拍照的紙張去陰影", "不處理", "彩色去底", "黑白清晰")); one = Add(new Check("合成一個檔案", true)); q = Add(new Num("畫質", 88, 40, 100, 4, "%"));
        name = Add(new Text("檔名", "圖片合併") { When = () => one.V });
    }
    public override void Run(Job job)
    {
        int r = rot.V[0] switch { '右' => 90, '左' => 270, '1' => 180, _ => 0 }; PdfDocument? d = null; int i = 0;
        foreach (var f in job.Files)
        {
            job.Step(i++, job.Files.Count, f.Name); if (!one.V || d == null) d = Pdf.New(); var path = f.Path; string? tmp = null;
            if (fx.V != "不處理") { using var b = Img.Load(f.Path)[0]; using var s = Img.Fit(b, 3500); using var e = Img.Enhance(s, fx.V == "黑白清晰" ? "bw" : "color", 50); tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".jpg"); File.WriteAllBytes(tmp, Img.Encode(e, ".jpg", 92)); path = tmp; }
            try { ConvertTools.AddImage(d, path, size.V, margin.V, q.I, r); } finally { if (tmp != null) File.Delete(tmp); }
            if (!one.V) { job.Write(f.Name + ".pdf", Pdf.Bytes(d)); d.Dispose(); }
        }
        if (one.V) { int pagesOut = d!.PageCount; job.Write((name.V.Trim() == "" ? "圖片合併" : name.V) + ".pdf", Pdf.Bytes(d!)); job.Notes.Add($"{job.Files.Count} 張圖片，共 {pagesOut} 頁"); d.Dispose(); }
    }
}

public class PdfToImagesTool : Tool
{
    readonly Choice fmt, res, kind; readonly Num q;
    public PdfToImagesTool()
    {
        Id = "pdf2img"; Name = "PDF 轉圖片"; Cat = Cat.轉換; Icon = "image-multiple"; Slow = true; PickPages = true; ReadOnly = true; Desc = "每頁一張圖，或接成一張長圖傳 LINE"; Keys = "jpg png 長圖 LINE 截圖 圖片 tiff bmp 簡報";
        kind = Add(new Choice("輸出成", "每頁一張", "直式長圖", "橫式長圖")); fmt = Add(new Choice("圖片格式", "JPG", "PNG", "WebP", "BMP", "TIFF（多頁）")); res = Add(new Choice("清晰度", "一般（150）", "印刷（300）", "螢幕（96）")); q = Add(new Num("JPG 畫質", 90, 40, 100, 5, "%") { When = () => fmt.V is "JPG" or "WebP" });
    }
    public override string? NotReady(List<InputFile> f) => kind.V != "每頁一張" && fmt.V.StartsWith("TIFF") ? "長圖不能存成 TIFF，請改選 JPG 或 PNG" : null;
    public override void Run(Job job)
    {
        int dpi = res.V.Contains("300") ? 300 : res.V.Contains("96") ? 96 : 150; string ext = fmt.V.StartsWith("TIFF") ? ".tif" : "." + fmt.V.ToLowerInvariant(); int k = 0;
        foreach (var f in job.Files)
        {
            int n = k++; using var v = new PdfView(f.Data); void S(int i) => job.Step(n + (double)i / v.PageCount, job.Files.Count, f.Name);
            if (kind.V != "每頁一張")
            {
                bool vert = kind.V[0] == '直'; double z = dpi / 72.0; int gap = dpi / 18; var sz = Enumerable.Range(0, v.PageCount).Select(i => v.Size(i)).ToList();
                double len = sz.Sum(s => (vert ? s.H : s.W) * z) + gap * (sz.Count - 1), max = sz.Max(s => (vert ? s.W : s.H) * z); int cap = ext == ".webp" ? 16000 : 60000;
                // 太長時自動降低解析度，避免存檔失敗
                double fit = Math.Min(1, Math.Min(cap / len, Math.Sqrt(180_000_000 / (len * max)))); if (fit < 1) { z *= fit; gap = (int)(gap * fit); job.Notes.Add($"頁數較多，解析度自動降為 {z * 72:F0}"); }
                int L = (int)(sz.Sum(s => Math.Round((vert ? s.H : s.W) * z)) + gap * (sz.Count - 1)), M = (int)Math.Ceiling(sz.Max(s => (vert ? s.W : s.H) * z));
                using var o = new SKBitmap(new SKImageInfo(vert ? M : L, vert ? L : M, SKColorType.Bgra8888, SKAlphaType.Opaque)); using var c = new SKCanvas(o); c.Clear(new SKColor(230, 238, 246)); int at = 0;
                for (int i = 0; i < v.PageCount; i++) { S(i); using var b = v.Render(i, z * 72); if (vert) { c.DrawBitmap(b, (M - b.Width) / 2, at); at += b.Height + gap; } else { c.DrawBitmap(b, at, (M - b.Height) / 2); at += b.Width + gap; } }
                job.Write($"{f.Name}_長圖{ext}", Img.Encode(o, ext, q.I)); continue;
            }
            if (ext == ".tif") { Img.SaveTiff(job.NewPath($"{f.Name}.tif"), Enumerable.Range(0, v.PageCount).Select(i => { S(i); return v.Render(i, dpi); }), dpi); continue; }
            for (int i = 0; i < v.PageCount; i++) { S(i); using var b = v.Render(i, dpi); job.Write($"{f.Name}_{f.PageNo(i):000}{ext}", Img.Encode(b, ext, q.I)); }
        }
        job.Notes.Add($"共 {job.Outputs.Count} 個檔案");
    }
}

public class ExtractTextTool : Tool
{
    readonly Choice fmt; readonly Check join, head;
    public ExtractTextTool()
    {
        Id = "text"; Name = "取出文字"; Cat = Cat.轉換; Icon = "text-box"; PickPages = true; ReadOnly = true; Desc = "把內文變成可以編輯的文字檔"; Keys = "文字 txt markdown 複製 word 內容";
        fmt = Add(new Choice("格式", "純文字", "Markdown")); join = Add(new Check("把斷行接回成段落", true)); head = Add(new Check("標示第幾頁"));
    }
    public override void Run(Job job)
    {
        int k = 0;
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count, f.Name); var sb = new StringBuilder(); bool md = fmt.V == "Markdown"; if (md) sb.Append($"# {f.Name}\n\n"); int empty = 0;
            using var v = new PdfView(f.Data);
            for (int i = 0; i < v.PageCount; i++) { var t = v.Text(i); if (t.Trim() == "") empty++; if (head.V) sb.Append(md ? $"## 第 {f.PageNo(i)} 頁\n\n" : $"──── 第 {f.PageNo(i)} 頁 ────\n"); sb.Append(join.V ? Join(t, v.Size(i).W, v.Glyphs(i)) : t.TrimEnd()).Append("\n\n"); }
            if (empty == v.PageCount) throw new UserError($"「{f.Name}」是掃描圖片，沒有文字。\n請改用「圖片文字辨識」。"); if (empty > 0) job.Notes.Add($"⚠ {f.Name} 有 {empty} 頁沒有文字，可能是掃描頁");
            job.WriteText(f.Name + (md ? ".md" : ".txt"), sb.ToString().TrimEnd() + "\n");
        }
    }
    /// <summary>行尾接近右邊界、又不是句子結尾時，接回同一段。</summary>
    static string Join(string t, double w, List<Glyph> gl)
    {
        var lines = new List<(string S, double R)>(); var cur = new StringBuilder(); double r = 0;
        foreach (var g in gl.Append(new Glyph('\n', 0, 0, 0, 0))) if (g.C == '\n') { lines.Add((cur.ToString().TrimEnd(), r)); cur.Clear(); r = 0; } else { cur.Append(g.C); r = Math.Max(r, g.X1); }
        double right = lines.Count == 0 ? w : lines.Max(l => l.R); var sb = new StringBuilder();
        foreach (var (s, e) in lines)
        {
            if (s == "") { continue; } sb.Append(s); bool full = e > right - w * 0.06 && !"。！？：；」』）.!?:;".Contains(s[^1]);
            if (!full) sb.Append('\n'); else if (s[^1] < 0x2000) sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }
}

public class ExtractTableTool : Tool
{
    readonly Choice fmt; readonly Check one;
    public ExtractTableTool()
    {
        Id = "table"; Name = "表格轉 Excel"; Cat = Cat.轉換; Icon = "table"; PickPages = true; ReadOnly = true; Desc = "PDF 名冊、成績表變回 Excel"; Keys = "表格 excel xlsx csv 名冊 成績 試算表";
        Tip = "依文字位置判斷欄位，合併儲存格需要自己調整。"; fmt = Add(new Choice("格式", "Excel", "CSV")); one = Add(new Check("所有頁放在同一張工作表", true) { When = () => fmt.V == "Excel" });
    }
    public override void Run(Job job)
    {
        int k = 0;
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count, f.Name); using var v = new PdfView(f.Data); var sheets = new List<(string, List<string[]>)>();
            for (int i = 0; i < v.PageCount; i++) { var rows = Table(v.Glyphs(i)); if (rows.Count > 0) sheets.Add(($"第{f.PageNo(i)}頁", rows)); }
            if (sheets.Count == 0) throw new UserError($"「{f.Name}」沒有文字。掃描的表格請先用「圖片文字辨識」。");
            if (fmt.V == "CSV") job.WriteText(f.Name + ".csv", string.Join("\n", sheets.SelectMany(s => s.Item2).Select(r => string.Join(",", r.Select(c => c.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c)))) + "\n");
            else Xlsx.Write(job.NewPath(f.Name + ".xlsx"), one.V ? new() { ("表格", sheets.SelectMany(s => s.Item2).ToList()) } : sheets);
        }
    }
    static List<string[]> Table(List<Glyph> gl)
    {
        // 1. 依高度分成一列一列
        var rows = new List<(double Y, List<Glyph> G)>();
        foreach (var g in gl.Where(g => !char.IsWhiteSpace(g.C) && g.X1 > g.X0).OrderBy(g => (g.Y0 + g.Y1) / 2))
        {
            double y = (g.Y0 + g.Y1) / 2; if (rows.Count > 0 && y - rows[^1].Y < Math.Max(3, (g.Y1 - g.Y0) * 0.6)) rows[^1].G.Add(g); else rows.Add((y, new() { g }));
        }
        // 2. 每列依空隙切成格子
        var cells = rows.Select(r =>
        {
            var l = r.G.OrderBy(g => g.X0).ToList(); double size = l.Average(g => Math.Max(g.Y1 - g.Y0, g.X1 - g.X0)); var c = new List<(double L, double R, string S)>();
            foreach (var g in l) { if (c.Count > 0 && g.X0 - c[^1].R < size * 0.75) { var p = c[^1]; c[^1] = (p.L, Math.Max(p.R, g.X1), p.S + (g.X0 - p.R > size * 0.25 && g.C < 0x2E80 ? " " : "") + g.C); } else c.Add((g.X0, g.X1, g.C.ToString())); }
            return c;
        }).ToList();
        // 3. 找出大多數列都空白的直條當作欄界
        var multi = cells.Where(c => c.Count > 1).ToList(); if (multi.Count < 2) return cells.Select(c => c.Select(x => x.S).ToArray()).ToList();
        int W = (int)multi.Max(c => c[^1].R) + 2; var cover = new int[W]; foreach (var c in multi) foreach (var x in c) for (int i = (int)x.L; i <= (int)x.R && i < W; i++) cover[i]++;
        int tol = multi.Count / 12; var cuts = new List<double>(); int start = -1;
        for (int i = (int)multi.Min(c => c[0].L); i < W; i++) { if (cover[i] <= tol) { if (start < 0) start = i; } else { if (start >= 0 && i - start >= 2) cuts.Add((start + i) / 2.0); start = -1; } }
        int n = cuts.Count + 1;
        return cells.Select(c => { var r = Enumerable.Repeat("", n).ToArray(); foreach (var x in c) { double mid = c.Count == 1 ? x.L : (x.L + x.R) / 2; int col = cuts.Count(q => q < mid); r[col] += (r[col] == "" ? "" : " ") + x.S; } return r; }).ToList();
    }
}

public class ExtractImagesTool : Tool
{
    readonly Num min;
    public ExtractImagesTool()
    {
        Id = "images"; Name = "取出圖片"; Cat = Cat.轉換; Icon = "image-search"; PickPages = true; ReadOnly = true; Desc = "把 PDF 裡的照片、插圖原檔拿出來"; Keys = "圖片 照片 插圖 原圖 擷取"; min = Add(new Num("忽略小於", 60, 1, 500, 10, "像素") { Hint = "可以略過小圖示和線條" });
    }
    public override void Run(Job job)
    {
        int k = 0;
        foreach (var f in job.Files)
        {
            int n = k++; using var v = new PdfView(f.Data); int c = 0; var seen = new HashSet<string>();
            for (int i = 0; i < v.PageCount; i++) { job.Step(n + (double)i / v.PageCount, job.Files.Count, f.Name); foreach (var (d, ext, _, _) in v.Images(i, min.I)) if (seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(d)))) job.Write($"{f.Name}_圖{++c:00}{ext}", d); }
        }
        if (job.Outputs.Count == 0) throw new UserError("沒有找到圖片。可以把「忽略小於」調小再試。"); job.Notes.Add($"共 {job.Outputs.Count} 張（重複的只留一張）");
    }
}

/// <summary>文字、Markdown、HTML 排成 PDF。</summary>
public class TextToPdfTool : Tool
{
    readonly Choice src, font, paper; readonly Text body; readonly Num size, line, margin; readonly FileOpt? _ = null;
    public TextToPdfTool()
    {
        Id = "txt2pdf"; Name = "文字轉 PDF"; Cat = Cat.轉換; Icon = "format-text"; Input = In.TextFile; MinFiles = 0; Desc = "貼上文字就能排版，也支援 Markdown、注音字"; Keys = "txt markdown html 文字 排版 注音 通知";
        body = Add(new Text("貼上文字（或在上面放文字檔）", "# 標題\n\n在這裡貼上文字。\n\n- 重點一\n- 重點二", 10) { NoSave = true, When = () => !HasFiles }); src = Add(new Choice("文字格式", "Markdown", "純文字") { When = () => !HasFiles });
        font = Add(new Choice("字體", Fonts.Names)); size = Add(new Num("字的大小", 12, 6, 60, 1, "pt")); line = Add(new Num("行距", 1.6, 1, 3, 0.1, "倍")); margin = Add(new Num("邊界", 20, 5, 50, 1, "mm")); paper = Add(new Choice("紙張大小", "A4", "B4", "A3", "B5"));
    }
    bool HasFiles; public override void FilesChanged(List<InputFile> f) { HasFiles = f.Count > 0; RaiseOptsChanged(); }
    public override void Run(Job job)
    {
        if (job.Files.Count == 0) { job.Write((body.Rows.FirstOrDefault()?.TrimStart('#', ' ') is { Length: > 0 } t ? t[..Math.Min(20, t.Length)] : "文字") + ".pdf", Make(body.V, src.V == "Markdown" ? "md" : "txt")); return; }
        int k = 0; foreach (var f in job.Files) { job.Step(k++, job.Files.Count, f.Name); var ext = Path.GetExtension(f.Path).ToLowerInvariant(); job.Write(f.Name + ".pdf", Make(ReadText(f.Path), ext is ".md" or ".markdown" ? "md" : ext is ".htm" or ".html" ? "html" : "txt")); }
    }
    static string ReadText(string path)
    {
        var b = File.ReadAllBytes(path); if (b.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch { Fonts.Init(); return Encoding.GetEncoding(950).GetString(b); } // 舊的 Big5 文字檔
    }
    byte[] Make(string text, string type)
    {
        // 區塊種類：0 內文、1–3 標題、4 清單、5 程式碼、6 分隔線、7 表格列
        var blocks = new List<(int K, string S)>();
        if (type == "txt") blocks.AddRange(text.Replace("\r", "").Split('\n').Select(l => (0, l)));
        else
        {
            var h = type == "md" ? Markdig.Markdown.ToHtml(text, Markdig.MarkdownExtensions.UseAdvancedExtensions(new Markdig.MarkdownPipelineBuilder()).Build()) : text;
            h = Regex.Replace(h, @"<(script|style|head)[\s\S]*?</\1>", "", RegexOptions.IgnoreCase); h = Regex.Replace(h, @"<pre[^>]*>([\s\S]*?)</pre>", m => string.Concat(m.Groups[1].Value.TrimEnd().Split('\n').Select(l => "\u0001" + "5" + l.Replace(" ", "\u00A0") + "\u0001")), RegexOptions.IgnoreCase);
            h = Regex.Replace(h, @"\s*\n\s*", " "); h = Regex.Replace(h, @"<h([1-6])[^>]*>", m => "\u0001" + Math.Min(3, int.Parse(m.Groups[1].Value)), RegexOptions.IgnoreCase); h = Regex.Replace(h, @"<li[^>]*>\s*(<p>)?", "\u00014", RegexOptions.IgnoreCase); h = Regex.Replace(h, @"<hr[^>]*>", "\u00016 \u0001", RegexOptions.IgnoreCase);
            h = Regex.Replace(h, @"<tr[^>]*>", "\u00017", RegexOptions.IgnoreCase); h = Regex.Replace(h, @"</t[dh]>\s*(?=<t[dh])", "　｜　", RegexOptions.IgnoreCase); h = Regex.Replace(h, @"<(p|div|br|blockquote|section|article)[^>]*>|</(p|div|h\d|li|tr|ul|ol|table|blockquote)>", "\u0001", RegexOptions.IgnoreCase); h = Regex.Replace(h, "<[^>]+>", ""); h = System.Net.WebUtility.HtmlDecode(h);
            foreach (var p in h.Split('\u0001')) { if (p.Trim(' ') == "" && !p.StartsWith("6")) continue; int k = p[0] is >= '1' and <= '7' && !(p.Length > 1 && p[0] is >= '1' and <= '7' && false) ? p[0] - '0' : 0; blocks.Add((k, (k > 0 ? p[1..] : p).Trim(' '))); }
        }
        using var d = Pdf.New(); var (W, H) = Paper.Pt(paper.V); double m = Paper.Mm(margin.V), y = m, w = W - m * 2; var g = XGraphics.FromPdfPage(Pdf.AddPage(d, W, H));
        // 注音字右邊有注音欄，寬度由字型決定，不用另外處理
        foreach (var (k, s) in blocks)
        {
            if (k == 6) { g.DrawLine(Pdf.Pen("#B4B8C0", 0.8), m, y + 4, W - m, y + 4); y += 14; continue; }
            double z = size.V * (k switch { 1 => 1.7, 2 => 1.4, 3 => 1.18, _ => 1 }), ind = k == 4 ? z * 1.3 : 0, lh = z * line.V; bool bold = k is 1 or 2 or 3; var br = Pdf.Brush("#222222"); if (bold && y > m) y += z * 0.5; bool first = true;
            foreach (var l in Txt.Wrap(g, s, font.V, z, w - ind, bold))
            {
                if (y + lh > H - m + 1) { g.Dispose(); g = XGraphics.FromPdfPage(Pdf.AddPage(d, W, H)); y = m; }
                if (k == 4 && first) g.DrawEllipse(br, m + z * 0.4, y + z * 0.52, z * 0.28, z * 0.28); Txt.Draw(g, l, font.V, z, br, m + ind, y + z * 0.95, 0, bold); y += lh; first = false;
            }
            if (type != "txt" && k is not (4 or 5 or 7)) y += z * 0.35;
        }
        g.Dispose(); return Pdf.Bytes(d);
    }
}

public class OcrTool : Tool
{
    readonly Choice outp;
    public OcrTool()
    {
        Id = "ocr"; Name = "圖片文字辨識"; Cat = Cat.轉換; Icon = "text-recognition"; Slow = true; PickPages = true; Desc = "掃描檔、照片變成可以搜尋複製的文字"; Keys = "OCR 辨識 掃描 文字 搜尋 照片";
        Tip = Platform.OcrName + "，不需要網路。"; outp = Add(new Choice("輸出成", "可搜尋的 PDF", "文字檔", "兩種都要")); Add(new Note("手寫字和模糊的照片可能認錯，請核對內容。"));
    }
    public override void Run(Job job)
    {
        int k = 0;
        foreach (var f in job.Files)
        {
            int n = k++; using var v = new PdfView(f.Data); using var d = Pdf.Open(f.Data); var sb = new StringBuilder(); int skip = 0, lines = 0;
            for (int i = 0; i < v.PageCount; i++)
            {
                job.Step(n + (double)i / v.PageCount, job.Files.Count, $"辨識第 {f.PageNo(i)} 頁"); if (v.PageCount > 1) sb.Append($"──── 第 {f.PageNo(i)} 頁 ────\n");
                var had = v.Text(i); if (had.Count(c => !char.IsWhiteSpace(c)) > 20) { skip++; sb.Append(had.TrimEnd()).Append("\n\n"); continue; } // 已經有文字的頁面不重複辨識
                using var b = v.Render(i, 220); var res = Platform.Ocr(b).GetAwaiter().GetResult(); lines += res.Count; foreach (var l in res) sb.Append(l.Text).Append('\n'); sb.Append('\n'); double z = v.Size(i).W / b.Width;
                // 3 Tr＝隱形文字：看不到，但可以搜尋和複製，原本的掃描畫面完全不動
                if (outp.V != "文字檔") Pdf.Stamp(d, d.Pages[i], (g, _, _) => { foreach (var l in res) { if (l.Text.Trim() == "" || l.W < 1 || l.H < 1) continue; double s = Math.Clamp(l.H * z * 0.85, 3, 200), tw = Txt.Width(g, l.Text, Fonts.Sans, s), kx = tw > 0 ? Math.Clamp(l.W * z / tw, 0.2, 5) : 1; var st = g.Save(); g.TranslateTransform(l.X * z, (l.Y + l.H * 0.85) * z); g.ScaleTransform(kx, 1); Txt.Draw(g, l.Text, Fonts.Sans, s, XBrushes.Black, 0, 0); g.Restore(st); } }, false, "3 Tr\n");
            }
            if (outp.V != "文字檔") job.Write($"{f.Name}_可搜尋.pdf", Pdf.Bytes(d)); if (outp.V != "可搜尋的 PDF") job.WriteText($"{f.Name}_文字.txt", sb.ToString().TrimEnd() + "\n");
            job.Notes.Add($"{(job.Files.Count > 1 ? f.Name + "：" : "")}辨識到 {lines} 行" + (skip > 0 ? $"，{skip} 頁原本就有文字" : ""));
        }
    }
}
