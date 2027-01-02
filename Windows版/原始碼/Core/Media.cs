using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ToolBox.Core;

/// <summary>影片或聲音檔的基本資料。W、H 是轉正之後看到的大小。</summary>
public class MediaInfo
{
    public string Path = ""; public double Duration; public bool HasVideo, HasAudio, Hlg, Hdr; public int W, H; public double Fps = 30; public string VCodec = "", ACodec = ""; public int ARate = 44100;
    public string Describe() => string.Join("・", new[] { Clock(Duration), HasVideo ? $"{W}×{H}" : "", HasVideo && !HasAudio ? "沒有聲音" : "" }.Where(s => s != ""));
    /// <summary>秒數轉成 1:05 或 1:02:03；tenth 會加上小數一位。</summary>
    public static string Clock(double s, bool tenth = false)
    {
        s = Math.Max(0, tenth ? Math.Round(s, 1) : Math.Round(s)); int h = (int)(s / 3600), m = (int)(s / 60) % 60; double x = s - h * 3600 - m * 60; string f = tenth ? "00.0" : "00";
        return h > 0 ? $"{h}:{m:00}:{x.ToString(f, CultureInfo.InvariantCulture)}" : $"{m}:{x.ToString(f, CultureInfo.InvariantCulture)}";
    }
    /// <summary>讀懂「1:23」「1:02:03.5」「83」「1分23秒」。</summary>
    public static double? ParseClock(string s)
    {
        s = s.Trim().Replace('：', ':').Replace("時", ":").Replace("分", ":").Replace("秒", "").Replace(',', '.').TrimEnd(':'); if (s == "") return null; double t = 0;
        foreach (var p in s.Split(':')) { if (!double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0) return null; t = t * 60 + v; } return t;
    }
}

/// <summary>一段素材：從檔案的 Start 秒開始取 Len 秒。</summary>
public record Clip(MediaInfo M, double Start, double Len);

/// <summary>呼叫內附的 ffmpeg。所有影音功能都走這裡。</summary>
public static class Ff
{
    public static readonly string[] VideoExts = { ".mp4", ".mov", ".m4v", ".mkv", ".avi", ".wmv", ".webm", ".mpg", ".mpeg", ".flv", ".3gp", ".mts", ".m2ts", ".ts", ".vob", ".ogv", ".asf" };
    public static readonly string[] AudioExts = { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".wma", ".amr", ".aiff", ".aif", ".mka", ".oga", ".ac3" };
    static string Ext(string p) => Path.GetExtension(p).ToLowerInvariant();
    public static bool IsVideo(string p) => VideoExts.Contains(Ext(p));
    public static bool IsAudio(string p) => AudioExts.Contains(Ext(p));
    public static bool IsMedia(string p) => IsVideo(p) || IsAudio(p);
    public static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    static string? _exe; static readonly object Lock = new();
    public static string Exe { get { lock (Lock) return _exe ??= Platform.Ffmpeg(); } }
    static readonly HashSet<Process> Running = new();
    public static void KillAll() { lock (Running) foreach (var p in Running.ToList()) Kill(p); }
    public static void Kill(Process? p) { try { if (p is { HasExited: false }) p.Kill(true); } catch { } }

