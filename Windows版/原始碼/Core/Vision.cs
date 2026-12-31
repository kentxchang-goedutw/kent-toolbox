using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace ToolBox.Core;

/// <summary>人像去背和找臉。模型都內附，在自己的電腦上執行。</summary>
public static unsafe class Vision
{
    static InferenceSession? _matte, _face; static readonly object Lock = new();
    static InferenceSession Load(ref InferenceSession? s, string res)
    {
        lock (Lock)
        {
            if (s != null) return s; try { Platform.LoadNative(); using var r = typeof(Vision).Assembly.GetManifestResourceStream(res)!; var b = new byte[r.Length]; r.ReadExactly(b); var o = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR }; return s = new InferenceSession(b, o); }
            catch (Exception e) when (e is not UserError) { throw new UserError("這台電腦無法啟動影像辨識。\n" + (e.InnerException ?? e).Message); }
        }
    }
    static SKBitmap Bgra(SKBitmap b, int w, int h) { var o = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque)); using var c = new SKCanvas(o); c.Clear(SKColors.White); using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; c.DrawBitmap(b, new SKRect(0, 0, w, h), p); c.Flush(); return o; }

    /// <summary>算出人像的遮罩，再把背景變透明。soft 是邊緣收縮程度 0–100。</summary>
    public static SKBitmap Cutout(SKBitmap src, int shrink)
    {
        var s = Load(ref _matte, "modnet.onnx"); double k = 512.0 / Math.Min(src.Width, src.Height); int w = Math.Clamp((int)Math.Round(src.Width * k / 32) * 32, 32, 1536), h = Math.Clamp((int)Math.Round(src.Height * k / 32) * 32, 32, 1536); var t = new DenseTensor<float>(new[] { 1, 3, h, w });
        using (var b = Bgra(src, w, h)) { byte* p = (byte*)b.GetPixels(); for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { byte* q = p + y * b.RowBytes + x * 4; for (int c = 0; c < 3; c++) t[0, c, y, x] = q[2 - c] / 127.5f - 1; } }
        float[] a; using (var r = s.Run(new[] { NamedOnnxValue.CreateFromTensor(s.InputMetadata.Keys.First(), t) })) a = r.First().AsEnumerable<float>().ToArray(); double lo = 0.04 + shrink / 100.0 * 0.6, hi = Math.Max(lo + 0.12, 0.96);
        using var m = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque)); byte* mp = (byte*)m.GetPixels(); for (int i = 0; i < a.Length; i++) { double v = Math.Clamp((a[i] - lo) / (hi - lo), 0, 1); byte g = (byte)(v * 255); int o = i / w * m.RowBytes + i % w * 4; mp[o] = mp[o + 1] = mp[o + 2] = g; mp[o + 3] = 255; }
        int W = src.Width, H = src.Height; using var big = Bgra(m, W, H); using var img = Bgra(src, W, H); using var fg = Spread(img, big); var dst = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        // 半透明的髮絲邊緣改用人像本身的顏色，換背景時才不會有一圈舊背景
        nint ip = img.GetPixels(), bp = big.GetPixels(), fp = fg.GetPixels(), dp = dst.GetPixels(); int ir = img.RowBytes, br = big.RowBytes, fr = fg.RowBytes, dr = dst.RowBytes;
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { byte* i = (byte*)ip + y * ir + x * 4, f = (byte*)fp + y * fr + x * 4, d = (byte*)dp + y * dr + x * 4; int al = ((byte*)bp + y * br + x * 4)[0]; int e = Math.Clamp((al - 128) * 2, 0, 255); for (int c = 0; c < 3; c++) d[c] = (byte)((i[c] * e + f[c] * (255 - e)) / 255); d[3] = (byte)al; } });
        var pre = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(pre)) { c.Clear(SKColors.Transparent); c.DrawBitmap(dst, 0, 0); } dst.Dispose(); return pre;
    }
    /// <summary>把人像的顏色往外延伸，得到邊緣該有的顏色。</summary>
    static SKBitmap Spread(SKBitmap img, SKBitmap mask)
    {
        double k = Math.Min(1, 400.0 / Math.Max(img.Width, img.Height)); int w = Math.Max(1, (int)(img.Width * k)), h = Math.Max(1, (int)(img.Height * k)); using var a = Bgra(img, w, h); using var m = Bgra(mask, w, h); byte* ap = (byte*)a.GetPixels(), mp = (byte*)m.GetPixels(); var v = new float[w * h, 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float q = (mp + y * m.RowBytes + x * 4)[0] / 255f; q = q > 0.93f ? 1 : 0; byte* p = ap + y * a.RowBytes + x * 4; for (int c = 0; c < 3; c++) v[y * w + x, c] = p[c] * q; v[y * w + x, 3] = q; }
        const int R = 6; for (int pass = 0; pass < 2; pass++) { v = Box(v, w, h, R, true); v = Box(v, w, h, R, false); } for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { float q = v[y * w + x, 3]; if (q < 1e-4) continue; byte* p = ap + y * a.RowBytes + x * 4; for (int c = 0; c < 3; c++) p[c] = (byte)Math.Clamp(v[y * w + x, c] / q, 0, 255); }
        return Bgra(a, img.Width, img.Height);
    }
    static float[,] Box(float[,] s, int w, int h, int r, bool hor)
    {
        var o = new float[w * h, 4]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int d = -r; d <= r; d++) { int xx = hor ? x + d : x, yy = hor ? y : y + d; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue; for (int c = 0; c < 4; c++) o[y * w + x, c] += s[yy * w + xx, c]; } return o;
    }

    /// <summary>找出照片裡的臉（像素座標）。大合照會放大分區再找一次，遠處的小臉也找得到。</summary>
    public static List<SKRect> Faces(SKBitmap src, float min = 0.6f)
    {
        var s = Load(ref _face, "yunet.onnx"); var all = new List<(SKRect R, float S, bool Cut)>(); Scan(new SKRectI(0, 0, src.Width, src.Height)); int side = Math.Max(src.Width, src.Height);
        foreach (int n in new[] { 2, 4 }) { if (side < 640 * n * 0.9) break; double tw = (double)src.Width / n, th = (double)src.Height / n; if (n == 4 && side < 2500) break; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) Scan(new SKRectI((int)Math.Max(0, (i - 0.15) * tw), (int)Math.Max(0, (j - 0.15) * th), (int)Math.Min(src.Width, (i + 1.15) * tw), (int)Math.Min(src.Height, (j + 1.15) * th))); }
        // 碰到分區邊界的框可能只有半張臉，排在完整的框後面；和完整的臉重疊就不要
        var o = new List<SKRect>(); foreach (var (r, _, cut) in all.OrderBy(x => x.Cut).ThenByDescending(x => x.S)) if (!o.Any(q => Over(q, r) > (cut ? 0.2 : 0.35))) o.Add(r); return o;
        static double Over(SKRect a, SKRect b) { float w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top); return w <= 0 || h <= 0 ? 0 : w * h / Math.Min(a.Width * a.Height, b.Width * b.Height); }
        void Scan(SKRectI z)
        {
            const int N = 640; float k = Math.Min((float)N / z.Width, (float)N / z.Height); using var b = new SKBitmap(new SKImageInfo(N, N, SKColorType.Bgra8888, SKAlphaType.Opaque)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.Black); using var p = new SKPaint { FilterQuality = SKFilterQuality.Medium }; c.DrawBitmap(src, new SKRect(z.Left, z.Top, z.Right, z.Bottom), new SKRect(0, 0, z.Width * k, z.Height * k), p); }
            var t = new DenseTensor<float>(new[] { 1, 3, N, N }); byte* px = (byte*)b.GetPixels(); for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) for (int c = 0; c < 3; c++) t[0, c, y, x] = px[y * b.RowBytes + x * 4 + c];
            using var r = s.Run(new[] { NamedOnnxValue.CreateFromTensor(s.InputMetadata.Keys.First(), t) }); float[] G(string n) => r.First(x => x.Name == n).AsEnumerable<float>().ToArray();
            foreach (int st in new[] { 8, 16, 32 }) { var cls = G("cls_" + st); var ob = G("obj_" + st); var bb = G("bbox_" + st); int cols = N / st; for (int i = 0; i < cls.Length; i++) { float sc = MathF.Sqrt(Math.Clamp(cls[i], 0, 1) * Math.Clamp(ob[i], 0, 1)); if (sc < min) continue; float cx = (i % cols + bb[i * 4]) * st, cy = (i / cols + bb[i * 4 + 1]) * st, w = MathF.Exp(bb[i * 4 + 2]) * st, h = MathF.Exp(bb[i * 4 + 3]) * st; var q = new SKRect(z.Left + (cx - w / 2) / k, z.Top + (cy - h / 2) / k, z.Left + (cx + w / 2) / k, z.Top + (cy + h / 2) / k); float m = 8 / k; all.Add((q, sc, z.Left > 0 && q.Left < z.Left + m || z.Top > 0 && q.Top < z.Top + m || z.Right < src.Width && q.Right > z.Right - m || z.Bottom < src.Height && q.Bottom > z.Bottom - m)); } }
        }
    }
}
