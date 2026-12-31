using System.IO.Compression;
using System.Security;
using System.Text;
namespace ToolBox.Core;

/// <summary>最簡單的 Excel 檔：每個工作表是一格一格的文字或數字。</summary>
public static class Xlsx
{
    /// <summary>讀回自己產生的表格，給預覽使用。</summary>
    public static List<string[]> Read(string path)
    {
        if (path.EndsWith(".csv")) return File.ReadLines(path).Select(l => System.Text.RegularExpressions.Regex.Matches(l, "(?:^|,)(?:\"((?:[^\"]|\"\")*)\"|([^,]*))").Select(m => m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : m.Groups[2].Value).ToArray()).ToList();
        using var z = ZipFile.OpenRead(path); var rows = new List<string[]>(); System.Xml.Linq.XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        foreach (var e in z.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/")))
        {
            using var s = e.Open(); foreach (var r in System.Xml.Linq.XDocument.Load(s).Descendants(n + "row"))
            { var row = new List<string>(); foreach (var c in r.Elements(n + "c")) { int col = c.Attribute("r")!.Value.TakeWhile(char.IsLetter).Aggregate(0, (a, ch) => a * 26 + ch - 'A' + 1); while (row.Count < col - 1) row.Add(""); row.Add(c.Value); } rows.Add(row.ToArray()); }
        }
        return rows;
    }

    static string Col(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }
    static string Esc(string s) => SecurityElement.Escape(new string(s.Where(c => c >= ' ' || c == '\t').ToArray()));
    public static void Write(string path, List<(string Name, List<string[]> Rows)> sheets)
    {
        using var z = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        void Put(string n, string x) { using var w = new StreamWriter(z.CreateEntry(n).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + x); }
        const string M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", P = "http://schemas.openxmlformats.org/package/2006/";
        Put("[Content_Types].xml", $"<Types xmlns=\"{P}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" + string.Concat(sheets.Select((_, i) => $"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>")) + "</Types>");
        Put("_rels/.rels", $"<Relationships xmlns=\"{P}relationships\"><Relationship Id=\"r1\" Type=\"{R}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Put("xl/workbook.xml", $"<workbook xmlns=\"{M}\" xmlns:r=\"{R}\"><sheets>" + string.Concat(sheets.Select((s, i) => $"<sheet name=\"{Esc(s.Name)}\" sheetId=\"{i + 1}\" r:id=\"r{i + 1}\"/>")) + "</sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{P}relationships\">" + string.Concat(sheets.Select((_, i) => $"<Relationship Id=\"r{i + 1}\" Type=\"{R}/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>")) + "</Relationships>");
        for (int i = 0; i < sheets.Count; i++)
        {
            var sb = new StringBuilder($"<worksheet xmlns=\"{M}\"><sheetData>"); int r = 0;
            foreach (var row in sheets[i].Rows)
            {
                sb.Append($"<row r=\"{++r}\">");
                for (int c = 0; c < row.Length; c++)
                {
                    if (row[c] == "") continue;
                    // 0 開頭的座號、電話和很長的數字保留成文字
                    bool num = row[c].Length < 15 && System.Text.RegularExpressions.Regex.IsMatch(row[c], @"^-?(0|[1-9]\d*)(\.\d+)?$");
                    sb.Append(num ? $"<c r=\"{Col(c)}{r}\"><v>{row[c]}</v></c>" : $"<c r=\"{Col(c)}{r}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Esc(row[c])}</t></is></c>");
                }
                sb.Append("</row>");
            }
            Put($"xl/worksheets/sheet{i + 1}.xml", sb.Append("</sheetData></worksheet>").ToString());
        }
    }
}
