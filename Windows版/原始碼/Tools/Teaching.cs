using ToolBox.Core;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ToolBox.Tools;

/// <summary>國字練習、作文稿紙、英文四線等練習紙，直接產生 PDF。</summary>
public class PracticeTool : Tool
{
    readonly Choice kind, paper, dir, font, grid, writeDir; readonly Text words, title; readonly Num cell, trace, pages, gap; readonly Check info; readonly ColorOpt color;
    public PracticeTool()
    {
        Id = "practice"; Name = "練習紙產生器"; Cat = Cat.教學; Icon = "pencil-box"; Input = In.None; Desc = "生字練習、作文稿紙、英文四線、方格紙";
        Keys = "國字 注音 生字 描紅 作文 稿紙 英文 四線 方格 五線譜 九宮格 作業";
        kind = Add(new Choice("紙張種類", "生字練習", "作文稿紙", "英文四線", "方格紙", "橫線筆記", "五線譜") { V = "生字練習" });
        words = Add(new Text("要練習的字", "春眠不覺曉", 2) { Placeholder = "每個字一行格子，超過一頁會自動加頁", When = () => kind.V == "生字練習" });
        font = Add(new Choice("範字字體", Fonts.Bpmf, Fonts.Hand, "標楷體", Fonts.Sans) { When = () => kind.V == "生字練習", Hint = "注音會標常用讀音，多音字請自行確認" });
        grid = Add(new Choice("格線", "九宮格", "田字格", "空白格") { When = () => kind.V == "生字練習" });
        writeDir = Add(new Choice("書寫方向", "直書", "橫書") { When = () => kind.V == "生字練習" });
        trace = Add(new Num("描寫淡字", 3, 0, 12, 1, "格") { When = () => kind.V == "生字練習" });
        cell = Add(new Num("格子大小", 16, 5, 40, 1, "mm") { When = () => kind.V is "生字練習" or "作文稿紙" or "方格紙" });
        gap = Add(new Num("行距", 9, 5, 20, 1, "mm") { When = () => kind.V is "橫線筆記" or "英文四線" });
        title = Add(new Text("標題", "") { Placeholder = "例如：第三課 生字練習" });
        info = Add(new Check("加上「班級、座號、姓名」欄", true));
        paper = Add(new Choice("紙張大小", "A4", "B4", "A3", "B5"));
        dir = Add(new Choice("方向", "直式", "橫式"));
        pages = Add(new Num("張數", 1, 1, 50, 1, "張") { When = () => kind.V != "生字練習" });
        color = Add(new ColorOpt("格線顏色", "#3E9B6E"));
    }

