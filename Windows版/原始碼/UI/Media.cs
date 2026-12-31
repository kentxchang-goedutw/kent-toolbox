using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>由 ffmpeg 解碼的播放器：能播的格式和能處理的格式完全相同。畫面跟著聲音的時間走。</summary>
sealed class Player : IDisposable
{
    readonly double _from; readonly Process? _vp, _ap; readonly AudioOut? _audio; readonly Stopwatch _sw = new(); readonly CancellationTokenSource _stop = new(); volatile bool _videoDone, _playing = true, _started; readonly double _len;
    public Player(MediaInfo m, double from, int w, int h, Action<WriteableBitmap>? show)
    {
        _from = from; _len = Math.Max(0.05, m.Duration - from); if (m.HasAudio) { _ap = Ff.Decode(new[] { "-ss", Ff.N(from), "-i", m.Path, "-map", "0:a:0", "-ac", "2", "-ar", AudioOut.Rate.ToString(), "-af", "aresample=async=1:first_pts=0", "-f", "s16le", "pipe:1" }); _audio = new AudioOut(_ap.StandardOutput.BaseStream); }
        if (show == null || !m.HasVideo) { _videoDone = true; Begin(); return; }
        double fps = Math.Clamp(m.Fps, 5, 30); _vp = Ff.Decode(new[] { "-ss", Ff.N(from), "-i", m.Path, "-map", "0:V:0", "-vf", $"scale={w}:{h}:flags=fast_bilinear,setsar=1,fps={Ff.N(fps)}", "-pix_fmt", "bgra", "-f", "rawvideo", "pipe:1" }); var st = _vp.StandardOutput.BaseStream; new Thread(() => Read(st, w, h, fps, show)) { IsBackground = true }.Start();
    }
    void Begin() { if (_started) return; _started = true; if (_playing) { _sw.Start(); _audio?.Start(); } }
    double Clock => _audio is { HasDevice: true, Ended: false } ? _audio.Seconds : _audio is { HasDevice: true } ? Math.Max(_audio.Seconds, _sw.Elapsed.TotalSeconds) : _sw.Elapsed.TotalSeconds;
    public double Position => _from + Math.Min(_len, _started ? Clock : 0);
    public bool Ended => _started && _videoDone && (_audio == null || _audio.Ended || !_audio.HasDevice && _sw.Elapsed.TotalSeconds >= _len) && (_audio != null || _sw.Elapsed.TotalSeconds >= _len - 0.05);
    public void Pause() { _playing = false; _sw.Stop(); _audio?.Pause(); }
    public void Resume() { _playing = true; if (_started) { _sw.Start(); _audio?.Start(); } }
    void Read(Stream s, int w, int h, double fps, Action<WriteableBitmap> show)
    {
        var buf = new byte[w * h * 4]; WriteableBitmap? bmp = null; var ct = _stop.Token;
        try
        {
            for (int n = 0; s.ReadAtLeast(buf, buf.Length, false) == buf.Length; n++)
            {
                if (n == 0) Begin(); double at = n / fps; while (!ct.IsCancellationRequested && (!_playing || Clock < at)) ct.WaitHandle.WaitOne(_playing ? Math.Clamp((int)((at - Clock) * 1000), 1, 40) : 30); if (ct.IsCancellationRequested) return; if (n > 0 && Clock - at > 0.12) continue;
                Dispatcher.UIThread.Invoke(() => { if (ct.IsCancellationRequested) return; bmp ??= new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque); using (var t = bmp.Lock()) for (int y = 0; y < h; y++) Marshal.Copy(buf, y * w * 4, t.Address + y * t.RowBytes, w * 4); show(bmp); }, DispatcherPriority.Render, ct);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException) { }
        finally { if (!ct.IsCancellationRequested) Begin(); _videoDone = true; }
    }
    public void Dispose() { _stop.Cancel(); _sw.Stop(); _audio?.Dispose(); Ff.Kill(_vp); Ff.Kill(_ap); }
}

