using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PdfSharp.Drawing;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>行事曆架構：依開始日期和週數排出週次、月份、日期和自訂欄位，輸出 Word。功能和網頁版「行事曆生成編輯器」相同，設定檔可互通。</summary>
public class CalendarTool : Tool
{
    public const int White = 0, Gray = 1, Yellow = 2;
    public readonly Text title, fields; public readonly Num weeks; public readonly DateOpt start;
    public readonly Choice weekStart, dateStyle, paper, rows; public readonly Check pdf, json;
    /// <summary>和預設不同的日期顏色（週末預設灰、平日白），用日期記住，改週數或開始日期不會跑掉。</summary>
    public readonly Dictionary<string, int> Marks = new();
    public CalendarTool()
    {
        Id = "calendar"; Name = "行事曆架構生成"; Cat = Cat.小幫手; Icon = "calendar"; Input = In.None; Desc = "排好週次、月份、日期和欄位，下載成 Word";
        Keys = "行事曆 週曆 校曆 學期 週次 docx Word 進度表"; EditorKind = "calendar"; Tip = "在右邊按日期可以換顏色。"; SampleNote = "預覽另附 PDF 讓你看版面；按「輸出檔案」會依左邊的勾選產生。";
        title = Add(new Text("行事曆標題", "學期行事曆") { Placeholder = "例如：115 學年度第 2 學期行事曆" });
        start = Add(new DateOpt("從哪一週開始", DateTime.Today) { Hint = "選那一週的任何一天" });
        weeks = Add(new Num("幾週", 21, 1, 60, 1, "週"));
        weekStart = Add(new Choice("每週起始日", "週日", "週一"));
        dateStyle = Add(new Choice("日期格式", "月份獨立一欄", "月/日"));
        fields = Add(new Text("日期後面的欄位（一行一個）", "學校行事\n備註", 4) { Hint = "要指定寬度就在名稱後面寫百分比，例如「學校行事 70%」，沒寫的平分剩下的" });
        paper = Add(new Choice("紙張", "A4 直式", "A4 橫式"));
        rows = Add(new Choice("列高", "填滿紙張", "緊湊"));
        pdf = Add(new Check("同時輸出 PDF（可直接列印）"));
        json = Add(new Check("同時輸出網頁版設定檔（JSON）"));
    }

