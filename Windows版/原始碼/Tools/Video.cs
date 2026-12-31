using System.Globalization;
using System.Text;
using ToolBox.Core;
using SkiaSharp;

namespace ToolBox.Tools;

/// <summary>影片工具共用的設定和小工具。</summary>
public abstract class VideoTool : Tool
{
    public const double Sec = 12;      // 預覽長度
    protected VideoTool() { Cat = Cat.影片; Input = In.Video; Samples = 2; Slow = true; SampleNote = "先預覽一小段，輸出時會處理完整影片。"; }
    protected static string N(double v) => Ff.N(v);
    protected static Choice Quality() => new("畫質", "一般（建議）", "高畫質", "小檔案");
    protected static int Q(Choice c) => c.V[0] switch { '高' => 0, '小' => 2, _ => 1 };
    /// <summary>可以直接放進 MP4、不用重新壓縮的影片。</summary>
    protected static bool Mp4Ready(MediaInfo m) => m.VCodec is "h264" or "hevc" && Path.GetExtension(m.Path).ToLowerInvariant() is not ".avi";
    protected static string[] Aud(MediaInfo m, string? af = null) => !m.HasAudio ? new[] { "-an" } : af == null && m.ACodec is "aac" or "mp3" ? new[] { "-map", "0:a:0", "-c:a", "copy" } : (af == null ? Array.Empty<string>() : new[] { "-af", af }).Concat(new[] { "-map", "0:a:0", "-c:a", "aac", "-b:a", "160k" }).ToArray();
}

