using System.Text.RegularExpressions;
namespace ToolBox.Core;

/// <summary>頁碼寫法：1-3, 5, 8-。支援全形符號、奇數頁、偶數頁、倒序。</summary>
public static class Ranges
{
    static string Norm(string s)
    {
        s = s.Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant();
        s = Regex.Replace(s, "[、﹐]", ",").Replace("；", ";").Replace('~', '-').Replace('–', '-').Replace('—', '-').Replace('－', '-').Replace("到", "-").Replace("至", "-").Replace("第", "").Replace("頁", "");
        return Regex.Replace(s, @"[ \t]*-[ \t]*", "-");
    }

    public static List<int> Parse(string? expr, int total, bool distinct = false)
    {
        if (string.IsNullOrWhiteSpace(expr)) return Enumerable.Range(1, total).ToList();
        var r = new List<int>();
        foreach (var raw in Norm(expr).Split(',', ';', '\n', ' '))
        {
            var s = raw.Trim(); if (s == "") continue;
            if (s is "all" or "全部") { r.AddRange(Enumerable.Range(1, total)); continue; }
            if (s is "odd" or "奇數" or "奇") { r.AddRange(Enumerable.Range(1, total).Where(p => p % 2 == 1)); continue; }
            if (s is "even" or "偶數" or "偶") { r.AddRange(Enumerable.Range(1, total).Where(p => p % 2 == 0)); continue; }
            var m = Regex.Match(s, @"^(\d*)-(\d*|end|最後)$");
            if (m.Success && s != "-")
            {
                int a = m.Groups[1].Value == "" ? 1 : int.Parse(m.Groups[1].Value);
                int b = int.TryParse(m.Groups[2].Value, out var bb) ? bb : total;
                if (a <= b) for (int i = Math.Max(1, a); i <= Math.Min(b, total); i++) r.Add(i);
                else for (int i = Math.Min(a, total); i >= Math.Max(1, b); i--) r.Add(i);
                continue;
            }
            if (int.TryParse(s, out int p)) { if (p >= 1 && p <= total) r.Add(p); continue; }
            throw new UserError($"看不懂頁碼「{raw}」。請用這種寫法：1-3, 5, 8-");
        }
        if (r.Count == 0) throw new UserError($"沒有符合的頁面，這份檔案共 {total} 頁。");
        return distinct ? r.Distinct().ToList() : r;
    }

    /// <summary>每一行或每個分號是一組；只有逗號時，每個逗號是一組。</summary>
    public static List<List<int>> Groups(string expr, int total)
    {
        var s = Norm(expr); var sep = s.Contains(';') || s.Trim().Contains('\n') ? new[] { ';', '\n' } : new[] { ',' };
        return s.Split(sep, StringSplitOptions.RemoveEmptyEntries).Where(x => x.Trim() != "").Select(x => Parse(x, total)).ToList();
    }
}
