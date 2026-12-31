using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.Tools;
using SkiaSharp;

namespace ToolBox.UI;

public static class Dialogs
{
    static Window Win(string title, Control body, double w)
    {
        return new Window { Title = title, Content = new Border { Padding = new Thickness(24), Child = body }, Width = w, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, ShowInTaskbar = false };
    }
    static Window Owner(Visual v) => (Window)TopLevel.GetTopLevel(v)!;
    static StackPanel Buttons(params Control[] c) { var r = Ui.Row(10, c); r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 16, 0, 0); return r; }

    public static async Task Message(Visual v, string title, string text) { Window w = null!; var ok = Ui.Btn(null, "知道了", () => w.Close(), "primary"); ok.IsDefault = ok.IsCancel = true; w = Win(title, Ui.Col(10, Ui.Row(12, new Sticker { Width = 54, Height = 54, Face = true, Cat = Cat.教學 }, Ui.T(title, "h2")), new ScrollViewer { Content = Ui.T(text), MaxHeight = 460 }, Buttons(ok)), 440); await w.ShowDialog(Owner(v)); }

    public static async Task<bool> Ask(Visual v, string title, string text, string yes) { bool r = false; Window w = null!; var ok = Ui.Btn(null, yes, () => { r = true; w.Close(); }, "primary"); ok.IsDefault = true; var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true; w = Win(title, Ui.Col(10, Ui.Row(12, new Sticker { Width = 54, Height = 54, Face = true, Cat = Cat.影片 }, Ui.T(title, "h2")), Ui.T(text), Buttons(no, ok)), 460); await w.ShowDialog(Owner(v)); return r; }

    /// <summary>三個選擇：1 是、2 否、0 取消。</summary>
    public static async Task<int> Ask3(Visual v, string title, string text, string yes, string no) { int r = 0; Window w = null!; var a = Ui.Btn(null, yes, () => { r = 1; w.Close(); }, "primary"); a.IsDefault = true; var b = Ui.Btn(null, no, () => { r = 2; w.Close(); }); var c = Ui.Btn(null, "取消", () => w.Close()); c.IsCancel = true; w = Win(title, Ui.Col(10, Ui.Row(12, new Sticker { Width = 54, Height = 54, Face = true, Cat = Cat.影片 }, Ui.T(title, "h2")), Ui.T(text), Buttons(c, b, a)), 460); await w.ShowDialog(Owner(v)); return r; }

    /// <summary>把編輯畫面放進另一個視窗，按「完成」傳回 true。</summary>
    public static async Task<bool> Host(Visual v, string title, Control c)
    {
        bool r = false; Window w = null!; var ok = Ui.Btn(null, "完成", () => { r = true; w.Close(); }, "primary"); var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true; var d = new DockPanel(); var b = Buttons(no, ok); DockPanel.SetDock(b, Dock.Bottom); d.Children.Add(b); d.Children.Add(c); var o = Owner(v);
        w = new Window { Title = title, Content = new Border { Padding = new Thickness(20), Child = d }, Width = Math.Min(980, o.Width), Height = Math.Min(720, o.Height), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, ShowInTaskbar = false, Icon = o.Icon }; await w.ShowDialog(o); return r;
    }

    public static readonly FilePickerFileType WorkType = new("工作檔") { Patterns = new[] { "*" + WorkFile.Ext } };
    /// <summary>第一次存工作檔時，選擇要不要連同檔案一起存。取消傳回 null。</summary>
    public static async Task<bool?> SaveWork(Visual v, WorkFile f, Tool t, bool on)
    {
        bool? r = null; Window w = null!; var box = new CheckBox { Content = $"把用到的 {f.Optional} 個檔案一起存進去（{Units.Size(f.Size)}）", IsChecked = on || f.MustEmbed, IsEnabled = !f.MustEmbed }; var tip = Ui.T("", "sub", 13.5); void Say() => tip.Text = box.IsChecked == true ? "帶到別台電腦、原檔移動或刪除，都能打開修改。" : "工作檔很小，但只記住檔案的位置。原檔移動或刪除後，要自己重新指定。"; box.IsCheckedChanged += (_, _) => Say(); Say();
        var c = Ui.Col(12, Ui.Row(12, new Sticker { Width = 54, Height = 54, Face = true, Cat = t.Cat }, Ui.T("存成工作檔", "h2")), Ui.T("工作檔會記住檔案、設定和編輯內容，之後打開就能接著改。")); if (f.Optional > 0) { c.Children.Add(box); c.Children.Add(tip); }
        if (WorkFile.Sensitive(t)) c.Children.Add(new Border { Background = Ui.B("#FFE9EE"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10), Child = Ui.T(t.Id == "cover" ? "工作檔裡有答案，請自己留著，不要傳給學生。" : "工作檔裡有還沒遮住的內容，請自己留著，不要傳給別人。", "", 14) });
        var ok = Ui.Btn(null, "選擇存檔位置", () => { r = box.IsChecked == true; w.Close(); }, "primary"); ok.IsDefault = true; var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true; c.Children.Add(Buttons(no, ok)); w = Win("存成工作檔", c, 480); await w.ShowDialog(Owner(v)); return r;
    }

    public static async Task<string?> Password(Visual v, string file, string text)
    {
        string? res = null; Window w = null!; var box = new TextBox { PasswordChar = '●', Watermark = "輸入密碼" }; var ok = Ui.Btn(null, "開啟", () => { res = box.Text ?? ""; w.Close(); }, "primary"); ok.IsDefault = true; var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true;
        w = Win("需要密碼", Ui.Col(10, Ui.Row(12, new Sticker { Width = 54, Height = 54, Face = true, Cat = Cat.檢查 }, Ui.T(file, "h2")), Ui.T(text), box, Buttons(no, ok)), 440); w.Opened += (_, _) => box.Focus(); await w.ShowDialog(Owner(v)); return res;
    }

    public static async Task<(string Text, string Color)?> Stamp(Visual v)
    {
        (string, string)? res = null; Window w = null!; string color = "#D64550"; var box = new TextBox { Text = "", Watermark = "印章上的字，例如：已閱" }; var ok = Ui.Btn(null, "使用這個印章", () => { if (!string.IsNullOrWhiteSpace(box.Text)) res = (box.Text.Trim(), color); w.Close(); }, "primary"); ok.IsDefault = true; var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true;
        w = Win("自訂印章", Ui.Col(10, Ui.T("自訂印章", "h2"), box, Ui.T("顏色", "label"), OptionPanel.Colors(color, c => color = c), Buttons(no, ok)), 420); w.Opened += (_, _) => box.Focus(); await w.ShowDialog(Owner(v)); return res;
    }

    /// <summary>手寫簽名板，回傳去掉空白的透明 PNG。</summary>
    public static async Task<byte[]?> Signature(Visual v)
    {
        byte[]? res = null; Window w = null!; var pad = new Pad { Height = 240 }; string color = "#1B2A6B"; var save = Ui.Btn(null, "使用這個簽名", () => { res = pad.Png(); w.Close(); }, "primary"); var no = Ui.Btn(null, "取消", () => w.Close()); no.IsCancel = true;
        var cols = new WrapPanel(); foreach (var (h, n) in new[] { ("#1B2A6B", "藍"), ("#222222", "黑"), ("#C8303C", "紅") }) cols.Children.Add(Ui.Btn(null, n + "筆", () => { color = h; pad.Color = h; pad.InvalidateVisual(); })); foreach (Control c in cols.Children) c.Margin = new Thickness(0, 0, 8, 0); cols.Children.Add(Ui.Btn("eraser", "重寫", () => { pad.Strokes.Clear(); pad.InvalidateVisual(); }));
        w = Win("手寫簽名", Ui.Col(12, Ui.T("在框內用滑鼠、觸控板或手寫筆簽名", "h2"), new Border { Child = pad, CornerRadius = new CornerRadius(16), ClipToBounds = true, BorderBrush = Ui.Line, BorderThickness = new Thickness(2) }, cols, Buttons(no, save)), 640); await w.ShowDialog(Owner(v)); return res;
    }
    class Pad : Control
    {
        public readonly List<List<(Point P, double W)>> Strokes = new(); public string Color = "#1B2A6B"; bool _down;
        public Pad() { Cursor = new Cursor(StandardCursorType.Cross); }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { _down = true; Strokes.Add(new() { (e.GetPosition(this), 4.5) }); e.Pointer.Capture(this); InvalidateVisual(); }
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (!_down) return; foreach (var pt in e.GetIntermediatePoints(this)) { var s = Strokes[^1]; var (last, lw) = s[^1]; double d = Point.Distance(last, pt.Position); if (d < 1.5) continue; s.Add((pt.Position, lw * 0.75 + Math.Clamp(6.4 - d * 0.1, 3.4, 6.4) * 0.25)); } InvalidateVisual();
        }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) => _down = false;
        public override void Render(DrawingContext c)
        {
            c.FillRectangle(Ui.B("#FBFCFF"), new Rect(Bounds.Size)); c.DrawLine(new Pen(Ui.Line, 1.5, DashStyle.Dash), new Point(30, Bounds.Height * 0.76), new Point(Bounds.Width - 30, Bounds.Height * 0.76)); var b = Ui.B(Color);
            foreach (var s in Strokes) for (int i = 0; i < s.Count; i++) { c.DrawEllipse(b, null, s[i].P, s[i].W / 2, s[i].W / 2); if (i > 0) c.DrawLine(new Pen(b, (s[i].W + s[i - 1].W) / 2, lineCap: PenLineCap.Round), s[i - 1].P, s[i].P); }
        }
        public byte[]? Png()
        {
            var all = Strokes.SelectMany(s => s).ToList(); if (all.Count < 3) return null; double x0 = all.Min(p => p.P.X) - 6, y0 = all.Min(p => p.P.Y) - 6, x1 = all.Max(p => p.P.X) + 6, y1 = all.Max(p => p.P.Y) + 6; const float k = 3;
            using var bmp = new SKBitmap(new SKImageInfo(Math.Max(1, (int)((x1 - x0) * k)), Math.Max(1, (int)((y1 - y0) * k)), SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(bmp); c.Clear(SKColors.Transparent); c.Scale(k); c.Translate(-(float)x0, -(float)y0); using var p = new SKPaint { Color = SKColor.Parse(Color), IsAntialias = true, StrokeCap = SKStrokeCap.Round };
            foreach (var s in Strokes) for (int i = 0; i < s.Count; i++) { c.DrawCircle((float)s[i].P.X, (float)s[i].P.Y, (float)s[i].W / 2, p); if (i > 0) { p.StrokeWidth = (float)(s[i].W + s[i - 1].W) / 2; c.DrawLine((float)s[i - 1].P.X, (float)s[i - 1].P.Y, (float)s[i].P.X, (float)s[i].P.Y, p); } } c.Flush(); return Img.Encode(bmp, ".png");
        }
    }

    public static void Help(Window owner)
    {
        (string, string)[] items =
        {
            ("三個步驟就完成", "① 把檔案拖進視窗。② 在左邊調整設定，右邊會自動更新預覽。③ 確認結果後按「輸出檔案」。原本的檔案不會被更動。"),
            ("最近使用和我的最愛", "首頁最上面會列出最近開過的 5 個工具。按工具右上角的愛心，就能把常用的工具放進「我的最愛」；在最愛的工具上按右鍵，可以往前或往後移。"),
            ("預覽就是成品", "預覽和輸出用同一套程式產生。辨識文字、掃描美化等比較慢的工具，會先預覽前 5 頁，輸出時才處理全部。"),
            ("剪影片、剪聲音", "在時間軸上拖曳就能框出片段，拉邊緣可以調整。空白鍵播放，左右鍵移動一格，滾輪放大。框好後按「預覽結果」。"),
            ("存檔，之後再修改", "成果影片、成果冊、簽名、剪接、字幕、考試時鐘等 40 個工具，右上角有「存檔」。存成工作檔（.gbox）後，在首頁按「開啟工作檔」或把工作檔拖進視窗，就能接著改。勾選「一起存進去」，換電腦也能打開。工作檔不會存 PDF 的密碼。"),
            ("成果影片製作", "放入照片和影片，拖曳縮圖排順序，點一張就能加說明文字、改秒數、轉正或裁切。音樂可以不放。「影像長度優先」會讓音樂配合影片淡入淡出，「音樂長度優先」會自動分配每張照片的秒數，和音樂一起結束。"),
            ("講義變教學影片", "放入 PDF、圖片或 ZIP，逐頁匯入聲音、錄音或用電腦朗讀，也可以整本配背景音樂。輸出 MP4 影片和網頁有聲書（.html）。"),
            ("節奏打點做字幕", "按空白鍵開始播放，台詞開始時按一下，再按一下接下一句，按 S 只收尾。連點兩下某一句可從那裡重打。"),
            ("行事曆架構生成", "填標題、開始日期和週數，欄位一行一個。按日期換顏色，下載成 Word，也能出 PDF；網頁版的 JSON 設定檔可以匯入。"),
            ("影片預覽", "影片會先預覽一小段，輸出時才處理完整影片。想先看完整結果，按「預覽全部」。"),
            ("語音辨識", "「錄音轉逐字稿」和「影片自動上字幕」第一次使用要下載辨識檔（180 或 550 MB），之後不用網路。錄音不會上傳。人名和數字請自己核對。"),
            ("一次處理很多檔案", "大部分工具都能一次放很多份檔案，設定只要做一次。"),
            ("頁碼寫法", "1-3, 5 代表第 1 到 3 頁和第 5 頁。8- 代表第 8 頁到最後。也可以寫「奇數」或「偶數」。"),
            ("有密碼的檔案", "放進來時會請你輸入密碼。忘記的密碼無法破解。"),
            ("資料安全", "所有處理都在這台電腦完成，不會上傳檔案。除了下載辨識檔，沒有網路也能使用。"),
            ("使用的字型和元件", "字型：jf open 粉圓、思源黑體、芫荽、注音芫荽（SIL OFL 1.1）。元件：FFmpeg（GPL）、Whisper、MODNet、YuNet、ONNX Runtime、OpenCC、QRCoder、PDFium、PDFsharp、Avalonia、SkiaSharp、LibTiff.NET、Markdig、Material Design Icons。完整列表在 README 旁的「授權資訊.md」。"),
        };
        var s = new StackPanel { Spacing = 12 }; s.Children.Add(Ui.Row(12, new Sticker { Width = 64, Height = 64, Face = true, Cat = Cat.教學 }, Ui.Col(2, Ui.T("剛好全能工具箱 使用說明", "h1"), Ui.T($"版本 {typeof(Dialogs).Assembly.GetName().Version!.ToString(3)}　Made by 阿剛老師", "sub")))); foreach (var (t, b) in items) s.Children.Add(Ui.Col(3, Ui.T(t, "h2", 16), Ui.T(b)));
        new Window { Title = "使用說明", Width = 620, Height = 640, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Content = new ScrollViewer { Content = new Border { Padding = new Thickness(28), Child = s } } }.Show(owner);
    }
}