public class VideoConvertTool : VideoTool
{
    readonly Choice fmt, q, size; readonly Check fast;
    public VideoConvertTool()
    {
        Id = "vconvert"; Name = "影片轉檔"; Icon = "video"; Desc = "MP4、MOV、AVI、WMV 等格式互轉"; Keys = "轉檔 mp4 mov avi mkv wmv webm mpg 格式 手機 iphone 投影 powerpoint"; Tip = "不確定要選哪一種時，選 MP4 就對了。";
        fmt = Add(new Choice("轉成", "MP4（最通用）", "MOV（Mac、iPhone）", "WMV（舊版 PowerPoint）", "AVI（舊電腦）", "MKV", "WebM（網頁）", "MPG（DVD 播放機）")); q = Add(Quality()); size = Add(new Choice("畫面大小", "和原本一樣", "最高 1080p", "最高 720p", "最高 480p"));
        fast = Add(new Check("能直接換格式就不重新壓縮", true) { Hint = "速度最快，畫質不變", When = () => fmt.V[..3] is "MP4" or "MOV" or "MKV" && size.V == "和原本一樣" });
    }
    public override void Run(Job job)
    {
        string ext = "." + new string(fmt.V.TakeWhile(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant(); int i = 0, kept = 0;
        foreach (var f in job.Files)
        {
            var m = f.Media!; double len = job.Limit(m.Duration, Sec); int n = i++; int max = size.V.Contains("1080") ? 1080 : size.V.Contains("720") ? 720 : size.V.Contains("480") ? 480 : 0; bool copy = fast.V && max == 0 && ext is ".mp4" or ".mov" or ".mkv" && fast.V && max == 0 && Mp4Ready(m);
            var a = new List<string> { "-t", N(len), "-i", m.Path, "-map", "0:V:0" };
            if (copy) { kept++; a.AddRange(new[] { "-c:v", "copy" }); if (m.VCodec == "hevc" && ext != ".mkv") a.AddRange(new[] { "-tag:v", "hvc1" }); a.AddRange(Aud(m)); if (ext != ".mkv") a.AddRange(new[] { "-movflags", "+faststart" }); }
            else
            {
                string vf = Ff.Clean(m); if (max > 0 && Math.Min(m.W, m.H) > max) vf += m.W >= m.H ? $",scale=-2:{max}" : $",scale={max}:-2"; if (ext == ".mpg") vf += ",fps=" + (Math.Abs(m.Fps - 25) < 0.5 ? "25" : "30000/1001"); else if (m.Fps > 61) vf += ",fps=60";
                a.AddRange(new[] { "-vf", vf }); if (m.HasAudio) a.AddRange(new[] { "-map", "0:a:0", "-ac", "2" }); a.AddRange(Ff.VideoCodec(ext, Q(q), m.HasAudio));
            }
            a.Add(job.NewPath(f.Name + ext)); job.Ff(a, len, n, job.Files.Count, f.Name);
        }
        if (kept > 0) job.Notes.Add($"{kept} 部影片直接換格式，畫質和原本完全相同。");
    }
}

public class Seg { public double A, B; public Seg(double a, double b) { A = a; B = b; } public double Len => B - A; }

/// <summary>在時間軸上標記片段的工具。</summary>
public interface ITimeline { List<Seg> Segs { get; } string SegHint { get; } bool Single { get; } }

static class Cuts
{
    /// <summary>依「留下／刪掉」算出要保留的片段。</summary>
    public static List<Seg> Keep(List<Seg> s, double dur, bool delete)
    {
        var l = s.Select(x => new Seg(Math.Clamp(Math.Min(x.A, x.B), 0, dur), Math.Clamp(Math.Max(x.A, x.B), 0, dur))).Where(x => x.Len > 0.04).ToList(); if (!delete) return l.Count == 0 ? new() { new(0, dur) } : l;
        var o = new List<Seg>(); double at = 0; foreach (var x in l.OrderBy(x => x.A)) { if (x.A - at > 0.04) o.Add(new(at, x.A)); at = Math.Max(at, x.B); } if (dur - at > 0.04) o.Add(new(at, dur)); return o;
    }
    /// <summary>預覽很長的片段時，只接每段的頭尾，讓老師先聽、先看接點。</summary>
    public static List<Clip> Clips(Job job, IEnumerable<Clip> all, double edge)
    {
        var l = all.ToList(); if (!job.Preview || l.Sum(c => c.Len) <= edge * 4) return l; var o = new List<Clip>(); if (l.Count > 12) l = l.Take(12).ToList(); job.Sampled = true;
        foreach (var c in l) if (c.Len > edge * 2 + 1) { o.Add(c with { Len = edge }); o.Add(c with { Start = c.Start + c.Len - edge, Len = edge }); } else o.Add(c); return o;
    }
}

public class VideoTrimTool : VideoTool, ITimeline
{
    public List<Seg> Segs { get; } = new(); public string SegHint => mode.V[0] == '留' ? "拖曳框出要留下的片段，可以框很多段" : "拖曳框出要刪掉的片段，可以框很多段"; public bool Single => false;
    readonly Choice mode, output, q; readonly Check fade;
    public VideoTrimTool()
    {
        Id = "vtrim"; Name = "影片剪切"; Icon = "content-cut"; EditorKind = "timeline"; MaxFiles = 1; Desc = "留下要的片段，或刪掉中間一段"; Keys = "剪輯 剪接 裁 片段 刪除 開頭 結尾 分割"; SampleNote = "預覽只接上每段的開頭和結尾 3 秒，方便檢查接點。輸出時會是完整片段。";
        mode = Add(new Choice("框起來的片段", "留下", "刪掉")); output = Add(new Choice("輸出成", "接成一部", "每段一個檔")); fade = Add(new Check("每段頭尾淡入淡出")); q = Add(Quality());
    }
    public override string? NotReady(List<InputFile> f) => Segs.Count == 0 ? "請到「編輯」，在時間軸上拖曳，框出片段。" : Cuts.Keep(Segs, f[0].Media!.Duration, mode.V == "刪掉").Count == 0 ? "整部影片都被刪掉了，請留下一些片段。" : null;
    public override void FilesChanged(List<InputFile> f) { if (f.Count == 0) Segs.Clear(); else Segs.RemoveAll(s => s.A >= f[0].Media!.Duration); }
    public override void Run(Job job)
    {
        var f = job.Files[0]; var m = f.Media!; var keep = Cuts.Keep(Segs, m.Duration, mode.V == "刪掉"); var clips = keep.Select(s => new Clip(m, s.A, s.Len)).ToList(); var codec = Ff.VideoCodec(".mp4", Q(q), true); double fd = fade.V ? 0.5 : 0; int w = Ff.Even(m.W), h = Ff.Even(m.H);
        if (output.V == "接成一部") { Ff.Join(Cuts.Clips(job, clips, 3), w, h, m.Fps, "黑邊", codec, job.NewPath(f.Name + "_剪輯.mp4"), job.Ct, p => job.Step(p, 1, "剪接影片"), fd); }
        else { if (job.Preview && clips.Count > 3) { clips = clips.Take(3).ToList(); job.Sampled = true; } for (int i = 0; i < clips.Count; i++) { int k = i; Ff.Join(Cuts.Clips(job, new[] { clips[i] }, 3), w, h, m.Fps, "黑邊", codec, job.NewPath($"{f.Name}_片段{i + 1:00}.mp4"), job.Ct, p => job.Step(k + p, clips.Count, $"第 {k + 1} 段"), fd); } }
        job.Notes.Add($"共 {keep.Count} 段，完整長度 {MediaInfo.Clock(keep.Sum(s => s.Len))}");
    }
}

public class VideoMergeTool : VideoTool
{
    readonly Choice size, fit, q, join; readonly Text name;
    public VideoMergeTool()
    {
        Id = "vmerge"; Name = "影片合併"; Icon = "filmstrip-box-multiple"; MinFiles = 2; Ordered = OneOutput = true; Slow = false; Desc = "不同尺寸、格式也能接成一部"; Keys = "合併 串接 接起來 剪輯"; Tip = "檔案旁邊的箭頭可以調整先後順序。"; SampleNote = "預覽只接上每部的開頭和結尾 2 秒，輸出時會是完整影片。";
        size = Add(new Choice("畫面大小", "和第一部一樣", "橫式 1920×1080", "橫式 1280×720", "直式 1080×1920", "方形 1080×1080")); fit = Add(new Choice("比例不同時", "黑邊", "模糊背景", "裁滿")); join = Add(new Choice("接在一起的地方", "直接接", "淡出再淡入")); q = Add(Quality()); name = Add(new Text("檔名", "影片合併"));
    }
    public override void Run(Job job)
    {
        var m = job.Files[0].Media!; int w = Ff.Even(m.W), h = Ff.Even(m.H); var x = System.Text.RegularExpressions.Regex.Match(size.V, @"(\d+)×(\d+)"); if (x.Success) { w = int.Parse(x.Groups[1].Value); h = int.Parse(x.Groups[2].Value); }
        double total = job.Files.Sum(f => f.Media!.Duration), fps = Math.Clamp(job.Files.Max(f => f.Media!.Fps), 24, 60);
        Ff.Join(Cuts.Clips(job, job.Files.Select(f => new Clip(f.Media!, 0, f.Media!.Duration)), 2), w, h, fps, fit.V, Ff.VideoCodec(".mp4", Q(q), true), job.NewPath((name.V.Trim() == "" ? "影片合併" : name.V) + ".mp4"), job.Ct, p => job.Step(p, 1, "合併影片"), join.V == "直接接" ? 0 : 0.6);
        job.Notes.Add($"{job.Files.Count} 部影片，完整長度 {MediaInfo.Clock(total)}，畫面 {w}×{h}");
    }
}

public class VideoAudioTool : VideoTool
{
    readonly Choice fmt, rate;
    public VideoAudioTool()
    {
        Id = "vaudio"; Name = "取出影片聲音"; Icon = "music-box"; Samples = 3; Desc = "把影片的聲音存成 MP3 等格式"; Keys = "抽出 匯出 音樂 mp3 wav 聲音 音軌";
        fmt = Add(new Choice("聲音格式", Ff.AudioFormats)); rate = Add(new Choice("音質", "一般（192k）", "最好（320k）", "檔案小（96k）") { When = () => fmt.V is not ("WAV" or "FLAC") });
    }
    public override string? NotReady(List<InputFile> f) => f.FirstOrDefault(x => !x.Media!.HasAudio) is { } b ? $"「{b.Name}」沒有聲音，請先移除。" : null;
    public override void Run(Job job) => AudioConvertTool.Convert(job, fmt.V, rate.V);
}

public class VideoCompressTool : VideoTool
{
    readonly Num mb; readonly Choice size;
    public VideoCompressTool()
    {
        Id = "vcompress"; Name = "影片縮小"; Icon = "zip-box"; Samples = 1; Desc = "指定要縮到幾 MB，方便寄信、上傳"; Keys = "壓縮 變小 MB 大小 寄信 email 上傳 LINE 容量"; Tip = "Gmail 附件上限是 25 MB。";
        mb = Add(new Num("縮到", 24, 1, 2000, 1, "MB")); size = Add(new Choice("畫面大小", "自動（建議）", "和原本一樣", "最高 720p", "最高 480p"));
    }
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; long goal = (long)(mb.V * 1048576); if (f.Size <= goal && Path.GetExtension(m.Path).ToLowerInvariant() == ".mp4") { job.Notes.Add($"「{f.Name}」本來就小於 {mb.V} MB，直接複製。"); File.Copy(m.Path, job.NewPath(f.Name + "_縮小.mp4")); continue; }
            double total = goal * 8 * 0.965 / m.Duration, ab = !m.HasAudio ? 0 : total > 900_000 ? 128_000 : total > 350_000 ? 96_000 : total > 160_000 ? 64_000 : 40_000, vb = total - ab;
            if (vb < 45_000) throw new UserError($"「{f.Name}」長 {MediaInfo.Clock(m.Duration)}，沒辦法縮到 {mb.V} MB。\n請把目標改成 {Math.Ceiling((45_000 + 40_000) * m.Duration / 8 / 1048576 / 0.965)} MB 以上，或先用「影片剪切」剪短。");
            vb = Math.Min(vb, 12_000_000); double fps = Math.Min(m.Fps, vb < 250_000 ? 20 : 30); int shortSide = Math.Min(m.W, m.H), to = size.V.Contains("720") ? 720 : size.V.Contains("480") ? 480 : shortSide;
            // 依照每秒能用的資料量挑畫面大小，寧可小一點也不要滿是馬賽克
            if (size.V[0] == '自') foreach (var s in new[] { shortSide, 1080, 720, 540, 480, 360, 240 }) { if (s > shortSide) continue; to = s; double px = (double)s * s * Math.Max(m.W, m.H) / shortSide; if (vb / (px * fps) >= 0.045) break; }
            to = Math.Min(to, shortSide); double len = job.Limit(m.Duration, Sec); string log = Path.Combine(job.OutDir, ".pass" + n), o = job.NewPath(f.Name + "_縮小.mp4"), vf = Ff.Clean(m) + (to < shortSide ? m.W >= m.H ? $",scale=-2:{Ff.Even(to)}" : $",scale={Ff.Even(to)}:-2" : "") + $",fps={N(fps)}";
            try
            {
                for (int t = 0; ; t++)
                {
                    string[] v = { "-t", N(len), "-i", m.Path, "-map", "0:V:0", "-vf", vf, "-c:v", "libx264", "-preset", "medium", "-b:v", ((long)vb).ToString(), "-maxrate", ((long)(vb * 2)).ToString(), "-bufsize", ((long)(vb * 4)).ToString(), "-pix_fmt", "yuv420p", "-passlogfile", log };
                    job.Ff(v.Concat(new[] { "-pass", "1", "-an", "-f", "null", "-" }), len, n * 2, job.Files.Count * 2, "分析影片"); job.Ff(v.Concat(new[] { "-pass", "2" }).Concat(m.HasAudio ? new[] { "-map", "0:a:0", "-c:a", "aac", "-b:a", ((long)ab).ToString(), "-ac", ab < 90_000 ? "1" : "2" } : new[] { "-an" }).Concat(new[] { "-movflags", "+faststart", o }), len, n * 2 + 1, job.Files.Count * 2, "縮小影片");
                    double z = new FileInfo(o).Length; if (job.Sampled || z <= goal || t >= 2) break; vb *= goal / z * 0.97;
                }
            }
            finally { foreach (var x in Directory.GetFiles(job.OutDir, ".pass" + n + "*")) File.Delete(x); }
            job.Notes.Add($"「{f.Name}」{Units.Size(f.Size)} → {(job.Sampled ? "約 " + Units.Size((long)Math.Min(goal, (vb + ab) * m.Duration / 8 / 0.965)) : Units.Size(new FileInfo(o).Length))}，畫面{(to < shortSide ? $"縮成 {to}p" : "大小不變")}");
        }
    }
}

