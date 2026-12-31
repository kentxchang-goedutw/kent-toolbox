using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>把工具的設定項目變成畫面。</summary>
public class OptionPanel : StackPanel
{
    readonly List<(Opt O, Control C)> _rows = new(); readonly Action _changed;
    public OptionPanel(Tool t, Action changed)
    {
        _changed = changed; Spacing = 14;
        var list = t.Opts.ToList(); if (t.PickPages) list.Add(t.Pick);
        foreach (var o in list) { var c = Make(o); _rows.Add((o, c)); Children.Add(c); o.Changed += o.View ? Refresh : On; }
        Refresh();
    }
    /// <summary>不再使用時解除連結，避免舊畫面繼續觸發預覽。</summary>
    public void Detach() { foreach (var (o, _) in _rows) { o.Changed -= On; o.Changed -= Refresh; } }
    void On() { Refresh(); _changed(); }
    void Refresh() { foreach (var (o, c) in _rows) c.IsVisible = o.When?.Invoke() ?? true; }

    static Control Labeled(Opt o, Control c)
    {
        var s = new StackPanel(); var l = Ui.T(o.Label, "label"); s.Children.Add(l); s.Children.Add(c); Avalonia.Automation.AutomationProperties.SetName(c, o.Label);
        if (o.Hint != null) { var h = Ui.T(o.Hint, "sub", 12.5); h.Margin = new Thickness(2, 5, 0, 0); s.Children.Add(h); } return s;
    }

    Control Make(Opt o)
    {
        switch (o)
        {
            case Note n: return new Border { Background = Ui.B("#FFF8E3"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9), Child = Ui.T(n.Label, "", 13) };
            case Check k:
                {
                    var c = new CheckBox { IsChecked = k.V, Content = Ui.T(k.Label) }; c.IsCheckedChanged += (_, _) => k.V = c.IsChecked == true; k.Changed += () => c.IsChecked = k.V;
                    if (k.Hint == null) return c; var h = Ui.T(k.Hint, "sub", 12.5); h.Margin = new Thickness(28, 0, 0, 0); return Ui.Col(2, c, h);
                }
            case Choice ch when ch.Segments:
                {
                    var w = new WrapPanel(); var bs = new List<ToggleButton>();
                    foreach (var i in ch.Items) { var b = new ToggleButton { Content = i == "" ? "（不選）" : i, IsChecked = ch.V == i }; b.Classes.Add("seg"); b.Click += (_, _) => { ch.V = i; Sync(); }; bs.Add(b); w.Children.Add(b); }
                    void Sync() { for (int i = 0; i < bs.Count; i++) bs[i].IsChecked = ch.Items[i] == ch.V; } ch.Changed += Sync; return Labeled(o, w);
                }
            case Choice ch:
                { var c = new ComboBox { ItemsSource = ch.Items, SelectedItem = ch.V }; c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) ch.V = s; }; ch.Changed += () => c.SelectedItem = ch.V; return Labeled(o, c); }
            case Num n: return Labeled(o, Number(n));
            case ColorOpt c: return Labeled(o, Colors(c.V, v => c.V = v, c.All));
            case Pos p:
                {
                    var g = new UniformGrid { Columns = 3, Width = 114, Height = 114, HorizontalAlignment = HorizontalAlignment.Left }; string[] nm = { "左上", "上方", "右上", "左邊", "正中央", "右邊", "左下", "下方", "右下" };
                    for (int i = 0; i < 9; i++) { int k = i; var b = new ToggleButton { IsChecked = p.V == i, Margin = new Thickness(2), Padding = new Thickness(0), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch }; ToolTip.SetTip(b, nm[i]); Avalonia.Automation.AutomationProperties.SetName(b, nm[i]); b.Click += (_, _) => { p.V = k; for (int j = 0; j < 9; j++) ((ToggleButton)g.Children[j]).IsChecked = j == k; }; g.Children.Add(b); }
                    return Labeled(o, g);
                }
            case DateOpt d:
                {
                    var c = new CalendarDatePicker { SelectedDate = d.V, SelectedDateFormat = CalendarDatePickerFormat.Custom, CustomDateFormatString = "yyyy/M/d", HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 36 };
                    c.SelectedDateChanged += (_, _) => { if (c.SelectedDate is { } v) d.V = v; }; d.Changed += () => c.SelectedDate = d.V; return Labeled(o, c);
                }
            case FileOpt f:
                {
                    var name = Ui.T(f.V == null ? "還沒有選擇" : Path.GetFileName(f.V), "sub");
                    name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.MaxWidth = 230; var x = Ui.Btn("close", null, () => f.V = null, "flat", "不使用"); x.Padding = new Thickness(4); void Sync() { name.Text = f.V == null ? "還沒有選擇" : Path.GetFileName(f.V); x.IsVisible = f.V != null; } f.Changed += Sync; Sync();
                    var b = Ui.Btn(f.Kind == "聲音" ? "music-box" : f.Kind == "字幕" ? "subtitles" : "image-plus", "選擇" + (f.Kind == "字幕" ? "字幕檔" : f.Kind == "聲音" ? "聲音檔" : "圖片"), async () => { var r = await Files.Pick(this, false, f.Kind == "聲音" ? In.Audio : In.Images, f.Kind == "字幕"); if (r.Count > 0) f.V = r[0]; }); return Labeled(o, Ui.Col(6, b, Ui.Row(4, name, x)));
                }
            case Text t:
                {
                    var b = new TextBox { Text = t.V, Watermark = t.Placeholder, AcceptsReturn = t.Lines > 1, AcceptsTab = t.Lines > 5, TextWrapping = t.Lines > 5 ? TextWrapping.NoWrap : TextWrapping.Wrap, PasswordChar = t.Password ? '●' : '\0' };
                    if (t.Lines > 1) { b.MinHeight = t.Lines * 21 + 20; b.MaxHeight = Math.Max(160, t.Lines * 24 + 30); }
                    b.TextChanged += (_, _) => t.V = b.Text ?? ""; t.Changed += () => { if ((b.Text ?? "") != t.V) b.Text = t.V; };
                    if (t.Presets == null) return Labeled(o, b);
                    var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; foreach (var (n, v) in t.Presets) { var p = new Button { Content = n, FontSize = 12.5, Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 5, 5) }; p.Click += (_, _) => { if (t.Append) t.V += v; else if (v.Contains('{') && t.V != "" && !t.V.Contains(v) && b.IsFocused) t.V += v; else t.V = v; }; w.Children.Add(p); }
                    return Labeled(o, Ui.Col(0, b, w));
                }
        }
        return new Panel();
    }

    /// <summary>減、數字、加，再附一條滑桿。</summary>
    internal static Control Number(Num n)
    {
        string F() => n.V.ToString(n.Step < 1 ? "0.##" : "0"); var box = new TextBox { Text = F(), Width = 66, TextAlignment = TextAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        void Commit() { if (double.TryParse((box.Text ?? "").Normalize(System.Text.NormalizationForm.FormKC), out var d)) n.V = d; box.Text = F(); }
        box.LostFocus += (_, _) => Commit(); box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        double Snap(double d) => Math.Round(d / n.Step) * n.Step;
        var minus = Ui.Btn("minus", null, () => n.V = Snap(n.V - n.Step), "", "減少"); var plus = Ui.Btn("plus", null, () => n.V = Snap(n.V + n.Step), "", "增加"); n.Changed += () => { if (!box.IsFocused || !double.TryParse(box.Text, out var d) || d != n.V) box.Text = F(); };
        var row = Ui.Row(6, minus, box, plus); if (n.Unit != "") row.Children.Add(Ui.T(n.Unit, "sub"));
        if (n.Max - n.Min > 12 && n.Max <= 200) { var s = new Slider { Minimum = n.Min, Maximum = n.Max, Value = n.V, SmallChange = n.Step, LargeChange = n.Step * 5, Margin = new Thickness(0, -6, 0, -12) }; bool busy = false; s.ValueChanged += (_, e) => { if (busy) return; busy = true; n.V = Snap(e.NewValue); busy = false; }; n.Changed += () => { if (busy) return; busy = true; s.Value = n.V; busy = false; }; return Ui.Col(0, row, s); }
        return row;
    }

    public static Control Colors(string cur, Action<string> set, string[]? list = null)
    {
        var w = new WrapPanel(); foreach (var h in list ?? ColorOpt.Palette)
        {
            var b = new ToggleButton { Width = 30, Height = 30, Padding = new Thickness(0), CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 6, 4), IsChecked = h == cur, Content = new Border { Background = Ui.B(h), Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderBrush = Ui.B("#A9AEC0"), BorderThickness = new Thickness(h == "#FFFFFF" ? 1 : 0) }, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(b, h); b.Click += (_, _) => { set(h); foreach (ToggleButton x in w.Children) x.IsChecked = x == b; }; w.Children.Add(b);
        }
        return w;
    }
}

