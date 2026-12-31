using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

public interface IEditor { void SetFiles(List<InputFile> f); event Action? Edited; }

/// <summary>在頁面上放文字、簽名、印章、遮蔽框、套印欄位，或框選裁切範圍。</summary>
public class AnnotEditor : DockPanel, IEditor
{
    public event Action? Edited; public readonly Control Nav; public Border PropsCard { get; }
    readonly Tool _tool; readonly string _mode; readonly Surface _s; PdfView? _doc; int _page; readonly TextBlock _pageText = Ui.T("", ""); readonly WrapPanel _tools = new(); readonly ContentControl _props = new(); readonly ScrollViewer _scroll; double _zoom = 1;
    List<Annot> _items; readonly Stack<List<Annot>> _undo = new(); AK? _kind; readonly List<ToggleButton> _toggles = new(); byte[]? _img; string _stamp = "", _color = "#D64550"; string[] _cols = Array.Empty<string>();
    public AnnotEditor(Tool t)
    {
        _tool = t; _mode = t switch { RedactTool => "redact", CoverTool => "cover", NameMergeTool => "names", CropTool => "crop", _ => "sign" }; _items = t switch { AnnotTool a => a.Items, NameMergeTool n => n.Fields, _ => new() };
        _s = new Surface(this) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; _scroll = new ScrollViewer { Content = new Border { Child = _s, Padding = new Thickness(20), HorizontalAlignment = HorizontalAlignment.Center }, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }; _scroll.SizeChanged += (_, _) => Fit();
        var nav = Ui.Row(4, Ui.Btn("chevron-left", null, () => Go(_page - 1), "", "上一頁"), _pageText, Ui.Btn("chevron-right", null, () => Go(_page + 1), "", "下一頁"), new Border { Width = 8 }, Ui.Btn("minus", null, () => Z(1 / 1.25), "", "縮小"), Ui.Btn("plus", null, () => Z(1.25), "", "放大"), Ui.Btn("undo", null, Undo, "", "復原"));
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; Nav = nav; bar.Children.Add(_tools); DockPanel.SetDock(bar, Dock.Top); Children.Add(bar);
        Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), Child = _scroll, ClipToBounds = true }); RenderOptions.SetBitmapInterpolationMode(_s, BitmapInterpolationMode.HighQuality); PropsCard = Ui.Card(Ui.Col(12, Ui.T("選取的物件", "h2"), _props)); PropsCard.Background = Ui.B("#FFF8E3"); PropsCard.IsVisible = false; Focusable = true;
        KeyDown += (_, e) => { if (e.Source is TextBox) return; if (e.Key is Key.Delete or Key.Back && _s.Sel != null) { Delete(); e.Handled = true; } if (e.Key == Key.Z && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) { Undo(); e.Handled = true; } if (e.Key == Key.Escape) Mode(null); };
        BuildTools();
        if (t is NameMergeTool nm) { void C() { if (!nm.Columns.SequenceEqual(_cols)) BuildTools(); } nm.Names.Changed += C; nm.Header.Changed += C; }
    }

    void Toggle(string icon, string text, AK? k, Action? before = null)
    {
        var b = new ToggleButton { Content = Ui.Row(6, Ui.Icon(icon, 17), Ui.T(text)), Margin = new Thickness(0, 0, 5, 5), Padding = new Thickness(10, 7), Tag = k }; b.Click += (_, _) => { before?.Invoke(); Mode(k); }; _toggles.Add(b); _tools.Children.Add(b);
    }
    void Mode(AK? k) { _kind = k; foreach (var b in _toggles) b.IsChecked = Equals(b.Tag, k); _s.Cursor = new Cursor(k == null ? StandardCursorType.Arrow : StandardCursorType.Cross); if (k != null) { _s.Sel = null; Props(); } _s.InvalidateVisual(); }
    void BuildTools()
    {
        _tools.Children.Clear(); _toggles.Clear();
        switch (_mode)
        {
            case "crop": _tools.Children.Add(Ui.T("拖曳粉紅色框，框住要留下的範圍（所有頁面套用同樣比例）", "sub")); break;
            case "names":
                _cols = ((NameMergeTool)_tool).Columns; _tools.Children.Add(Ui.T("按一下就會放到頁面：", "sub"));
                foreach (var c in _cols.Where(c => c != "")) { var b = Ui.Btn("plus", c, () => AddField("{" + c + "}")); b.Margin = new Thickness(5, 0, 0, 5); _tools.Children.Add(b); } var tx = Ui.Btn("format-text", "一般文字", () => AddField("請輸入文字")); tx.Margin = new Thickness(5, 0, 0, 5); _tools.Children.Add(tx); break;
            case "redact": Toggle("square", "框選塗黑", AK.Black); Toggle("cursor-default-click", "選取", null); Mode(AK.Black); break;
            case "cover": Toggle("square-outline", "白框蓋住", AK.White); Toggle("cursor-default-click", "選取", null); Mode(AK.White); break;
            default:
                Toggle("cursor-default-click", "選取", null); Toggle("format-text", "文字", AK.Text); var sg = Ui.Btn("signature-freehand", "簽名", () => { }); sg.Flyout = SignFlyout(); var st = Ui.Btn("stamper", "印章", () => { }); st.Flyout = StampFlyout(); foreach (var b in new[] { sg, st }) { b.Margin = new Thickness(0, 0, 5, 5); b.Padding = new Thickness(10, 7); _tools.Children.Add(b); }
                Toggle("marker", "螢光筆", AK.Highlight, () => _color = "#FFD84D"); Toggle("gesture", "手寫", AK.Pen, Red); Toggle("arrow-top-right", "箭頭", AK.Arrow, Red); Toggle("vector-line", "直線", AK.Line, Red); Toggle("rectangle", "方框", AK.Rect, Red); Toggle("circle-outline", "圓圈", AK.Ellipse, Red); Mode(null); break;
        }
        void Red() => _color = "#D64550";
    }

    Flyout SignFlyout()
    {
        var p = new StackPanel { Spacing = 8, Width = 280 }; var f = new Flyout { Content = p, Placement = PlacementMode.BottomEdgeAlignedLeft };
        f.Opening += (_, _) => Fill(); return f;
        void Fill()
        {
            p.Children.Clear(); var w = new WrapPanel(); foreach (var file in Directory.GetFiles(Store.Images, "*.png").OrderByDescending(File.GetLastWriteTime).Take(12))
            {
                var data = File.ReadAllBytes(file); var use = new Button { Content = new Image { Source = new Bitmap(new MemoryStream(data)), Width = 100, Height = 52, Stretch = Stretch.Uniform }, Padding = new Thickness(6) }; use.Click += (_, _) => { f.Hide(); PlaceImage(data); };
                var del = Ui.Btn("delete", null, () => { File.Delete(file); Fill(); }, "flat", "刪除這個簽名"); w.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6), Children = { use, del } });
            }
            if (w.Children.Count > 0) p.Children.Add(new ScrollViewer { Content = w, MaxHeight = 260 }); else p.Children.Add(Ui.T("還沒有簽名，先建立一個：", "sub"));
            p.Children.Add(Ui.Btn("signature-freehand", "手寫新簽名", async () => { f.Hide(); if (await Dialogs.Signature(this) is { } d) { Keep(d); PlaceImage(d); } }));
            p.Children.Add(Ui.Btn("image-plus", "從圖片加入（自動去白底）", async () => { f.Hide(); var r = await Files.Pick(this, false, In.Images); if (r.Count == 0) return; try { var d = Cutout(r[0]); Keep(d); PlaceImage(d); } catch (Exception e) { await Dialogs.Message(this, "無法使用這張圖片", e.Message); } }));
        }
        static void Keep(byte[] d) => File.WriteAllBytes(Path.Combine(Store.Images, $"{DateTime.Now:yyyyMMddHHmmss}.png"), d);
    }
    /// <summary>白紙上的簽名或印章照片：去掉紙張底色，只留下筆跡。</summary>
    static byte[] Cutout(string path)
    {
        using var raw = Img.Load(path)[0]; using var b = Img.Fit(raw, 1200); if (Img.HasAlpha(b)) return Img.Encode(b, ".png"); using var e = Img.Enhance(b, "color", 40); var px = e.Pixels; for (int i = 0; i < px.Length; i++) { int lo = Math.Min(px[i].Red, Math.Min(px[i].Green, px[i].Blue)); byte a = (byte)Math.Clamp((250 - lo) * 1.6, 0, 255); if (a < 20) a = 0; px[i] = px[i].WithAlpha(a); }
        int w = e.Width, h = e.Height, x0 = w, y0 = h, x1 = 0, y1 = 0; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (px[y * w + x].Alpha > 60) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); } if (x1 <= x0 || y1 <= y0) throw new UserError("圖片裡找不到簽名或印章。");
        using var o = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul)) { Pixels = px }; using var cut = new SkiaSharp.SKBitmap(); o.ExtractSubset(cut, new SkiaSharp.SKRectI(x0, y0, x1 + 1, y1 + 1)); using var c2 = cut.Copy(); return Img.Encode(c2, ".png");
    }
    Flyout StampFlyout()
    {
        var w = new WrapPanel { Width = 330 }; var f = new Flyout { Content = w, Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var (t, c) in new[] { ("已閱", "#D64550"), ("優", "#D64550"), ("甲上", "#D64550"), ("加油", "#E08A2E"), ("你好棒", "#E8729A"), ("已訂正", "#3E9B6E"), ("請訂正", "#D64550"), ("家長簽名", "#3A7BD5"), ("與正本相符", "#D64550"), ("影本", "#3A7BD5"), ("機密", "#D64550"), ("急件", "#D64550"), ("草稿", "#8A8F98"), ("核准", "#3E9B6E") })
        { var b = new Button { Content = new Border { BorderBrush = Ui.B(c), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), Child = new TextBlock { Text = t, Foreground = Ui.B(c), FontSize = 15 } }, Padding = new Thickness(5), Margin = new Thickness(0, 0, 5, 5) }; b.Click += (_, _) => { f.Hide(); PlaceStamp(t, c); }; w.Children.Add(b); }
        w.Children.Add(Ui.Btn("plus", "自訂印章", async () => { f.Hide(); if (await Dialogs.Stamp(this) is { } r) PlaceStamp(r.Text, r.Color); })); return f;
    }
    void PlaceImage(byte[] d) { _img = d; using var b = SkiaSharp.SKBitmap.Decode(d); double w = 150, h = w * b.Height / b.Width; if (h > 120) { h = 120; w = h * b.Width / b.Height; } Put(new Annot { Kind = AK.Image, Image = d, W = w, H = h }); }
    void PlaceStamp(string t, string c) { _stamp = t; double h = 40; Put(new Annot { Kind = AK.Stamp, Text = t, Color = c, H = h, W = Math.Max(h, t.Length * h * 0.62 + h * 0.45) }); }
    void AddField(string t) => Put(new Annot { Kind = AK.Text, Text = t, Size = 24, Color = "#222222", Font = Fonts.Hand, W = 10, H = 10 });
    /// <summary>放到目前看得到的頁面中央。</summary>
    void Put(Annot a)
    {
        if (_doc == null) return; Push(); var (w, h) = _doc.Size(_page); double z = _s.Z; var mid = _scroll.TranslatePoint(new Point(_scroll.Bounds.Width / 2, _scroll.Bounds.Height / 2), _s) ?? default; double cx = Math.Clamp(mid.X / z, 0, w), cy = Math.Clamp(mid.Y / z, 0, h);
        if (a.Kind == AK.Text) Measure(a); int n = _items.Count(i => i.Page == _page) % 8; a.Page = _page; a.X = Math.Clamp(cx - a.W / 2 + n * 12, 0, Math.Max(0, w - a.W)); a.Y = Math.Clamp(cy - a.H / 2 + n * 20, 0, Math.Max(0, h - a.H)); _items.Add(a); Mode(null); _s.Sel = a; Props(); Done();
    }
    internal static FormattedText Ft(Annot a, string s) => new(s == "" ? " " : s, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font(a.Font), FontStyle.Normal, a.Bold ? FontWeight.Bold : FontWeight.Normal), a.Size, Ui.B(a.Color));
    static void Measure(Annot a) { a.W = Math.Max(a.Size, a.Lines.Max(l => Ft(a, l).WidthIncludingTrailingWhitespace)); a.H = a.Lines.Length * a.Size * Annot.Gap; }
    void Push() => _undo.Push(_items.Select(i => { var c = i.Clone(); c.Points = i.Points.ToList(); return c; }).ToList());
    void Undo() { if (_undo.Count == 0) return; var p = _undo.Pop(); _items.Clear(); _items.AddRange(p); _s.Sel = null; Props(); Done(); }
    void Done() { _s.InvalidateVisual(); Edited?.Invoke(); }
    void Delete() { if (_s.Sel == null) return; Push(); _items.Remove(_s.Sel); _s.Sel = null; Props(); Done(); }

    void Props()
    {
        var a = _s.Sel; _items.RemoveAll(i => i != a && i.Kind == AK.Text && string.IsNullOrWhiteSpace(i.Text)); PropsCard.IsVisible = a != null; if (a == null) { _props.Content = null; return; } var w = new WrapPanel(); void Add(Control c) { c.Margin = new Thickness(0, 0, 10, 10); c.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(c); }
        if (a.Kind is AK.Text or AK.Stamp) { var b = new TextBox { Text = a.Text, AcceptsReturn = a.Kind == AK.Text, Width = 300, MaxHeight = 110, TextWrapping = TextWrapping.Wrap, Watermark = "輸入文字" }; b.TextChanged += (_, _) => { a.Text = b.Text ?? ""; if (a.Kind == AK.Text) Measure(a); Done(); }; Add(b); if (a.Kind == AK.Text) Avalonia.Threading.Dispatcher.UIThread.Post(() => { b.Focus(); if (a.Text is "請輸入文字") b.SelectAll(); }); }
        if (a.Kind == AK.Text)
        {
            var f = new ComboBox { ItemsSource = Fonts.Names, SelectedItem = a.Font, MinWidth = 128 }; f.SelectionChanged += (_, _) => { a.Font = (string)f.SelectedItem!; Measure(a); Done(); }; Add(f);
            var n = new NumericUpDown { Value = (decimal)a.Size, Minimum = 6, Maximum = 300, Increment = 2, FormatString = "0", Width = 118, CornerRadius = new CornerRadius(12) }; ToolTip.SetTip(n, "字的大小"); n.ValueChanged += (_, _) => { a.Size = (double)(n.Value ?? 16); Measure(a); Done(); }; Add(n); var bd = new CheckBox { Content = "粗體", IsChecked = a.Bold }; bd.IsCheckedChanged += (_, _) => { a.Bold = bd.IsChecked == true; Measure(a); Done(); }; Add(bd);
        }
        if (a.Kind is not (AK.Image or AK.Black or AK.White)) Add(OptionPanel.Colors(a.Color, c => { a.Color = c; Done(); }));
        if (a.Kind is AK.Rect or AK.Ellipse or AK.Line or AK.Arrow or AK.Pen) { var n = new NumericUpDown { Value = (decimal)a.Stroke, Minimum = 1, Maximum = 20, FormatString = "0", Width = 112, CornerRadius = new CornerRadius(12) }; ToolTip.SetTip(n, "線條粗細"); n.ValueChanged += (_, _) => { a.Stroke = (double)(n.Value ?? 2); Done(); }; Add(n); }
        if (_doc!.PageCount > 1) Add(Ui.Btn("content-copy", "每一頁都放", () => { Push(); for (int i = 0; i < _doc.PageCount; i++) if (i != a.Page && !_items.Any(x => x.Page == i && x.Kind == a.Kind && x.X == a.X && x.Y == a.Y && x.Text == a.Text)) { var c = a.Clone(); c.Page = i; c.Points = a.Points.ToList(); _items.Add(c); } Done(); }));
        Add(Ui.Btn("delete", "刪除", Delete)); _props.Content = w;
    }

    public void SetFiles(List<InputFile> f)
    {
        var old = _doc; _doc = f.Count > 0 && f[0].Data.Length > 0 ? new PdfView(f[0].Data) : null; if (_items.Count > 0 && (_doc == null || _last != null && !ReferenceEquals(_last, f[0]))) { _items.Clear(); _undo.Clear(); _s.Sel = null; Props(); } _last = f.Count > 0 ? f[0] : null; Go(0); old?.Dispose(); IsEnabled = _doc != null;
    }
    InputFile? _last;
    void Go(int p) { if (_doc == null) { _pageText.Text = ""; _s.Set(null, 0, 1); return; } _page = Math.Clamp(p, 0, _doc.PageCount - 1); _pageText.Text = $" {_page + 1} / {_doc.PageCount} "; _s.Sel = null; Props(); Fit(); }
    void Z(double k) { _zoom = Math.Clamp(_zoom * k, 0.3, 6); Fit(); }
    void Fit() { if (_doc == null || _scroll.Bounds.Height < 60) return; var (w, h) = _doc.Size(_page); double z = Math.Max(Math.Min((_scroll.Bounds.Width - 60) / w, (_scroll.Bounds.Height - 48) / h), 0.05) * _zoom; _s.Set(_doc, _page, z); }

    /// <summary>畫頁面和物件，並處理滑鼠操作。</summary>
    class Surface(AnnotEditor ed) : Control
    {
        public Annot? Sel; public double Z = 1; PdfView? _d; int _p; WriteableBitmap? _b; int _gen; Annot? _new; string _drag = ""; Point _start; (double X, double Y, double W, double H) _orig; List<(double X, double Y)> _op = new(); bool _moved;
        public void Set(PdfView? d, int p, double z)
        {
            bool same = d == _d && p == _p; _d = d; _p = p; Z = z; if (!same) { _b?.Dispose(); _b = null; } InvalidateMeasure(); InvalidateVisual(); int g = ++_gen; if (d == null) return; double s = VisualRoot?.RenderScaling ?? 1; var (w, h) = d.Size(p); int pw = Math.Clamp((int)(w * z * s), 1, 6000), ph = Math.Clamp((int)(h * z * s), 1, 6000);
            Task.Run(() => { if (g != _gen) return; var b = new WriteableBitmap(new PixelSize(pw, ph), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul); using (var f = b.Lock()) d.RenderTo(p, f.Address, pw, ph, f.RowBytes); Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (g != _gen) { b.Dispose(); return; } _b?.Dispose(); _b = b; InvalidateVisual(); }); });
        }
        (float W, float H) Pg => _d?.Size(_p) ?? (10, 10);
        protected override Size MeasureOverride(Size a) => new(Pg.W * Z, Pg.H * Z);
        static Rect R(Annot a) { if (a.Points.Count == 0) return new Rect(a.X, a.Y, a.W, a.H); double x0 = a.Points.Min(p => p.X), y0 = a.Points.Min(p => p.Y); return new Rect(x0, y0, a.Points.Max(p => p.X) - x0, a.Points.Max(p => p.Y) - y0); }
        Rect CropR { get { var b = ((CropTool)ed._tool).Box; return new Rect(b.L * Pg.W, b.T * Pg.H, (b.R - b.L) * Pg.W, (b.B - b.T) * Pg.H); } }
        public override void Render(DrawingContext c)
        {
            var full = new Rect(Bounds.Size); c.FillRectangle(Brushes.White, full); if (_b != null) c.DrawImage(_b, full);
            using (c.PushClip(full)) using (c.PushTransform(Matrix.CreateScale(Z, Z)))
            {
                foreach (var a in ed._items) if (a.Page == _p) Draw(c, a); if (_new != null) Draw(c, _new);
                if (ed._mode == "crop" && _d != null) { var r = CropR; var dim = Ui.B("#66432F6E"); c.FillRectangle(dim, new Rect(0, 0, Pg.W, r.Y)); c.FillRectangle(dim, new Rect(0, r.Bottom, Pg.W, Math.Max(0, Pg.H - r.Bottom))); c.FillRectangle(dim, new Rect(0, r.Y, r.X, r.Height)); c.FillRectangle(dim, new Rect(r.Right, r.Y, Math.Max(0, Pg.W - r.Right), r.Height)); Frame(c, r, true); }
                else if (Sel != null) Frame(c, R(Sel).Inflate(3 / Z), Sel.Kind != AK.Text && Sel.Points.Count == 0);
            }
        }
        void Frame(DrawingContext c, Rect r, bool handles) { c.DrawRectangle(new Pen(Ui.B("#E8527C"), 1.8 / Z, handles ? null : DashStyle.Dash), r); if (handles) foreach (var p in Corners(r)) c.DrawEllipse(Brushes.White, new Pen(Ui.B("#E8527C"), 2 / Z), p, 5.5 / Z, 5.5 / Z); }
        static Point[] Corners(Rect r) => new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight };
        static readonly Dictionary<byte[], Bitmap> Cache = new();
        static void Draw(DrawingContext c, Annot a)
        {
            var b = Ui.B(a.Color); var pen = new Pen(b, a.Stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round); var r = new Rect(a.X, a.Y, Math.Max(0, a.W), Math.Max(0, a.H));
            switch (a.Kind)
            {
                case AK.Text: double y = a.Y; foreach (var l in a.Lines) { var t = Ft(a, l); c.DrawText(t, new Point(a.X, y + a.Size * Annot.Asc - t.Baseline)); y += a.Size * Annot.Gap; } break;
                case AK.Image: if (a.Image != null) { if (!Cache.TryGetValue(a.Image, out var bm)) Cache[a.Image] = bm = new Bitmap(new MemoryStream(a.Image)); c.DrawImage(bm, r); } break;
                case AK.Stamp: { double k = Math.Max(1, Math.Min(a.W, a.H) * 0.05), rad = Math.Min(a.W, a.H) * 0.13; c.DrawRectangle(null, new Pen(b, k), new RoundedRect(r.Deflate(k / 2), rad)); var q = a.Clone(); q.Bold = true; q.Size = a.H * 0.62; var t = Ft(q, a.Text); double f = Math.Min(1, (a.W - k * 5.2) / Math.Max(1, t.Width)); q.Size *= f; t = Ft(q, a.Text); c.DrawText(t, new Point(a.X + (a.W - t.Width) / 2, a.Y + a.H / 2 + q.Size * 0.36 - t.Baseline)); break; }
                case AK.Rect: c.DrawRectangle(pen, r); break; case AK.Ellipse: c.DrawEllipse(null, pen, r); break; case AK.Highlight: using (c.PushOpacity(0.38)) c.FillRectangle(b, r); break; case AK.Black: c.FillRectangle(Brushes.Black, r); break;
                case AK.White: c.DrawRectangle(Brushes.White, new Pen(Ui.B("#E8729A"), 0.8, DashStyle.Dash), r); break;
                case AK.Pen: for (int i = 1; i < a.Points.Count; i++) c.DrawLine(pen, P(a.Points[i - 1]), P(a.Points[i])); break;
                case AK.Line or AK.Arrow: if (a.Points.Count > 1) { var p = P(a.Points[0]); var q = P(a.Points[1]); c.DrawLine(pen, p, q); if (a.Kind == AK.Arrow) { double an = Math.Atan2(q.Y - p.Y, q.X - p.X), L = Math.Max(9, a.Stroke * 4.5); foreach (var s in new[] { -0.5, 0.5 }) c.DrawLine(pen, q, new Point(q.X - L * Math.Cos(an + s), q.Y - L * Math.Sin(an + s))); } } break;
            }
            static Point P((double X, double Y) p) => new(p.X, p.Y);
        }
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (_d == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; ed.Focus(); var p = e.GetPosition(this) / Z; _start = p; _drag = ""; _moved = false; e.Pointer.Capture(this); e.Handled = true;
            if (ed._mode == "crop") { var r = CropR; var cs = Corners(r); int k = Array.FindIndex(cs, q => Point.Distance(q, p) < 14 / Z); _orig = (r.X, r.Y, r.Width, r.Height); _drag = k >= 0 ? "c" + k : r.Contains(p) ? "move" : "crop"; return; }
            if (ed._kind is { } kind)
            {
                if (kind == AK.Text) { ed.Push(); var a = new Annot { Page = _p, Kind = AK.Text, Text = "", X = p.X, Y = p.Y - 10, Size = 16, Color = "#222222" }; AnnotEditor.Measure(a); ed._items.Add(a); ed.Mode(null); Sel = a; ed.Props(); ed.Done(); return; }
                _new = new Annot { Page = _p, Kind = kind, X = p.X, Y = p.Y, Color = ed._color }; if (kind is AK.Pen or AK.Line or AK.Arrow) _new.Points = new() { (p.X, p.Y) }; _drag = "new"; return;
            }
            if (Sel != null && Sel.Page == _p && Sel.Kind != AK.Text && Sel.Points.Count == 0) { int k = Array.FindIndex(Corners(R(Sel).Inflate(3 / Z)), q => Point.Distance(q, p) < Math.Min(12 / Z, 4 / Z + Math.Min(Sel.W, Sel.H) / 4)); if (k >= 0) { ed.Push(); _orig = (Sel.X, Sel.Y, Sel.W, Sel.H); _drag = "c" + k; return; } }
            var hit = ed._items.LastOrDefault(a => a.Page == _p && R(a).Inflate(5 / Z).Contains(p)); bool ch = hit != Sel; Sel = hit; if (ch) ed.Props(); if (hit != null) { ed.Push(); _orig = (hit.X, hit.Y, hit.W, hit.H); _op = hit.Points.ToList(); _drag = "move"; } InvalidateVisual();
        }
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (_drag == "") return; var p = e.GetPosition(this) / Z; double dx = p.X - _start.X, dy = p.Y - _start.Y; if (Math.Abs(dx) + Math.Abs(dy) > 1.5) _moved = true;
            if (ed._mode == "crop") { Rect r; if (_drag == "crop") r = Rc(_start, p); else if (_drag == "move") r = new Rect(Math.Clamp(_orig.X + dx, 0, Pg.W - _orig.W), Math.Clamp(_orig.Y + dy, 0, Pg.H - _orig.H), _orig.W, _orig.H); else r = Resize(_drag[1] - '0', dx, dy); r = r.Intersect(new Rect(0, 0, Pg.W, Pg.H)); if (r.Width > 15 && r.Height > 15) ((CropTool)ed._tool).Box = (r.X / Pg.W, r.Y / Pg.H, r.Right / Pg.W, r.Bottom / Pg.H); InvalidateVisual(); return; }
            if (_drag == "new" && _new != null) { if (_new.Kind == AK.Pen) { var l = _new.Points[^1]; if (Math.Abs(l.X - p.X) + Math.Abs(l.Y - p.Y) > 1) _new.Points.Add((p.X, p.Y)); } else if (_new.Kind is AK.Line or AK.Arrow) _new.Points = new() { (_start.X, _start.Y), (p.X, p.Y) }; else { var r = Rc(_start, p); (_new.X, _new.Y, _new.W, _new.H) = (r.X, r.Y, r.Width, r.Height); } InvalidateVisual(); return; }
            if (Sel == null) return; if (_drag == "move") { Sel.X = _orig.X + dx; Sel.Y = _orig.Y + dy; if (_op.Count > 0) Sel.Points = _op.Select(q => (q.X + dx, q.Y + dy)).ToList(); }
            else { var r = Resize(_drag[1] - '0', dx, dy); if (Sel.Kind is AK.Image or AK.Stamp) { double k = Math.Max(r.Width / _orig.W, 0.05); double w = _orig.W * k, h = _orig.H * k; int c = _drag[1] - '0'; r = new Rect(c is 0 or 2 ? _orig.X + _orig.W - w : _orig.X, c < 2 ? _orig.Y + _orig.H - h : _orig.Y, w, h); } if (r.Width > 6 && r.Height > 6) (Sel.X, Sel.Y, Sel.W, Sel.H) = (r.X, r.Y, r.Width, r.Height); }
            InvalidateVisual();
        }
        Rect Resize(int c, double dx, double dy) { double x0 = _orig.X, y0 = _orig.Y, x1 = x0 + _orig.W, y1 = y0 + _orig.H; if (c is 0 or 2) x0 += dx; else x1 += dx; if (c < 2) y0 += dy; else y1 += dy; return Rc(new(x0, y0), new(x1, y1)); }
        static Rect Rc(Point a, Point b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            var d = _drag; _drag = ""; if (d == "") return; if (ed._mode == "crop") { if (_moved) ((CropTool)ed._tool).SetBox(((CropTool)ed._tool).Box); return; }
            if (d == "new" && _new != null) { var a = _new; _new = null; bool big = a.Points.Count > 1 || a.W > 3 && a.H > 3; if (big) { ed.Push(); ed._items.Add(a); ed.Done(); } InvalidateVisual(); return; }
            if (_moved) ed.Done(); else if (ed._undo.Count > 0) ed._undo.Pop();
        }
    }
}