    public override void Run(Job job)
    {
        using var doc = Pdf.New();
        var (W, H) = Paper.Pt(paper.V, dir.V == "橫式");
        double m = Paper.Mm(14), top = m;
        var pen = Pdf.Pen(color.V, 0.8); var thin = Pdf.Pen(color.V, 0.5, 0.55); thin.DashStyle = XDashStyle.Dash; thin.DashPattern = new double[] { 3, 3 };
        var chars = Elements(words.V); int at = 0, n = kind.V == "生字練習" ? 1 : pages.I;
        if (kind.V == "生字練習" && chars.Count == 0) chars.Add("");
        for (int p = 0; p < n; p++)
        {
            job.Step(p, n, "產生練習紙");
            using var g = XGraphics.FromPdfPage(Pdf.AddPage(doc, W, H));
            top = Header(g, W, m);
            double w = W - m * 2, h = H - top - m;
            switch (kind.V)
            {
                case "生字練習":
                    at = Words(g, chars, at, m, top, w, h, pen, thin);
                    if (at < chars.Count && p < 300) n++;
                    break;
                case "作文稿紙":
                    {
                        // 直書稿紙：一行格子加一條空白欄，由右往左寫
                        double c = Paper.Mm(cell.V) * 0.75, side = c * 0.45; int cols = (int)((w + side) / (c + side)), rows = (int)(h / c);
                        double x0 = m + (w - cols * (c + side) + side) / 2;
                        for (int i = 0; i < cols; i++) for (int r = 0; r < rows; r++) g.DrawRectangle(pen, x0 + i * (c + side), top + r * c, c, c);
                        Txt.Draw(g, $"{cols} 行 × {rows} 字 = {cols * rows} 字", Fonts.Sans, 8, Pdf.Brush("#8A8F98"), W - m, H - m + 11, 2);
                        break;
                    }
                case "英文四線":
                    {
                        double u = Paper.Mm(gap.V) / 3 * 0.95; var red = Pdf.Pen("#D64550", 0.7, 0.8);
                        for (double y = top; y + u * 3 <= top + h; y += u * 3 + Paper.Mm(gap.V) * 0.7)
                            for (int i = 0; i < 4; i++) g.DrawLine(i == 2 ? red : i is 0 or 3 ? pen : thin, m, y + i * u, W - m, y + i * u);
                        break;
                    }
                case "方格紙":
                    {
                        double c = Paper.Mm(cell.V); int cols = (int)(w / c), rows = (int)(h / c); double x0 = m + (w - cols * c) / 2;
                        for (int i = 0; i <= cols; i++) g.DrawLine(pen, x0 + i * c, top, x0 + i * c, top + rows * c);
                        for (int i = 0; i <= rows; i++) g.DrawLine(pen, x0, top + i * c, x0 + cols * c, top + i * c);
                        break;
                    }
                case "橫線筆記":
                    for (double y = top + Paper.Mm(gap.V); y <= top + h; y += Paper.Mm(gap.V)) g.DrawLine(pen, m, y, W - m, y);
                    break;
                default:
                    {
                        double s = Paper.Mm(2); for (double y = top + s * 2; y + s * 4 <= top + h; y += s * 11) for (int i = 0; i < 5; i++) g.DrawLine(pen, m, y + i * s, W - m, y + i * s);
                        break;
                    }
            }
        }
        job.Write((title.V.Trim() != "" ? title.V : kind.V) + ".pdf", Pdf.Bytes(doc));
    }

    static List<string> Elements(string s)
    {
        var l = new List<string>(); var e = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) { var c = (string)e.Current; if (!string.IsNullOrWhiteSpace(c) && !"，。、；：？！,.;:?!".Contains(c)) l.Add(c); }
        return l;
    }

    double Header(XGraphics g, double W, double m)
    {
        double y = m; var ink = Pdf.Brush("#333333");
        if (title.V.Trim() != "") { Txt.Draw(g, title.V, Fonts.Hand, 18, ink, W / 2, y + 16, 1); y += 26; }
        if (info.V) { Txt.Draw(g, "＿＿年＿＿班　座號：＿＿＿　姓名：＿＿＿＿＿＿＿", Fonts.Hand, 12, ink, W - m, y + 11, 2); y += 22; }
        return y;
    }

    int Words(XGraphics g, List<string> chars, int at, double x, double y, double w, double h, XPen pen, XPen thin)
    {
        double c = Paper.Mm(cell.V); bool zh = font.V == Fonts.Bpmf; double side = zh ? c * 0.5 : 0; double gapv = c * 0.18;
        string fam = Fonts.Names.Contains(font.V) ? font.V : Fonts.Hand;
        bool vert = writeDir.V == "直書";
        double cw = c + side; // 一格的寬度（含注音欄）
        int lines = vert ? (int)((w + gapv) / (cw + gapv)) : (int)((h + gapv) / (c + gapv));
        int per = vert ? (int)(h / c) : (int)(w / cw);
        lines = Math.Max(1, lines); per = Math.Max(1, per);
        double x0 = vert ? x + (w - lines * (cw + gapv) + gapv) / 2 : x + (w - per * cw) / 2;
        for (int l = 0; l < lines && at < chars.Count; l++, at++)
            for (int i = 0; i < per; i++)
            {
                double cx = vert ? x0 + (lines - 1 - l) * (cw + gapv) : x0 + i * cw, cy = vert ? y + i * c : y + l * (c + gapv);
                if (grid.V == "九宮格") for (int k = 1; k < 3; k++) { g.DrawLine(thin, cx + c * k / 3, cy, cx + c * k / 3, cy + c); g.DrawLine(thin, cx, cy + c * k / 3, cx + c, cy + c * k / 3); }
                if (grid.V == "田字格") { g.DrawLine(thin, cx + c / 2, cy, cx + c / 2, cy + c); g.DrawLine(thin, cx, cy + c / 2, cx + c, cy + c / 2); }
                g.DrawRectangle(pen, cx, cy, c, c); if (zh) g.DrawRectangle(pen, cx + c, cy, side, c);
                if (i > trace.I || chars[at] == "") continue;
                double fs = c * 0.9; var b = i == 0 ? Pdf.Brush("#222222") : Pdf.Brush("#B9BEC6");
                double tw = zh ? 0 : Txt.Width(g, chars[at], fam, fs);
                Txt.Draw(g, chars[at], fam, fs, b, zh ? cx + c * 0.05 : cx + (c - tw) / 2, cy + c * 0.82);
            }
        return at;
    }
}

