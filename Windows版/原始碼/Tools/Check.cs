using System.Text;
using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace ToolBox.Tools;

public class EncryptTool : EachTool
{
    readonly Text pw, again, owner; readonly Check print, copy, edit;
    public EncryptTool()
    {
        Id = "encrypt"; Name = "加上密碼"; Cat = Cat.檢查; Icon = "lock"; Suffix = "加密"; Desc = "打開要密碼，也可以禁止列印或複製"; Keys = "密碼 加密 保護 成績 個資 禁止列印 權限";
        Tip = "密碼忘記就無法打開，請另外記下來。"; pw = Add(new Text("打開檔案的密碼") { Password = true, NoSave = true }); again = Add(new Text("再輸入一次") { Password = true, NoSave = true, When = () => pw.V != "" });
        owner = Add(new Text("權限密碼（可不填）") { Password = true, NoSave = true, Hint = "只填這個時，任何人都能打開，但受下面的限制" }); print = Add(new Check("允許列印", true)); copy = Add(new Check("允許複製文字")); edit = Add(new Check("允許修改"));
    }
    public override string? NotReady(List<InputFile> f) => pw.V == "" && owner.V == "" ? "請輸入密碼" : pw.V != "" && pw.V != again.V ? "兩次輸入的密碼不一樣" : null;
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        using var d = Pdf.Open(f.Data); var s = d.SecuritySettings; d.SecurityHandler.SetEncryptionToV5(); if (pw.V != "") s.UserPassword = pw.V;
        // 沒填權限密碼時另外產生，避免用開啟密碼就能解除限制
        s.OwnerPassword = owner.V != "" ? owner.V : print.V && copy.V && edit.V ? pw.V : Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12));
        s.PermitPrint = s.PermitFullQualityPrint = print.V; s.PermitExtractContent = copy.V; s.PermitModifyDocument = s.PermitAssembleDocument = s.PermitAnnotations = edit.V; s.PermitFormsFill = edit.V;
        var r = Pdf.Bytes(d); if (f == job.Files[0]) job.Notes.Add("🔒 輸出的檔案已加密；" + (print.V ? "可列印" : "不可列印") + "、" + (copy.V ? "可複製" : "不可複製") + "、" + (edit.V ? "可修改" : "不可修改")); return r;
    }
    /// <summary>預覽加密結果時要用的密碼。</summary>
    public string PreviewPassword => pw.V;
}

public class DecryptTool : EachTool
{
    public DecryptTool()
    {
        Id = "decrypt"; Name = "移除密碼"; Cat = Cat.檢查; Icon = "lock-open-variant"; Suffix = "已解鎖"; Desc = "知道密碼的檔案，存成不用密碼的版本"; Keys = "解密 解除 密碼 解鎖"; Tip = "放入檔案時會請你輸入密碼。不知道密碼的檔案無法解開。";
        Add(new Note("放入有密碼的 PDF，輸入正確密碼後就能存成沒有密碼的檔案。"));
    }
    public override string? NotReady(List<InputFile> f) => f.All(x => !x.WasEncrypted) ? "這份檔案本來就沒有密碼" : null;
    protected override byte[] One(Job job, InputFile f, Action<double> step) => f.Data;
}

public class MetaTool : EachTool
{
    readonly Choice mode; readonly Text title, author, subject, keys;
    public MetaTool()
    {
        Id = "meta"; Name = "作者與隱藏資料"; Cat = Cat.檢查; Icon = "information"; Suffix = "屬性"; Desc = "清除作者、軟體、時間，或改成校名"; Keys = "屬性 作者 標題 中繼資料 隱私 清除 metadata"; Tip = "對外公告前，可以清掉檔案裡的個人姓名。";
        mode = Add(new Choice("要做什麼", "全部清除", "修改內容")); bool E() => mode.V == "修改內容"; title = Add(new Text("標題") { When = E, NoSave = true }); author = Add(new Text("作者") { When = E }); subject = Add(new Text("主旨") { When = E, NoSave = true }); keys = Add(new Text("關鍵字") { When = E, NoSave = true });
    }
    public override void FilesChanged(List<InputFile> f)
    {
        if (f.Count == 0) return; using var v = new PdfView(f[0].Data); title.V = v.Meta("Title"); if (author.V == "") author.V = v.Meta("Author"); subject.V = v.Meta("Subject"); keys.V = v.Meta("Keywords"); RaiseOptsChanged();
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        using var d = Pdf.Open(f.Data); d.Internals.Catalog.Elements.Remove("/Metadata"); foreach (var k in d.Info.Elements.Keys.ToArray()) d.Info.Elements.Remove(k); bool ed = mode.V == "修改內容";
        if (ed) { if (title.V != "") d.Info.Title = title.V; if (author.V != "") d.Info.Author = author.V; if (subject.V != "") d.Info.Subject = subject.V; if (keys.V != "") d.Info.Keywords = keys.V; }
        else d.Info.CreationDate = d.Info.ModificationDate = new DateTime(2000, 1, 1);
        var r = Pdf.Bytes(d); using var a = new PdfView(f.Data); using var b = new PdfView(r); string S(PdfView v, string t) => v.Meta(t) is { Length: > 0 } x ? x : "（空白）";
        job.Notes.Add($"{f.Name}\n作者：{S(a, "Author")} → {S(b, "Author")}\n標題：{S(a, "Title")} → {S(b, "Title")}\n軟體：{S(a, "Creator")} → {S(b, "Creator")}"); return r;
    }
}

