using System.IO.Compression;
using System.Runtime.InteropServices;
using Windows.Media.SpeechSynthesis;

namespace ToolBox.Core;

/// <summary>只有 Windows 版使用的影音功能：內附元件、播放、錄音、朗讀。</summary>
public static partial class Platform
{
    public static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "剛好全能工具箱");
    static string? _dir; static readonly object Lock = new();
    /// <summary>把內附的影音元件（ffmpeg、語音辨識、VC++ 執行環境）解到使用者資料夾，每個版本只做一次。</summary>
    public static string Parts()
    {
        lock (Lock)
        {
            if (_dir != null) return _dir; using var s = typeof(Platform).Assembly.GetManifestResourceStream("native.tar.br") ?? throw new UserError("程式檔案不完整，請重新下載。"); var root = Path.Combine(Local, "元件"); var dir = Path.Combine(root, typeof(Platform).Assembly.GetName().Version!.ToString(3) + "-2"); var lib = Path.Combine(dir, "runtimes", "win-x64"); Directory.CreateDirectory(lib);
            // 解完才寫 ok，中途關閉時下次會重新檢查
            var ok = Path.Combine(dir, "ok"); if (File.Exists(ok) && File.ReadAllLines(ok).All(l => { var p = l.Split('|'); var f = new FileInfo(Path.Combine(dir, p[0])); return f.Exists && f.Length.ToString() == p[1]; })) { Old(); return _dir = dir; }
            var done = new List<string>(); using var z = new System.Formats.Tar.TarReader(new BrotliStream(s, CompressionMode.Decompress)); while (z.GetNextEntry() is { } e)
            {
                var name = Path.GetFileName(e.Name); if (name == "" || e.DataStream == null) continue; if (name.Contains("whisper")) name = Path.Combine("runtimes", "win-x64", name); done.Add($"{name}|{e.Length}"); var to = Path.Combine(dir, name); if (File.Exists(to) && new FileInfo(to).Length == e.Length) continue; var tmp = to + "." + Environment.ProcessId; e.ExtractToFile(tmp, true); try { File.Move(tmp, to, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException && File.Exists(to)) { File.Delete(tmp); }
            }
            File.WriteAllLines(ok, done); Old(); void Old() { foreach (var old in Directory.GetDirectories(root)) if (old != dir) try { Directory.Delete(old, true); } catch { } }
            return _dir = dir;
        }
    }
    public static string Ffmpeg() => Path.Combine(Parts(), "ffmpeg.exe");
    static bool _vc;
    /// <summary>先載入內附的 VC++ 執行環境，電腦沒有安裝時也能使用語音辨識和去背。</summary>
    public static void LoadNative() { lock (Lock) { if (_vc) return; _vc = true; } foreach (var d in new[] { "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "vcomp140.dll" }) NativeLibrary.TryLoad(Path.Combine(Parts(), d), out _); }
    public static string? WhisperDir() { LoadNative(); foreach (var d in new[] { "ggml-base-whisper.dll", "ggml-cpu-whisper.dll", "ggml-whisper.dll" }) NativeLibrary.TryLoad(Path.Combine(Parts(), "runtimes", "win-x64", d), out _); return Path.Combine(Parts(), "whisper.dll"); }   // Whisper.net 會到這個位置旁邊的 runtimes\win-x64 找

    // ───── 朗讀 ─────
    public static string[] Voices() { try { return SpeechSynthesizer.AllVoices.OrderBy(v => v.Language.StartsWith("zh-TW") ? 0 : v.Language.StartsWith("zh") ? 1 : v.Language.StartsWith("en") ? 2 : 3).Select(Name).ToArray(); } catch { return Array.Empty<string>(); } }
    static string Name(VoiceInformation v) => $"{v.DisplayName.Replace("Microsoft ", "")}（{Lang(v.Language)}{(v.Gender == VoiceGender.Male ? "男聲" : "女聲")}）";
    static string Lang(string t) => t.StartsWith("zh-TW") ? "中文 " : t.StartsWith("zh-HK") ? "粵語 " : t.StartsWith("zh") ? "中文（中國）" : t.StartsWith("en-US") ? "英文 美式 " : t.StartsWith("en-GB") ? "英文 英式 " : t.StartsWith("en") ? "英文 " : t.StartsWith("ja") ? "日文 " : t + " ";
    /// <summary>用電腦內建的語音念出文字，傳回 WAV。rate 0.5–2，pitch 0–2。</summary>
    public static byte[] Speak(string text, string voice, double rate, double pitch) => Task.Run(async () =>
    {
        using var s = new SpeechSynthesizer(); var v = SpeechSynthesizer.AllVoices.FirstOrDefault(x => Name(x) == voice); if (v != null) s.Voice = v; s.Options.SpeakingRate = Math.Clamp(rate, 0.5, 3); s.Options.AudioPitch = Math.Clamp(pitch, 0, 2);
        using var r = await s.SynthesizeTextToStreamAsync(text); using var i = r.AsStreamForRead(); var ms = new MemoryStream(); await i.CopyToAsync(ms); return ms.ToArray();
    }).GetAwaiter().GetResult();
    public const string NoVoice = "這台電腦沒有可用的語音。\n請到 Windows「設定 → 時間與語言 → 語音」新增中文（台灣）語音。";
    public static void KeepAwake(bool on) => SetThreadExecutionState(on ? 0x80000003u : 0x80000000u);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
}

[StructLayout(LayoutKind.Sequential, Pack = 2)] struct WaveFormat { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Align, Bits, Extra; public static WaveFormat Pcm(int rate, int ch) => new() { Tag = 1, Channels = (ushort)ch, Rate = (uint)rate, Bits = 16, Align = (ushort)(ch * 2), Bytes = (uint)(rate * ch * 2) }; }
[StructLayout(LayoutKind.Sequential)] struct WaveHdr { public nint Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WaveInCaps { public ushort Mid, Pid; public uint Ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Formats; public ushort Channels, Reserved; }
static class Mm
{
    const string L = "winmm.dll"; public const uint Done = 1;
    [DllImport(L)] public static extern int waveOutOpen(out nint h, uint dev, ref WaveFormat f, nint cb, nint inst, uint flags);
    [DllImport(L)] public static extern int waveOutPrepareHeader(nint h, nint hdr, int size); [DllImport(L)] public static extern int waveOutUnprepareHeader(nint h, nint hdr, int size); [DllImport(L)] public static extern int waveOutWrite(nint h, nint hdr, int size);
    [DllImport(L)] public static extern int waveOutPause(nint h); [DllImport(L)] public static extern int waveOutRestart(nint h); [DllImport(L)] public static extern int waveOutReset(nint h); [DllImport(L)] public static extern int waveOutClose(nint h);
    [DllImport(L)] public static extern int waveOutGetPosition(nint h, ref MmTime t, int size);
    [DllImport(L)] public static extern int waveInGetNumDevs(); [DllImport(L, CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")] public static extern int waveInGetDevCaps(nint id, out WaveInCaps c, int size);
    [DllImport(L)] public static extern int waveInOpen(out nint h, uint dev, ref WaveFormat f, nint cb, nint inst, uint flags); [DllImport(L)] public static extern int waveInPrepareHeader(nint h, nint hdr, int size); [DllImport(L)] public static extern int waveInUnprepareHeader(nint h, nint hdr, int size);
    [DllImport(L)] public static extern int waveInAddBuffer(nint h, nint hdr, int size); [DllImport(L)] public static extern int waveInStart(nint h); [DllImport(L)] public static extern int waveInReset(nint h); [DllImport(L)] public static extern int waveInClose(nint h);
    public static readonly int H = Marshal.SizeOf<WaveHdr>();
}
[StructLayout(LayoutKind.Sequential)] struct MmTime { public uint Type, Value, Pad; }

/// <summary>把 44100 Hz 立體聲 PCM 送到喇叭，並回報播到第幾秒，讓畫面跟著聲音走。</summary>
public sealed class AudioOut : IDisposable
{
    public const int Rate = 44100; const int Bytes = Rate * 4 / 10, Count = 5;
    readonly Stream _src; nint _h; readonly nint[] _hdr = new nint[Count]; readonly Thread? _t; volatile bool _stop, _eof; volatile bool _run; readonly System.Diagnostics.Stopwatch _sw = new(); volatile bool _ended;
    long _all; public bool Ended => _ended && (HasDevice || Seconds >= _all / (Rate * 4.0));
    public AudioOut(Stream pcm)
    {
        _src = pcm; var f = WaveFormat.Pcm(Rate, 2); if (Mm.waveOutOpen(out _h, 0xFFFFFFFF, ref f, 0, 0, 0) != 0) _h = 0; HasDevice = _h != 0;
        if (_h != 0) { Mm.waveOutPause(_h); for (int i = 0; i < Count; i++) { _hdr[i] = Marshal.AllocHGlobal(Mm.H); Marshal.StructureToPtr(new WaveHdr { Data = Marshal.AllocHGlobal(Bytes), Length = Bytes, Flags = Mm.Done }, _hdr[i], false); } }
        _t = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; _t.Start();
    }
    void Loop()
    {
        var b = new byte[Bytes]; bool[] prep = new bool[Count];
        try
        {
            if (_h == 0) { int k; while (!_stop && (k = _src.Read(b)) > 0) _all += k; return; }   // 沒有音效裝置：只把資料讀完
            while (!_stop)
            {
                bool busy = false;
                for (int i = 0; i < Count && !_stop; i++)
                {
                    var h = Marshal.PtrToStructure<WaveHdr>(_hdr[i]); if ((h.Flags & Mm.Done) == 0) { busy = true; continue; } if (prep[i]) { Mm.waveOutUnprepareHeader(_h, _hdr[i], Mm.H); prep[i] = false; } if (_eof) continue;
                    int n = _src.ReadAtLeast(b, Bytes, false); if (n < Bytes) _eof = true; if (n == 0) continue; Marshal.Copy(b, 0, h.Data, n); h.Length = (uint)n; h.Flags = 0; Marshal.StructureToPtr(h, _hdr[i], false);
                    if (Mm.waveOutPrepareHeader(_h, _hdr[i], Mm.H) != 0 || Mm.waveOutWrite(_h, _hdr[i], Mm.H) != 0) { _eof = true; continue; } prep[i] = true; busy = true;
                }
                if (_eof && !busy) break; Thread.Sleep(12);
            }
        }
        catch { }
        finally
        {
            if (_h != 0) { Mm.waveOutReset(_h); for (int i = 0; i < Count; i++) { if (prep[i]) Mm.waveOutUnprepareHeader(_h, _hdr[i], Mm.H); Marshal.FreeHGlobal(Marshal.PtrToStructure<WaveHdr>(_hdr[i]).Data); Marshal.FreeHGlobal(_hdr[i]); } var h = _h; _h = 0; Mm.waveOutClose(h); }
            _ended = true;
        }
    }
    double _last;
    public double Seconds
    {
        get
        {
            if (_h == 0 || _ended) return Math.Max(_last, _sw.Elapsed.TotalSeconds); var t = new MmTime { Type = 4 }; if (Mm.waveOutGetPosition(_h, ref t, Marshal.SizeOf<MmTime>()) != 0 || t.Type != 4) return _sw.Elapsed.TotalSeconds; return _last = t.Value / (Rate * 4.0);
        }
    }
    public bool HasDevice { get; }
    public void Start() { _run = true; _sw.Start(); if (_h != 0) Mm.waveOutRestart(_h); }
    public void Pause() { _run = false; _sw.Stop(); if (_h != 0) Mm.waveOutPause(_h); }
    public void Dispose() { _stop = true; }
}

/// <summary>麥克風錄音，直接寫進 WAV 檔。</summary>
public sealed class Mic : IDisposable
{
    public const int Rate = 44100; const int Bytes = Rate * 2 / 10, Count = 8;
    public static string[] Devices() { try { var l = new List<string>(); for (int i = 0; i < Mm.waveInGetNumDevs(); i++) if (Mm.waveInGetDevCaps(i, out var c, Marshal.SizeOf<WaveInCaps>()) == 0) l.Add(c.Name); return l.ToArray(); } catch { return Array.Empty<string>(); } }
    public float Level; public bool Paused; public double Seconds => _n / (Rate * 2.0); public string? Error;
    nint _h; readonly nint[] _hdr = new nint[Count]; readonly Thread _t; volatile bool _stop; long _n; readonly FileStream _f;
    public Mic(int device, string wav)
    {
        var f = WaveFormat.Pcm(Rate, 1); int r = Mm.waveInOpen(out _h, device < 0 ? 0xFFFFFFFF : (uint)device, ref f, 0, 0, 0); if (r != 0) throw new UserError("無法使用麥克風。\n請確認麥克風已接好，並到 Windows「設定 → 隱私權與安全性 → 麥克風」允許桌面應用程式存取。");
        _f = File.Create(wav); WavFile.Header(_f, Rate, 1, 0);
        for (int i = 0; i < Count; i++) { _hdr[i] = Marshal.AllocHGlobal(Mm.H); Marshal.StructureToPtr(new WaveHdr { Data = Marshal.AllocHGlobal(Bytes), Length = Bytes }, _hdr[i], false); Mm.waveInPrepareHeader(_h, _hdr[i], Mm.H); Mm.waveInAddBuffer(_h, _hdr[i], Mm.H); }
        Mm.waveInStart(_h); _t = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; _t.Start();
    }
    void Loop()
    {
        var b = new byte[Bytes]; int next = 0;
        while (true)
        {
            var h = Marshal.PtrToStructure<WaveHdr>(_hdr[next]);
            if ((h.Flags & Mm.Done) == 0) { if (_stop) break; Thread.Sleep(10); continue; }
            int n = (int)h.Recorded; if (n > 0) { Marshal.Copy(h.Data, b, 0, n); float m = 0; for (int i = 0; i + 1 < n; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(b, i)) / 32768f); Level = m; if (!Paused) try { _f.Write(b, 0, n); _n += n; } catch (IOException e) { Error = e.Message; } }
            if (_stop) break; h.Flags &= ~Mm.Done; h.Recorded = 0; Marshal.StructureToPtr(h, _hdr[next], false); Mm.waveInAddBuffer(_h, _hdr[next], Mm.H); next = (next + 1) % Count;
        }
    }
    public void Dispose()
    {
        if (_h == 0) return; _stop = true; _t.Join(2000); var h = _h; _h = 0; Mm.waveInReset(h); foreach (var p in _hdr) { Mm.waveInUnprepareHeader(h, p, Mm.H); Marshal.FreeHGlobal(Marshal.PtrToStructure<WaveHdr>(p).Data); Marshal.FreeHGlobal(p); } Mm.waveInClose(h);
        _f.Position = 0; WavFile.Header(_f, Rate, 1, _n); _f.Dispose();
    }
}