/// <summary>一份 PDF 加上全班名單，每人一份。</summary>
public class NameMergeTool : Tool
{
    public readonly Text Names; public readonly Check Header; readonly Choice output; readonly Text fileName;
    public List<Annot> Fields = new();
    public NameMergeTool()
    {
        Id = "names"; Name = "全班套印"; Cat = Cat.教學; Icon = "account-group"; Desc = "獎狀、通知單、學習單自動印上每個人的姓名"; EditorKind = "names"; MaxFiles = 1;
        Keys = "獎狀 姓名 座號 名單 合併列印 證書 通知單 標籤"; Tip = "從 Excel 複製名單貼進來，再把欄位拖到要印的位置。";
        Names = Add(new Text("名單（可以從 Excel 整欄複製貼上）", "座號\t姓名\n1\t王小明\n2\t李小花\n3\t張大同", 8) { NoSave = true });
        Header = Add(new Check("第一列是欄位名稱", true));
        output = Add(new Choice("輸出方式", "合成一個檔", "每人一個檔"));
        fileName = Add(new Text("檔名格式", "{座號}_{姓名}") { When = () => output.V == "每人一個檔" });
    }
    public string[] Columns => Table().Cols;
    (string[] Cols, List<string[]> Rows) Table()
    {
        var rows = Names.V.Replace("\r", "").Split('\n').Where(l => l.Trim() != "").Select(l => l.Split(l.Contains('\t') ? '\t' : ',', '，').Select(c => c.Trim()).ToArray()).ToList();
        if (rows.Count == 0) return (Array.Empty<string>(), rows);
        int n = rows.Max(r => r.Length);
        string[] cols = Header.V ? rows[0].Concat(Enumerable.Range(rows[0].Length + 1, n).Select(i => $"欄{i}")).Take(n).ToArray() : n == 1 ? new[] { "姓名" } : n == 2 ? new[] { "座號", "姓名" } : Enumerable.Range(1, n).Select(i => $"欄{i}").ToArray();
        return (cols, Header.V ? rows.Skip(1).ToList() : rows);
    }
    static string Fill(string t, string[] cols, string[] row)
    {
        for (int i = 0; i < cols.Length; i++) if (cols[i] != "") t = t.Replace("{" + cols[i] + "}", i < row.Length ? row[i] : "");
        return t;
    }
    public override string? NotReady(List<InputFile> f) => Table().Rows.Count == 0 ? "請先貼上名單" : Fields.Count == 0 ? "請到「編輯」把姓名、座號等欄位放到頁面上" : null;
    public override void Run(Job job)
    {
        var (cols, rows) = Table(); var f = job.Files[0];
        using var all = Pdf.New();
        using (var src = Pdf.Open(f.Data, PdfDocumentOpenMode.Import))
        {
            for (int r = 0; r < rows.Count; r++)
            {
                job.Step(r, rows.Count, "套印姓名");
                var d = output.V == "每人一個檔" ? Pdf.New() : all; int start = d.PageCount;
                for (int p = 0; p < src.PageCount; p++) d.AddPage(src.Pages[p]);
                foreach (var grp in Fields.GroupBy(x => x.Page))
                    if (grp.Key < src.PageCount)
                        Pdf.Stamp(d, d.Pages[start + grp.Key], (g, w, h) => { foreach (var a in grp) { var b = a.Clone(); b.Text = Fill(b.Text, cols, rows[r]); b.Draw(g, w, h); } });
                if (d != all) { Pdf.Dedupe(d); job.Write(Fill(fileName.V, cols, rows[r]) + ".pdf", Pdf.Bytes(d)); d.Dispose(); }
            }
        }
        if (output.V != "每人一個檔") { Pdf.Dedupe(all); job.Write($"{f.Name}_全班套印.pdf", Pdf.Bytes(all)); }
        job.Notes.Add($"共 {rows.Count} 人");
    }
}

