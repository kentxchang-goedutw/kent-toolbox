using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ToolBox.Tools;

public class PageItem { public InputFile? File; public int Page; public int Rotate; public double W = 595, H = 842; }

public class OrganizeTool : Tool
{
    public List<PageItem> Pages = new(); List<InputFile> _known = new();
    public OrganizeTool()
    {
        Id = "organize"; Name = "整理頁面"; Cat = Cat.整理; Icon = "sort-variant"; EditorKind = "organize"; Desc = "拖曳排序、轉正、刪除、插入空白或其他檔案"; Keys = "排序 旋轉 刪除 轉正 插入 空白頁 複製 抽出 反轉 重排";
        Tip = "拖曳縮圖就能換位置。放進第二份檔案，頁面會接在後面。"; Input = In.PdfList;
        Add(new Note("點縮圖選取（按住 Ctrl、Shift 或 ⌘ 可選多頁），再按上方按鈕。"));
    }
    public override void FilesChanged(List<InputFile> files)
    {
        // 新檔案的頁面接在最後；移除的檔案，頁面跟著拿掉
        Pages.RemoveAll(p => p.File != null && !files.Contains(p.File));
        foreach (var f in files.Where(f => !_known.Contains(f))) { using var v = new PdfView(f.Data); for (int i = 0; i < f.Pages; i++) Pages.Add(new PageItem { File = f, Page = i, W = v.Size(i).W, H = v.Size(i).H }); }
        _known = files.ToList();
    }
    public override string? NotReady(List<InputFile> f) => Pages.Count == 0 ? "沒有頁面了，請按「還原」或重新加入檔案" : null;
    public override void Run(Job job)
    {
        var src = new Dictionary<InputFile, PdfDocument>(); using var d = Pdf.New(); int k = 0;
        foreach (var p in Pages)
        {
            job.Step(k++, Pages.Count, "整理頁面"); PdfPage a;
            if (p.File == null) a = Pdf.AddPage(d, p.W, p.H); else { if (!src.TryGetValue(p.File, out var s)) src[p.File] = s = Pdf.Open(p.File.Data, PdfDocumentOpenMode.Import); a = d.AddPage(s.Pages[p.Page]); }
            if (p.Rotate != 0) a.Elements.SetInteger("/Rotate", ((a.Elements.GetInteger("/Rotate") + p.Rotate) % 360 + 360) % 360);
        }
        foreach (var s in src.Values) s.Dispose();
        job.Write($"{job.Files.FirstOrDefault()?.Name ?? "新檔案"}_整理.pdf", Pdf.Bytes(d)); job.Notes.Add($"共 {Pages.Count} 頁");
    }
}

