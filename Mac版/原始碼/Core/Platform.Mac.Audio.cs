using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ToolBox.Core;

/// <summary>macOS 的聲音佇列（AudioToolbox）。</summary>
static class Aq
{
    const string L = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    [StructLayout(LayoutKind.Sequential)] public struct Format { public double Rate; public uint Id, Flags, BytesPerPacket, FramesPerPacket, BytesPerFrame, Channels, Bits, Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct Buffer { public uint Capacity; public nint Data; public uint Size; public nint User; public uint DescCapacity; public nint Descs; public uint DescCount; }
    [StructLayout(LayoutKind.Sequential, Size = 64)] public struct Time { public double Sample; }
    public static Format Pcm(int rate, int ch) => new() { Rate = rate, Id = 0x6C70636D /* lpcm */, Flags = 4 | 8 /* 有號整數、緊密排列 */, BytesPerPacket = (uint)(ch * 2), FramesPerPacket = 1, BytesPerFrame = (uint)(ch * 2), Channels = (uint)ch, Bits = 16 };
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Output(nint user, nint queue, nint buffer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Input(nint user, nint queue, nint buffer, nint time, uint packets, nint descs);
    [DllImport(L)] public static extern int AudioQueueNewOutput(in Format f, Output cb, nint user, nint loop, nint mode, uint flags, out nint q);
    [DllImport(L)] public static extern int AudioQueueNewInput(in Format f, Input cb, nint user, nint loop, nint mode, uint flags, out nint q);
    [DllImport(L)] public static extern int AudioQueueAllocateBuffer(nint q, uint size, out nint buffer);
    [DllImport(L)] public static extern int AudioQueueEnqueueBuffer(nint q, nint buffer, uint packets, nint descs);
    [DllImport(L)] public static extern int AudioQueueStart(nint q, nint time);
    [DllImport(L)] public static extern int AudioQueuePause(nint q);
    [DllImport(L)] public static extern int AudioQueueStop(nint q, byte immediate);
    [DllImport(L)] public static extern int AudioQueueDispose(nint q, byte immediate);
    [DllImport(L)] public static extern int AudioQueueGetCurrentTime(nint q, nint timeline, out Time time, nint discontinuity);
}

/// <summary>把 44100 Hz 立體聲 PCM 送到喇叭，並回報播到第幾秒，讓畫面跟著聲音走。</summary>
public sealed class AudioOut : IDisposable
{
    public const int Rate = 44100; const int Bytes = Rate * 4 / 10, Count = 5;
    readonly Stream _src; nint _q; readonly Aq.Output _cb; readonly BlockingCollection<nint> _free = new(); readonly Thread _t; readonly object _gate = new();
    volatile bool _stop, _ended; readonly Stopwatch _sw = new(); long _all; double _last;
    public bool HasDevice { get; }
    public bool Ended => _ended && (HasDevice || Seconds >= _all / (Rate * 4.0));
    public AudioOut(Stream pcm)
    {
        _src = pcm; _cb = (_, _, b) => { try { _free.Add(b); } catch (ObjectDisposedException) { } };
        var f = Aq.Pcm(Rate, 2); if (Aq.AudioQueueNewOutput(f, _cb, 0, 0, 0, 0, out _q) != 0) _q = 0; HasDevice = _q != 0;
        if (_q != 0) for (int i = 0; i < Count; i++) if (Aq.AudioQueueAllocateBuffer(_q, Bytes, out var b) == 0) _free.Add(b);
        _t = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; _t.Start();
    }
    void Loop()
    {
        var data = new byte[Bytes];
        try
        {
            if (_q == 0) { int k; while (!_stop && (k = _src.Read(data)) > 0) _all += k; return; }   // 沒有音效裝置：只把資料讀完
            var playing = new HashSet<nint>(); bool eof = false;
            while (!_stop)
            {
                if (!_free.TryTake(out var p, 20)) continue;
                playing.Remove(p);
                if (!eof)
                {
                    int n = _src.ReadAtLeast(data, Bytes, false); if (n < Bytes) eof = true;
                    if (n > 0)
                    {
                        var b = Marshal.PtrToStructure<Aq.Buffer>(p); Marshal.Copy(data, 0, b.Data, n); b.Size = (uint)n; Marshal.StructureToPtr(b, p, false);
                        if (Aq.AudioQueueEnqueueBuffer(_q, p, 0, 0) == 0) playing.Add(p); else eof = true;
                    }
                }
                if (eof && playing.Count == 0) break;   // 讀完，而且都播完了
            }
        }
        catch { }
        finally { _ended = true; }
    }
    public double Seconds
    {
        get
        {
            lock (_gate)
            {
                if (_q == 0 || _ended) return Math.Max(_last, HasDevice ? 0 : _sw.Elapsed.TotalSeconds);
                if (Aq.AudioQueueGetCurrentTime(_q, 0, out var t, 0) != 0 || t.Sample < 0) return _last; return _last = Math.Max(_last, t.Sample / Rate);
            }
        }
    }
    public void Start() { _sw.Start(); lock (_gate) if (_q != 0) Aq.AudioQueueStart(_q, 0); }
    public void Pause() { _sw.Stop(); lock (_gate) if (_q != 0) Aq.AudioQueuePause(_q); }
    public void Dispose()
    {
        _stop = true; _t.Join(500);
        lock (_gate) { if (_q == 0) return; var q = _q; _q = 0; Aq.AudioQueueStop(q, 1); Aq.AudioQueueDispose(q, 1); }
        GC.KeepAlive(_cb);
    }
}

/// <summary>麥克風權限。沒有權限時系統不會回報錯誤，只會錄到靜音，所以要自己檢查。</summary>
public static unsafe class MicAccess
{
    const string O = "/usr/lib/libobjc.dylib";
    [DllImport(O)] static extern nint objc_getClass(string name);
    [DllImport(O)] static extern nint sel_registerName(string name);
    [DllImport(O, EntryPoint = "objc_msgSend")] static extern nint Send(nint self, nint sel, nint arg);
    [DllImport(O, EntryPoint = "objc_msgSend")] static extern nint SendText(nint self, nint sel, string arg);
    static readonly nint Class, Sel, Audio;
    static MicAccess()
    {
        try
        {
            NativeLibrary.Load("/System/Library/Frameworks/AVFoundation.framework/AVFoundation"); Class = objc_getClass("AVCaptureDevice"); Sel = sel_registerName("authorizationStatusForMediaType:");
            Audio = Send(SendText(objc_getClass("NSString"), sel_registerName("stringWithUTF8String:"), "soun"), sel_registerName("retain"), 0);
        }
        catch { Class = 0; }
    }
    static int Status => Class == 0 ? 3 : (int)Send(Class, Sel, Audio);
    public static bool Denied => Status is 1 or 2;
    // Objective-C 的 block，系統問完後會呼叫 Answered
    [StructLayout(LayoutKind.Sequential)] struct Block { public nint Isa; public int Flags, Reserved; public nint Invoke; public nint Desc; }
    [DllImport(O, EntryPoint = "objc_msgSend")] static extern void SendAsk(nint self, nint sel, nint type, nint block);
    static nint _block; static TaskCompletionSource<bool>? _wait;
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(System.Runtime.CompilerServices.CallConvCdecl) })] static void Answered(nint block, byte ok) => _wait?.TrySetResult(ok != 0);
    /// <summary>第一次使用時請系統詢問權限，等待期間畫面不會卡住。傳回可不可以錄音。</summary>
    public static Task<bool> Ask(bool force = false)
    {
        if (Status != 0 && !force) return Task.FromResult(!Denied); if (_wait is { Task.IsCompleted: false }) return _wait.Task;
        if (_block == 0)
        {
            var d = (ulong*)NativeMemory.AllocZeroed(16); d[1] = (ulong)sizeof(Block); var b = (Block*)NativeMemory.AllocZeroed((nuint)sizeof(Block));
            b->Isa = NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteGlobalBlock"); b->Flags = 1 << 28; b->Invoke = (nint)(delegate* unmanaged[Cdecl]<nint, byte, void>)&Answered; b->Desc = (nint)d; _block = (nint)b;
        }
        _wait = new(TaskCreationOptions.RunContinuationsAsynchronously); SendAsk(Class, sel_registerName("requestAccessForMediaType:completionHandler:"), Audio, _block); return _wait.Task;
    }
}

