using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>打點畫面：上面播放，按空白鍵設定每句的開始和結束，下面逐句微調。</summary>
public class TapEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly TapSubTool _t; readonly MediaView _v = new(true); MediaInfo? _m; int _cur; bool _open;
    readonly TextBlock _state = Ui.T("", "sub", 13), _target = Ui.T("", "h2", 18), _now = Ui.T("", "", 16); readonly Button _tap, _stop; readonly StackPanel _rows = new() { Spacing = 6 }; readonly ScrollViewer _sc; readonly List<(Border Card, TextBox A, TextBox B)> _cards = new();
    public TapEditor(TapSubTool t)
    {
        _t = t; _v.Height = 220; SetDock(_v, Dock.Top); Children.Add(_v);
        _now.TextAlignment = TextAlignment.Center; _now.HorizontalAlignment = HorizontalAlignment.Center; _now.MinHeight = 24; SetDock(_now, Dock.Top); Children.Add(_now);
        _tap = Ui.Btn("play", "設定時間軸（空白鍵）", Tap, "primary"); _stop = Ui.Btn("pause", "僅收尾句（S 鍵）", End); _tap.FontSize = 16; _tap.Padding = new Thickness(22, 11); _stop.Padding = new Thickness(16, 11); _tap.Focusable = _stop.Focusable = false;
        var head = Ui.Col(4, _state, _target, Ui.Row(10, _tap, _stop), Ui.T("台詞開始時按空白鍵，結束時再按一次會直接開始下一句；遇到間奏或停頓按 S 只收尾。雙擊任一句可從那裡重新打點。", "sub", 12.5)); head.Margin = new Thickness(0, 2, 0, 8); SetDock(head, Dock.Top); Children.Add(head);
        _sc = new ScrollViewer { Content = _rows }; Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(14), Padding = new Thickness(6), Child = _sc });
        _v.Moved += Follow; _t.Reloaded += () => { _cur = 0; _open = false; Build(); Edited?.Invoke(); };
        EventHandler<KeyEventArgs> key = (_, e) => { if (!IsEffectivelyVisible || e.KeyModifiers != KeyModifiers.None || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return; if (e.Key == Key.Space) { e.Handled = true; Tap(); } else if (e.Key == Key.S) { e.Handled = true; End(); } };
        // 按鈕在放開空白鍵時才觸發，放開也要攔下來，才不會誤觸剛按過的按鈕
        EventHandler<KeyEventArgs> up = (_, e) => { if (IsEffectivelyVisible && e.Key == Key.Space && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox) e.Handled = true; };
        TopLevel? top = null; AttachedToVisualTree += (_, _) => { top = TopLevel.GetTopLevel(this); top?.AddHandler(KeyDownEvent, key, RoutingStrategies.Tunnel); top?.AddHandler(KeyUpEvent, up, RoutingStrategies.Tunnel); }; DetachedFromVisualTree += (_, _) => { top?.RemoveHandler(KeyDownEvent, key); top?.RemoveHandler(KeyUpEvent, up); };
    }
    public void SetFiles(List<InputFile> f) { var m = f.Count > 0 ? f[0].Media : null; if (m != _m) { _m = m; if (m == null) _v.Unload(); else _v.Load(m); } Build(); }
    static double Round(double v) => Math.Round(v, 2);
    void Tap()
    {
        var l = _t.Lines; if (_m == null || _cur >= l.Count) return;
        // 還沒播放時，第一下先開始播放
        if (!_v.Playing) { _v.Play(); return; }
        double now = Round(_v.Position);
        if (!_open) { l[_cur].Start = now; l[_cur].End = 0; _open = true; Show(_cur); }
        else { l[_cur].End = Math.Max(now, l[_cur].Start + 0.05); Show(_cur); _cur++; if (_cur < l.Count) { l[_cur].Start = l[_cur - 1].End; l[_cur].End = 0; Show(_cur); } else _open = false; }
        Target(); Edited?.Invoke();
    }
    void End()
    {
        var l = _t.Lines; if (_m == null || _cur >= l.Count || !_open) return; l[_cur].End = Math.Max(Round(_v.Position), l[_cur].Start + 0.05); Show(_cur); _cur++; _open = false; Target(); Edited?.Invoke();
    }
    void Show(int i) { if (i >= _cards.Count) return; var x = _t.Lines[i]; _cards[i].A.Text = x.Start.ToString("0.00"); _cards[i].B.Text = x.End.ToString("0.00"); }
    void Target()
    {
        var l = _t.Lines; for (int i = 0; i < _cards.Count; i++) _cards[i].Card.BorderBrush = i == _cur ? Ui.B("#E8527C") : Brushes.Transparent; _tap.IsEnabled = _stop.IsEnabled = _m != null && _cur < l.Count;
        if (l.Count == 0) { _state.Text = "請在左邊選擇字幕文字檔（一行一句的 TXT，或 SRT）。"; _target.Text = ""; return; }
        if (_cur >= l.Count) { _state.Text = "打點完成"; _target.Text = "全部打完了。可以雙擊任一句重新調整。"; return; }
        _state.Text = _open ? $"正在等第 {_cur + 1} 句結束" : $"準備設定第 {_cur + 1} 句的開始"; _target.Text = l[_cur].Text; _cards[_cur].Card.BringIntoView();
    }
    void Build()
    {
        _rows.Children.Clear(); _cards.Clear(); var l = _t.Lines; if (_cur > l.Count) { _cur = 0; _open = false; }
        for (int i = 0; i < l.Count; i++)
        {
            int k = i; var x = l[i];
            var text = new TextBox { Text = x.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14.5, Padding = new Thickness(8, 5) }; text.TextChanged += (_, _) => { var s = (text.Text ?? "").Replace("\r", ""); if (s != x.Text) { x.Text = s; Edited?.Invoke(); } };
            TextBox Time(double v, bool start) { var b = new TextBox { Text = v.ToString("0.00"), Width = 68, FontSize = 13, Padding = new Thickness(6, 4) }; void Apply() { if (double.TryParse(b.Text, out var n) && n >= 0) { if (start) { if (Math.Abs(n - x.Start) < 0.005) return; x.Start = Round(n); } else { if (Math.Abs(n - x.End) < 0.005) return; x.End = Round(n); } Edited?.Invoke(); } } b.LostFocus += (_, _) => Apply(); b.KeyDown += (_, e) => { if (e.Key == Key.Enter) Apply(); }; return b; }
            var a = Time(x.Start, true); var z = Time(x.End, false);
            Button Now(TextBox box, bool start) { var b = Ui.Btn("timer-outline", null, () => { if (_m == null) return; double n = Round(_v.Position); if (start) x.Start = n; else x.End = n; box.Text = n.ToString("0.00"); Edited?.Invoke(); }, "flat", start ? "用現在的時間當開始" : "用現在的時間當結束"); b.Padding = new Thickness(5); b.Focusable = false; return b; }
            var row = Ui.Row(4, Ui.T($"#{i + 1}　開", "sub", 12.5), a, Now(a, true), Ui.T("結", "sub", 12.5), z, Now(z, false));
            row.Margin = new Thickness(8, 0, 0, 0); row.VerticalAlignment = VerticalAlignment.Center; var line = new DockPanel(); DockPanel.SetDock(row, Dock.Right); line.Children.Add(row); line.Children.Add(text);
            var card = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Padding = new Thickness(6, 4), Child = line };
            card.DoubleTapped += (_, _) => { _cur = k; _open = false; if (_m != null && x.End > x.Start) _v.SeekTo(x.Start); Target(); }; _cards.Add((card, a, z)); _rows.Children.Add(card);
        }
        Target();
    }
    void Follow(double t) { var x = _t.Lines.FirstOrDefault(s => s.End > s.Start && t >= s.Start && t <= s.End); _now.Text = x?.Text ?? ""; }
    public void Stop() => _v.Stop();
}
