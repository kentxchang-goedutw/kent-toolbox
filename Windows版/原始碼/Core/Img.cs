using BitMiracle.LibTiff.Classic;
using SkiaSharp;

namespace ToolBox.Core;

/// <summary>圖片讀取（含 TIFF、iPhone HEIC、照片方向）、輸出和掃描美化。</summary>
public static class Img
{
    public static readonly string[] Exts = { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".heif" };
    public static bool IsImage(string path) => Exts.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>讀出圖片（多頁 TIFF 會有多張），並依照片資訊轉正。</summary>
    public static List<SKBitmap> Load(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".tif" or ".tiff") return LoadTiff(path);
        var data = File.ReadAllBytes(path);
        var b = Decode(data);
        if (b == null && Platform.ConvertImage(path) is { } png) b = Decode(png);
        if (b == null) throw new UserError($"無法讀取圖片「{Path.GetFileName(path)}」。" + (ext is ".heic" or ".heif" ? "請先安裝 Windows 的「HEIF 影像延伸模組」，或把照片轉成 JPG。" : "檔案可能已損壞。"));
        return new() { b };
    }

    public static SKBitmap? Decode(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data));
        if (codec == null) return null;
        var bmp = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul));
        if (bmp == null) return null;
        return Orient(bmp, codec.EncodedOrigin);
    }

    static SKBitmap Orient(SKBitmap b, SKEncodedOrigin o)
    {
        if (o is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return b;
        bool swap = (int)o >= 5; int w = b.Width, h = b.Height;
        var r = new SKBitmap(new SKImageInfo(swap ? h : w, swap ? w : h, b.ColorType, b.AlphaType));
        using (var c = new SKCanvas(r))
        {
            c.Clear(SKColors.Transparent);
            var m = o switch
            {
                SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
                _ => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            };
            c.SetMatrix(m); c.DrawBitmap(b, 0, 0);
        }
        b.Dispose(); return r;
    }

    static List<SKBitmap> LoadTiff(string path)
    {
        Tiff.SetErrorHandler(new Quiet());
        using var t = Tiff.Open(path, "r") ?? throw new UserError($"無法讀取圖片「{Path.GetFileName(path)}」。");
        var list = new List<SKBitmap>();
        do
        {
            int w = t.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), h = t.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            var px = new int[w * h];
            if (!t.ReadRGBAImageOriented(w, h, px, Orientation.TOPLEFT)) continue;
            var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
            var c = new SKColor[px.Length];
            for (int i = 0; i < px.Length; i++) c[i] = new SKColor((byte)Tiff.GetR(px[i]), (byte)Tiff.GetG(px[i]), (byte)Tiff.GetB(px[i]));
            b.Pixels = c; list.Add(b);
        } while (t.ReadDirectory());
        if (list.Count == 0) throw new UserError($"無法讀取圖片「{Path.GetFileName(path)}」。");
        return list;
    }

    class Quiet : TiffErrorHandler
    {
        public override void ErrorHandler(Tiff tif, string method, string format, params object[] args) { }
        public override void WarningHandler(Tiff tif, string method, string format, params object[] args) { }
    }

    public static void SaveTiff(string path, IEnumerable<SKBitmap> pages, int dpi)
    {
        Tiff.SetErrorHandler(new Quiet());
        using var t = Tiff.Open(path, "w") ?? throw new UserError("無法建立 TIFF 檔。");
        foreach (var b in pages)
        {
            t.SetField(TiffTag.IMAGEWIDTH, b.Width); t.SetField(TiffTag.IMAGELENGTH, b.Height);
            t.SetField(TiffTag.BITSPERSAMPLE, 8); t.SetField(TiffTag.SAMPLESPERPIXEL, 3);
            t.SetField(TiffTag.PHOTOMETRIC, Photometric.RGB); t.SetField(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG);
            t.SetField(TiffTag.COMPRESSION, Compression.LZW); t.SetField(TiffTag.ROWSPERSTRIP, 64);
            t.SetField(TiffTag.XRESOLUTION, (double)dpi); t.SetField(TiffTag.YRESOLUTION, (double)dpi); t.SetField(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
            var src = b.Bytes; var row = new byte[b.Width * 3];
            for (int y = 0; y < b.Height; y++)
            {
                int s = y * b.RowBytes;
                for (int x = 0; x < b.Width; x++) { row[x * 3] = src[s + x * 4 + 2]; row[x * 3 + 1] = src[s + x * 4 + 1]; row[x * 3 + 2] = src[s + x * 4]; }
                t.WriteScanline(row, y);
            }
            t.WriteDirectory(); b.Dispose();
        }
    }

    public static byte[] Encode(SKBitmap b, string ext, int quality = 88)
    {
        if (ext == ".bmp") return Bmp(b);
        using var img = SKImage.FromBitmap(b);
        using var d = img.Encode(ext switch { ".jpg" => SKEncodedImageFormat.Jpeg, ".webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png }, quality)
            ?? throw new UserError("圖片太大，無法轉存，請降低解析度。");
        return d.ToArray();
    }

    static byte[] Bmp(SKBitmap b)
    {
        int stride = (b.Width * 3 + 3) & ~3, size = stride * b.Height;
        var o = new byte[54 + size]; using var ms = new MemoryStream(o); using var w = new BinaryWriter(ms);
        w.Write((byte)'B'); w.Write((byte)'M'); w.Write(o.Length); w.Write(0); w.Write(54);
        w.Write(40); w.Write(b.Width); w.Write(b.Height); w.Write((short)1); w.Write((short)24); w.Write(0); w.Write(size); w.Write(3780); w.Write(3780); w.Write(0L);
        var s = b.Bytes;
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++) Buffer.BlockCopy(s, y * b.RowBytes + x * 4, o, 54 + (b.Height - 1 - y) * stride + x * 3, 3);
        return o;
    }

    public static bool HasAlpha(SKBitmap b)
    {
        if (b.AlphaType == SKAlphaType.Opaque) return false;
        var s = b.Bytes; for (int i = 3; i < s.Length; i += 4) if (s[i] < 250) return true;
        return false;
    }

    public static SKBitmap Fit(SKBitmap b, int maxSide)
    {
        double k = (double)maxSide / Math.Max(b.Width, b.Height);
        if (k >= 1) return b.Copy();
        return b.Resize(new SKImageInfo(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), b.ColorType, b.AlphaType), SKFilterQuality.High);
    }

    public static SKBitmap Rotate(SKBitmap b, int deg)
    {
        deg = ((deg % 360) + 360) % 360; if (deg == 0) return b.Copy();
        bool s = deg != 180; var r = new SKBitmap(new SKImageInfo(s ? b.Height : b.Width, s ? b.Width : b.Height, b.ColorType, b.AlphaType));
        using var c = new SKCanvas(r); c.Clear(SKColors.Transparent);
        c.Translate(r.Width / 2f, r.Height / 2f); c.RotateDegrees(deg); c.Translate(-b.Width / 2f, -b.Height / 2f); c.DrawBitmap(b, 0, 0);
        return r;
    }

    /// <summary>
    /// 掃描美化。先估計每個位置的紙張底色，再把底色拉到白色，所以手機拍照的陰影也能去掉。
    /// mode：color 彩色去底、gray 灰階、bw 黑白清晰、onlygray 只轉灰階。strength 0–100。
    /// </summary>
    public static unsafe SKBitmap Enhance(SKBitmap src, string mode, int strength)
    {
        int w = src.Width, h = src.Height;
        using var s = src.ColorType == SKColorType.Bgra8888 ? src.Copy() : src.Copy(SKColorType.Bgra8888);
        var dst = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        byte* sp = (byte*)s.GetPixels(), dp = (byte*)dst.GetPixels(); int ss = s.RowBytes, ds = dst.RowBytes;
        if (mode == "onlygray")
        {
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                { byte* a = sp + y * ss + x * 4; byte* d = dp + y * ds + x * 4; byte v = (byte)((a[2] * 299 + a[1] * 587 + a[0] * 114) / 1000); d[0] = d[1] = d[2] = v; d[3] = 255; }
            return dst;
        }
        int cell = Math.Max(8, Math.Max(w, h) / 90), gw = (w + cell - 1) / cell, gh = (h + cell - 1) / cell;
        var bg = new float[3][];
        var hist = new int[256];
        for (int c = 0; c < 3; c++)
        {
            var g = new float[gw * gh];
            for (int gy = 0; gy < gh; gy++) for (int gx = 0; gx < gw; gx++)
                {
                    Array.Clear(hist); int n = 0;
                    for (int y = gy * cell; y < Math.Min(h, (gy + 1) * cell); y += 2) for (int x = gx * cell; x < Math.Min(w, (gx + 1) * cell); x += 2) { hist[sp[y * ss + x * 4 + c]]++; n++; }
                    int need = n / 8, v = 255; while (v > 0 && (need -= hist[v]) > 0) v--;
                    g[gy * gw + gx] = v;
                }
            // 取附近最亮的當底色，跨過文字和小圖，再平滑
            bg[c] = Blur(Dilate(g, gw, gh, 3), gw, gh, 3);
        }
        double k = Math.Clamp(strength, 0, 100) / 100.0;
        double white = 0.97 - 0.27 * k, black = mode == "bw" ? 0.25 + 0.25 * k : 0.05 + 0.2 * k;
        var lut = new byte[1024];
        for (int i = 0; i < 1024; i++)
        {
            double v = Math.Clamp((i / 1023.0 * 1.25 - black) / (white - black), 0, 1);
            if (mode == "bw") v = v * v * (3 - 2 * v);
            lut[i] = (byte)(v * 255 + 0.5);
        }
        Parallel.For(0, h, y =>
        {
            float fy = Math.Clamp((y + 0.5f) / cell - 0.5f, 0, gh - 1); int y0 = (int)fy, y1 = Math.Min(gh - 1, y0 + 1); float ty = fy - y0;
            for (int x = 0; x < w; x++)
            {
                float fx = Math.Clamp((x + 0.5f) / cell - 0.5f, 0, gw - 1); int x0 = (int)fx, x1 = Math.Min(gw - 1, x0 + 1); float tx = fx - x0;
                byte* a = sp + y * ss + x * 4; byte* d = dp + y * ds + x * 4;
                float B(int c) { var g = bg[c]; float t = g[y0 * gw + x0] * (1 - tx) + g[y0 * gw + x1] * tx, u = g[y1 * gw + x0] * (1 - tx) + g[y1 * gw + x1] * tx; return Math.Max(50, t * (1 - ty) + u * ty); }
                if (mode == "color")
                    for (int c = 0; c < 3; c++) d[c] = lut[Math.Min(1023, (int)(a[c] / B(c) / 1.25f * 1023))];
                else
                {
                    float r = (a[2] / B(2) * 0.299f + a[1] / B(1) * 0.587f + a[0] / B(0) * 0.114f);
                    d[0] = d[1] = d[2] = lut[Math.Min(1023, (int)(r / 1.25f * 1023))];
                }
                d[3] = 255;
            }
        });
        return dst;
    }

    static float[] Dilate(float[] g, int w, int h, int r)
    {
        var o = new float[g.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float m = 0; for (int j = Math.Max(0, y - r); j <= Math.Min(h - 1, y + r); j++) for (int i = Math.Max(0, x - r); i <= Math.Min(w - 1, x + r); i++) m = Math.Max(m, g[j * w + i]);
                o[y * w + x] = m;
            }
        return o;
    }
    static float[] Blur(float[] g, int w, int h, int r)
    {
        var o = new float[g.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float m = 0; int n = 0; for (int j = Math.Max(0, y - r); j <= Math.Min(h - 1, y + r); j++) for (int i = Math.Max(0, x - r); i <= Math.Min(w - 1, x + r); i++) { m += g[j * w + i]; n++; }
                o[y * w + x] = m / n;
            }
        return o;
    }

    /// <summary>找出有內容的範圍（0–1）。空白頁傳回整頁。</summary>
    public static (double L, double T, double R, double B) ContentBox(SKBitmap b)
    {
        var s = b.Bytes; int w = b.Width, h = b.Height, l = w, t = h, r = -1, bo = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * b.RowBytes + x * 4;
                if (s[i] < 235 || s[i + 1] < 235 || s[i + 2] < 235) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); bo = Math.Max(bo, y); }
            }
        return r < 0 ? (0, 0, 1, 1) : ((double)l / w, (double)t / h, (r + 1.0) / w, (bo + 1.0) / h);
    }
}
