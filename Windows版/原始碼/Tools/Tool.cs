using ToolBox.Core;
using SkiaSharp;

namespace ToolBox.Tools;

// ───────── 設定項目：介面會依這些物件自動產生 ─────────
public abstract class Opt(string label)
{
    public string Label = label;
    public string? Hint;
    public Func<bool>? When;          // 只有條件成立時才顯示
    public bool View;                 // 只是切換畫面，不影響結果
    public bool NoSave;               // 密碼、名單等不記住
    public event Action? Changed;
    public void Fire() => Changed?.Invoke();
    public virtual string? Save() => null;
    public virtual void Restore(string s) { }
}
public class Choice(string label, params string[] items) : Opt(label)
{
    public string[] Items = items; string _v = items.Length > 0 ? items[0] : "";
    public string V { get => _v; set { if (_v != value) { _v = value; Fire(); } } }
    public bool Segments = items.Length <= 4 && items.Sum(i => i.Length) <= 16;   // 用按鈕排列，否則用下拉選單
    public bool Is(params string[] s) => s.Contains(_v);
    public override string Save() => _v;
    public override void Restore(string s) { if (Items.Contains(s)) _v = s; }
}
public class Num(string label, double v, double min, double max, double step = 1, string unit = "") : Opt(label)
{
    double _v = v; public readonly double Min = min, Max = max, Step = step; public readonly string Unit = unit;
    public double V { get => _v; set { value = Math.Clamp(value, Min, Max); if (_v != value) { _v = value; Fire(); } } }
    public int I => (int)Math.Round(_v);
    public override string Save() => _v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public override void Restore(string s) { if (double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d)) _v = Math.Clamp(d, Min, Max); }
}
public class Text(string label, string v = "", int lines = 1) : Opt(label)
{
    string _v = v; public readonly int Lines = lines; public string? Placeholder; public bool Password, Append;   // Append：按下常用字時加在後面
    public (string Name, string Value)[]? Presets;
    public string V { get => _v; set { value ??= ""; if (_v != value) { _v = value; Fire(); } } }
    public string[] Rows => _v.Replace("\r", "").Split('\n').Select(s => s.Trim()).Where(s => s != "").ToArray();
    public override string Save() => _v;
    public override void Restore(string s) => _v = s;
}
public class Check(string label, bool v = false) : Opt(label)
{
    bool _v = v; public bool V { get => _v; set { if (_v != value) { _v = value; Fire(); } } }
    public override string Save() => _v ? "1" : "0";
    public override void Restore(string s) => _v = s == "1";
}
public class ColorOpt(string label, string v) : Opt(label)
{
    public static readonly string[] Palette = { "#333333", "#8A8F98", "#D64550", "#E8729A", "#E08A2E", "#3E9B6E", "#3A7BD5", "#7A5CC0" }; public bool White;   // 多列白色和常用底色
    public string[] All => White ? new[] { "#FFFFFF", "#FFE08A", "#BFE3FF" }.Concat(Palette).ToArray() : Palette;
    string _v = v; public string V { get => _v; set { if (_v != value) { _v = value; Fire(); } } }
    public override string Save() => _v;
    public override void Restore(string s) { if (s.StartsWith('#')) _v = s; }
}
/// <summary>九宮格位置：0–8，左上到右下。</summary>
public class Pos(string label, int v) : Opt(label)
{
    int _v = v; public int V { get => _v; set { if (_v != value) { _v = value; Fire(); } } }
    public override string Save() => _v.ToString();
    public override void Restore(string s) { if (int.TryParse(s, out var i) && i is >= 0 and < 9) _v = i; }
}
public class FileOpt(string label) : Opt(label)
{
    public string Kind = "圖片";      // 圖片、聲音、字幕
    string? _v; public string? V { get => _v; set { _v = value; Fire(); } }
    public override string Save() => _v ?? "";
    public override void Restore(string s) { if (File.Exists(s)) _v = s; }
}
public class Note(string text) : Opt(text);
public class DateOpt(string label, DateTime v) : Opt(label)
{
    DateTime _v = v.Date; public DateTime V { get => _v; set { if (_v != value.Date) { _v = value.Date; Fire(); } } }
    public override string Save() => _v.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public override void Restore(string s) { if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) _v = d.Date; }
}

// ───────── 輸入檔案 ─────────
public class InputFile
{
    public required string Path;
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public long Size;
    public byte[] Data = Array.Empty<byte>();   // PDF 內容（已解除密碼）；圖片只在需要時讀取
    public int Pages;
    public string Range = "";
    public bool IsImage, WasEncrypted;
    public string? Password;
    public int[]? Original;                      // 只取部分頁面時，對應原檔頁碼
    public int PageNo(int i) => Original != null && i < Original.Length ? Original[i] : i + 1;
    public string Info = "";
    public double PageW, PageH;
    public MediaInfo? Media;                     // 影片或聲音檔