/// <summary>可以在畫面上框選範圍的工具。座標是 0–1 的比例。</summary>
public class Region { public double X, Y, W = 1, H = 1; public bool Round; public Region Copy() => (Region)MemberwiseClone(); public bool Full => X < 0.002 && Y < 0.002 && W > 0.996 && H > 0.996; }
public interface IRegions { bool Crop { get; } Dictionary<InputFile, List<Region>> Areas { get; } string RegionHint { get; } double? Ratio { get; } int Turn { get; } event Action? LookChanged; }

public class VideoShapeTool : VideoTool, IRegions
{
    public bool Crop => true; public Dictionary<InputFile, List<Region>> Areas { get; } = new(); public string RegionHint => "拖曳框線，框住要留下的畫面。不裁切就不用動。"; public double? Ratio => null; public int Turn => Deg; public event Action? LookChanged;
    readonly Choice rot, shape, fit, q; readonly Check flip; int Deg => rot.V[0] switch { '右' => 90, '左' => 270, '1' => 180, _ => 0 };
    public VideoShapeTool()
    {
        Id = "vshape"; Name = "轉正、裁切、直橫互換"; Icon = "crop-rotate"; EditorKind = "region"; MaxFiles = 1; Desc = "拍歪的轉正，直式橫式互換"; Keys = "旋轉 轉正 裁切 直式 橫式 短影音 shorts reels 方形 黑邊 鏡像 左右相反";
        rot = Add(new Choice("旋轉", "不轉", "右轉 90°", "左轉 90°", "180°")); flip = Add(new Check("左右相反（鏡像）")); shape = Add(new Choice("改成", "維持裁切後的比例", "橫式 16:9", "直式 9:16", "方形 1:1")); fit = Add(new Choice("空出來的地方", "模糊背景", "黑邊", "裁滿") { When = () => shape.V[0] != '維' }); q = Add(Quality()); rot.Changed += () => LookChanged?.Invoke();
    }
    public override string? NotReady(List<InputFile> f) => Deg == 0 && !flip.V && shape.V[0] == '維' && (!Areas.TryGetValue(f[0], out var a) || a.Count == 0 || a[0].Full) ? "請選擇旋轉、改比例，或到「編輯」框出要留下的畫面。" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; var m = f.Media!; double len = job.Limit(m.Duration, Sec); int w = Ff.Even(m.W), h = Ff.Even(m.H); var vf = new StringBuilder(Ff.Clean(m)); if (Deg == 90) vf.Append(",transpose=1"); if (Deg == 270) vf.Append(",transpose=2"); if (Deg == 180) vf.Append(",hflip,vflip"); if (Deg is 90 or 270) (w, h) = (h, w);
        if (Areas.TryGetValue(f, out var a) && a.Count > 0 && !a[0].Full) { var r = a[0]; int x = (int)(r.X * w) & ~1, y = (int)(r.Y * h) & ~1, cw = Math.Min(w - x, Ff.Even(r.W * w)), ch = Math.Min(h - y, Ff.Even(r.H * h)); vf.Append($",crop={cw}:{ch}:{x}:{y}"); (w, h) = (cw, ch); }
        if (flip.V) vf.Append(",hflip"); if (shape.V[0] != '維') { int s = Math.Clamp(Ff.Even(Math.Min(m.W, m.H)), 480, 1080), l = Ff.Even(s * 16 / 9.0); (w, h) = shape.V[0] == '橫' ? (l, s) : shape.V[0] == '直' ? (s, l) : (s, s); vf.Append("," + Ff.FitTo(w, h, fit.V, "s")); }
        var c = new List<string> { "-t", N(len), "-i", m.Path, "-filter_complex", $"[0:V:0]{vf}[v]", "-map", "[v]" }; if (m.HasAudio) c.AddRange(new[] { "-map", "0:a:0" }); c.AddRange(Ff.VideoCodec(".mp4", Q(q), m.HasAudio)); c.Add(job.NewPath(f.Name + "_調整.mp4")); job.Ff(c, len, 0, 1, f.Name); job.Notes.Add($"輸出畫面 {w}×{h}");
    }
}

