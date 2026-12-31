using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>網頁工具的畫面：打開網頁視窗。</summary>
public class WebPage : DockPanel
{
    readonly WebTool _t; readonly TextBlock _state = Ui.T("", "sub", 14);
    public WebPage(WebTool t, Action back)
    {
        _t = t; Margin = new Thickness(24, 16, 24, 18);
        var acts = Ui.Row(8, Ui.Heart(t), Ui.Btn("help-circle", null, () => Dialogs.Help((Window)TopLevel.GetTopLevel(this)!), "", "使用說明")); DockPanel.SetDock(acts, Dock.Right); var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; head.Children.Add(acts); head.Children.Add(Ui.Row(14, Ui.Btn("arrow-left", null, back, "", "回到工具列表"), Ui.Badge(t, 54), Ui.Col(1, Ui.T(t.Name, "h1", 24), Ui.T(t.Desc, "sub")))); SetDock(head, Dock.Top); Children.Add(head);
        var go = Ui.Btn("book-open", "打開筆記本生成工具", Open, "primary"); go.FontSize = 18; go.Padding = new Thickness(30, 14); go.HorizontalAlignment = HorizontalAlignment.Center;
        var about = Ui.T(t.About, "", 16); about.TextAlignment = Avalonia.Media.TextAlignment.Center; _state.TextAlignment = Avalonia.Media.TextAlignment.Center;
        var c = Ui.Col(18, new Sticker { Width = 130, Height = 118, Face = true, Cat = t.Cat }, about, go, _state); c.VerticalAlignment = VerticalAlignment.Center; c.HorizontalAlignment = HorizontalAlignment.Center; Children.Add(Ui.Card(c)); Open();
    }
    void Open()
    {
        try
        {
            var page = _t.Unpack();
            // 有 Chrome 或 Edge 就開成獨立視窗，否則用預設瀏覽器
            var app = new[] { "Google Chrome", "Microsoft Edge" }.FirstOrDefault(n => Directory.Exists($"/Applications/{n}.app"));
            if (app != null) { var p = new ProcessStartInfo("/usr/bin/open"); foreach (var a in new[] { "-na", app, "--args", "--app=" + new Uri(page).AbsoluteUri, "--start-maximized" }) p.ArgumentList.Add(a); Process.Start(p)?.Dispose(); } else Platform.Open(page);
            _state.Text = "已經打開了。如果沒看到，請看 Dock；關掉之後可以再按一次上面的按鈕。";
        }
        catch (Exception e) { ToolPage.Log(e); _state.Text = "打不開網頁：" + e.Message; }
    }
}
