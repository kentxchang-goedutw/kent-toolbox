using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>yt-dlp 圖形化程式的畫面：貼網址、執行、看進度。</summary>
public class DownloadPage : Grid
{
    readonly DownloadTool _t; CancellationTokenSource? _cts;
    readonly TextBox _url = new() { AcceptsReturn = true, Height = 92, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Watermark = "把網址貼在這裡，一行一個" };
    readonly TextBlock _state = Ui.T("", "", 14.5), _where = Ui.T("", "sub", 13.5), _parts = Ui.T("", "sub", 13);
    readonly ProgressBar _bar = new() { Maximum = 1, Height = 10, IsVisible = false };
    readonly StackPanel _done = new() { Spacing = 8 };
    readonly Button _go, _stop, _update, _pick;
    readonly OptionPanel _panel;
    public bool Busy => _cts != null;

    public DownloadPage(DownloadTool t, Action back)
    {
        _t = t; Store.Load(t); RowDefinitions = new("Auto,*"); ColumnDefinitions = new("356,*"); Margin = new Thickness(24, 16, 24, 18);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var acts = Ui.Row(8, Ui.Heart(t), Ui.Btn("help-circle", null, () => Dialogs.Help((Window)TopLevel.GetTopLevel(this)!), "", "使用說明")); DockPanel.SetDock(acts, Dock.Right); head.Children.Add(acts);
        head.Children.Add(Ui.Row(14, Ui.Btn("arrow-left", null, back, "", "回到工具列表"), Ui.Badge(t, 54), Ui.Col(1, Ui.T(t.Name, "h1", 24), Ui.T(t.Desc, "sub")))); SetColumnSpan(head, 2); Children.Add(head);
        _panel = new OptionPanel(t, () => Store.Save(_t));
        var side = new ScrollViewer { Content = new Border { Margin = new Thickness(0, 0, 14, 0), Child = Ui.Card(Ui.Col(14, Ui.T("調整設定", "h2"), _panel)) } }; SetRow(side, 1); Children.Add(side);

        _go = Ui.Btn("play", "開始執行", Start, "primary"); _go.FontSize = 17; _go.Padding = new Thickness(26, 11);
        _stop = Ui.Btn("close", "取消", () => _cts?.Cancel()); _stop.IsVisible = false;
        _pick = Ui.Btn("folder-open", "變更位置", Pick);
        _update = Ui.Btn("refresh", "更新下載元件", Update);
        var paste = Ui.Btn("content-copy", "貼上網址", Paste);
        var top = Ui.Col(12, Ui.T("網址", "h2"), _url, Ui.Row(10, _go, paste, _stop),
            new DockPanel { Children = { Dock2(Ui.Row(8, _pick, Ui.Btn("folder-open", "打開資料夾", () => { Directory.CreateDirectory(_t.Folder); Platform.Reveal(_t.Folder); }))), _where } }, _bar, _state);
        var foot = Ui.Col(6, new DockPanel { Children = { Dock2(_update), _parts } }, Ui.T("請只處理自己有權使用的內容（例如自己上傳的、開放授權的，或經同意的），並遵守網站的使用條款。", "sub", 13));
        var right = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); right.Children.Add(top); right.Children.Add(foot); right.Children.Add(new ScrollViewer { Content = _done, Margin = new Thickness(0, 12) });
        var card = Ui.Card(right); SetRow(card, 1); SetColumn(card, 1); Children.Add(card);
        Show();
        DetachedFromVisualTree += (_, _) => _cts?.Cancel();
    }
    static Control Dock2(Control c) { DockPanel.SetDock(c, Dock.Right); return c; }
    void Show()
    {
        _where.Text = "存到：" + _t.Folder;
        _parts.Text = Ytdl.Ready ? "下載元件（yt-dlp、Deno）已準備好。" : "第一次執行前，會先從 GitHub 取得下載元件（約 70 MB）。";
    }
    async void Paste()
    {
        var c = TopLevel.GetTopLevel(this)?.Clipboard; if (c == null) return; var s = (await c.TryGetTextAsync())?.Trim(); if (string.IsNullOrEmpty(s)) { _state.Text = "剪貼簿裡沒有文字。"; return; }
        _url.Text = string.IsNullOrWhiteSpace(_url.Text) ? s : _url.Text.TrimEnd() + "\n" + s;
    }
    async void Pick()
    {
        var d = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "檔案要存到哪裡" });
        if (d.Count > 0 && d[0].TryGetLocalPath() is { } p) { _t.folder.V = p; Store.Save(_t); Show(); }
    }
    void Lock(bool on)
    {
        _go.IsEnabled = _update.IsEnabled = _pick.IsEnabled = _panel.IsEnabled = _url.IsEnabled = !on; _stop.IsVisible = _bar.IsVisible = on; if (on) { _bar.Value = 0; _bar.IsIndeterminate = true; }
    }
    void Report(string text, double? value = null) => Dispatcher.UIThread.Post(() => { if (_cts == null) return; _state.Text = text; _bar.IsIndeterminate = value == null; if (value != null) _bar.Value = value.Value; });
    async void Update()
    {
        if (Busy) return; using var cts = _cts = new CancellationTokenSource(); Lock(true); _state.Text = "檢查有沒有新版…";
        try { var changed = await Task.Run(() => Ytdl.Setup(true, (w, x) => Report($"{w} {x:P0}", x), cts.Token)); _state.Text = changed ? "下載元件已更新。" : "下載元件已經是最新版。"; }
        catch (OperationCanceledException) { _state.Text = "已取消。"; }
        catch (Exception e) { if (e is not UserError) ToolPage.Log(e); _state.Text = e.Message; }
        _cts = null; Lock(false); Show();
    }
    async void Start()
    {
        if (Busy) return; var urls = Ytdl.Urls(_url.Text ?? ""); if (urls.Count == 0) { _state.Text = "請先貼上以 http 開頭的網址。"; return; }
        Store.Save(_t); var o = _t.Options; _done.Children.Clear(); using var cts = _cts = new CancellationTokenSource(); Lock(true); int ok = 0; var failed = new List<string>();
        try
        {
            if (!Ytdl.Ready) { Report("準備下載元件…"); await Task.Run(() => Ytdl.Setup(false, (w, x) => Report($"第一次使用，{w} {x:P0}", x), cts.Token)); Dispatcher.UIThread.Post(Show); }
            for (int n = 0; n < urls.Count; n++)
            {
                var url = urls[n]; var head = urls.Count > 1 ? $"第 {n + 1}/{urls.Count} 個網址・" : ""; Report(head + "讀取網址資料…");
                try
                {
                    var (files, warn) = await Task.Run(() => Ytdl.Download(url, o,
                        p => Report(head + (p.Index != "" ? $"清單第 {p.Index}/{p.Count} 部・" : "") + string.Join("・", new[] { p.Title, p.Percent.ToString("P0"), p.Speed, p.Eta == "" ? "" : "剩 " + p.Eta }.Where(s => s != "")), p.Percent),
                        s => Report(head + s), cts.Token));
                    foreach (var f in files) { Add(f); ok++; }
                    if (warn != null) failed.Add(url + "\n" + warn);
                }
                catch (UserError e) { failed.Add(url + "\n" + e.Message); }
            }
            _state.Text = (ok > 0 ? $"完成，共 {ok} 個檔案。" : "沒有取得檔案。") + (failed.Count > 0 ? "\n以下有問題：\n" + string.Join("\n", failed) : "");
        }
        catch (OperationCanceledException) { _state.Text = $"已取消。{(ok > 0 ? $"已完成的 {ok} 個檔案保留著。" : "")}再按一次會接著執行。"; }
        catch (Exception e) { if (e is not UserError) ToolPage.Log(e); _state.Text = e.Message; }
        _cts = null; Lock(false); Show();
    }
    void Add(string file)
    {
        var info = ""; try { info = Units.Size(new FileInfo(file).Length); } catch { }
        var open = Ui.Row(8, Ui.Btn("play", "播放", () => Platform.Open(file)), Ui.Btn("folder-open", "在資料夾中顯示", () => Platform.Reveal(file)));
        var d = new DockPanel(); d.Children.Add(Dock2(open)); d.Children.Add(Ui.Col(2, Ui.T(Path.GetFileName(file), "", 14.5), Ui.T(info, "sub", 12.5))); _done.Children.Add(Ui.Card(d, 12));
    }
}