/// <summary>麥克風錄音（系統目前選的輸入裝置），直接寫進 WAV 檔。</summary>
public sealed class Mic : IDisposable
{
    public const int Rate = 44100; const int Bytes = Rate * 2 / 10, Count = 8;
    public static string[] Devices() => new[] { "系統目前的麥克風" };
    public float Level; public bool Paused; public double Seconds => _n / (Rate * 2.0); public string? Error;
    nint _q; long _n; readonly FileStream _f; readonly Aq.Input _cb; readonly object _gate = new(); volatile bool _stop;
    const string Fail = "無法使用麥克風。\n請確認麥克風已接好，並到「系統設定 → 隱私權與安全性 → 麥克風」允許剛好全能工具箱。";
    /// <summary>先確認權限再開始錄音。</summary>
    public static async Task<Mic> Open(string wav) { if (!await MicAccess.Ask()) throw new UserError(Fail); return new Mic(-1, wav); }
    public Mic(int device, string wav)
    {
        _cb = Received; var f = Aq.Pcm(Rate, 1);
        if (MicAccess.Denied || Aq.AudioQueueNewInput(f, _cb, 0, 0, 0, 0, out _q) != 0) throw new UserError(Fail);
        _f = File.Create(wav); WavFile.Header(_f, Rate, 1, 0);
        for (int i = 0; i < Count; i++) if (Aq.AudioQueueAllocateBuffer(_q, Bytes, out var b) == 0) Aq.AudioQueueEnqueueBuffer(_q, b, 0, 0);
        if (Aq.AudioQueueStart(_q, 0) != 0) { Aq.AudioQueueDispose(_q, 1); _q = 0; _f.Dispose(); throw new UserError(Fail); }
    }
    void Received(nint user, nint queue, nint buffer, nint time, uint packets, nint descs)
    {
        var h = Marshal.PtrToStructure<Aq.Buffer>(buffer); int n = (int)h.Size;
        if (n > 0)
        {
            var b = new byte[n]; Marshal.Copy(h.Data, b, 0, n); float m = 0; for (int i = 0; i + 1 < n; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(b, i)) / 32768f); Level = m;
            lock (_gate) if (!Paused && _f.CanWrite) try { _f.Write(b, 0, n); _n += n; } catch (IOException e) { Error = "寫入檔案失敗：" + e.Message; }
        }
        if (!_stop) Aq.AudioQueueEnqueueBuffer(queue, buffer, 0, 0);
    }
    public void Dispose()
    {
        if (_q == 0) return; var q = _q; _q = 0; _stop = true; Aq.AudioQueueStop(q, 1); Aq.AudioQueueDispose(q, 1);
        lock (_gate) { _f.Position = 0; WavFile.Header(_f, Rate, 1, _n); _f.Dispose(); }
        GC.KeepAlive(_cb);
    }
}
