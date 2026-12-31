using System.Diagnostics;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace ToolBox.Core;

/// <summary>macOS 的系統功能：文字辨識、HEIC 照片、開啟檔案、朗讀、避免睡眠。</summary>
public static partial class Platform
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string[] FontDirs = { "/System/Library/Fonts", "/Library/Fonts", Path.Combine(Home, "Library/Fonts") };
    public const string OcrName = "使用 macOS 內建的文字辨識";
    public static readonly string Local = Path.Combine(Home, "Library", "Application Support", "剛好全能工具箱");

    /// <summary>執行系統指令，傳回標準輸出。</summary>
    static string Run(string exe, params string[] args)
    {
        var s = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }; foreach (var a in args) s.ArgumentList.Add(a);
        using var p = Process.Start(s)!; var err = p.StandardError.ReadToEndAsync(); var o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
        if (p.ExitCode != 0) throw new IOException(err.Result.Trim()); return o;
    }
    static string Temp(string ext) => Path.Combine(Path.GetTempPath(), "ToolBox_" + Guid.NewGuid().ToString("N") + ext);

    /// <summary>用系統的 sips 讀取 HEIC 等格式；讀不了傳回 null。</summary>
    public static byte[]? ConvertImage(string path)
    {
        var o = Temp(".png");
        try { Run("/usr/bin/sips", "-s", "format", "png", path, "--out", o); return File.ReadAllBytes(o); }
        catch { return null; }
        finally { try { File.Delete(o); } catch { } }
    }

    /// <summary>文字辨識由 ocr.swift 編成的小程式完成（Apple Vision）。</summary>
    public static Task<List<OcrLine>> Ocr(SKBitmap src) => Task.Run(() =>
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "ocr"); if (!File.Exists(exe)) throw new UserError("程式檔案不完整，請重新下載。");
        var png = Temp(".png");
        try
        {
            using (var f = File.Create(png)) using (var d = src.Encode(SKEncodedImageFormat.Png, 100)) d.SaveTo(f);
            var list = new List<OcrLine>(); var c = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var line in Run(exe, png).Split('\n'))
            {
                var p = line.TrimEnd('\r').Split('\t', 5); if (p.Length < 5) continue;
                list.Add(new OcrLine(p[4], double.Parse(p[0], c), double.Parse(p[1], c), double.Parse(p[2], c), double.Parse(p[3], c)));
            }
            return list;
        }
        catch (IOException e) { throw new UserError("文字辨識失敗：" + e.Message); }
        finally { try { File.Delete(png); } catch { } }
    });

    public static void Open(string path) => Try(() => Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { path } }));
    public static void Reveal(string path) => Try(() => Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { Directory.Exists(path) ? "--" : "-R", path } }));
    static void Try(Action a) { try { a(); } catch { } }

    public static string Ffmpeg() => Path.Combine(AppContext.BaseDirectory, "ffmpeg");
    public static void LoadNative() { }
    public static string? WhisperDir() => null;

    // ───── 朗讀 ─────
    /// <summary>聽起來自然的聲音排最前面；名稱沒有括號的英文聲音多半是玩具音效，排最後。</summary>
    static readonly string[] Good = { "Meijia", "Sinji", "Tingting", "Samantha", "Daniel", "Karen", "Moira", "Tessa", "Kyoko" };
    static List<(string Name, string Show)>? _voices;
    static List<(string Name, string Show)> AllVoices()
    {
        if (_voices != null) return _voices; var l = new List<(string Name, string Lang)>();
        try
        {
            foreach (var line in Run("/usr/bin/say", "-v", "?").Split('\n'))
            {
                var m = Regex.Match(line, @"^(.+?)\s+([a-z]{2,3}[_-][A-Z0-9]+)\s+#"); if (m.Success) l.Add((m.Groups[1].Value.Trim(), m.Groups[2].Value.Replace('-', '_')));
            }
        }
        catch { }
        int Rank(string t) => t == "zh_TW" ? 0 : t.StartsWith("zh") ? 1 : t.StartsWith("en") ? 2 : t.StartsWith("ja") ? 3 : 4;
        string Lang(string t) => t == "zh_TW" ? "中文" : t == "zh_HK" ? "粵語" : t.StartsWith("zh") ? "中文（中國）" : t == "en_US" ? "英文 美式" : t == "en_GB" ? "英文 英式" : t.StartsWith("en") ? "英文" : "日文";
        // 只列中、英、日文；系統附的玩具音效很多，一般的聲音排前面
        return _voices = l.Where(v => Rank(v.Lang) < 4).OrderBy(v => Rank(v.Lang)).ThenBy(v => Good.Contains(v.Name.Split(" (")[0]) ? 0 : v.Name.Contains('(') ? 1 : 2)
            .Select(v => (v.Name, $"{v.Name.Split(" (")[0]}（{Lang(v.Lang)}）")).DistinctBy(v => v.Item2).ToList();
    }
    public static string[] Voices() => AllVoices().Select(v => v.Show).ToArray();
    /// <summary>用系統的 say 念出文字，傳回 WAV。rate 0.5–2，pitch 0–2。</summary>
    public static byte[] Speak(string text, string voice, double rate, double pitch)
    {
        var txt = Temp(".txt"); var wav = Temp(".wav"); var tone = Temp(".wav");
        try
        {
            File.WriteAllText(txt, text);
            var args = new List<string> { "-r", ((int)(180 * Math.Clamp(rate, 0.5, 3))).ToString(), "-o", wav, "--data-format=LEI16@22050", "-f", txt };
            var v = AllVoices().FirstOrDefault(x => x.Show == voice).Name; if (v != null) args.InsertRange(0, new[] { "-v", v });
            Run("/usr/bin/say", args.ToArray());
            double k = 1 + (Math.Clamp(pitch, 0, 2) - 1) * 0.3; if (Math.Abs(k - 1) < 0.01) return File.ReadAllBytes(wav);
            var c = System.Globalization.CultureInfo.InvariantCulture;
            Run(Ffmpeg(), "-v", "error", "-y", "-i", wav, "-af", string.Format(c, "asetrate={0},aresample=22050,atempo={1:0.####}", (int)(22050 * k), 1 / k), tone);
            return File.ReadAllBytes(tone);
        }
        finally { foreach (var f in new[] { txt, wav, tone }) try { File.Delete(f); } catch { } }
    }
    public const string NoVoice = "這台電腦沒有可用的語音。\n請到「系統設定 → 輔助使用 → 朗讀內容 → 系統聲音」下載中文（台灣）語音。";

    static Process? _awake;
    public static void KeepAwake(bool on)
    {
        Try(() =>
        {
            if (on && _awake == null) _awake = Process.Start(new ProcessStartInfo("/usr/bin/caffeinate") { ArgumentList = { "-i", "-w", Environment.ProcessId.ToString() } });
            else if (!on && _awake != null) { _awake.Kill(); _awake.Dispose(); _awake = null; }
        });
    }
}
