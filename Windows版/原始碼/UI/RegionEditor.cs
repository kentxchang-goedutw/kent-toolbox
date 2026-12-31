using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;
using SkiaSharp;

namespace ToolBox.UI;

/// <summary>在照片或影片畫面上框範圍：裁切（一個框）或遮蔽（很多框）。</summary>
public class RegionEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly Tool _tool; readonly IRegions _t; List<InputFile> _files = new(); int _i; readonly Canvas2 _c; readonly TextBlock _name = Ui.T("", "", 13.5), _hint = Ui.T("", "sub", 13.5); readonly StackPanel _nav; readonly Slider _seek = new() { Minimum = 0, IsVisible = false }; int _gen; readonly TextBlock _found = Ui.T("", "sub", 13); readonly Stack<(InputFile, List<Region>)> _undo = new(); readonly WrapPanel _bar = new(); double _at;
    InputFile? File_ => _i < _files.Count ? _files[_i] : null; List<Region> Areas { get { if (File_ == null) return new(); if (!_t.Areas.TryGetValue(File_, out var l)) _t.Areas[File_] = l = _t.Crop ? new() { new Region() } : new(); return l; } }
    public RegionEditor(Tool t)
    {
        _tool = t; _t = (IRegions)t; Focusable = true; _c = new Canvas2(this); _name.TextWrapping = TextWrapping.NoWrap; _name.MaxWidth = 220; _name.TextTrimming = TextTrimming.CharacterEllipsis; _nav = Ui.Row(5, Ui.Btn("chevron-left", null, () => Go(_i - 1), "", "上一張"), _name, Ui.Btn("chevron-right", null, () => Go(_i + 1), "", "下一張")); var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; SetDock(_nav, Dock.Right); top.Children.Add(_nav); _hint.Text = _t.RegionHint; void B(string ic, string s, Action a, string cls = "") { var b = Ui.Btn(ic, s, a, cls); b.Padding = new Thickness(11, 7); b.Margin = new Thickness(0, 0, 6, 5); _bar.Children.Add(b); }
        if (_t.Crop) { foreach (var (n, r) in new[] { ("16:9", 16 / 9.0), ("9:16", 9 / 16.0), ("4:3", 4 / 3.0), ("1:1", 1.0) }) B("crop", n, () => Shape(r)); B("undo", "整個畫面", () => { Push(); Areas.Clear(); Areas.Add(new Region()); Done(); }); } else { B("face-recognition", "自動找臉", async () => await Faces(false)); B("face-recognition", "每張都找", async () => await Faces(true)); B("undo", "復原", Undo); B("delete", "清除這張", () => { Push(); Areas.Clear(); Done(); }); }
        var tl = Ui.Col(4, _bar, Ui.Row(12, _hint, _found)); top.Children.Add(tl); SetDock(top, Dock.Top); Children.Add(top); SetDock(_seek, Dock.Bottom); Children.Add(_seek); Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), ClipToBounds = true, Padding = new Thickness(14), Child = _c });
        _seek.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty) { _at = _seek.Value; Load(true); } }; _t.LookChanged += () => { if (_t.Crop && File_ != null) { Areas.Clear(); Areas.Add(new Region()); } Load(false); };
        KeyDown += (_, e) => { if (e.Key is Key.Delete or Key.Back && _c.Sel != null && !_t.Crop) { Push(); Areas.Remove(_c.Sel); _c.Sel = null; Done(); e.Handled = true; } else if (e.Key == Key.Z && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) { Undo(); e.Handled = true; } else if (e.Key == Key.PageDown) Go(_i + 1); else if (e.Key == Key.PageUp) Go(_i - 1); };
    }
    void Push() { if (File_ != null) _undo.Push((File_, Areas.Select(r => r.Copy()).ToList())); }
    void Undo() { if (_undo.Count == 0) return; var (f, l) = _undo.Pop(); _t.Areas[f] = l; int i = _files.IndexOf(f); if (i >= 0 && i != _i) Go(i); _c.Sel = null; Done(); }
    void Done() { _c.InvalidateVisual(); Edited?.Invoke(); }
    void Go(int i) { if (i < 0 || i >= _files.Count) return; _i = i; _c.Sel = null; _found.Text = ""; Load(false); }
    void Shape(double r) { if (_c.Bmp == null) return; Push(); double W = _c.Bmp.Size.Width, H = _c.Bmp.Size.Height, w = 1, h = W / H / r; if (h > 1) { w = r * H / W; h = 1; } Areas.Clear(); Areas.Add(new Region { X = (1 - w) / 2, Y = (1 - h) / 2, W = w, H = h }); Done(); }
    async Task Faces(bool all)
    {
        if (File_ == null) return; _bar.IsEnabled = false; int n = 0, none = 0; bool round = (_tool as ImageHideTool)?.Round ?? true; try
        {
            foreach (var f in all ? _files.ToList() : new() { File_ })
            {
                _found.Text = all ? $"正在找第 {_files.IndexOf(f) + 1} 張…" : "正在找臉…"; var (faces, w, h) = await Task.Run(() => { using var b = Img.Load(f.Path)[0]; return (Vision.Faces(b), b.Width, b.Height); }); if (!_t.Areas.TryGetValue(f, out var l)) _t.Areas[f] = l = new(); _undo.Push((f, l.Select(r => r.Copy()).ToList())); if (faces.Count == 0) none++;
                foreach (var r in faces) { r.Inflate(r.Width * 0.14f, r.Height * 0.12f); double x = Math.Max(0, r.Left / w), y = Math.Max(0, r.Top / h); var a = new Region { X = x, Y = y, W = Math.Min(1 - x, r.Right / w - x), H = Math.Min(1 - y, r.Bottom / h - y), Round = round }; if (l.Any(q => Math.Abs(q.X + q.W / 2 - a.X - a.W / 2) < a.W / 3 && Math.Abs(q.Y + q.H / 2 - a.Y - a.H / 2) < a.H / 3)) continue; l.Add(a); n++; }
            }
            _found.Text = n == 0 ? "沒有找到新的臉，請自己框選。" : $"找到 {n} 張臉" + (none > 0 ? $"，有 {none} 張照片沒找到" : "") + "。請檢查有沒有漏掉。"; Done();
        }
        catch (Exception e) { _found.Text = ""; await Dialogs.Message(this, "無法自動找臉", e.Message); } finally { _bar.IsEnabled = true; }
    }
    public void SetFiles(List<InputFile> f) { var cur = File_; _files = f.ToList(); _i = Math.Max(0, cur == null ? 0 : _files.IndexOf(cur)); if (_files.Count == 0) { _gen++; _c.Set(null); return; } var m = File_!.Media; if (m != null) { _at = 0; _seek.Maximum = Math.Max(0.1, m.Duration - 0.1); _seek.Value = 0; _seek.IsVisible = true; } _nav.IsVisible = _files.Count > 1; Load(false); }
    void Load(bool delay)
    {
        var f = File_; if (f == null) return; _name.Text = $"{_i + 1}／{_files.Count}　{f.Name}"; int g = ++_gen, turn = _t.Turn; double at = _at; Task.Run(async () => { if (delay) await Task.Delay(120); if (g != _gen) return null; using var b = f.Media != null ? Img.Decode(Ff.Frame(f.Path, at, 1400))! : Img.Load(f.Path)[0]; using var s = Img.Fit(b, 1600); using var r = Img.Rotate(s, turn); return Img.Encode(r, Img.HasAlpha(r) ? ".png" : ".jpg", 92); }).ContinueWith(t => Dispatcher.UIThread.Post(() => { if (g == _gen && t.IsCompletedSuccessfully && t.Result != null) _c.Set(new Bitmap(new MemoryStream(t.Result))); }));
    }

    sealed class Canvas2(RegionEditor o) : Control
    {
        public Bitmap? Bmp; public Region? Sel; Rect _r; int _drag = -1; Point _p0; Region _o = new(); bool _moved;   // _drag：0–7 八個控制點、8 移動、9 新增
        public void Set(Bitmap? b) { Bmp = b; InvalidateVisual(); }
        void Layout() { if (Bmp == null) { _r = default; return; } double k = Math.Min(Bounds.Width / Bmp.Size.Width, Bounds.Height / Bmp.Size.Height); double w = Bmp.Size.Width * k, h = Bmp.Size.Height * k; _r = new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h); }
        Rect R(Region a) => new(_r.X + a.X * _r.Width, _r.Y + a.Y * _r.Height, a.W * _r.Width, a.H * _r.Height);
        static Point[] Hs(Rect r) => new[] { r.TopLeft, new(r.Center.X, r.Y), r.TopRight, new(r.Right, r.Center.Y), r.BottomRight, new(r.Center.X, r.Bottom), r.BottomLeft, new(r.X, r.Center.Y) };
        (Region?, int) Hit(Point p) { var l = o.Areas; foreach (var a in l.AsEnumerable().Reverse().OrderByDescending(a => a == Sel)) { var r = R(a); if (o._t.Crop || a == Sel) { var h = Hs(r); for (int i = 0; i < 8; i++) if (Point.Distance(h[i], p) < 11) return (a, i); } if (r.Contains(p)) return (a, 8); } return (null, 9); }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { if (Bmp == null) return; o.Focus(); _p0 = e.GetPosition(this); var (a, h) = Hit(_p0); if (o._t.Crop && a == null) return; o.Push(); _drag = h; _moved = false; Sel = a; _o = a?.Copy() ?? new(); e.Pointer.Capture(this); e.Handled = true; InvalidateVisual(); }
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            var p = e.GetPosition(this); if (_drag < 0) { var (_, h) = Hit(p); Cursor = new Cursor(h switch { 0 => StandardCursorType.TopLeftCorner, 4 => StandardCursorType.BottomRightCorner, 2 => StandardCursorType.TopRightCorner, 6 => StandardCursorType.BottomLeftCorner, 1 or 5 => StandardCursorType.SizeNorthSouth, 3 or 7 => StandardCursorType.SizeWestEast, 8 => StandardCursorType.SizeAll, _ => o._t.Crop ? StandardCursorType.Arrow : StandardCursorType.Cross }); return; }
            double dx = (p.X - _p0.X) / _r.Width, dy = (p.Y - _p0.Y) / _r.Height; if (!_moved && Point.Distance(p, _p0) < 3) return; _moved = true; double C(double v) => Math.Clamp(v, 0, 1);
            if (_drag == 9) { if (Sel == null) { Sel = new Region { Round = (o._tool as ImageHideTool)?.Round ?? false }; o.Areas.Add(Sel); } double x0 = C((_p0.X - _r.X) / _r.Width), y0 = C((_p0.Y - _r.Y) / _r.Height), x1 = C(x0 + dx), y1 = C(y0 + dy); Sel.X = Math.Min(x0, x1); Sel.Y = Math.Min(y0, y1); Sel.W = Math.Abs(x1 - x0); Sel.H = Math.Abs(y1 - y0); }
            else if (_drag == 8) { Sel!.X = Math.Clamp(_o.X + dx, 0, 1 - _o.W); Sel.Y = Math.Clamp(_o.Y + dy, 0, 1 - _o.H); }
            else { double l = _o.X, t = _o.Y, r = l + _o.W, b = t + _o.H; const double m = 0.02; if (_drag is 0 or 6 or 7) l = Math.Clamp(l + dx, 0, r - m); if (_drag is 2 or 3 or 4) r = Math.Clamp(r + dx, l + m, 1); if (_drag is 0 or 1 or 2) t = Math.Clamp(t + dy, 0, b - m); if (_drag is 4 or 5 or 6) b = Math.Clamp(b + dy, t + m, 1); (Sel!.X, Sel.Y, Sel.W, Sel.H) = (l, t, r - l, b - t); }
            InvalidateVisual();
        }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { if (_drag < 0) return; _drag = -1; if (Sel != null && (Sel.W < 0.005 || Sel.H < 0.005)) { o.Areas.Remove(Sel); Sel = null; } if (_moved) o.Done(); else { o._undo.TryPop(out _); InvalidateVisual(); } }
        public override void Render(DrawingContext g)
        {
            g.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); if (Bmp == null) return; Layout(); g.DrawImage(Bmp, _r); var pink = new Pen(Ui.B("#E8527C"), 2.5);
            foreach (var a in o.Areas)
            {
                var r = R(a); if (o._t.Crop) { var dim = new SolidColorBrush(Color.Parse("#1E2033"), 0.55); g.FillRectangle(dim, new Rect(_r.X, _r.Y, _r.Width, r.Y - _r.Y)); g.FillRectangle(dim, new Rect(_r.X, r.Bottom, _r.Width, Math.Max(0, _r.Bottom - r.Bottom))); g.FillRectangle(dim, new Rect(_r.X, r.Y, r.X - _r.X, r.Height)); g.FillRectangle(dim, new Rect(r.Right, r.Y, Math.Max(0, _r.Right - r.Right), r.Height)); g.DrawRectangle(null, pink, r); }
                else { var f = new SolidColorBrush(Color.Parse("#2B59FF"), a == Sel ? 0.5 : 0.36); if (a.Round) g.DrawEllipse(f, pink, r.Center, r.Width / 2, r.Height / 2); else g.DrawRectangle(f, pink, r); }
                if (o._t.Crop || a == Sel) foreach (var h in Hs(r)) g.DrawEllipse(Brushes.White, pink, h, 5.5, 5.5);
            }
        }
        protected override void OnSizeChanged(SizeChangedEventArgs e) => InvalidateVisual();
    }
}
