using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>期末評語助手：整理學生特質，組成給 AI 用的提示詞，再把 AI 的回覆貼回每位學生。程式本身不連任何 AI。</summary>
public class CommentTool : Tool
{
    public class Student { public int No; public string Name = "", Traits = "", Style = "", Result = ""; }

    public static readonly (string Name, string How)[] Styles =
    {
        ("溫馨鼓勵", "語氣溫暖親切，先肯定孩子的努力，再溫柔地給方向。"),
        ("正式典雅", "用字端正穩重，適合印在成績單上，不用口語。"),
        ("活潑親切", "像老師笑著對孩子說話，輕快有朝氣。"),
        ("詩意文藝", "文句優美，可用一兩個自然意象，但仍要說清楚具體表現。"),
        ("成語典故", "每則自然運用二到三個合適的成語，不可堆砌或用錯。"),
        ("四字短語", "以四字詞語為主組成句子，節奏整齊。"),
        ("簡潔扼要", "句子短、不加修飾，直接寫出表現和建議。"),
        ("幽默風趣", "帶一點善意的幽默和生動比喻，不可嘲笑或挖苦學生。"),
        ("具體事實", "以看得到的行為和例子描述，少用籠統的形容詞。"),
        ("三明治回饋", "依序寫：一項肯定、一項具體可做到的建議、一句期待。"),
        ("成長型思維", "強調努力、方法和進步，把不足寫成下一步可以練習的目標。"),
        ("比喻意象", "用一種植物、動物或事物比喻這個孩子，每人不同。"),
        ("寫給家長", "以老師向家長說明的口吻，附一個在家可以配合的小建議。"),
        ("寫給孩子", "像寫給孩子的一封短信，用孩子看得懂的話。"),
    };
    public static readonly (string Name, string[] Items)[] Library =
    {
        ("正向性格", new[] { "勤奮好學", "樂於助人", "積極參與", "責任感強", "創意豐富", "合作精神", "自律性高", "善於溝通", "思維敏捷", "有耐心", "誠實守信", "自信堅定", "熱心服務", "樂觀開朗", "體貼細心", "尊重他人" }),
        ("正向表現", new[] { "按時繳交作業", "上課認真聽講", "積極舉手發言", "維護教室整潔", "遵守班級公約", "主動打掃環境", "準時到校", "作業書寫整潔", "認真執行值日", "禮貌對待師長", "關愛弱勢同學", "珍惜公物", "喜愛閱讀", "運動表現佳", "藝文表現佳", "進步明顯" }),
        ("待加強性格", new[] { "容易拖延", "缺乏自信", "不夠專注", "容易分心", "缺乏耐心", "較為被動", "粗心大意", "責任感待培養", "不善表達", "情緒起伏大", "依賴性高", "不敢嘗試" }),
        ("待加強表現", new[] { "常遲交作業", "偶爾遲到", "常遺失文具", "作業較草率", "上課喧嘩", "常忘記帶課本", "下課奔跑碰撞", "上課愛聊天", "座位周圍較亂", "打掃避重就輕", "易與同學爭執", "做事缺乏條理" }),
    };
    const string Same = "同全班";
    public static string[] RowStyles => new[] { Same }.Concat(Styles.Select(s => s.Name)).ToArray();

    public readonly Choice use, grade, style, person, shape, versions, format; public readonly Num length; public readonly Text subject, extra, title; public readonly Check alias, emoji, onlyEmpty;
    public List<Student> Students = new();