    public DateTime First { get { var d = start.V.Date; int s = weekStart.V == "週一" ? 1 : 0; return d.AddDays(-(((int)d.DayOfWeek - s + 7) % 7)); } }
    static string Key(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static int Default(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? Gray : White;
    public int Color(DateTime d) => Marks.TryGetValue(Key(d), out var c) ? c : Default(d);
    public void SetColor(DateTime d, int c) { if (c == Default(d)) Marks.Remove(Key(d)); else Marks[Key(d)] = c; }
    /// <summary>灰 → 黃 → 白 → 灰。</summary>
    public void Cycle(DateTime d) => SetColor(d, Color(d) switch { Gray => Yellow, Yellow => White, _ => Gray });
    /// <summary>週次屬於天數最多的那個月。傳回每週的月份，和合併儲存格的列數（0 代表併在上面那格）。</summary>
    public (int Month, int Span)[] Months()
    {
        var first = First; int n = weeks.I;
        var m = Enumerable.Range(0, n).Select(w => Enumerable.Range(0, 7).Select(i => first.AddDays(w * 7 + i).Month).GroupBy(x => x).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key).ToArray();
        return Enumerable.Range(0, n).Select(w => (m[w], w > 0 && m[w - 1] == m[w] ? 0 : m.Skip(w).TakeWhile(x => x == m[w]).Count())).ToArray();
    }
    public string[] DayNames => weekStart.V == "週一" ? new[] { "一", "二", "三", "四", "五", "六", "日" } : new[] { "日", "一", "二", "三", "四", "五", "六" };
    public string DayText(DateTime d) => dateStyle.V == "月/日" ? $"{d.Month}/{d.Day}" : d.Day.ToString();
    public bool MonthColumn => dateStyle.V != "月/日";

    /// <summary>欄位名稱和各占自訂欄位區的百分比。</summary>
    public List<(string Name, double Pct)> Fields()
    {
        var l = new List<(string Name, double? Pct)>();
        foreach (var line in fields.Rows)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^(.*?)[\s　]*(\d+(?:\.\d+)?)\s*[%％]$");
            l.Add(m.Success ? (m.Groups[1].Value.Trim() is { Length: > 0 } s ? s : "欄位", double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : (line, null));
        }
        int free = l.Count(x => x.Pct == null); double rest = Math.Max(0, 100 - l.Sum(x => x.Pct ?? 0));
        return l.Select(x => (x.Name, x.Pct ?? rest / free)).ToList();
    }
    public override string? NotReady(List<InputFile> f)
    {
        var l = Fields(); if (l.Count == 0) return "至少要有一個欄位。"; double sum = l.Sum(x => x.Pct);
        return Math.Abs(sum - 100) > 0.5 || l.Any(x => x.Pct <= 0) ? $"欄位寬度的百分比加起來要是 100%，而且每欄都要大於 0（目前共 {sum:0.##}%）。" : null;
    }

    /// <summary>每一欄占整張表的比例：左邊（週次、月份、日期）30%，自訂欄位 70%。</summary>
    double[] Widths()
    {
        int left = 1 + (MonthColumn ? 1 : 0) + 7;
        return Enumerable.Repeat(0.30 / left, left).Concat(Fields().Select(x => 0.70 * x.Pct / 100)).ToArray();
    }
    string[] Header() => new[] { "週次" }.Concat(MonthColumn ? new[] { "月份" } : Array.Empty<string>()).Concat(DayNames).Concat(Fields().Select(x => x.Name)).ToArray();
    string Title => title.V.Trim() == "" ? "行事曆" : title.V.Trim();

    public override void Run(Job job)
    {
        // 預覽一定附 PDF 讓人看版面；標記成部分預覽，按輸出時才會照勾選重新產生
        if (job.Preview) job.Sampled = true;
        if (job.Preview || pdf.V) { job.Write(Title + ".pdf", Pdf()); if (!pdf.V) job.PreviewOnly.Add(job.Outputs[^1]); }
        job.Write(Title + ".docx", Word());
        if (json.V) job.Write(Title + "_行事曆設定.json", new UTF8Encoding(false).GetBytes(ToJson()));
    }

    // ───────── Word ─────────
    static string X(string s) => new string(s.Where(c => c >= ' ').ToArray()).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    static string Hex(int c) => c == Gray ? "F0F0F0" : c == Yellow ? "FFFF00" : "";
    byte[] Word()
    {
        bool land = paper.V.Contains('橫'); int pw = land ? 16838 : 11906, ph = land ? 11906 : 16838, width = pw - 1440;
        var w = Widths().Select(x => (int)Math.Round(x * width)).ToArray(); var months = Months(); var first = First; int n = weeks.I, nf = Fields().Count;
        // 填滿紙張：扣掉邊界、標題、折成兩行的表頭和一點餘裕後平分（Word 的微軟正黑體行高比較高）
        int rh = rows.V == "緊湊" ? 0 : Math.Clamp((ph - 1440 - 800 - 1100 - 300) / n, 0, 1700);
        // 週數多、列很矮時字縮小一點，才排得進一頁
        int small = rh is > 0 and < 360 ? 16 : 20;
        const string F = "<w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:eastAsia=\"微軟正黑體\"/>";
        string Cell(int col, string text, string fill = "", string merge = "", int size = 20, bool bold = false) =>
            $"<w:tc><w:tcPr><w:tcW w:w=\"{w[col]}\" w:type=\"dxa\"/>{merge}{(fill == "" ? "" : $"<w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"{fill}\"/>")}<w:vAlign w:val=\"center\"/></w:tcPr><w:p><w:pPr><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"240\" w:lineRule=\"auto\"/><w:jc w:val=\"center\"/></w:pPr>{(text == "" ? "" : $"<w:r><w:rPr>{F}{(bold ? "<w:b/>" : "")}<w:sz w:val=\"{Math.Min(size, small)}\"/></w:rPr><w:t xml:space=\"preserve\">{X(text)}</w:t></w:r>")}</w:p></w:tc>";
        var b = new StringBuilder();
        b.Append($"<w:p><w:pPr><w:jc w:val=\"center\"/><w:spacing w:after=\"160\"/></w:pPr><w:r><w:rPr>{F}<w:b/><w:sz w:val=\"36\"/></w:rPr><w:t xml:space=\"preserve\">{X(Title)}</w:t></w:r></w:p>");
        b.Append($"<w:tbl><w:tblPr><w:tblW w:w=\"{w.Sum()}\" w:type=\"dxa\"/><w:jc w:val=\"center\"/><w:tblBorders>");
        foreach (var s in new[] { "top", "left", "bottom", "right", "insideH", "insideV" }) b.Append($"<w:{s} w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"000000\"/>");
        b.Append("</w:tblBorders><w:tblLayout w:type=\"fixed\"/><w:tblCellMar><w:left w:w=\"0\" w:type=\"dxa\"/><w:right w:w=\"0\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr><w:tblGrid>");
        foreach (var x in w) b.Append($"<w:gridCol w:w=\"{x}\"/>");
        b.Append("</w:tblGrid><w:tr><w:trPr><w:cantSplit/><w:tblHeader/></w:trPr>");
        var head = Header(); for (int i = 0; i < head.Length; i++) b.Append(Cell(i, head[i], "F2F2F2", "", 20, true));
        b.Append("</w:tr>");
        for (int k = 0; k < n; k++)
        {
            b.Append($"<w:tr><w:trPr><w:cantSplit/>{(rh > 0 ? $"<w:trHeight w:val=\"{rh}\"/>" : "")}</w:trPr>"); int c = 0;
            b.Append(Cell(c++, (k + 1).ToString()));
            if (MonthColumn) b.Append(months[k].Span > 0 ? Cell(c++, months[k].Month.ToString(), "", "<w:vMerge w:val=\"restart\"/>") : Cell(c++, "", "", "<w:vMerge/>"));
            for (int d = 0; d < 7; d++) { var day = first.AddDays(k * 7 + d); b.Append(Cell(c++, DayText(day), Hex(Color(day)), "", MonthColumn ? 20 : land ? 16 : 14)); }
            for (int i = 0; i < nf; i++) b.Append(Cell(c++, ""));
            b.Append("</w:tr>");
        }
        b.Append("</w:tbl><w:p><w:pPr><w:spacing w:after=\"0\" w:line=\"20\" w:lineRule=\"exact\"/></w:pPr></w:p>");
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Part(string name, string xml) { using var o = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false)); o.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
            Part("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Part("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Part("word/document.xml", $"<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{b}<w:sectPr><w:pgSz w:w=\"{pw}\" w:h=\"{ph}\"{(land ? " w:orient=\"landscape\"" : "")}/><w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\" w:header=\"360\" w:footer=\"360\" w:gutter=\"0\"/></w:sectPr></w:body></w:document>");
        }
        return ms.ToArray();
    }

    // ───────── PDF（版面和 Word 相同） ─────────
    byte[] Pdf()
    {
        using var doc = Core.Pdf.New(); var (W, H) = Paper.Pt("A4", paper.V.Contains('橫')); const double m = 36, hh = 21;
        var w = Widths().Select(x => x * (W - m * 2)).ToArray(); var months = Months(); var first = First; int n = weeks.I, nf = Fields().Count; var head = Header();
        double rh = rows.V == "緊湊" ? 18 : Math.Clamp((H - m * 2 - 40 - hh) / n, 18, 85);
        var pen = Core.Pdf.Pen("#000000", 0.5); var ink = Core.Pdf.Brush("#000000"); int k = 0;
        do
        {
            using var g = XGraphics.FromPdfPage(Core.Pdf.AddPage(doc, W, H)); double y = m;
            if (k == 0) { Txt.Box(g, Title, Fonts.Sans, 18, ink, new XRect(m, y, W - m * 2, 30), 1, 1, true); y += 40; }
            void Cell(double x, double top, double cw, double ch, string s, string fill = "", double size = 10, bool bold = false)
            {
                if (fill != "") g.DrawRectangle(Core.Pdf.Brush("#" + fill), x, top, cw, ch);
                g.DrawRectangle(pen, x, top, cw, ch); if (s != "") Txt.Box(g, s, Fonts.Sans, size, ink, new XRect(x + 1.5, top, cw - 3, ch), 1, 1, bold);
            }
            double px = m; for (int i = 0; i < head.Length; i++) { Cell(px, y, w[i], hh, head[i], "F2F2F2", 10, true); px += w[i]; }
            y += hh; int count = Math.Min(n - k, Math.Max(1, (int)((H - m - y + 0.01) / rh)));
            for (int r = 0; r < count; r++, k++, y += rh)
            {
                int c = 0; double x = m; Cell(x, y, w[c], rh, (k + 1).ToString()); x += w[c++];
                if (MonthColumn)
                {
                    // 換頁時合併的月份在新頁重新畫一格
                    if (months[k].Span > 0 || r == 0) { int span = 1; while (r + span < count && months[k + span].Span == 0) span++; Cell(x, y, w[c], rh * span, months[k].Month.ToString()); }
                    x += w[c++];
                }
                for (int d = 0; d < 7; d++) { var day = first.AddDays(k * 7 + d); Cell(x, y, w[c], rh, DayText(day), Hex(Color(day)), MonthColumn ? 10 : 8); x += w[c++]; }
                for (int i = 0; i < nf; i++) { Cell(x, y, w[c], rh, ""); x += w[c++]; }
            }
        } while (k < n);
        return Core.Pdf.Bytes(doc);
    }

    // ───────── 網頁版設定檔 ─────────
    static string Css(int c) => c == Gray ? "rgb(240, 240, 240)" : c == Yellow ? "yellow" : "white";
    public string ToJson()
    {
        var first = First; var f = Fields();
        return JsonSerializer.Serialize(new
        {
            title = Title, weeksCount = weeks.I.ToString(), startDate = Key(start.V), startDayOption = weekStart.V == "週一" ? "1" : "0", dateOption = MonthColumn ? "noMonth" : "withMonth",
            fields = f.Select(x => x.Name).ToArray(), fieldWidths = f.Select(x => Math.Round(x.Pct, 2)).ToArray(),
            dayColors = Enumerable.Range(0, weeks.I).Select(w => Enumerable.Range(0, 7).Select(d => Css(Color(first.AddDays(w * 7 + d)))).ToArray()).ToArray()
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
    /// <summary>讀網頁版匯出的 JSON。</summary>
    public void FromJson(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text.TrimStart('\uFEFF')); var o = doc.RootElement;
            string? S(string k) => o.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null : null;
            List<JsonElement> A(string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().ToList() : new();
            if (!DateTime.TryParse(S("startDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || !double.TryParse(S("weeksCount"), CultureInfo.InvariantCulture, out var n)) throw new UserError("這不是行事曆的設定檔。");
            title.V = S("title") ?? ""; start.V = day; weeks.V = n; weekStart.V = S("startDayOption") == "1" ? "週一" : "週日"; dateStyle.V = S("dateOption") == "withMonth" ? "月/日" : "月份獨立一欄";
            var names = A("fields").Select(x => x.ToString()).ToList(); var pct = A("fieldWidths").Select(x => x.ValueKind == JsonValueKind.Number ? x.GetDouble() : 0).ToList();
            if (names.Count > 0)
            {
                // 網頁版平分時不用寫百分比
                bool even = pct.Count != names.Count || pct.All(p => Math.Abs(p - 100.0 / names.Count) < 0.05);
                fields.V = string.Join("\n", names.Select((s, i) => even ? s : $"{s} {pct[i].ToString("0.##", CultureInfo.InvariantCulture)}%"));
            }
            Marks.Clear(); var first = First; var rowsIn = A("dayColors");
            for (int w = 0; w < rowsIn.Count && w < weeks.I; w++)
            {
                if (rowsIn[w].ValueKind != JsonValueKind.Array) continue; int d = 0;
                foreach (var c in rowsIn[w].EnumerateArray().Take(7))
                {
                    var s = (c.ToString() ?? "").Replace(" ", ""); if (s != "") SetColor(first.AddDays(w * 7 + d), s is "yellow" or "rgb(255,255,0)" ? Yellow : s == "rgb(240,240,240)" ? Gray : White); d++;
                }
            }
        }
        catch (JsonException) { throw new UserError("這不是行事曆的設定檔。"); }
    }
}