public class SplitTool : Tool
{
    readonly Choice mode; readonly Num n, mb; readonly Text ranges;
    public SplitTool()
    {
        Id = "split"; Name = "拆分檔案"; Cat = Cat.整理; Icon = "content-cut"; Desc = "取出幾頁、每幾頁一份、依大小或書籤拆開"; Keys = "拆分 分割 抽取 取出 分開 書籤 大小";
        mode = Add(new Choice("拆分方式", "取出指定頁面", "每幾頁一份", "分成幾段", "依檔案大小", "依書籤")); ranges = Add(new Text("頁碼", "1-2", 3) { When = () => mode.V is "取出指定頁面" or "分成幾段", NoSave = true, Hint = "例如 1-3, 5。「分成幾段」時，每一行或每個逗號是一份" });
        n = Add(new Num("每份頁數", 1, 1, 500, 1, "頁") { When = () => mode.V == "每幾頁一份" }); mb = Add(new Num("每份最大", 5, 0.5, 200, 0.5, "MB") { When = () => mode.V == "依檔案大小" });
    }
    public override void Run(Job job)
    {
        int fi = 0;
        foreach (var f in job.Files)
        {
            int k = fi++; job.Step(k, job.Files.Count, f.Name); using var src = Pdf.Open(f.Data, PdfDocumentOpenMode.Import); int t = src.PageCount; var parts = new List<(string Name, List<int> Pages)>();
            string Label(List<int> p) => p.Count == 1 ? $"第{p[0]}頁" : $"第{p[0]}-{p[^1]}頁";
            switch (mode.V)
            {
                case "取出指定頁面": { var p = Ranges.Parse(ranges.V, t); parts.Add(($"{f.Name}_取出{p.Count}頁", p)); break; }
                case "分成幾段": foreach (var g in Ranges.Groups(ranges.V, t)) parts.Add(($"{f.Name}_{Label(g)}", g)); break;
                case "每幾頁一份": for (int i = 1; i <= t; i += n.I) { var p = Enumerable.Range(i, Math.Min(n.I, t - i + 1)).ToList(); parts.Add(($"{f.Name}_{Label(p)}", p)); } break;
                case "依書籤":
                    {
                        List<BookmarkInfo> bm; using (var v = new PdfView(f.Data)) bm = v.Bookmarks().Where(b => b.Level == 0).OrderBy(b => b.Page).DistinctBy(b => b.Page).ToList();
                        if (bm.Count == 0) throw new UserError($"「{f.Name}」沒有書籤，請改用其他拆分方式。");
                        if (bm[0].Page > 1) bm.Insert(0, new("前言", 1, 0));
                        for (int i = 0; i < bm.Count; i++) parts.Add(($"{i + 1:00}_{bm[i].Title}", Enumerable.Range(bm[i].Page, (i + 1 < bm.Count ? bm[i + 1].Page : t + 1) - bm[i].Page).ToList())); break;
                    }
                default:
                    {
                        long lim = (long)(mb.V * 1048576); int at = 1;
                        while (at <= t)
                        {
                            // 二分搜尋最多能放幾頁
                            int lo = 1, hi = t - at + 1; if (Size(at, hi) > lim) while (lo < hi) { int mid = (lo + hi + 1) / 2; if (Size(at, mid) <= lim) lo = mid; else hi = mid - 1; } else lo = hi;
                            if (lo == 1 && Size(at, 1) > lim) job.Notes.Add($"⚠ 第 {at} 頁單獨就超過 {mb.V} MB"); var p = Enumerable.Range(at, lo).ToList(); parts.Add(($"{f.Name}_{Label(p)}", p)); at += lo;
                        }
                        break;
                        long Size(int s, int c) { job.Step(k + (double)s / t, job.Files.Count, "計算大小"); return Make(Enumerable.Range(s, c)).LongLength; }
                    }
            }
            foreach (var (name, p) in parts) job.Write(name + ".pdf", Make(p));
            byte[] Make(IEnumerable<int> p) { using var d = Pdf.New(); foreach (var i in p) d.AddPage(src.Pages[i - 1]); if (mode.V == "依檔案大小") Pdf.PruneXObjects(d); return Pdf.Bytes(d); }
        }
        job.Notes.Add($"共 {job.Outputs.Count} 個檔案");
    }
}

public class CropTool : EachTool
{
    readonly Choice mode; readonly Num pad; readonly Text pages; public (double L, double T, double R, double B) Box = (0.08, 0.08, 0.92, 0.92);
    public CropTool()
    {
        Id = "crop"; Name = "裁切白邊"; Cat = Cat.整理; Icon = "crop"; EditorKind = "crop"; Suffix = "裁切"; Desc = "自動去白邊，或自己框要留下的範圍"; Keys = "裁切 白邊 邊界 剪裁";
        mode = Add(new Choice("裁切方式", "自動去白邊", "自己框範圍")); pad = Add(new Num("保留邊界", 5, 0, 40, 1, "mm") { When = () => mode.V == "自動去白邊" });
        pages = Add(new Text("套用頁面", "") { Placeholder = "空白＝全部", NoSave = true }); Add(new Note("裁掉的部分只是看不到，內容還在檔案裡。要隱藏個資請用「個資遮蔽」。"));
    }
    public void SetBox((double, double, double, double) b) { Box = b; if (mode.V != "自己框範圍") mode.V = "自己框範圍"; else mode.Fire(); }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        using var d = Pdf.Open(f.Data); using var v = new PdfView(f.Data); var hit = Ranges.Parse(pages.V, d.PageCount, true);
        foreach (var n in hit)
        {
            step((double)n / d.PageCount); var page = d.Pages[n - 1]; var (w, h) = Pdf.Size(page); var b = Box;
            if (mode.V == "自動去白邊") { using var bmp = v.Render(n - 1, 72); b = Img.ContentBox(bmp); double px = Paper.Mm(pad.V) / w, py = Paper.Mm(pad.V) / h; b = (Math.Max(0, b.L - px), Math.Max(0, b.T - py), Math.Min(1, b.R + px), Math.Min(1, b.B + py)); }
            Pdf.Crop(page, b.L * w, b.T * h, b.R * w, b.B * h);
        }
        return Pdf.Bytes(d);
    }
}

