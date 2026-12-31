using System.Runtime.InteropServices;
using SkiaSharp;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>成果影片裡每張照片、每部影片自己的設定。</summary>
public class ReelItem
{
    public double Secs;                 // 照片秒數，0 是自動
    public string Caption = ""; public int Turn; public Region? Area;
    public double A, B;                 // 影片只取其中一段，B=0 是整部
    public bool Mute;
}

/// <summary>很多張照片和影片接成一支成果影片，加上片頭、換場和音樂。</summary>
public class ReelTool : VideoTool
{
    const int Fps = 30; const double MinPhoto = 1.5; public const int Songs = 5;
    readonly Choice tab, len, duck, size, fit, motion, trans, font, bg, corner, res, q, back; readonly Num total, mvol, fin, fout, vol, secs, tsec, isec, csize; readonly FileOpt[] music = new FileOpt[Songs]; readonly FileOpt logo; readonly ColorOpt pad, icolor, ccolor; readonly Text title, sub, end, name; readonly Pos cpos, lpos;
    public readonly Dictionary<InputFile, ReelItem> Items = new(); public ReelItem Of(InputFile f) => Items.TryGetValue(f, out var i) ? i : Items[f] = new();
    bool Song => music.Any(m => m.V != null); bool ByMusic => Song && len.V == "音樂長度優先"; bool ByTotal => len.V == "指定總長度";
    public ReelTool()
    {
        Fonts.Init(); Id = "reel"; Name = "成果影片製作"; Icon = "movie-open"; Input = In.Visual; EditorKind = "reel"; Slow = false; OneOutput = Ordered = true; Desc = "照片和影片加上片頭、換場和音樂"; Keys = "成果影片 照片 相簿 幻燈片 回顧 活動 配樂 音樂 片頭 片尾 畢業 校慶 影音 slideshow"; Tip = "先放照片和影片，排好順序，再選音樂。"; SampleNote = "先用較小的畫面預覽前 40 秒，輸出時會是完整、清楚的影片。";
        tab = Add(new Choice("設定項目", "音樂和長度", "畫面", "片頭片尾", "文字") { Segments = true, View = true, NoSave = true }); Func<bool> T(char c, Func<bool>? and = null) => () => tab.V[0] == c && (and?.Invoke() ?? true);
        for (int i = 0; i < Songs; i++) { int k = i; music[i] = Add(new FileOpt(i == 0 ? "音樂（可以不放）" : $"接著播第 {i + 1} 首（可以不放）") { Kind = "聲音", NoSave = true, When = T('音', () => k == 0 || music[k].V != null || music[k - 1].V != null) }); }
        len = Add(new Choice("以什麼長度為準", "影像長度優先", "音樂長度優先", "指定總長度") { Segments = true, When = T('音'), Hint = "影像優先：音樂配合影片，自動淡入淡出。音樂優先：自動分配每張照片的秒數，和音樂一起結束。" });
        total = Add(new Num("總長度", 180, 10, 3600, 5, "秒") { When = T('音', () => ByTotal), Hint = "自動分配每張照片的秒數" }); secs = Add(new Num("每張照片", 4, MinPhoto, 30, 0.5, "秒") { When = T('音', () => !ByMusic && !ByTotal), Hint = "可以在右邊替某一張單獨改秒數" });
        mvol = Add(new Num("音樂音量", 80, 0, 150, 5, "%") { When = T('音', () => Song) }); fin = Add(new Num("音樂淡入", 1.5, 0, 10, 0.5, "秒") { When = T('音', () => Song && !ByMusic) }); fout = Add(new Num("音樂淡出", 3, 0, 15, 0.5, "秒") { When = T('音', () => Song && !ByMusic) });
        duck = Add(new Choice("影片有聲音時，音樂", "變小聲", "暫停", "不變") { When = T('音', () => Song) }); vol = Add(new Num("影片原本的聲音", 100, 0, 300, 5, "%") { When = T('音') });
        size = Add(new Choice("畫面形狀", "橫式 16:9", "直式 9:16", "方形 1:1") { Segments = true, When = T('畫') }); fit = Add(new Choice("比例不同時", "模糊背景", "黑邊", "單色底", "裁滿") { When = T('畫') }); pad = Add(new ColorOpt("底色", "#FFFFFF") { White = true, When = T('畫', () => fit.V == "單色底") });
        motion = Add(new Choice("照片動態", "慢慢放大縮小", "不動") { When = T('畫') }); trans = Add(new Choice("換場效果", "交叉淡化", "淡出再淡入", "滑動", "隨機搭配", "直接切換") { Segments = false, When = T('畫') }); tsec = Add(new Num("換場時間", 0.8, 0.2, 3, 0.1, "秒") { When = T('畫', () => trans.V != "直接切換") });
        title = Add(new Text("片頭標題（空白就沒有片頭）", "", 2) { NoSave = true, Placeholder = "例如：115學年度校慶運動會", When = T('片') }); sub = Add(new Text("標題下方文字", "", 2) { NoSave = true, Placeholder = "學校名稱、日期", When = T('片', Intro) }); logo = Add(new FileOpt("校徽（可以不放）") { When = T('片') });
        end = Add(new Text("片尾文字（空白就沒有片尾）", "", 3) { NoSave = true, Placeholder = "感謝大家的參與\n○○國小 學務處製作", Hint = "第一行會比較大", When = T('片') }); back = Add(new Choice("片頭片尾的背景", "單色", "用照片當背景") { When = T('片', () => Intro() || Outro()) }); icolor = Add(new ColorOpt("背景顏色", "#7A5CC0") { White = true, When = T('片', () => (Intro() || Outro()) && back.V == "單色") }); isec = Add(new Num("片頭片尾各", 4, 2, 15, 0.5, "秒") { When = T('片', () => Intro() || Outro()) });
        font = Add(new Choice("字型", Fonts.Names) { Segments = false, When = T('文') }); csize = Add(new Num("說明文字大小", 6, 3, 14, 0.5, "%") { When = T('文'), Hint = "佔畫面高度的比例。說明文字在右邊替每張照片填寫" }); ccolor = Add(new ColorOpt("說明文字顏色", "#FFFFFF") { White = true, When = T('文') }); bg = Add(new Choice("說明文字底色", "半透明底", "描邊", "沒有") { When = T('文') }); cpos = Add(new Pos("說明文字位置", 7) { When = T('文') });
        corner = Add(new Choice("角落一直顯示", "沒有", "校徽", "標題") { When = T('文'), Hint = "使用「片頭片尾」裡的校徽或標題" }); lpos = Add(new Pos("角落的位置", 2) { When = T('文', () => corner.V != "沒有") });
        res = Add(new Choice("清晰度", "1080p（建議）", "720p") { When = T('畫') }); q = Add(Quality()); q.When = T('畫'); name = Add(new Text("檔名", "") { NoSave = true, Placeholder = "空白就用片頭標題", When = T('畫') });
    }
    public bool HasIntro => Intro(); public bool HasOutro => Outro(); public static SKBitmap Picture(InputFile f, ReelItem i) => Load(f, i);
    bool Intro() => title.V.Trim() != ""; bool Outro() => end.V.Trim() != "";
    public (int W, int H) Size(bool small) { int s = small ? 432 : res.V[0] == '7' ? 720 : 1080, l = Ff.Even(s * 16 / 9.0); return size.V[0] switch { '直' => (s, l), '方' => (s, s), _ => (l, s) }; }
    public override void FilesChanged(List<InputFile> f) { foreach (var x in Items.Keys.Where(x => !f.Contains(x)).ToList()) Items.Remove(x); foreach (var x in f) Of(x); }
    public override string? NotReady(List<InputFile> f) { try { Tracks(); } catch (UserError e) { return e.Message; } return corner.V == "校徽" && logo.V == null ? "角落要顯示校徽，請到「片頭片尾」選擇校徽圖片。" : corner.V == "標題" && !Intro() ? "角落要顯示標題，請到「片頭片尾」輸入標題。" : null; }
    static readonly Dictionary<string, MediaInfo> _probe = new();
    static MediaInfo Info(string p) { lock (_probe) { if (_probe.TryGetValue(p, out var m)) return m; } var i = Ff.Probe(p); lock (_probe) _probe[p] = i; return i; }
    List<MediaInfo> Tracks() => music.Where(m => m.V != null).Select(m => { var i = Info(m.V!); return i.HasAudio ? i : throw new UserError($"「{Path.GetFileName(m.V)}」沒有聲音，請換一個檔案。"); }).ToList();