public class CompareTool : Tool
{
    public CompareTool()
    {
        Id = "compare"; Name = "比對兩份檔案"; Cat = Cat.檢查; Icon = "compare"; Input = In.PdfList; MinFiles = MaxFiles = 2; Slow = true; ReadOnly = true; Desc = "修改前後差在哪裡，紅色標出來"; Keys = "比對 差異 修正 對照 版本 計畫"; Tip = "第一份放舊版，第二份放新版。";
        Add(new Note("結果是一份對照報告：左邊舊版、右邊新版，不同的地方用紅色框起來。"));
    }
    public override void Run(Job job)
    {
        using var a = new PdfView(job.Files[0].Data); using var b = new PdfView(job.Files[1].Data); using var d = Pdf.New(); int n = Math.Max(a.PageCount, b.PageCount), diff = 0; var (W, H) = Paper.Pt("A4", true);
        for (int i = 0; i < n; i++)
        {
            job.Step(i, n, $"比對第 {i + 1} 頁"); using var x = i < a.PageCount ? a.Render(i, 110) : null; using var y = i < b.PageCount ? b.Render(i, 110) : null; var boxes = x != null && y != null ? Diff(x, y) : new(); bool same = x != null && y != null && boxes.Count == 0; if (!same) diff++;
            string ta = i < a.PageCount ? a.Text(i) : "", tb = i < b.PageCount ? b.Text(i) : ""; var (del, add) = TextDiff(ta, tb);
            using var g = XGraphics.FromPdfPage(Pdf.AddPage(d, W, H)); double m = 24, top = 46, cw = (W - m * 3) / 2, notes = del.Count + add.Count > 0 ? 88 : 0, ch = H - top - m - notes;
            Txt.Draw(g, $"第 {i + 1} 頁　{(same ? "✓ 相同" : x == null ? "新版多出這一頁" : y == null ? "新版沒有這一頁" : $"有 {boxes.Count} 處不同")}", Fonts.Sans, 14, Pdf.Brush(same ? "#3E9B6E" : "#D64550"), m, 24, 0, true);
            Side(x, m, "舊版：" + job.Files[0].Name); Side(y, m * 2 + cw, "新版：" + job.Files[1].Name);
            void Side(SKBitmap? p, double at, string cap)
            {
                Txt.Draw(g, cap.Length > 34 ? cap[..34] + "…" : cap, Fonts.Sans, 9, Pdf.Brush("#8A8F98"), at, 40); if (p == null) { g.DrawRectangle(Pdf.Pen("#C4C8D0", 0.8), at, top, cw, ch); Txt.Draw(g, "（沒有這一頁）", Fonts.Sans, 12, Pdf.Brush("#8A8F98"), at + cw / 2, top + ch / 2, 1); return; }
                double k = Math.Min(cw / p.Width, ch / p.Height); using (var img = Pdf.Image(Raster.Best(p))) g.DrawImage(img, at, top, p.Width * k, p.Height * k); g.DrawRectangle(Pdf.Pen("#C4C8D0", 0.6), at, top, p.Width * k, p.Height * k);
                foreach (var r in boxes) { var q = new XRect(at + r.Left * k - 2, top + r.Top * k - 2, r.Width * k + 4, r.Height * k + 4); q.Intersect(new XRect(at, top, p.Width * k, p.Height * k)); if (!q.IsEmpty) g.DrawRectangle(Pdf.Pen("#D64550", 1.2), Pdf.Brush("#D64550", 0.1), q); }
            }
            if (notes > 0) { if (del.Count > 0) Txt.Box(g, "刪除：" + string.Join("／", del), Fonts.Sans, 9.5, Pdf.Brush("#D64550"), new XRect(m, H - m - notes + 8, cw, notes - 8), 0, 0); if (add.Count > 0) Txt.Box(g, "新增：" + string.Join("／", add), Fonts.Sans, 9.5, Pdf.Brush("#3E9B6E"), new XRect(m * 2 + cw, H - m - notes + 8, cw, notes - 8), 0, 0); }
        }
        job.Write($"比對_{job.Files[0].Name}_{job.Files[1].Name}.pdf", Pdf.Bytes(d)); job.Notes.Add(diff == 0 ? "✓ 兩份內容相同" : $"共 {n} 頁，其中 {diff} 頁不同");
    }
    /// <summary>找出不同的區塊，把相鄰的合併成一個框。</summary>
    static List<SKRectI> Diff(SKBitmap a, SKBitmap b)
    {
        const int C = 10; int w = Math.Max(a.Width, b.Width), h = Math.Max(a.Height, b.Height), gw = w / C + 1, gh = h / C + 1; var hit = new bool[gw * gh]; var pa = a.Pixels; var pb = b.Pixels;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                var p = x < a.Width && y < a.Height ? pa[y * a.Width + x] : SKColors.White; var q = x < b.Width && y < b.Height ? pb[y * b.Width + x] : SKColors.White;
                if (Math.Abs(p.Red - q.Red) + Math.Abs(p.Green - q.Green) + Math.Abs(p.Blue - q.Blue) > 120) hit[y / C * gw + x / C] = true;
            }
        var res = new List<SKRectI>(); var st = new Stack<(int, int)>();
        for (int y = 0; y < gh; y++) for (int x = 0; x < gw; x++)
            {
                if (!hit[y * gw + x]) continue; int l = x, r = x, t = y, bo = y; st.Push((x, y)); hit[y * gw + x] = false;
                while (st.Count > 0) { var (cx, cy) = st.Pop(); l = Math.Min(l, cx); r = Math.Max(r, cx); t = Math.Min(t, cy); bo = Math.Max(bo, cy); for (int j = cy - 1; j <= cy + 1; j++) for (int i = cx - 2; i <= cx + 2; i++) if (i >= 0 && j >= 0 && i < gw && j < gh && hit[j * gw + i]) { hit[j * gw + i] = false; st.Push((i, j)); } }
                res.Add(new SKRectI(l * C, t * C, (r + 1) * C, (bo + 1) * C));
            }
        return res;
    }
    static (List<string>, List<string>) TextDiff(string a, string b)
    {
        static List<string> L(string s) => s.Split('\n', '。', '；').Select(x => x.Trim()).Where(x => x.Length > 1).ToList(); var x = L(a); var y = L(b); var sx = x.ToHashSet(); var sy = y.ToHashSet();
        return (x.Where(s => !sy.Contains(s)).Distinct().Take(12).ToList(), y.Where(s => !sx.Contains(s)).Distinct().Take(12).ToList());
    }
}