public static class Files
{
    static string[] VideoExts => ToolBox.Core.Ff.VideoExts;
    public static async Task<List<string>> Pick(Visual v, bool multi, In kind, bool subs = false)
    {
        FilePickerFileType T(string n, params string[] e) => new(n) { Patterns = e.Select(x => "*" + x).ToArray() }; var video = T("影片", VideoExts); var visual = T("圖片和影片", ToolBox.Core.Img.Exts.Concat(VideoExts).ToArray()); var audio = T("聲音", ToolBox.Core.Ff.AudioExts); var media = T("聲音和影片", ToolBox.Core.Ff.AudioExts.Concat(VideoExts).ToArray()); var sub = T("字幕檔和文字檔", ".srt", ".txt", ".vtt", ".ass", ".ssa");
        var pdf = new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" }, AppleUniformTypeIdentifiers = new[] { "com.adobe.pdf" } };
        var img = new FilePickerFileType("圖片") { Patterns = ToolBox.Core.Img.Exts.Select(e => "*" + e).ToArray(), AppleUniformTypeIdentifiers = new[] { "public.image" } };
        var both = new FilePickerFileType("PDF 和圖片") { Patterns = pdf.Patterns!.Concat(img.Patterns!).ToArray(), AppleUniformTypeIdentifiers = new[] { "com.adobe.pdf", "public.image" } };
        var txt = new FilePickerFileType("文字檔") { Patterns = new[] { "*.txt", "*.md", "*.markdown", "*.html", "*.htm" }, AppleUniformTypeIdentifiers = new[] { "public.text", "public.html" } };
        var r = await TopLevel.GetTopLevel(v)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = multi, Title = "選擇檔案", FileTypeFilter = subs ? new[] { sub } : kind switch { In.Pages => new[] { new FilePickerFileType("講義和聲音") { Patterns = both.Patterns!.Concat(LessonTool.AudioExts.Select(e => "*" + e)).Append("*.zip").ToArray() } }, In.Sound when multi => new[] { new FilePickerFileType("聲音檔和 ZIP") { Patterns = LessonTool.AudioExts.Select(e => "*" + e).Append("*.zip").ToArray() } }, In.Video => new[] { video }, In.Visual => new[] { visual }, In.Audio or In.Sound => new[] { media, audio, video }, In.Images => new[] { img }, In.TextFile => new[] { txt }, _ => new[] { both, pdf, img } } });
        return r.Select(f => f.TryGetLocalPath()).Where(p => p != null).Select(p => p!).ToList();
    }
}
