using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace ToolBox.Core;

/// <summary>一句字幕或逐字稿。</summary>
public class SubLine { public double Start, End; public string Text = ""; public SubLine() { } public SubLine(double a, double b, string t) { Start = a; End = b; Text = t; } }

public record SpeechModel(string Name, string File, long Size, string Sha, string Desc)
{
    public static readonly SpeechModel[] All =
    {
        new("精準（建議）", "ggml-large-v3-turbo-q5_0.bin", 574041195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "下載 550 MB。比較準，適合正式使用。"),
        new("快速", "ggml-small-q5_1.bin", 190085487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb", "下載 180 MB。比較快，錯字會多一些，適合舊電腦。"),
    };
    public static string Dir => Path.Combine(Platform.Local, "語音辨識");
    public string Path_ => Path.Combine(Dir, File); public bool Ready => System.IO.File.Exists(Path_) && new FileInfo(Path_).Length == Size;
    static string Host => Environment.GetEnvironmentVariable("TB_MODEL_URL") ?? "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/";
    /// <summary>下載辨識檔。中斷後再按一次會接著下載，完成後檢查內容是否正確。</summary>
    public async Task Download(Action<double> step, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir); var part = Path_ + ".part"; var root = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Dir))!); if (root.AvailableFreeSpace < Size + (200L << 20)) throw new UserError("磁碟空間不足，請先清出 1 GB 以上的空間。"); using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        for (int t = 0; ; t++)
        {
            long have = System.IO.File.Exists(part) ? new FileInfo(part).Length : 0; if (have > Size) { System.IO.File.Delete(part); have = 0; } if (have == Size) break;
            try
            {
                var q = new HttpRequestMessage(HttpMethod.Get, Host + File); if (have > 0) q.Headers.Range = new(have, null); using var r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, ct); r.EnsureSuccessStatusCode(); if (have > 0 && r.StatusCode != System.Net.HttpStatusCode.PartialContent) have = 0;
                using var s = await r.Content.ReadAsStreamAsync(ct); using var o = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create); var b = new byte[1 << 17]; int n;
                while (true) { using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct); idle.CancelAfter(30000); n = await s.ReadAsync(b, idle.Token); if (n == 0) break; await o.WriteAsync(b.AsMemory(0, n), ct); have += n; step((double)have / Size); }
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or IOException or OperationCanceledException && !ct.IsCancellationRequested) { if (t >= 4) throw new UserError("下載中斷，請確認網路連線後再按一次，會從剛才的進度接著下載。\n學校網路如果擋住 huggingface.co，請改用其他網路。"); await Task.Delay(1500 * (t + 1), ct); }
        }
        string sha; using (var f = System.IO.File.OpenRead(part)) sha = Convert.ToHexStringLower(await SHA256.HashDataAsync(f, ct)); if (sha != Sha) { System.IO.File.Delete(part); throw new UserError("下載的檔案不完整，請再試一次。"); } System.IO.File.Move(part, Path_, true);
    }
}

