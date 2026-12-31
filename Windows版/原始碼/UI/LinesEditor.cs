using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>逐字稿和字幕：按一下辨識，再逐句聽、逐句改。</summary>
public class LinesEditor : DockPanel, IEditor
{
    public event Action? Edited; public bool Working => _cts != null; readonly Tool _tool; readonly ILines _t; readonly MediaView _v = new(false); readonly ObservableCollection<SubLine> _l = new(); readonly ListBox _list; MediaInfo? _m; CancellationTokenSource? _cts; readonly Border _start; readonly Button _go; readonly ProgressBar _bar = new() { Maximum = 1, IsVisible = false }; readonly TextBlock _state = Ui.T("", "sub", 13.5); readonly WrapPanel _cmd = new(); readonly TextBox _find = new() { Watermark = "找", Width = 110, Padding = new Thickness(8, 5), FontSize = 13.5 }, _rep = new() { Watermark = "換成", Width = 110, Padding = new Thickness(8, 5), FontSize = 13.5 }; bool _mine; int _cur = -1;
    public LinesEditor(Tool t)
    {
        _tool = t; _t = (ILines)t; _go = Ui.Btn("microphone", "開始辨識", async () => { if (_cts != null) _cts.Cancel(); else await Listen(); }, "primary"); _go.FontSize = 16; var r = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 14 }; r.Children.Add(_go); var c = Ui.Col(5, _state, _bar); c.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(c, 1); r.Children.Add(c); _start = new Border { Background = Ui.B("#FFF8E3"), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 9), Child = r, Margin = new Thickness(0, 0, 0, 8), IsVisible = _t.CanListen }; SetDock(_start, Dock.Top); Children.Add(_start);
        bool video = t.Input == In.Video; if (video) { _v.Height = 268; } SetDock(_v, Dock.Top); Children.Add(_v); _v.Margin = new Thickness(0, 0, 0, 6); void B(string ic, string s, Action a, string tip) { var b = Ui.Btn(ic, s, a, "", tip); b.Padding = new Thickness(9, 6); b.FontSize = 13; b.Margin = new Thickness(0, 0, 5, 5); _cmd.Children.Add(b); }
        B("merge", "和上一句合併", () => { int i = _list!.SelectedIndex; if (i <= 0) return; var a = _l[i - 1]; a.Text = (a.Text + (a.Text.Length > 0 && _l[i].Text.Length > 0 && a.Text[^1] < 0x2E80 ? " " : "") + _l[i].Text); a.End = _l[i].End; _l.RemoveAt(i); Refresh(i - 1); Push(); }, "把選取的這句接到上一句後面"); B("content-cut", "切成兩句", () => { int i = _list!.SelectedIndex; if (i < 0 || _l[i].Text.Length < 2) return; var a = _l[i]; int k = a.Text.Length / 2; for (int d = 0; d < k; d++) { if ("，。！？、 ,.".Contains(a.Text[k - 1 - d])) { k -= d; break; } if (k + d < a.Text.Length - 1 && "，。！？、 ,.".Contains(a.Text[k + d])) { k += d + 1; break; } } double m = a.Start + (a.End - a.Start) * k / a.Text.Length; _l.Insert(i + 1, new SubLine(m, a.End, a.Text[k..].Trim())); a.End = m; a.Text = a.Text[..k].Trim(); Refresh(i); Push(); }, "從中間切開"); B("plus", "插入一句", () => { int i = _list!.SelectedIndex; double s = i >= 0 ? _l[i].End : _v.Position; _l.Insert(i + 1, new SubLine(s, s + 2, "")); _list.SelectedIndex = i + 1; Push(); }, "在選取的這句後面加一句"); B("delete", "刪除", () => { int i = _list!.SelectedIndex; if (i < 0) return; _l.RemoveAt(i); _list.SelectedIndex = Math.Min(i, _l.Count - 1); Push(); }, "刪除選取的這句");
        var rp = Ui.Btn(null, "全部取代", () => { var f = _find.Text ?? ""; if (f == "") return; int n = 0; foreach (var x in _l) if (x.Text.Contains(f)) { x.Text = x.Text.Replace(f, _rep.Text ?? ""); n++; } Refresh(_list!.SelectedIndex); _state.Text = $"已取代 {n} 句。"; if (n > 0) Push(); }); rp.FontSize = 13; rp.Padding = new Thickness(9, 6); var fr = Ui.Row(5, _find, _rep, rp); _cmd.Children.Add(fr); SetDock(_cmd, Dock.Top); Children.Add(_cmd);
        _list = new ListBox { ItemsSource = _l, Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(14), Padding = new Thickness(4), ItemTemplate = new FuncDataTemplate<SubLine>((x, _) => x == null ? new Panel() : Line(x), false) }; Children.Add(_list); _v.Moved += Follow; Sync(); if (t is SubtitleTool st) st.RaiseLines += () => { Fill(); };
    }
    Control Line(SubLine x)
    {
        var g = new Grid { ColumnDefinitions = new("Auto,Auto,*"), ColumnSpacing = 6 }; var p = Ui.Btn("play", null, () => { _list.SelectedItem = x; _v.Play(Math.Max(0, x.Start - 0.05), x.End + 0.1); }, "flat", "播放這一句"); p.Padding = new Thickness(6); g.Children.Add(p);
        if (_t.ForScreen) { TextBox T(double v, Action<double> set) { var b = new TextBox { Text = MediaInfo.Clock(v, true), Width = 74, FontSize = 12.5, Padding = new Thickness(5, 4) }; b.LostFocus += (_, _) => { if (MediaInfo.ParseClock(b.Text ?? "") is { } n && Math.Abs(n - v) > 0.049) { set(n); v = n; Push(); } }; return b; } var tm = Ui.Row(3, T(x.Start, v => x.Start = Math.Min(v, x.End - 0.1)), Ui.T("–", "sub"), T(x.End, v => x.End = Math.Max(v, x.Start + 0.1))); tm.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(tm, 1); g.Children.Add(tm); } else { var tm = Ui.T(MediaInfo.Clock(x.Start), "sub", 12.5); tm.MinWidth = 48; Grid.SetColumn(tm, 1); g.Children.Add(tm); }
        var tb = new TextBox { Text = x.Text, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(8, 5), FontSize = 14.5, AcceptsReturn = false }; tb.TextChanged += (_, _) => { if (x.Text != (tb.Text ?? "")) { x.Text = tb.Text ?? ""; Push(); } }; tb.GotFocus += (_, _) => _list.SelectedItem = x; tb.KeyDown += (_, e) => { if (e.Key == Key.Enter) { int i = _l.IndexOf(x) + 1; if (i < _l.Count) { _list.SelectedIndex = i; _list.ScrollIntoView(i); Dispatcher.UIThread.Post(() => (_list.ContainerFromIndex(i) as ListBoxItem)?.GetLogicalTextBox()?.Focus(), DispatcherPriority.Background); } e.Handled = true; } }; Grid.SetColumn(tb, 2); g.Children.Add(tb); return g;
    }
    void Refresh(int sel) { var c = _l.ToList(); _l.Clear(); foreach (var x in c) _l.Add(x); _list.SelectedIndex = sel; if (sel >= 0) _list.ScrollIntoView(sel); }
    void Follow(double t) { if (!_v.Playing) return; int i = -1; for (int k = 0; k < _l.Count; k++) if (_l[k].Start <= t + 0.02 && _l[k].End > t) { i = k; break; } if (i < 0 || i == _cur) return; _cur = i; if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return; _list.SelectedIndex = i; _list.ScrollIntoView(i); }
    void Push() { _mine = true; _t.SetLines(_l, false); Sync(); Edited?.Invoke(); _mine = false; }
    void Fill() { if (_mine) return; _l.Clear(); foreach (var x in _t.Lines) _l.Add(x); _cur = -1; Sync(); }
    void Sync() { _cmd.IsVisible = _l.Count > 0; if (_cts != null) return; if (_t.CanListen) { ((TextBlock)((StackPanel)_go.Content!).Children[1]).Text = _l.Count > 0 ? "重新辨識" : "開始辨識"; _go.IsEnabled = _m != null; _state.Text = _l.Count > 0 ? "請按 ▶ 逐句聽，有錯的字直接改。改好後按上方「預覽結果」。" : "按「開始辨識」後，電腦會自己聽打。檔案不會上傳。"; } }
    public void SetFiles(List<InputFile> f) { var m = f.Count > 0 ? f[0].Media : null; if (m != _m) { _cts?.Cancel(); _m = m; if (m == null) _v.Unload(); else _v.Load(m); } if (!_l.SequenceEqual(_t.Lines)) Fill(); Sync(); }
    /// <summary>設定改變（例如每句字數）後，把清單更新成新的內容。</summary>
    public void Reload() { if (!_mine && !Working && !_l.SequenceEqual(_t.Lines)) Fill(); }
    async Task Listen()
    {
        if (_m is not { } m) return; var md = _t.Model; if (_l.Count > 0 && !await Dialogs.Ask(this, "重新辨識", "現在的文字和修改會被清掉，要重新辨識嗎？", "重新辨識")) return; if (!md.Ready && !await Dialogs.Ask(this, "需要下載辨識檔", $"第一次使用「{md.Name}」要先下載辨識檔。\n{md.Desc}\n下載一次就好，之後沒有網路也能使用。錄音和影片不會上傳。", "開始下載")) return;
        var cts = _cts = new CancellationTokenSource(); var label = (TextBlock)((StackPanel)_go.Content!).Children[1]; label.Text = "停止"; _bar.IsVisible = true; _bar.Value = 0; _v.Pause(); Platform.KeepAwake(true); var raw = new List<SubLine>(); var sw = new System.Diagnostics.Stopwatch(); long last = 0;
        void Prog(double p, string s) { long n = Environment.TickCount64; if (n - last < 150) return; last = n; Dispatcher.UIThread.Post(() => { if (_cts != cts) return; _bar.Value = p; _state.Text = s; }); }
        try
        {
            if (!md.Ready) await Task.Run(() => md.Download(p => Prog(p, $"正在下載辨識檔　{p * md.Size / 1048576:F0}／{md.Size / 1048576} MB"), cts.Token)); _state.Text = "正在準備辨識…"; _bar.Value = 0; _l.Clear(); sw.Start(); string lang = _t.Lang, hint = _t.Hint;
            await Task.Run(() => Speech.Run(m.Path, m.Duration, md, lang, hint, x => { raw.Add(x); Dispatcher.UIThread.Post(() => { if (_cts != cts) return; _l.Add(x); _list.ScrollIntoView(_l.Count - 1); }); }, p => { double left = p > 0.02 ? sw.Elapsed.TotalSeconds * (1 - p) / p : 0; Prog(p, $"正在辨識　{p * 100:F0}%" + (left > 0 ? $"，大約還要 {(left < 60 ? "不到 1 分鐘" : $"{Math.Ceiling(left / 60)} 分鐘")}" : "")); }, cts.Token));
            if (raw.Count == 0) throw new UserError("沒有聽到說話的聲音。請確認錄音音量，或換一種語言再試。");
        }
        catch (OperationCanceledException) { } catch (Exception e) { if (!cts.IsCancellationRequested) { if (e is not UserError) ToolPage.Log(e); await Dialogs.Message(this, "沒有辨識成功", e.Message); } }
        finally { Platform.KeepAwake(false); if (_cts == cts) _cts = null; _bar.IsVisible = false; }
        // 中途停止時保留已經聽到的部分
        if (_m == m) { _t.SetLines(raw, true); Fill(); Edited?.Invoke(); if (cts.IsCancellationRequested && raw.Count > 0) _state.Text = "已停止，保留了前面聽到的部分。"; } else Sync();
    }
    public void Stop() { _cts?.Cancel(); _v.Stop(); }
}
static class LogicalExt { public static TextBox? GetLogicalTextBox(this ListBoxItem i) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(i).OfType<TextBox>().LastOrDefault(); }
