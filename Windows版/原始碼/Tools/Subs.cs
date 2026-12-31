using System.IO.Compression;
using System.Text;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>可以逐句編輯文字的工具：逐字稿、自動字幕、燒字幕。</summary>
public interface ILines
{
    List<SubLine> Lines { get; } bool CanListen { get; } SpeechModel Model { get; } string Lang { get; } string Hint { get; } bool ForScreen { get; } void SetLines(IEnumerable<SubLine> l, bool raw);
}

static class SpeechOpts
{
    public static Choice Model() => new("辨識方式", SpeechModel.All.Select(m => m.Name).ToArray()) { Segments = false, Hint = "第一次使用要下載辨識檔（180 或 550 MB），之後不用網路" };
    public static Choice Lang() => new("說的語言", Speech.Langs.Select(l => l.Name).ToArray()) { Segments = false };
    public static Text Words() => new("人名、專有名詞（可不填）") { Placeholder = "例如：王大明主任、閱讀磐石、桌球隊", Hint = "先告訴它會出現哪些詞，比較不會聽錯" };
}

public class TranscribeTool : AudioTool, ILines
{
    readonly Choice model, lang; readonly Text words; readonly Check word, txt, srt; readonly Choice para; List<SubLine> _l = new();
    public List<SubLine> Lines => _l; public bool CanListen => true; public SpeechModel Model => SpeechModel.All.First(m => m.Name == model.V); public string Lang => Speech.Langs.First(l => l.Name == lang.V).Code; public string Hint => words.V; public bool ForScreen => false;
    public void SetLines(IEnumerable<SubLine> l, bool raw) => _l = l.ToList();
    public TranscribeTool()
    {
        Id = "transcribe"; Name = "錄音轉逐字稿"; Icon = "text-box-edit"; EditorKind = "lines"; MaxFiles = 1; Slow = false; Desc = "會議、訪談錄音變成文字，不上傳"; Keys = "逐字稿 會議記錄 語音辨識 聽打 訪談 紀錄 whisper"; Tip = "人名、專有名詞容易聽錯，請自己核對。";
        model = Add(SpeechOpts.Model()); lang = Add(SpeechOpts.Lang()); words = Add(SpeechOpts.Words()); para = Add(new Choice("文字排法", "分段，附時間", "分段，不附時間", "一句一行，附時間")); word = Add(new Check("Word 檔", true)); txt = Add(new Check("純文字檔", true)); srt = Add(new Check("字幕檔（SRT）"));
    }
    public override void FilesChanged(List<InputFile> f) => _l = new();
    public override string? NotReady(List<InputFile> f) => _l.Count == 0 ? "請到「編輯」按「開始辨識」。" : !word.V && !txt.V && !srt.V ? "請至少選擇一種檔案。" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; var p = Paras(); if (word.V) File.WriteAllBytes(job.NewPath(f.Name + "_逐字稿.docx"), Docx.Make(f.Name + " 逐字稿", $"錄音長度 {MediaInfo.Clock(f.Media!.Duration)}，由電腦辨識，請核對人名和數字。", p));
        if (txt.V) job.WriteText(f.Name + "_逐字稿.txt", string.Join("\n\n", p.Select(x => (x.Time == "" ? "" : $"[{x.Time}] ") + x.Text)) + "\n"); if (srt.V) job.WriteText(f.Name + ".srt", Srt.Write(Speech.Shorten(_l, 20))); job.Notes.Add($"共 {_l.Sum(x => x.Text.Length):N0} 字");
    }
    /// <summary>停頓超過 2 秒，或一段太長又剛好講完一句時換段。</summary>
    List<(string Time, string Text)> Paras()
    {
        bool time = para.V.EndsWith("附時間") && !para.V.Contains("不附"); var o = new List<(string, string)>(); if (para.V[0] == '一') return _l.Where(x => x.Text.Trim() != "").Select(x => (MediaInfo.Clock(x.Start), x.Text.Trim())).ToList(); var sb = new StringBuilder(); double st = 0, last = 0;
        foreach (var x in _l) { var t = x.Text.Trim(); if (t == "") continue; if (sb.Length > 0 && (x.Start - last > 2 || sb.Length > 160 && "。！？!?.".Contains(sb[^1]) || sb.Length > 400)) Push(); if (sb.Length == 0) st = x.Start; else if (!"，。！？；：、,.!?;:".Contains(sb[^1]) && !"，。！？；：、,.!?".Contains(t[0])) sb.Append(sb[^1] < 0x2E80 && t[0] < 0x2E80 ? " " : "，"); else if (sb[^1] < 0x2E80 && t[0] < 0x2E80) sb.Append(' '); sb.Append(t); last = x.End; } if (sb.Length > 0) Push(); return o;
        void Push() { if (sb[^1] >= 0x2E80 && !"，。！？；：、".Contains(sb[^1])) sb.Append('。'); o.Add((time ? MediaInfo.Clock(st) : "", sb.ToString())); sb.Clear(); }
    }
}

