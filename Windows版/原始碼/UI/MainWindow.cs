using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

public class MainWindow : Window
{
    readonly ContentControl _body = new(); readonly List<(Button B, string Key, IBrush On)> _nav = new(); public ToolPage? Page; readonly TextBox _search = new() { Watermark = "找工具，例如：字幕、壓縮、簽名", Width = 270 }; readonly StackPanel _cards = new() { Spacing = 26 }, _mine = new() { Spacing = 14 }; readonly ScrollViewer _list; readonly DockPanel _home; string _tab = "all"; Cat? _cat; List<string> _pending = new(); readonly Border _hint; ClockPage? _clock; WorkBar? Work => Page?.Work ?? _clock?.Work; readonly StackPanel _recent = new() { Spacing = 8, IsVisible = false };
    public MainWindow()
    {
        Title = "剛好全能工具箱"; Width = 1280; Height = 840; MinWidth = 1040; MinHeight = 660; WindowStartupLocation = WindowStartupLocation.CenterScreen; Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ToolBox/assets/icon.png")));
        Background = Brushes.White; string ver = typeof(MainWindow).Assembly.GetName().Version!.ToString(3);
        var logo = Ui.Row(12, new Image { Source = new Avalonia.Media.Imaging.Bitmap(AssetLoader.Open(new Uri("avares://ToolBox/assets/icon.png"))), Width = 54, Height = 54 }, Ui.Col(0, Ui.T("剛好全能工具箱", "", 24), Ui.T("今天要做什麼呢？", "sub", 14)));
        var pals = Ui.Row(-4); foreach (var (c, z, r) in new[] { (Cat.影片, 44, -10), (Cat.轉換, 54, 8), (Cat.整理, 46, -6), (Cat.小幫手, 52, 10), (Cat.圖片, 44, -8) }) pals.Children.Add(new Sticker { Width = z, Height = z, Face = true, Cat = c, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = new RotateTransform(r) }); pals.HorizontalAlignment = HorizontalAlignment.Center; pals.VerticalAlignment = VerticalAlignment.Center;
        _search.VerticalAlignment = VerticalAlignment.Center; _search.CornerRadius = new CornerRadius(20); _search.Padding = new Thickness(16, 9); var ow = Ui.Btn("folder-open", "開啟工作檔", async () => await PickWork()); ToolTip.SetTip(ow, "繼續修改之前存的工作檔（Ctrl+O）"); var help = Ui.Btn("help-circle", "使用說明", () => Dialogs.Help(this)); foreach (var b in new[] { ow, help }) { b.Padding = new Thickness(14, 10); b.CornerRadius = new CornerRadius(20); }
        var acts = Ui.Row(9, _search, ow, help); acts.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(pals, 1); Grid.SetColumn(acts, 2); var top = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new Thickness(32, 18, 32, 12), Children = { logo, pals, acts } }; SizeChanged += (_, e) => pals.IsVisible = e.NewSize.Width >= 1180;
        UniformGrid left = new() { Rows = 1 }, right = new() { Rows = 1 }; var tag = Ui.PdfTag("PDF 工具", 12.5); tag.VerticalAlignment = VerticalAlignment.Top; tag.Margin = new Thickness(16, 0, 0, 0); left.Margin = new Thickness(0, 16, 4, 5); right.Margin = new Thickness(2, 3);
        var pdf = new Panel { Children = { new Border { Background = Ui.B("#FFF6F5"), BorderBrush = Ui.B("#F2B5AF"), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(24), Margin = new Thickness(0, 9, 0, 0), Padding = new Thickness(0, 3, 0, 0), Child = right }, tag } }; Grid.SetColumn(pdf, 1); var strip = new Grid { ColumnDefinitions = new("7*,5*"), Margin = new Thickness(27, 0, 27, 10), Children = { left, pdf } }; void N(string key, string ic, string text, Cat? c, Cat shape, string? tint, string light)
        {
            var l = Ui.T(text, "", 13.5); l.HorizontalAlignment = HorizontalAlignment.Center; l.TextWrapping = TextWrapping.NoWrap; var box = Ui.Col(5, new Sticker { Width = 42, Height = 42, IconName = ic, Cat = shape, Tint = tint, HorizontalAlignment = HorizontalAlignment.Center }, l); box.Margin = new Thickness(0, 9, 0, 8);
            var b = new Button { Content = box, Margin = new Thickness(3, 0), Tag = Brushes.Transparent }; b.Classes.Add("tab"); Avalonia.Automation.AutomationProperties.SetName(b, text); b.Click += (_, _) => Home(c, key); _nav.Add((b, key, Ui.B(light))); (c is { } k && Ui.IsPdf(k) ? right : left).Children.Add(b);
        }
        N("all", "view-grid", "全部", null, Cat.檢查, "#2B2A45", "#E9ECF7"); N("recent", "history", "最近使用", null, Cat.聲音, "#FA7A0A", "#FFEDD9"); N("fav", "heart", "我的最愛", null, Cat.圖片, "#F0356B", "#FFE1EA"); foreach (var (c, ic, text) in new[] { (Cat.影片, "video", "影片"), (Cat.聲音, "music-box", "聲音"), (Cat.圖片, "image-multiple", "圖片"), (Cat.小幫手, "qrcode", "課堂小幫手"), (Cat.教學, "school", "教學"), (Cat.行政, "briefcase", "行政"), (Cat.整理, "sort-variant", "頁面整理"), (Cat.轉換, "swap-horizontal", "格式轉換"), (Cat.檢查, "shield-check", "保護檢查") }) N(c.ToString(), ic, text, c, c, null, Ui.Col(c).Light);
        _hint = new Border { Background = Ui.B("#FFE27A"), CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 10), Margin = new Thickness(32, 0, 32, 10), IsVisible = false };
        _list = new ScrollViewer { Content = new StackPanel { Spacing = 20, Margin = new Thickness(32, 8, 32, 24), Children = { _mine, _recent, _cards } } }; _search.TextChanged += (_, _) => Cards();
        var by = Ui.Btn(null, "Made by 阿剛老師", () => Platform.Open("https://kentxchang.blogspot.tw"), "flat"); by.Padding = new Thickness(8, 3); by.FontSize = 13; DockPanel.SetDock(by, Dock.Right); var foot = new DockPanel { Margin = new Thickness(32, 4, 24, 6), Children = { by, Ui.T($"檔案只在這台電腦處理　版本 {ver}", "sub", 12.5) } };
        _home = new DockPanel(); foreach (var (c, d) in new (Control, Dock)[] { (top, Dock.Top), (strip, Dock.Top), (_hint, Dock.Top), (foot, Dock.Bottom) }) { DockPanel.SetDock(c, d); _home.Children.Add(c); } _home.Children.Add(_list);
        _body.HorizontalContentAlignment = HorizontalAlignment.Stretch; _body.VerticalContentAlignment = VerticalAlignment.Stretch; Content = _body;
        DragDrop.SetAllowDrop(this, true); AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None); AddHandler(DragDrop.DropEvent, async (_, e) => { var f = e.Data.GetFiles()?.Select(x => x.TryGetLocalPath()).Where(x => x != null).SelectMany(x => Directory.Exists(x) ? Directory.GetFiles(x!).OrderBy(y => y, StringComparer.CurrentCulture).Where(y => y.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || y.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || Img.IsImage(y) || Ff.IsMedia(y)) : new[] { x! }).ToList(); if (f is { Count: > 0 }) await Dropped(f); });
        AddHandler(KeyDownEvent, async (_, e) => { if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || (e.KeyModifiers & KeyModifiers.Alt) != 0) return; if (e.Key == Key.S && Work != null) { e.Handled = true; await Work.Save((e.KeyModifiers & KeyModifiers.Shift) != 0); } else if (e.Key == Key.O) { e.Handled = true; await PickWork(); } });
        Closing += async (_, e) => { if (!_force && (Page is { Busy: true } || _body.Content is DownloadPage { Busy: true } || Work is { Dirty: true })) { e.Cancel = true; if (await Leave()) { _force = true; Close(); } return; } Page?.Close(); Ff.KillAll(); }; Opened += (_, _) => FitScreen(); Home(null);
    }
    /// <summary>筆電螢幕較矮或有放大比例時，縮小視窗，讓標題列和輸出按鈕都看得到。</summary>
    void FitScreen()
    {
        var sc = Screens.ScreenFromWindow(this) ?? Screens.Primary; if (sc == null) return; double k = sc.Scaling, aw = sc.WorkingArea.Width / k, ah = sc.WorkingArea.Height / k; var frame = FrameSize ?? ClientSize; double fw = Math.Max(0, frame.Width - ClientSize.Width), fh = Math.Max(OperatingSystem.IsLinux() ? 0 : 32, frame.Height - ClientSize.Height);
        double w = Math.Min(Width, aw - fw - 16), h = Math.Min(Height, ah - fh - 16); MinWidth = Math.Min(MinWidth, w); MinHeight = Math.Min(MinHeight, h); Width = w; Height = h;
        Position = new PixelPoint(sc.WorkingArea.X + (int)(Math.Max(0, aw - w - fw) / 2 * k), sc.WorkingArea.Y + (int)(Math.Max(0, ah - h - fh) / 2 * k));
    }
    /// <summary>還在輸出、辨識或錄音時，離開前先問。</summary>
    async Task<bool> Leave() { if (_asking) return false; _asking = true; try { return ((Page is not { Busy: true } && _body.Content is not DownloadPage { Busy: true }) || await Dialogs.Ask(this, "還沒有完成", "這個工具還在處理，離開就會停止，結果不會保留。", "停止並離開")) && (Work == null || await Work.Leave()); } finally { _asking = false; } }
    bool _asking;
    bool _force;
    public async Task Dropped(List<string> f) { if (f.FirstOrDefault(WorkFile.Is) is { } wf) { await OpenWork(wf); return; } if (Page != null) { if (Page.Tool.Input != In.None) await Page.Add(f); return; } _pending = f; Hint(); }
    void Hint()
    {
        _hint.IsVisible = _pending.Count > 0; if (_pending.Count == 0) return; var d = new DockPanel(); var x = Ui.Btn("close", "取消", () => { _pending.Clear(); Hint(); Cards(); }); DockPanel.SetDock(x, Dock.Right); d.Children.Add(x); d.Children.Add(Ui.T($"已放入「{Path.GetFileName(_pending[0])}」{(_pending.Count > 1 ? $"等 {_pending.Count} 個檔案" : "")}，請選擇要用的工具。")); _hint.Child = d; Cards();
    }
    public void Home(Cat? c, string? tab = null) { Page?.Close(); Page = null; _clock = null; _cat = c; _tab = tab ?? c?.ToString() ?? "all"; _search.Text = ""; foreach (var (b, k, on) in _nav) b.Tag = k == _tab ? on : Brushes.Transparent; Cards(); _list.Offset = default; _body.Content = _home; }
    void Cards()
    {
        _cards.Children.Clear(); var q = (_search.Text ?? "").Trim(); bool pend = _pending.Count > 0, front = q == "" && _tab == "all" && !pend; MineBox(front); Recents(q == "" && !pend && _tab is "all" or "recent"); bool any = false, img = pend && _pending.All(Img.IsImage), vid = pend && _pending.All(Ff.IsVideo), med = pend && _pending.All(Ff.IsMedia);
        if (q == "" && _tab is "fav" or "recent")
        {
            bool fav = _tab == "fav"; var l = (fav ? Mine.Favs : Mine.Recent).Where(t => !pend || Fits(t)).ToList(); var (light, dark) = fav ? ("#FFE1EA", "#B01F4C") : ("#FFEDD9", "#A04900"); _cards.Children.Add(Section(fav ? "我的最愛" : "最近使用", fav ? "按工具右上角的愛心就能加入或移除，按右鍵可以調整順序" : "最近開過的 5 個工具", light, dark, l, fav));
            if (l.Count == 0) _cards.Children.Add(new Border { Background = Ui.B(light), CornerRadius = new CornerRadius(22), Padding = new Thickness(24, 34), Child = Ui.Col(12, new Sticker { Width = 84, Height = 84, Face = true, Cat = fav ? Cat.圖片 : Cat.聲音, Tint = fav ? "#F0356B" : "#FA7A0A" }, Center(pend ? "這裡沒有適合這些檔案的工具，請到「全部」選擇。" : fav ? "還沒有最愛的工具。到「全部」按工具右上角的愛心，就會放到這裡。" : "還沒有用過工具。開過的工具會放在這裡，方便下次再用。")) }); return;
        }
        foreach (var (c, title, desc) in Registry.Cats)
        {
            if (q == "" && _cat != null && _cat != c) continue; var l = Registry.All.Where(t => t.Cat == c && (q == "" || (t.Name + t.Desc + t.Keys + (Ui.IsPdf(c) ? "PDF" : "")).Contains(q, StringComparison.OrdinalIgnoreCase)) && (!pend || Fits(t))).ToList(); if (l.Count == 0) continue; any = true; _cards.Children.Add(Section(title, desc, Ui.Col(c).Light, Ui.Col(c).Dark, l, false));
        }
        if (!any) _cards.Children.Add(Ui.T(q == "" ? "這個分類沒有適合這些檔案的工具，請到「全部」選擇。" : $"找不到「{q}」相關的工具，換個字試試看。", "sub", 15));
        bool Fits(Tool t) => t.Input switch { In.None => false, In.Images => img, In.Pages => _pending.All(p => Img.IsImage(p) || LessonTool.IsSound(p) || Path.GetExtension(p).ToLowerInvariant() is ".pdf" or ".zip"), In.Visual => _pending.All(p => Img.IsImage(p) || Ff.IsVideo(p)), In.Video => vid, In.Audio or In.Sound => med, In.TextFile => _pending.All(p => Path.GetExtension(p).ToLowerInvariant() is ".txt" or ".md" or ".html" or ".htm"), _ => !_pending.Any(Ff.IsMedia) };
        static TextBlock Center(string s) { var t = Ui.T(s, "", 15); t.TextAlignment = TextAlignment.Center; return t; }
    }
    Control Section(string title, string desc, string light, string dark, List<Tool> l, bool sort)
    {
        var name = Ui.T(title, "", 17); name.Foreground = Ui.B(dark); var w = new Tiles(); foreach (var t in l) w.Children.Add(CardOf(t, sort));
        if (Registry.Cats.Any(c => c.Title == title && Ui.IsPdf(c.Cat))) desc = "PDF 工具　" + desc;
        return Ui.Col(11, Ui.Row(11, new Border { Background = Ui.B(light), CornerRadius = new CornerRadius(17), Padding = new Thickness(15, 6), Child = name }, Ui.T(desc, "sub", 13.5)), w);
    }
    /// <summary>「全部」最上面的最近使用和我的最愛。</summary>
    void MineBox(bool on)
    {
        _mine.Children.Clear(); _mine.IsVisible = on; if (!on) return; var rec = Mine.Recent; if (rec.Count > 0) Box("history", "最近使用", "#FA7A0A", "#FFF0DE", rec, false, null); var fav = Mine.Favs; Box("heart", "我的最愛", "#F0356B", "#FFE8EF", fav, true, fav.Count == 0 ? "按工具右上角的愛心，常用的工具就會放到這裡。" : null);
        void Box(string icon, string title, string color, string bg, List<Tool> l, bool sort, string? empty)
        {
            var s = Ui.Col(10, Ui.Row(8, Ui.Icon(icon, 22, Ui.B(color)), Ui.T(title, "", 17))); if (empty != null) ((StackPanel)s.Children[0]).Children.Add(Ui.T("　" + empty, "sub", 13.5)); else { var w = new Tiles { Fixed = Mine.Max, RowH = 66, Gap = 10 }; foreach (var t in l) w.Children.Add(Small(t, sort)); s.Children.Add(w); }
            _mine.Children.Add(new Border { Background = Ui.B(bg), CornerRadius = new CornerRadius(24), Padding = new Thickness(16, 12, 16, empty != null ? 12 : 16), Child = s });
        }
    }
    /// <summary>按愛心後更新畫面，正在看的位置不跳動。</summary>
    void Liked() { double was = _mine.Bounds.Height, y = _list.Offset.Y; Cards(); _list.UpdateLayout(); if (y > 0) _list.Offset = new Vector(0, Math.Max(0, y + _mine.Bounds.Height - was)); }
    void Recents(bool on)
    {
        _recent.IsVisible = on && Recent.List.Count > 0; if (!_recent.IsVisible) return; _recent.Children.Clear(); _recent.Children.Add(Ui.T("最近的工作檔", "", 17)); var w = new WrapPanel(); _recent.Children.Add(w);
        foreach (var r in Recent.List.ToList()) { var t = Registry.All.First(x => x.Id == r.Tool); var nm = new TextBlock { Text = Path.GetFileNameWithoutExtension(r.Path), MaxWidth = 170, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, FontSize = 14 }; var b = new Button { Content = Ui.Row(9, Ui.Badge(t, 34), Ui.Col(0, nm, Ui.T(t.Name, "sub", 12))), Padding = new Thickness(10, 6, 14, 6), Margin = new Thickness(0, 0, 9, 9) }; ToolTip.SetTip(b, r.Path); Avalonia.Automation.AutomationProperties.SetName(b, "開啟工作檔 " + nm.Text); b.Click += async (_, _) => await OpenWork(r.Path); w.Children.Add(b); }
    }
    public async Task PickWork() { var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "開啟工作檔", FileTypeFilter = new[] { Dialogs.WorkType } }); if (f.Count > 0 && f[0].TryGetLocalPath() is { } p) await OpenWork(p); }
    /// <summary>開啟工作檔。找不到裡面的檔案時，請使用者指定位置。</summary>
    public async Task OpenWork(string path)
    {
        if (_asking || !await Leave()) return; _asking = true; Cursor = new Cursor(StandardCursorType.Wait);
        try
        {
            var w = await Task.Run(() => WorkFile.Read(path)); var miss = await Task.Run(() => w.Locate(path)); var t = Registry.All.First(x => x.Id == w.Tool); bool skipped = false;
            if (miss.Count == 1 && w.Inputs == 1 && w.Files[0] == miss[0])
            {
                if (!await Dialogs.Ask(this, "找不到原本的檔案", $"工作檔用的「{miss[0].FileName}」不在原來的位置。\n請選擇它現在的位置。", "選擇檔案")) return; var p = await Files.Pick(this, false, t.Input); if (p.Count == 0) return; WorkFile.Point(miss[0], p[0]);
            }
            else if (miss.Count > 0)
            {
                int a = await Dialogs.Ask3(this, "找不到原本的檔案", $"有 {miss.Count} 個檔案不在原來的位置：\n{string.Join("\n", miss.Take(6).Select(m => "・" + m.FileName))}{(miss.Count > 6 ? "\n…" : "")}\n請選擇它們現在的資料夾。", "選擇資料夾", "略過這些檔案"); if (a == 0) return;
                if (a == 1) { var d = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "選擇檔案所在的資料夾" }); if (d.Count == 0 || d[0].TryGetLocalPath() is not { } dir) return; miss = await Task.Run(() => w.Locate(path, dir)); } skipped = miss.Count > 0;
            }
            var notes = new List<string>(); var (tool, files) = await w.Build(notes, (f, m) => Dialogs.Password(this, f, m)); skipped |= files.Count < w.Inputs;
            // 少了檔案時不直接覆蓋原本的工作檔，存檔會另外問名稱
            var o = new Opened(tool, files, skipped ? null : path, w.Embed); Page?.Close(); Page = null; _clock = null; _pending = new(); Hint(); Show(tool, o); Recent.Add(path, tool.Id); if (notes.Count > 0) await Dialogs.Message(this, "請留意", string.Join("\n", notes) + (skipped ? "\n\n為了保留原本的工作檔，再存檔時會請你取新的名稱。" : ""));
        }
        catch (Exception e) { if (e is not UserError) ToolPage.Log(e); if (!File.Exists(path)) { Recent.Drop(path); if (Page == null && _clock == null) Cards(); } await Dialogs.Message(this, "無法開啟工作檔", e.Message); }
        finally { _asking = false; Cursor = Cursor.Default; }
    }
    void Show(Tool t, Opened? o)
    {
        Mine.Use(t.Id); async void Back() { if (await Leave()) Home(_cat, _tab); }
        if (t is WebTool wt) { Page = null; _body.Content = new WebPage(wt, Back); }
        else if (t is DownloadTool dl) { Page = null; _body.Content = new DownloadPage(dl, Back); }
        else if (t is ClockTool c) _body.Content = _clock = new ClockPage(c, Back, o); else _body.Content = Page = new ToolPage(t, Back, o);
    }
    Button Tile(Tool t, Control content, IBrush bg, bool sort)
    {
        var b = new Button { Content = content, Tag = bg }; b.Classes.Add("tool"); Avalonia.Automation.AutomationProperties.SetName(b, t.Name); b.Click += async (_, _) => await Open(t.Id); var m = new ContextMenu(); void I(string s, Action a) { var i = new MenuItem { Header = s }; i.Click += (_, _) => { a(); Liked(); }; m.Items.Add(i); }
        if (sort) { I("往前移", () => Mine.Move(t.Id, -1)); I("往後移", () => Mine.Move(t.Id, 1)); } I(Mine.IsFav(t.Id) ? "從我的最愛移除" : "加到我的最愛", () => Mine.Toggle(t.Id)); b.ContextMenu = m; return b;
    }
    Control Small(Tool t, bool sort)
    {
        var g = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Margin = new Thickness(11, 0, 8, 0) }; g.Children.Add(Ui.Badge(t, 44)); var n = Ui.T(t.Name, "", 15.5); Control nm = n; if (Ui.IsPdf(t.Cat)) { nm = Ui.Col(2, n, Ui.PdfTag("PDF", 10)); nm.VerticalAlignment = VerticalAlignment.Center; } Grid.SetColumn(nm, 1); g.Children.Add(nm); var b = Tile(t, g, Brushes.White, sort); b.CornerRadius = new CornerRadius(18); ToolTip.SetTip(b, t.Desc); return b;
    }
    Control CardOf(Tool t, bool sort)
    {
        Control top = Ui.Badge(t, 48); if (Ui.IsPdf(t.Cat)) top = Ui.Row(8, top, Ui.PdfTag()); var s = Ui.Col(3, top, Ui.T(t.Name, "", 16.5), Ui.T(t.Desc, "", 12.8)); s.Margin = new Thickness(15, 12, 13, 8); s.Children[0].HorizontalAlignment = HorizontalAlignment.Left; s.Children[0].Margin = new Thickness(0, 0, 0, 4); ((TextBlock)s.Children[2]).Foreground = Ui.B("#4D5070");
        var like = Ui.Heart(t, Liked); like.HorizontalAlignment = HorizontalAlignment.Right; like.VerticalAlignment = VerticalAlignment.Top; like.Margin = new Thickness(0, 9, 9, 0); return new Panel { Children = { Tile(t, s, Ui.B(Ui.Col(t.Cat).Light), sort), like } };
    }
    public async Task Open(string id) { Page?.Close(); Page = null; _clock = null; Show(Registry.New(id), null); if (Page != null && _pending.Count > 0) { var f = _pending; _pending = new(); Hint(); await Page.Add(f); } }
}
