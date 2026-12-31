using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>
/// 工作檔（.gbox）：記住一個工具的檔案、設定和編輯內容，之後可以再開啟修改。
/// 格式是 zip：project.json，加上選擇一起存進去的檔案。密碼不會存。
/// </summary>
public class WorkFile
{
    public const string Ext = ".gbox"; const int Newest = 1; const string Main = "project.json";
    public class Item { public string Path = ""; public string? Rel, Zip; public long Size, Time; public string Range = ""; internal string? Found; internal bool Changed; public string FileName => System.IO.Path.GetFileName(Path.Replace('\\', '/')); }
    public class Setting { public string Label = "", Value = ""; public int File = -1; }
    public class PageRef { public int File = -1, Page, Rotate; public double W, H; }

    public int Format = Newest; public string Tool = "", App = "", Pc = ""; public bool Embed;
    /// <summary>前面 Inputs 個是放進工具的檔案，後面是設定裡選的圖片、音樂等。</summary>
    public List<Item> Files = new(); public int Inputs;
    public List<Setting> Settings = new(); public string Pick = "";
    public List<Annot>? Annots; public List<Seg>? Segs; public List<SubLine>? Lines, Raw; public List<List<Region>?>? Areas; public List<PageRef>? Pages; public double[]? Box; public List<ReelItem>? Reel; public List<PageSound>? Lesson; public List<PageSound>? Songs; public Dictionary<string, int>? Marks; public List<CommentTool.Student>? Class; public int Wav = -1;
    public class PageSound { public int File = -1, Kind, Repeat = 1; public string Script = ""; }

    static readonly HashSet<string> Can = new("comment calendar lesson tapsub reel vtrim vmerge vshape vmusic vmark vgif autosub subtitle atrim amerge listening record speak transcribe imark ihide collage cutout qr clock practice names cover classsplit merge sign redact watermark pagenumber photobook form organize crop txt2pdf img2pdf bookmark".Split(' '));
    /// <summary>輸出後常需要再修改的工具才有工作檔；單純轉檔、檢查的工具沒有。</summary>
    public static bool Supports(Tool t) => Can.Contains(t.Id);
    /// <summary>工作檔裡有還沒遮住的內容，不能直接給別人。</summary>
    public static bool Sensitive(Tool t) => t.Id is "redact" or "cover" or "ihide";
    public static bool Is(string p) => p.EndsWith(Ext, StringComparison.OrdinalIgnoreCase);

