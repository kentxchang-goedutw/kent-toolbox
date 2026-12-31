using PdfSharp.Drawing;
using SkiaSharp;
using ToolBox.Core;

namespace ToolBox.Tools;

public abstract class ImageTool : Tool
{
    protected ImageTool() { Cat = Cat.圖片; Input = In.Images; Slow = true; Samples = 6; SampleNote = "先預覽前面幾張，輸出時會處理全部。"; }
    /// <summary>存成和原本相同的格式；HEIC、GIF 等改存 JPG 或 PNG。</summary>
    protected static string ExtOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch { ".png" or ".gif" => ".png", ".webp" => ".webp", ".bmp" => ".bmp", _ => ".jpg" };
    public static byte[] Save(SKBitmap b, string ext, int q) => ext == ".jpg" ? PhotoBookTool.Jpg(b, q) : Img.Encode(b, ext, q);
}

public class ImageConvertTool : ImageTool
{
    readonly Choice fmt, size; readonly Num side, pct, q, kb; readonly Check limit; readonly Choice rename; readonly Text pre;
    public ImageConvertTool()
    {
        Id = "iconvert"; Name = "圖片轉檔、縮小"; Icon = "image-multiple"; Desc = "一次轉很多張，也能讀 iPhone 的 HEIC"; Keys = "jpg png webp heic bmp tiff 轉檔 壓縮 縮小 尺寸 大小 批次 KB 網站";
        fmt = Add(new Choice("轉成", "JPG", "PNG", "WebP", "BMP", "TIFF", "和原本一樣")); size = Add(new Choice("尺寸", "不改變", "最長邊", "百分比")); side = Add(new Num("最長邊", 1920, 50, 12000, 10, "像素") { When = () => size.V == "最長邊", Hint = "比這個小的照片不會放大" }); pct = Add(new Num("縮放", 50, 5, 400, 5, "%") { When = () => size.V == "百分比" });
        limit = Add(new Check("每張不超過指定大小") { When = Lossy }); kb = Add(new Num("每張最多", 500, 20, 20000, 10, "KB") { When = () => Lossy() && limit.V }); q = Add(new Num("畫質", 88, 30, 100, 2, "%") { When = () => Lossy() && !limit.V }); rename = Add(new Choice("檔名", "和原本一樣", "重新編號")); pre = Add(new Text("編號前面的字", "照片") { When = () => rename.V == "重新編號" });
    }
    bool Lossy() => fmt.V is "JPG" or "WebP" or "和原本一樣";
    public override void Run(Job job)
    {
        int i = 0; long before = 0; foreach (var f in job.Files)
        {
            job.Step(i++, job.Files.Count, f.Name); before += f.Size; string ext = fmt.V switch { "和原本一樣" => ExtOf(f.Path), "TIFF" => ".tif", _ => "." + fmt.V.ToLowerInvariant() }; var all = Img.Load(f.Path); int n = 0;
            foreach (var b0 in all)
            {
                double k = size.V == "最長邊" ? Math.Min(1, side.V / Math.Max(b0.Width, b0.Height)) : size.V == "百分比" ? pct.V / 100 : 1; using var b = k == 1 ? b0 : Scale(b0, k); if (b != b0) b0.Dispose(); var name = (rename.V == "重新編號" ? $"{pre.V}{i:000}" : f.Name) + (all.Count > 1 ? $"_{++n}" : "") + ext;
                if (ext == ".tif") Img.SaveTiff(job.NewPath(name), new[] { b.Copy() }, 300); else if (limit.V && Lossy() && ext is ".jpg" or ".webp" && limit.V) job.Write(name, Under(b, ext, (long)kb.V * 1024)); else job.Write(name, Save(b, ext, q.I));
            }
        }
        job.Notes.Add($"{Units.Size(before)} → {Units.Size(job.Outputs.Sum(o => new FileInfo(o).Length))}");
    }
    public static SKBitmap Scale(SKBitmap b, double k)
    {
        // 一次縮很多會有鋸齒，先每次縮一半
        var cur = b; while (k < 0.5) { var h = cur.Resize(new SKImageInfo(Math.Max(1, cur.Width / 2), Math.Max(1, cur.Height / 2), cur.ColorType, cur.AlphaType), SKFilterQuality.Medium); if (cur != b) cur.Dispose(); cur = h; k *= 2; } var r = cur.Resize(new SKImageInfo(Math.Max(1, (int)Math.Round(cur.Width * k)), Math.Max(1, (int)Math.Round(cur.Height * k)), cur.ColorType, cur.AlphaType), SKFilterQuality.High); if (cur != b) cur.Dispose(); return r;
    }
    /// <summary>先降畫質，還是太大才縮小尺寸。</summary>
    static byte[] Under(SKBitmap b, string ext, long max)
    {
        double k = 1; while (true) { using var s = k == 1 ? null : Scale(b, k); var u = s ?? b; int lo = 45, hi = 95; byte[]? best = null; while (lo <= hi) { int m = (lo + hi) / 2; var d = Save(u, ext, m); if (d.Length <= max) { best = d; lo = m + 1; } else hi = m - 1; } if (best != null) return best; if (Math.Max(u.Width, u.Height) < 80) return Save(u, ext, 45); k *= 0.8; }
    }
}

