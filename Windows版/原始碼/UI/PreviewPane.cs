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

/// <summary>一頁 PDF。捲到看得到時才畫，離開畫面就釋放，幾百頁也不會吃光記憶體。</summary>
public class PageView : Control
{
    readonly PdfView? _doc; readonly int _page; readonly double _pw, _ph; double _w; WriteableBitmap? _bmp; int _gen; bool _visible; int _rot;
    public string? Label;
    public PageView(PdfView? doc, int page, double width, double pw = 595, double ph = 842)
    {
        _doc = doc; _page = page; _w = width; (_pw, _ph) = doc != null ? doc.Size(page) : ((float)pw, (float)ph); EffectiveViewportChanged += OnViewport;
    }
    public double PageWidth { get => _w; set { if (Math.Abs(_w - value) < 0.5) return; _w = value; InvalidateMeasure(); Request(); } }
    public int Rotation { get => _rot; set { _rot = ((value % 360) + 360) % 360; InvalidateMeasure(); InvalidateVisual(); } }
    bool Swap => _rot is 90 or 270;
    Size Box => Swap ? new(_w * Math.Min(1, _ph / _pw), _w * Math.Min(1, _ph / _pw) * _pw / _ph) : new(_w, _w * _ph / _pw);
    double H => Box.Height;
    protected override Size MeasureOverride(Size a) => new(Box.Width, H + (Label != null ? 24 : 0));
    void OnViewport(object? s, EffectiveViewportChangedEventArgs e)
    {
        var v = e.EffectiveViewport.Inflate(300); bool now = v.Width > 0 && v.Height > 0 && v.Intersects(new Rect(Bounds.Size)); if (now == _visible) return; _visible = now;
        if (now) Request(); else { _gen++; _bmp?.Dispose(); _bmp = null; }
    }
    void Request()
    {
        if (!_visible || _doc == null) { InvalidateVisual(); return; }
        int g = ++_gen; double s = VisualRoot?.RenderScaling ?? 1, bw = Swap ? Box.Height : Box.Width; int w = Math.Clamp((int)(bw * s), 1, 5000), h = Math.Clamp((int)(bw * _ph / _pw * s), 1, 7000);
        Task.Run(() =>
        {
            if (g != _gen) return; var b = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            try { using var f = b.Lock(); _doc.RenderTo(_page, f.Address, w, h, f.RowBytes); } catch { return; }
            Dispatcher.UIThread.Post(() => { if (g != _gen) { b.Dispose(); return; } _bmp?.Dispose(); _bmp = b; InvalidateVisual(); });
        });
    }
    public override void Render(DrawingContext c)
    {
        var box = new Rect(Box); c.DrawRectangle(Ui.B("#1F2B59FF"), null, new RoundedRect(box.Translate(new Vector(0, 3)).Inflate(1), 4)); c.DrawRectangle(Brushes.White, null, new RoundedRect(box, 2));
        if (_bmp != null)
        {
            if (_rot == 0) c.DrawImage(_bmp, box);
            else { double bw = Swap ? box.Height : box.Width, bh = Swap ? box.Width : box.Height; using (c.PushTransform(Matrix.CreateTranslation(-bw / 2, -bh / 2) * Matrix.CreateRotation(_rot * Math.PI / 180) * Matrix.CreateTranslation(box.Width / 2, box.Height / 2))) c.DrawImage(_bmp, new Rect(0, 0, bw, bh)); }
        }
        if (Label != null) { var t = new FormattedText(Label, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font(Fonts.Round)), 12.5, Ui.Sub); c.DrawText(t, new Point((box.Width - t.Width) / 2, H + 7)); }
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _gen++; _visible = false; _bmp?.Dispose(); _bmp = null; }
}

