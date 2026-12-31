// 開發測試用（Linux），不會打包進 Windows 版。
using System.Diagnostics;
using SkiaSharp;
namespace ToolBox.Core;
public static partial class Platform
{
    public static readonly string[] FontDirs = { "/usr/share/fonts" }; public const string OcrName = "開發版沒有文字辨識";
    public static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "剛好全能工具箱");
    public static byte[]? ConvertImage(string path) => null;
    public static Task<List<OcrLine>> Ocr(SKBitmap s) => throw new UserError("開發版沒有文字辨識");
    public static void Open(string p) { } public static void Reveal(string p) { }
    public static string Ffmpeg() => Environment.GetEnvironmentVariable("TB_FFMPEG") ?? "/home/user/ffb/out/linux/ffmpeg";
    public static void LoadNative() { } public static string? WhisperDir() => null;
    public static string[] Voices() => new[] { "Hanhan（中文 女聲）", "Zhiwei（中文 男聲）", "Zira（英文 美式 女聲）" };
    public static byte[] Speak(string t, string v, double rate, double pitch) { var p = Path.GetTempFileName(); var f = new float[(int)(22050 * Math.Max(0.4, t.Length * 0.2 / rate))]; for (int i = 0; i < f.Length; i++) f[i] = (float)(0.4 * Math.Sin(i * 0.06 * pitch) * Math.Abs(Math.Sin(i / 22050.0 * 15))); WavFile.Write(p, f, 22050); var b = File.ReadAllBytes(p); File.Delete(p); return b; }
    public const string NoVoice = "沒有語音"; public static void KeepAwake(bool on) { }
}
public sealed class AudioOut : IDisposable
{
    public const int Rate = 44100; readonly Stopwatch _w = new(); volatile bool _stop, _ended; long _n; public bool Ended => _ended && Seconds >= _n / (Rate * 4.0); public double Seconds => _w.Elapsed.TotalSeconds; public bool HasDevice => true;
    public AudioOut(Stream s) { new Thread(() => { var b = new byte[17640]; int k; try { while (!_stop && (k = s.Read(b)) > 0) _n += k; } catch { } _ended = true; }) { IsBackground = true }.Start(); }
    public void Start() => _w.Start(); public void Pause() => _w.Stop(); public void Dispose() => _stop = true;
}
public sealed class Mic : IDisposable
{
    public static string[] Devices() => new[] { "內建麥克風", "USB 麥克風" }; public float Level => Paused ? 0 : 0.3f + 0.3f * (float)Math.Abs(Math.Sin(_w.Elapsed.TotalSeconds * 3)); public bool Paused { get => !_w.IsRunning; set { if (value) _w.Stop(); else _w.Start(); } } public string? Error; public double Seconds => _w.Elapsed.TotalSeconds; readonly Stopwatch _w = Stopwatch.StartNew(); readonly string _p;
    public Mic(int d, string wav) { _p = wav; }
    public void Dispose() { _w.Stop(); var f = new float[(int)(44100 * Seconds)]; for (int i = 0; i < f.Length; i++) f[i] = (float)(0.3 * Math.Sin(i * 0.05)); WavFile.Write(_p, f, 44100); }
}