/// <summary>字幕樣式和燒錄，自動字幕和燒字幕共用。</summary>
public abstract class SubBase : VideoTool, ILines
{
    protected List<SubLine> L = new(); protected Choice font = null!, bg = null!, pos = null!, q = null!; protected Num size = null!; protected ColorOpt color = null!;
    public List<SubLine> Lines => L; public virtual bool CanListen => false; public virtual SpeechModel Model => SpeechModel.All[0]; public virtual string Lang => "zh"; public virtual string Hint => ""; public bool ForScreen => true;
    public virtual void SetLines(IEnumerable<SubLine> l, bool raw) => L = l.ToList();
    protected SubBase() { EditorKind = "lines"; MaxFiles = 1; Slow = false; SampleNote = "先預覽 12 秒，輸出時會處理完整影片。"; }
    protected void Style(Func<bool>? on) { Fonts.Init(); font = Add(new Choice("字型", Fonts.Names) { Segments = false, When = on }); size = Add(new Num("字幕大小", 6, 3, 15, 0.5, "%") { Hint = "佔畫面高度的比例", When = on }); color = Add(new ColorOpt("文字顏色", "#FFFFFF") { White = true, When = on }); bg = Add(new Choice("文字底色", "描邊", "半透明底", "沒有") { When = on }); pos = Add(new Choice("位置", "下方", "上方") { When = on }); q = Add(Quality()); q.When = on; }
    protected void Burn(Job job, InputFile f, string output)
    {
        var m = f.Media!; int w = Ff.Even(m.W), h = Ff.Even(m.H); double len = job.Limit(m.Duration, Sec), from = job.Sampled ? Math.Clamp(L.First().Start - 1, 0, m.Duration - len) : 0, to = from + len; var dir = Directory.CreateTempSubdirectory("ToolBox_").FullName; bool top = pos.V == "上方";
        try
        {
            // 每句畫成一張透明圖，再依時間換圖，不同電腦看起來都一樣
            double fs = Math.Min(w, h) * size.V / 100 * (h > w ? 0.8 : 1); int sh = Ff.Even(Math.Min(h, fs * 1.4 * 4)); void Pic(string name, string t) { using var b = t == "" ? new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(w, sh, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Premul)) : Overlay.Text(w, sh, t, top ? 1 : 7, fs, font.V, color.V, bg.V); if (t == "") b.Erase(SkiaSharp.SKColors.Transparent); File.WriteAllBytes(Path.Combine(dir, name), Img.Encode(b, ".png")); }
            Pic("blank.png", ""); var list = new StringBuilder("ffconcat version 1.0\n"); double at = from; int i = 0; void Put(string file, double d) { if (d > 0.001) list.Append($"file {file}\nduration {d.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)}\n"); }
            var show = L.Where(x => x.Text.Trim() != "" && x.End > from && x.Start < to).OrderBy(x => x.Start).ToList();
            for (int k = 0; k < show.Count; k++) { job.Step(k * 0.1, show.Count, "製作字幕"); var x = show[k]; double a = Math.Max(at, x.Start), b = Math.Min(to, x.End); if (k + 1 < show.Count) b = Math.Min(b, Math.Max(a, show[k + 1].Start)); if (b - a < 0.03) continue; Put("blank.png", a - at); var n = $"s{i++}.png"; Pic(n, x.Text.Trim()); Put(n, b - a); at = b; } Put("blank.png", Math.Max(0.1, to - at + 1)); list.Append("file blank.png\n");
            var lp = Path.Combine(dir, "list.txt"); File.WriteAllText(lp, list.ToString()); var a2 = new List<string> { "-ss", N(from), "-t", N(len), "-i", m.Path, "-f", "concat", "-safe", "0", "-i", lp, "-filter_complex", $"[0:V:0]{Ff.Clean(m)}[v];[1:v]format=rgba[s];[v][s]overlay=0:{(top ? (int)(h * 0.03) : h - sh - (int)(h * 0.02))}:eof_action=pass,format=yuv420p[o]", "-map", "[o]" };
            if (m.HasAudio) a2.AddRange(new[] { "-map", "0:a:0" }); a2.AddRange(Ff.VideoCodec(".mp4", Q(q), m.HasAudio)); a2.AddRange(new[] { "-t", N(len), output }); Ff.Run(a2, job.Token, len, p => job.Step(0.1 + p * 0.9, 1, "把字幕放進影片"));
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class AutoSubTool : SubBase
{
    readonly Choice model, lang, output; readonly Text words; readonly Num max; List<SubLine> _raw = new(); public List<SubLine> Raw => _raw;
    public override bool CanListen => true; public override SpeechModel Model => SpeechModel.All.First(m => m.Name == model.V); public override string Lang => Speech.Langs.First(l => l.Name == lang.V).Code; public override string Hint => words.V;
    public override void SetLines(IEnumerable<SubLine> l, bool raw) { L = l.ToList(); if (raw) { _raw = L; L = Speech.Shorten(_raw, (int)max.V); } }
    public AutoSubTool()
    {
        Id = "autosub"; Name = "影片自動上字幕"; Icon = "subtitles"; Desc = "自動聽打成字幕，可以修改再輸出"; Keys = "字幕 上字幕 聽打 語音辨識 srt cc whisper 自動"; Tip = "輸出前請把每句看過一次，錯字可以直接改。";
        model = Add(SpeechOpts.Model()); lang = Add(SpeechOpts.Lang()); words = Add(SpeechOpts.Words()); max = Add(new Num("每句最多", 18, 8, 40, 1, "字")); output = Add(new Choice("輸出成", "有字幕的影片", "字幕檔（SRT）", "兩種都要")); Style(() => output.V != "字幕檔（SRT）"); max.Changed += () => { if (_raw.Count > 0) L = Speech.Shorten(_raw, (int)max.V); };
    }
    public override void FilesChanged(List<InputFile> f) { L = new(); _raw = new(); }
    public override string? NotReady(List<InputFile> f) => !f[0].Media!.HasAudio ? "這部影片沒有聲音，無法辨識。" : L.Count == 0 ? "請到「編輯」按「開始辨識」。" : null;
    public override void Run(Job job) { var f = job.Files[0]; if (output.V != "字幕檔（SRT）") Burn(job, f, job.NewPath(f.Name + "_字幕.mp4")); if (output.V != "有字幕的影片") job.WriteText(f.Name + ".srt", Srt.Write(L)); job.Notes.Add($"共 {L.Count} 句字幕"); }
}

public class SubtitleTool : SubBase
{
    readonly FileOpt srt; readonly Num shift; string? _loaded; double _by;
    public SubtitleTool()
    {
        Id = "subtitle"; Name = "字幕檔燒進影片"; Icon = "subtitles-outline"; Desc = "把 SRT 字幕固定在畫面上"; Keys = "字幕 srt vtt ass 燒錄 內嵌 字型"; srt = Add(new FileOpt("字幕檔") { Kind = "字幕", NoSave = true }); shift = Add(new Num("字幕提早或延後", 0, -60, 60, 0.1, "秒") { NoSave = true, Hint = "字幕太早出現就調大，太晚就調小" }); Style(null);
        srt.Changed += () => { _kept = false; if (srt.V == null || srt.V == _loaded) return; _loaded = srt.V; try { L = Srt.Read(srt.V); _by = 0; Err = null; Shift(); } catch (UserError e) { L = new(); Err = e.Message; } RaiseLines?.Invoke(); }; shift.Changed += () => { Shift(); RaiseLines?.Invoke(); };
    }
    /// <summary>從工作檔放回字幕，保留改過的文字；字幕檔不在了也能繼續。</summary>
    public void Resume(List<SubLine> l) { L = l; _loaded = srt.V; _by = shift.V; _kept = L.Count > 0; Err = null; }
    bool _kept; string? Err; public event Action? RaiseLines; void Shift() { double d = shift.V - _by; _by = shift.V; foreach (var x in L) { x.Start += d; x.End += d; } }
    public override string? NotReady(List<InputFile> f) => Err ?? (srt.V == null && !_kept ? "請在左邊選擇字幕檔。" : L.All(x => x.Start > f[0].Media!.Duration || x.End < 0) ? "字幕的時間都在影片長度之外，請確認是同一部影片的字幕。" : null);
    public override void Run(Job job) { var f = job.Files[0]; Burn(job, f, job.NewPath(f.Name + "_字幕.mp4")); job.Notes.Add($"共 {L.Count} 句字幕"); }
}

/// <summary>最簡單的 Word 檔：標題、說明、段落。</summary>
public static class Docx
{
    static string X(string s) => new string(s.Where(c => c >= ' ' || c == '\t').ToArray()).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    public static byte[] Make(string title, string note, List<(string Time, string Text)> paras)
    {
        const string F = "<w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:eastAsia=\"微軟正黑體\"/>"; string R(string t, string pr) => $"<w:r><w:rPr>{F}{pr}</w:rPr><w:t xml:space=\"preserve\">{X(t)}</w:t></w:r>"; var b = new StringBuilder(); b.Append($"<w:p><w:pPr><w:spacing w:after=\"80\"/></w:pPr>{R(title, "<w:b/><w:sz w:val=\"36\"/>")}</w:p><w:p><w:pPr><w:spacing w:after=\"240\"/></w:pPr>{R(note, "<w:color w:val=\"777777\"/><w:sz w:val=\"20\"/>")}</w:p>");
        foreach (var (t, s) in paras) b.Append($"<w:p><w:pPr><w:spacing w:after=\"160\" w:line=\"360\" w:lineRule=\"auto\"/></w:pPr>{(t == "" ? "" : R($"[{t}] ", "<w:color w:val=\"7B57C2\"/><w:sz w:val=\"20\"/>"))}{R(s, "<w:sz w:val=\"24\"/>")}</w:p>");
        var ms = new MemoryStream(); using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void W(string n, string s) { using var o = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); o.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + s); }
            W("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            W("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            W("word/document.xml", $"<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{b}<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\" w:header=\"600\" w:footer=\"600\" w:gutter=\"0\"/></w:sectPr></w:body></w:document>");
        }
        return ms.ToArray();
    }
    /// <summary>預覽用：讀出每段文字。</summary>
    public static string Text(string path) { using var z = ZipFile.OpenRead(path); using var r = new StreamReader(z.GetEntry("word/document.xml")!.Open()); var d = System.Xml.Linq.XDocument.Parse(r.ReadToEnd()); System.Xml.Linq.XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"; return string.Join("\n\n", d.Descendants(w + "p").Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value)))); }
}