/// <summary>結果預覽：PDF、圖片、文字、表格都能看。</summary>
public class PreviewPane : DockPanel
{
    readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }; readonly ListBox _list = new() { Background = Brushes.Transparent, Width = 190, Margin = new Thickness(0, 0, 10, 0) }; readonly TextBlock _info = Ui.T("", "sub"); readonly StackPanel _zoom;
    readonly List<PageView> _pages = new(); readonly List<(Image I, double R)> _imgs = new(); PdfView? _doc; double _z = 1, _fit = 300; List<string> _files = new(); string? _pw; bool _busy;
    public PreviewPane()
    {
        _zoom = Ui.Row(4, Ui.Btn("minus", null, () => Zoom(1 / 1.25), "", "縮小"), Ui.Btn("fit-to-page-outline", null, () => { _z = 1; Fit(); }, "", "顯示整頁"), Ui.Btn("plus", null, () => Zoom(1.25), "", "放大"));
        var bar = new DockPanel { Margin = new Thickness(2, 0, 2, 8) }; DockPanel.SetDock(_zoom, Dock.Right); bar.Children.Add(_zoom); bar.Children.Add(_info); DockPanel.SetDock(bar, Dock.Top); Children.Add(bar);
        DockPanel.SetDock(_list, Dock.Left); Children.Add(_list); Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), Child = _scroll, ClipToBounds = true });
        _list.SelectionChanged += (_, _) => { if (!_busy && _list.SelectedIndex >= 0) Open(_list.SelectedIndex); }; _scroll.SizeChanged += (_, _) => Fit();
        _scroll.AddHandler(PointerWheelChangedEvent, (_, e) => { if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0) { Zoom(e.Delta.Y > 0 ? 1.12 : 1 / 1.12); e.Handled = true; } }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }
    void Zoom(double k) { _z = Math.Clamp(_z * k, 0.25, 8); Fit(); }
    double W(double ratio) => Math.Max(60, Math.Min(_fit * ratio, Math.Max(80, _scroll.Bounds.Width - 48)) * _z);
    void Fit()
    {
        if (_scroll.Bounds.Height < 50) return; _fit = _scroll.Bounds.Height - 74; foreach (var p in _pages) { var s = _doc!.Size(_pages.IndexOf(p)); p.PageWidth = W(s.W / s.H); }
        foreach (var (i, r) in _imgs) i.Width = W(r);
        // 每列排到放得下為止；放大到比畫面寬時才左右捲動
        if (_scroll.Content is WrapPanel wp) wp.Width = Math.Max(Math.Max(80, _scroll.Bounds.Width - 24), _pages.Select(p => p.PageWidth).Concat(_imgs.Select(x => x.I.Width)).DefaultIfEmpty(0).Max() + 20);
    }
    MediaView? _media; public void Clear() { _media?.Unload(); _media = null;  _pages.Clear(); _imgs.Clear(); _scroll.Content = null; _doc?.Dispose(); _doc = null; _files.Clear(); _info.Text = ""; }
    public void Show(IReadOnlyList<string> files, string? password = null)
    {
        int keep = Math.Clamp(_list.SelectedIndex, 0, Math.Max(0, files.Count - 1)); _files = files.ToList(); _pw = password; _busy = true;
        _list.ItemsSource = files.Select(f => { var s = Ui.Col(1, Ui.T(Path.GetFileName(f), "", 13), Ui.T(Units(f), "sub", 12)); return (object)s; }).ToList(); _list.IsVisible = files.Count > 1; _list.SelectedIndex = keep; _busy = false; Open(keep);
    }
    static string Units(string f) => Tools.Units.Size(new FileInfo(f).Length);
    void Open(int i)
    {
        var off = _scroll.Offset; var old = _doc; _doc = null; _pages.Clear(); _imgs.Clear(); if (i >= _files.Count) return; var f = _files[i]; var ext = Path.GetExtension(f).ToLowerInvariant(); var name = Path.GetFileName(f); _zoom.IsVisible = true; _media?.Unload(); _media = null; _scroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto; _scroll.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        try
        {
            if (Ff.IsMedia(f) || ext == ".gif")
            {
                _zoom.IsVisible = false; _scroll.VerticalScrollBarVisibility = _scroll.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled; var m = Ff.Probe(f); _media = new MediaView(true) { Margin = new Thickness(16, 14), Loop = ext == ".gif" }; _scroll.Content = _media; _media.Load(m); _info.Text = $"{name}　{m.Describe()}・{Units(f)}"; if (ext == ".gif") _media.Play();
            }
            else if (ext == ".html") { _zoom.IsVisible = false; var go = Ui.Btn("play", "用瀏覽器試播", () => Platform.Open(f), "primary"); go.HorizontalAlignment = HorizontalAlignment.Center; var t = Ui.T("網頁有聲書做好了。輸出後把這個檔案傳給學生，用瀏覽器打開就能播放和翻頁。", "", 15); t.TextAlignment = TextAlignment.Center; var c = Ui.Col(16, t, go); c.Margin = new Thickness(30, 80); _scroll.Content = c; _info.Text = $"{name}　{Units(f)}"; }
            else if (ext == ".docx") { _zoom.IsVisible = false; _scroll.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled; _scroll.Content = new SelectableTextBlock { Text = Docx.Text(f), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(26), FontSize = 15, LineHeight = 26 }; _info.Text = $"{name}　{Units(f)}"; }
            else if (ext == ".pdf")
            {
                _doc = new PdfView(File.ReadAllBytes(f), _pw); var w = new WrapPanel { ItemsAlignment = WrapPanelItemsAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(2, 10) };
                for (int p = 0; p < _doc.PageCount; p++) { var v = new PageView(_doc, p, 100) { Label = $"{p + 1}", Margin = new Thickness(9, 8) }; _pages.Add(v); w.Children.Add(v); } _scroll.Content = w; _info.Text = $"{name}　{_doc.PageCount} 頁・{Units(f)}";
            }
            else if (Img.IsImage(f))
            {
                var im = Img.Load(f); var w = new WrapPanel { ItemsAlignment = WrapPanelItemsAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(2, 10) }; string size = $"{im[0].Width} × {im[0].Height}";
                foreach (var b in im) { using var s = Img.Fit(b, 6000); var img = new Image { Source = new Bitmap(new MemoryStream(Img.Encode(s, ".jpg", 90))), Margin = new Thickness(9), Stretch = Stretch.Uniform }; double r = (double)b.Width / b.Height; if (r < 0.35) r = 0.7; _imgs.Add((img, r)); w.Children.Add(img); b.Dispose(); } _scroll.Content = w; _info.Text = $"{name}　{size}・{Units(f)}";
            }
            else if (ext is ".xlsx" or ".csv") { _zoom.IsVisible = false; _scroll.Content = Table(Xlsx.Read(f)); _info.Text = $"{name}　{Units(f)}"; }
            else { _zoom.IsVisible = false; var t = File.ReadAllText(f); _scroll.Content = new SelectableTextBlock { Text = t.Length > 200_000 ? t[..200_000] + "\n…" : t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(22), FontSize = 14.5, LineHeight = 24 }; _info.Text = $"{name}　{t.Length:N0} 字"; }
        }
        catch (Exception e) { _scroll.Content = Ui.T("無法預覽：" + e.Message); }
        old?.Dispose(); Fit(); Dispatcher.UIThread.Post(() => _scroll.Offset = off, DispatcherPriority.Loaded);
    }
    static Control Table(List<string[]> rows)
    {
        int n = rows.Count == 0 ? 0 : rows.Max(r => r.Length); var g = new Grid { Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; for (int c = 0; c < n; c++) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (int r = 0; r < Math.Min(rows.Count, 200); r++) { g.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); for (int c = 0; c < n; c++) { var b = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0.5), Background = Brushes.White, Padding = new Thickness(10, 6), Child = new TextBlock { Text = c < rows[r].Length ? rows[r][c] : "" } }; Grid.SetRow(b, r); Grid.SetColumn(b, c); g.Children.Add(b); } }
        return g;
    }
}