    public CommentTool()
    {
        Id = "comment"; Name = "期末評語助手"; Cat = Cat.行政; Icon = "text-box-edit"; Input = In.None; Desc = "整理學生特質產生提示詞，把 AI 寫的評語貼回名單";
        Keys = "評語 期末 成績單 導師 提示詞 AI 聯絡簿 獎勵 學習描述"; EditorKind = "comment"; Tip = "程式不會連到任何 AI，由你把提示詞貼到自己常用的 AI。"; SampleNote = "";
        use = Add(new Choice("用途", "期末綜合評語", "領域學習描述", "期中聯絡簿", "獎勵推薦事由"));
        subject = Add(new Text("科目或領域", "") { Placeholder = "例如：國語、自然（導師評語可空白）" });
        grade = Add(new Choice("年段", "國小低年級", "國小中年級", "國小高年級", "國中"));
        style = Add(new Choice("評語風格", Styles.Select(s => s.Name).ToArray()) { Hint = "個別學生可以在名單裡另外指定風格" });
        person = Add(new Choice("人稱", "用「你」", "用姓名", "不用人稱"));
        shape = Add(new Choice("內容安排", "優點＋建議＋期許", "只寫優點和期許", "建議寫得具體一點"));
        length = Add(new Num("每則約幾字", 60, 20, 300, 5, "字"));
        versions = Add(new Choice("每人寫幾種", "1", "2", "3"));
        alias = Add(new Check("提示詞不放真實姓名（用代號）", true));
        emoji = Add(new Check("可以用少量表情符號"));
        onlyEmpty = Add(new Check("只產生還沒有評語的學生"));
        extra = Add(new Text("其他要求", "", 3) { Placeholder = "例如：避免「上進」這類空泛詞；提到這學期的運動會" });
        title = Add(new Text("輸出的標題", "期末評語") { Placeholder = "例如：三年二班 期末評語" });
        format = Add(new Choice("輸出格式", "Excel", "PDF", "Excel＋PDF"));
    }

    public Student New(string name = "")
    {
        var s = new Student { No = Students.Count == 0 ? 1 : Students.Max(x => x.No) + 1, Name = name }; Students.Add(s); return s;
    }
    static string Alias(Student s) => $"學生{s.No:00}";
    public List<Student> Targets => Students.Where(s => s.Name.Trim() != "" && !(onlyEmpty.V && s.Result.Trim() != "")).ToList();

    public string Prompt()
    {
        var list = Targets; if (list.Count == 0) return "";
        string Hide(string t) { if (alias.V) foreach (var s in Students.Where(s => s.Name.Trim() != "").OrderByDescending(s => s.Name.Trim().Length)) t = t.Replace(s.Name.Trim(), Alias(s)); return t; }
        var b = new StringBuilder();
        b.AppendLine($"你是一位有經驗的{(grade.V == "國中" ? "國中" : "國小")}老師。請為下面的學生撰寫「{use.V}」。"); b.AppendLine();
        b.AppendLine("【寫作要求】");
        b.AppendLine($"1. 使用臺灣的繁體中文和臺灣學校的用語。對象是{grade.V}學生。");
        if (subject.V.Trim() != "") b.AppendLine($"2. 科目或領域：{subject.V.Trim()}，內容扣住這個科目的學習表現。"); else b.AppendLine("2. 內容涵蓋學習態度和生活表現。");
        var st = Styles.First(x => x.Name == style.V); b.AppendLine($"3. 整體風格「{st.Name}」：{st.How}");
        b.AppendLine("4. 人稱：" + (person.V == "用「你」" ? "用第二人稱「你」。" : person.V == "用姓名" ? "用第三人稱，以下面的姓名（或代號）稱呼。" : "不寫「你」「他」「她」或姓名，直接敘述表現。"));
        b.AppendLine("5. 內容安排：" + (shape.V == "只寫優點和期許" ? "只寫優點和期許，待加強的地方改寫成正向期待。" : shape.V == "建議寫得具體一點" ? "肯定優點後，給一到兩個在學校或家裡做得到的具體做法。" : "先寫優點，再委婉提出建議，最後給期許。"));
        b.AppendLine($"6. 每則約 {length.I} 字。{(emoji.V ? "可以用少量表情符號。" : "不要用表情符號。")}");
        b.AppendLine("7. 只根據提供的資料寫，不要編造事件、成績或比賽名次。不用標籤化或負面的字眼。每位學生的開頭和句型要有變化，不要彼此雷同。");
        if (versions.V != "1") b.AppendLine($"8. 每位學生寫 {versions.V} 種不同寫法，寫在同一個編號下，分段並標示（一）（二）{(versions.V == "3" ? "（三）" : "")}。");
        if (extra.V.Trim() != "") b.AppendLine("其他要求：" + Hide(extra.V.Trim()));
        b.AppendLine(); b.AppendLine("【回覆格式】每位學生一段，段首一定要是「【編號】」，例如「【1】評語內容」。不要加前言、結語、表格或其他說明。");
        b.AppendLine(); b.AppendLine("【學生資料】");
        foreach (var s in list)
        {
            var own = Styles.FirstOrDefault(x => x.Name == s.Style);
            b.AppendLine($"【{s.No}】{(alias.V ? Alias(s) : s.Name.Trim())}｜表現：{(s.Traits.Trim() == "" ? "（沒有特別紀錄，寫一般性的鼓勵）" : Hide(s.Traits.Trim()))}{(own.Name != null ? $"｜這位改用「{own.Name}」風格：{own.How}" : "")}");
        }
        return b.ToString();
    }