public static class Speech
{
    public static readonly (string Name, string Code)[] Langs = { ("中文（國語）", "zh"), ("英文", "en"), ("自動判斷", "auto"), ("日文", "ja"), ("韓文", "ko"), ("越南文", "vi"), ("印尼文", "id"), ("泰文", "th") };
    /// <summary>辨識一個檔案。每 4 到 5 分鐘在安靜處切一段，長時間的會議也不會占太多記憶體。</summary>
    public static void Run(string path, double dur, SpeechModel model, string lang, string hint, Action<SubLine> add, Action<double> step, CancellationToken ct)
    {
        try { if (Platform.WhisperDir() is { } d) RuntimeOptions.LibraryPath = d; } catch (UserError) { throw; }
        WhisperFactory fac; try { fac = WhisperFactory.FromPath(model.Path_); } catch (Exception e) { throw new UserError((System.Runtime.Intrinsics.X86.Avx2.IsSupported ? "無法啟動語音辨識。" : "這台電腦的處理器太舊，不支援語音辨識（需要 AVX2）。") + "\n" + e.Message); }
        using var _f = fac; const int R = 16000; using var p = Ff.Decode(new[] { "-i", path, "-map", "0:a:0", "-ac", "1", "-ar", R.ToString(), "-f", "s16le", "pipe:1" }); using var reg = ct.Register(() => Ff.Kill(p)); var st = p.StandardOutput.BaseStream;
        var buf = new List<float>(R * 320); var raw = new byte[R * 2]; long done = 0; bool eof = false; string prompt = lang == "zh" ? "以下是臺灣老師說的國語，請用繁體中文，並加上標點符號。" + hint : hint; int threads = Math.Clamp(Environment.ProcessorCount - (Environment.ProcessorCount > 4 ? 2 : Environment.ProcessorCount > 2 ? 1 : 0), 1, 12); string last = ""; int rep = 0;
        while (!eof || buf.Count > 0)
        {
            while (!eof && buf.Count < R * 300) { ct.ThrowIfCancellationRequested(); int n = st.ReadAtLeast(raw, raw.Length, false); for (int i = 0; i + 1 < n; i += 2) buf.Add(BitConverter.ToInt16(raw, i) / 32768f); if (n < raw.Length) eof = true; }
            int cut = eof ? buf.Count : Quiet(buf, R * 240, buf.Count, R); if (cut == 0) break; var part = buf.GetRange(0, cut).ToArray(); buf.RemoveRange(0, cut); double at = (double)done / R; done += cut; if (part.Length < R) Array.Resize(ref part, R + R / 5); if (part.Max(Math.Abs) < 0.004f) { step(Math.Min(1, done / (double)R / dur)); continue; }
            var b = fac.CreateBuilder().WithThreads(threads).WithNoContext().WithProbabilities().WithProgressHandler(x => step(Math.Min(1, (at + part.Length / (double)R * x / 100) / dur))); b = lang == "auto" ? b.WithLanguageDetection() : b.WithLanguage(lang); if (prompt != "") b = b.WithPrompt(prompt);
            using var w = b.Build(); Task.Run(async () =>
            {
                await foreach (var s in w.ProcessAsync(part, ct))
                {
                    var t = Clean(s.Text); if (t == "") continue; if (t == last) { if (++rep >= 3) continue; } else { rep = 0; last = t; }
                    add(new SubLine(at + s.Start.TotalSeconds, Math.Min(at + s.End.TotalSeconds, dur), lang == "en" ? t : Zh.Punct(Zh.Fix(t))));
                }
            }, ct).GetAwaiter().GetResult(); step(Math.Min(1, done / (double)R / dur));
        }
        ct.ThrowIfCancellationRequested();
    }
    /// <summary>在 from 之後找最安靜的地方當切點。</summary>
    static int Quiet(List<float> b, int from, int to, int rate)
    {
        int w = rate / 4, best = to; double min = double.MaxValue; for (int i = from; i + w <= to; i += w / 2) { double e = 0; for (int j = i; j < i + w; j += 4) e += b[j] * b[j]; if (e < min) { min = e; best = i + w / 2; } } return best;
    }
    // 沒有人說話時，模型偶爾會冒出這些字
    static readonly Regex Ghost = new(@"(请|請)?不吝点?點?[赞讚贊]|Amara\.org|字幕(\s*(制作|製作)\s*[:：]|由|志[愿願]者|提供|by)|(訂閱|订阅).{0,8}(轉發|转发|打賞|打赏)|明鏡與點點|明镜与点点|請用繁體中文|优优独播剧场|獨播劇場", RegexOptions.IgnoreCase);
    static string Clean(string s) { s = Regex.Replace(s, @"[\[\(（【](music|音樂|音乐|applause|掌聲|掌声|silence|blank_audio|laughter|笑)[^\]\)）】]*[\]\)）】]", "", RegexOptions.IgnoreCase).Replace("\uFFFD", "").Trim(); return Ghost.IsMatch(s) || !s.Any(char.IsLetterOrDigit) ? "" : s; }

    /// <summary>太長的句子切成適合放在畫面上的短句，時間依字數分配。</summary>
    public static List<SubLine> Shorten(IEnumerable<SubLine> l, int max)
    {
        var o = new List<SubLine>(); foreach (var s in l)
        {
            var parts = Split(s.Text, max); double total = parts.Sum(Weight), at = s.Start; foreach (var p in parts) { double d = (s.End - s.Start) * Weight(p) / Math.Max(1, total); o.Add(new SubLine(at, at + d, p)); at += d; }
        }
        return o;
    }
    static double Weight(string s) => s.Sum(c => c < 0x2E80 ? 0.5 : 1);
    static List<string> Split(string t, int max)
    {
        var o = new List<string>(); var cur = new StringBuilder(); void Push() { var s = cur.ToString().Trim().TrimEnd('，', '、', ',', '。'); if (s != "") o.Add(s); cur.Clear(); }
        foreach (var piece in Regex.Split(t, @"(?<=[，。！？；、,!?;])|(?<=\.)\s"))
        {
            if (cur.Length > 0 && Weight(cur + piece) > max) Push(); if (Weight(piece) <= max) { cur.Append(piece); if (piece.Length > 0 && "。！？!?".Contains(piece.Trim().LastOrDefault())) Push(); continue; }
            // 沒有標點的長句：平均切開，英文不拆字
            int n = (int)Math.Ceiling(Weight(piece) / max); double each = Weight(piece) / n; foreach (var tok in Regex.Matches(piece, @"[A-Za-z0-9'’\-]+\s*|.").Select(m => m.Value)) { if (Weight(cur + tok) > each + 0.6) Push(); cur.Append(tok); }
        }
        Push(); return o;
    }
}

