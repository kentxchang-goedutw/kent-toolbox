using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>每個工具共用的工作畫面：① 檔案 ② 設定 → 預覽 → ③ 輸出。</summary>
public class ToolPage : Grid
{
    public readonly Tool Tool; readonly List<InputFile> _files = new(); readonly StackPanel _fileList = new() { Spacing = 7 }; readonly ContentControl _opts = new(); OptionPanel? _panel; readonly PreviewPane _preview = new(); readonly Border _empty; readonly TextBlock _emptyText = Ui.T(""); readonly Border _status; readonly TextBlock _statusText = Ui.T("", "", 13.5); readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 1, IsVisible = false }; readonly Button _export, _full; readonly ToggleButton _tabEdit, _tabPrev; readonly IEditor? _editor; readonly Border _done; readonly Panel _view; readonly Control? _nav;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(420) }; CancellationTokenSource? _cts; Job? _job; string? _dir; bool _stale = true, _wantFull, _exporting, _closed; Task _running = Task.CompletedTask;
    public Job? Current => _stale ? null : _job; public IEditor? Editor => _editor;

    public readonly WorkBar? Work;
    public ToolPage(Tool t, Action back, Opened? from = null)
    {
        Tool = t; if (from != null) _files.AddRange(from.Files); else Store.Load(t); RowDefinitions = new("Auto,*"); ColumnDefinitions = new("356,*"); Margin = new Thickness(24, 16, 24, 18);
        var (l, _, _) = Ui.Col(t.Cat); var desc = Ui.T(t.Desc, "sub"); var head = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 14 }; head.Children.Add(Ui.Row(14, Ui.Btn("arrow-left", null, back, "", "回到工具列表"), Ui.Badge(t, 54), Ui.Col(1, Ui.T(t.Name, "h1", 24), desc))); if (WorkFile.Supports(t)) { Work = new WorkBar(this, t, () => _files, WorkName, () => Busy, desc, from); Work.Saved += () => { if (_done.IsVisible) _done.IsVisible = false; }; } var acts = Ui.Row(8); if (Work != null) acts.Children.Add(Work); acts.Children.Add(Ui.Heart(t)); acts.Children.Add(Ui.Btn("help-circle", null, () => Dialogs.Help((Window)TopLevel.GetTopLevel(this)!), "", "使用說明")); acts.VerticalAlignment = VerticalAlignment.Center; SetColumn(acts, 2); head.Children.Add(acts); if (t.Tip != "") { var tip = new Border { Background = Ui.B(l), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8), MaxWidth = 400, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = Ui.T(t.Tip, "", 13.5) }; SetColumn(tip, 1); head.Children.Add(tip); } head.Margin = new Thickness(0, 0, 0, 14); SetColumnSpan(head, 2); Children.Add(head);

        var left = new StackPanel { Spacing = 14, Margin = new Thickness(0, 0, 14, 0) }; int step = 1;
        if (t.Input != In.None)
        {
            string what = t.Input switch { In.Images => "圖片", In.Pages => "PDF、圖片或 ZIP", In.Visual => "圖片和影片", In.TextFile => "文字檔（可不放）", In.Video => t.MaxFiles == 1 ? "一部影片" : "影片", In.Audio or In.Sound => t.MaxFiles == 1 ? "聲音或影片檔" : "聲音檔", _ => t.MaxFiles == 1 ? "一份 PDF" : t.MinFiles == 2 ? "兩份 PDF" : "PDF" }; var drop = Ui.Btn("file-plus", (what[0] < 0x2E80 ? "拖曳或點這裡選 " : "拖曳或點這裡選") + what, async () => await Add(await Files.Pick(this, t.MaxFiles > 1, t.Input)), "drop"); left.Children.Add(Ui.Card(Ui.Col(12, StepTitle(step++, "放入檔案"), drop, _fileList)));
        }
        left.Children.Add(Ui.Card(Ui.Col(14, StepTitle(step++, "調整設定"), _opts))); var sv = new ScrollViewer { Content = left }; SetRow(sv, 1); Children.Add(sv);

        _editor = t.EditorKind switch { "organize" => new OrganizeEditor((OrganizeTool)t), "timeline" => new TimelineEditor(t), "region" => new RegionEditor(t), "lines" => new LinesEditor(t), "record" => new RecordEditor((RecordTool)t), "reel" => new ReelEditor((ReelTool)t), "lesson" => new LessonEditor((LessonTool)t), "calendar" => new CalendarEditor((CalendarTool)t), "tap" => new TapEditor((TapSubTool)t), "comment" => new CommentEditor((CommentTool)t), null => null, _ => new AnnotEditor(t) }; _tabEdit = Tab("pencil", "編輯"); _tabPrev = Tab("eye", "預覽結果"); _tabEdit.Click += (_, _) => Switch(true); _tabPrev.Click += (_, _) => Switch(false);
        _emptyText.TextAlignment = TextAlignment.Center; _empty = new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), Child = Ui.Col(14, new Sticker { Width = 120, Height = 104, Face = true, Cat = t.Cat }, _emptyText) }; ((StackPanel)_empty.Child).VerticalAlignment = VerticalAlignment.Center; ((StackPanel)_empty.Child).HorizontalAlignment = HorizontalAlignment.Center; ((StackPanel)_empty.Child).MaxWidth = 460;
        _view = new Panel { Children = { _preview, _empty } }; if (_editor != null) _view.Children.Add((Control)_editor);
        _status = new Border { CornerRadius = new CornerRadius(12), Background = Ui.B("#F3F6FC"), Padding = new Thickness(12, 7), Child = new ScrollViewer { MaxHeight = 92, Content = _statusText }, IsVisible = false }; _full = Ui.Btn("eye", "預覽全部", () => { _wantFull = true; Schedule(true); }); _full.IsVisible = false; _export = Ui.Btn("download", "輸出檔案", async () => await Export(), "primary"); _export.FontSize = 17; _export.Padding = new Thickness(26, 12); _export.IsEnabled = false;
        _stopBtn = Ui.Btn("close", "停止輸出", () => _ects?.Cancel()); _stopBtn.IsVisible = false; _stopBtn.Padding = new Thickness(16, 12); var foot = new Grid { ColumnDefinitions = new("*,Auto,Auto,Auto"), Margin = new Thickness(0, 12, 0, 0), ColumnSpacing = 10 }; var info = Ui.Col(6, _bar, _status); info.VerticalAlignment = VerticalAlignment.Center; foot.Children.Add(info); SetColumn(_full, 1); foot.Children.Add(_full); SetColumn(_stopBtn, 2); foot.Children.Add(_stopBtn); SetColumn(_export, 3); foot.Children.Add(_export); _next = Ui.Btn("eye", "預覽結果", () => Switch(false), "primary"); _next.FontSize = _export.FontSize; _next.Padding = _export.Padding; _next.IsVisible = false; SetColumn(_next, 3); foot.Children.Add(_next); _lock.AddRange(new Control[] { sv, head, _view, _full, _export, _tabEdit, _tabPrev });
        _done = new Border { IsVisible = false, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14), Background = Ui.B("#DDF5E9"), CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 12), BoxShadow = BoxShadows.Parse("0 6 20 0 #332B59FF") }; _view.Children.Add(_done);
        var tabs = new DockPanel(); if (_editor != null) { if (_editor is AnnotEditor { Nav: var nav } ae) { DockPanel.SetDock(nav, Dock.Right); tabs.Children.Add(nav); _nav = nav; left.Children.Insert(left.Children.Count - 1, ae.PropsCard); } tabs.Children.Add(Ui.Row(6, _tabEdit, _tabPrev)); tabs.Margin = new Thickness(0, 0, 0, 10); } var right = new Grid { RowDefinitions = new("Auto,*,Auto") }; right.Children.Add(tabs); SetRow(_view, 1); right.Children.Add(_view); SetRow(foot, 2); right.Children.Add(foot); var card = Ui.Card(right, 16); SetRow(card, 1); SetColumn(card, 1); Children.Add(card);

        _timer.Tick += (_, _) => { _timer.Stop(); Start(); }; t.OptsChanged += Rebuild; if (_editor != null) _editor.Edited += () => Schedule(); Rebuild(); if (_editor != null) _editor.SetFiles(_files); Switch(_editor != null && t.EditorKind != "crop"); if (_editor is ReelEditor rl) rl.Arrange += l => { _files.Clear(); _files.AddRange(l); FilesChanged(); }; if (_editor is RecordEditor re) re.Finished += () => Switch(false); Refresh(); Schedule();
    }
    static ToggleButton Tab(string icon, string text) => new() { Content = Ui.Row(7, Ui.Icon(icon == "eye" ? "file-image" : icon, 18), Ui.T(text, "", 15)), Padding = new Thickness(18, 9) };
    static Control StepTitle(int n, string s) => Ui.Row(9, new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.B("#FFE27A"), Child = new TextBlock { Text = n.ToString(), Foreground = Ui.Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 16 } }, Ui.T(s, "h2"));
    public void Switch(bool edit) { _tabEdit.IsChecked = edit; _tabPrev.IsChecked = !edit; if (_editor is Control c) c.IsVisible = edit && (_files.Count > 0 || Tool.Input == In.None); Layout(); if (!edit && Lazy && _stale && !_timer.IsEnabled) Schedule(true); }
    /// <summary>影音處理比較花時間，編輯時先不預覽，切到「預覽結果」才做。</summary>
    bool Lazy => Tool.EditorKind is "timeline" or "lines" or "region" or "record" or "reel" or "lesson" or "tap" or "calendar" or "comment"; public bool Busy => _exporting || _editor is LinesEditor { Working: true } or RecordEditor { Working: true } or LessonEditor { Working: true };
    void Layout() { bool edit = _editor is Control { IsVisible: true }; if (_nav != null) _nav.IsVisible = edit; _empty.IsVisible = !edit && (_job == null || _emptyText.Text != ""); _preview.IsVisible = !edit && !_empty.IsVisible; if (_next != null) { _next.IsVisible = edit && Lazy; _export.IsVisible = !_next.IsVisible; } }
    readonly Button? _next;
    void Rebuild() { _panel?.Detach(); _panel = new OptionPanel(Tool, () => Schedule()); _opts.Content = _panel; Schedule(); }

    public async Task Add(List<string> paths)
    {
        if (paths.Count == 0) return; var err = new List<string>(); var sounds = new List<string>();
        if (Tool.Input == In.Pages) { var src = paths; (paths, sounds) = await Task.Run(() => LessonTool.Expand(src, Temp.New, err, _ => null)); }
        if (Tool.MaxFiles == 1) { _files.Clear(); paths = paths.Take(1).ToList(); }
        foreach (var p in paths)
        {
            if (_files.Count >= Tool.MaxFiles) { err.Add($"這個工具最多放 {Tool.MaxFiles} 份檔案，其他的沒有加入。"); break; } string? pw = null;
            while (true)
            {
                try { var k = pw; _files.Add(await Task.Run(() => InputFile.For(Tool, p, k))); break; }
                catch (PasswordNeeded e) { pw = await Dialogs.Password(this, Path.GetFileName(p), e.Message); if (pw == null) break; }
                catch (Exception e) { err.Add($"{Path.GetFileName(p)}：{(e is UserError ? e.Message : "無法讀取（" + e.Message + "）")}"); break; }
            }
        }
        FilesChanged(); if (sounds.Count > 0 && _editor is LessonEditor le) le.AddSounds(sounds, err); if (err.Count > 0) await Dialogs.Message(this, "有檔案沒有加入", string.Join("\n", err));
    }
    void FilesChanged() { _wantFull = false; Tool.FilesChanged(_files); try { _editor?.SetFiles(_files); } catch (Exception e) { _ = Dialogs.Message(this, "無法編輯", e.Message); } Refresh(); Switch(_editor != null && (_tabEdit.IsChecked == true)); Schedule(true); }
    void Refresh()
    {
        _fileList.Children.Clear(); bool order = Tool.Ordered || Tool.Input is In.PdfList || Tool.Input == In.Images && Tool.Cat != Cat.圖片;
        if (_editor is ReelEditor) { if (_files.Count > 0) _fileList.Children.Add(Ui.T($"已放入 {_files.Count} 個，在右邊拖曳調整順序。", "sub")); }
        else for (int i = 0; i < _files.Count; i++)
        {
            int k = i; var f = _files[i]; var g = new Grid { ColumnDefinitions = new("*,Auto") }; string pre = Tool.Id == "interleave" ? (i == 0 ? "正面：" : "反面：") : Tool.Id == "compare" ? (i == 0 ? "舊版：" : "新版：") : ""; var nm = new TextBlock { Text = pre + Path.GetFileName(f.Path), TextTrimming = TextTrimming.CharacterEllipsis }; ToolTip.SetTip(nm, f.Path); g.Children.Add(Ui.Col(1, nm, Ui.T(f.Info, "sub", 12)));
            var bs = Ui.Row(0); void Bt(string ic, string tip, Action a, bool on = true) { var b = Ui.Btn(ic, null, a, "flat", tip); b.Padding = new Thickness(5); b.IsEnabled = on; bs.Children.Add(b); } if (order && _files.Count > 1) { Bt("arrow-up", "往上移", () => { (_files[k - 1], _files[k]) = (_files[k], _files[k - 1]); FilesChanged(); }, k > 0); Bt("arrow-down", "往下移", () => { (_files[k + 1], _files[k]) = (_files[k], _files[k + 1]); FilesChanged(); }, k < _files.Count - 1); } Bt("close", "移除", () => { _files.RemoveAt(k); FilesChanged(); }); SetColumn(bs, 1); g.Children.Add(bs);
            var box = Ui.Col(5, g); if (Tool.Id == "merge" && f.Pages > 1) { var r = new TextBox { Text = f.Range, Watermark = "只取這些頁（空白＝全部）", FontSize = 13, Padding = new Thickness(9, 5) }; r.TextChanged += (_, _) => { if (f.Range != (r.Text ?? "")) { f.Range = r.Text ?? ""; Schedule(); } }; box.Children.Add(r); }
            _fileList.Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 8, 6, 8), Child = box });
        }
        if (_files.Count > 1) _fileList.Children.Add(Ui.Btn("delete", $"全部移除（{_files.Count} 份）", () => { _files.Clear(); FilesChanged(); }, "flat"));
    }

    public void Schedule(bool now = false) { if (_closed) return; _stale = true; _export.IsEnabled = false; _done.IsVisible = false; _cts?.Cancel(); _timer.Stop(); _timer.Interval = TimeSpan.FromMilliseconds(now ? 30 : 420); _timer.Start(); }
    string? Missing() => _files.Count < Tool.MinFiles && Tool.Input != In.None ? (_files.Count == 0 ? "把檔案拖曳到這裡，或按左邊的按鈕選擇。\n放好後會在這裡顯示。" : $"還需要 {Tool.MinFiles - _files.Count} 份檔案") : Tool.NotReady(_files);
    void Say(string? s) { _statusText.Text = s ?? ""; _status.IsVisible = !string.IsNullOrEmpty(s); }
    void Empty(string s) { _emptyText.Text = s; _job = null; _full.IsVisible = false; Say(null); _bar.IsVisible = false; _preview.Clear(); Temp.Drop(_dir); _dir = null; Layout(); }
    async void Start()
    {
        if (_exporting) return; (_editor as LinesEditor)?.Reload(); if (Lazy && _tabEdit.IsChecked == true && _files.Count + (Tool.Input == In.None ? 1 : 0) > 0) { var ms = Missing(); if (_job != null) { _job = null; _preview.Clear(); Temp.Drop(_dir); _dir = null; } _full.IsVisible = _bar.IsVisible = false; Say(ms == null ? "編輯好後，按「預覽結果」看成果，再輸出檔案。" : null); return; } if (Missing() is { } m) { Empty(m); if (_files.Count > 0) Say(m); return; } var cts = _cts = new CancellationTokenSource(); var files = _files.ToList(); bool full = _wantFull; var prev = _running; var dir = Temp.New(); _bar.Value = 0; _bar.IsVisible = true; if (_job == null) { _emptyText.Text = "正在準備預覽…"; Layout(); } var rep = Report(cts); Job? job = null; string? err = null;
        // 上一次預覽停下來之後才開始，避免同時讀寫同一份設定
        var run = Task.Run(async () => { try { await prev; } catch { } cts.Token.ThrowIfCancellationRequested(); return Tool.Execute(files, dir, !full, cts.Token, rep); }); _running = run;
        try { job = await run; } catch (OperationCanceledException) { Temp.Drop(dir); return; } catch (UserError e) { err = e.Message; } catch (Exception e) { err = "處理時發生問題：" + e.Message; Log(e); }
        if (cts.IsCancellationRequested || _closed) { Temp.Drop(dir); return; } _bar.IsVisible = false;
        if (err != null) { Temp.Drop(dir); Empty(err); if (_editor is Control { IsVisible: true }) Say(err); return; }
        var old = _dir; _dir = dir; _job = job; _stale = false; _emptyText.Text = ""; Store.Save(Tool); _preview.Show(job!.Outputs, (Tool as EncryptTool)?.PreviewPassword); Temp.Drop(old); _full.IsVisible = job.Sampled; var notes = string.Join("\n", job.Notes); if (job.Sampled) notes = Tool.SampleNote + (notes == "" ? "" : "\n" + notes); Say(notes); _export.IsEnabled = true; Layout();
    }
    Action<double, string> Report(CancellationTokenSource cts) { long last = 0; return (p, s) => { long n = Environment.TickCount64; if (n - last < 80) return; last = n; Dispatcher.UIThread.Post(() => { if (!cts.IsCancellationRequested && _bar.IsVisible) { _bar.Value = p; if (_exporting) Say($"{s}…"); } }); }; }
    public static void Log(Exception e) { try { Directory.CreateDirectory(Store.Dir); File.AppendAllText(Path.Combine(Store.Dir, "錯誤紀錄.txt"), $"{DateTime.Now}\n{e}\n\n"); } catch { } }

    async Task Export()
    {
        if (_job == null || _stale || _exporting) return; var sp = TopLevel.GetTopLevel(this)!.StorageProvider; var job = _job; string? src = Work?.Path is { } wp ? Path.GetDirectoryName(wp) : _files.Count > 0 ? WorkFile.Where(_files[0].Path) : null; IStorageFolder? start = null; try { start = src != null ? await sp.TryGetFolderFromPathAsync(src) : await sp.TryGetWellKnownFolderAsync(WellKnownFolder.Documents); } catch { }
        var real = job.Outputs.Where(o => !job.PreviewOnly.Contains(o)).ToList(); bool multi = real.Count > 1 || job.Sampled && !Tool.OneOutput && (_files.Count > 1 || Tool is PdfToImagesTool); string? target;
        if (!multi)
        {
            var name = Path.GetFileName(real[0]); var ext = Path.GetExtension(name); var f = await sp.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "輸出檔案", SuggestedFileName = name, DefaultExtension = ext.TrimStart('.'), SuggestedStartLocation = start, ShowOverwritePrompt = true, FileTypeChoices = new[] { new FilePickerFileType(ext.TrimStart('.').ToUpperInvariant()) { Patterns = new[] { "*" + ext } } } }); target = f?.TryGetLocalPath(); if (target != null && Path.GetExtension(target).ToLowerInvariant() != ext) target += ext;
        }
        else { var f = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = $"選擇存放位置（{(job.Sampled ? "" : $"{real.Count} 個檔案，")}會建立新資料夾）", SuggestedStartLocation = start }); target = f.Count > 0 ? f[0].TryGetLocalPath() : null; }
        if (target != null) await SaveTo(target, multi);
    }
    /// <summary>把結果存到指定位置。預覽只做了前幾頁時，先完整處理一次。</summary>
    public async Task SaveTo(string target, bool multi)
    {
        var job = _job!; string? tmp = null; _exporting = true; _export.IsEnabled = false; var cts = _ects = new CancellationTokenSource(); Lock(true); Platform.KeepAwake(true);
        try
        {
            if (job.Sampled) { tmp = Temp.New(); _bar.IsVisible = true; _bar.Value = 0; _stopBtn.IsVisible = true; var rep = Report(cts); var files = _files.ToList(); var d = tmp; job = await Task.Run(() => Tool.Execute(files, d, false, cts.Token, rep)); _stopBtn.IsVisible = false; if (_closed) return; }
            string shown = target;
            if (!multi && job.Outputs.Count == 1) { var o = job.Outputs[0]; await Task.Run(() => Copy(o, target)); }
            else
            {
                if (!multi) target = Path.GetDirectoryName(target)!; var b = Units.SafeName((_files.Count == 1 ? _files[0].Name + "_" : "") + Tool.Name); shown = Path.Combine(target, b); for (int i = 2; Directory.Exists(shown); i++) shown = Path.Combine(target, $"{b} ({i})"); var dd = shown; await Task.Run(() => { Directory.CreateDirectory(dd); foreach (var o in job.Outputs) Copy(o, Path.Combine(dd, Path.GetFileName(o))); });
            }
            Say(string.Join("\n", job.Notes)); Done(shown, job.Outputs.Count);
        }
        catch (OperationCanceledException) { if (!_closed) Say("已停止，沒有輸出檔案。"); }
        catch (UserError e) { await Dialogs.Message(this, "沒有輸出成功", e.Message); }
        catch (Exception e) { Log(e); await Dialogs.Message(this, "沒有輸出成功", e is IOException or UnauthorizedAccessException ? "檔案無法寫入。請確認同名的檔案沒有正在開啟，而且這個資料夾可以存檔。\n" + e.Message : e.Message); }
        finally { Temp.Drop(tmp); _bar.IsVisible = false; _exporting = false; _stopBtn.IsVisible = false; Lock(false); Platform.KeepAwake(false); _export.IsEnabled = !_stale; if (_stale) Schedule(); }
    }
    CancellationTokenSource? _ects; readonly Button _stopBtn; readonly List<Control> _lock = new(); void Lock(bool on) { foreach (var c in _lock) c.IsHitTestVisible = !on; }
    /// <summary>先寫到旁邊的暫存檔再換上去，中途失敗也不會弄壞原本的檔案。</summary>
    static void Copy(string from, string to) { var t = to + ".tmp"; try { File.Copy(from, t, true); File.Move(t, to, true); } finally { if (File.Exists(t)) File.Delete(t); } }
    void Done(string path, int n)
    {
        bool dir = Directory.Exists(path); var r = Ui.Row(10, Ui.Icon("check-circle", 24, Ui.B("#2B7F5F")), Ui.T(dir ? $"完成！{n} 個檔案已存到「{Path.GetFileName(path)}」" : $"完成！已存成「{Path.GetFileName(path)}」")); ((TextBlock)r.Children[1]).MaxWidth = 340; if (!dir) r.Children.Add(Ui.Btn(null, "開啟", () => Platform.Open(path))); r.Children.Add(Ui.Btn("folder-open", "開啟資料夾", () => Platform.Reveal(path))); r.Children.Add(Ui.Btn("close", null, () => _done.IsVisible = false, "flat", "關閉")); Control body = r; if (Work is { } wk && (wk.Path == null || wk.Dirty)) { var again = Ui.Row(10, Ui.T("之後可能要再修改的話，把工作檔也存起來。", "sub", 13.5), Ui.Btn("content-save", "存檔", async () => await wk.Save(false))); again.HorizontalAlignment = HorizontalAlignment.Center; body = Ui.Col(8, r, again); } _done.Child = body; _done.IsVisible = true;
    }
    /// <summary>工作檔預設的名稱：成品的檔名，還沒有成品時用第一份檔案的名稱。</summary>
    string WorkName() => _job is { Outputs.Count: 1 } j ? Path.GetFileNameWithoutExtension(j.Outputs[0]) : _files.Count > 0 ? _files[0].Name + "_" + Tool.Name : Tool.Name;
    public void Close() { _closed = true; _timer.Stop(); _cts?.Cancel(); _ects?.Cancel(); (_editor as LinesEditor)?.Stop(); (_editor as RecordEditor)?.Stop(); (_editor as LessonEditor)?.Stop(); (_editor as TapEditor)?.Stop(); _panel?.Detach(); _preview.Clear(); _editor?.SetFiles(new()); Temp.Drop(_dir); }
}