    // ───────── 時間安排 ─────────
    public class Slide { public InputFile? F; public ReelItem? It; public bool End; public double Start, Len, Over; public bool Photo => F is { Media: null }; public double Stop => Start + Len; public bool Sound => F?.Media is { HasAudio: true } && !It!.Mute; }
    public class Plan { public List<Slide> S = new(); public double Total, Each, Music; public string? Note; }
    /// <summary>算出每張的秒數和開始時間。照片沒有指定秒數時，依「影像優先、音樂優先、指定總長度」分配。</summary>
    public Plan Make(List<InputFile> files)
    {
        var p = new Plan(); var tr = Tracks(); p.Music = tr.Sum(m => m.Duration); if (Intro()) p.S.Add(new() { Len = isec.V });
        foreach (var f in files) { var it = Of(f); double d = f.Media == null ? it.Secs : Clip(f, it).Len; p.S.Add(new() { F = f, It = it, Len = d }); } if (Outro()) p.S.Add(new() { Len = isec.V, End = true });
        var free = p.S.Where(s => s.Photo && s.Len <= 0).ToList(); double T = trans.V == "直接切換" ? 0 : tsec.V;
        double Lay(double x) { foreach (var s in free) s.Len = x; double at = 0; for (int i = 0; i < p.S.Count; i++) { var s = p.S[i]; s.Start = at; s.Over = i + 1 < p.S.Count ? Math.Min(T, Math.Min(s.Len, p.S[i + 1].Len) / 2) : 0; at += s.Len - s.Over; } return p.Total = at; }
        double want = ByMusic ? p.Music : ByTotal ? total.V : 0; p.Each = secs.V;
        if (want > 0)
        {
            if (free.Count == 0) { Lay(0); if (files.Count > 0) p.Note = "沒有可以自動調整秒數的照片，長度沒有改變。"; return p; }
            if (Lay(MinPhoto) >= want) { p.Each = MinPhoto; p.Note = $"內容比{(ByMusic ? "音樂" : "指定的長度")}長，每張照片已經縮到 {MinPhoto} 秒" + (ByMusic ? "，音樂會重複播放。" : "。") + "請減少照片或影片。"; return p; }
            double lo = MinPhoto, hi = want + 60; for (int i = 0; i < 60; i++) { double mid = (lo + hi) / 2; if (Lay(mid) < want) lo = mid; else hi = mid; } p.Each = hi; Lay(hi); if (hi > 12) p.Note = $"每張照片會停留 {hi:0.#} 秒，可以多放一些照片。"; return p;
        }
        Lay(secs.V); return p;
    }
    static (double A, double Len) Clip(InputFile f, ReelItem i) { double d = f.Media!.Duration, a = Math.Clamp(i.A, 0, Math.Max(0, d - 0.1)), b = i.B > a + 0.05 ? Math.Min(i.B, d) : d; return (a, b - a); }
    public string Describe(List<InputFile> files) { var p = Make(files); int n = p.S.Count(s => s.Photo), v = files.Count - n; return $"總長 {MediaInfo.Clock(p.Total)}" + (n > 0 ? $"・{n} 張照片" + (p.S.Any(s => s.Photo && s.It!.Secs <= 0) ? $"，每張 {p.Each:0.#} 秒" : "") : "") + (v > 0 ? $"・{v} 部影片" : "") + (p.Music > 0 ? $"・音樂 {MediaInfo.Clock(p.Music)}" : "") + (p.Note != null ? "\n" + p.Note : ""); }

