using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>縮圖牆：拖曳排序、旋轉、刪除、複製、插入空白頁。</summary>
public class OrganizeEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly OrganizeTool _t; readonly WrapPanel _w = new() { Margin = new Thickness(10) }; readonly Dictionary<PageItem, Border> _cell = new(); readonly Dictionary<InputFile, PdfView> _docs = new(); readonly HashSet<PageItem> _sel = new(); readonly Stack<List<PageItem>> _undo = new(); readonly TextBlock _info = Ui.T("", "sub"); PageItem? _anchor, _press; Point _at; bool _dragging; int _drop = -1; readonly ScrollViewer _sc; readonly Border _mark = new() { Background = Ui.B("#E8527C"), Width = 5, CornerRadius = new CornerRadius(3), IsHitTestVisible = false, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    public OrganizeEditor(OrganizeTool t)
    {
        _t = t; Focusable = true; var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; void A(string ic, string tx, Action a) { var b = Ui.Btn(ic, tx, a); b.Padding = new Thickness(10, 7); b.Margin = new Thickness(0, 0, 5, 5); bar.Children.Add(b); }
        A("rotate-left", "左轉", () => Turn(-90)); A("rotate-right", "右轉", () => Turn(90)); A("delete", "刪除", Del); A("content-copy", "複製", () => Do(() => { var i = _t.Pages.FindLastIndex(_sel.Contains); if (i < 0) return; _t.Pages.InsertRange(i + 1, Sel().Select(p => Clone(p)).ToList()); })); A("file-plus", "插入空白頁", () => Do(() => { int i = _t.Pages.FindLastIndex(_sel.Contains); if (i < 0) i = _t.Pages.Count - 1; var r = i >= 0 ? _t.Pages[i] : null; _t.Pages.Insert(i + 1, new PageItem { W = r?.W ?? 595, H = r?.H ?? 842 }); }));
        A("arrow-collapse-up", "移到最前", () => MoveTo(0)); A("arrow-collapse-down", "移到最後", () => MoveTo(_t.Pages.Count)); A("swap-horizontal", "順序反轉", () => Do(() => _t.Pages.Reverse())); A("select-all", "全選", () => { _sel.Clear(); foreach (var p in _t.Pages) _sel.Add(p); Paint(); }); A("numeric", "選單數頁", () => Alt(0)); A("numeric", "選雙數頁", () => Alt(1)); A("undo", "復原", Undo); bar.Children.Add(_info);
        DockPanel.SetDock(bar, Dock.Top); Children.Add(bar); var g = new Panel(); g.Children.Add(_w); g.Children.Add(_mark); _sc = new ScrollViewer { Content = g }; Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), Child = _sc, ClipToBounds = true });
        KeyDown += (_, e) => { bool c = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0; if (e.Key is Key.Delete or Key.Back) Del(); else if (c && e.Key == Key.A) { foreach (var p in _t.Pages) _sel.Add(p); Paint(); } else if (c && e.Key == Key.Z) Undo(); else return; e.Handled = true; };
        _w.PointerPressed += Press; _w.PointerMoved += Move; _w.PointerReleased += Release; _w.Background = Brushes.Transparent;
    }
    static PageItem Clone(PageItem p) => new() { File = p.File, Page = p.Page, Rotate = p.Rotate, W = p.W, H = p.H };
    List<PageItem> Sel() => _t.Pages.Where(_sel.Contains).ToList();
    void Push() => _undo.Push(_t.Pages.Select(p => p).ToList());
    readonly Stack<Dictionary<PageItem, int>> _rot = new();
    void Do(Action a) { Push(); _rot.Push(_t.Pages.Distinct().ToDictionary(p => p, p => p.Rotate)); a(); Build(); Edited?.Invoke(); }
    void Undo() { if (_undo.Count == 0) return; var l = _undo.Pop(); foreach (var (p, r) in _rot.Pop()) { p.Rotate = r; if (_cell.TryGetValue(p, out var c)) ((PageView)c.Child!).Rotation = r; } _t.Pages.Clear(); _t.Pages.AddRange(l); Build(); Edited?.Invoke(); }
    void Turn(int d) { if (_sel.Count == 0) foreach (var p in _t.Pages) _sel.Add(p); Do(() => { foreach (var p in _sel) { p.Rotate += d; if (_cell.TryGetValue(p, out var c)) ((PageView)c.Child!).Rotation = p.Rotate; } }); }
    void Del() { if (_sel.Count > 0) Do(() => { _t.Pages.RemoveAll(_sel.Contains); _sel.Clear(); }); }
    void Alt(int r) { _sel.Clear(); for (int i = r; i < _t.Pages.Count; i += 2) _sel.Add(_t.Pages[i]); Paint(); }
    void MoveTo(int at) { var s = Sel(); if (s.Count == 0) return; Do(() => { int k = _t.Pages.Take(at).Count(p => !_sel.Contains(p)); _t.Pages.RemoveAll(_sel.Contains); _t.Pages.InsertRange(k, s); }); }
    public void SetFiles(List<InputFile> f) { foreach (var k in _docs.Keys.Where(k => !f.Contains(k)).ToList()) { _docs[k].Dispose(); _docs.Remove(k); } foreach (var x in f) if (!_docs.ContainsKey(x)) _docs[x] = new PdfView(x.Data); _undo.Clear(); _rot.Clear(); _sel.RemoveWhere(p => !_t.Pages.Contains(p)); Build(); }
    void Build()
    {
        foreach (var k in _cell.Keys.Where(k => !_t.Pages.Contains(k)).ToList()) _cell.Remove(k); _w.Children.Clear(); int i = 0;
        foreach (var p in _t.Pages)
        {
            if (!_cell.TryGetValue(p, out var c)) { var v = new PageView(p.File == null ? null : _docs[p.File], p.Page, 118, p.W, p.H) { Rotation = p.Rotate, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; _cell[p] = c = new Border { Child = v, Width = 150, Height = 212, Margin = new Thickness(4), CornerRadius = new CornerRadius(14), Tag = p, Cursor = new Cursor(StandardCursorType.Hand) }; }
            var pv = (PageView)c.Child!; pv.Label = p.File == null ? $"{++i}（空白）" : $"{++i}"; pv.InvalidateVisual(); _w.Children.Add(c);
        }
        Paint();
    }
    void Paint() { foreach (var (p, c) in _cell) { bool on = _sel.Contains(p); c.Background = on ? Ui.B("#FFE27A") : Brushes.Transparent; c.BorderBrush = Ui.B("#E8729A"); c.BorderThickness = new Thickness(on ? 2.5 : 0); } _info.Text = $"共 {_t.Pages.Count} 頁" + (_sel.Count > 0 ? $"，已選 {_sel.Count} 頁" : ""); }
    PageItem? Hit(Point p) => _w.Children.FirstOrDefault(c => c.Bounds.Contains(p)) is Border b ? (PageItem)b.Tag! : null;
    void Press(object? s, PointerPressedEventArgs e) { Focus(); _at = e.GetPosition(_w); _press = Hit(_at); _dragging = false; if (_press == null) { _sel.Clear(); Paint(); } else e.Pointer.Capture(_w); }
    void Move(object? s, PointerEventArgs e)
    {
        if (_press == null) return; var p = e.GetPosition(_w); if (!_dragging && Point.Distance(p, _at) < 7) return; if (!_dragging) { _dragging = true; if (!_sel.Contains(_press)) { _sel.Clear(); _sel.Add(_press); Paint(); } }
        // 找出最近的插入位置
        _drop = _w.Children.Count; double best = 1e9; Rect br = default; bool after = false; for (int i = 0; i < _w.Children.Count; i++) { var r = _w.Children[i].Bounds; double d = Math.Abs(p.Y - r.Center.Y) * 3 + Math.Abs(p.X - r.Center.X); if (d < best) { best = d; br = r; after = p.X > r.Center.X; _drop = i + (after ? 1 : 0); } }
        _mark.IsVisible = true; _mark.Height = br.Height; _mark.Margin = new Thickness(_w.Bounds.X + (after ? br.Right + 1 : br.X - 6), _w.Bounds.Y + br.Y, 0, 0); var q = e.GetPosition(_sc); if (q.Y < 40) _sc.Offset = _sc.Offset.WithY(Math.Max(0, _sc.Offset.Y - 18)); else if (q.Y > _sc.Bounds.Height - 40) _sc.Offset = _sc.Offset.WithY(_sc.Offset.Y + 18);
    }
    void Release(object? s, PointerReleasedEventArgs e)
    {
        _mark.IsVisible = false; if (_press == null) return; if (_dragging) MoveTo(_drop);
        else if ((e.KeyModifiers & KeyModifiers.Shift) != 0 && _anchor != null && _t.Pages.Contains(_anchor)) { int a = _t.Pages.IndexOf(_anchor), b = _t.Pages.IndexOf(_press); for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) _sel.Add(_t.Pages[i]); Paint(); }
        else { bool m = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0; if (m) { if (!_sel.Remove(_press)) _sel.Add(_press); } else { bool only = _sel.Count == 1 && _sel.Contains(_press); _sel.Clear(); if (!only) _sel.Add(_press); } _anchor = _press; Paint(); }
        _press = null; _dragging = false;
    }
}