/// <summary>全班掃描成一個檔，依固定頁數拆給每位學生。</summary>
public class ClassSplitTool : Tool
{
    readonly Num per, start; readonly Text names; readonly Text absent;
    public ClassSplitTool()
    {
        Id = "classsplit"; Name = "全班掃描分給每人"; Cat = Cat.教學; Icon = "account-multiple"; Desc = "整疊考卷掃描後，依座號姓名拆成個人檔"; MaxFiles = 1;
        Keys = "考卷 掃描 拆檔 座號 學生 作業"; Tip = "掃描前請先依座號排好。";
        per = Add(new Num("每人幾頁", 2, 1, 50, 1, "頁")); start = Add(new Num("第一位的座號", 1, 1, 999));
        absent = Add(new Text("缺考座號", "") { Placeholder = "例如 5, 12", NoSave = true });
        names = Add(new Text("姓名（依座號一行一個，可不填）", "", 6) { Placeholder = "王小明\n李小花", NoSave = true });
    }
    public override void Run(Job job)
    {
        var f = job.Files[0]; using var src = Pdf.Open(f.Data, PdfDocumentOpenMode.Import);
        var miss = absent.V.Trim() == "" ? new HashSet<int>() : Ranges.Parse(absent.V, 999).ToHashSet();
        var list = names.V.Replace("\r", "").TrimEnd().Split('\n'); int no = start.I, n = per.I, total = src.PageCount;
        for (int at = 0; at < total; at += n, no++)
        {
            while (miss.Contains(no)) no++;
            job.Step(at, total, $"座號 {no}");
            using var d = Pdf.New(); for (int p = at; p < Math.Min(total, at + n); p++) d.AddPage(src.Pages[p]);
            int idx = no - start.I; var nm = idx < list.Length ? list[idx].Trim() : "";
            job.Write($"{no:00}{(nm == "" ? "" : "_" + nm)}.pdf", Pdf.Bytes(d));
        }
        job.Notes.Add($"共 {job.Outputs.Count} 人");
        if (total % n != 0) job.Notes.Add($"⚠ 總頁數 {total} 不是 {n} 的倍數，請檢查有沒有漏掃");
        int filled = list.Count(x => x.Trim() != "");
        if (filled > 0 && filled - miss.Count(m => m >= start.I && m < start.I + list.Length) != job.Outputs.Count) job.Notes.Add($"⚠ 名單 {filled} 人，和拆出的份數不同");
    }
}

public abstract class LayoutTool : EachTool
{
    protected LayoutTool() { PickPages = true; Cat = Cat.教學; }
    /// <summary>取出頁面物件；註解和表單先變成頁面內容，才不會不見。</summary>
    protected static (PdfDocument Doc, List<(PdfDictionary Form, double W, double H)> Forms) Take(InputFile f)
    {
        byte[] data = f.Data; using (var v = new PdfView(data)) data = v.Flattened() ?? data;
        var d = Pdf.Open(data); return (d, Pdf.TakeForms(d));
    }
    protected static void Fit(PdfPage page, double H, (PdfDictionary Form, double W, double H) s, XRect r, bool clip = false)
    {
        double k = Math.Min(r.Width / s.W, r.Height / s.H);
        Pdf.Place(page, H, s.Form, s.H, r.X + (r.Width - s.W * k) / 2, r.Y + (r.Height - s.H * k) / 2, k, clip ? r : null);
    }
}

