using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using SkiaSharp;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>講義變教學影片裡，每一頁自己的聲音和旁白文字。</summary>
public class LessonPage { public string? Audio; public string Script = ""; public int Kind; /* 0 匯入、1 錄音、2 朗讀 */ }
public class LessonSong { public string Path = ""; public int Repeat = 1; }

/// <summary>講義、簡報圖片逐頁配上聲音，做成影片和網頁有聲書。匯入格式和做法同「圖音合併工具」。</summary>
public class LessonTool : Tool
{
    public const int Rate = 48000, Fps = 30; const double Silent = 3;
    public static readonly string[] AudioExts = { ".mp3", ".wav", ".aac", ".ogg", ".m4a", ".flac" };
    readonly Choice mode, trans, tsec, delay, res, fit, q, voice; readonly Num speed; readonly Text title; readonly Check mp4, html; readonly string[] _voices = Platform.Voices();
    public readonly Dictionary<InputFile, LessonPage> Items = new(); public readonly List<LessonSong> Songs = new();
    public LessonPage Of(InputFile f) => Items.TryGetValue(f, out var p) ? p : Items[f] = new();
    public bool Bgm => mode.V == "背景音樂"; public event Action? ModeChanged; public string Voice => voice.V; public double Speed => speed.V / 100; public bool HasVoice => _voices.Length > 0;
    public LessonTool()
    {
        Id = "lesson"; Name = "講義變教學影片"; Cat = Cat.影片; Icon = "book-open-page-variant"; Input = In.Pages; EditorKind = "lesson"; Slow = false; Ordered = true; Desc = "PDF、圖片逐頁配聲音，輸出影片和有聲書"; Keys = "講義 簡報 教學影片 有聲書 繪本 圖音合併 錄音 旁白 朗讀 配音 mp4 html pdf ppt"; Tip = "放入講義後，在右邊替每一頁配上聲音。"; SampleNote = "影片先預覽前 40 秒，輸出時會做完整影片。";
        mode = Add(new Choice("合併模式", "一頁一段聲音", "背景音樂") { Segments = true, Hint = "一頁一段：每頁停留到那段聲音播完。背景音樂：音樂總長平均分給每一頁。" }); mode.Changed += () => ModeChanged?.Invoke();
        title = Add(new Text("書名（也是檔名）", "") { NoSave = true, Placeholder = "空白就用第一個檔案的名稱" });
        mp4 = Add(new Check("輸出 MP4 影片", true)); html = Add(new Check("輸出網頁有聲書（HTML）", true));
        trans = Add(new Choice("轉場效果", "淡入淡出", "直接切換", "向左滑動", "向右滑動", "縮放淡入", "百葉擦除") { Segments = false, When = () => mp4.V }); tsec = Add(new Choice("轉場時間", "1 秒", "0.5 秒", "1.5 秒", "2 秒") { Segments = true, When = () => mp4.V && trans.V != "直接切換" });
        delay = Add(new Choice("聲音延遲開始", "無延遲", "0.5 秒", "1 秒", "1.5 秒") { Segments = true, When = () => !Bgm });
        res = Add(new Choice("輸出解析度", "1080P", "2K", "4K") { Segments = true, When = () => mp4.V, Hint = "2K 較慢，4K 很慢" }); fit = Add(new Choice("頁面比例不同時", "完整顯示（留黑邊）", "裁滿畫面") { Segments = false, When = () => mp4.V }); q = Add(new Choice("畫質", "一般（建議）", "高畫質", "小檔案")); q.When = () => mp4.V;
        voice = Add(new Choice("朗讀聲音", _voices) { Segments = false }); speed = Add(new Num("朗讀速度", 100, 50, 200, 5, "%") { Hint = "改了之後，請在右邊重新產生聲音" });
    }
    static double Sec(Choice c) => double.TryParse(c.V.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
    public double Delay => Bgm ? 0 : Sec(delay);
    public (int W, int H) Size(bool small) => small ? (768, 432) : res.V == "4K" ? (3840, 2160) : res.V == "2K" ? (2560, 1440) : (1920, 1080);
    public override void FilesChanged(List<InputFile> f) { foreach (var x in Items.Keys.Where(x => !f.Contains(x)).ToList()) Items.Remove(x); foreach (var x in f) Of(x); }

    static readonly Dictionary<string, (long, double)> _dur = new();
    public static double Duration(string path)
    {
        long stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; lock (_dur) if (_dur.TryGetValue(path, out var v) && v.Item1 == stamp) return v.Item2;
        var m = Ff.Probe(path); if (!m.HasAudio || m.Duration <= 0) throw new UserError($"「{System.IO.Path.GetFileName(path)}」沒有聲音，請換一個檔案。"); lock (_dur) _dur[path] = (stamp, m.Duration); return m.Duration;
    }
    public override string? NotReady(List<InputFile> f)
    {
        if (!mp4.V && !html.V) return "請至少選一種要輸出的檔案。";
        try
        {
            if (Bgm) { if (Songs.Count == 0) return "背景音樂模式要有聲音檔，請在右邊匯入。"; foreach (var s in Songs) Duration(s.Path); }
            else for (int i = 0; i < f.Count; i++) { var p = Of(f[i]); if (p.Audio != null) Duration(p.Audio); else if (p.Script.Trim() != "") return $"第 {i + 1} 頁有旁白文字，但還沒有產生聲音。請按「產生這一頁」或「全部朗讀」。"; }
        }
        catch (UserError e) { return e.Message; }
        return null;
    }
    /// <summary>每一頁停留的秒數。</summary>
    public double[] Durations(List<InputFile> f)
    {
        if (Bgm) { double total = Songs.Sum(s => Duration(s.Path) * s.Repeat), each = total / Math.Max(1, f.Count); return f.Select(_ => each).ToArray(); }
        return f.Select(x => Delay + (Of(x).Audio is { } a ? Duration(a) : Silent)).ToArray();
    }
    public string Describe(List<InputFile> f)
    {
        if (f.Count == 0) return ""; try { var d = Durations(f); int missing = Bgm ? 0 : f.Count(x => Of(x).Audio == null); return $"共 {f.Count} 頁・影片總長約 {MediaInfo.Clock(d.Sum())}" + (missing > 0 ? $"・{missing} 頁沒有聲音（停留 3 秒）" : ""); } catch (UserError e) { return e.Message; }
    }

    public override void Run(Job job)
    {
        var f = job.Files; var durs = Durations(f); string name = title.V.Trim() != "" ? title.V.Trim() : System.Text.RegularExpressions.Regex.Replace(f[0].Name, @"_p\d+$", ""); var dir = Directory.CreateTempSubdirectory("ToolBox_").FullName;
        try
        {
            double total = durs.Sum(); bool both = mp4.V && html.V;
            if (mp4.V)
            {
                var (w, h) = Size(job.Preview); double len = job.Limit(total, 40); if (job.Preview) job.Sampled = true; var raw = System.IO.Path.Combine(dir, "a.raw"); bool audio = Sound(raw, f, durs, len, job);
                var a = new List<string> { "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{w}x{h}", "-r", Fps + "", "-i", "pipe:0" }; if (audio) a.AddRange(new[] { "-f", "s16le", "-ar", Rate + "", "-ac", "2", "-i", raw }); a.AddRange(new[] { "-map", "0:v" }); if (audio) a.AddRange(new[] { "-map", "1:a" });
                a.AddRange(new[] { "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709" }); a.AddRange(Ff.VideoCodec(".mp4", job.Preview ? 2 : q.V[0] == '高' ? 0 : q.V[0] == '小' ? 2 : 1, audio)); a.AddRange(new[] { "-t", Ff.N(len), job.NewPath(name + ".mp4") });
                Ff.Feed(a, s => Frames(s, f, durs, w, h, Math.Max(1, (int)Math.Round(len * Fps)), job, both ? 0.85 : 1), job.Ct);
            }
            if (html.V) { job.Step(mp4.V ? 0.85 : 0, 1, "製作網頁有聲書"); Book(job.NewPath(name + ".html"), name, f, durs, dir, job); }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        job.Notes.Add(Describe(f) + (mp4.V ? $"・影片 {Size(false).W}×{Size(false).H}" : ""));
    }

    // ───────── 聲音 ─────────
    /// <summary>把聲音解成 48kHz 雙聲道，最多寫 max 位元組。</summary>
    static long Copy(string path, Stream to, long max, CancellationToken ct)
    {
        using var p = Ff.Decode(new[] { "-i", path, "-map", "0:a:0", "-ac", "2", "-ar", Rate + "", "-f", "s16le", "pipe:1" }); using var reg = ct.Register(() => Ff.Kill(p)); var buf = new byte[1 << 16]; long n = 0; int k;
        while (n < max && (k = p.StandardOutput.BaseStream.Read(buf, 0, (int)Math.Min(buf.Length, max - n))) > 0) { to.Write(buf, 0, k); n += k; }
        Ff.Kill(p); ct.ThrowIfCancellationRequested(); return n;
    }
    static void Zero(Stream to, long n) { var z = new byte[1 << 16]; while (n > 0) { int k = (int)Math.Min(n, z.Length); to.Write(z, 0, k); n -= k; } }
    bool Sound(string path, List<InputFile> f, double[] durs, double len, Job job)
    {
        if (!Bgm && f.All(x => Of(x).Audio == null)) return false; static long Bytes(double s) => (long)Math.Round(s * Rate) * 4; long end = Bytes(len);
        using var o = File.Create(path);
        if (Bgm) { foreach (var s in Songs) for (int r = 0; r < s.Repeat && o.Length < end; r++) Copy(s.Path, o, end - o.Position, job.Ct); }
        else
        {
            double at = 0;
            for (int i = 0; i < f.Count && o.Position < end; i++)
            {
                job.Ct.ThrowIfCancellationRequested(); long stop = Math.Min(end, Bytes(at + durs[i]));
                if (Of(f[i]).Audio is { } a) { Zero(o, Math.Min(Bytes(at + Delay), stop) - o.Position); Copy(a, o, stop - o.Position, job.Ct); }
                Zero(o, stop - o.Position); at += durs[i];
            }
        }
        Zero(o, end - o.Position); return true;
    }

    // ───────── 畫面 ─────────
    SKBitmap Page(InputFile f, int w, int h)
    {
        var l = Img.Load(f.Path); using var src = l[0]; foreach (var x in l.Skip(1)) x.Dispose(); bool fill = fit.V[0] == '裁';
        float k = fill ? Math.Max(w / (float)src.Width, h / (float)src.Height) : Math.Min(w / (float)src.Width, h / (float)src.Height); int dw = Math.Max(1, (int)Math.Round(src.Width * k)), dh = Math.Max(1, (int)Math.Round(src.Height * k));
        using var small = dw * 2 < src.Width ? src.Resize(new SKImageInfo(dw, dh, src.ColorType, src.AlphaType), SKFilterQuality.High) : null;
        var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(b); c.Clear(SKColors.Black); float x0 = (w - dw) / 2f, y0 = (h - dh) / 2f;
        using var white = new SKPaint { Color = SKColors.White }; c.DrawRect(x0, y0, dw, dh, white); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; c.DrawBitmap(small ?? src, new SKRect(x0, y0, x0 + dw, y0 + dh), p); c.Flush(); return b;
    }
    void Frames(Stream to, List<InputFile> f, double[] durs, int w, int h, int n, Job job, double share)
    {
        var bounds = new double[durs.Length + 1]; for (int i = 0; i < durs.Length; i++) bounds[i + 1] = bounds[i] + durs[i];
        var cache = new Dictionary<int, SKBitmap>(); SKBitmap Get(int i) { if (cache.TryGetValue(i, out var b)) return b; foreach (var k in cache.Keys.Where(k => k < i - 1 || k > i + 1).ToList()) { cache[k].Dispose(); cache.Remove(k); } return cache[i] = Page(f[i], w, h); }
        using var work = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var canvas = new SKCanvas(work); var bytes = new byte[w * h * 4]; int shown = -1, seg = 0; double T = trans.V == "直接切換" ? 0 : Sec(tsec);
        try
        {
            for (int k = 0; k < n; k++)
            {
                if (k % 10 == 0) job.Step(share * k / n, 1, "製作影片"); else job.Ct.ThrowIfCancellationRequested();
                double t = k / (double)Fps; while (seg + 1 < f.Count && t >= bounds[seg + 1]) seg++;
                int a = -1; double p = 0;
                // 轉場以兩頁交界為中心
                for (int i = Math.Max(0, seg - 1); i <= seg && i + 1 < f.Count; i++) { double d = Math.Min(T, Math.Min(durs[i] * 0.8, durs[i + 1] * 0.8)), from = bounds[i + 1] - d / 2; if (d >= 0.05 && t >= from && t <= from + d) { a = i; p = (t - from) / d; break; } }
                if (a < 0) { if (shown != seg) { Marshal.Copy(Get(seg).GetPixels(), bytes, 0, bytes.Length); shown = seg; } }
                else { Join(canvas, Get(a), Get(a + 1), w, h, (float)Math.Clamp(p, 0, 1)); canvas.Flush(); Marshal.Copy(work.GetPixels(), bytes, 0, bytes.Length); shown = -1; }
                to.Write(bytes, 0, bytes.Length);
            }
        }
        finally { foreach (var b in cache.Values) b.Dispose(); }
    }
    void Join(SKCanvas c, SKBitmap a, SKBitmap b, int w, int h, float p)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * p)) }; c.Clear(SKColors.Black);
        switch (trans.V)
        {
            case "向左滑動": c.DrawBitmap(a, -w * p, 0); c.DrawBitmap(b, w - w * p, 0); break;
            case "向右滑動": c.DrawBitmap(a, w * p, 0); c.DrawBitmap(b, w * p - w, 0); break;
            case "縮放淡入": float z = 1 + p * 0.25f; c.DrawBitmap(a, new SKRect((w - w * z) / 2, (h - h * z) / 2, (w + w * z) / 2, (h + h * z) / 2)); c.DrawBitmap(b, 0, 0, paint); break;
            case "百葉擦除": c.DrawBitmap(a, 0, 0); c.Save(); c.ClipRect(new SKRect(0, 0, w, (float)Math.Round(h * p))); c.DrawBitmap(b, 0, 0); c.Restore(); break;
            default: c.DrawBitmap(a, 0, 0); c.DrawBitmap(b, 0, 0, paint); break;
        }
    }

    // ───────── 網頁有聲書 ─────────
    static string Template() { using var r = new StreamReader(Avalonia.Platform.AssetLoader.Open(new Uri("avares://ToolBox/assets/book.html"))); return r.ReadToEnd(); }
    /// <summary>MP3、M4A 直接放進網頁，其他格式先轉成 MP3。</summary>
    static string Audio(string path, string dir, CancellationToken ct)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant(); if (ext is not (".mp3" or ".m4a")) { var o = System.IO.Path.Combine(dir, Guid.NewGuid().ToString("N") + ".mp3"); Ff.Run(new[] { "-i", path, "-map", "0:a:0" }.Concat(Ff.AudioCodec("MP3", 128)).Append(o), ct); path = o; ext = ".mp3"; }
        return $"data:{(ext == ".m4a" ? "audio/mp4" : "audio/mpeg")};base64,{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }
    void Book(string output, string name, List<InputFile> f, double[] durs, string dir, Job job)
    {
        var pages = new List<object>();
        foreach (var x in f)
        {
            job.Ct.ThrowIfCancellationRequested(); var l = Img.Load(x.Path); using var src = l[0]; foreach (var y in l.Skip(1)) y.Dispose(); double k = Math.Min(1, 1024.0 / src.Width); int w = Math.Max(1, (int)Math.Round(src.Width * k)), h = Math.Max(1, (int)Math.Round(src.Height * k));
            using var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.White); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; c.DrawBitmap(src, new SKRect(0, 0, w, h), p); }
            var img = "data:image/jpeg;base64," + Convert.ToBase64String(Img.Encode(b, ".jpg", 88));
            if (Bgm) pages.Add(new { img, width = src.Width, height = src.Height });
            else { var a = Of(x).Audio; pages.Add(new { img, audio = a == null ? null : Audio(a, dir, job.Ct), duration = a == null ? Silent : Duration(a), width = src.Width, height = src.Height }); }
        }
        var data = new Dictionary<string, object> { ["mode"] = Bgm ? "bgm" : "pair", ["audioDelay"] = Delay, ["title"] = name, ["pages"] = pages, ["bgmTracks"] = Bgm ? Songs.Select(s => (object)new { audio = Audio(s.Path, dir, job.Ct), repeat = s.Repeat, duration = Duration(s.Path) }).ToList() : new List<object>() };
        if (Bgm) data["perPageDuration"] = durs[0];
        File.WriteAllText(output, Template().Replace("__BOOK_DATA__", JsonSerializer.Serialize(data)), new UTF8Encoding(false));
    }

    // ───────── 匯入 ─────────
    static readonly Encoding? Big5 = Code(); static Encoding? Code() { try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(950); } catch { return null; } }
    static bool IsPage(string p) => Img.IsImage(p) || p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
    public static bool IsSound(string p) => AudioExts.Contains(System.IO.Path.GetExtension(p).ToLowerInvariant());
    static string Unique(string dir, string name) { name = Units.SafeName(System.IO.Path.GetFileNameWithoutExtension(name)) + System.IO.Path.GetExtension(name).ToLowerInvariant(); var p = System.IO.Path.Combine(dir, name); for (int i = 2; File.Exists(p); i++) p = System.IO.Path.Combine(dir, $"{System.IO.Path.GetFileNameWithoutExtension(name)} ({i}){System.IO.Path.GetExtension(name)}"); return p; }
    public static string Natural(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\d+", m => m.Value.PadLeft(12, '0'));
    /// <summary>ZIP 解開、PDF 拆頁，分成頁面圖片和聲音檔。temp 傳回一個新的暫存資料夾。</summary>
    public static (List<string> Pages, List<string> Sounds) Expand(List<string> paths, Func<string> temp, List<string> errors, Func<string, string?> password)
    {
        var all = new List<string>();
        foreach (var p in paths)
        {
            if (!p.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { all.Add(p); continue; }
            try
            {
                using var z = ZipFile.Open(p, ZipArchiveMode.Read, Big5); var list = z.Entries.Where(e => e.Name != "" && !e.Name.StartsWith("._") && (IsPage(e.Name) || IsSound(e.Name))).ToList();
                if (list.Count > 2000 || list.Sum(e => e.Length) > 1L << 30) { errors.Add($"{System.IO.Path.GetFileName(p)}：壓縮檔太大（超過 2000 個檔案或 1 GB），請分批匯入。"); continue; }
                var dir = temp(); foreach (var e in list) { var o = Unique(dir, e.Name); e.ExtractToFile(o); WorkFile.Generated(o, System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(p))!, System.IO.Path.GetFileName(o))); all.Add(o); }
            }
            catch (Exception e) when (e is InvalidDataException or IOException) { errors.Add($"{System.IO.Path.GetFileName(p)}：無法解開這個壓縮檔。"); }
        }
        var pages = new List<string>(); var sounds = new List<string>();
        foreach (var p in all.OrderBy(x => Natural(System.IO.Path.GetFileName(x)), StringComparer.CurrentCulture))
        {
            if (Img.IsImage(p)) pages.Add(p); else if (IsSound(p)) sounds.Add(p);
            else if (p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) { try { pages.AddRange(Split(p, temp(), password)); } catch (Exception e) { errors.Add($"{System.IO.Path.GetFileName(p)}：{(e is UserError ? e.Message : "無法讀取（" + e.Message + "）")}"); } }
            else errors.Add($"{System.IO.Path.GetFileName(p)}：只能放圖片、PDF、聲音檔和 ZIP。");
        }
        return (pages, sounds);
    }
    static IEnumerable<string> Split(string pdf, string dir, Func<string, string?> password)
    {
        var raw = File.ReadAllBytes(pdf); PdfView v;
        try { v = new PdfView(raw); } catch (PasswordNeeded) { var pw = password(System.IO.Path.GetFileName(pdf)) ?? throw new UserError("需要密碼，沒有加入。"); v = new PdfView(raw, pw); }
        using (v)
        {
            var o = new List<string>(); var name = System.IO.Path.GetFileNameWithoutExtension(pdf);
            for (int i = 0; i < v.PageCount; i++)
            {
                var (pw, ph) = v.Size(i); double k = Math.Min(2, 3000 / Math.Max(pw, ph)); using var b = new SKBitmap(new SKImageInfo(Math.Max(1, (int)(pw * k)), Math.Max(1, (int)(ph * k)), SKColorType.Bgra8888, SKAlphaType.Premul)); b.Erase(SKColors.White); v.RenderTo(i, b.GetPixels(), b.Width, b.Height, b.RowBytes);
                var path = Unique(dir, $"{name}_p{i + 1:000}.jpg"); File.WriteAllBytes(path, Img.Encode(b, ".jpg", 92)); WorkFile.Generated(path, System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(pdf))!, System.IO.Path.GetFileName(path))); o.Add(path);
            }
            return o;
        }
    }
}
