using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>工作檔開好後的內容，交給工作畫面使用。</summary>
public record Opened(Tool Tool, List<InputFile> Files, string? Path, bool Embed);

/// <summary>畫面右上角的「開啟工作檔」和「存檔」。</summary>
public class WorkBar : StackPanel
{
    readonly Control _page; readonly Tool _t; readonly Func<List<InputFile>> _files; readonly Func<string> _name; readonly Func<bool> _busy; readonly TextBlock _title; readonly string _desc; readonly Button _as; string? _path; bool _embed; string _was = ""; bool _saving;
    public string? Path => _path; public event Action? Saved; string Now => WorkFile.From(_t, _files()).Print();
    /// <summary>開過或存過工作檔，之後又有修改。</summary>
    public bool Dirty => _path != null && Now != _was;
    public WorkBar(Control page, Tool t, Func<List<InputFile>> files, Func<string> name, Func<bool> busy, TextBlock title, Opened? from)
    {
        _page = page; _t = t; _files = files; _name = name; _busy = busy; _title = title; _desc = t.Desc; Orientation = Avalonia.Layout.Orientation.Horizontal; Spacing = 8; VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center; _title.MaxWidth = 330; _title.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        var open = Ui.Btn("folder-open", "開啟工作檔", async () => { if (TopLevel.GetTopLevel(this) is MainWindow w) await w.PickWork(); }); var save = Ui.Btn("content-save", "存檔", async () => await Save(false)); _as = Ui.Btn(null, "另存", async () => await Save(true)); ToolTip.SetTip(open, "繼續修改之前存的工作檔（Ctrl+O）"); ToolTip.SetTip(save, "把檔案、設定和編輯內容存成工作檔，之後可以再修改（Ctrl+S）"); ToolTip.SetTip(_as, "存成另一個工作檔"); foreach (var b in new[] { open, save, _as }) { b.Padding = new Thickness(13, 9); Children.Add(b); }
        if (from != null) { _path = from.Path; _embed = from.Embed; } _was = Now; Title();
    }
    void Title() { _as.IsVisible = _path != null; _title.Text = _path == null ? _desc : "工作檔：" + System.IO.Path.GetFileName(_path); _title.TextWrapping = _path == null ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap; _title.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis; ToolTip.SetTip(_title, _path); }
    /// <summary>存檔成功傳回 true；取消或失敗傳回 false。</summary>
    public async Task<bool> Save(bool other)
    {
        if (_saving) return false; if (_busy()) { await Dialogs.Message(_page, "還沒有完成", "請等目前的處理、辨識或錄音結束，再存檔。"); return false; }
        TopLevel.GetTopLevel(_page)?.FocusManager?.ClearFocus(); var w = WorkFile.From(_t, _files()); string? path = _path; bool embed = _embed;
        if (path == null || other)
        {
            if (w.Optional > 0 || WorkFile.Sensitive(_t)) { if (await Dialogs.SaveWork(_page, w, _t, path == null ? w.Size <= 100L << 20 : embed) is not { } e) return false; embed = e; }
            var sp = TopLevel.GetTopLevel(_page)!.StorageProvider; IStorageFolder? start = null; var src = path ?? _files().FirstOrDefault()?.Path; try { var d = path != null ? System.IO.Path.GetDirectoryName(path) : src != null ? WorkFile.Where(src) : null; start = d != null && Directory.Exists(d) ? await sp.TryGetFolderFromPathAsync(d) : await sp.TryGetWellKnownFolderAsync(WellKnownFolder.Documents); } catch { }
            var f = await sp.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "存成工作檔", SuggestedFileName = Units.SafeName(path != null ? System.IO.Path.GetFileNameWithoutExtension(path) : _name()) + WorkFile.Ext, DefaultExtension = WorkFile.Ext[1..], SuggestedStartLocation = start, ShowOverwritePrompt = true, FileTypeChoices = new[] { Dialogs.WorkType } }); path = f?.TryGetLocalPath(); if (path == null) return false; if (!WorkFile.Is(path)) path += WorkFile.Ext;
        }
        return await SaveTo(path, embed, w);
    }
    public async Task<bool> SaveTo(string path, bool embed, WorkFile? w = null)
    {
        w ??= WorkFile.From(_t, _files()); var now = w.Print(); _saving = true; _page.IsEnabled = false; if (w.Size > 20 << 20 && embed) _title.Text = "正在存檔…";
        try { await Task.Run(() => w.Write(path, embed)); _path = path; _embed = embed; _was = now; Recent.Add(path, _t.Id); _title.Text = ""; Title(); _title.Text = "已存檔：" + System.IO.Path.GetFileName(path); Saved?.Invoke(); return true; }
        catch (Exception e) { Title(); if (e is not UserError) ToolPage.Log(e); await Dialogs.Message(_page, "沒有存檔成功", e is UserError ? e.Message : e is IOException or UnauthorizedAccessException ? "工作檔無法寫入。請確認磁碟還有空間，而且這個資料夾可以存檔。\n" + e.Message : e.Message); return false; }
        finally { _saving = false; _page.IsEnabled = true; }
    }
    /// <summary>離開或開啟別的工作檔前呼叫。傳回 false 表示留在這裡。</summary>
    public async Task<bool> Leave() { if (_saving) return false; if (!Dirty) return true; return await Dialogs.Ask3(_page, "要存檔嗎？", $"「{System.IO.Path.GetFileName(_path)}」有修改還沒有存檔。", "存檔", "不存檔") switch { 1 => await Save(false), 2 => true, _ => false }; }
}

/// <summary>最近用過的工作檔。</summary>
public static class Recent
{
    public class Row { public string Path { get; set; } = ""; public string Tool { get; set; } = ""; }
    static readonly string F = System.IO.Path.Combine(Store.Dir, "recent.json"); static List<Row>? _l;
    public static List<Row> List => _l ??= Read(); static List<Row> Read() { try { return (JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(F)) ?? new()).Where(r => Registry.All.Any(t => t.Id == r.Tool)).ToList(); } catch { return new(); } }
    static void Write() { try { Directory.CreateDirectory(Store.Dir); File.WriteAllText(F, JsonSerializer.Serialize(List)); } catch { } }
    public static void Add(string path, string tool) { path = System.IO.Path.GetFullPath(path); Drop(path); List.Insert(0, new Row { Path = path, Tool = tool }); if (List.Count > 6) List.RemoveRange(6, List.Count - 6); Write(); }
    public static void Drop(string path) { if (List.RemoveAll(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)) > 0) Write(); }
}
