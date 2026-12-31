using PdfSharp.Drawing;
using QRCoder;
using SkiaSharp;
using ToolBox.Core;

namespace ToolBox.Tools;

public class QrTool : Tool
{
    readonly Choice kind, output, per, fmt, sec; readonly Text lines, ssid, pw; readonly ColorOpt color; readonly FileOpt logo; readonly Check label, round; readonly Num size;
    public QrTool()
    {
        Id = "qr"; Name = "QR Code 產生器"; Cat = Cat.小幫手; Icon = "qrcode"; Input = In.None; Desc = "一次做很多個，可以加校徽"; Keys = "qrcode 二維碼 網址 表單 wifi 無線網路 掃描 行動條碼"; Tip = "輸出後請先用手機掃過一次，再大量列印。";
        kind = Add(new Choice("內容", "網址或文字", "WiFi 連線")); lines = Add(new Text("網址或文字", "學校網站, https://www.example.edu.tw", 6) { Hint = "一行做一個。要加名稱時，寫成「名稱, 網址」", When = () => kind.V[0] == '網' }); ssid = Add(new Text("WiFi 名稱") { When = Wifi }); pw = Add(new Text("WiFi 密碼") { When = Wifi, NoSave = true }); sec = Add(new Choice("加密方式", "WPA／WPA2／WPA3", "沒有密碼") { When = Wifi });
        output = Add(new Choice("輸出成", "圖片", "A4 排列（PDF）")); per = Add(new Choice("每頁幾個", "12", "1", "2", "6", "20", "30") { When = Pdf_ }); fmt = Add(new Choice("圖片格式", "PNG", "JPG") { When = () => !Pdf_() }); size = Add(new Num("圖片大小", 1000, 200, 4000, 100, "像素") { When = () => !Pdf_() }); label = Add(new Check("下方印出名稱", true)); color = Add(new ColorOpt("顏色", "#333333")); round = Add(new Check("圓點造型")); logo = Add(new FileOpt("中間放校徽（可不放）"));
    }
    bool Wifi() => kind.V[0] == 'W'; bool Pdf_() => output.V[0] == 'A';
    List<(string Name, string Data)> Items()
    {
        if (Wifi()) { static string E(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"([\\;,:""])", @"\$1"); return ssid.V.Trim() == "" ? new() : new() { ("WiFi：" + ssid.V.Trim(), sec.V[0] == '沒' ? $"WIFI:T:nopass;S:{E(ssid.V.Trim())};;" : $"WIFI:T:WPA;S:{E(ssid.V.Trim())};P:{E(pw.V)};;") }; }
        return lines.Rows.Select(l => { var m = System.Text.RegularExpressions.Regex.Match(l, @"^(.*?)\s*[,，\t]\s*(.+)$"); if (m.Success && !System.Text.RegularExpressions.Regex.IsMatch(m.Groups[1].Value, @"^\w+://") && m.Groups[1].Value != "") return (m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim()); return ("", l); }).ToList();
    }
    public override string? NotReady(List<InputFile> f) => Items().Count == 0 ? (Wifi() ? "請輸入 WiFi 名稱。" : "請輸入網址或文字，一行一個。") : null;
    public override void Run(Job job)
    {
        var it = Items(); var hex = color.V; if (Lum(hex) > 150) job.Notes.Add("⚠ 顏色太淡，手機可能掃不到，建議選深一點的顏色。"); SKBitmap? lg = logo.V != null ? Img.Load(logo.V)[0] : null; int i = 0; if (it.Any(x => System.Text.Encoding.UTF8.GetByteCount(x.Data) > 1200)) throw new UserError("有一行文字太長，QR Code 放不下。請縮短內容，或改放網址。");
        try
        {
            if (!Pdf_()) { foreach (var (n, d) in it) { job.Step(i++, it.Count, n); string b = it.Count == 1 ? (n == "" ? "QRCode" : n) : $"{i:00}_{(n == "" ? "QRCode" : n)}"; using var o = Draw(d, label.V ? n : "", size.I, lg); job.Write(b + "." + fmt.V.ToLowerInvariant(), Img.Encode(o, "." + fmt.V.ToLowerInvariant(), 95)); } }
            else
            {
                int np = int.Parse(per.V); (int c, int r) = np switch { 1 => (1, 1), 2 => (1, 2), 6 => (2, 3), 12 => (3, 4), 20 => (4, 5), _ => (5, 6) }; var (pw, ph) = Paper.Pt("A4"); double mg = Paper.Mm(10), cw = (pw - mg * 2) / c, ch = (ph - mg * 2) / r; using var doc = Pdf.New();
                foreach (var page in it.Chunk(np)) { using var g = XGraphics.FromPdfPage(Pdf.AddPage(doc, pw, ph)); int k = 0; foreach (var (n, d) in page) { job.Step(i++, it.Count, n); double x = mg + k % c * cw, y = mg + k / c * ch, cap = label.V && n != "" ? Math.Min(40, ch * 0.16) : 0, s = Math.Min(cw, ch - cap) * 0.88; if (np == 1) s = Math.Min(s, Paper.Mm(140)); k++; using var b = Draw(d, "", 1200, lg); using var im = Pdf.Image(Img.Encode(b, ".png")); g.DrawImage(im, x + (cw - s) / 2, y + (ch - cap - s) / 2, s, s); if (cap > 0) Txt.Box(g, n, Fonts.Round, Math.Clamp(ch * 0.07, 9, 30), XBrushes.Black, new XRect(x + 4, y + (ch - cap - s) / 2 + s, cw - 8, cap), 1); if (np > 1) g.DrawRectangle(new XPen(XColor.FromArgb(205, 205, 210), 0.5) { DashStyle = XDashStyle.Dash }, x, y, cw, ch); } }
                job.Write("QRCode.pdf", Pdf.Bytes(doc));
            }
        }
        finally { lg?.Dispose(); } job.Notes.Add($"共 {it.Count} 個");
    }
    static bool Utf(string s) => s.Any(c => c > 127); static double Lum(string h) { var c = SKColor.Parse(h); return c.Red * 0.299 + c.Green * 0.587 + c.Blue * 0.114; }
    SKBitmap Draw(string data, string cap, int px, SKBitmap? lg)
    {
        using var g = new QRCodeGenerator(); using var q = g.CreateQrCode(data, lg != null ? QRCodeGenerator.ECCLevel.H : QRCodeGenerator.ECCLevel.M, forceUtf8: Utf(data)); var m = q.ModuleMatrix; int n = m.Count; using var tp = new SKPaint { Typeface = Fonts.Face(Fonts.Round), IsAntialias = true, TextAlign = SKTextAlign.Center, Color = SKColor.Parse("#333333"), TextSize = px * 0.075f }; int th = 0; if (cap != "") { while (tp.MeasureText(cap) > px * 0.94f && tp.TextSize > 8) tp.TextSize *= 0.95f; th = (int)(px * 0.1); }
        var o = new SKBitmap(new SKImageInfo(px, px + th, SKColorType.Bgra8888, SKAlphaType.Opaque)); using var c = new SKCanvas(o); c.Clear(SKColors.White); float s = (float)px / n; using var p = new SKPaint { Color = SKColor.Parse(color.V), IsAntialias = round.V }; bool Eye(int y, int x) { int a = 4, b = n - 4 - 7; return y >= a && y < a + 7 && (x >= a && x < a + 7 || x >= b && x < b + 7) || y >= b && y < b + 7 && x >= a && x < a + 7; }
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (m[y][x] && !(round.V && Eye(y, x))) { if (round.V) c.DrawCircle((x + 0.5f) * s, (y + 0.5f) * s, s * 0.46f, p); else c.DrawRect(new SKRect(MathF.Round(x * s), MathF.Round(y * s), MathF.Round((x + 1) * s), MathF.Round((y + 1) * s)), p); }
        if (round.V) foreach (var (ey, ex) in new[] { (4, 4), (4, n - 11), (n - 11, 4) }) { var r = SKRect.Create(ex * s, ey * s, 7 * s, 7 * s); c.DrawRoundRect(r, s * 2, s * 2, p); p.Color = SKColors.White; r.Inflate(-s, -s); c.DrawRoundRect(r, s * 1.4f, s * 1.4f, p); p.Color = SKColor.Parse(color.V); r.Inflate(-s, -s); c.DrawRoundRect(r, s, s, p); }
        if (lg != null) { float z = px * 0.2f, k = Math.Min(z / lg.Width, z / lg.Height), w = lg.Width * k, h = lg.Height * k; using var wp = new SKPaint { Color = SKColors.White, IsAntialias = true }; var bx = SKRect.Create((px - w) / 2 - px * 0.018f, (px - h) / 2 - px * 0.018f, w + px * 0.036f, h + px * 0.036f); c.DrawRoundRect(bx, px * 0.02f, px * 0.02f, wp); using var hp = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true }; c.DrawBitmap(lg, SKRect.Create((px - w) / 2, (px - h) / 2, w, h), hp); }
        if (cap != "") c.DrawText(cap, px / 2f, px + th * 0.35f, tp); c.Flush(); return o;
    }
}