public class NUpTool : LayoutTool
{
    readonly Choice per, paper, dir, order; readonly Check border, repeat; readonly Num margin;
    public NUpTool()
    {
        Id = "nup"; Name = "多頁併一張"; Icon = "view-grid"; Desc = "講義省紙、A4 併 A3、小通知單一張印多份"; Suffix = "多頁合一"; Keys = "A3 B4 省紙 講義 併頁 拼版 筆記 N-up 縮印";
        per = Add(new Choice("每張放幾頁", "2", "4", "6", "8", "9", "16", "3（右邊附筆記線）"));
        repeat = Add(new Check("同一頁重複填滿（裁切用小單子）"));
        paper = Add(new Choice("紙張大小", "A4", "A3", "B4", "B5")); dir = Add(new Choice("紙張方向", "自動", "直式", "橫式"));
        order = Add(new Choice("排列順序", "由左到右", "由右到左（直書）", "先上到下"));
        border = Add(new Check("每頁加外框", true)); margin = Add(new Num("邊界", 8, 0, 30, 1, "mm"));
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        var (doc, src) = Take(f); using var _ = doc;
        bool notes = per.V.StartsWith("3"); int n = notes ? 3 : int.Parse(per.V);
        double srcRatio = src[0].W / src[0].H;
        (int c, int r) best = (1, n); bool land = false;
        if (notes) best = (1, 3);
        else
        {
            // 自動挑選內容最大的排法
            double top = 0;
            foreach (var l in dir.V == "自動" ? new[] { false, true } : new[] { dir.V == "橫式" })
                foreach (var (c, r) in Enumerable.Range(1, n).Where(i => n % i == 0).Select(i => (i, n / i)))
                {
                    var (pw, ph) = Paper.Pt(paper.V, l); double cw = pw / c, ch = ph / r, k = Math.Min(cw / srcRatio, ch);
                    if (k > top + 0.01) { top = k; best = (c, r); land = l; }
                }
        }
        if (notes) land = dir.V == "橫式";
        var (W, H) = Paper.Pt(paper.V, land); double m = Paper.Mm(margin.V), gap = Paper.Mm(3);
        int sheets = repeat.V ? src.Count : (src.Count + n - 1) / n;
        double cellW = (W - m * 2 - gap * (best.c - 1)) / best.c, cellH = (H - m * 2 - gap * (best.r - 1)) / best.r;
        for (int s = 0; s < sheets; s++)
        {
            step((double)s / sheets); var frames = new List<XRect>();
            // 頁面在畫格線後才建立，所以先算好位置
            var page = Pdf.AddPage(doc, W, H);
            for (int i = 0; i < n; i++)
            {
                int k = repeat.V ? s : s * n + i; if (k >= src.Count) break;
                int col = i % best.c, row = i / best.c;
                if (order.V.StartsWith("先上")) { row = i % best.r; col = i / best.r; }
                if (order.V.StartsWith("由右")) col = best.c - 1 - col;
                var r = new XRect(m + col * (cellW + gap), m + row * (cellH + gap), notes ? cellW * 0.52 : cellW, cellH);
                Fit(page, H, src[k], r, true); frames.Add(r);
            }
            if (border.V || notes)
                Pdf.StampForm(page, Pdf.Drawing(doc, W, H, (g, _, _) =>
                {
                    foreach (var r in frames)
                    {
                        if (border.V) g.DrawRectangle(Pdf.Pen("#B4B8C0", 0.7), r);
                        if (notes) for (int k = 1; k <= 8; k++) g.DrawLine(Pdf.Pen("#B4B8C0", 0.6), r.Right + 14, r.Y + r.Height * k / 8.4, W - m, r.Y + r.Height * k / 8.4);
                    }
                }));
        }
        return Pdf.Bytes(doc);
    }
}