public class BookmarkTool : Tool
{
    readonly Text list; readonly Check page;
    public BookmarkTool()
    {
        Id = "bookmark"; Name = "書籤目錄"; Cat = Cat.檢查; Icon = "bookmark-multiple"; MaxFiles = 1; Desc = "長篇文件加上可以點選的章節"; Keys = "書籤 目錄 章節 大綱"; Tip = "每行寫「標題 | 頁碼」，前面多空兩格就是下一層。";
        list = Add(new Text("書籤內容", "", 14) { NoSave = true, Placeholder = "第一章 緣起 | 1\n  一、目的 | 2\n第二章 實施方式 | 5" }); page = Add(new Check("在最前面加一頁目錄"));
    }
    public override void FilesChanged(List<InputFile> f) { if (f.Count == 0) return; using var v = new PdfView(f[0].Data); list.V = string.Join("\n", v.Bookmarks().Select(b => new string(' ', b.Level * 2) + b.Title + " | " + b.Page)); RaiseOptsChanged(); }
    public override string? NotReady(List<InputFile> f) => list.V.Trim() == "" ? "這份檔案還沒有書籤。\n請在左邊每行輸入「標題 | 頁碼」" : null;
    public override void Run(Job job)
    {
        var f = job.Files[0]; using var d = Pdf.Open(f.Data); var items = new List<BookmarkInfo>(); int ln = 0, total = d.PageCount;
        foreach (var raw in list.V.Replace("\r", "").Replace('｜', '|').Replace("　", "  ").Replace("\t", "  ").Split('\n'))
        {
            ln++; if (raw.Trim() == "") continue; int at = raw.LastIndexOf('|'); if (at < 0 || !int.TryParse(raw[(at + 1)..].Normalize(NormalizationForm.FormKC).Trim(), out int p)) throw new UserError($"第 {ln} 行要寫成「標題 | 頁碼」：{raw.Trim()}"); if (p < 1 || p > total) throw new UserError($"第 {ln} 行的頁碼 {p} 超過範圍，這份檔案共 {total} 頁。");
            items.Add(new(raw[..at].Trim(), p, (raw.Length - raw.TrimStart(' ').Length) / 2));
        }
        int front = 0;
        if (page.V)
        {
            const int per = 28; var (W, H) = Pdf.Size(d.Pages[0]);
            for (int s = 0; s * per < items.Count; s++) { var pg = Pdf.AddPage(d, W, H); using (var g = XGraphics.FromPdfPage(pg)) { double y = 110; Txt.Draw(g, "目　錄", Fonts.Sans, 22, XBrushes.Black, W / 2, 70, 1, true); foreach (var it in items.Skip(s * per).Take(per)) { double x = 60 + it.Level * 20; double tw = Txt.Draw(g, it.Title, Fonts.Sans, 12, XBrushes.Black, x, y), pw = Txt.Draw(g, it.Page.ToString(), Fonts.Sans, 12, XBrushes.Black, W - 60, y, 2); var pen = Pdf.Pen("#8A8F98", 0.7); pen.DashStyle = XDashStyle.Dot; g.DrawLine(pen, x + tw + 5, y - 3, W - 65 - pw, y - 3); y += Math.Min(24, (H - 170) / per); } } d.Pages.MovePage(d.PageCount - 1, front++); }
        }
        Pdf.SetBookmarks(d, items.Select(i => i with { Page = i.Page + front })); job.Write($"{f.Name}_書籤.pdf", Pdf.Bytes(d)); job.Notes.Add($"共 {items.Count} 個書籤：\n" + string.Join("\n", items.Take(40).Select(i => new string('　', i.Level) + "・" + i.Title + "　第 " + (i.Page + front) + " 頁")));
    }
}