    public static InputFile Load(string path, bool wantImage, string? password = null, bool readOnly = false)
    {
        var f = new InputFile { Path = path };
        try { f.Size = new FileInfo(path).Length; } catch { }
        if (Img.IsImage(path))
        {
            f.IsImage = true; f.Pages = 1;
            f.Info = Units.Size(f.Size);
            if (!wantImage) { f.Data = ConvertTools.ImageToPdf(path, "配合圖片", 0, 88); f.Fill(); }
            return f;
        }
        if (wantImage) throw new UserError($"「{System.IO.Path.GetFileName(path)}」不是圖片。");
        byte[] raw;
        try { raw = File.ReadAllBytes(path); }
        catch (IOException) { throw new UserError($"無法開啟「{System.IO.Path.GetFileName(path)}」，請確認檔案存在，而且沒有被其他程式鎖住。"); }
        catch (UnauthorizedAccessException) { throw new UserError($"沒有權限讀取「{System.IO.Path.GetFileName(path)}」。"); }
        using (var v = new PdfView(raw, password))
        {
            if (v.PageCount == 0) throw new UserError("這份 PDF 沒有頁面。");
            if (!readOnly && v.Restricted) throw new PasswordNeeded(!string.IsNullOrEmpty(password), true);
            f.WasEncrypted = v.Encrypted; f.Password = password;
            f.Data = v.Encrypted ? v.Save(true) : raw;
        }
        f.Fill();
        return f;
    }
    public static InputFile For(Tool t, string path, string? password = null)
    {
        if (t.Input == In.Pages) { if (!Img.IsImage(path)) throw new UserError("這裡只能放圖片、PDF、聲音檔和 ZIP。"); return Load(path, true); }
        if (t.Input == In.Visual) { if (Img.IsImage(path)) return Load(path, true); if (!Ff.IsVideo(path)) throw new UserError("這裡只能放圖片和影片。"); var v = Ff.Probe(path); if (!v.HasVideo) throw new UserError("這個檔案沒有畫面。"); long n = new FileInfo(path).Length; return new InputFile { Path = path, Size = n, Media = v, Info = $"{v.Describe()}・{Units.Size(n)}" }; }
        if (t.Input is In.Video or In.Audio or In.Sound)
        {
            if (!Ff.IsMedia(path) || t.Input == In.Video && Ff.IsAudio(path)) throw new UserError(t.Input == In.Video ? "這裡只能放影片檔。" : "這裡只能放聲音檔或影片檔。");
            var m = Ff.Probe(path); if (t.Input == In.Video && !m.HasVideo) throw new UserError("這個檔案沒有畫面，請改用聲音工具。"); if (t.Input is In.Audio or In.Sound && !m.HasAudio) throw new UserError("這個檔案沒有聲音。");
            long z = new FileInfo(path).Length; return new InputFile { Path = path, Size = z, Media = m, Info = $"{m.Describe()}・{Units.Size(z)}" };
        }
        if (t.Input != In.TextFile) return Load(path, t.Input == In.Images, password, t.ReadOnly);
        if (!new[] { ".txt", ".md", ".markdown", ".htm", ".html" }.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant())) throw new UserError("這裡只能放文字檔（txt、md、html）。");
        var f = new InputFile { Path = path, Size = new FileInfo(path).Length }; f.Info = Units.Size(f.Size); return f;
    }
    void Fill()
    {
        using var v = new PdfView(Data); Pages = v.PageCount; (PageW, PageH) = v.Size(0);
        Info = $"{Pages} 頁・{Paper.Describe(PageW, PageH)}・{Units.Size(Size)}";
    }
}

public static class Units
{
    public static string Size(long b) => b < 1024 ? $"{b} B" : b < 1048576 ? $"{b / 1024.0:F0} KB" : $"{b / 1048576.0:F1} MB";
    public static string CnNum(int n)
    {
        const string d = "零一二三四五六七八九";
        if (n < 10) return d[n].ToString();
        if (n < 20) return "十" + (n % 10 == 0 ? "" : d[n % 10].ToString());
        if (n < 100) return d[n / 10] + "十" + (n % 10 == 0 ? "" : d[n % 10].ToString());
        return n.ToString();
    }
    public static string SafeName(string s)
    {
        s = string.Concat(s.Trim().Select(c => "\\/:*?\"<>|".Contains(c) || c < ' ' ? '_' : c)).Trim('.', ' ');
        return s == "" ? "未命名" : s.Length > 60 ? s[..60] : s;
    }
    public static string RocDate(DateTime t) => $"民國{t.Year - 1911}年{t.Month}月{t.Day}日";
}