public class VideoMusicTool : VideoTool
{
    readonly Choice mode; readonly FileOpt music; readonly Num vol, mvol; readonly Check loop, fade;
    public VideoMusicTool()
    {
        Id = "vmusic"; Name = "靜音、換配樂、調音量"; Icon = "volume-high"; Desc = "換掉或加上背景音樂，畫質不變"; Keys = "靜音 無聲 配樂 背景音樂 音量 大聲 小聲 bgm";
        mode = Add(new Choice("要做什麼", "加上配樂", "換成配樂", "調整音量", "變成靜音")); music = Add(new FileOpt("配樂") { Kind = "聲音", When = () => mode.V.Contains("配樂") }); mvol = Add(new Num("配樂音量", 35, 0, 200, 5, "%") { When = () => mode.V.Contains("配樂") });
        vol = Add(new Num("原本聲音", 100, 0, 400, 5, "%") { When = () => mode.V is "加上配樂" or "調整音量" }); loop = Add(new Check("配樂不夠長就重複播放", true) { When = () => mode.V.Contains("配樂") }); fade = Add(new Check("配樂開頭淡入、結尾淡出", true) { When = () => mode.V.Contains("配樂") });
    }
    public override string? NotReady(List<InputFile> f) => mode.V.Contains("配樂") && music.V == null ? "請先選擇配樂的聲音檔。" : mode.V == "調整音量" && f.Any(x => !x.Media!.HasAudio) ? "影片沒有聲音，不能調整音量。" : null;
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; double len = job.Limit(m.Duration, Sec); var a = new List<string> { "-t", N(len), "-i", m.Path }; bool mu = mode.V.Contains("配樂"); if (mu) { if (loop.V) a.AddRange(new[] { "-stream_loop", "-1" }); a.AddRange(new[] { "-i", music.V! }); }
            string F(string s) => fade.V ? $"{s},afade=t=in:d={N(Math.Min(1, len / 4))},afade=t=out:st={N(Math.Max(0, len - 2.5))}:d={N(Math.Min(2.5, len / 2))}" : s;
            if (mu)
            {
                var bg = F($"[1:a:0]aresample=48000,aformat=channel_layouts=stereo,apad,atrim=duration={N(len)},volume={N(mvol.V / 100)}");
                a.AddRange(new[] { "-filter_complex", mode.V == "加上配樂" && m.HasAudio ? $"[0:a:0]aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo,apad,atrim=duration={N(len)},volume={N(vol.V / 100)}[o];{bg}[b];[o][b]amix=inputs=2:normalize=0,alimiter=limit=0.97:level=0[a]" : bg + "[a]", "-map", "0:V:0", "-map", "[a]" });
            }
            else { a.AddRange(new[] { "-map", "0:V:0" }); if (mode.V == "調整音量") a.AddRange(new[] { "-map", "0:a:0", "-af", $"volume={N(vol.V / 100)},alimiter=limit=0.97:level=0" }); }
            bool audio = mode.V != "變成靜音"; if (Mp4Ready(m)) { a.AddRange(new[] { "-c:v", "copy" }); if (m.VCodec == "hevc") a.AddRange(new[] { "-tag:v", "hvc1" }); a.AddRange(audio ? new[] { "-c:a", "aac", "-b:a", "192k" } : new[] { "-an" }); a.AddRange(new[] { "-movflags", "+faststart" }); } else { a.AddRange(new[] { "-vf", Ff.Clean(m) }); a.AddRange(Ff.VideoCodec(".mp4", 0, audio)); }
            a.AddRange(new[] { "-t", N(len), job.NewPath($"{f.Name}_{(mode.V == "變成靜音" ? "靜音" : mu ? "配樂" : "音量")}.mp4") }); job.Ff(a, len, n, job.Files.Count, f.Name);
        }
        if (mode.V.Contains("配樂")) job.Notes.Add("要公開的影片，請確認配樂可以合法使用。");
    }
}