    // ───────── 輸出 ─────────
    public override void Run(Job job)
    {
        var p = Make(job.Files); var (w, h) = Size(job.Preview); double len = job.Limit(p.Total, 40); if (job.Preview) job.Sampled = true; var dir = Directory.CreateTempSubdirectory("ToolBox_").FullName;
        try
        {
            var raw = Path.Combine(dir, "a.raw"); bool audio = Mix(raw, p, len, job); int n = Math.Max(1, (int)Math.Round(len * Fps)); var o = job.NewPath((name.V.Trim() != "" ? name.V.Trim() : Intro() ? title.V.Trim().Replace("\r", "").Replace('\n', ' ') : "成果影片") + ".mp4");
            var a = new List<string> { "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{w}x{h}", "-r", Fps + "", "-i", "pipe:0" }; if (audio) a.AddRange(new[] { "-f", "s16le", "-ar", "48000", "-ac", "2", "-i", raw }); a.AddRange(new[] { "-map", "0:v" }); if (audio) a.AddRange(new[] { "-map", "1:a" });
            a.AddRange(new[] { "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p", "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709" }); a.AddRange(Ff.VideoCodec(".mp4", job.Preview ? 2 : Q(q), audio)); a.AddRange(new[] { "-t", N(len), o });
            Ff.Feed(a, s => Frames(s, p, w, h, n, p.Total, job), job.Ct);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        job.Notes.Add(Describe(job.Files) + $"・畫面 {Size(false).W}×{Size(false).H}"); if (Song) job.Notes.Add("要公開的影片，請確認音樂可以合法使用。");
    }
    /// <summary>逐格畫出畫面。照片用次像素位置移動，慢慢放大時不會抖動。</summary>
    void Frames(Stream to, Plan p, int w, int h, int n, double whole, Job job)
    {
        var live = new Dictionary<int, Task<Layer>>(); Task<Layer> Get(int i) => live.TryGetValue(i, out var t) ? t : live[i] = Task.Run(() => Layer.Open(this, p.S[i], i, w, h, FirstPhoto(p), job.Ct));
        using var a = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var b = new SKBitmap(a.Info); using var ca = new SKCanvas(a); using var cb = new SKCanvas(b); using var mark = Corner(w, h); int cur = 0; var bytes = new byte[w * h * 4]; var wait = Task.CompletedTask; var spare = new byte[bytes.Length];
        try
        {
            for (int k = 0; k < n; k++)
            {
                if (k % 5 == 0) job.Step(k, n, "製作影片"); else job.Ct.ThrowIfCancellationRequested(); double t = k / (double)Fps; while (cur + 1 < p.S.Count && t >= p.S[cur].Stop) { if (live.Remove(cur, out var old)) old.Result.Dispose(); cur++; }
                var s = p.S[cur]; var la = Get(cur).GetAwaiter().GetResult(); if (cur + 1 < p.S.Count) Get(cur + 1); la.Draw(ca, t - s.Start); bool plain = s.F == null; double show = plain ? 0 : 1;
                if (s.Over > 0 && t >= s.Stop - s.Over && cur + 1 < p.S.Count)
                {
                    var nx = p.S[cur + 1]; double x = Math.Clamp((t - nx.Start) / s.Over, 0, 1); Get(cur + 1).GetAwaiter().GetResult().Draw(cb, t - nx.Start); cb.Flush(); show = show * (1 - x) + (nx.F == null ? 0 : 1) * x; Join(ca, a, b, w, h, x, cur);
                }
                if (mark != null && show > 0) { using var mp = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * show)) }; ca.DrawBitmap(mark, 0, 0, mp); }
                // 整部影片的結尾淡出
                double dark = 1 - (whole - t) / 0.8; if (dark > 0) ca.DrawColor(SKColors.Black.WithAlpha((byte)(255 * Math.Clamp(dark, 0, 1))), SKBlendMode.SrcOver);
                ca.Flush(); wait.GetAwaiter().GetResult(); Marshal.Copy(a.GetPixels(), bytes, 0, bytes.Length); (bytes, spare) = (spare, bytes); var send = spare; wait = Task.Run(() => to.Write(send, 0, send.Length));
            }
            wait.GetAwaiter().GetResult();
        }
        finally { try { wait.Wait(); } catch { } foreach (var l in live.Values) { try { l.Result.Dispose(); } catch { } } }
    }
    static InputFile? FirstPhoto(Plan p) => p.S.FirstOrDefault(s => s.Photo)?.F ?? p.S.FirstOrDefault(s => s.F != null)?.F;
    void Join(SKCanvas c, SKBitmap a, SKBitmap b, int w, int h, double x, int i)
    {
        string k = trans.V == "隨機搭配" ? new[] { "交叉淡化", "左滑", "放大", "交叉淡化", "上滑", "淡出再淡入", "右滑" }[(i * 5 + 3) % 7] : trans.V == "滑動" ? "左滑" : trans.V; float e = (float)(x * x * (3 - 2 * x));
        switch (k)
        {
            case "淡出再淡入": if (x < 0.5) c.DrawColor(SKColors.Black.WithAlpha((byte)(x * 510)), SKBlendMode.SrcOver); else { c.DrawBitmap(b, 0, 0); c.DrawColor(SKColors.Black.WithAlpha((byte)((1 - x) * 510)), SKBlendMode.SrcOver); } break;
            case "左滑" or "右滑" or "上滑":
                using (var im = a.Copy()) { float dx = k == "左滑" ? -w * e : k == "右滑" ? w * e : 0, dy = k == "上滑" ? -h * e : 0; c.DrawBitmap(im, dx, dy); c.DrawBitmap(b, dx + (k == "左滑" ? w : k == "右滑" ? -w : 0), dy + (k == "上滑" ? h : 0)); } break;
            default:
                using (var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * e)), FilterQuality = SKFilterQuality.Low }) { if (k == "放大") { float z = 1.12f - 0.12f * e; c.Save(); c.Translate(w / 2f, h / 2f); c.Scale(z); c.Translate(-w / 2f, -h / 2f); c.DrawBitmap(b, 0, 0, p); c.Restore(); } else c.DrawBitmap(b, 0, 0, p); } break;
        }
    }
    SKBitmap? Corner(int w, int h) => corner.V switch { "校徽" => Overlay.Logo(w, h, logo.V!, lpos.V, 12, 90), "標題" => Overlay.Text(w, h, title.V.Trim().Split('\n')[0], lpos.V, Math.Min(w, h) * 0.036, font.V, "#FFFFFF", "描邊", 85), _ => null };

    /// <summary>編輯畫面用：畫出某一張的樣子。f 是 null 時畫片頭或片尾。</summary>
    public SKBitmap Still(InputFile? f, bool ending, List<InputFile> files, int side)
    {
        var (w, h) = Size(false); double k = side / (double)Math.Max(w, h); (w, h) = (Ff.Even(w * k), Ff.Even(h * k)); var s = new Slide { F = f, It = f == null ? null : Of(f), End = ending, Len = 1 }; using var l = Layer.Open(this, s, 0, w, h, files.FirstOrDefault(x => x.Media == null) ?? files.FirstOrDefault(), default, true); var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(b); l.Draw(c, 1); if (f != null) try { using var m = Corner(w, h); if (m != null) c.DrawBitmap(m, 0, 0); } catch { } c.Flush(); return b;
    }

    /// <summary>一張投影片：照片、影片或片頭片尾。</summary>
    abstract class Layer : IDisposable
    {
        SKBitmap? _cap; float _cx, _cy; public abstract void Paint(SKCanvas c, double t); public virtual void Dispose() => _cap?.Dispose();
        public void Draw(SKCanvas c, double t) { Paint(c, t); if (_cap != null) c.DrawBitmap(_cap, _cx, _cy); }
        public static Layer Open(ReelTool o, Slide s, int i, int w, int h, InputFile? first, CancellationToken ct, bool still = false)
        {
            if (s.F == null) return new Card(o, s, w, h, first); Layer l = s.F.Media == null ? new Photo(o, s, i, w, h, Load(s.F, s.It!), still) : still ? new Photo(o, s, i, w, h, Load(s.F, s.It!), true) : new Movie(o, s, w, h, ct);
            if (s.It!.Caption.Trim() != "") { using var t = Overlay.Text(w, h, s.It.Caption, o.cpos.V, h * o.csize.V / 100 * (h > w ? 0.6 : 1), o.font.V, o.ccolor.V, o.bg.V); (l._cap, l._cx, l._cy) = Trim(t); } return l;
        }
        static (SKBitmap?, float, float) Trim(SKBitmap b) { int x0 = b.Width, x1 = -1, y0 = b.Height, y1 = -1; var px = b.GetPixelSpan(); for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) if (px[y * b.RowBytes + x * 4 + 3] != 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; y1 = y; } if (x1 < 0) return (null, 0, 0); using var s = new SKBitmap(); b.ExtractSubset(s, new SKRectI(x0, y0, x1 + 1, y1 + 1)); return (s.Copy(), x0, y0); }
    }
    /// <summary>讀出照片或影片的一格，轉正並裁好。</summary>
    static SKBitmap Load(InputFile f, ReelItem it)
    {
        SKBitmap b; if (f.Media == null) { var l = Img.Load(f.Path); b = l[0]; foreach (var x in l.Skip(1)) x.Dispose(); } else { var (a, len) = Clip(f, it); b = Img.Decode(Ff.Frame(f.Path, a + Math.Min(1, len / 3), 1920)) ?? throw new UserError("無法讀取影片畫面。"); }
        if (it.Turn % 360 != 0) { var r = Img.Rotate(b, it.Turn); if (r != b) b.Dispose(); b = r; } if (it.Area is { Full: false } g) { using var s = new SKBitmap(); int x = (int)(g.X * b.Width), y = (int)(g.Y * b.Height); b.ExtractSubset(s, new SKRectI(x, y, Math.Clamp(x + (int)(g.W * b.Width), x + 1, b.Width), Math.Clamp(y + (int)(g.H * b.Height), y + 1, b.Height))); var c = s.Copy(); b.Dispose(); b = c; } return b;
    }
    /// <summary>放大到蓋滿並模糊，當作背景。</summary>
    static SKBitmap Blur(SKBitmap b, int w, int h, float dim)
    {
        int sw = Math.Max(8, w / 8), sh = Math.Max(8, h / 8); using var s = new SKBitmap(new SKImageInfo(sw, sh, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(s)) { c.Clear(SKColors.Black); float k = Math.Max(sw / (float)b.Width, sh / (float)b.Height) * 1.1f, dw = b.Width * k, dh = b.Height * k; using var p = new SKPaint { FilterQuality = SKFilterQuality.Medium, ImageFilter = SKImageFilter.CreateBlur(sh / 26f, sh / 26f) }; c.DrawBitmap(b, new SKRect((sw - dw) / 2, (sh - dh) / 2, (sw + dw) / 2, (sh + dh) / 2), p); c.DrawColor(SKColors.Black.WithAlpha((byte)(255 * dim)), SKBlendMode.SrcOver); c.Flush(); }
        var o = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(o)) { using var p = new SKPaint { FilterQuality = SKFilterQuality.High }; c.DrawBitmap(s, new SKRect(0, 0, w, h), p); c.Flush(); } return o;
    }
    sealed class Photo : Layer
    {
        readonly SKBitmap _b; readonly SKBitmap? _back; readonly SKColor _pad; readonly float _s, _w, _h, _px, _py; readonly bool _cover, _move, _out; readonly double _len; readonly SKPaint _p = new() { FilterQuality = SKFilterQuality.Low, IsAntialias = true }; readonly int _i;
        public Photo(ReelTool o, Slide s, int i, int w, int h, SKBitmap src, bool still)
        {
            _i = i; _w = w; _h = h; _len = Math.Max(0.1, s.Len); _move = !still && o.motion.V != "不動"; _out = i % 2 == 1; float fitS = Math.Min(w / (float)src.Width, h / (float)src.Height), fill = Math.Max(w / (float)src.Width, h / (float)src.Height); _cover = o.fit.V == "裁滿" || fill / fitS < 1.02f; float k = _cover ? fill : fitS; _pad = o.fit.V == "單色底" ? SKColor.Parse(o.pad.V) : SKColors.Black;
            if (o.fit.V == "模糊背景" && (!_cover || Img.HasAlpha(src))) _back = Blur(src, w, h, 0.22f); float big = _cover && _move ? 1.1f : 1; int bw = Math.Max(1, (int)Math.Ceiling(src.Width * k * big - 0.01)), bh = Math.Max(1, (int)Math.Ceiling(src.Height * k * big - 0.01)); bw = Math.Min(bw, w * 6); bh = Math.Min(bh, h * 6);
            // 先縮到接近畫面大小，之後每一格只做很小的縮放
            _b = new SKBitmap(new SKImageInfo(bw, bh, SKColorType.Bgra8888, SKAlphaType.Premul)); using (var c = new SKCanvas(_b)) { c.Clear(SKColors.Transparent); using var p = new SKPaint { FilterQuality = bw < src.Width ? SKFilterQuality.Medium : SKFilterQuality.High }; using var im = bw * 2 < src.Width ? src.Resize(new SKImageInfo(bw, bh, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.High) : null; c.DrawBitmap(im ?? src, new SKRect(0, 0, bw, bh), p); c.Flush(); } src.Dispose(); _s = 1 / big; _px = (bw * _s - w) / 2; _py = (bh * _s - h) * 0.22f;
        }
        public override void Paint(SKCanvas c, double t)
        {
            if (_back != null) c.DrawBitmap(_back, 0, 0); else c.Clear(_pad); float x = _move ? (float)Math.Clamp(t / _len, 0, 1) : 0; if (_out) x = 1 - x; float z = !_move ? 1 : _cover ? 1 + 0.09f * x : 0.94f + 0.06f * x, k = _s * z, bw = _b.Width * k, bh = _b.Height * k;
            // 裁滿時以畫面中間偏上為中心，讓臉留在畫面裡，並慢慢移動
            float left = _cover ? -_px - (bw - _b.Width * _s) * 0.5f + (_move ? (x - 0.5f) * Math.Min(_px, _w * 0.05f) * (_i % 4 < 2 ? 1 : -1) : 0) : (_w - bw) / 2, top = _cover ? -_py - (bh - _b.Height * _s) * 0.4f : (_h - bh) / 2; if (_cover) { left = Math.Clamp(left, Math.Min(0, _w - bw), 0); top = Math.Clamp(top, Math.Min(0, _h - bh), 0); }
            c.DrawBitmap(_b, new SKRect(left, top, left + bw, top + bh), _p);
        }
        public override void Dispose() { base.Dispose(); _b.Dispose(); _back?.Dispose(); _p.Dispose(); }
    }
    sealed class Movie : Layer
    {
        readonly System.Diagnostics.Process _p; readonly Stream _s; readonly SKBitmap _b; readonly byte[] _buf; bool _end; readonly CancellationTokenRegistration _reg;
        public Movie(ReelTool o, Slide s, int w, int h, CancellationToken ct)
        {
            var m = s.F!.Media!; var it = s.It!; var (a, len) = Clip(s.F, it); var vf = new System.Text.StringBuilder(Ff.Clean(m)); int turn = ((it.Turn % 360) + 360) % 360; if (turn != 0) vf.Append(turn switch { 90 => ",transpose=1", 180 => ",hflip,vflip", _ => ",transpose=2" });
            if (it.Area is { Full: false } g) vf.Append($",crop=trunc(iw*{g.W.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}/2)*2:trunc(ih*{g.H.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}/2)*2:iw*{g.X.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}:ih*{g.Y.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}");
            var fit = Ff.FitTo(w, h, o.fit.V, "r"); if (o.fit.V == "單色底") fit = fit.Replace("(oh-ih)/2", "(oh-ih)/2:color=0x" + SKColor.Parse(o.pad.V).ToString()[3..]);
            _p = Ff.Decode(new[] { "-ss", N(a), "-t", N(len + 0.2), "-i", m.Path, "-filter_complex", $"[0:V:0]{vf},{fit},fps={Fps},format=bgra[v]", "-map", "[v]", "-f", "rawvideo", "pipe:1" }); _s = _p.StandardOutput.BaseStream; _reg = ct.Register(() => Ff.Kill(_p)); _buf = new byte[w * h * 4]; _b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); _b.Erase(SKColors.Black);
        }
        public override void Paint(SKCanvas c, double t) { if (!_end) { if (_s.ReadAtLeast(_buf, _buf.Length, false) == _buf.Length) { Marshal.Copy(_buf, 0, _b.GetPixels(), _buf.Length); _b.NotifyPixelsChanged(); } else _end = true; } c.DrawBitmap(_b, 0, 0); }
        public override void Dispose() { base.Dispose(); _reg.Dispose(); Ff.Kill(_p); _p.Dispose(); _b.Dispose(); }
    }
    /// <summary>片頭和片尾。</summary>
    sealed class Card : Layer
    {
        readonly SKBitmap _b;
        public Card(ReelTool o, Slide s, int w, int h, InputFile? first)
        {
            bool pic = o.back.V != "單色" && first != null; if (pic) { using var src = Load(first!, o.Of(first!)); _b = Blur(src, w, h, 0.42f); } else _b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)); using var c = new SKCanvas(_b); var col = SKColor.Parse(o.icolor.V); bool dark = pic || col.Red * 0.3 + col.Green * 0.59 + col.Blue * 0.11 < 165;
            if (!pic) { col.ToHsl(out float hu, out float sa, out float li); using var g = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(w, h), new[] { SKColor.FromHsl(hu, sa, Math.Min(100, li + 6)), SKColor.FromHsl(hu, sa, Math.Max(0, li - 9)) }, SKShaderTileMode.Clamp) }; c.DrawRect(0, 0, w, h, g); }
            var all = (s.End ? o.end.V : o.title.V + "\n\u0001" + o.sub.V).Replace("\r", "").Trim(); string big, small; if (s.End) { var i = all.IndexOf('\n'); (big, small) = i < 0 ? (all, "") : (all[..i], all[(i + 1)..]); } else { var i = all.IndexOf('\u0001'); (big, small) = (all[..i].Trim(), all[(i + 1)..].Trim()); }
            float m = Math.Min(w, h), side = w * 0.86f; var ink = dark ? SKColors.White : new SKColor(67, 55, 95); using var p = new SKPaint { Typeface = Fonts.Face(o.font.V, o.font.V == Fonts.Sans), IsAntialias = true, SubpixelText = true, Color = ink, TextSize = m * (s.End ? 0.085f : 0.105f) }; var l1 = Overlay.Wrap(big, p, side); while ((l1.Count > 3 || l1.Max(x => Skt.Width(x, p)) > side) && p.TextSize > m * 0.04f) { p.TextSize *= 0.92f; l1 = Overlay.Wrap(big, p, side); }
            using var p2 = new SKPaint { Typeface = Fonts.Face(o.font.V), IsAntialias = true, SubpixelText = true, Color = ink.WithAlpha(225), TextSize = m * 0.048f }; var l2 = small == "" ? new List<string>() : Overlay.Wrap(small, p2, side); while (l2.Count > 5 && p2.TextSize > m * 0.025f) { p2.TextSize *= 0.92f; l2 = Overlay.Wrap(small, p2, side); } using var lg = o.logo.V != null ? Img.Load(o.logo.V)[0] : null; float lh = lg == null ? 0 : m * 0.2f, gap = m * 0.045f, h1 = l1.Count * p.TextSize * 1.3f, h2 = l2.Count * p2.TextSize * 1.5f, y = (h - (lh > 0 ? lh + gap : 0) - h1 - (h2 > 0 ? gap * 1.3f + h2 : 0)) / 2;
            if (lg != null) { float lw = lh * lg.Width / lg.Height; if (lw > side) { lh *= side / lw; lw = side; } using var q = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true }; c.DrawBitmap(lg, new SKRect((w - lw) / 2, y, (w + lw) / 2, y + lh), q); y += lh + gap; }
            void Lines(List<string> ls, SKPaint q, float lead) { q.GetFontMetrics(out var fm); foreach (var x in ls) { Skt.Draw(c, x, (w - Skt.Width(x, q)) / 2, y + (q.TextSize * lead - (fm.Descent - fm.Ascent)) / 2 - fm.Ascent, q); y += q.TextSize * lead; } }
            Lines(l1, p, 1.3f); if (l2.Count > 0) { using var ln = new SKPaint { Color = ink.WithAlpha(150), StrokeWidth = Math.Max(1, m * 0.004f), IsAntialias = true, StrokeCap = SKStrokeCap.Round }; c.DrawLine(w / 2f - m * 0.09f, y + gap * 0.6f, w / 2f + m * 0.09f, y + gap * 0.6f, ln); y += gap * 1.3f; Lines(l2, p2, 1.5f); } c.Flush();
        }
        public override void Paint(SKCanvas c, double t) => c.DrawBitmap(_b, 0, 0); public override void Dispose() { base.Dispose(); _b.Dispose(); }
    }

    // ───────── 聲音 ─────────
    sealed class Pcm : IDisposable
    {
        readonly System.Diagnostics.Process _p; readonly byte[] _b = new byte[4096 * 8]; public bool Done; readonly CancellationTokenRegistration _r;
        public Pcm(string path, double a, double len, string? af, CancellationToken ct) { var l = new List<string>(); if (a > 0) l.AddRange(new[] { "-ss", N(a) }); if (len > 0) l.AddRange(new[] { "-t", N(len) }); l.AddRange(new[] { "-i", path, "-map", "0:a:0", "-af", (af == null ? "" : af + ",") + "aresample=48000:async=1:first_pts=0", "-ac", "2", "-f", "f32le", "pipe:1" }); _p = Ff.Decode(l); _r = ct.Register(() => Ff.Kill(_p)); }
        /// <summary>讀 n 個取樣（左右各一），回傳實際讀到幾個。</summary>
        public int Read(float[] to, int at, int n) { int got = 0; while (got < n && !Done) { int want = Math.Min(4096, n - got) * 8, k = _p.StandardOutput.BaseStream.ReadAtLeast(_b.AsSpan(0, want), want, false); MemoryMarshal.Cast<byte, float>(_b.AsSpan(0, k / 8 * 8)).CopyTo(to.AsSpan((at + got) * 2)); got += k / 8; if (k < want) Done = true; } return got; }
        public void Dispose() { _r.Dispose(); Ff.Kill(_p); _p.Dispose(); }
    }
    /// <summary>把音樂和影片原本的聲音混在一起。完全沒有聲音時傳回 false。</summary>
    bool Mix(string path, Plan p, double len, Job job)
    {
        const int R = 48000, Block = 4096; var tr = mvol.V > 0 ? Tracks() : new(); var clips = vol.V > 0 ? p.S.Where(s => s.Sound).ToList() : new(); if (tr.Count == 0 && clips.Count == 0) return false; job.Step(0, 1, "準備聲音"); var gain = tr.Select(m => { job.Ct.ThrowIfCancellationRequested(); return Loud.Gain(m, -16, job.Ct); }).ToList();
        long n = (long)(len * R); double whole = p.Total, low = duck.V switch { "變小聲" => 0.18, "暫停" => 0, _ => 1 }, g = 1, mv = mvol.V / 100, cv = vol.V / 100, fi = ByMusic ? 0.02 : fin.V, fo = ByMusic ? 0.3 : fout.V; if (fi + fo > whole) { double k = whole / (fi + fo); fi *= k; fo *= k; }
        // 影片出現前後，音樂提早變小、慢慢變回來
        var quiet = clips.Select(s => (A: s.Start - 0.3, B: s.Stop - 0.2)).ToList(); int song = 0; Pcm? mus = null; var open = new Dictionary<Slide, Pcm>(); using var o = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20); var mix = new float[Block * 2]; var tmp = new float[Block * 2]; var ob = new byte[Block * 4]; double slow = 1 - Math.Exp(-1 / (R * 0.25));
        try
        {
            for (long at = 0; at < n; at += Block)
            {
                job.Ct.ThrowIfCancellationRequested(); Array.Clear(mix);
                if (tr.Count > 0)
                {
                    int got = 0, empty = 0; while (got < Block && empty < tr.Count) { mus ??= new Pcm(tr[song].Path, 0, 0, gain[song], job.Ct); int k = mus.Read(mix, got, Block - got); got += k; empty = k == 0 ? empty + 1 : 0; if (mus.Done) { mus.Dispose(); mus = null; song = (song + 1) % tr.Count; } }
                    for (int i = 0; i < Block; i++) { double t = (at + i) / (double)R, want = 1; if (low < 1) foreach (var x in quiet) if (t >= x.A && t < x.B) { want = low; break; } g += (want - g) * slow; double e = g * mv; if (fi > 0 && t < fi) e *= t / fi; if (fo > 0 && t > whole - fo) e *= Math.Max(0, (whole - t) / fo); mix[i * 2] *= (float)e; mix[i * 2 + 1] *= (float)e; }
                }
                foreach (var s in clips)
                {
                    long a = (long)(s.Start * R), b = (long)(s.Stop * R); if (b <= at || a >= at + Block) { if (b <= at && open.Remove(s, out var old)) old.Dispose(); continue; }
                    if (!open.TryGetValue(s, out var c)) { var (from, l) = Clip(s.F!, s.It!); open[s] = c = new Pcm(s.F!.Path, from, l, null, job.Ct); } int off = (int)Math.Max(0, a - at), cnt = (int)(Math.Min(b, at + Block) - at - off), k = c.Read(tmp, 0, cnt); double d = Math.Clamp(s.Len / 4, 0.05, 0.5);
                    for (int i = 0; i < k; i++) { double t = (at + off + i - a) / (double)R, e = cv * Math.Clamp(Math.Min(t / d, (s.Len - t) / d), 0, 1); mix[(off + i) * 2] += (float)(tmp[i * 2] * e); mix[(off + i) * 2 + 1] += (float)(tmp[i * 2 + 1] * e); }
                }
                int m = (int)Math.Min(Block, n - at); for (int i = 0; i < m * 2; i++) { double v = mix[i], q = Math.Abs(v); if (q > 0.8) v = Math.Sign(v) * (0.8 + 0.19 * Math.Tanh((q - 0.8) / 0.19)); BitConverter.TryWriteBytes(ob.AsSpan(i * 2), (short)(v * 32767)); } o.Write(ob, 0, m * 4);
            }
        }
        finally { mus?.Dispose(); foreach (var c in open.Values) c.Dispose(); }
        return true;
    }
}

/// <summary>替成果影片的某一張框出範圍，借用裁切畫面。</summary>
public class ReelCrop(InputFile f, ReelItem it) : Tool, IRegions
{
    public bool Crop => true; public Dictionary<InputFile, List<Region>> Areas { get; } = new() { [f] = new() { it.Area?.Copy() ?? new Region() } }; public string RegionHint => "拖曳框線，框住要留下的畫面。"; public double? Ratio => null; public int Turn => it.Turn; public event Action? LookChanged { add { } remove { } } public override void Run(Job job) { }
    public Region? Result => Areas.TryGetValue(f, out var l) && l.Count > 0 && !l[0].Full ? l[0] : null;
}
/// <summary>替成果影片的某一部影片選一段，借用剪輯畫面。</summary>
public class ReelTrim : Tool, ITimeline
{
    public ReelTrim(ReelItem it) { Input = In.Video; if (it.B > it.A) Segs.Add(new(it.A, it.B)); }
    public List<Seg> Segs { get; } = new(); public string SegHint => "拖曳框出要用的一段。沒有框就用整部影片"; public bool Single => true; public override void Run(Job job) { }
}