public class HalfTool : LayoutTool
{
    readonly Choice how, order, paper;
    public HalfTool()
    {
        Id = "half"; Name = "A3 考卷對切"; Icon = "book-open"; Desc = "掃描的 A3、B4 大張切回兩頁"; Suffix = "對切"; Keys = "A3 B4 A4 考卷 切半 分頁 跨頁 掃描 書本";
        how = Add(new Choice("切法", "自動", "左右切", "上下切")); order = Add(new Choice("先後順序", "左邊在前", "右邊在前") { Hint = "直書的考卷請選「右邊在前」", When = () => how.V != "上下切" });
        paper = Add(new Choice("輸出紙張", "維持切開的大小", "A4", "B5", "A5"));
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        var (doc, src) = Take(f); using var _ = doc; int i = 0;
        foreach (var s in src)
        {
            step((double)i++ / src.Count);
            bool lr = how.V == "左右切" || how.V == "自動" && s.W >= s.H; double w = lr ? s.W / 2 : s.W, h = lr ? s.H : s.H / 2;
            foreach (int k in lr && order.V.StartsWith("右") ? new[] { 1, 0 } : new[] { 0, 1 })
            {
                double W = w, H = h, z = 1, ox = 0, oy = 0;
                if (!paper.V.StartsWith("維持")) { (W, H) = Paper.Pt(paper.V, w > h); z = Math.Min(W / w, H / h); ox = (W - w * z) / 2; oy = (H - h * z) / 2; }
                var page = Pdf.AddPage(doc, W, H);
                Pdf.Place(page, H, s.Form, s.H, ox - (lr ? k * w * z : 0), oy - (lr ? 0 : k * h * z), z, new XRect(ox, oy, w * z, h * z));
            }
        }
        return Pdf.Bytes(doc);
    }
}

public class BookletTool : LayoutTool
{
    readonly Choice paper, bind; readonly Check fold; readonly Num margin;
    public BookletTool()
    {
        Id = "booklet"; Name = "對折小冊子"; Icon = "book-open-page-variant"; Desc = "自動排好頁序，雙面印完對折就是一本"; Suffix = "小冊子"; Keys = "騎馬釘 小書 折頁 裝訂 班刊 手冊";
        Tip = "列印時選「雙面列印、短邊翻頁」。";
        paper = Add(new Choice("紙張大小", "A4", "A3", "B4")); bind = Add(new Choice("翻頁方向", "向左翻（橫書）", "向右翻（直書）"));
        margin = Add(new Num("邊界", 4, 0, 20, 1, "mm")); fold = Add(new Check("印出對折線", true));
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        var (doc, src) = Take(f); using var _ = doc; var (W, H) = Paper.Pt(paper.V, true); double m = Paper.Mm(margin.V);
        int n = (src.Count + 3) / 4 * 4; bool rtl = bind.V.StartsWith("向右");
        for (int s = 0; s < n / 2; s++)
        {
            step((double)s / n * 2);
            int a = n - 1 - s, b = s; if (s % 2 == 1) (a, b) = (b, a); if (rtl) (a, b) = (b, a);
            var page = Pdf.AddPage(doc, W, H);
            if (a < src.Count) Fit(page, H, src[a], new XRect(m, m, W / 2 - m * 2, H - m * 2));
            if (b < src.Count) Fit(page, H, src[b], new XRect(W / 2 + m, m, W / 2 - m * 2, H - m * 2));
            if (fold.V && s % 2 == 0) Pdf.StampForm(page, Pdf.Drawing(doc, W, H, (g, _, _) => { var p = Pdf.Pen("#C4C8D0", 0.5); p.DashStyle = XDashStyle.Dash; g.DrawLine(p, W / 2, 0, W / 2, H); }));
        }
        if (f == job.Files[0]) job.Notes.Add($"需要 {n / 4} 張紙" + (n > src.Count ? $"，最後補 {n - src.Count} 頁空白" : ""));
        return Pdf.Bytes(doc);
    }
}