/// <summary>播放畫面＋播放鈕＋時間軸。預覽結果和編輯時都用它。</summary>
public class MediaView : DockPanel
{
    MediaInfo? _m; Player? _p; double _at, _until = double.MaxValue; readonly Image _img = new() { Stretch = Stretch.Uniform }; readonly Border _screen; readonly Button _play; readonly Viewbox _playIcon = new() { Width = 22, Height = 22 }; readonly TextBlock _time = Ui.T("0:00", "", 14); readonly Slider _seek = new() { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center }; readonly DispatcherTimer _t = new() { Interval = TimeSpan.FromMilliseconds(40) }; bool _busy; CancellationTokenSource? _fc; int _w, _h; readonly Timeline? _wave;
    public event Action<double>? Moved; public double Position => _at; public bool Playing { get; private set; } public readonly StackPanel Extra = Ui.Row(6); public bool Loop;
    public MediaView(bool wave = false, bool slider = true)
    {
        _play = new Button { Content = _playIcon, Padding = new Thickness(11), CornerRadius = new CornerRadius(22) }; _play.Classes.Add("primary"); _play.Click += (_, _) => Toggle(); Avalonia.Automation.AutomationProperties.SetName(_play, "播放或暫停"); ToolTip.SetTip(_play, "播放或暫停（空白鍵）"); Icon(false);
        var bar = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto"), ColumnSpacing = 12, Margin = new Thickness(2, 8, 2, 0) }; bar.Children.Add(_play); Grid.SetColumn(_time, 1); _time.MinWidth = 96; bar.Children.Add(_time); Grid.SetColumn(_seek, 2); _seek.IsVisible = slider; bar.Children.Add(_seek); Grid.SetColumn(Extra, 3); bar.Children.Add(Extra); SetDock(bar, Dock.Bottom); Children.Add(bar);
        if (wave) { _wave = new Timeline { ReadOnly = true, Height = 130, IsVisible = false }; _wave.Seek += t => SeekTo(t); }
        _screen = new Border { Background = Ui.B("#1E2033"), CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = _img }; var pn = new Panel(); pn.Children.Add(_screen); if (_wave != null) { _wave.VerticalAlignment = VerticalAlignment.Center; _wave.Margin = new Thickness(18, 0); pn.Children.Add(_wave); } Children.Add(pn);
        _seek.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty && !_busy) SeekTo(_seek.Value); }; _t.Tick += (_, _) => Tick(); DetachedFromVisualTree += (_, _) => Stop();
    }
    void Icon(bool playing) => _playIcon.Child = Ui.Icon(playing ? "pause" : "play", 24, Brushes.White);
    public void Load(MediaInfo m)
    {
        Stop(); _m = m; _at = 0; _busy = true; _seek.Maximum = Math.Max(0.1, m.Duration); _seek.Value = 0; _seek.SmallChange = 1; _seek.LargeChange = Math.Max(1, m.Duration / 20); _busy = false; _screen.IsVisible = m.HasVideo; _img.Source = null; if (m.HasVideo) { double k = Math.Min(1, Math.Min(960.0 / m.W, 720.0 / m.H)); _w = Ff.Even(m.W * k); _h = Ff.Even(m.H * k); Still(0); }
        if (_wave != null) { _wave.IsVisible = !m.HasVideo; if (!m.HasVideo) { _wave.Set(m.Duration, null); Task.Run(() => { try { return Ff.Peaks(m.Path, m.Duration, 1600); } catch { return null; } }).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (_m == m) _wave.Set(m.Duration, t.Result); })); } } Show();
    }
    public void Unload() { Stop(); _m = null; _img.Source = null; }
    void Show() { double d = _m?.Duration ?? 0; _time.Text = $"{MediaInfo.Clock(_at, d < 60)} / {MediaInfo.Clock(d, d < 60)}"; _busy = true; _seek.Value = _at; _busy = false; if (_wave != null) { _wave.Cursor_ = _at; _wave.InvalidateVisual(); } Moved?.Invoke(_at); }
    void Tick() { if (_p == null) return; _at = Math.Min(_p.Position, _m!.Duration); if (_at >= _until) { double u = _until; Pause(); _at = Math.Min(u, _m.Duration); Show(); return; } Show(); if (_p.Ended) { bool loop = Loop; Stop(); _at = 0; if (loop) Play(); else { _at = _m.Duration; Show(); _at = 0; } } }
    public void Toggle() { if (Playing) Pause(); else Play(); }
    public void Play(double? from = null, double until = double.MaxValue)
    {
        if (_m == null) return; _until = until; if (from != null) { Kill(); _at = from.Value; } if (_at >= _m.Duration - 0.03) { Kill(); _at = 0; } _fc?.Cancel(); Playing = true; Icon(true); if (_p != null) _p.Resume(); else _p = new Player(_m, _at, _w, _h, _m.HasVideo ? b => { if (_img.Source != b) _img.Source = b; else _img.InvalidateVisual(); } : null); _t.Start();
    }
    public void Pause() { if (!Playing) return; Playing = false; Icon(false); _t.Stop(); _p?.Pause(); }
    void Kill() { _t.Stop(); _p?.Dispose(); _p = null; }
    public void Stop() { Kill(); if (Playing) { Playing = false; Icon(false); } }
    public void SeekTo(double t) { if (_m == null) return; bool pl = Playing; Kill(); _at = Math.Clamp(t, 0, _m.Duration); _until = double.MaxValue; if (pl) { _fc?.Cancel(); _p = null; Debounce(() => { if (Playing) Play(); }); Show(); } else { Show(); Still(_at); } }
    int _g; void Debounce(Action a) { int g = ++_g; DispatcherTimer.RunOnce(() => { if (g == _g) a(); }, TimeSpan.FromMilliseconds(120)); }
    /// <summary>暫停時拖曳時間軸，只取那一格畫面。</summary>
    void Still(double t)
    {
        if (_m is not { HasVideo: true } m) return; _fc?.Cancel(); var c = _fc = new CancellationTokenSource(); Task.Run(async () => { await Task.Delay(60, c.Token); return Ff.Frame(m.Path, Math.Min(t, Math.Max(0, m.Duration - 0.05)), 1280, c.Token); }, c.Token).ContinueWith(r => Dispatcher.UIThread.Post(() => { if (!c.IsCancellationRequested && _m == m && r.IsCompletedSuccessfully) _img.Source = new Bitmap(new MemoryStream(r.Result)); }));
    }
}