/// <summary>簡體轉臺灣繁體，使用 OpenCC 的詞庫。已經是繁體的句子不更動。</summary>
public static class Zh
{
    static Dictionary<string, string>? _s, _t; static Dictionary<char, char>? _c, _v; static HashSet<char>? _simp; static int _max; static readonly object Lock = new();
    static void Load()
    {
        lock (Lock)
        {
            if (_simp != null) return; _s = new(); _t = new(); _c = new(); _v = new(); var simp = new HashSet<char>(); using var r = new StreamReader(typeof(Zh).Assembly.GetManifestResourceStream("opencc.txt")!); string? l;
            while ((l = r.ReadLine()) != null) { var p = l.Split('\t'); if (p.Length < 3) continue; switch (p[0]) { case "S": _s[p[1]] = p[2]; _max = Math.Max(_max, p[1].Length); break; case "T": _t[p[1]] = p[2]; break; default: if (p[1].Length != 1) break; if (p[0] == "V") { _v[p[1][0]] = p[2][0]; break; } var c = p[2].Split(' '); if (c[0].Length == 1) { _c[p[1][0]] = c[0][0]; if (!c.Contains(p[1])) simp.Add(p[1][0]); } break; } } _simp = simp;
        }
    }
    /// <summary>中文字旁邊的半形標點改成全形。數字中間的逗號和小數點不動。</summary>
    public static string Punct(string s) => Regex.Replace(s, @"(?<=[\u3400-\u9FFF」』）])\s*([,?!:;])\s*|\s*([,?!:;])\s*(?=[\u3400-\u9FFF「『（])|(?<=[\u3400-\u9FFF」』）])\.(?=\s|$)\s*", m => m.Value.Trim() switch { "," => "，", "?" => "？", "!" => "！", ":" => "：", ";" => "；", _ => "。" });
    public static string Fix(string s) { Load(); if (!s.Any(_simp!.Contains)) return s; var a = Map(s, _s!, _max, _c!); a = Map(a, _t!, 8, _v!); return a; }
    static string Map(string s, Dictionary<string, string> d, int max, Dictionary<char, char> c)
    {
        var o = new StringBuilder(); for (int i = 0; i < s.Length;) { int n = Math.Min(max, s.Length - i); for (; n > 1; n--) if (d.TryGetValue(s.Substring(i, n), out var v)) { o.Append(v); break; } if (n <= 1) { o.Append(d.TryGetValue(s[i].ToString(), out var u) ? u : c.TryGetValue(s[i], out var x) ? x.ToString() : s[i].ToString()); n = 1; } i += n; } return o.ToString();
    }
}

public static class Srt
{
    public static string T(double s, char dot = ',') { long ms = (long)Math.Round(Math.Max(0, s) * 1000); return $"{ms / 3600000:00}:{ms / 60000 % 60:00}:{ms / 1000 % 60:00}{dot}{ms % 1000:000}"; }
    public static string Write(IEnumerable<SubLine> l) => string.Concat(l.Where(x => x.Text.Trim() != "").Select((x, i) => $"{i + 1}\n{T(x.Start)} --> {T(x.End)}\n{x.Text.Trim()}\n\n"));
    public static List<SubLine> Read(string path)
    {
        var b = File.ReadAllBytes(path); string t; if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) t = Encoding.Unicode.GetString(b, 2, b.Length - 2); else try { t = new UTF8Encoding(false, true).GetString(b); } catch { Fonts.Init(); t = Encoding.GetEncoding(950).GetString(b); }
        t = t.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n'); var o = new List<SubLine>(); if (t.Contains("[Events]")) foreach (Match m in Regex.Matches(t, @"^Dialogue:\s*[^,]*,([\d:.]+),([\d:.]+),(?:[^,]*,){6}(.*)$", RegexOptions.Multiline)) o.Add(new(P(m.Groups[1].Value), P(m.Groups[2].Value), Regex.Replace(m.Groups[3].Value, @"\{[^}]*\}", "").Replace("\\N", "\n").Replace("\\n", "\n").Trim()));
        else
        {
            var ms = Regex.Matches(t, @"^\s*((?:\d+:)?\d{1,2}:\d{2}[,.]\d{1,3})\s*-->\s*((?:\d+:)?\d{1,2}:\d{2}[,.]\d{1,3})[^\n]*\n", RegexOptions.Multiline);
            for (int i = 0; i < ms.Count; i++) { int a = ms[i].Index + ms[i].Length, e = i + 1 < ms.Count ? ms[i + 1].Index : t.Length; var body = t[a..e]; if (i + 1 < ms.Count) body = Regex.Replace(body, @"\n[^\n]*\n?\s*$", m => Regex.IsMatch(m.Value.Trim(), @"^\d*$") ? "" : m.Value); o.Add(new(P(ms[i].Groups[1].Value), P(ms[i].Groups[2].Value), Regex.Replace(body, "<[^>]+>", "").Trim())); }
        }
        if (o.Count == 0) throw new UserError("字幕檔裡找不到字幕。支援 SRT、VTT、ASS 格式。"); return o.OrderBy(x => x.Start).ToList();
        static double P(string s) => MediaInfo.ParseClock(s) ?? 0;
    }
}