public class PosterTool : LayoutTool
{
    readonly Choice size, paper; readonly Num cols, overlap; readonly Check mark;
    public PosterTool()
    {
        Id = "poster"; Name = "放大成海報"; Icon = "bulletin-board"; Desc = "一頁放大切成多張 A4，拼貼成布置用大圖"; Suffix = "海報"; Keys = "海報 大字 布置 拼貼 放大 切割 標語";
        size = Add(new Choice("放大到", "寬 2 張", "寬 3 張", "寬 4 張", "自訂")); cols = Add(new Num("寬度用幾張紙", 2, 1, 10, 1, "張") { When = () => size.V == "自訂" });
        paper = Add(new Choice("印表機紙張", "A4", "A3", "B4")); overlap = Add(new Num("黏貼重疊", 10, 0, 30, 1, "mm")); mark = Add(new Check("印上拼貼編號和裁切線", true));
    }
    protected override byte[] One(Job job, InputFile f, Action<double> step)
    {
        var (doc, src) = Take(f); using var _ = doc; int n = size.V == "自訂" ? cols.I : size.V[2] - '0'; double ov = Paper.Mm(overlap.V), safe = Paper.Mm(5); // 印表機邊緣印不到，四周留 5 mm
        for (int p = 0; p < src.Count; p++)
        {
            var s = src[p]; (int c, int r, double k, bool land) best = default;
            // 直放或橫放，選用紙最少的
            foreach (var l in new[] { false, true })
            {
                var (pw, ph) = Paper.Pt(paper.V, l); double iw = pw - safe * 2, ih = ph - safe * 2;
                double k = (n * iw - (n - 1) * ov) / s.W; int r = Math.Max(1, (int)Math.Ceiling((s.H * k - ov) / (ih - ov) - 0.02));
                if (best.c == 0 || (double)n * r / (k * k) < (double)best.c * best.r / (best.k * best.k) - 1e-9) best = (n, r, k, l);
            }
            var (W, H) = Paper.Pt(paper.V, best.land); double IW = W - safe * 2, IH = H - safe * 2;
            double k2 = Math.Min(best.k, (best.r * IH - (best.r - 1) * ov) / s.H);
            double ox = (best.c * IW - (best.c - 1) * ov - s.W * k2) / 2, oy = (best.r * IH - (best.r - 1) * ov - s.H * k2) / 2;
            for (int r = 0; r < best.r; r++) for (int c = 0; c < best.c; c++)
                {
                    step((p + (double)(r * best.c + c) / (best.r * best.c)) / src.Count);
                    var page = Pdf.AddPage(doc, W, H);
                    Pdf.Place(page, H, s.Form, s.H, safe + ox - c * (IW - ov), safe + oy - r * (IH - ov), k2, new XRect(safe, safe, IW, IH));
                    if (!mark.V) continue; int cc = c, rr = r;
                    Pdf.StampForm(page, Pdf.Drawing(doc, W, H, (g, _, _) =>
                    {
                        var pen = Pdf.Pen("#A0A6B0", 0.5); pen.DashStyle = XDashStyle.Dash;
                        if (cc > 0) g.DrawLine(pen, safe + ov, safe, safe + ov, H - safe); if (rr > 0) g.DrawLine(pen, safe, safe + ov, W - safe, safe + ov);
                        Txt.Draw(g, $"第 {rr + 1} 排第 {cc + 1} 張", Fonts.Sans, 7, Pdf.Brush("#A0A6B0"), W - safe, H - 4, 2);
                    }));
                }
            job.Notes.Add($"{(src.Count > 1 ? $"第 {p + 1} 頁：" : "")}寬 {best.c} 張 × 高 {best.r} 張，成品約 {s.W * k2 * 2.54 / 72:F0} × {s.H * k2 * 2.54 / 72:F0} 公分");
        }
        return Pdf.Bytes(doc);
    }
}