// ───────── 執行工作 ─────────
public class Job(List<InputFile> files, string outDir, CancellationToken ct, Action<double, string>? report = null)
{
    public readonly List<InputFile> Files = files;
    public readonly string OutDir = outDir;
    public readonly CancellationToken Ct = ct;
    public readonly List<string> Outputs = new();
    public readonly List<string> Notes = new();
    public bool Sampled, Preview;
    /// <summary>只給預覽看、按輸出時不會產生的檔案。</summary>
    public readonly HashSet<string> PreviewOnly = new();
    /// <summary>預覽時影音只做前面一小段；輸出時傳回原本長度。</summary>
    public double Limit(double len, double max) { if (!Preview || len <= max + 1) return len; Sampled = true; return max; }
    /// <summary>執行一次 ffmpeg，進度算在第 i 份（共 n 份）。</summary>
    public string Ff(IEnumerable<string> args, double total, int i = 0, int n = 1, string what = "處理中", string level = "warning") => Core.Ff.Run(args, Ct, total, p => Step(i + p, n, what), level);
    public CancellationToken Token => Ct;
    public void Step(double done, double total, string what = "處理中") { Ct.ThrowIfCancellationRequested(); report?.Invoke(total <= 0 ? 0 : done / total, what); }
    public string NewPath(string name)
    {
        string ext = Path.GetExtension(name), b = Units.SafeName(Path.GetFileNameWithoutExtension(name)), p = Path.Combine(OutDir, b + ext);
        for (int i = 2; File.Exists(p); i++) p = Path.Combine(OutDir, $"{b} ({i}){ext}");
        Outputs.Add(p); return p;
    }
    public void Write(string name, byte[] data) { Ct.ThrowIfCancellationRequested(); File.WriteAllBytes(NewPath(name), data); }
    public void WriteText(string name, string s) => File.WriteAllText(NewPath(name), s.Replace("\r\n", "\n").Replace("\n", Environment.NewLine), new System.Text.UTF8Encoding(true));
}

/// <summary>Visual 收圖片和影片；Video 只收影片；Audio 收聲音，也收影片（取聲音）；Sound 相同，但檔案順序有意義。</summary>
public enum In { None, Pdf, PdfList, Images, TextFile, Video, Audio, Sound, Visual, Pages }
public enum Cat { 影片, 聲音, 圖片, 小幫手, 教學, 行政, 整理, 轉換, 檢查 }

public abstract class Tool
{
    public string Id = "", Name = "", Desc = "", Icon = "", Keys = "", Tip = "";
    public Cat Cat;
    public In Input = In.Pdf;
    public int MaxFiles = 999, MinFiles = 1;
    public bool Slow;            // 預覽時先做前幾頁
    public bool PickPages;       // 顯示「只處理這些頁」
    public bool ReadOnly;        // 不修改原檔，不要求權限密碼
    public bool OneOutput;       // 不管放幾份，都只輸出一個檔案
    public bool Ordered;         // 檔案順序有意義，可以上下移
    public int Samples = 3;      // 預覽時最多先做幾份
    public string SampleNote = "先預覽前面幾頁，輸出時會處理全部。";
    public string? EditorKind;   // annot / organize / crop / names / timeline / region / lines / record / null
    public readonly Text Pick = new("只處理這些頁") { Placeholder = "空白＝全部，例如 1-3, 5, 8-", NoSave = true };
    public readonly List<Opt> Opts = new();
    public event Action? OptsChanged;                       // 設定項目本身增減（例如表單欄位）
    protected void RaiseOptsChanged() => OptsChanged?.Invoke();
    protected T Add<T>(T o) where T : Opt { Opts.Add(o); return o; }
    public virtual void FilesChanged(List<InputFile> files) { }
    /// <summary>還不能執行時傳回原因（顯示在預覽區）。</summary>
    public virtual string? NotReady(List<InputFile> files) => null;
    public abstract void Run(Job job);