    /// <summary>把 AI 的回覆依【編號】放回學生；沒有編號時改用「姓名：」。傳回填了幾位。</summary>
    public int Apply(string reply)
    {
        reply = reply.Replace("\r", "").Replace("**", "");
        var marks = new List<(Student S, int Start, int Body)>();
        foreach (Match m in Regex.Matches(reply, @"(?m)^[ \t#>\-\*・]*【\s*(\d+)\s*】"))
            if (int.TryParse(m.Groups[1].Value, out var n) && Students.FirstOrDefault(s => s.No == n) is { } s) marks.Add((s, m.Index, m.Index + m.Length));
        if (marks.Count == 0)
            foreach (var s in Students.Where(s => s.Name.Trim() != ""))
                foreach (var key in new[] { s.Name.Trim(), Alias(s) })
                    if (Regex.Match(reply, $@"(?m)^[ \t#>\-\*・\[]*{Regex.Escape(key)}[\]\s]*[:：]") is { Success: true } m) { marks.Add((s, m.Index, m.Index + m.Length)); break; }
        marks = marks.OrderBy(x => x.Start).ToList(); var done = new HashSet<Student>();
        for (int i = 0; i < marks.Count; i++)
        {
            var (s, _, body) = marks[i]; var t = reply[body..(i + 1 < marks.Count ? marks[i + 1].Start : reply.Length)].Trim();
            if (s.Name.Trim() != "") t = Regex.Replace(t, $@"^({Regex.Escape(s.Name.Trim())}|{Alias(s)})\s*[:：｜|]\s*", "");
            t = Regex.Replace(t, @"\n\s*[-—=_]{3,}[ \t]*(\n(?![\s\S]*（[一二三]）)[\s\S]*)?$", "");   // 分隔線後面是 AI 的結語
            t = Regex.Replace(t, @"\n\s*\n(以上|希望(這|以上|對您)|如果?(需|您)|若(需|您)|需要我)[^\n]*\s*$", "").Trim().TrimStart(':', '：').Trim();
            foreach (var x in Students.Where(x => x.Name.Trim() != "")) t = t.Replace(Alias(x), x.Name.Trim());
            if (t == "") continue; s.Result = done.Add(s) ? t : s.Result + "\n" + t;
        }
        return done.Count;
    }

    /// <summary>貼上的名單：一行一人；從 Excel 複製的「座號、姓名」只取姓名。</summary>
    public static List<string> Names(string text) => text.Replace("\r", "").Split('\n').Select(l =>
    {
        var cells = l.Split('\t', ',', '，').Select(c => c.Trim()).Where(c => c != "").ToList();
        var name = cells.FirstOrDefault(c => !Regex.IsMatch(c, @"^\d+[\.、]?$")) ?? "";
        return Regex.Replace(name, @"^\d+\s*[\.、\s]\s*", "").Trim();
    }).Where(n => n != "" && n is not ("姓名" or "座號")).ToList();

