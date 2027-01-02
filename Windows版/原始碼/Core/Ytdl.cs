using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ToolBox.Core;

/// <summary>「yt-dlp 圖形化程式」用的兩個元件：yt-dlp 和它解 YouTube 需要的 Deno。第一次使用時從官方 GitHub 下載，之後可以更新。</summary>
public static class Ytdl
{
    static string Dir => Path.Combine(Platform.Local, "下載元件");
    static bool Arm => RuntimeInformation.OSArchitecture == Architecture.Arm64;
    static string YtName => OperatingSystem.IsWindows() ? "yt-dlp.exe" : OperatingSystem.IsMacOS() ? "yt-dlp_macos" : "yt-dlp_linux";
    static string DenoZip => $"deno-{(Arm ? "aarch64" : "x86_64")}-{(OperatingSystem.IsWindows() ? "pc-windows-msvc" : OperatingSystem.IsMacOS() ? "apple-darwin" : "unknown-linux-gnu")}.zip";
    public static string Exe => Environment.GetEnvironmentVariable("TB_YTDLP") ?? Path.Combine(Dir, YtName);
    public static string Deno => Environment.GetEnvironmentVariable("TB_DENO") ?? Path.Combine(Dir, OperatingSystem.IsWindows() ? "deno.exe" : "deno");
    public static bool Ready => File.Exists(Exe) && File.Exists(Deno);

    const string YtBase = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/", DenoBase = "https://github.com/denoland/deno/releases/latest/download/";