/// <summary>波形時間軸：拖曳框片段、拉邊緣調整、滾輪放大。</summary>
public class Timeline : Control
{
    public double Duration = 1, Cursor_; public List<Seg> Segs = new(); public Seg? Sel; public bool ReadOnly, Points, Single; public string SegColor = "#F7A6BC"; float[]? _peaks; double _v0, _v1 = 1; const double Top = 22;
    public event Action<double>? Seek; public event Action? Edited, SelChanged, ViewChanged; enum Drag { None, Scrub, A, B, New } Drag _d; double _x0, _t0; Seg? _new;
    public Timeline() { ClipToBounds = true; Focusable = true; Cursor = new Cursor(StandardCursorType.Hand); }
    public void Set(double dur, float[]? peaks) { if (dur != Duration || peaks == null) { Duration = Math.Max(0.01, dur); _v0 = 0; _v1 = Duration; } _peaks = peaks; InvalidateVisual(); ViewChanged?.Invoke(); }
    public double ViewStart => _v0; public double ViewLen => _v1 - _v0;
    public void Zoom(double k, double? at = null) { double c = at ?? (Cursor_ >= _v0 && Cursor_ <= _v1 ? Cursor_ : (_v0 + _v1) / 2), len = Math.Clamp(ViewLen * k, Math.Min(1, Duration), Duration), r = (c - _v0) / ViewLen; View(c - r * len, len); }
    public void View(double start, double len) { len = Math.Min(len, Duration); _v0 = Math.Clamp(start, 0, Duration - len); _v1 = _v0 + len; InvalidateVisual(); ViewChanged?.Invoke(); }
    double X(double t) => (t - _v0) / ViewLen * Bounds.Width; double T(double x) => Math.Clamp(_v0 + x / Math.Max(1, Bounds.Width) * ViewLen, 0, Duration);
    /// <summary>播放超出畫面時跟著捲動。</summary>
    public void Follow(double t) { Cursor_ = t; if (ViewLen < Duration - 0.01 && _d == Drag.None && (t < _v0 || t > _v1)) View(t - ViewLen * 0.1, ViewLen); InvalidateVisual(); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { if (ReadOnly) return; if ((e.KeyModifiers & KeyModifiers.Shift) != 0 || Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y)) View(_v0 - (e.Delta.X + ((e.KeyModifiers & KeyModifiers.Shift) != 0 ? e.Delta.Y : 0)) * ViewLen * 0.1, ViewLen); else Zoom(e.Delta.Y > 0 ? 0.8 : 1.25, T(e.GetPosition(this).X)); e.Handled = true; }
    (Seg?, Drag) Hit(Point p) { if (p.Y < Top || Points) return (null, Drag.None); foreach (var s in Segs.OrderByDescending(s => s == Sel)) { if (Math.Abs(p.X - X(s.A)) < 8) return (s, Drag.A); if (Math.Abs(p.X - X(s.B)) < 8) return (s, Drag.B); } return (Segs.FirstOrDefault(s => T(p.X) > s.A && T(p.X) < s.B), Drag.None); }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this); Focus(); e.Pointer.Capture(this); _x0 = p.X; _t0 = T(p.X); e.Handled = true; if (ReadOnly || Points || p.Y < Top) { _d = Drag.Scrub; Go(_t0); return; } var (s, d) = Hit(p); if (s != null && s != Sel) { Sel = s; SelChanged?.Invoke(); } if (d != Drag.None) { _d = d; Go(d == Drag.A ? s!.A : s!.B); } else if (s != null) { _d = Drag.Scrub; Go(_t0); } else { _d = Drag.New; _new = null; } InvalidateVisual();
    }
    void Go(double t) { Cursor_ = t; Seek?.Invoke(t); InvalidateVisual(); }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this); double t = T(p.X); if (_d == Drag.None) { if (!ReadOnly) Cursor = new Cursor(Hit(p).Item2 != Drag.None ? StandardCursorType.SizeWestEast : p.Y < Top || Points ? StandardCursorType.Hand : StandardCursorType.Ibeam); return; }
        switch (_d)
        {
            case Drag.Scrub: Go(t); break; case Drag.A: Sel!.A = Math.Min(t, Sel.B - 0.05); Go(Sel.A); Edited?.Invoke(); break; case Drag.B: Sel!.B = Math.Max(t, Sel.A + 0.05); Go(Sel.B); Edited?.Invoke(); break;
            case Drag.New: if (_new == null) { if (Math.Abs(p.X - _x0) < 5) return; if (Single) Segs.Clear(); _new = new Seg(_t0, t); Segs.Add(_new); Sel = _new; } _new.A = Math.Min(_t0, t); _new.B = Math.Max(_t0, t); Go(t); SelChanged?.Invoke(); break;
        }
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { if (_d == Drag.New) { if (_new == null) { Sel = null; SelChanged?.Invoke(); Go(_t0); } else { if (_new.Len < 0.05) _new.B = Math.Min(Duration, _new.A + 0.05); Go(_new.A); } } var was = _d; _d = Drag.None; if (was is Drag.New && _new != null || was is Drag.A or Drag.B) Edited?.Invoke(); _new = null; InvalidateVisual(); }
    public override void Render(DrawingContext g)
    {
        double w = Bounds.Width, h = Bounds.Height, mid = Top + (h - Top) / 2; g.DrawRectangle(Ui.B("#F3F6FC"), null, new RoundedRect(new Rect(0, 0, w, h), 12)); g.FillRectangle(Ui.B("#DCE5F7"), new Rect(0, 0, w, Top));
        double[] steps = { 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600 }; double step = steps.FirstOrDefault(s => s / ViewLen * w > 64, 7200); for (double t = Math.Ceiling(_v0 / step) * step; t <= _v1; t += step) { double x = X(t); g.DrawLine(new Pen(Ui.B("#A9BCE6"), 1), new Point(x, Top - 6), new Point(x, Top)); var f = new FormattedText(MediaInfo.Clock(t, step < 1), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font(Fonts.Round)), 11.5, Ui.Sub); if (x + f.Width + 4 < w) g.DrawText(f, new Point(x + 4, 3)); }
        foreach (var s in Segs) if (!Points) { double a = X(s.A), b = X(s.B); g.FillRectangle(new SolidColorBrush(Color.Parse(SegColor), s == Sel ? 0.62 : 0.36), new Rect(a, Top, Math.Max(1, b - a), h - Top)); }
        if (_peaks != null) { var pen = new Pen(Ui.B("#4C78F0"), 1.4); double amp = (h - Top) / 2 - 6; for (double x = 0; x < w; x += 2) { int i0 = (int)(T(x) / Duration * _peaks.Length), i1 = Math.Max(i0 + 1, (int)(T(x + 2) / Duration * _peaks.Length)); float m = 0; for (int i = Math.Max(0, i0); i < Math.Min(i1, _peaks.Length); i++) m = Math.Max(m, _peaks[i]); double y = Math.Max(0.8, Math.Sqrt(m) * amp); g.DrawLine(pen, new Point(x, mid - y), new Point(x, mid + y)); } } else g.DrawLine(new Pen(Ui.B("#A9BCE6"), 1), new Point(0, mid), new Point(w, mid));
        foreach (var s in Segs) { double a = X(s.A), b = X(s.B); if (Points) { g.DrawLine(new Pen(Ui.B("#E8527C"), 2.5), new Point(a, Top), new Point(a, h)); g.DrawEllipse(Ui.B("#E8527C"), null, new Point(a, Top + 8), 6, 6); continue; } var c = Ui.B(s == Sel ? "#D93C6C" : "#EE8FAC"); foreach (var x in new[] { a, b }) { g.DrawLine(new Pen(c, 2.5), new Point(x, Top), new Point(x, h)); if (s == Sel) g.DrawRectangle(c, null, new RoundedRect(new Rect(x - 5, mid - 13, 10, 26), 5)); } }
        double cx = X(Cursor_); if (cx >= -1 && cx <= w + 1) { g.DrawLine(new Pen(Ui.B("#2B2A45"), 1.6), new Point(cx, 0), new Point(cx, h)); var tr = new StreamGeometry(); using (var c = tr.Open()) { c.BeginFigure(new(cx - 6, 0), true); c.LineTo(new(cx + 6, 0)); c.LineTo(new(cx, 9)); c.EndFigure(true); } g.DrawGeometry(Ui.B("#2B2A45"), null, tr); }
    }
}