public class VideoMarkTool : VideoTool
{
    readonly Text text; readonly FileOpt logo; readonly Pos tp, lp; readonly Num ts, ls, lo, secs; readonly ColorOpt tc; readonly Choice font, when, bg, q;
    public VideoMarkTool()
    {
        Id = "vmark"; Name = "影片加標題、浮水印"; Icon = "watermark"; Desc = "放上校名、標題文字或校徽"; Keys = "標題 文字 浮水印 校徽 logo 校名 署名 版權"; Fonts.Init();
        text = Add(new Text("文字", "快樂國小", 2)); tp = Add(new Pos("文字位置", 7) { When = HasText }); ts = Add(new Num("文字大小", 6, 2, 20, 0.5, "%") { When = HasText, Hint = "佔畫面高度的比例" }); font = Add(new Choice("字型", Fonts.Names) { When = HasText, Segments = false }); tc = Add(new ColorOpt("文字顏色", "#FFFFFF") { When = HasText, White = true }); bg = Add(new Choice("文字底色", "描邊", "半透明底", "沒有") { When = HasText });
        when = Add(new Choice("文字出現時間", "整部影片", "只在開頭") { When = HasText }); secs = Add(new Num("開頭幾秒", 5, 1, 60, 1, "秒") { When = () => HasText() && when.V == "只在開頭" }); logo = Add(new FileOpt("校徽或圖片（可不放）")); lp = Add(new Pos("圖片位置", 2) { When = () => logo.V != null }); ls = Add(new Num("圖片大小", 14, 3, 100, 1, "%") { When = () => logo.V != null, Hint = "佔畫面高度的比例" }); lo = Add(new Num("圖片不透明度", 85, 10, 100, 5, "%") { When = () => logo.V != null }); q = Add(Quality());
    }
    bool HasText() => text.V.Trim() != "";
    public override string? NotReady(List<InputFile> f) => !HasText() && logo.V == null ? "請輸入文字，或選擇校徽圖片。" : null;
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++, w = Ff.Even(m.W), h = Ff.Even(m.H); double len = job.Limit(m.Duration, Sec); string dir = Directory.CreateTempSubdirectory("ToolBox_").FullName, o = job.NewPath(f.Name + "_標題.mp4");
            try
            {
                var a = new List<string> { "-t", N(len), "-i", m.Path }; var g = new StringBuilder($"[0:V:0]{Ff.Clean(m)}[v0]"); int k = 0;
                void Over(SKBitmap b, string opt) { using (b) File.WriteAllBytes(Path.Combine(dir, k + ".png"), Img.Encode(b, ".png")); a.AddRange(new[] { "-i", Path.Combine(dir, k + ".png") }); g.Append($";[{k + 1}:v]format=rgba[p{k}];[v{k}][p{k}]overlay=0:0{opt}[v{k + 1}]"); k++; }
                if (logo.V != null) Over(Overlay.Logo(w, h, logo.V, lp.V, ls.V, lo.V), ""); if (HasText()) Over(Overlay.Text(w, h, text.V, tp.V, h * ts.V / 100, font.V, tc.V, bg.V), when.V == "只在開頭" ? $":enable='lt(t,{N(secs.V)})'" : "");
                a.AddRange(new[] { "-filter_complex", g + $";[v{k}]format=yuv420p[v]", "-map", "[v]" }); if (m.HasAudio) a.AddRange(new[] { "-map", "0:a:0" }); a.AddRange(Ff.VideoCodec(".mp4", Q(q), m.HasAudio)); a.Add(o); job.Ff(a, len, n, job.Files.Count, f.Name);
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

/// <summary>畫字時，字型沒有的字（罕用字、表情符號）自動換成有的字型。</summary>
public static class Skt
{
    static IEnumerable<(string S, SKTypeface? F)> Runs(string s, SKPaint p)
    {
        if (p.ContainsGlyphs(s)) { yield return (s, null); yield break; } var sans = Fonts.Face(Fonts.Sans); var cur = new StringBuilder(); SKTypeface? at = null;
        foreach (var r in s.EnumerateRunes()) { var c = r.ToString(); SKTypeface? f = p.ContainsGlyphs(c) ? null : sans.ContainsGlyphs(c) ? sans : SKFontManager.Default.MatchCharacter(r.Value) ?? sans; if (r.Value is 0xFE0F or 0x200D) continue; if (cur.Length > 0 && f?.FamilyName != at?.FamilyName) { yield return (cur.ToString(), at); cur.Clear(); } at = f; cur.Append(c); } if (cur.Length > 0) yield return (cur.ToString(), at);
    }
    public static float Width(string s, SKPaint p) { float w = 0; var o = p.Typeface; foreach (var (t, f) in Runs(s, p).ToList()) { p.Typeface = f ?? o; w += p.MeasureText(t); p.Typeface = o; } return w; }
    /// <summary>從左邊 x 開始畫。</summary>
    public static void Draw(SKCanvas c, string s, float x, float y, SKPaint p) { var o = p.Typeface; foreach (var (t, f) in Runs(s, p).ToList()) { p.Typeface = f ?? o; c.DrawText(t, x, y, p); x += p.MeasureText(t); p.Typeface = o; } }
}

/// <summary>在透明圖上畫文字或圖片，影片和照片的浮水印、字幕都用這裡。</summary>
public static class Overlay
{
    static SKBitmap New(int w, int h) => new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
    public static SKBitmap Logo(int w, int h, string path, int pos, double pct, double opacity) { var o = New(w, h); using var c = new SKCanvas(o); c.Clear(SKColors.Transparent); DrawLogo(c, w, h, path, pos, pct, opacity); c.Flush(); return o; }
    public static void DrawLogo(SKCanvas c, int w, int h, string path, int pos, double pct, double opacity)
    {
        using var b = Img.Load(path)[0]; float bh = (float)(Math.Min(w, h) * pct / 100), bw = bh * b.Width / b.Height; if (bw > w * 0.96f) { bh *= w * 0.96f / bw; bw = w * 0.96f; } float mg = Math.Min(w, h) * 0.03f, x = (pos % 3) switch { 0 => mg, 1 => (w - bw) / 2, _ => w - bw - mg }, y = (pos / 3) switch { 0 => mg, 1 => (h - bh) / 2, _ => h - bh - mg };
        using var p = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true, Color = SKColors.White.WithAlpha((byte)(opacity * 2.55)) }; c.DrawBitmap(b, new SKRect(x, y, x + bw, y + bh), p);
    }
    public static SKBitmap Text(int w, int h, string text, int pos, double size, string font, string color, string bg, double opacity = 100) { var o = New(w, h); using var c = new SKCanvas(o); c.Clear(SKColors.Transparent); DrawText(c, w, h, text, pos, size, font, color, bg, opacity); c.Flush(); return o; }
    /// <summary>自動換行。中文可在任何字後換行，英文盡量不拆字。</summary>
    public static List<string> Wrap(string text, SKPaint p, float max)
    {
        var o = new List<string>(); foreach (var para in text.Replace("\r", "").Split('\n'))
        {
            var cur = new StringBuilder(); foreach (var tok in System.Text.RegularExpressions.Regex.Matches(para, @"[A-Za-z0-9'’\-_.,:/]+|\s|.").Select(m => m.Value)) { if (cur.Length > 0 && Skt.Width(cur + tok, p) > max && !"，。、！？；：」』）,.!?".Contains(tok)) { o.Add(cur.ToString().TrimEnd()); cur.Clear(); if (tok == " ") continue; } cur.Append(tok); }
            o.Add(cur.ToString().TrimEnd());
        }
        return o;
    }
    public static void DrawText(SKCanvas c, int w, int h, string text, int pos, double size, string font, string color, string bg, double opacity = 100)
    {
        float mg = Math.Min(w, h) * 0.035f; byte al = (byte)(opacity * 2.55); using var p = new SKPaint { Typeface = Fonts.Face(font, font == Fonts.Sans), TextSize = (float)size, IsAntialias = true, Color = SKColor.Parse(color).WithAlpha(al), SubpixelText = true }; var lines = Wrap(text.Trim(), p, w - mg * 2 - (float)size * 0.6f); float lh = (float)size * 1.32f, th = lh * lines.Count, tw = lines.Max(l => Skt.Width(l, p));
        float x0 = (pos % 3) switch { 0 => mg, 1 => (w - tw) / 2, _ => w - tw - mg }, y0 = (pos / 3) switch { 0 => mg, 1 => (h - th) / 2, _ => h - th - mg }; float pad = (float)size * 0.3f;
        if (bg == "半透明底") { if (pos % 3 == 0) x0 += pad; if (pos % 3 == 2) x0 -= pad; using var b = new SKPaint { Color = Dark(color) ? new SKColor(255, 255, 255, (byte)(170 * opacity / 100)) : new SKColor(20, 16, 34, (byte)(150 * opacity / 100)), IsAntialias = true }; c.DrawRoundRect(new SKRect(x0 - pad, y0 - pad * 0.35f, x0 + tw + pad, y0 + th + pad * 0.35f), pad, pad, b); }
        p.GetFontMetrics(out var fm); using var st = p.Clone(); st.Style = SKPaintStyle.Stroke; st.StrokeWidth = (float)size * 0.13f; st.StrokeJoin = SKStrokeJoin.Round; st.Color = (Dark(color) ? SKColors.White : new SKColor(25, 20, 40)).WithAlpha((byte)(al * 0.85));
        for (int i = 0; i < lines.Count; i++) { float lw = Skt.Width(lines[i], p), x = (pos % 3) switch { 0 => x0, 1 => x0 + (tw - lw) / 2, _ => x0 + tw - lw }, y = y0 + lh * i + (lh - (fm.Descent - fm.Ascent)) / 2 - fm.Ascent; if (bg == "描邊") Skt.Draw(c, lines[i], x, y, st); Skt.Draw(c, lines[i], x, y, p); }
    }
    static bool Dark(string hex) { var c = SKColor.Parse(hex); return c.Red * 0.299 + c.Green * 0.587 + c.Blue * 0.114 < 110; }
}

public class VideoSpeedTool : VideoTool
{
    readonly Num k; readonly Choice audio, q;
    public VideoSpeedTool()
    {
        Id = "vspeed"; Name = "影片變快、變慢"; Icon = "speedometer"; Desc = "縮時快轉，或放慢看清楚動作"; Keys = "速度 快轉 慢動作 縮時 加速 倍速"; k = Add(new Num("速度", 2, 0.25, 16, 0.25, "倍") { Hint = "1 是原速，0.5 是一半速度" }); audio = Add(new Choice("聲音", "一起變速（音高不變）", "靜音")); q = Add(Quality());
    }
    public override string? NotReady(List<InputFile> f) => k.V == 1 ? "請把速度調成 1 以外的數字。" : null;
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; double len = job.Limit(m.Duration / k.V, Sec); bool au = m.HasAudio && audio.V != "靜音"; double fps = k.V < 1 ? Math.Min(m.Fps, 60) : Math.Min(m.Fps, 60);
            var a = new List<string> { "-t", N(len * k.V), "-i", m.Path, "-map", "0:V:0", "-vf", $"{Ff.Clean(m)},setpts=PTS/{N(k.V)},fps={N(fps)}" }; if (au) a.AddRange(new[] { "-map", "0:a:0", "-af", Ff.Atempo(k.V) }); a.AddRange(Ff.VideoCodec(".mp4", Q(q), au)); a.Add(job.NewPath($"{f.Name}_{N(k.V)}倍速.mp4")); job.Ff(a, len, n, job.Files.Count, f.Name);
            job.Notes.Add($"「{f.Name}」{MediaInfo.Clock(m.Duration)} → {MediaInfo.Clock(m.Duration / k.V)}");
        }
    }
}

