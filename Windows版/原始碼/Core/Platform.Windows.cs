using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using SkiaSharp;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace ToolBox.Core;

/// <summary>只有 Windows 版使用的功能：文字辨識、HEIC 照片、開啟檔案和資料夾。</summary>
public static partial class Platform
{
    public static readonly string[] FontDirs = { Environment.GetFolderPath(Environment.SpecialFolder.Fonts), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts") };
    public const string OcrName = "使用 Windows 內建的文字辨識";

    /// <summary>用 Windows 的影像元件讀取 HEIC 等格式，方向會自動轉正；讀不了傳回 null。</summary>
    public static byte[]? ConvertImage(string path)
    {
        try
        {
            return Task.Run(async () =>
            {
                using var s = File.OpenRead(path).AsRandomAccessStream(); var d = await BitmapDecoder.CreateAsync(s);
                using var b = await d.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, new BitmapTransform(), ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
                using var o = new InMemoryRandomAccessStream(); var e = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, o); e.SetSoftwareBitmap(b); await e.FlushAsync();
                var buf = new byte[o.Size]; o.Seek(0); await o.ReadAsync(buf.AsBuffer(), (uint)o.Size, InputStreamOptions.None); return buf;
            }).GetAwaiter().GetResult();
        }
        catch { return null; }
    }

    static OcrEngine Engine()
    {
        var zh = OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l => l.LanguageTag.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase)) ?? OcrEngine.AvailableRecognizerLanguages.FirstOrDefault(l => l.LanguageTag is "zh-TW" or "zh-HK");
        return (zh != null ? OcrEngine.TryCreateFromLanguage(zh) : null) ?? OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new UserError("這台電腦沒有安裝文字辨識元件。\n請到 Windows「設定 → 時間與語言 → 語言」，在「中文（台灣）」的語言選項中安裝「光學字元辨識」。");
    }

    public static async Task<List<OcrLine>> Ocr(SKBitmap src)
    {
        var engine = Engine(); double k = Math.Min(1, (double)OcrEngine.MaxImageDimension / Math.Max(src.Width, src.Height));
        using var b = new SKBitmap(new SKImageInfo(Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k)), SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var c = new SKCanvas(b)) { c.Clear(SKColors.White); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; c.DrawBitmap(src, new SKRect(0, 0, b.Width, b.Height), p); }
        using var sb = SoftwareBitmap.CreateCopyFromBuffer(b.Bytes.AsBuffer(), BitmapPixelFormat.Bgra8, b.Width, b.Height, BitmapAlphaMode.Premultiplied);
        var r = await engine.RecognizeAsync(sb).AsTask().ConfigureAwait(false); var list = new List<OcrLine>();
        foreach (var l in r.Lines)
        {
            if (l.Words.Count == 0) continue; double x0 = l.Words.Min(w => w.BoundingRect.X), y0 = l.Words.Min(w => w.BoundingRect.Y), x1 = l.Words.Max(w => w.BoundingRect.Right), y1 = l.Words.Max(w => w.BoundingRect.Bottom);
            list.Add(new OcrLine(Join(l.Words.Select(w => w.Text)), x0 / k, y0 / k, (x1 - x0) / k, (y1 - y0) / k));
        }
        return list;
    }
    /// <summary>Windows 會把每個中文字當成一個詞，合併時中文之間不留空格。</summary>
    static string Join(IEnumerable<string> words) { var s = new StringBuilder(); foreach (var w in words) { if (w == "") continue; if (s.Length > 0 && s[^1] < 0x2E80 && w[0] < 0x2E80) s.Append(' '); s.Append(w); } return s.ToString(); }

    public static void Open(string path) => Try(() => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }));
    public static void Reveal(string path) => Try(() => Process.Start("explorer.exe", Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\""));
    static void Try(Action a) { try { a(); } catch { } }
}
