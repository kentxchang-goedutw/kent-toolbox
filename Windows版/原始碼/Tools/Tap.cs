using System.Text.RegularExpressions;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>跟著影片或音樂按空白鍵打點做字幕。操作方式同「影片上字幕工具」。</summary>
public class TapSubTool : SubBase
{
    readonly FileOpt src; readonly Check srt, burn; string? _loaded, _err; public event Action? Reloaded;
    public TapSubTool()
    {
        Id = "tapsub"; Name = "節奏打點做字幕"; Icon = "timer-outline"; Input = In.Audio; EditorKind = "tap"; Desc = "一邊播放一邊按空白鍵，對好每句時間"; Keys = "字幕 打點 時間軸 歌詞 srt 上字幕 空白鍵 節奏 歌曲 朗讀"; Tip = "台詞開始按空白鍵，結束再按一次。"; SampleNote = "先預覽一小段，輸出時會處理完整影片。";
        src = Add(new FileOpt("字幕文字（TXT 一行一句，或 SRT）") { Kind = "字幕", NoSave = true });
        srt = Add(new Check("輸出 SRT 字幕檔", true)); burn = Add(new Check("同時輸出有字幕的影片")); Style(() => burn.V);
        src.Changed += () => { if (src.V == null || src.V == _loaded) return; _loaded = src.V; try { L = Read(src.V); _err = null; } catch (UserError e) { L = new(); _err = e.Message; } Reloaded?.Invoke(); };
    }
    public static List<SubLine> Read(string path)
    {
        var text = Decode(path); if (Regex.IsMatch(text, @"-->|^\[Events\]", RegexOptions.Multiline)) return Srt.Read(path);
        var l = text.Split('\n').Select(s => s.Trim()).Where(s => s != "").Select(s => new SubLine(0, 0, s)).ToList(); return l.Count > 0 ? l : throw new UserError("這個文字檔沒有內容。");
    }
    static string Decode(string path)
    {
        var b = File.ReadAllBytes(path); string t; if (b.Length > 1 && b[0] == 0xFF && b[1] == 0xFE) t = System.Text.Encoding.Unicode.GetString(b, 2, b.Length - 2);
        else try { t = new System.Text.UTF8Encoding(false, true).GetString(b); } catch (System.Text.DecoderFallbackException) { Fonts.Init(); t = System.Text.Encoding.GetEncoding(950).GetString(b); }
        return t.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');
    }
    List<SubLine> Timed => L.Where(x => x.End > x.Start && x.Text.Trim() != "").OrderBy(x => x.Start).ToList();
    public override string? NotReady(List<InputFile> f) => _err ?? (L.Count == 0 ? "請在左邊選擇字幕文字檔。" : !srt.V && !burn.V ? "請至少選一種要輸出的檔案。" : burn.V && !f[0].Media!.HasVideo ? "聲音檔沒有畫面，請取消「同時輸出有字幕的影片」。" : Timed.Count == 0 ? "還沒有打點。請到「編輯」播放，按空白鍵對時間。" : null);
    public override void Run(Job job)
    {
        var f = job.Files[0]; var timed = Timed;
        if (burn.V) { var all = L; L = timed; try { Burn(job, f, job.NewPath(f.Name + "_字幕.mp4")); } finally { L = all; } }
        if (srt.V) job.WriteText(f.Name + ".srt", Srt.Write(timed));
        int left = L.Count(x => x.Text.Trim() != "") - timed.Count; job.Notes.Add($"共 {timed.Count} 句字幕" + (left > 0 ? $"，還有 {left} 句沒打點，沒有放進去" : ""));
    }
}

/// <summary>整個網頁包在程式裡的工具：解開到電腦上，用獨立視窗打開。</summary>
public class WebTool : Tool
{
    public readonly string Folder = ""; public readonly string[] Parts = Array.Empty<string>(); public readonly string About = "", Go = "打開筆記本生成工具";
    public WebTool() { Id = "notebook"; Name = "學期筆記本生成"; Cat = Cat.小幫手; Icon = "book-open"; Input = In.None; Desc = "做一本自己的手寫筆記本，直接列印"; Keys = "筆記本 手帳 聯絡簿 週誌 行事曆 列印 封面 學期"; Folder = "notebook"; Parts = new[] { "index.html", "app.js", "style.css" }; About = "選風格和頁面內容，組成一本學期筆記本，再列印或存成 PDF。\n這個工具會在自己的視窗打開。"; }
    WebTool(string id, string name, Cat cat, string icon, string desc, string keys, string folder, string go, string about) { Id = id; Name = name; Cat = cat; Icon = icon; Input = In.None; Desc = desc; Keys = keys; Folder = folder; Parts = new[] { "index.html" }; Go = go; About = about; }
    public static WebTool ExamFigure() => new("examfig", "簡易試卷製圖工具", Cat.教學, "pencil", "出考卷用的數學、自然、社會圖表，複製就能貼到 Word", "試卷 考卷 出題 製圖 圖表 幾何 三角形 座標 函數 電路 實驗器材 透鏡 槓桿 氣候圖 三視圖 黑白", "exam", "打開試卷製圖工具", "從圖表工具箱挑一種圖，改數字或文字，再按「複製圖片」貼到 Word。\n黑白影印的考卷可以先按「黑白線稿」。這個工具會在自己的視窗打開。");
    public static WebTool MindMap() => new("mindmap", "心智圖工具", Cat.教學, "sitemap", "畫心智圖、挖空做學習單，可匯出圖片、網頁和影片", "心智圖 樹狀圖 概念圖 學習單 簡報 MD markdown", "mindmap", "打開心智圖工具", "新增心智圖或匯入 MD 檔，可切換版型和配色。\n做好後可下載圖片、網頁，或挑節點挖空印成學習單。這個工具會在自己的視窗打開。");
    public override void Run(Job job) { }
    /// <summary>把網頁放到固定的位置，傳回首頁路徑。</summary>
    public string Unpack()
    {
        var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "剛好全能工具箱", "網頁工具", Folder); Directory.CreateDirectory(dir);
        foreach (var n in Parts) { using var a = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://ToolBox/assets/web/{Folder}/{n}")); var m = new MemoryStream(); a.CopyTo(m); var p = System.IO.Path.Combine(dir, n); if (!File.Exists(p) || !File.ReadAllBytes(p).AsSpan().SequenceEqual(m.ToArray())) File.WriteAllBytes(p, m.ToArray()); }
        return System.IO.Path.Combine(dir, "index.html");
    }
}