public class VideoGifTool : VideoTool, ITimeline
{
    public List<Seg> Segs { get; } = new(); public bool Single => mode.V == "GIF 動圖"; public string SegHint => mode.V == "GIF 動圖" ? "拖曳框出要做成動圖的片段（建議 10 秒以內）" : mode.V == "指定時間的畫面" ? "把播放位置移到想要的畫面，再按「加入這個畫面」" : "";
    public bool Points => mode.V == "指定時間的畫面"; readonly Choice mode, w, fmt; readonly Num fps, every; readonly Check loop;
    public VideoGifTool()
    {
        Id = "vgif"; Name = "影片轉 GIF、擷取畫面"; Icon = "file-gif-box"; EditorKind = "timeline"; MaxFiles = 1; Desc = "做成動圖，或把畫面存成照片"; Keys = "gif 動圖 截圖 擷取 畫面 照片 縮圖"; SampleNote = "先預覽一部分，輸出時會處理全部。";
        mode = Add(new Choice("要做什麼", "GIF 動圖", "指定時間的畫面", "每隔幾秒一張")); w = Add(new Choice("動圖寬度", "480", "320", "640", "800") { When = () => Single }); fps = Add(new Num("每秒幾張", 10, 4, 25, 1, "張") { When = () => Single }); loop = Add(new Check("一直重複播放", true) { When = () => Single }); every = Add(new Num("每隔", 10, 1, 600, 1, "秒") { When = () => mode.V == "每隔幾秒一張" }); fmt = Add(new Choice("圖片格式", "JPG", "PNG") { When = () => !Single });
        mode.Changed += () => Segs.Clear();
    }
    public override string? NotReady(List<InputFile> f) => Segs.Count > 0 || mode.V == "每隔幾秒一張" ? null : Single ? "請到「編輯」，在時間軸上拖曳，框出要做成動圖的片段。" : "請到「編輯」，把播放位置移到想要的畫面，再按「加入這個畫面」。";
    public override void FilesChanged(List<InputFile> f) { if (f.Count == 0) Segs.Clear(); else Segs.RemoveAll(s => s.A > f[0].Media!.Duration); }
    public override void Run(Job job)
    {
        var f = job.Files[0]; var m = f.Media!;
        if (Single)
        {
            var s = Segs[0]; double len = Math.Min(s.Len, m.Duration - s.A); if (len > 60) throw new UserError("GIF 太長了，檔案會非常大。請框 60 秒以內的片段。"); len = job.Limit(len, Sec); int W = Math.Min(int.Parse(w.V), m.W); var o = job.NewPath(f.Name + ".gif");
            job.Ff(new[] { "-ss", N(s.A), "-t", N(len), "-i", m.Path, "-filter_complex", $"[0:V:0]{Ff.Clean(m)},fps={fps.I},scale={W}:-2:flags=lanczos,split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle", "-loop", loop.V ? "0" : "-1", o }, len, 0, 1, "製作動圖"); job.Notes.Add($"{len:F1} 秒，{Units.Size(new FileInfo(o).Length)}"); if (new FileInfo(o).Length > 15 << 20) job.Notes.Add("檔案有點大，可以縮小寬度或減少每秒張數。"); return;
        }
        var at = Points ? Segs.Select(s => s.A).OrderBy(x => x).ToList() : Enumerable.Range(0, (int)Math.Min(2000, Math.Ceiling(m.Duration / every.V))).Select(i => i * every.V).ToList(); int total = at.Count; if (job.Preview && at.Count > 8) { at = at.Take(8).ToList(); job.Sampled = true; }
        for (int i = 0; i < at.Count; i++) { job.Step(i, at.Count, "擷取畫面"); using var b = Img.Decode(Ff.Frame(m.Path, at[i], 0, job.Ct))!; var t = MediaInfo.Clock(at[i], true).Replace(':', '-'); job.Write($"{f.Name}_{t}.{fmt.V.ToLowerInvariant()}", Img.Encode(b, "." + fmt.V.ToLowerInvariant(), 93)); } job.Notes.Add($"共 {total} 張");
    }
}
