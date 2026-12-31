using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>成果影片：縮圖排順序，下方設定選取的照片或影片。</summary>
public class ReelEditor : DockPanel, IEditor
{
    public event Action? Edited; public event Action<List<InputFile>>? Arrange;
    readonly ReelTool _t; List<InputFile> _f = new(); readonly HashSet<InputFile> _sel = new(); InputFile? _anchor; string _card = "";   // _card：選了片頭或片尾
    readonly WrapPanel _w = new() { Margin = new Thickness(8), Background = Brushes.Transparent }; readonly ScrollViewer _sc; readonly Border _mark = new() { Background = Ui.B("#E8527C"), Width = 5, CornerRadius = new CornerRadius(3), IsHitTestVisible = false, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock _info = Ui.T("", "sub", 13.5), _name = Ui.T("", "h2", 15), _dur = Ui.T("", "sub", 13); readonly Image _still = new() { Stretch = Stretch.Uniform }; readonly StackPanel _ctl = new() { Spacing = 8 }; readonly Dictionary<InputFile, Bitmap> _thumb = new(); readonly Dictionary<Control, object> _tag = new(); readonly SemaphoreSlim _gate = new(3); int _gen, _igen; Bitmap? _shown;
    readonly TextBox _cap = new() { Watermark = "說明文字（可以不填）", AcceptsReturn = true, MinHeight = 56, MaxHeight = 76 }; readonly Num _secs = new("停留", 0, 0, 300, 0.5); readonly CheckBox _mute = new() { Content = "保留影片的聲音" }; bool _busy; readonly StackPanel _secRow, _vid; readonly DispatcherTimer _late = new() { Interval = TimeSpan.FromMilliseconds(250) };
    public ReelEditor(ReelTool t)
    {
        _t = t; Focusable = true; var bar = new WrapPanel(); void A(string? ic, string s, Action a, string? tip = null) { var b = Ui.Btn(ic, s, a, "", tip); b.Padding = new Thickness(11, 7); b.Margin = new Thickness(0, 0, 6, 5); bar.Children.Add(b); }
        A("sort-variant", "依拍攝時間", async () => await ByTime(), "照拍攝時間從早到晚排好"); A("sort-variant", "依檔名", () => Move(_f.OrderBy(x => Natural(x.Name), StringComparer.CurrentCulture).ToList()), "照檔名排好"); A("swap-horizontal", "順序反轉", () => Move(_f.AsEnumerable().Reverse().ToList())); A("select-all", "全選", () => { _sel.Clear(); foreach (var x in _f) _sel.Add(x); _card = ""; Paint(); });
        var top = Ui.Col(3, bar, _info); top.Margin = new Thickness(0, 0, 0, 8); SetDock(top, Dock.Top); Children.Add(top);
        void B(Panel p, string ic, string s, Action a) { var b = Ui.Btn(ic, s, a); b.Padding = new Thickness(11, 7); b.Margin = new Thickness(0, 0, 6, 5); p.Children.Add(b); }
        var row = new WrapPanel(); B(row, "rotate-left", "左轉", () => Turn(-90)); B(row, "rotate-right", "右轉", () => Turn(90)); B(row, "crop", "裁切", async () => await Crop()); _vid = Ui.Row(0); B(_vid, "content-cut", "選一段", async () => await Trim()); row.Children.Add(_vid); B(row, "delete", "移除", Del);
        _secRow = Ui.Row(8, Ui.T("停留", "", 13.5), OptionPanel.Number(_secs), Ui.T("秒（0 是自動）", "sub", 13)); _ctl.Children.Add(_name); _ctl.Children.Add(_cap); _ctl.Children.Add(_secRow); _ctl.Children.Add(_mute); _ctl.Children.Add(row); var g = new Grid { ColumnDefinitions = new("5*,6*"), ColumnSpacing = 14, Height = 232 }; g.Children.Add(new Border { Background = Ui.B("#1E2033"), CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = _still }); var cs = new ScrollViewer { Content = _ctl }; Grid.SetColumn(cs, 1); g.Children.Add(cs); g.Margin = new Thickness(0, 10, 0, 0); SetDock(g, Dock.Bottom); Children.Add(g);
        var pn = new Panel(); pn.Children.Add(_w); pn.Children.Add(_mark); _sc = new ScrollViewer { Content = pn }; Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = _sc });
        _cap.TextChanged += (_, _) => { if (!_busy) { foreach (var x in _sel) _t.Of(x).Caption = _cap.Text ?? ""; Soon(); } }; _secs.Changed += () => { if (!_busy) { foreach (var x in _sel) if (x.Media == null) { double v = _secs.V; _t.Of(x).Secs = v is > 0 and < 1 ? 1 : v; } Soon(); } }; _mute.IsCheckedChanged += (_, _) => { if (!_busy) { foreach (var x in _sel) if (x.Media != null) _t.Of(x).Mute = _mute.IsChecked != true; Soon(); } };
        _late.Tick += (_, _) => { _late.Stop(); Labels(); Info(); Show(); }; foreach (var o in t.Opts) if (!o.View) o.Changed += () => { _late.Stop(); _late.Start(); }; KeyDown += (_, e) => { if (e.Source is TextBox) return; if (e.Key is Key.Delete or Key.Back) Del(); else if (e.Key == Key.A && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) { foreach (var x in _f) _sel.Add(x); Paint(); } else return; e.Handled = true; };
        _w.PointerPressed += Press; _w.PointerMoved += Drag; _w.PointerReleased += Release;
    }
    static string Natural(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\d+", m => m.Value.PadLeft(12, '0'));
    void Soon() { _late.Stop(); _late.Start(); Edited?.Invoke(); }
    void Move(List<InputFile> l) { if (!l.SequenceEqual(_f)) Arrange?.Invoke(l); }
    async Task ByTime()
    {
        var l = _f.ToList(); var when = await Task.Run(() => l.ToDictionary(x => x, x => { try { if (x.Media == null && Exif.Read(File.ReadAllBytes(x.Path)).Taken is { } d) return d; if (x.Media != null && Ff.Created(x.Path) is { } c) return c; } catch { } try { return File.GetLastWriteTime(x.Path); } catch { return DateTime.MaxValue; } })); if (_f.SequenceEqual(l)) Move(l.OrderBy(x => when[x]).ToList());
    }
    void Del() { if (_sel.Count > 0) { var l = _f.Where(x => !_sel.Contains(x)).ToList(); _sel.Clear(); Arrange?.Invoke(l); } }
    void Turn(int d) { foreach (var x in _sel) { var i = _t.Of(x); i.Turn = ((i.Turn + d) % 360 + 360) % 360; i.Area = null; Drop(x); } Build(); Soon(); }
    void Drop(InputFile x) { if (_thumb.Remove(x, out var b)) b.Dispose(); }
    async Task Crop() { if (One() is not { } f) return; var it = _t.Of(f); var c = new ReelCrop(f, it); var e = new RegionEditor(c); e.SetFiles(new() { f }); if (!await Dialogs.Host(this, "裁切「" + f.Name + "」", e)) return; it.Area = c.Result; Drop(f); Build(); Soon(); }
    async Task Trim() { if (One() is not { Media: not null } f) return; var it = _t.Of(f); var c = new ReelTrim(it); var e = new TimelineEditor(c); e.SetFiles(new() { f }); bool ok = await Dialogs.Host(this, "選出「" + f.Name + "」要用的一段", e); e.SetFiles(new()); if (!ok) return; var s = c.Segs.FirstOrDefault(); (it.A, it.B) = s == null ? (0, 0) : (s.A, s.B); Drop(f); Build(); Soon(); }
    InputFile? One() => _anchor != null && _sel.Contains(_anchor) ? _anchor : _f.FirstOrDefault(_sel.Contains);

    public void SetFiles(List<InputFile> f)
    {
        bool first = _f.Count == 0; _f = f.ToList(); foreach (var k in _thumb.Keys.Where(k => !f.Contains(k)).ToList()) Drop(k); _sel.RemoveWhere(x => !f.Contains(x)); if (_sel.Count == 0 && _f.Count > 0) { _anchor = _f[0]; _sel.Add(_f[0]); } if (_f.Count == 0) { _gen++; _w.Children.Clear(); _still.Source = null; return; } Build(); Info();
    }
    void Build()
    {
        _w.Children.Clear(); _tag.Clear(); int gen = ++_gen; void Cell(object tag, Control pic, string text) { var l = Ui.T(text, "", 12.5); l.TextAlignment = TextAlignment.Center; l.TextWrapping = TextWrapping.NoWrap; l.TextTrimming = TextTrimming.CharacterEllipsis; l.MaxWidth = 122; l.HorizontalAlignment = HorizontalAlignment.Center; var c = new Border { Width = 136, Height = 112, Margin = new Thickness(3), Padding = new Thickness(6), CornerRadius = new CornerRadius(13), Cursor = new Cursor(StandardCursorType.Hand), Child = Ui.Col(4, new Border { Height = 76, CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = Ui.B("#DCE5F7"), Child = pic }, l) }; _tag[c] = tag; _w.Children.Add(c); }
        Control Word(string s) { var x = Ui.T(s, "h2", 17); x.HorizontalAlignment = HorizontalAlignment.Center; return x; } if (_t.HasIntro) Cell("片頭", Word("片頭"), "片頭"); int n = 0;
        foreach (var x in _f)
        {
            var im = new Image { Stretch = Stretch.UniformToFill }; Cell(x, im, ""); n++; if (_thumb.TryGetValue(x, out var b)) { im.Source = b; continue; }
            var it = _t.Of(x); Task.Run(async () => { await _gate.WaitAsync(); try { if (gen != _gen) return null; using var s = ReelTool.Picture(x, it); using var k = Img.Fit(s, 260); return Img.Encode(k, Img.HasAlpha(k) ? ".png" : ".jpg", 85); } catch { return null; } finally { _gate.Release(); } }).ContinueWith(r => Dispatcher.UIThread.Post(() => { if (r.Result == null || !_f.Contains(x)) return; if (!_thumb.ContainsKey(x) && gen == _gen) { _thumb[x] = new Bitmap(new MemoryStream(r.Result)); im.Source = _thumb[x]; } }));
        }
        if (_t.HasOutro) Cell("片尾", Word("片尾"), "片尾"); Labels(); Paint();
    }
    void Labels()
    {
        if (_f.Count == 0) return; if (_w.Children.Count != _f.Count + (_t.HasIntro ? 1 : 0) + (_t.HasOutro ? 1 : 0)) { Build(); return; } ReelTool.Plan p; try { p = _t.Make(_f); } catch { return; } int n = 0;
        foreach (var c in _w.Children) if (_tag[c] is InputFile x) { var s = p.S.First(y => y.F == x); var i = _t.Of(x); ((TextBlock)((StackPanel)((Border)c).Child!).Children[1]).Text = $"{++n}　{(x.Media != null ? "影片 " + MediaInfo.Clock(s.Len) : $"{s.Len:0.#} 秒")}{(i.Caption.Trim() != "" ? "　" + i.Caption.Trim().Split('\n')[0] : "")}"; ToolTip.SetTip(c, x.Name); }
    }
    void Info() { try { _info.Text = _f.Count == 0 ? "" : _t.Describe(_f); } catch (Exception e) { _info.Text = e.Message; } }
    void Paint()
    {
        foreach (var c in _w.Children.OfType<Border>()) { bool on = _tag[c] is InputFile f ? _sel.Contains(f) : _card == (string)_tag[c]; c.Background = on ? Ui.B("#FFE27A") : Brushes.Transparent; c.BorderBrush = Ui.B("#E8729A"); c.BorderThickness = new Thickness(on ? 2 : 0); }
        _busy = true; var x = One(); bool any = _card == "" && x != null; foreach (var c in _ctl.Children.Skip(1)) c.IsVisible = any; if (!any) _name.Text = _card == "" ? "點一張照片或影片來設定" : _card + "的文字、背景在左邊「片頭片尾」設定"; else { var i = _t.Of(x!); _name.Text = _sel.Count > 1 ? $"已選 {_sel.Count} 個，會一起修改" : $"{_f.IndexOf(x!) + 1}　{x!.Name}"; _cap.Text = _sel.Count > 1 && _sel.Select(y => _t.Of(y).Caption).Distinct().Count() > 1 ? "" : i.Caption; _secs.V = i.Secs; _mute.IsChecked = !i.Mute; _secRow.IsVisible = _sel.Any(y => y.Media == null); _mute.IsVisible = _sel.Any(y => y.Media is { HasAudio: true }); _vid.IsVisible = _sel.Count == 1 && x!.Media != null; } _busy = false; Show();
    }
    /// <summary>畫出選取的那一張在影片裡的樣子。</summary>
    void Show()
    {
        var x = One(); if (_card == "" && x == null || _f.Count == 0) { _still.Source = null; return; } int g = ++_igen; string card = _card; var fs = _f.ToList(); Task.Run(async () => { await Task.Delay(60); if (g != _igen) return null; try { using var b = _t.Still(card == "" ? x : null, card == "片尾", fs, 720); return Img.Encode(b, ".jpg", 90); } catch { return null; } }).ContinueWith(r => Dispatcher.UIThread.Post(() => { if (g != _igen || r.Result == null) return; var o = _shown; _still.Source = _shown = new Bitmap(new MemoryStream(r.Result)); o?.Dispose(); }));
    }

    // ───── 拖曳排序 ─────
    object? _press; Point _at; bool _drag; int _drop;
    object? Hit(Point p) => _w.Children.FirstOrDefault(c => c.Bounds.Contains(p)) is { } c ? _tag[c] : null;
    void Press(object? s, PointerPressedEventArgs e) { Focus(); _at = e.GetPosition(_w); _press = Hit(_at); _drag = false; if (_press != null) e.Pointer.Capture(_w); }
    void Drag(object? s, PointerEventArgs e)
    {
        if (_press is not InputFile f) return; var p = e.GetPosition(_w); if (!_drag && Point.Distance(p, _at) < 7) return; if (!_drag) { _drag = true; if (!_sel.Contains(f)) { _sel.Clear(); _sel.Add(f); _anchor = f; _card = ""; Paint(); } }
        double best = 1e9; Rect br = default; bool after = false; foreach (var c in _w.Children) { if (_tag[c] is not InputFile x) continue; var r = c.Bounds; double d = Math.Abs(p.Y - r.Center.Y) * 3 + Math.Abs(p.X - r.Center.X); if (d < best) { best = d; br = r; after = p.X > r.Center.X; _drop = _f.IndexOf(x) + (after ? 1 : 0); } }
        _mark.IsVisible = true; _mark.Height = br.Height; _mark.Margin = new Thickness(_w.Bounds.X + (after ? br.Right + 1 : br.X - 6), _w.Bounds.Y + br.Y, 0, 0); var q = e.GetPosition(_sc); if (q.Y < 40) _sc.Offset = _sc.Offset.WithY(Math.Max(0, _sc.Offset.Y - 18)); else if (q.Y > _sc.Bounds.Height - 40) _sc.Offset = _sc.Offset.WithY(_sc.Offset.Y + 18);
    }
    void Release(object? s, PointerReleasedEventArgs e)
    {
        _mark.IsVisible = false; var t = _press; _press = null; if (t == null) return; if (_drag) { _drag = false; var m = _f.Where(_sel.Contains).ToList(); var l = _f.Take(_drop).Where(x => !_sel.Contains(x)).Concat(m).Concat(_f.Skip(_drop).Where(x => !_sel.Contains(x))).ToList(); Move(l); return; }
        if (t is string c) { _card = c; _sel.Clear(); Paint(); return; } var f = (InputFile)t; _card = ""; if ((e.KeyModifiers & KeyModifiers.Shift) != 0 && _anchor != null && _f.Contains(_anchor)) { int a = _f.IndexOf(_anchor), b = _f.IndexOf(f); for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _sel.Add(_f[i]); } else if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) { if (!_sel.Remove(f)) _sel.Add(f); _anchor = f; } else { _sel.Clear(); _sel.Add(f); _anchor = f; } Paint();
    }
}