    /// <summary>沒有就下載；update 為 true 時，官方有新版才重新下載。step 回報（說明, 0–1）。傳回有沒有換新檔。</summary>
    public static async Task<bool> Setup(bool update, Action<string, double> step, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir); bool changed = false;
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; http.DefaultRequestHeaders.UserAgent.ParseAdd("ToolBox");
        try
        {
            if (update || !File.Exists(Exe))
            {
                var sums = await Text(http, YtBase + "SHA2-256SUMS", ct);
                var sha = sums.Split('\n').Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault(p => p.Length == 2 && p[1].Trim() == YtName)?[0] ?? throw new UserError("找不到下載元件的檢查碼，請稍後再試。");
                if (!File.Exists(Exe) || !Hash(Exe).Equals(sha, StringComparison.OrdinalIgnoreCase)) { var part = await Get(http, YtBase + YtName, Path.Combine(Dir, YtName + ".part"), sha, x => step("下載 yt-dlp", x), ct); File.Move(part, Exe, true); Runnable(Exe); changed = true; }
            }
            var mark = Path.Combine(Dir, "deno.sha256");
            if (update || !File.Exists(Deno))
            {
                // Windows 版的檢查碼檔是 PowerShell 的表格格式，直接找 64 個十六進位字元
                var m = Regex.Match(await Text(http, DenoBase + DenoZip + ".sha256sum", ct), "[0-9a-fA-F]{64}"); if (!m.Success) throw new UserError("找不到下載元件的檢查碼，請稍後再試。");
                if (!File.Exists(Deno) || !File.Exists(mark) || !File.ReadAllText(mark).Equals(m.Value, StringComparison.OrdinalIgnoreCase))
                {
                    var zip = await Get(http, DenoBase + DenoZip, Path.Combine(Dir, "deno.zip.part"), m.Value, x => step("下載 Deno", x), ct);
                    using (var z = ZipFile.OpenRead(zip)) (z.Entries.FirstOrDefault(e => e.Name is "deno" or "deno.exe") ?? throw new UserError("下載的元件內容不對，請再試一次。")).ExtractToFile(Deno, true);
                    File.Delete(zip); File.WriteAllText(mark, m.Value); Runnable(Deno); changed = true;
                }
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        { throw new UserError("元件下載失敗，請確認網路連線（學校網路可能擋住 github.com），以及沒有其他下載正在進行，再試一次。"); }
        return changed;
    }
    static void Runnable(string p) { if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(p, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    static async Task<string> Text(HttpClient h, string url, CancellationToken ct) { using var c = CancellationTokenSource.CreateLinkedTokenSource(ct); c.CancelAfter(30000); return await h.GetStringAsync(url, c.Token); }
    static string Hash(string p) { using var f = File.OpenRead(p); return Convert.ToHexString(SHA256.HashData(f)); }
    static async Task<string> Get(HttpClient http, string url, string to, string sha, Action<double> step, CancellationToken ct)
    {
        using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            idle.CancelAfter(30000); using var r = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, idle.Token); r.EnsureSuccessStatusCode(); long total = r.Content.Headers.ContentLength ?? 0, have = 0;
            using var s = await r.Content.ReadAsStreamAsync(idle.Token); using var o = new FileStream(to, FileMode.Create); var b = new byte[1 << 17];
            while (true) { idle.CancelAfter(30000); int n = await s.ReadAsync(b, idle.Token); if (n == 0) break; await o.WriteAsync(b.AsMemory(0, n), idle.Token); have += n; if (total > 0) step((double)have / total); }
        }
        if (!Hash(to).Equals(sha, StringComparison.OrdinalIgnoreCase)) { File.Delete(to); throw new UserError("下載的檔案不完整，請再試一次。"); }
        return to;
    }

    public record Options(string Folder, string Kind, string Quality, bool Subs, bool Playlist);   // Kind：mp4、mp3、m4a；Quality：0 表示最高
    public record Progress(double Percent, string Speed, string Eta, string Title, string Index, string Count);

    /// <summary>取出輸入框裡的網址，一行可以有多個。</summary>
    public static List<string> Urls(string text) => Regex.Matches(text ?? "", @"https?://[^\s，、；""'<>]+").Select(m => m.Value).Distinct().ToList();

    public static List<string> Args(string url, Options o)
    {
        var a = new List<string> { "--ignore-config", "--encoding", "utf-8", "--newline", "--no-quiet", "--progress", "--no-simulate", "--windows-filenames", "--socket-timeout", "20", "--retries", "5",
            "--ffmpeg-location", Ff.Exe, "--js-runtimes", "deno:" + Deno, "--paths", o.Folder, "-o", "%(title).80B [%(id)s].%(ext)s", o.Playlist ? "--yes-playlist" : "--no-playlist", "--playlist-items", o.Playlist ? ":" : "1",
            "--progress-template", "download:TBP\t%(progress._percent_str)s\t%(progress._speed_str)s\t%(progress._eta_str)s\t%(info.title)j\t%(info.playlist_index)s\t%(info.n_entries)s",
            "--print", "after_move:TBFILE\t%(filepath)s" };
        if (o.Kind == "mp4")
        {
            // 優先選 H.264＋AAC，Windows 和手機都能直接播放
            a.AddRange(new[] { "-f", "bv*+ba/b", "-S", (o.Quality == "0" ? "res" : "res:" + o.Quality) + ",vcodec:h264,acodec:m4a", "--merge-output-format", "mp4", "--recode-video", "mp4", "--postprocessor-args", "VideoConvertor:-pix_fmt yuv420p" });   // 只有 WebM 的網站才會真的重新轉檔
            if (o.Subs) a.AddRange(new[] { "--write-subs", "--sub-langs", "zh.*,en.*", "--convert-subs", "srt", "--ignore-errors" });
        }
        else a.AddRange(new[] { "-f", o.Kind == "m4a" ? "ba[ext=m4a]/ba/b" : "ba/b", "-x", "--audio-format", o.Kind, "--audio-quality", "0" });
        a.Add("--"); a.Add(url); return a;
    }

    /// <summary>下載一個網址，傳回存好的檔案。有部分失敗（例如清單裡有私人影片）時 warning 會有說明。</summary>
    public static (List<string> Files, string? Warning) Download(string url, Options o, Action<Progress> step, Action<string> stage, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested(); Directory.CreateDirectory(o.Folder);
        var i = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in Args(url, o)) i.ArgumentList.Add(a);
        Process p; try { p = Process.Start(i)!; } catch (Exception e) { throw new UserError("下載元件無法執行（可能被防毒軟體擋住）。\n" + e.Message); }
        using var _p = p; Ff.Track(p); using var reg = ct.Register(() => Ff.Kill(p));
        var errors = new List<string>(); var files = new List<string>();
        p.ErrorDataReceived += (_, e) => { if (e.Data?.StartsWith("ERROR") == true) lock (errors) errors.Add(e.Data); }; p.BeginErrorReadLine();
        string? l;
        while ((l = p.StandardOutput.ReadLine()) != null)
        {
            if (l.StartsWith("TBFILE\t")) files.Add(l[7..].Trim());
            else if (l.StartsWith("TBP\t")) { var s = l.Split('\t'); if (s.Length >= 7) step(new(double.TryParse(s[1].Trim().TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture, out var v) ? v / 100 : 0, Known(s[2]), Known(s[3]), Title(s[4]), Known(s[5]), Known(s[6]))); }
            else if (l.StartsWith("[Merger]")) stage("合併影像和聲音…");
            else if (l.StartsWith("[VideoConvertor] Converting")) stage("轉成 MP4，影片長時要等一下…");
            else if (l.StartsWith("[ExtractAudio]")) stage("轉成聲音檔…");
        }
        p.WaitForExit(); ct.ThrowIfCancellationRequested();
        string? why; lock (errors) why = errors.Count == 0 ? p.ExitCode == 0 ? null : Explain("") : Explain(errors[^1]);
        var done = files.Where(File.Exists).Distinct().ToList();
        if (done.Count == 0) throw new UserError(why ?? "沒有下載到任何檔案。");
        return (done, why);
    }
    /// <summary>進度列不會照 --encoding 輸出，中文 Windows 會變亂碼，所以標題用 JSON 的 \u 寫法傳過來。</summary>
    static string Title(string s) { try { return System.Text.Json.JsonSerializer.Deserialize<string>(s) ?? ""; } catch (System.Text.Json.JsonException) { return ""; } }
    static string Known(string s) { s = s.Trim(); return s is "NA" or "Unknown" or "N/A" || s.StartsWith("Unknown") ? "" : s; }
    static string Explain(string e)
    {
        bool Has(params string[] k) => k.Any(x => e.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (Has("Unsupported URL", "is not a valid URL")) return "這個網址不支援，請確認貼的是影片頁面的網址。";
        if (Has("Private video", "Sign in", "login required", "members-only", "only available for registered")) return "這部影片需要登入或不公開，沒辦法下載。";
        if (Has("Video unavailable", "video is unavailable", "has been removed", "404")) return "找不到這部影片，可能已經下架。";
        if (Has("getaddrinfo", "Temporary failure in name", "timed out", "Connection refused", "Connection reset", "CERTIFICATE")) return "連不上網站，請檢查網路（學校網路可能有限制）。";
        if (Has("No space left")) return "磁碟空間不足，請清出空間再試一次。";
        return "下載失敗。網站改版時常發生，請按「更新下載元件」後再試一次。" + (e == "" ? "" : "\n" + e);
    }
}