public class FindTool : Tool
{
    readonly Text words;
    public FindTool()
    {
        Id = "find"; Name = "搜尋並標記"; Cat = Cat.檢查; Icon = "magnify"; ReadOnly = true; Desc = "找出關鍵字在哪幾頁，畫上螢光筆"; Keys = "搜尋 尋找 關鍵字 螢光筆 閱讀 標記"; Tip = "只想閱讀檔案時，不用輸入文字也可以瀏覽。"; words = Add(new Text("要找的文字（一行一個）", "", 3) { NoSave = true });
    }
    public override void Run(Job job)
    {
        string[] col = { "#FFD84D", "#8EE07A", "#7CC8FF", "#FF9AC1" }; int k = 0;
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count, f.Name); if (words.Rows.Length == 0) { job.Write($"{f.Name}.pdf", f.Data); continue; } using var v = new PdfView(f.Data); using var d = Pdf.Open(f.Data); var cnt = words.Rows.ToDictionary(w => w, _ => new List<string>()); int empty = 0;
            for (int p = 0; p < v.PageCount; p++)
            {
                var gl = v.Glyphs(p); var idx = Enumerable.Range(0, gl.Count).Where(i => !char.IsWhiteSpace(gl[i].C)).ToList(); if (idx.Count == 0) { empty++; continue; } var flat = new string(idx.Select(i => gl[i].C).ToArray()); var boxes = new List<Annot>(); int wi = 0;
                foreach (var w in cnt.Keys)
                {
                    var key = string.Concat(w.Where(c => !char.IsWhiteSpace(c))); int n = 0;
                    for (int at = flat.IndexOf(key, StringComparison.OrdinalIgnoreCase); at >= 0; at = flat.IndexOf(key, at + key.Length, StringComparison.OrdinalIgnoreCase)) { n++; foreach (var row in Enumerable.Range(at, key.Length).Select(i => gl[idx[i]]).GroupBy(g => (int)(g.Y0 + g.Y1) / 16)) boxes.Add(new Annot { Kind = AK.Highlight, Color = col[wi % 4], X = row.Min(g => g.X0) - 1, Y = row.Min(g => g.Y0) - 2, W = row.Max(g => g.X1) - row.Min(g => g.X0) + 2, H = row.Max(g => g.Y1) - row.Min(g => g.Y0) + 4 }); }
                    if (n > 0) cnt[w].Add($"第 {p + 1} 頁（{n} 處）"); wi++;
                }
                if (boxes.Count > 0) Pdf.Stamp(d, d.Pages[p], (g, w, h) => boxes.ForEach(b => b.Draw(g, w, h)));
            }
            job.Write($"{f.Name}_標記.pdf", Pdf.Bytes(d)); job.Notes.Add(string.Join("\n", cnt.Select(c => $"{f.Name}「{c.Key}」：" + (c.Value.Count == 0 ? "找不到" : string.Join("、", c.Value))))); if (empty > 0) job.Notes.Add($"⚠ {empty} 頁是掃描圖片，無法搜尋。請先用「圖片文字辨識」");
        }
    }
}

