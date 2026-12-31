using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>剪影片、剪聲音：看畫面或波形，拖曳框出片段。</summary>
public class TimelineEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly Tool _tool; readonly ITimeline _t; readonly MediaView _v = new(false, false); readonly Timeline _line = new() { Height = 118 }; readonly ScrollBar _sb = new() { Orientation = Orientation.Horizontal, AllowAutoHide = false, Visibility = ScrollBarVisibility.Visible }; readonly StackPanel _rows = new() { Spacing = 5 }; readonly TextBlock _hint = Ui.T("", "sub", 13.5); MediaInfo? _m; bool _busy; readonly WrapPanel _bar = new() { Margin = new Thickness(0, 8, 0, 0) }; readonly bool _video; readonly Stack<List<Seg>> _undo = new(); List<Seg> _last = new();
    public TimelineEditor(Tool t)
    {
        _tool = t; _t = (ITimeline)t; _video = t.Input == In.Video; Focusable = true; DockPanel.SetDock(_hint, Dock.Top); _hint.Margin = new Thickness(2, 0, 0, 8); Children.Add(_hint);
        var list = new ScrollViewer { Content = _rows, MaxHeight = _video ? 112 : 260, Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(list, Dock.Bottom); Children.Add(list); DockPanel.SetDock(_bar, Dock.Bottom); Children.Add(_bar); DockPanel.SetDock(_sb, Dock.Bottom); Children.Add(_sb); DockPanel.SetDock(_line, Dock.Bottom); if (_video) { Children.Add(_line); Children.Add(_v); _line.Margin = new Thickness(0, 10, 0, 0); } else { _line.Height = double.NaN; _line.MinHeight = 150; DockPanel.SetDock(_v, Dock.Bottom); _v.VerticalAlignment = VerticalAlignment.Bottom; Children.Add(_v); Children.Add(_line); }
        _line.Segs = _t.Segs; _line.Seek += p => _v.SeekTo(p); _v.Moved += p => _line.Follow(p); _line.SelChanged += Rows; _line.Edited += Changed; _line.ViewChanged += () => { _busy = true; _sb.Maximum = Math.Max(0, _line.Duration - _line.ViewLen); _sb.ViewportSize = _line.ViewLen; _sb.Value = _line.ViewStart; _sb.IsVisible = _line.ViewLen < _line.Duration - 0.01; _busy = false; }; _sb.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty && !_busy) _line.View(_sb.Value, _line.ViewLen); };
        AddHandler(KeyDownEvent, (_, e) => { if (e.Source is TextBox) return; switch (e.Key) { case Key.Space: _v.Toggle(); break; case Key.Left: _v.SeekTo(_v.Position - Step(e)); break; case Key.Right: _v.SeekTo(_v.Position + Step(e)); break; case Key.Delete or Key.Back: Del(); break; case Key.I: Edge(true); break; case Key.O: Edge(false); break; case Key.Z when (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0: Undo(); break; default: return; } e.Handled = true; }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        foreach (var o in t.Opts) o.Changed += Look; Look();
    }
    double Step(KeyEventArgs e) => (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 5 : _m is { HasVideo: true } ? 1 / _m.Fps : 0.1;
    bool Points => _tool is VideoGifTool { Points: true }; bool Off => _tool is VideoGifTool { Points: false, Single: false };
    void Look()
    {
        _hint.Text = Off ? "這個模式不用框選，直接按上方的「預覽結果」就可以。" : _t.SegHint + "。空白鍵播放，滾輪放大時間軸。"; _line.Points = Points; _line.Single = _t.Single; _line.SegColor = _t.SegHint.Contains("刪掉") ? "#8A8F98" : "#F7A6BC"; if (_line.Sel != null && !_t.Segs.Contains(_line.Sel)) _line.Sel = null; _bar.Children.Clear();
        void B(string? ic, string s, Action a, string tip = "") { var b = Ui.Btn(ic, s, a, "", tip == "" ? null : tip); b.Padding = new Thickness(11, 7); b.Margin = new Thickness(0, 0, 6, 5); _bar.Children.Add(b); }
        if (Points) B("plus", "加入這個畫面", () => { Push(); _t.Segs.Add(new Seg(_v.Position, _v.Position)); Changed(); }); else if (!Off) { B("ray-start", "從這裡開始", () => Edge(true), "把片段的開頭設在目前位置（I）"); B("ray-end", "到這裡結束", () => Edge(false), "把片段的結尾設在目前位置（O）"); B("play", "聽這一段", PlaySel); } if (!Off) { B("undo", "復原", Undo); B("delete", "全部清除", () => { if (_t.Segs.Count == 0) return; Push(); _t.Segs.Clear(); _line.Sel = null; Changed(); }); }
        B("plus", "放大", () => _line.Zoom(0.6)); B("minus", "縮小", () => _line.Zoom(1 / 0.6)); _line.InvalidateVisual(); Rows();
    }
    public void Redraw() { _line.Sel = null; Changed(); }
    static List<Seg> Copy(IEnumerable<Seg> s) => s.Select(x => new Seg(x.A, x.B)).ToList();
    void Push() { _undo.Push(Copy(_t.Segs)); }
    void Undo() { if (_undo.Count == 0) return; var l = _undo.Pop(); _t.Segs.Clear(); _t.Segs.AddRange(l); _line.Sel = null; _last = Copy(l); Rows(); _line.InvalidateVisual(); Edited?.Invoke(); }
    void Changed() { if (!_last.Select(x => (x.A, x.B)).SequenceEqual(_t.Segs.Select(x => (x.A, x.B)))) { if (_undo.Count == 0 || !_undo.Peek().Select(x => (x.A, x.B)).SequenceEqual(_last.Select(x => (x.A, x.B)))) _undo.Push(_last); } _last = Copy(_t.Segs); Rows(); _line.InvalidateVisual(); Edited?.Invoke(); }
    void Edge(bool start)
    {
        if (_m == null || Points || Off) return; double p = _v.Position; var s = _line.Sel; if (start) { if (s != null && p < s.B - 0.05 && !(p > s.B)) s.A = p; else { if (_t.Single) _t.Segs.Clear(); s = new Seg(p, Math.Min(_m.Duration, p + Math.Max(0.5, Math.Min(5, _m.Duration * 0.1)))); if (s.Len < 0.05) return; _t.Segs.Add(s); _line.Sel = s; } }
        else { if (s != null && p > s.A + 0.05) s.B = p; else { if (_t.Single) _t.Segs.Clear(); s = new Seg(Math.Max(0, p - Math.Max(0.5, Math.Min(5, _m.Duration * 0.1))), p); if (s.Len < 0.05) return; _t.Segs.Add(s); _line.Sel = s; } } Changed();
    }
    void Del() { if (_line.Sel == null) return; _t.Segs.Remove(_line.Sel); _line.Sel = null; Changed(); }
    void PlaySel() { var s = _line.Sel ?? _t.Segs.FirstOrDefault(); if (s == null) { _v.Toggle(); return; } _v.Play(s.A, s.B); }
    void Rows()
    {
        _rows.Children.Clear(); var l = _t.Segs.OrderBy(s => s.A).ToList(); for (int i = 0; i < l.Count; i++)
        {
            var s = l[i]; TextBox Box(double v, Action<double> set) { var b = new TextBox { Text = MediaInfo.Clock(v, true), Width = 92, Padding = new Thickness(8, 4), FontSize = 13.5 }; void Ok() { if (MediaInfo.ParseClock(b.Text ?? "") is { } x && Math.Abs(x - v) > 0.049) { set(Math.Clamp(x, 0, _m?.Duration ?? x)); Changed(); } } b.LostFocus += (_, _) => Ok(); b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Ok(); e.Handled = true; } }; return b; }
            var r = Ui.Row(8, Ui.T(Points ? $"第 {i + 1} 張" : $"第 {i + 1} 段", "", 13.5), Box(s.A, x => { if (Points) s.A = s.B = x; else s.A = Math.Min(x, s.B - 0.05); })); if (!Points) { r.Children.Add(Ui.T("到", "", 13.5)); r.Children.Add(Box(s.B, x => s.B = Math.Max(x, s.A + 0.05))); r.Children.Add(Ui.T($"{s.Len:0.0} 秒", "sub")); }
            void I(string ic, string tip, Action a) { var b = Ui.Btn(ic, null, a, "flat", tip); b.Padding = new Thickness(5); r.Children.Add(b); } I("play", Points ? "移到這個畫面" : "播放這一段", () => { _line.Sel = s; if (Points) _v.SeekTo(s.A); else _v.Play(s.A, s.B); }); I("close", "移除", () => { _t.Segs.Remove(s); if (_line.Sel == s) _line.Sel = null; Changed(); });
            var bd = new Border { Child = r, Padding = new Thickness(10, 3), CornerRadius = new CornerRadius(11), Background = Ui.B(s == _line.Sel ? "#FFE3EA" : "#F3F6FC"), HorizontalAlignment = HorizontalAlignment.Left }; bd.PointerPressed += (_, _) => { if (_line.Sel != s) { _line.Sel = s; Dispatcher.UIThread.Post(Rows); _line.InvalidateVisual(); } }; _rows.Children.Add(bd);
        }
    }
    public void SetFiles(List<InputFile> f)
    {
        var m = f.Count > 0 ? f[0].Media : null; if (m == _m) return; _m = m; _undo.Clear(); _last = Copy(_t.Segs); _line.Sel = null; if (m == null) { _v.Unload(); return; } _v.Load(m); _line.Cursor_ = 0; _line.Set(m.Duration, null); Rows();
        if (m.HasAudio) Task.Run(() => { try { return Ff.Peaks(m.Path, m.Duration, (int)Math.Clamp(m.Duration * 50, 2000, 200_000)); } catch { return null; } }).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (_m == m && t.Result != null) _line.Set(m.Duration, t.Result); }));
    }
}