    static readonly JsonSerializerOptions J = new() { IncludeFields = true, IgnoreReadOnlyProperties = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    // 從工作檔解開的暫存檔 → 原本的位置和時間，再存檔時要沿用
    static readonly Dictionary<string, Item> Unpacked = new();
    static string PcId => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("gbox" + Environment.MachineName)))[..12];

    // ───────── 存 ─────────
    public static WorkFile From(Tool t, List<InputFile> files)
    {
        if (t is SpeakTool) files = new();   // 文字已經讀進設定裡，不用再記原本的文字檔
        var w = new WorkFile { Tool = t.Id, App = typeof(WorkFile).Assembly.GetName().Version!.ToString(3), Pc = PcId, Pick = t.Pick.V, Inputs = files.Count };
        foreach (var f in files) { var i = Of(f.Path); i.Range = f.Range; w.Files.Add(i); }
        int AddFile(string p) { w.Files.Add(Of(p)); return w.Files.Count - 1; }
        foreach (var o in t.Opts) if (!o.View && o.Save() is { } v && o is not Text { Password: true }) w.Settings.Add(o is FileOpt ? new() { Label = o.Label, File = v == "" ? -1 : AddFile(v) } : new() { Label = o.Label, Value = v });
        if (t is AnnotTool a) w.Annots = a.Items.ToList(); if (t is NameMergeTool n) w.Annots = n.Fields.ToList(); if (t is ITimeline l) w.Segs = l.Segs.ToList(); if (t is ILines s) w.Lines = s.Lines.ToList(); if (t is AutoSubTool u) w.Raw = u.Raw.ToList();
        if (t is IRegions r) w.Areas = files.Select(f => r.Areas.TryGetValue(f, out var x) && !(r.Crop && x.All(y => y.Full)) && x.Count > 0 ? x.ToList() : null).ToList();
        if (t is OrganizeTool g) w.Pages = g.Pages.Select(p => new PageRef { File = p.File == null ? -1 : files.IndexOf(p.File), Page = p.Page, Rotate = p.Rotate, W = p.W, H = p.H }).ToList();
        if (t is LessonTool le) { w.Lesson = files.Select(le.Of).Select(p => new PageSound { File = p.Audio == null ? -1 : AddFile(p.Audio), Kind = p.Kind, Script = p.Script }).ToList(); w.Songs = le.Songs.Select(s => new PageSound { File = AddFile(s.Path), Repeat = s.Repeat }).ToList(); }
        if (t is CalendarTool cal) w.Marks = cal.Marks.OrderBy(x => x.Key).ToDictionary(x => x.Key, x => x.Value);
        if (t is CommentTool cm) w.Class = cm.Students.Select(s => new CommentTool.Student { No = s.No, Name = s.Name, Traits = s.Traits, Style = s.Style, Result = s.Result }).ToList();
        if (t is ReelTool re) w.Reel = files.Select(re.Of).ToList();
        if (t is CropTool c) w.Box = new[] { c.Box.L, c.Box.T, c.Box.R, c.Box.B }; if (t is RecordTool { Wav: { } wav }) w.Wav = AddFile(wav);
        return w;
    }
    static Item Of(string p)
    {
        try { p = System.IO.Path.GetFullPath(p); } catch { } if (Unpacked.TryGetValue(p, out var u)) return new Item { Path = u.Path, Size = u.Size, Time = u.Time, Found = p };
        var i = new Item { Path = p, Found = p }; try { var f = new FileInfo(p); i.Size = f.Length; i.Time = f.LastWriteTimeUtc.Ticks; } catch { } return i;
    }
    /// <summary>內容有沒有改變，用這串文字比較。</summary>
    public string Print() { var (e, z, r) = (Embed, Files.Select(f => (f.Zip, f.Rel)).ToList(), App); Embed = false; App = ""; foreach (var f in Files) f.Zip = f.Rel = null; var s = JsonSerializer.Serialize(this, J); (Embed, App) = (e, r); for (int i = 0; i < Files.Count; i++) (Files[i].Zip, Files[i].Rel) = z[i]; return s; }
    bool Must(int i) => i == Wav || Unpacked.ContainsKey(Files[i].Found!);
    public long Size => Files.Where(f => f.Found != null).DistinctBy(f => f.Found).Sum(f => f.Size);
    /// <summary>可以選擇要不要一起存的檔案數；錄音一定會存。</summary>
    public int Optional => Files.Where((_, i) => i != Wav).Select(f => f.Found).Distinct().Count();
    public bool MustEmbed => Files.Where((_, i) => i != Wav).Any(f => Unpacked.ContainsKey(f.Found!));

    /// <summary>先寫到旁邊的暫存檔再換上去，中途失敗也不會弄壞原本的工作檔。</summary>
    public void Write(string path, bool embed, Action<double>? step = null)
    {
        Embed = embed; var dir = Path.GetDirectoryName(Path.GetFullPath(path))!; var tmp = path + ".tmp"; var done = new Dictionary<string, string>(); double total = Math.Max(1, Files.Sum(f => f.Size)), n = 0;
        try
        {
            using (var fs = File.Create(tmp)) using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                for (int i = 0; i < Files.Count; i++)
                {
                    var f = Files[i]; f.Zip = null; try { var rel = Path.GetRelativePath(dir, Path.GetFullPath(f.Path)); f.Rel = Path.IsPathRooted(rel) ? null : rel.Replace('\\', '/'); } catch { f.Rel = null; }
                    if (!embed && !Must(i)) continue; if (done.TryGetValue(f.Found!, out var had)) { f.Zip = had; continue; }
                    if (!File.Exists(f.Found)) throw new UserError($"找不到「{f.FileName}」，它可能被移動或刪除了。"); f.Zip = done[f.Found!] = $"files/{i}{Path.GetExtension(f.FileName).ToLowerInvariant()}"; using var a = new FileStream(f.Found!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); using var b = z.CreateEntry(f.Zip, i == Wav ? CompressionLevel.Fastest : CompressionLevel.NoCompression).Open(); var buf = new byte[1 << 20]; int k; while ((k = a.Read(buf)) > 0) { b.Write(buf, 0, k); step?.Invoke(Math.Min(1, (n += k) / total)); }
                }
                using var m = z.CreateEntry(Main).Open(); JsonSerializer.Serialize(m, this, J);
            }
            File.Move(tmp, path, true);
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
    }

    // ───────── 讀 ─────────
    public static WorkFile Read(string path)
    {
        WorkFile w;
        try { using var z = ZipFile.OpenRead(path); using var s = (z.GetEntry(Main) ?? throw new InvalidDataException()).Open(); w = JsonSerializer.Deserialize<WorkFile>(s, J)!; }
        catch (Exception e) when (e is InvalidDataException or JsonException) { throw new UserError("這個檔案不是工作檔，或已經損壞。"); }
        catch (FileNotFoundException) { throw new UserError("找不到這個工作檔，它可能被移動、改名或刪除了。"); }
        catch (DirectoryNotFoundException) { throw new UserError("找不到這個工作檔，它可能被移動、改名或刪除了。"); }
        if (w.Format > Newest) throw new UserError("這個工作檔是用較新版本的剛好全能工具箱存的，請先更新程式再開啟。"); if (!Can.Contains(w.Tool) || w.Inputs < 0 || w.Inputs > w.Files.Count || w.Wav >= w.Files.Count) throw new UserError("這個檔案不是工作檔，或已經損壞。"); return w;
    }
    /// <summary>找出每個檔案現在的位置，傳回找不到的。extra 是使用者另外指定的資料夾。</summary>
    public List<Item> Locate(string path, string? extra = null)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!; ZipArchive? z = null; bool same = Pc == PcId;
        // 別台電腦存的網路路徑不要去連
        static bool Net(string p) => p.StartsWith(@"\\") || p.StartsWith("//"); bool Ok(string p) => same || !Net(p);
        try
        {
            foreach (var f in Files.Where(f => f.Found == null))
            {
                bool Fits(string? p, out FileInfo i) { i = null!; if (string.IsNullOrEmpty(p)) return false; try { i = new FileInfo(p); return i.Exists; } catch { return false; } }
                var tries = new[] { extra == null ? null : Path.Combine(extra, f.FileName), Ok(f.Path) && Path.IsPathFullyQualified(f.Path) ? f.Path : null, f.Rel != null && !Path.IsPathRooted(f.Rel) ? Path.Combine(dir, f.Rel) : null, Path.Combine(dir, f.FileName) };
                if (f.Zip != null)
                {
                    // 原檔沒有變動就直接用，不然用工作檔裡的那一份
                    if ((Wav < 0 || f != Files[Wav]) && tries.FirstOrDefault(p => Fits(p, out var i) && i.Length == f.Size && Math.Abs(i.LastWriteTimeUtc.Ticks - f.Time) < TimeSpan.TicksPerSecond * 2) is { } ok) { f.Found = Path.GetFullPath(ok); continue; }
                    var e = (z ??= ZipFile.OpenRead(path)).GetEntry(f.Zip) ?? throw new UserError("這個工作檔已經損壞，裡面少了檔案。"); var name = string.Concat(f.FileName.Select(c => "\\/:*?\"<>|".Contains(c) || c < ' ' ? '_' : c)).TrimEnd('.', ' '); if (name == "" || name.All(c => c == '.')) name = "檔案"; var to = Path.Combine(UI.Temp.New(), name);
                    if (Files.FirstOrDefault(x => x.Zip == f.Zip && x.Found != null && Unpacked.ContainsKey(x.Found)) is { } twin) { f.Found = twin.Found; continue; } e.ExtractToFile(to, true); if (f.Time > 0) File.SetLastWriteTimeUtc(to, new DateTime(f.Time, DateTimeKind.Utc)); Unpacked[to] = new Item { Path = f.Path, Size = f.Size, Time = f.Time }; f.Found = to;
                }
                else if (tries.FirstOrDefault(p => Fits(p, out _)) is { } p) { f.Found = Path.GetFullPath(p); f.Changed = new FileInfo(p).Length != f.Size; }
            }
        }
        finally { z?.Dispose(); }
        return Files.Where(f => f.Found == null).ToList();
    }
    /// <summary>建立工具並放回所有內容。要先執行 Locate；notes 是需要告訴使用者的事。</summary>
    public async Task<(Tool Tool, List<InputFile> Files)> Build(List<string> notes, Func<string, string, Task<string?>> password)
    {
        var t = Registry.New(Tool); var by = new InputFile?[Inputs]; var files = new List<InputFile>();
        for (int i = 0; i < Inputs; i++)
        {
            var f = Files[i]; string? pw = null; if (f.Found == null) { notes.Add($"「{f.FileName}」找不到，沒有放進來。"); continue; } if (f.Changed) notes.Add($"「{f.FileName}」在存檔後改過，請檢查內容和位置。");
            while (true)
            {
                try { var k = pw; by[i] = await Task.Run(() => InputFile.For(t, f.Found, k)); by[i]!.Range = f.Range; files.Add(by[i]!); break; }
                catch (PasswordNeeded e) { pw = await password(f.FileName, e.Message); if (pw == null) { notes.Add($"「{f.FileName}」需要密碼，沒有放進來。"); break; } }
                catch (Exception e) { notes.Add($"「{f.FileName}」{(e is UserError ? e.Message : "無法讀取（" + e.Message + "）")}"); break; }
            }
        }
        if (Inputs > 0 && files.Count == 0) throw new UserError(string.Join("\n", notes)); t.FilesChanged(files);
        // 先照順序對，程式改版後順序不同時再依名稱找
        for (int i = 0; i < Settings.Count; i++)
        {
            var s = Settings[i]; var o = i < t.Opts.Count && t.Opts[i].Label == s.Label && !t.Opts[i].View ? t.Opts[i] : null;
            if (o == null) { int nth = Settings.Take(i).Count(x => x.Label == s.Label); o = t.Opts.Where(x => x.Label == s.Label && !x.View && x.Save() != null).Skip(nth).FirstOrDefault(); } if (o == null || o is Text { Password: true }) continue;
            if (o is FileOpt) { if (s.File < 0 || s.File >= Files.Count) continue; var f = Files[s.File]; if (f.Found == null) notes.Add($"「{o.Label}」用的「{f.FileName}」找不到，請重新選擇。"); else o.Restore(f.Found); continue; }
            o.Restore(s.Value); if (o is Choice c && c.V != s.Value) notes.Add($"這台電腦沒有「{s.Value}」，「{c.Label}」改用「{c.V}」。");
        }
        t.Pick.Restore(Pick);
        if (Annots != null) { if (t is AnnotTool a) a.Items = Annots; if (t is NameMergeTool n) n.Fields = Annots; }
        if (Class != null && t is CommentTool cm) cm.Students = Class;
        if (Segs != null && t is ITimeline l) { l.Segs.Clear(); l.Segs.AddRange(Segs); }
        if (Lines != null) { if (t is SubtitleTool st) st.Resume(Lines); else if (t is ILines s) { if (Raw is { Count: > 0 }) s.SetLines(Raw, true); s.SetLines(Lines, false); } }
        if (Areas != null && t is IRegions r) for (int i = 0; i < Math.Min(by.Length, Areas.Count); i++) if (by[i] is { } f && Areas[i] is { } x) r.Areas[f] = x;
        if (Pages != null && t is OrganizeTool g) g.Pages = Pages.Where(p => p.File < 0 || p.File < by.Length && by[p.File] is { } f && p.Page >= 0 && p.Page < f.Pages).Select(p => new PageItem { File = p.File < 0 ? null : by[p.File], Page = p.Page, Rotate = p.Rotate, W = p.W, H = p.H }).ToList();
        if (t is LessonTool le)
        {
            string? At(int k, string what) { if (k < 0 || k >= Files.Count) return null; if (Files[k].Found == null) notes.Add($"{what}的聲音「{Files[k].FileName}」找不到，請重新選擇。"); return Files[k].Found; }
            for (int i = 0; i < Math.Min(by.Length, Lesson?.Count ?? 0); i++) if (by[i] is { } f) { var p = le.Of(f); p.Audio = At(Lesson![i].File, $"第 {i + 1} 頁"); p.Kind = Lesson[i].Kind; p.Script = Lesson[i].Script; }
            le.Songs.Clear(); foreach (var s in Songs ?? new()) if (At(s.File, "背景音樂") is { } path) le.Songs.Add(new LessonSong { Path = path, Repeat = Math.Clamp(s.Repeat, 1, 50) });
        }
        if (t is CalendarTool cal) { cal.Marks.Clear(); foreach (var (k, v) in Marks ?? new()) cal.Marks[k] = v; }
        if (Reel != null && t is ReelTool re) for (int i = 0; i < Math.Min(by.Length, Reel.Count); i++) if (by[i] is { } f) re.Items[f] = Reel[i];
        if (Box is { Length: 4 } && t is CropTool q) q.Box = (Box[0], Box[1], Box[2], Box[3]); if (Wav >= 0 && Wav < Files.Count && t is RecordTool rec) rec.Wav = Files[Wav].Found;
        return (t, files);
    }
    /// <summary>使用者直接指定某個檔案的新位置。</summary>
    public static void Point(Item f, string p) { f.Found = p; try { f.Changed = new FileInfo(p).Length != f.Size; } catch { } }
    public static string? Where(string p) => Unpacked.TryGetValue(p, out var u) ? Path.GetDirectoryName(u.Path) : Path.GetDirectoryName(p);
    /// <summary>程式自己產生的檔案（拆出的頁面、錄音、朗讀）放在暫存資料夾，存檔時一定要一起存。</summary>
    public static void Generated(string path, string original) { var f = new FileInfo(path); Unpacked[System.IO.Path.GetFullPath(path)] = new Item { Path = original, Size = f.Length, Time = f.LastWriteTimeUtc.Ticks }; }
    public static bool FromWork(string p) => Unpacked.ContainsKey(p);
}