    static ProcessStartInfo Info(IEnumerable<string> args)
    {
        var i = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in args) i.ArgumentList.Add(a); return i;
    }
    /// <summary>啟動解碼，由呼叫的人從標準輸出讀取原始資料。</summary>
    public static Process Decode(IEnumerable<string> args)
    {
        var p = Process.Start(Info(new[] { "-hide_banner", "-loglevel", "error", "-nostdin" }.Concat(args)))!; p.ErrorDataReceived += (_, _) => { }; p.BeginErrorReadLine(); Track(p); return p;
    }
    public static void Track(Process p) { lock (Running) Running.Add(p); p.EnableRaisingEvents = true; p.Exited += (_, _) => { lock (Running) Running.Remove(p); }; if (p.HasExited) lock (Running) Running.Remove(p); }

    /// <summary>執行到完成，回傳訊息文字。total 是輸出長度（秒），用來計算進度。</summary>
    public static string Run(IEnumerable<string> args, CancellationToken ct = default, double total = 0, Action<double>? step = null, string level = "warning", bool check = true)
    {
        ct.ThrowIfCancellationRequested();
        using var p = Process.Start(Info(new[] { "-hide_banner", "-y", "-nostdin", "-nostats", "-loglevel", level, "-progress", "pipe:1" }.Concat(args)))!; Track(p);
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        using var reg = ct.Register(() => Kill(p)); var err = new StringBuilder(); p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) { if (err.Length < 400_000) err.AppendLine(e.Data); } }; p.BeginErrorReadLine();
        string? l; while ((l = p.StandardOutput.ReadLine()) != null) if (total > 0 && step != null && l.StartsWith("out_time_us=") && long.TryParse(l.AsSpan(12), out var us)) step(Math.Clamp(us / 1e6 / total, 0, 1));
        p.WaitForExit(); ct.ThrowIfCancellationRequested(); var s = err.ToString(); if (check && p.ExitCode != 0) throw new UserError(Explain(s)); return s;
    }
    /// <summary>由程式逐格提供畫面給 ffmpeg 編碼（寫到標準輸入）。</summary>
    public static void Feed(IEnumerable<string> args, Action<Stream> write, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested(); using var p = Process.Start(Info(new[] { "-hide_banner", "-y", "-nostats", "-loglevel", "warning" }.Concat(args)))!; Track(p); try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
        using var reg = ct.Register(() => Kill(p)); var err = new StringBuilder(); p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (err) { if (err.Length < 100_000) err.AppendLine(e.Data); } }; p.BeginErrorReadLine(); p.OutputDataReceived += (_, _) => { }; p.BeginOutputReadLine();
        try { write(p.StandardInput.BaseStream); p.StandardInput.Close(); } catch (IOException) { ct.ThrowIfCancellationRequested(); } catch { Kill(p); ct.ThrowIfCancellationRequested(); throw; }
        p.WaitForExit(); ct.ThrowIfCancellationRequested(); if (p.ExitCode != 0) throw new UserError(Explain(err.ToString()));
    }
    static string Explain(string s)
    {
        if (s.Contains("No space left")) return "磁碟空間不足，請先清出空間再試一次。";
        if (s.Contains("Invalid data found") || s.Contains("moov atom not found")) return "檔案內容不完整或已損壞，無法讀取。";
        if (s.Contains("Permission denied")) return "檔案無法讀寫，請確認沒有被其他程式開啟。";
        var last = s.Split('\n').Select(x => x.Trim()).Where(x => x != "" && !x.StartsWith("Conversion failed")).TakeLast(2); return "影音處理沒有成功。\n" + string.Join("\n", last);
    }

    public static MediaInfo Probe(string path)
    {
        if (!File.Exists(path)) throw new UserError($"找不到「{Path.GetFileName(path)}」。");
        var s = Run(new[] { "-i", path }, level: "info", check: false); var m = new MediaInfo { Path = path };
        var d = Regex.Match(s, @"Duration: (\d+):(\d+):([\d.]+)"); if (d.Success) m.Duration = int.Parse(d.Groups[1].Value) * 3600 + int.Parse(d.Groups[2].Value) * 60 + double.Parse(d.Groups[3].Value, CultureInfo.InvariantCulture);
        foreach (Match x in Regex.Matches(s, @"^\s*Stream #0:\d+[^\n]*?: (Video|Audio): ([^\n]*)", RegexOptions.Multiline))
        {
            var t = x.Groups[2].Value; var codec = Regex.Match(t, @"^\w+").Value;
            if (x.Groups[1].Value == "Audio") { if (m.HasAudio) continue; m.HasAudio = true; m.ACodec = codec; if (Regex.Match(t, @"(\d+) Hz") is { Success: true } r) m.ARate = int.Parse(r.Groups[1].Value); continue; }
            if (m.HasVideo || t.Contains("attached pic")) continue; var z = Regex.Match(t, @"\b(\d{2,5})x(\d{2,5})\b"); if (!z.Success) continue; m.HasVideo = true; m.VCodec = codec; m.W = int.Parse(z.Groups[1].Value); m.H = int.Parse(z.Groups[2].Value);
            if (Regex.Match(t, @"SAR (\d+):(\d+)") is { Success: true } sar && sar.Groups[2].Value != "0" && sar.Groups[1].Value != "0") m.W = (int)Math.Round(m.W * double.Parse(sar.Groups[1].Value) / double.Parse(sar.Groups[2].Value));
            if (Regex.Match(t, @"([\d.]+) fps") is { Success: true } f && double.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture) is > 1 and var fps) m.Fps = Math.Min(fps, 120);
            m.Hlg = t.Contains("arib-std-b67"); m.Hdr = m.Hlg || t.Contains("smpte2084");
            var after = s[(x.Index + x.Length)..]; int next = after.IndexOf("Stream #"); if (next >= 0) after = after[..next]; if (Regex.Match(after, @"rotation of (-?[\d.]+)") is { Success: true } rot && (int)Math.Abs(Math.Round(double.Parse(rot.Groups[1].Value, CultureInfo.InvariantCulture))) is 90 or 270) (m.W, m.H) = (m.H, m.W);
        }
        if (!m.HasVideo && !m.HasAudio) throw new UserError($"「{Path.GetFileName(path)}」不是可以讀取的影片或聲音檔。");
        // 有些錄影（例如瀏覽器錄的 webm）沒有寫長度，要實際讀一次
        if (m.Duration <= 0.01) { var full = Run(new[] { "-i", path, "-map", m.HasVideo ? "0:V:0" : "0:a:0", "-c", "copy", "-f", "null", "-" }, level: "info", check: false, total: 0); var r = Regex.Matches(full, @"time=(\d+):(\d+):([\d.]+)").LastOrDefault(); if (r != null) m.Duration = int.Parse(r.Groups[1].Value) * 3600 + int.Parse(r.Groups[2].Value) * 60 + double.Parse(r.Groups[3].Value, CultureInfo.InvariantCulture); }
        if (m.Duration <= 0) throw new UserError($"「{Path.GetFileName(path)}」沒有內容，或檔案不完整。"); return m;
    }

    /// <summary>影片裡記錄的拍攝時間（換成這台電腦的時區）。</summary>
    public static DateTime? Created(string path) { var m = Regex.Match(Run(new[] { "-i", path }, level: "info", check: false), @"creation_time\s*:\s*(\S+)"); return m.Success && DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) && d.Year > 1990 ? d.LocalDateTime : null; }
    /// <summary>聲音波形，每個值 0–1。</summary>
    public static float[] Peaks(string path, double dur, int n, CancellationToken ct = default)
    {
        var o = new float[n]; using var p = Decode(new[] { "-i", path, "-map", "0:a:0", "-ac", "1", "-ar", "8000", "-f", "s16le", "pipe:1" }); using var reg = ct.Register(() => Kill(p));
        var st = p.StandardOutput.BaseStream; var buf = new byte[65536]; long i = 0; double per = Math.Max(1, dur * 8000 / n); int k; while ((k = st.ReadAtLeast(buf, buf.Length, false)) > 0) for (int j = 0; j + 1 < k; j += 2, i++) { int b = Math.Min(n - 1, (int)(i / per)); float v = Math.Abs((int)BitConverter.ToInt16(buf, j)) / 32768f; if (v > o[b]) o[b] = v; } return o;
    }
    /// <summary>取出某個時間點的畫面（PNG）。</summary>
    public static byte[] Frame(string path, double at, int maxSide = 0, CancellationToken ct = default)
    {
        string vf = "scale=iw*sar:ih,setsar=1" + (maxSide > 0 ? $",scale='min({maxSide},iw)':'min({maxSide},ih)':force_original_aspect_ratio=decrease" : "");
        foreach (var t in new[] { at, Math.Max(0, at - 0.5), 0 })
        {
            using var p = Decode(new[] { "-ss", N(t), "-i", path, "-map", "0:V:0", "-frames:v", "1", "-vf", vf, "-c:v", "png", "-f", "image2pipe", "pipe:1" }); using var reg = ct.Register(() => Kill(p)); var ms = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(ms); ct.ThrowIfCancellationRequested(); if (ms.Length > 0) return ms.ToArray();
        }
        throw new UserError("無法讀取影片畫面。");
    }

    // ───── 輸出格式 ─────
    /// <summary>聲音格式的編碼參數。</summary>
    public static string[] AudioCodec(string fmt, int kbps = 192) => fmt switch
    {
        "MP3" => new[] { "-c:a", "libmp3lame", "-b:a", kbps + "k" }, "WAV" => new[] { "-c:a", "pcm_s16le" }, "M4A" => new[] { "-c:a", "aac", "-b:a", kbps + "k", "-movflags", "+faststart" }, "FLAC" => new[] { "-c:a", "flac", "-sample_fmt", "s16" },
        "OGG" => new[] { "-c:a", "libvorbis", "-b:a", Math.Clamp(kbps, 64, 256) + "k" }, "WMA" => new[] { "-c:a", "wmav2", "-b:a", Math.Min(kbps, 192) + "k" }, "AIFF" => new[] { "-c:a", "pcm_s16be" }, _ => throw new UserError("不支援的格式")
    };
    public static readonly string[] AudioFormats = { "MP3", "WAV", "M4A", "FLAC", "OGG", "WMA" };

    /// <summary>影片格式的編碼參數。q：0 高、1 一般、2 小檔案。</summary>
    public static string[] VideoCodec(string ext, int q, bool audio)
    {
        string[] v = ext switch
        {
            ".webm" => new[] { "-c:v", "libvpx-vp9", "-b:v", "0", "-crf", new[] { "28", "34", "40" }[q], "-deadline", "good", "-cpu-used", "5", "-row-mt", "1", "-pix_fmt", "yuv420p" },
            ".avi" => new[] { "-c:v", "mpeg4", "-vtag", "xvid", "-q:v", new[] { "3", "5", "9" }[q], "-pix_fmt", "yuv420p" },
            ".wmv" => new[] { "-c:v", "wmv2", "-q:v", new[] { "3", "5", "9" }[q], "-pix_fmt", "yuv420p" },
            ".mpg" => new[] { "-c:v", "mpeg2video", "-q:v", new[] { "3", "5", "9" }[q], "-maxrate", "9M", "-bufsize", "4M", "-pix_fmt", "yuv420p" },
            _ => new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", new[] { "18", "22", "28" }[q], "-pix_fmt", "yuv420p", "-profile:v", "high" }
        };
        string[] a = !audio ? new[] { "-an" } : ext switch { ".webm" => new[] { "-c:a", "libopus", "-b:a", "128k", "-ar", "48000" }, ".avi" => AudioCodec("MP3"), ".wmv" => AudioCodec("WMA"), ".mpg" => new[] { "-c:a", "mp2", "-b:a", "224k", "-ar", "48000" }, _ => new[] { "-c:a", "aac", "-b:a", q == 2 ? "96k" : "160k" } };
        return v.Concat(a).Concat(ext is ".mp4" or ".mov" ? new[] { "-movflags", "+faststart" } : Array.Empty<string>()).ToArray();
    }
    /// <summary>把畫面整理成一般播放器都能播的樣子：方形像素、偶數尺寸、一般色彩。</summary>
    public static string Clean(MediaInfo m) => (m.Hlg ? "colorspace=all=bt709:ispace=bt2020ncl:iprimaries=bt2020:itrc=bt2020-10:irange=tv:format=yuv420p:fast=1," : "") + "scale=trunc(iw*sar/2)*2:trunc(ih/2)*2,setsar=1";
    /// <summary>放進指定大小。fit：黑邊、模糊背景、裁滿。</summary>
    public static string FitTo(int w, int h, string fit, string id) => fit switch
    {
        "模糊背景" => $"split[a{id}][b{id}];[a{id}]scale={Even(w / 8)}:{Even(h / 8)}:force_original_aspect_ratio=increase:flags=area,crop={Even(w / 8)}:{Even(h / 8)},gblur=sigma=5,eq=brightness=-0.08,scale={w}:{h}:flags=bilinear[c{id}];[b{id}]scale={w}:{h}:force_original_aspect_ratio=decrease:force_divisible_by=2[d{id}];[c{id}][d{id}]overlay=(W-w)/2:(H-h)/2,setsar=1",
        "裁滿" => $"scale={w}:{h}:force_original_aspect_ratio=increase,crop={w}:{h},setsar=1",
        _ => $"scale={w}:{h}:force_original_aspect_ratio=decrease:force_divisible_by=2,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2,setsar=1"
    };
    public static int Even(double v) => Math.Max(2, (int)Math.Round(v / 2) * 2);
    public static string Atempo(double k) { var l = new List<string>(); while (k > 2) { l.Add("atempo=2"); k /= 2; } while (k < 0.5) { l.Add("atempo=0.5"); k *= 2; } l.Add("atempo=" + k.ToString("0.######", CultureInfo.InvariantCulture)); return string.Join(",", l); }

    /// <summary>
    /// 把很多段接成一支。不同尺寸、格率、有沒有聲音都先統一再接，所以不會不同步。
    /// w=0 表示只有聲音。gap 是各段之間的空白秒數（只用在聲音），fade 是每段頭尾淡入淡出秒數。
    /// </summary>
    public static void Join(List<Clip> clips, int w, int h, double fps, string fit, string[] codec, string output, CancellationToken ct, Action<double>? step = null, double fade = 0, double gap = 0, int channels = 2, int rate = 48000)
    {
        bool video = w > 0; var a = new List<string>(); var f = new StringBuilder(); double total = clips.Sum(c => c.Len) + gap * (clips.Count - 1);
        if (clips.Count > 60) { JoinMany(clips, w, h, fps, fit, codec, output, ct, step, fade, gap, channels, rate, total); return; }
        for (int i = 0; i < clips.Count; i++) { var c = clips[i]; a.AddRange(new[] { "-ss", N(c.Start), "-t", N(c.Len), "-i", c.M.Path }); }
        string lay = channels == 1 ? "mono" : "stereo";
        for (int i = 0; i < clips.Count; i++)
        {
            var c = clips[i]; string len = N(c.Len); string fd(string k) { double x = Math.Min(fade, c.Len / 3); return x > 0.01 ? $",{k}=t=in:st=0:d={N(x)},{k}=t=out:st={N(c.Len - x)}:d={N(x)}" : ""; }
            if (video) f.Append($"[{i}:V:0]{Clean(c.M)},{FitTo(w, h, fit, "x" + i)},fps={N(fps)},setpts=PTS-STARTPTS,tpad=stop_mode=clone:stop_duration=5,trim=duration={len}{fd("fade")},format=yuv420p[v{i}];");
            f.Append(c.M.HasAudio ? $"[{i}:a:0]aresample={rate}:async=1:first_pts=0,aformat=sample_fmts=fltp:channel_layouts={lay},apad,atrim=duration={len}{fd("afade")}" : $"anullsrc=r={rate}:cl={lay},atrim=duration={len}");
            if (gap > 0 && i < clips.Count - 1) f.Append($",apad=pad_dur={N(gap)}"); f.Append($",asetpts=N/SR/TB[a{i}];");
        }
        for (int i = 0; i < clips.Count; i++) f.Append(video ? $"[v{i}][a{i}]" : $"[a{i}]"); f.Append($"concat=n={clips.Count}:v={(video ? 1 : 0)}:a=1{(video ? "[v]" : "")}[a]");
        a.AddRange(new[] { "-filter_complex", f.ToString() }); if (video) a.AddRange(new[] { "-map", "[v]" }); a.AddRange(new[] { "-map", "[a]", "-map_metadata", "-1" }); a.AddRange(codec); a.Add(output); Run(a, ct, total, step);
    }
    /// <summary>段數很多時分批接，避免一次開太多檔案。</summary>
    static void JoinMany(List<Clip> clips, int w, int h, double fps, string fit, string[] codec, string output, CancellationToken ct, Action<double>? step, double fade, double gap, int channels, int rate, double total)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ToolBox_join_" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var parts = new List<Clip>(); double done = 0; var mid = w > 0 ? new[] { "-c:v", "libx264", "-preset", "ultrafast", "-crf", "12", "-c:a", "pcm_s16le" } : new[] { "-c:a", "pcm_s16le" };
            foreach (var g in clips.Chunk(40)) { var o = Path.Combine(dir, parts.Count + ".mkv"); double len = g.Sum(c => c.Len) + gap * (g.Length - 1), at = done; Join(g.ToList(), w, h, fps, fit, mid, o, ct, p => step?.Invoke((at + p * len) / total * 0.7), fade, gap, channels, rate); done += len; parts.Add(new Clip(Probe(o), 0, len)); }
            Join(parts, w, h, fps, fit, codec, output, ct, p => step?.Invoke(0.7 + p * 0.3), 0, gap, channels, rate);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