    /// <summary>讀網頁版（v19）匯出的備份。</summary>
    public int ImportOld(string json, List<(string Group, string Item)> custom)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var root = d.RootElement; int n = 0;
            static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString() : "";
            var students = root.ValueKind == JsonValueKind.Array ? root : root.TryGetProperty("students", out var a) ? a : default;
            if (students.ValueKind == JsonValueKind.Array) foreach (var e in students.EnumerateArray()) { var name = Str(e, "name"); if (name == "") continue; var s = New(name); s.Traits = Str(e, "traits"); s.Result = Str(e, "result"); n++; }
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("customTraits", out var c))
                foreach (var (key, group) in new[] { ("posTraits", 0), ("posPerf", 1), ("negTraits", 2), ("negPerf", 3) })
                    if (c.TryGetProperty(key, out var l) && l.ValueKind == JsonValueKind.Array) foreach (var x in l.EnumerateArray()) if (x.GetString() is { Length: > 0 } item) custom.Add((Library[group].Name, item));
            return n;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new UserError("這個檔案不是評語系統的備份檔。"); }
    }

    public override string? NotReady(List<InputFile> f) => Students.Any(s => s.Name.Trim() != "") ? null : "先在「編輯」裡加入學生。";

    public override void Run(Job job)
    {
        var list = Students.Where(s => s.Name.Trim() != "").ToList(); var head = title.V.Trim() == "" ? "期末評語" : title.V.Trim();
        if (job.Preview || format.V.Contains("PDF")) { job.Write(head + ".pdf", Pdf(head, list)); if (!format.V.Contains("PDF")) job.PreviewOnly.Add(job.Outputs[^1]); }
        if (job.Preview) job.Sampled = true;
        if (format.V.Contains("Excel"))
        {
            var rows = new List<string[]> { new[] { "序號", "姓名", "特質／表現", "評語" } };
            rows.AddRange(list.Select((s, i) => new[] { (i + 1).ToString(), s.Name.Trim(), s.Traits.Trim(), s.Result.Trim() }));
            Xlsx.Write(job.NewPath(head + ".xlsx"), new() { ("評語", rows) });
        }
        int missing = list.Count(s => s.Result.Trim() == ""); if (missing > 0) job.Notes.Add($"還有 {missing} 位學生沒有評語。");
    }

    byte[] Pdf(string head, List<Student> list)
    {
        using var doc = Core.Pdf.New(); var (W, H) = Paper.Pt("A4"); const double m = 40, size = 11.5, lh = 17;
        double[] w = { 34, 74, W - m * 2 - 108 }; var pen = Core.Pdf.Pen("#000000", 0.5); var ink = Core.Pdf.Brush("#000000");
        XGraphics? g = null; double y = 0;
        void Row(string[] cells, List<string> lines, string fill)
        {
            double h = Math.Max(1, lines.Count) * lh + 8, x = m;
            for (int c = 0; c < 3; c++)
            {
                if (fill != "") g!.DrawRectangle(Core.Pdf.Brush(fill), x, y, w[c], h);
                g!.DrawRectangle(pen, x, y, w[c], h);
                if (c < 2) Txt.Box(g, cells[c], Fonts.Sans, size, ink, new XRect(x + 3, y, w[c] - 6, h), 1, 1);
                else for (int i = 0; i < lines.Count; i++) Txt.Box(g, lines[i], Fonts.Sans, size, ink, new XRect(x + 6, y + 4 + i * lh, w[c] - 8, lh), 0, 1);
                x += w[c];
            }
            y += h;
        }
        void NewPage(bool first)
        {
            g?.Dispose(); g = XGraphics.FromPdfPage(Core.Pdf.AddPage(doc, W, H)); y = m;
            if (first) { Txt.Box(g, head, Fonts.Sans, 18, ink, new XRect(m, y, W - m * 2, 28), 1, 1, true); y += 38; }
            Row(new[] { "序號", "姓名", "" }, new() { "評語" }, "#F2F2F2");
        }
        NewPage(true);
        for (int i = 0; i < list.Count; i++)
        {
            var rest = Txt.Wrap(g!, list[i].Result.Trim(), Fonts.Sans, size, w[2] - 22); bool more = false;
            while (rest.Count > 0 || !more)
            {
                int fit = (int)((H - m - y - 8) / lh);
                if (fit < Math.Min(Math.Max(1, rest.Count), 3)) { NewPage(false); continue; }
                var part = rest.Take(fit).ToList(); rest = rest.Skip(part.Count).ToList();
                Row(new[] { (i + 1).ToString(), more ? "（續）" : list[i].Name.Trim(), "" }, part, ""); more = true;
            }
        }
        g?.Dispose();
        return Core.Pdf.Bytes(doc);
    }
}