public class ResizeTool : EachTool
{
    readonly Choice paper; readonly Check orient; readonly Num margin;
    public ResizeTool()
    {
        Id = "resize"; Name = "統一紙張大小"; Cat = Cat.整理; Icon = "resize"; Suffix = "統一尺寸"; PickPages = true; Desc = "大小不一的頁面全部變成 A4、B4 或 A3"; Keys = "A4 A3 B4 B5 縮放 尺寸 紙張";
        paper = Add(new Choice("紙張大小", Paper.Names)); orient = Add(new Check("橫的頁面保持橫式", true)); margin = Add(new Num("加邊界", 0, 0, 40, 1, "mm"));
    }
    public byte[] Convert(byte[] data, string size, bool keep, double mm)
    {
        using (var v = new PdfView(data)) data = v.Flattened() ?? data; using var d = Pdf.Open(data); double m = Paper.Mm(mm);
        foreach (var s in Pdf.TakeForms(d))
        {
            var (W, H) = Paper.Pt(size, keep && s.W > s.H * 1.02); double k = Math.Min((W - m * 2) / s.W, (H - m * 2) / s.H);
            Pdf.Place(Pdf.AddPage(d, W, H), H, s.Form, s.H, (W - s.W * k) / 2, (H - s.H * k) / 2, k);
        }
        return Pdf.Bytes(d);
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step) => Convert(f.Data, paper.V, orient.V, margin.V);
}

public class InterleaveTool : Tool
{
    readonly Check rev;
    public InterleaveTool()
    {
        Id = "interleave"; Name = "正反面掃描合併"; Cat = Cat.整理; Icon = "swap-vertical"; Input = In.PdfList; MaxFiles = 2; MinFiles = 2; Desc = "單面掃描機掃的正面、反面自動穿插"; Keys = "雙面 掃描 正面 反面 奇數 偶數 交錯";
        Tip = "第一份放正面，第二份放反面。"; rev = Add(new Check("反面是整疊翻過來掃的（順序相反）", true));
    }
    public override void Run(Job job)
    {
        using var a = Pdf.Open(job.Files[0].Data, PdfDocumentOpenMode.Import); using var b = Pdf.Open(job.Files[1].Data, PdfDocumentOpenMode.Import); using var d = Pdf.New();
        for (int i = 0; i < Math.Max(a.PageCount, b.PageCount); i++) { if (i < a.PageCount) d.AddPage(a.Pages[i]); int j = rev.V ? b.PageCount - 1 - i : i; if (j >= 0 && j < b.PageCount) d.AddPage(b.Pages[j]); }
        job.Write($"{job.Files[0].Name}_正反合併.pdf", Pdf.Bytes(d)); job.Notes.Add($"正面 {a.PageCount} 頁＋反面 {b.PageCount} 頁"); if (a.PageCount != b.PageCount) job.Notes.Add("⚠ 兩份頁數不同，請檢查有沒有漏掃");
    }
}

public class EnhanceTool : EachTool
{
    readonly Choice mode, dpi; readonly Num k;
    public EnhanceTool()
    {
        Id = "enhance"; Name = "掃描變清楚"; Cat = Cat.整理; Icon = "auto-fix"; Slow = true; PickPages = true; Suffix = "清晰"; Desc = "去除灰底陰影、轉黑白省墨水"; Keys = "掃描 去灰底 漂白 黑白 灰階 省墨 陰影 拍照 清晰";
        mode = Add(new Choice("效果", "黑白清晰", "彩色去底", "灰階去底", "只轉灰階")); k = Add(new Num("強度", 50, 0, 100, 10, "%") { When = () => mode.V != "只轉灰階" }); dpi = Add(new Choice("解析度", "標準", "高", "省空間"));
        Add(new Note("處理後每一頁都會變成圖片，文字不能再複製。"));
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
        => Raster.All(f.Data, b => Img.Enhance(b, mode.V switch { "黑白清晰" => "bw", "彩色去底" => "color", "灰階去底" => "gray", _ => "onlygray" }, k.I), step, dpi.V switch { "高" => 300, "省空間" => 150, _ => 200 }, 82);
}