public class InspectTool : Tool
{
    public InspectTool()
    {
        Id = "inspect"; Name = "檔案健檢"; Cat = Cat.檢查; Icon = "stethoscope"; ReadOnly = true; Desc = "頁數、紙張、字型、是否掃描檔、上傳前檢查"; Keys = "健檢 資訊 頁數 字型 版本 檢查 屬性"; Add(new Note("會整理成一份文字報告，不會更動原本的檔案。"));
    }
    public override void Run(Job job)
    {
        int k = 0; var sb = new StringBuilder();
        foreach (var f in job.Files)
        {
            job.Step(k++, job.Files.Count, f.Name); using var v = new PdfView(f.Data); var sizes = new Dictionary<string, List<int>>(); var fonts = new HashSet<string>(); int scan = 0, img = 0, ann = 0;
            for (int i = 0; i < v.PageCount; i++) { job.Step(k - 1 + (double)i / v.PageCount, job.Files.Count, f.Name); var (w, h) = v.Size(i); var s = Paper.Describe(w, h); if (!sizes.TryGetValue(s, out var l)) sizes[s] = l = new(); l.Add(i + 1); foreach (var x in v.Fonts(i)) fonts.Add(x); if (v.Text(i).Count(c => !char.IsWhiteSpace(c)) < 5) scan++; img += v.Images(i, 30).Count; ann += v.AnnotCount(i); }
            string M(string t) => v.Meta(t) is { Length: > 0 } x ? x : "（空白）"; var bm = v.Bookmarks().Count; var fields = v.FormFields().Count;
            sb.Append($"【{Path.GetFileName(f.Path)}】\n檔案大小：{Units.Size(f.Size)}\n頁數：{v.PageCount} 頁\nPDF 版本：{v.Version}\n密碼保護：{(f.WasEncrypted ? "有" : "沒有")}\n紙張大小：\n"); foreach (var (s, l) in sizes) sb.Append($"　・{s}：{l.Count} 頁{(sizes.Count > 1 ? $"（第 {string.Join("、", l.Take(12))}{(l.Count > 12 ? "…" : "")} 頁）" : "")}\n");
            sb.Append($"掃描或沒有文字的頁面：{scan} 頁\n圖片：{img} 張\n書籤：{bm} 個\n表單欄位：{fields} 個\n註解：{ann} 個\n標題：{M("Title")}\n作者：{M("Author")}\n製作軟體：{M("Creator")}\n使用字型：{(fonts.Count == 0 ? "無" : string.Join("、", fonts.OrderBy(x => x)))}\n\n建議：\n"); int c0 = sb.Length;
            if (f.Size > 10 * 1048576) sb.Append("　・檔案超過 10 MB，上傳前可以用「縮小檔案」。\n"); if (sizes.Count > 1) sb.Append("　・紙張大小不一，列印前可以用「統一紙張大小」。\n"); if (scan > 0) sb.Append("　・有掃描頁，需要搜尋或複製文字時可以用「圖片文字辨識」。\n"); if (v.Meta("Author") != "") sb.Append("　・檔案裡有作者姓名，對外公告前可以用「作者與隱藏資料」清除。\n"); if (v.PageCount > 20 && bm == 0) sb.Append("　・頁數較多，可以用「書籤目錄」加上章節。\n"); if (sb.Length == c0) sb.Append("　・沒有發現需要處理的地方。\n"); sb.Append('\n');
        }
        job.WriteText((job.Files.Count == 1 ? job.Files[0].Name : "多份檔案") + "_健檢報告.txt", sb.ToString().TrimEnd() + "\n");
    }
}
