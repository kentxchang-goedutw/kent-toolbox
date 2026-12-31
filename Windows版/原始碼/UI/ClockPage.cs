using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>投影用的倒數計時和考試時鐘。</summary>
public class ClockPage : Grid
{
    readonly ClockTool _t; readonly DispatcherTimer _tm = new() { Interval = TimeSpan.FromMilliseconds(100) }; readonly Panel _host = new(); readonly Border _board; readonly Button _go; readonly StackPanel _ctl; Window? _full; DateTime _end; TimeSpan _left; bool _run, _rang; readonly HashSet<string> _bells = new(); AudioOut? _snd; DateTime _last = DateTime.Now;
    readonly TextBlock _top = Big(46), _main = Big(260), _sub = Big(40), _next = Big(28), _rules = Big(26); readonly Border _prog, _track;
    static TextBlock Big(double s) => new() { FontSize = s, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    record Exam(string Name, TimeSpan A, TimeSpan B);
    public readonly WorkBar Work;
    public ClockPage(ClockTool t, Action back, Opened? from = null)
    {
        _t = t; if (from == null) Store.Load(t); RowDefinitions = new("Auto,*"); ColumnDefinitions = new("356,*"); Margin = new Thickness(24, 16, 24, 18); var desc = Ui.T(t.Desc, "sub"); var head = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14 }; head.Children.Add(Ui.Row(14, Ui.Btn("arrow-left", null, back, "", "回到工具列表"), Ui.Badge(t, 54), Ui.Col(1, Ui.T(t.Name, "h1", 24), desc))); Work = new WorkBar(this, t, () => new(), () => _t.Mode.V, () => false, desc, from); var acts = Ui.Row(8, Work, Ui.Heart(t), Ui.Btn("help-circle", null, () => Dialogs.Help((Window)TopLevel.GetTopLevel(this)!), "", "使用說明")); acts.VerticalAlignment = VerticalAlignment.Center; SetColumn(acts, 1); head.Children.Add(acts); head.Margin = new Thickness(0, 0, 0, 14); SetColumnSpan(head, 2); Children.Add(head);
        var panel = new OptionPanel(t, Changed); var sv = new ScrollViewer { Content = new Border { Margin = new Thickness(0, 0, 14, 0), Child = Ui.Card(Ui.Col(14, Ui.T("調整設定", "h2"), panel)) } }; SetRow(sv, 1); Children.Add(sv);
        _main.FontFamily = new FontFamily("avares://ToolBox/assets#Noto Sans TC"); _main.FontWeight = FontWeight.Bold; _prog = new Border { CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left }; _track = new Border { Height = 18, Width = 900, CornerRadius = new CornerRadius(9), Child = _prog, ClipToBounds = true }; foreach (var x in new[] { _top, _sub, _next, _rules }) x.MaxWidth = 1100; _main.TextWrapping = TextWrapping.NoWrap;
        _board = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(30, 20), Child = new Viewbox { Stretch = Stretch.Uniform, Child = new Border { Width = 1160, Padding = new Thickness(0, 12), Child = Ui.Col(12, _top, _main, _track, _sub, _next, _rules) } } }; _host.Children.Add(_board);
        _go = Ui.Btn("play", "開始", Toggle, "primary"); _go.FontSize = 17; _go.Padding = new Thickness(26, 11); _ctl = Ui.Row(10, _go, Ui.Btn("undo", "重新計時", Reset), Ui.Btn("plus", "加 1 分鐘", () => { if (_run) _end += TimeSpan.FromMinutes(1); _left += TimeSpan.FromMinutes(1); _rang = false; Draw(); })); var fs = Ui.Btn("fullscreen", "全螢幕", Full); fs.Padding = new Thickness(18, 11); var bt = Ui.Btn("bell", "試聽鈴聲", () => Ring(true)); var foot = new DockPanel { Margin = new Thickness(0, 12, 0, 0) }; var rt = Ui.Row(10, bt, fs); DockPanel.SetDock(rt, Dock.Right); foot.Children.Add(rt); foot.Children.Add(_ctl);
        var right = new Grid { RowDefinitions = new("*,Auto") }; right.Children.Add(_host); SetRow(foot, 1); right.Children.Add(foot); var card = Ui.Card(right, 16); SetRow(card, 1); SetColumn(card, 1); Children.Add(card); _tm.Tick += (_, _) => Tick(); _tm.Start(); Reset(); Platform.KeepAwake(true); Focusable = true; DetachedFromVisualTree += (_, _) => Stop();
    }
    bool Count => _t.Mode.V[0] == '倒'; TimeSpan Set => TimeSpan.FromSeconds(_t.Min.V * 60 + _t.Sec.V); TimeSpan _was; string _mode = "";
    void Changed() { Store.Save(_t); if (_was != Set || _mode != _t.Mode.V) { if (!_run || _mode != _t.Mode.V) Reset(); } Draw(); }
    void Reset() { _run = false; _left = _was = Set; _mode = _t.Mode.V; _rang = false; Draw(); }
    void Toggle() { if (!_run && _left <= TimeSpan.Zero) Reset(); if (_run) { _left = _end - DateTime.Now; _run = false; } else { _end = DateTime.Now + _left; _run = true; } Draw(); }
    List<Exam> Exams() { var l = new List<Exam>(); foreach (var r in _t.Plan.Rows) { var m = Regex.Match(r.Replace('：', ':'), @"^(.*?)\s*(\d{1,2}):(\d{2})\s*[-~～–—到至]+\s*(\d{1,2}):(\d{2})\s*(.*)$"); if (!m.Success) continue; int I(int g) => int.Parse(m.Groups[g].Value); if (I(2) > 23 || I(4) > 23 || I(3) > 59 || I(5) > 59) continue; var a = new TimeSpan(I(2), I(3), 0); var b = new TimeSpan(I(4), I(5), 0); if (b <= a) continue; l.Add(new((m.Groups[1].Value + m.Groups[6].Value).Trim(), a, b)); } return l.OrderBy(e => e.A).ToList(); }
    void Tick()
    {
        var now = DateTime.Now; if (Count) { if (_run) { _left = _end - now; if (_left <= TimeSpan.Zero) { _left = TimeSpan.Zero; _run = false; if (!_rang) { _rang = true; Ring(); } } Draw(); } }
        else { foreach (var e in Exams()) foreach (var (k, at) in new[] { ("a", e.A), ("b", e.B), ("w", e.B - TimeSpan.FromMinutes(_t.Warn.V)) }) { if (k == "w" && (_t.Warn.V == 0 || at <= e.A)) continue; var tm = now.Date + at; if (_last < tm && now >= tm && now - tm < TimeSpan.FromSeconds(20) && _bells.Add($"{tm:O}{k}{e.Name}")) Ring(); } if (now.Second != _last.Second) Draw(); } _last = now;
    }
    void Draw()
    {
        bool dark = _t.Dark.V; string ink = dark ? "#F5F7FF" : "#2B2A45", dim = dark ? "#B4BCE0" : "#5F6380", bg = dark ? "#1C2040" : "#F3F6FC", hot = dark ? "#FF8FAE" : "#D93C6C"; bool alert = false; double part = 0; _ctl.IsVisible = Count; _track.IsVisible = true;
        if (Count)
        {
            var l = TimeSpan.FromSeconds(Math.Ceiling(_left.TotalSeconds - 0.001)); _top.Text = _t.Msg.V; _main.Text = l.TotalHours >= 1 ? $"{(int)l.TotalHours}:{l.Minutes:00}:{l.Seconds:00}" : $"{(int)l.TotalMinutes:00}:{l.Seconds:00}"; bool over = _left <= TimeSpan.Zero && _was > TimeSpan.Zero; alert = over || _run && _left.TotalSeconds <= Math.Min(60, _was.TotalSeconds * 0.2); _sub.Text = over ? "時間到！" : _run ? "" : _left < _was ? "暫停" : ""; _next.Text = _rules.Text = ""; part = _was.TotalSeconds > 0 ? _left / _was : 0; ((TextBlock)((StackPanel)_go.Content!).Children[1]).Text = _run ? "暫停" : _left < _was && _left > TimeSpan.Zero ? "繼續" : "開始";
        }
        else
        {
            var now = DateTime.Now; var t = now.TimeOfDay; var ex = Exams(); var cur = ex.FirstOrDefault(e => t >= e.A && t < e.B); var nx = ex.FirstOrDefault(e => e.A > t); _main.Text = now.ToString("HH:mm:ss"); static string F(TimeSpan x) => x.ToString(@"hh\:mm"); static string M(TimeSpan x) => $"{Math.Ceiling(x.TotalMinutes):F0} 分鐘"; string wd = "日一二三四五六"[(int)now.DayOfWeek].ToString();
            _top.Text = cur != null ? $"{cur.Name}　{F(cur.A)}－{F(cur.B)}" : $"{Units.RocDate(now)}　星期{wd}"; if (cur != null) { var left = cur.B - t; alert = _t.Warn.V > 0 && left.TotalMinutes <= _t.Warn.V; _sub.Text = $"考試中，還有 {M(left)}"; part = left / (cur.B - cur.A); } else { _track.IsVisible = false; _sub.Text = ex.Count == 0 ? "請在左邊輸入考試時間表" : nx != null ? $"距離下一節還有 {M(nx.A - t)}" : "今天的考試都結束了"; }
            _next.Text = nx != null ? $"下一節：{nx.Name}　{F(nx.A)}－{F(nx.B)}" : ""; _rules.Text = string.Join("\n", _t.Rules.Rows);
        }
        foreach (var x in new[] { _sub, _next, _rules, _top }) x.IsVisible = !string.IsNullOrWhiteSpace(x.Text); _board.Background = Ui.B(alert ? dark ? "#4A1F33" : "#FFE3EA" : bg); if (_full != null) _full.Background = _board.Background; _top.Foreground = Ui.B(ink); _main.Foreground = _sub.Foreground = Ui.B(alert ? hot : ink); _next.Foreground = _rules.Foreground = Ui.B(dim); _track.Background = Ui.B(dark ? "#333A66" : "#DFE5F2"); _prog.Background = Ui.B(alert ? hot : "#3B6BFF"); _prog.Width = Math.Clamp(part, 0, 1) * _track.Width;
    }
    void Ring(bool test = false)
    {
        if (_t.Bell.V == "靜音") return; double[] f = _t.Bell.V == "叮咚聲" ? new[] { 659.3, 523.3, 659.3, 523.3 } : new[] { 659.3, 523.3, 587.3, 392.0, 0, 392.0, 587.3, 659.3, 523.3 }; var m = WavFile.Chime(AudioOut.Rate, f); var b = new byte[m.Length * 4]; for (int i = 0; i < m.Length; i++) { short v = (short)(Math.Clamp(m[i] * 1.6, -1, 1) * 32000); BitConverter.TryWriteBytes(b.AsSpan(i * 4), v); BitConverter.TryWriteBytes(b.AsSpan(i * 4 + 2), v); } _snd?.Dispose(); _snd = new AudioOut(new MemoryStream(b)); _snd.Start();
    }
    void Full()
    {
        if (_full != null) return; _host.Children.Clear(); var w = _full = new Window { Title = "時鐘", WindowState = WindowState.FullScreen, SystemDecorations = SystemDecorations.None, Background = _board.Background, Content = _board }; _board.CornerRadius = new CornerRadius(0); if (TopLevel.GetTopLevel(this) is Window o) w.Position = o.Position;
        w.KeyDown += (_, e) => { if (e.Key is Key.Escape or Key.F11) w.Close(); else if (e.Key == Key.Space && Count) Toggle(); }; w.DoubleTapped += (_, _) => w.Close(); w.Closed += (_, _) => { w.Content = null; _full = null; _board.CornerRadius = new CornerRadius(18); _host.Children.Add(_board); }; ToolTip.SetTip(_board, null); w.Show();
    }
    public void Stop() { _tm.Stop(); _snd?.Dispose(); Platform.KeepAwake(false); _full?.Close(); }
}