public class ImageMarkTool : ImageTool
{
    readonly Text text; readonly Choice font, bg; readonly Pos tp, lp; readonly Num size, op, ls, lo, q; readonly ColorOpt color; readonly FileOpt logo; readonly Check tile;
    public ImageMarkTool()
    {
        Id = "imark"; Name = "照片加校名、日期"; Icon = "watermark"; Desc = "一次替很多張照片加上文字或校徽"; Keys = "浮水印 校名 校徽 日期 批次 logo 署名 版權 拍攝"; Fonts.Init();
        text = Add(new Text("文字", "快樂國小　{拍照日期}", 2) { Append = true, Presets = new[] { ("拍照日期", "{拍照日期}"), ("民國日期", "{民國日期}"), ("檔名", "{檔名}") } }); tp = Add(new Pos("文字位置", 8) { When = T }); size = Add(new Num("文字大小", 4.5, 1, 20, 0.5, "%") { When = T, Hint = "佔照片短邊的比例" }); font = Add(new Choice("字型", Fonts.Names) { Segments = false, When = T }); color = Add(new ColorOpt("文字顏色", "#FFFFFF") { White = true, When = T }); bg = Add(new Choice("文字底色", "描邊", "半透明底", "沒有") { When = T }); op = Add(new Num("文字不透明度", 95, 10, 100, 5, "%") { When = T }); tile = Add(new Check("斜排鋪滿整張（防盜用）") { When = T });
        logo = Add(new FileOpt("校徽或圖片（可不放）")); lp = Add(new Pos("圖片位置", 2) { When = () => logo.V != null }); ls = Add(new Num("圖片大小", 14, 3, 100, 1, "%") { When = () => logo.V != null }); lo = Add(new Num("圖片不透明度", 90, 10, 100, 5, "%") { When = () => logo.V != null }); q = Add(new Num("畫質", 92, 50, 100, 2, "%"));
    }
    bool T() => text.V.Trim() != ""; public override string? NotReady(List<InputFile> f) => !T() && logo.V == null ? "請輸入文字，或選擇校徽圖片。" : null;
    public override void Run(Job job)
    {
        int i = 0, none = 0; foreach (var f in job.Files)
        {
            job.Step(i++, job.Files.Count, f.Name); using var b0 = Img.Load(f.Path)[0]; using var b = new SKBitmap(new SKImageInfo(b0.Width, b0.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); var t = text.V;
            if (t.Contains("日期}")) { var d = Exif.Read(File.ReadAllBytes(f.Path)).Taken; if (d == null) { none++; d = File.GetLastWriteTime(f.Path); } t = t.Replace("{拍照日期}", d.Value.ToString("yyyy/MM/dd")).Replace("{民國日期}", Units.RocDate(d.Value)); } t = t.Replace("{檔名}", f.Name);
            using (var c = new SKCanvas(b))
            {
                c.Clear(SKColors.Transparent); c.DrawBitmap(b0, 0, 0); int w = b.Width, h = b.Height; double s = Math.Min(w, h) * size.V / 100; if (logo.V != null) Overlay.DrawLogo(c, w, h, logo.V, lp.V, ls.V, lo.V);
                if (T()) { if (!tile.V) Overlay.DrawText(c, w, h, t, tp.V, s, font.V, color.V, bg.V, op.V); else { using var p = new SKPaint { Typeface = Fonts.Face(font.V), TextSize = (float)s, IsAntialias = true, Color = SKColor.Parse(color.V).WithAlpha((byte)(op.V * 2.55 * 0.4)) }; var one = t.Replace('\n', ' '); float tw = p.MeasureText(one) + (float)s * 3, d = MathF.Sqrt(w * w + h * h); c.Save(); c.Translate(w / 2f, h / 2f); c.RotateDegrees(-28); int r = 0; for (float y = -d / 2; y < d / 2; y += (float)s * 4, r++) for (float x = -d / 2 - (r % 2) * tw / 2; x < d / 2; x += tw) c.DrawText(one, x, y, p); c.Restore(); } }
            }
            job.Write(f.Name + "_標記" + ExtOf(f.Path), Save(b, ExtOf(f.Path), q.I));
        }
        if (none > 0) job.Notes.Add($"⚠ {none} 張照片沒有記錄拍照日期，改用檔案日期，請核對。");
    }
}

public class ImageHideTool : ImageTool, IRegions
{
    public bool Crop => false; public Dictionary<InputFile, List<Region>> Areas { get; } = new(); public string RegionHint => "拖曳框住要遮的地方，或按「自動找臉」"; public double? Ratio => null; public int Turn => 0; public event Action? LookChanged; readonly Choice style, shape; readonly Num k, q;
    public bool Round => shape.V == "圓形";
    public ImageHideTool()
    {
        Id = "ihide"; Name = "照片打馬賽克"; Icon = "eye-off"; EditorKind = "region"; Slow = false; Desc = "自動找臉，或自己框要遮的地方"; Keys = "馬賽克 模糊 塗黑 遮臉 個資 隱私 臉 姓名 學生"; Tip = "自動找臉可能漏掉側臉或太小的臉，請逐張檢查。";
        style = Add(new Choice("遮住的方式", "馬賽克", "模糊", "塗黑", "笑臉")); k = Add(new Num("強度", 50, 10, 100, 5, "%") { When = () => style.V is "馬賽克" or "模糊" }); shape = Add(new Choice("形狀", "圓形", "方形") { When = () => style.V != "笑臉", Hint = "套用到之後畫的範圍" }); q = Add(new Num("畫質", 92, 50, 100, 2, "%")); _ = LookChanged;
    }
    public override string? NotReady(List<InputFile> f) => f.All(x => !Areas.TryGetValue(x, out var a) || a.Count == 0) ? "請到「編輯」框出要遮住的地方。" : null;
    public override void FilesChanged(List<InputFile> f) { foreach (var x in Areas.Keys.Where(x => !f.Contains(x)).ToList()) Areas.Remove(x); }
    public override void Run(Job job)
    {
        int i = 0, skip = 0; foreach (var f in job.Files) { job.Step(i++, job.Files.Count, f.Name); if (!Areas.TryGetValue(f, out var a) || a.Count == 0) { skip++; continue; } using var b0 = Img.Load(f.Path)[0]; using var b = b0.Copy(SKColorType.Bgra8888); foreach (var r in a) Apply(b, r, style.V, k.V); job.Write(f.Name + "_遮蔽" + ExtOf(f.Path), Save(b, ExtOf(f.Path), q.I)); }
        if (skip > 0) job.Notes.Add($"⚠ {skip} 張沒有框任何範圍，沒有輸出。"); job.Notes.Add("輸出的照片無法還原遮住的內容，也沒有拍攝地點等資料。");
    }
    public static void Apply(SKBitmap b, Region r, string style, double strength)
    {
        var z = SKRectI.Intersect(new SKRectI(0, 0, b.Width, b.Height), new SKRectI((int)(r.X * b.Width), (int)(r.Y * b.Height), (int)Math.Ceiling((r.X + r.W) * b.Width), (int)Math.Ceiling((r.Y + r.H) * b.Height))); if (z.Width < 2 || z.Height < 2) return; using var c = new SKCanvas(b); var rect = new SKRect(z.Left, z.Top, z.Right, z.Bottom);
        if (style == "笑臉") { float s = Math.Max(rect.Width, rect.Height) * 1.12f, x = rect.MidX, y = rect.MidY; using var p = new SKPaint { IsAntialias = true, Color = new SKColor(255, 214, 90) }; c.DrawCircle(x, y, s / 2, p); p.Color = new SKColor(80, 56, 30); c.DrawCircle(x - s * 0.17f, y - s * 0.08f, s * 0.055f, p); c.DrawCircle(x + s * 0.17f, y - s * 0.08f, s * 0.055f, p); p.Style = SKPaintStyle.Stroke; p.StrokeWidth = s * 0.045f; p.StrokeCap = SKStrokeCap.Round; c.DrawArc(new SKRect(x - s * 0.2f, y - s * 0.12f, x + s * 0.2f, y + s * 0.24f), 20, 140, false, p); p.Style = SKPaintStyle.Fill; p.Color = new SKColor(255, 150, 130, 150); c.DrawCircle(x - s * 0.3f, y + s * 0.07f, s * 0.06f, p); c.DrawCircle(x + s * 0.3f, y + s * 0.07f, s * 0.06f, p); return; }
        c.Save(); if (r.Round) { using var path = new SKPath(); path.AddOval(rect); c.ClipPath(path, SKClipOperation.Intersect, true); } else c.ClipRect(rect);
        if (style == "塗黑") c.Clear(SKColors.Black);
        else
        {
            // 強度愈高，保留的格子愈少；最多 14 格，看不出五官
            int cells = (int)Math.Round(14 - 10 * strength / 100); double cell = Math.Max(Math.Min(z.Width, z.Height) / (double)Math.Max(3, cells), 2); int nw = Math.Max(1, (int)Math.Round(z.Width / cell)), nh = Math.Max(1, (int)Math.Round(z.Height / cell)); using var s = new SKBitmap(new SKImageInfo(nw, nh, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var src = new SKBitmap()) { b.ExtractSubset(src, z); var px = new SKColor[nw * nh]; for (int j = 0; j < nh; j++) for (int i = 0; i < nw; i++) { long R = 0, G = 0, B = 0; int n = 0; for (int y = j * z.Height / nh; y < Math.Max(j * z.Height / nh + 1, (j + 1) * z.Height / nh); y += Math.Max(1, z.Height / nh / 12)) for (int x = i * z.Width / nw; x < Math.Max(i * z.Width / nw + 1, (i + 1) * z.Width / nw); x += Math.Max(1, z.Width / nw / 12)) { var q = src.GetPixel(x, y); R += q.Red; G += q.Green; B += q.Blue; n++; } px[j * nw + i] = new SKColor((byte)(R / n), (byte)(G / n), (byte)(B / n)); } s.Pixels = px; }
            using var p = new SKPaint { FilterQuality = style == "模糊" ? SKFilterQuality.High : SKFilterQuality.None }; c.DrawBitmap(s, rect, p);
        }
        c.Restore();
    }
}

public class ImageCleanTool : ImageTool
{
    public ImageCleanTool() { Id = "iclean"; Name = "清除照片隱藏資料"; Icon = "map-marker-off"; Samples = 30; Desc = "去掉拍攝地點、時間、手機型號"; Keys = "exif gps 地點 位置 個資 隱私 定位 時間 相機"; Tip = "上傳學校網站前先清除，別人就查不到拍攝地點。"; Opts.Add(new Note("畫面不會重新壓縮，畫質和原本完全相同。HEIC 照片會轉成 JPG。")); }
    public override void Run(Job job)
    {
        int i = 0, gps = 0; var rows = new List<string>(); foreach (var f in job.Files)
        {
            job.Step(i++, job.Files.Count, f.Name); var d = File.ReadAllBytes(f.Path); var e = Exif.Read(d); if (e.Gps) gps++; var o = Exif.Strip(d); if (o != null) job.Write(f.Name + "_已清除" + Path.GetExtension(f.Path).ToLowerInvariant(), o); else { using var b = Img.Load(f.Path)[0]; job.Write(f.Name + "_已清除" + ExtOf(f.Path), Save(b, ExtOf(f.Path), 95)); }
            var l = new List<string>(); if (e.Place != null) l.Add("地點 " + e.Place); if (e.Taken != null) l.Add("時間 " + e.Taken.Value.ToString("yyyy/MM/dd HH:mm")); if (e.Camera != null) l.Add("機型 " + e.Camera); if (e.Author != null) l.Add("作者 " + e.Author); if (l.Count > 0 && rows.Count < 8) rows.Add($"「{f.Name}」原本有：{string.Join("、", l)}");
        }
        job.Notes.Add(gps > 0 ? $"⚠ 有 {gps} 張照片原本記錄了拍攝地點，已清除。" : "照片裡沒有拍攝地點，其他隱藏資料也已清除。"); job.Notes.AddRange(rows);
    }
}

public class CollageTool : ImageTool
{
    readonly Choice kind, ratio, fit, fmt; readonly Num cols, gap, round, width; readonly ColorOpt bg; readonly Text title; readonly Check num;
    public CollageTool()
    {
        Id = "collage"; Name = "照片拼貼、長圖"; Icon = "view-grid"; Slow = false; Ordered = true; Desc = "很多張排成一張，或接成長圖"; Keys = "拼貼 拼圖 長圖 合併 LINE 格子 相框 組圖"; Tip = "檔案旁邊的箭頭可以調整順序。";
        kind = Add(new Choice("排法", "格子拼貼", "直式長圖", "橫式長圖")); cols = Add(new Num("一列幾張", 0, 0, 12, 1, "張") { Hint = "0 是自動安排", When = () => kind.V[0] == '格' }); ratio = Add(new Choice("每格形狀", "4:3 橫式", "正方形", "3:4 直式", "16:9") { When = () => kind.V[0] == '格' }); fit = Add(new Choice("照片", "填滿格子", "完整顯示") { When = () => kind.V[0] == '格' }); title = Add(new Text("標題（可不填）")); num = Add(new Check("每張加上編號"));
        gap = Add(new Num("間隔", 2, 0, 10, 0.5, "%")); round = Add(new Num("圓角", 3, 0, 50, 1, "%")); bg = Add(new ColorOpt("底色", "#FFFFFF") { White = true }); width = Add(new Num("輸出寬度", 2400, 600, 8000, 100, "像素")); fmt = Add(new Choice("格式", "JPG", "PNG"));
    }
    public override void Run(Job job)
    {
        int n = job.Files.Count; double W = width.V, g = W * gap.V / 100; bool grid = kind.V[0] == '格', vert = kind.V[0] == '直'; var pic = job.Files.Select(f => { job.Ct.ThrowIfCancellationRequested(); using var b = Img.Load(f.Path)[0]; return Img.Fit(b, grid ? 2400 : 3000); }).ToList(); var box = new List<SKRect>(); double y0 = title.V.Trim() == "" ? g : W * 0.085 + g * 0.5, H;
        try
        {
            if (grid)
            {
                int c = cols.I > 0 ? Math.Min(cols.I, n) : n switch { 1 => 1, <= 4 => 2, <= 9 => 3, <= 16 => 4, _ => (int)Math.Ceiling(Math.Sqrt(n)) }, rows = (n + c - 1) / c; double r = ratio.V[0] switch { '正' => 1, '3' => 0.75, '1' => 16 / 9.0, _ => 4 / 3.0 }, cw = (W - g * (c + 1)) / c, ch = cw / r;
                for (int i = 0; i < n; i++) { int row = i / c, inRow = row == rows - 1 ? n - row * c : c; double off = (W - inRow * cw - (inRow - 1) * g) / 2, x = off + (i % c) * (cw + g), y = y0 + row * (ch + g); box.Add(new((float)x, (float)y, (float)(x + cw), (float)(y + ch))); } H = y0 + rows * (ch + g);
            }
            else if (vert) { double y = y0; foreach (var b in pic) { double w = W - g * 2, h = w * b.Height / b.Width; box.Add(new((float)g, (float)y, (float)(g + w), (float)(y + h))); y += h + g; } H = y; }
            else { double sum = pic.Sum(b => (double)b.Width / b.Height), h = (W - g * (n + 1)) / sum, x = g; foreach (var b in pic) { double w = h * b.Width / b.Height; box.Add(new((float)x, (float)y0, (float)(x + w), (float)(y0 + h))); x += w + g; } H = y0 + h + g; }
            double k = Math.Min(1, Math.Min(30000 / H, Math.Sqrt(150_000_000 / (W * H)))); if (k < 1) job.Notes.Add("照片很多，已自動縮小尺寸，避免檔案打不開。"); using var o = new SKBitmap(new SKImageInfo((int)(W * k), Math.Max(1, (int)(H * k)), SKColorType.Bgra8888, SKAlphaType.Opaque)); using var cv = new SKCanvas(o); cv.Clear(SKColor.Parse(bg.V)); cv.Scale((float)k); using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            bool dark = SKColor.Parse(bg.V) is var bc && bc.Red * 0.3 + bc.Green * 0.59 + bc.Blue * 0.11 < 140; if (title.V.Trim() != "") { using var t = new SKPaint { Typeface = Fonts.Face(Fonts.Round), IsAntialias = true, TextAlign = SKTextAlign.Center, TextSize = (float)(W * 0.045), Color = dark ? SKColors.White : new SKColor(67, 55, 95) }; while (t.MeasureText(title.V) > W * 0.94) t.TextSize *= 0.95f; cv.DrawText(title.V.Trim(), (float)W / 2, (float)(W * 0.062), t); }
            for (int i = 0; i < n; i++)
            {
                job.Step(i, n, "拼貼照片"); var r = box[i]; var b = pic[i]; float rr = (float)(Math.Min(r.Width, r.Height) * round.V / 100); cv.Save(); double s = grid && fit.V == "填滿格子" ? Math.Max(r.Width / b.Width, r.Height / b.Height) : Math.Min(r.Width / b.Width, r.Height / b.Height); float w = (float)(b.Width * s), h = (float)(b.Height * s); var dst = SKRect.Create(r.MidX - w / 2, r.MidY - h / 2, w, h); var clip = SKRect.Intersect(dst, r); using var path = new SKPath(); path.AddRoundRect(clip, rr, rr); cv.ClipPath(path, SKClipOperation.Intersect, true); cv.DrawBitmap(b, dst, p); cv.Restore();
                if (num.V) { float d = (float)Math.Min(W * 0.022, r.Height * 0.12); using var q = new SKPaint { IsAntialias = true, Color = new SKColor(123, 87, 194) }; cv.DrawCircle(clip.Left + d * 1.5f, clip.Top + d * 1.5f, d, q); q.Color = SKColors.White; q.Typeface = Fonts.Face(Fonts.Round); q.TextSize = d * 1.15f; q.TextAlign = SKTextAlign.Center; cv.DrawText((i + 1).ToString(), clip.Left + d * 1.5f, clip.Top + d * 1.9f, q); }
            }
            cv.Flush(); job.Write((title.V.Trim() != "" ? title.V : grid ? "照片拼貼" : "長圖") + "." + fmt.V.ToLowerInvariant(), Img.Encode(o, "." + fmt.V.ToLowerInvariant(), 92)); job.Notes.Add($"{n} 張照片，輸出 {o.Width} × {o.Height}");
        }
        finally { foreach (var b in pic) b.Dispose(); }
    }
}

public class CutoutTool : ImageTool
{
    readonly Choice mode, id, sheet; readonly ColorOpt bg, idbg; readonly FileOpt pic; readonly Num edge, zoom, up, right; readonly Check trim, line;
    // 名稱、寬、高（公釐）、頭頂到下巴占照片高度的比例、頭頂上方留白比例
    static readonly (string N, double W, double H, double Head, double Top)[] Sizes = { ("2 吋大頭（3.5×4.5，身分證、護照）", 35, 45, 0.755, 0.09), ("2 吋半身（4.2×4.7）", 42, 47, 0.52, 0.12), ("1 吋（2.5×3.5）", 25, 35, 0.60, 0.11) };
    public CutoutTool()
    {
        Id = "cutout"; Name = "人像去背、證件照"; Icon = "account-box"; Samples = 3; Desc = "去掉背景，或做成 1 吋、2 吋照片"; Keys = "去背 透明 證件照 大頭照 2吋 1吋 護照 識別證 背景 白底 藍底"; Tip = "適合清楚的人像。物品和動物去背效果有限。";
        mode = Add(new Choice("要做什麼", "背景變透明", "換底色", "換背景圖", "證件照")); bg = Add(new ColorOpt("背景顏色", "#FFFFFF") { White = true, When = () => mode.V == "換底色" }); pic = Add(new FileOpt("背景圖片") { When = () => mode.V == "換背景圖" }); trim = Add(new Check("裁掉四周空白") { When = () => mode.V == "背景變透明" });
        id = Add(new Choice("尺寸", Sizes.Select(s => s.N).ToArray()) { Segments = false, When = Id_ }); idbg = Add(new ColorOpt("背景顏色", "#FFFFFF") { White = true, When = Id_, Hint = "身分證和護照要用白色背景" }); zoom = Add(new Num("人像大小", 100, 50, 180, 1, "%") { When = Id_ }); up = Add(new Num("往上移", 0, -40, 40, 1, "%") { When = Id_ }); right = Add(new Num("往右移", 0, -40, 40, 1, "%") { When = Id_ }); sheet = Add(new Choice("輸出成", "單張照片", "4×6 相紙排滿", "A4 排滿") { When = Id_ }); line = Add(new Check("加上裁切線", true) { When = () => Id_() && sheet.V != "單張照片" });
        edge = Add(new Num("邊緣往內縮", 10, 0, 60, 5, "%") { Hint = "邊緣有原本的背景顏色時調大" });
    }
    bool Id_() => mode.V == "證件照"; public override string? NotReady(List<InputFile> f) => mode.V == "換背景圖" && pic.V == null ? "請選擇背景圖片。" : null;
    static readonly Dictionary<string, SKBitmap> Cache = new(); static readonly List<string> Order = new();
    static SKBitmap Get(string path, int shrink) { var k = $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}|{shrink}"; lock (Cache) { if (Cache.TryGetValue(k, out var c)) return c; using var b0 = Img.Load(path)[0]; using var b = Img.Fit(b0, 4000); var o = Vision.Cutout(b, shrink); Cache[k] = o; Order.Add(k); if (Order.Count > 6) { Cache.Remove(Order[0], out var old); Order.RemoveAt(0); old?.Dispose(); } return o; } }
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            job.Step(i++, job.Files.Count, f.Name + "　去背"); var c = Get(f.Path, edge.I); if (Id_()) { IdPhoto(job, f, c); continue; }
            if (mode.V == "背景變透明") { if (!trim.V) { job.Write(f.Name + "_去背.png", Img.Encode(c, ".png")); continue; } var z = Bounds(c); using var s = new SKBitmap(new SKImageInfo(z.Width, z.Height, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var cv = new SKCanvas(s)) { cv.Clear(SKColors.Transparent); cv.DrawBitmap(c, -z.Left, -z.Top); } job.Write(f.Name + "_去背.png", Img.Encode(s, ".png")); continue; }
            using var o = new SKBitmap(new SKImageInfo(c.Width, c.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var cv = new SKCanvas(o)) { cv.Clear(SKColor.Parse(bg.V)); if (mode.V == "換背景圖") { using var b = Img.Load(pic.V!)[0]; float k = Math.Max((float)o.Width / b.Width, (float)o.Height / b.Height); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; cv.DrawBitmap(b, SKRect.Create((o.Width - b.Width * k) / 2, (o.Height - b.Height * k) / 2, b.Width * k, b.Height * k), p); } cv.DrawBitmap(c, 0, 0); } job.Write(f.Name + "_換背景.jpg", Img.Encode(o, ".jpg", 95));
        }
        if (Id_()) job.Notes.Add("請核對頭部大小和位置。送件前請以該單位公布的規格為準。");
    }
    static unsafe SKRectI Bounds(SKBitmap b) { int l = b.Width, t = b.Height, r = -1, m = -1; byte* p = (byte*)b.GetPixels(); for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (p[y * b.RowBytes + x * 4 + 3] > 24) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); m = Math.Max(m, y); } if (r < 0) throw new UserError("找不到人像，請換一張人物比較清楚的照片。"); return new(l, t, r + 1, m + 1); }
    void IdPhoto(Job job, InputFile f, SKBitmap c)
    {
        var s = Sizes[Array.IndexOf(id.Items, id.V)]; var z = Bounds(c); using var white = new SKBitmap(new SKImageInfo(c.Width, c.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var v = new SKCanvas(white)) { v.Clear(SKColors.LightGray); v.DrawBitmap(c, 0, 0); }
        // 頭頂用去背的邊緣，下巴用找到的臉
        var face = Vision.Faces(white, 0.5f).OrderByDescending(r => r.Width * r.Height).FirstOrDefault(); double top, chin, cx; if (face.Width > 0) { top = HeadTop(c, face); chin = face.Bottom + face.Height * 0.02; cx = face.MidX; } else { top = z.Top; chin = top + z.Height * 0.45; cx = z.MidX; job.Notes.Add($"⚠ 「{f.Name}」找不到臉，請自己調整人像大小和位置。"); }
        const double dpi = 600; int W = (int)Math.Round(s.W / 25.4 * dpi), H = (int)Math.Round(s.H / 25.4 * dpi); double k = H * s.Head / (chin - top) * zoom.V / 100, mid = (top + chin) / 2, my = H * (s.Top + s.Head / 2) - H * up.V / 100, x = W / 2.0 + W * right.V / 100 - cx * k, y = my - mid * k; if (y + c.Height * k < H - 2 && z.Bottom >= c.Height - 3) job.Notes.Add($"⚠ 「{f.Name}」原本照片的身體不夠長，下方會有空白。");
        using var o = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var v = new SKCanvas(o)) { v.Clear(SKColor.Parse(idbg.V)); using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true }; v.DrawBitmap(c, SKRect.Create((float)x, (float)y, (float)(c.Width * k), (float)(c.Height * k)), p); } var tag = id.V.Split('（')[0].Replace(" ", ""); if (sheet.V == "單張照片") { job.Write($"{f.Name}_{tag}.jpg", Dpi(Img.Encode(o, ".jpg", 96), 600)); return; }
        bool a4 = sheet.V[0] == 'A'; double pw = a4 ? 210 : 152.4, ph = a4 ? 297 : 101.6, m = a4 ? 8 : 3, g = 2; if (!a4 && Fit(ph, pw) > Fit(pw, ph)) (pw, ph) = (ph, pw); int nx = N(pw, s.W), ny = N(ph, s.H); int N(double p, double e) => (int)((p - m * 2 + g) / (e + g)); int Fit(double a, double b) => N(a, s.W) * N(b, s.H); const double D = 400; double mm = D / 25.4;
        using var sh = new SKBitmap(new SKImageInfo((int)(pw * mm), (int)(ph * mm), SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var v = new SKCanvas(sh)) { v.Clear(SKColors.White); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; using var ln = new SKPaint { Color = new SKColor(150, 150, 150), StrokeWidth = 1.5f, Style = SKPaintStyle.Stroke }; double ox = (pw - nx * s.W - (nx - 1) * g) / 2, oy = (ph - ny * s.H - (ny - 1) * g) / 2; for (int j = 0; j < ny; j++) for (int i = 0; i < nx; i++) { var r = SKRect.Create((float)((ox + i * (s.W + g)) * mm), (float)((oy + j * (s.H + g)) * mm), (float)(s.W * mm), (float)(s.H * mm)); v.DrawBitmap(o, r, p); if (line.V) v.DrawRect(r, ln); } }
        job.Write($"{f.Name}_{tag}_{(a4 ? "A4" : "4x6")}.jpg", Dpi(Img.Encode(sh, ".jpg", 95), (int)D)); job.Notes.Add($"一張可印 {nx * ny} 張，列印時請選「實際大小」。");
    }
    /// <summary>頭髮最高的地方：從臉的上方往上找，直到人像結束。</summary>
    static unsafe double HeadTop(SKBitmap c, SKRect face) { byte* p = (byte*)c.GetPixels(); int l = Math.Clamp((int)(face.Left + face.Width * 0.2), 0, c.Width - 1), r = Math.Clamp((int)(face.Right - face.Width * 0.2), l, c.Width - 1); int y = Math.Clamp((int)face.MidY, 0, c.Height - 1); while (y > 0) { int n = 0; for (int x = l; x <= r; x++) if (p[(y - 1) * c.RowBytes + x * 4 + 3] > 128) n++; if (n < Math.Max(2, (r - l) * 0.12)) break; y--; } return Math.Min(y, face.Top); }
    /// <summary>寫入解析度，沖印和列印時才會是正確尺寸。</summary>
    static byte[] Dpi(byte[] j, int d) { for (int i = 2; i + 18 < j.Length && j[i] == 0xFF;) { int n = j[i + 2] << 8 | j[i + 3]; if (j[i + 1] == 0xE0 && j[i + 4] == 'J') { j[i + 11] = 1; j[i + 12] = j[i + 14] = (byte)(d >> 8); j[i + 13] = j[i + 15] = (byte)d; break; } i += 2 + n; } return j; }
}