/// <summary>倒數計時和考試時鐘有自己的畫面（UI/ClockPage），這裡只負責列在首頁。</summary>
public class ClockTool : Tool
{
    public readonly Choice Mode, Bell; public readonly Num Min, Sec, Warn; public readonly Text Msg, Plan, Rules; public readonly Check Dark;
    public ClockTool()
    {
        Mode = Add(new Choice("模式", "倒數計時", "考試時鐘")); bool T() => Mode.V[0] == '倒'; Min = Add(new Num("分鐘", 5, 0, 600, 1, "分") { When = T }); Sec = Add(new Num("秒", 0, 0, 59, 5, "秒") { When = T }); Msg = Add(new Text("上方文字", "小組討論") { When = T });
        Plan = Add(new Text("考試時間表", "國語 08:40-09:20\n數學 09:30-10:10\n社會 10:30-11:10", 6) { When = () => !T(), Hint = "一行一節，寫成「科目 開始-結束」" }); Rules = Add(new Text("提醒事項", "請寫上班級、座號、姓名\n手機請關機，放在書包裡", 4) { When = () => !T() }); Warn = Add(new Num("結束前提醒", 5, 0, 30, 1, "分鐘") { When = () => !T(), Hint = "時間到會變色並響鈴，0 是不提醒" });
        Bell = Add(new Choice("鈴聲", "叮咚聲", "上課鐘聲", "靜音") { Segments = false }); Dark = Add(new Check("深色畫面")); Id = "clock"; Name = "倒數計時、考試時鐘"; Cat = Cat.小幫手; Icon = "timer-outline"; Input = In.None; Desc = "投影用的大字時鐘，時間到有鈴聲"; Keys = "計時器 倒數 考試 時鐘 鬧鐘 鈴聲 段考 監考 全螢幕 番茄鐘"; EditorKind = "clock";
    }
    public override void Run(Job job) => throw new UserError("這個工具不需要輸出檔案。");
}
