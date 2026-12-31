using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>行事曆的編輯畫面：看得到整張表，按日期換顏色。</summary>
public class CalendarEditor : DockPanel, IEditor
{
    public event Action? Edited; readonly CalendarTool _t; readonly Grid _grid = new() { Background = Brushes.White }; readonly TextBlock _title = Ui.T("", "h2", 18); bool _importing;
    public CalendarEditor(CalendarTool t)
    {
        _t = t;
        var load = Ui.Btn("folder-open", "匯入網頁版設定（JSON）", Import); var clear = Ui.Btn("delete", "清除顏色標記", () => { _t.Marks.Clear(); Build(); Edited?.Invoke(); });
        foreach (var b in new[] { load, clear }) { b.Padding = new Thickness(11, 7); b.FontSize = 13.5; }
        var top = Ui.Col(6, Ui.Row(8, load, clear), Ui.T("按日期可以換顏色：灰（假日）→ 黃（重點）→ 白。", "sub", 13)); top.Margin = new Thickness(0, 0, 0, 8); SetDock(top, Dock.Top); Children.Add(top);
        _title.TextAlignment = TextAlignment.Center; _title.HorizontalAlignment = HorizontalAlignment.Center; _title.Margin = new Thickness(0, 0, 0, 6); SetDock(_title, Dock.Top); Children.Add(_title);
        Children.Add(new ScrollViewer { Content = _grid });
        foreach (var o in t.Opts) o.Changed += () => { if (!_importing) Build(); };
        Build();
    }
    public void SetFiles(List<InputFile> f) => Build();
    void Build()
    {
        _grid.Children.Clear(); _grid.ColumnDefinitions.Clear(); _grid.RowDefinitions.Clear(); _title.Text = _t.title.V.Trim();
        var fields = _t.Fields(); var names = _t.DayNames; var months = _t.Months(); var first = _t.First; bool month = _t.MonthColumn;
        void Col(double v, GridUnitType u = GridUnitType.Pixel, double min = 0) => _grid.ColumnDefinitions.Add(new ColumnDefinition(v, u) { MinWidth = min });
        Col(40); if (month) Col(40); for (int i = 0; i < 7; i++) Col(month ? 38 : 46); foreach (var f in fields) Col(Math.Max(1, f.Pct), GridUnitType.Star, 48);
        void Put(Control c, int row, int col, int span = 1) { Grid.SetRow(c, row); Grid.SetColumn(c, col); Grid.SetRowSpan(c, span); _grid.Children.Add(c); }
        Control Cell(string s, string fill = "#FFFFFF") => new Border { Background = Ui.B(fill), BorderBrush = Ui.B("#C9D3E3"), BorderThickness = new Thickness(0, 0, 1, 1), MinHeight = 28, Child = new TextBlock { Text = s, FontSize = 13, Foreground = Ui.Ink, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center } };
        _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var head = new[] { "週次" }.Concat(month ? new[] { "月份" } : Array.Empty<string>()).Concat(names).Concat(fields.Select(x => x.Name)).ToArray();
        for (int i = 0; i < head.Length; i++) Put(Cell(head[i], "#EAF2FD"), 0, i);
        for (int w = 0; w < _t.weeks.I; w++)
        {
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto)); int c = 0; Put(Cell((w + 1).ToString()), w + 1, c++);
            if (month) { if (months[w].Span > 0) Put(Cell(months[w].Month.ToString()), w + 1, c, months[w].Span); c++; }
            for (int d = 0; d < 7; d++)
            {
                var day = first.AddDays(w * 7 + d); var b = new Button { Padding = new Thickness(0), CornerRadius = new CornerRadius(0), Margin = new Thickness(0), MinHeight = 28, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.Transparent };
                var box = (Border)Cell(_t.DayText(day), Fill(_t.Color(day))); b.Content = box; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
                Avalonia.Automation.AutomationProperties.SetName(b, $"{day.Month}月{day.Day}日");
                b.Click += (_, _) => { _t.Cycle(day); box.Background = Ui.B(Fill(_t.Color(day))); Edited?.Invoke(); };
                Put(b, w + 1, c++);
            }
            for (int i = 0; i < fields.Count; i++) Put(Cell(""), w + 1, c++);
        }
    }
    static string Fill(int c) => c == CalendarTool.Gray ? "#E4E6EA" : c == CalendarTool.Yellow ? "#FFF200" : "#FFFFFF";
    async void Import()
    {
        var top = TopLevel.GetTopLevel(this); if (top == null) return;
        var p = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "選擇行事曆設定檔", FileTypeFilter = new[] { new FilePickerFileType("行事曆設定（JSON）") { Patterns = new[] { "*.json" } } } });
        if (p.Count == 0 || p[0].TryGetLocalPath() is not { } path) return; await Load(path);
    }
    public async Task Load(string path)
    {
        try { _importing = true; _t.FromJson(await File.ReadAllTextAsync(path)); }
        catch (Exception e) when (e is UserError or IOException or UnauthorizedAccessException) { await Dialogs.Message(this, "無法匯入", e.Message); }
        finally { _importing = false; Build(); Edited?.Invoke(); }
    }
}