    public const int SamplePages = 5;
    /// <summary>預覽和輸出都走這裡，所以看到的就是會存出來的檔案。</summary>
    public Job Execute(List<InputFile> files, string outDir, bool preview, CancellationToken ct, Action<double, string>? report = null)
    {
        Fonts.Init(); Directory.CreateDirectory(outDir);
        bool sampled = false; var list = new List<InputFile>();
        foreach (var f in files)
        {
            if (preview && Slow && list.Count >= Samples) { sampled = true; break; }
            var g = f;
            if (Input == In.Pdf && !f.IsImage || Input == In.Pdf)
            {
                var pages = PickPages && Pick.V.Trim() != "" ? Ranges.Parse(Pick.V, f.Pages) : null;
                if (preview && Slow && (pages?.Count ?? f.Pages) > SamplePages) { sampled = true; pages = (pages ?? Enumerable.Range(1, f.Pages).ToList()).Take(SamplePages).ToList(); }
                if (pages != null && !(pages.Count == f.Pages && pages.SequenceEqual(Enumerable.Range(1, f.Pages))))
                    g = new InputFile { Path = f.Path, Size = f.Size, Data = Pdf.Extract(f.Data, pages), Pages = pages.Count, Original = pages.ToArray(), PageW = f.PageW, PageH = f.PageH, Info = f.Info };
            }
            list.Add(g);
        }
        var job = new Job(list, outDir, ct, report) { Sampled = sampled, Preview = preview };
        Run(job);
        if (job.Outputs.Count == 0) throw new UserError("沒有產生任何結果，請檢查設定。");
        return job;
    }
}

/// <summary>每份檔案各自處理，可以一次放很多份。</summary>
public abstract class EachTool : Tool
{
    protected string Suffix = "";
    protected abstract byte[] One(Job job, InputFile f, Action<double> step);
    public override void Run(Job job)
    {
        for (int i = 0; i < job.Files.Count; i++)
        {
            var f = job.Files[i]; int n = i;
            job.Step(i, job.Files.Count, f.Name);
            job.Write($"{f.Name}_{Suffix}.pdf", One(job, f, p => job.Step(n + p, job.Files.Count, f.Name)));
        }
    }
}

public static class Registry
{
    public static readonly (Cat Cat, string Title, string Desc)[] Cats =
    {
        (Cat.影片, "影片工具", "轉檔、剪接、字幕"), (Cat.聲音, "聲音工具", "剪接、錄音、朗讀、逐字稿"), (Cat.圖片, "圖片工具", "批次處理、去背、拼貼"), (Cat.小幫手, "課堂小幫手", "行事曆、QR Code、考試時鐘"),
        (Cat.教學, "教學好幫手", "學習單、考卷、教室布置"), (Cat.行政, "行政小管家", "公文附件、成果、簽章"), (Cat.整理, "頁面整理", "拆分、排序、裁切、掃描"),
        (Cat.轉換, "格式轉換", "圖片、文字、Excel 互轉"), (Cat.檢查, "保護與檢查", "密碼、比對、健檢"),
    };
    static readonly Func<Tool>[] Makers =
    {
        () => new ReelTool(), () => new LessonTool(), () => new TapSubTool(), () => new VideoConvertTool(), () => new VideoTrimTool(), () => new VideoMergeTool(), () => new VideoCompressTool(), () => new VideoShapeTool(), () => new VideoMusicTool(), () => new VideoMarkTool(), () => new VideoSpeedTool(), () => new VideoGifTool(), () => new AutoSubTool(), () => new SubtitleTool(), () => new VideoAudioTool(), () => new DownloadTool(),
        () => new AudioConvertTool(), () => new AudioTrimTool(), () => new AudioMergeTool(), () => new AudioLevelTool(), () => new AudioCleanTool(), () => new AudioSpeedTool(), () => new ListeningTool(), () => new RecordTool(), () => new SpeakTool(), () => new TranscribeTool(),
        () => new ImageConvertTool(), () => new ImageMarkTool(), () => new ImageHideTool(), () => new ImageCleanTool(), () => new CollageTool(), () => new CutoutTool(),
        () => new CalendarTool(), () => new CommentTool(), () => new QrTool(), () => new ClockTool(), () => new WebTool(), WebTool.ExamFigure, WebTool.MindMap,
        () => new PracticeTool(), () => new NameMergeTool(), () => new CoverTool(), () => new ClassSplitTool(), () => new NUpTool(), () => new HalfTool(), () => new BookletTool(), () => new PosterTool(),
        () => new BinderTool(), () => new SignTool(), () => new RedactTool(), () => new WatermarkTool(), () => new PageNumberTool(), () => new CompressTool(), () => new PhotoBookTool(), () => new FormTool(),
        () => new OrganizeTool(), () => new SplitTool(), () => new CropTool(), () => new ResizeTool(), () => new InterleaveTool(), () => new EnhanceTool(),
        () => new ImagesToPdfTool(), () => new PdfToImagesTool(), () => new ExtractTextTool(), () => new ExtractTableTool(), () => new ExtractImagesTool(), () => new TextToPdfTool(), () => new OcrTool(),
        () => new EncryptTool(), () => new DecryptTool(), () => new MetaTool(), () => new CompareTool(), () => new BookmarkTool(), () => new FindTool(), () => new InspectTool(),
    };
    public static readonly List<Tool> All = Makers.Select(m => m()).ToList();
    public static Tool New(string id) => Makers[All.FindIndex(t => t.Id == id)]();
}
