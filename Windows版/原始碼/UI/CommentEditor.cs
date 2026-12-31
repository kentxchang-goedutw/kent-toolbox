using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>期末評語的編輯畫面：學生名單、特質庫、提示詞和貼回 AI 的回覆。</summary>
public class CommentEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly CommentTool _t; readonly StackPanel _list = new() { Spacing = 8, Margin = new Thickness(0, 0, 10, 0) }; readonly StackPanel _lib = new() { Spacing = 8 };
    readonly TextBlock _state = Ui.T("", "sub", 13); CommentTool.Student? _current; TextBox? _currentBox; readonly bool _keepDraft;
    // 名單和自訂特質存在這台電腦，下次打開還在
    static readonly string Draft = Path.Combine(Store.Dir, "評語名單.json"), Custom = Path.Combine(Store.Dir, "評語特質.json");
    List<string[]> _custom = new();
    static readonly JsonSerializerOptions J = new() { IncludeFields = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static T? Read<T>(string p) where T : class { try { return File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p), J) : null; } catch { return null; } }
    static void Write(string p, object o) { try { Directory.CreateDirectory(Store.Dir); File.WriteAllText(p, JsonSerializer.Serialize(o, J)); } catch { } }

    public CommentEditor(CommentTool t)
    {
        _t = t;
        _keepDraft = t.Students.Count == 0;   // 從工作檔打開的名單，不蓋掉原本的草稿
        if (_keepDraft) t.Students = Read<List<CommentTool.Student>>(Draft) ?? new();
        if (t.Students.Count == 0) t.New();
        _custom = Read<List<string[]>>(Custom) ?? new();

        Button B(string icon, string text, Action a, string cls = "", string? tip = null) { var b = Ui.Btn(icon, text, a, cls, tip); b.Padding = new Thickness(11, 7); b.FontSize = 13.5; b.Margin = new Thickness(0, 0, 8, 6); return b; }
        var bar = new WrapPanel();
        bar.Children.Add(B("content-copy", "① 複製提示詞", CopyPrompt, "primary", "複製後貼到你常用的 AI"));
        bar.Children.Add(B("download", "② 貼上 AI 回覆", PasteReply, "primary", "先在 AI 網頁複製整段回覆，再按這裡"));
        bar.Children.Add(B("eye", "看提示詞", ShowPrompt));
        bar.Children.Add(B("file-plus", "新增學生", () => { _t.New(); Build(); Changed(); }));
        bar.Children.Add(B("account-multiple", "貼上名單", PasteNames, "", "從 Excel 或記事本複製姓名，一行一人"));
        bar.Children.Add(B("folder-open", "匯入網頁版備份", Import));
        bar.Children.Add(B("delete", "清空名單", Clear));
        var top = Ui.Col(2, bar, _state); top.Margin = new Thickness(0, 0, 0, 8); SetDock(top, Dock.Top); Children.Add(top);

        var side = new ScrollViewer { Content = _lib, Width = 214, Padding = new Thickness(0, 0, 8, 0) }; SetDock(side, Dock.Right); Children.Add(side);
        Children.Add(new ScrollViewer { Content = _list });
        foreach (var o in t.Opts) o.Changed += Count;
        Library(); Build();
    }
    public void SetFiles(List<InputFile> f) { }

    void Changed() { if (_keepDraft) Write(Draft, _t.Students); Count(); Edited?.Invoke(); }
    void Count() { int n = _t.Students.Count(s => s.Name.Trim() != ""), done = _t.Students.Count(s => s.Name.Trim() != "" && s.Result.Trim() != ""); _state.Text = $"學生 {n} 人，已有評語 {done} 人。點一下學生的「特質／表現」欄，再點右邊的詞加入。"; }

    void Build()
    {
        _list.Children.Clear(); _current = null; _currentBox = null;
        foreach (var s in _t.Students) _list.Children.Add(RowOf(s));
        Count();
    }
    Control RowOf(CommentTool.Student s)
    {
        TextBox Box(string v, string hint, Action<string> set, bool multi = false)
        {
            var b = new TextBox { Text = v, Watermark = hint, FontSize = 14, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, AcceptsReturn = multi };
            b.TextChanged += (_, _) => { var x = b.Text ?? ""; if (x != v) { v = x; set(x); Changed(); } };
            return b;
        }
        var name = Box(s.Name, "姓名", x => s.Name = x); name.Width = 110;
        var traits = Box(s.Traits, "特質／表現（可直接打字）", x => s.Traits = x, true); traits.MinHeight = 34;
        traits.GotFocus += (_, _) => { _current = s; _currentBox = traits; };
        var style = new ComboBox { ItemsSource = CommentTool.RowStyles, SelectedItem = CommentTool.RowStyles.Contains(s.Style) ? s.Style : CommentTool.RowStyles[0], Width = 120, FontSize = 13 };
        ToolTip.SetTip(style, "這位學生的評語風格"); style.SelectionChanged += (_, _) => { var v = style.SelectedIndex <= 0 ? "" : (string)style.SelectedItem!; if (v != s.Style) { s.Style = v; Changed(); } };
        var result = Box(s.Result, "評語：按「② 貼上 AI 回覆」自動填入，也可以自己打", x => s.Result = x, true); result.MinHeight = 56;
        var copy = Ui.Btn("content-copy", null, async () => { if (s.Result.Trim() != "") await Copy(s.Result.Trim()); }, "flat", "複製這則評語");
        var del = Ui.Btn("close", null, () => { _t.Students.Remove(s); if (_t.Students.Count == 0) _t.New(); Build(); Changed(); }, "flat", "刪除這位學生");
        var line = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(traits, 1); Grid.SetColumn(style, 2); Grid.SetColumn(del, 3); style.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(name); line.Children.Add(traits); line.Children.Add(style); line.Children.Add(del);
        var second = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 }; Grid.SetColumn(copy, 1); copy.VerticalAlignment = VerticalAlignment.Top; second.Children.Add(result); second.Children.Add(copy);
        return new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(14), Padding = new Thickness(10), Child = Ui.Col(8, line, second) };
    }

    void Library()
    {
        _lib.Children.Clear();
        foreach (var (group, items) in CommentTool.Library)
        {
            var wrap = new WrapPanel();
            void Chip(string text, bool mine)
            {
                var b = new Button { Content = text, FontSize = 12.5, Padding = new Thickness(8, 4), Margin = new Thickness(0, 0, 5, 5), Background = Ui.B(group.StartsWith("正向") ? "#E2EDFF" : "#FFEBD9"), Focusable = false };
                b.Click += (_, _) => Insert(text);
                if (mine) { var m = new MenuItem { Header = "從特質庫刪除" }; m.Click += (_, _) => { _custom.RemoveAll(c => c[0] == group && c[1] == text); Write(Custom, _custom); Library(); }; b.ContextMenu = new ContextMenu { ItemsSource = new[] { m } }; ToolTip.SetTip(b, "自訂詞，按右鍵可刪除"); b.BorderThickness = new Thickness(1); b.BorderBrush = Ui.Blue; }
                wrap.Children.Add(b);
            }
            foreach (var i in items) Chip(i, false);
            foreach (var c in _custom.Where(c => c.Length == 2 && c[0] == group)) Chip(c[1], true);
            _lib.Children.Add(Ui.Col(4, Ui.T(group, "h2", 13.5), wrap));
        }
        var kind = new ComboBox { ItemsSource = CommentTool.Library.Select(x => x.Name).ToArray(), SelectedIndex = 0, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Stretch };
        var word = new TextBox { Watermark = "自訂詞，例如：領導力強", FontSize = 13 };
        var add = Ui.Btn("plus", "加到特質庫", () =>
        {
            var w = (word.Text ?? "").Trim(); var g = (string)kind.SelectedItem!;
            if (w == "" || _custom.Any(c => c[0] == g && c[1] == w) || CommentTool.Library.Any(x => x.Name == g && x.Items.Contains(w))) return;
            _custom.Add(new[] { g, w }); Write(Custom, _custom); Library();
        });
        add.FontSize = 13;
        _lib.Children.Add(Ui.Col(5, Ui.T("自己新增", "h2", 13.5), kind, word, add));
    }
    void Insert(string text)
    {
        if (_current == null || _currentBox == null) { _state.Text = "請先點一下某位學生的「特質／表現」欄，再點詞彙。"; return; }
        var v = (_currentBox.Text ?? "").TrimEnd('、', ' ');
        if (v.Split('、').Contains(text)) return;
        _currentBox.Text = v == "" ? text : v + "、" + text;
    }

    async Task Copy(string s) { if (TopLevel.GetTopLevel(this)?.Clipboard is { } c) await c.SetTextAsync(s); }
    async Task<string> Clip() { try { return TopLevel.GetTopLevel(this)?.Clipboard is { } c ? await c.GetTextAsync() ?? "" : ""; } catch { return ""; } }
    async void CopyPrompt()
    {
        var p = _t.Prompt(); if (p == "") { await Dialogs.Message(this, "還不能產生", _t.onlyEmpty.V && _t.Students.Any(s => s.Name.Trim() != "") ? "每位學生都已經有評語了。要重寫的話，取消左邊的「只產生還沒有評語的學生」。" : "請先輸入學生姓名。"); return; }
        await Copy(p); _state.Text = $"已複製 {_t.Targets.Count} 位學生的提示詞。貼到 AI，把它的回覆整段複製回來，再按「② 貼上 AI 回覆」。";
    }
    async void ShowPrompt()
    {
        var p = _t.Prompt(); await Dialogs.Message(this, "提示詞內容", p == "" ? "請先輸入學生姓名。" : p);
    }
    async void PasteReply()
    {
        var text = await Clip();
        if (text.Trim() == "" || text.Contains("【回覆格式】")) { await Dialogs.Message(this, "沒有可貼上的回覆", "請先在 AI 網頁複製它回覆的整段內容，再按這個按鈕。"); return; }
        var overwrite = _t.Students.Any(s => s.Result.Trim() != "");
        var before = _t.Students.Select(s => s.Result).ToList();
        int n = _t.Apply(text);
        if (n == 0) { await Dialogs.Message(this, "對不到學生", "回覆裡找不到「【編號】」或學生姓名。請確認複製的是整段回覆。"); return; }
        if (overwrite && _t.Students.Where((s, i) => before[i].Trim() != "" && before[i] != s.Result).Any() && !await Dialogs.Ask(this, "要取代原本的評語嗎？", "有些學生原本就有評語。按「取消」會保留原本的，只填還沒有評語的學生。", "取代"))
        {
            for (int i = 0; i < before.Count; i++) if (before[i].Trim() != "") _t.Students[i].Result = before[i];
        }
        Build(); Changed(); _state.Text = $"已填入評語。名單共 {_t.Students.Count(s => s.Result.Trim() != "")} 人有評語，請逐一看過再使用。";
    }
    async void PasteNames()
    {
        var names = CommentTool.Names(await Clip());
        if (names.Count == 0) { await Dialogs.Message(this, "沒有名單", "請先在 Excel 或記事本複製姓名（一行一人），再按這個按鈕。"); return; }
        if (names.Count > 100 || names.Any(n => n.Length > 20)) { await Dialogs.Message(this, "看起來不是名單", "剪貼簿的內容太長，請只複製姓名欄。"); return; }
        _t.Students.RemoveAll(s => s.Name.Trim() == "" && s.Traits.Trim() == "" && s.Result.Trim() == "");
        foreach (var n in names) _t.New(n);
        Build(); Changed();
    }
    async void Clear()
    {
        if (!await Dialogs.Ask(this, "清空名單", "會刪除所有學生、特質和評語。自訂的特質詞會保留。", "清空")) return;
        _t.Students.Clear(); _t.New(); Build(); Changed();
    }
    async void Import()
    {
        var top = TopLevel.GetTopLevel(this); if (top == null) return;
        var p = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "選擇網頁版匯出的備份", FileTypeFilter = new[] { new FilePickerFileType("評語備份（JSON）") { Patterns = new[] { "*.json" } } } });
        if (p.Count == 0 || p[0].TryGetLocalPath() is not { } path) return;
        try
        {
            var mine = new List<(string, string)>();
            _t.Students.RemoveAll(s => s.Name.Trim() == "" && s.Traits.Trim() == "" && s.Result.Trim() == "");
            _t.ImportOld(await File.ReadAllTextAsync(path), mine); if (_t.Students.Count == 0) _t.New();
            foreach (var (g, w) in mine) if (!_custom.Any(c => c[0] == g && c[1] == w)) _custom.Add(new[] { g, w });
            Write(Custom, _custom); Library(); Build(); Changed();
        }
        catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException) { if (_t.Students.Count == 0) _t.New(); Build(); await Dialogs.Message(this, "無法匯入", e.Message); }
    }
}
