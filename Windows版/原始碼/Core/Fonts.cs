using System.Buffers.Binary;
using System.Collections.Concurrent;
using Avalonia.Platform;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using SkiaSharp;

namespace ToolBox.Core;

/// <summary>內建字型＋電腦上的常用中文字型。Windows 和 Mac 用同一套內建字型，輸出結果一致。</summary>
public sealed class Fonts : IFontResolver
{
    public const string Sans = "黑體", Round = "可愛圓體", Hand = "手寫楷書", Bpmf = "注音楷書";
    static readonly Dictionary<string, string> Embedded = new()
    {
        [Sans] = "NotoSansTC.ttf", [Sans + "|B"] = "NotoSansTC-Bold.ttf", [Round] = "Huninn.ttf", [Hand] = "Iansui.ttf", [Bpmf] = "BpmfIansui.ttf",
    };
    // 電腦上有才會列出來
    static readonly (string Name, string[] Files)[] SystemFonts =
    {
        ("標楷體", new[] { "kaiu.ttf", "BiauKai.ttf", "BiauKai.ttc", "BiauKaiTC.ttc" }),
        ("微軟正黑體", new[] { "msjh.ttc" }),
        ("新細明體", new[] { "mingliu.ttc" }),
    };
    static readonly ConcurrentDictionary<string, byte[]> Cache = new();
    static readonly ConcurrentDictionary<string, SKTypeface> Faces = new();
    static readonly Dictionary<string, string> Found = new();
    static bool _ready;

    public static string[] Names { get; private set; } = Array.Empty<string>();

    public static void Init()
    {
        if (_ready) return; _ready = true;
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var dirs = Platform.FontDirs.Where(Directory.Exists).ToArray();
        foreach (var (name, files) in SystemFonts)
            foreach (var f in files)
            {
                var hit = dirs.Select(d => Path.Combine(d, f)).FirstOrDefault(File.Exists);
                if (hit == null) continue;
                try { if (IsTrueType(LoadFile(hit))) { Found[name] = hit; break; } } catch { }
            }
        Names = new[] { Sans, Round, Hand, Bpmf }.Concat(Found.Keys).ToArray();
        GlobalFontSettings.FontResolver = new Fonts();
    }

    public FontResolverInfo? ResolveTypeface(string family, bool bold, bool italic)
    {
        if (!Embedded.ContainsKey(family) && !Found.ContainsKey(family)) family = Sans;
        if (bold && Embedded.ContainsKey(family + "|B")) return new FontResolverInfo(family + "|B", false, italic);
        return new FontResolverInfo(family, bold, italic);
    }

    public byte[]? GetFont(string face) => Cache.GetOrAdd(face, f =>
    {
        if (Found.TryGetValue(f, out var path)) return LoadFile(path);
        using var s = AssetLoader.Open(new Uri("avares://ToolBox/assets/" + Embedded[f]));
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    });

    public static SKTypeface Face(string family, bool bold = false)
    {
        var info = new Fonts().ResolveTypeface(family, bold, false)!;
        return Faces.GetOrAdd(info.FaceName, n => SKTypeface.FromStream(new MemoryStream(new Fonts().GetFont(n)!)));
    }

    public static bool Has(string family, string ch) => Face(family).ContainsGlyphs(ch);

    static bool IsTrueType(byte[] b)
    {
        int n = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4));
        for (int i = 0; i < n; i++) if (b.AsSpan(12 + i * 16, 4).SequenceEqual("glyf"u8)) return true;
        return false;
    }

    static byte[] LoadFile(string path)
    {
        var raw = File.ReadAllBytes(path);
        return raw.AsSpan(0, 4).SequenceEqual("ttcf"u8) ? FromTtc(raw, 0) : raw;
    }

    /// <summary>從 .ttc 字型集合取出第一套字型。</summary>
    static byte[] FromTtc(byte[] ttc, int index)
    {
        int pos = (int)BinaryPrimitives.ReadUInt32BigEndian(ttc.AsSpan(12 + index * 4));
        int n = BinaryPrimitives.ReadUInt16BigEndian(ttc.AsSpan(pos + 4));
        int size = 12 + n * 16;
        for (int i = 0; i < n; i++) size += ((int)BinaryPrimitives.ReadUInt32BigEndian(ttc.AsSpan(pos + 12 + i * 16 + 12)) + 3) & ~3;
        var o = new byte[size];
        ttc.AsSpan(pos, 12 + n * 16).CopyTo(o);
        int at = 12 + n * 16;
        for (int i = 0; i < n; i++)
        {
            int rec = 12 + i * 16;
            int src = (int)BinaryPrimitives.ReadUInt32BigEndian(o.AsSpan(rec + 8)), len = (int)BinaryPrimitives.ReadUInt32BigEndian(o.AsSpan(rec + 12));
            BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(rec + 8), (uint)at);
            ttc.AsSpan(src, len).CopyTo(o.AsSpan(at));
            at += (len + 3) & ~3;
        }
        return o;
    }
}

/// <summary>畫文字：缺字時自動改用黑體，並支援對齊、自動換行和縮小字級。</summary>
public static class Txt
{
    static readonly ConcurrentDictionary<string, XFont> FontCache = new();
    public static XFont Font(string family, double size, bool bold = false)
    {
        size = Math.Round(Math.Clamp(size, 1, 2000), 2);
        return FontCache.GetOrAdd($"{family}|{size}|{bold}", _ => new XFont(family, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular));
    }

    /// <summary>依字型是否有這個字，切成幾段。</summary>
    static IEnumerable<(string S, string Family)> Runs(string s, string family)
    {
        if (family == Fonts.Sans || Fonts.Has(family, s)) { if (s.Length > 0) yield return (s, family); yield break; }
        var sb = new System.Text.StringBuilder(); string cur = family;
        var en = System.Globalization.StringInfo.GetTextElementEnumerator(s);
        while (en.MoveNext())
        {
            var ch = (string)en.Current;
            var f = ch == " " || Fonts.Has(family, ch) ? family : Fonts.Sans;
            if (f != cur && sb.Length > 0) { yield return (sb.ToString(), cur); sb.Clear(); }
            cur = f; sb.Append(ch);
        }
        if (sb.Length > 0) yield return (sb.ToString(), cur);
    }

    static string Clean(string s) => s.Replace("\t", "    ").Replace("\r", "").Replace("\n", " ");

    public static double Width(XGraphics g, string s, string family, double size, bool bold = false)
        => Runs(Clean(s), family).Sum(r => g.MeasureString(r.S, Font(r.Family, size, bold)).Width);

    /// <summary>x、y 是文字基線的左端；align：0 左、1 中、2 右。</summary>
    public static double Draw(XGraphics g, string s, string family, double size, XBrush brush, double x, double y, int align = 0, bool bold = false)
    {
        s = Clean(s);
        double w = Width(g, s, family, size, bold);
        x -= align == 1 ? w / 2 : align == 2 ? w : 0;
        foreach (var r in Runs(s, family))
        {
            var f = Font(r.Family, size, bold);
            g.DrawString(r.S, f, brush, x, y);
            x += g.MeasureString(r.S, f).Width;
        }
        return w;
    }

    /// <summary>中文可在任意字換行，英文單字和數字盡量不切斷，標點不放行首。</summary>
    public static List<string> Wrap(XGraphics g, string text, string family, double size, double maxW, bool bold = false)
    {
        var lines = new List<string>();
        foreach (var para in text.Replace("\r", "").Split('\n'))
        {
            var tokens = System.Text.RegularExpressions.Regex.Matches(para, @"[\u0021-\u007E\u00A1-\u024F]+|\s|[\uD800-\uDBFF][\uDC00-\uDFFF]|.").Select(m => m.Value).ToList();
            string cur = ""; double curW = 0;
            foreach (var t in tokens)
            {
                double w = Width(g, t, family, size, bold);
                bool noStart = "，。、；：？！）」』】〉》".Contains(t);
                if (curW + w <= maxW || (cur != "" && noStart && curW + w <= maxW + size)) { cur += t; curW += w; continue; }
                if (w > maxW)
                {
                    foreach (var ch in t)
                    {
                        double cw = Width(g, ch.ToString(), family, size, bold);
                        if (curW + cw > maxW && cur != "") { lines.Add(cur); cur = ""; curW = 0; }
                        cur += ch; curW += cw;
                    }
                    continue;
                }
                if (cur != "") lines.Add(cur.TrimEnd());
                cur = string.IsNullOrWhiteSpace(t) ? "" : t; curW = cur == "" ? 0 : w;
            }
            lines.Add(cur);
        }
        return lines;
    }

    /// <summary>畫在方框內，放不下時自動縮小字級。回傳使用的字級。</summary>
    public static double Box(XGraphics g, string text, string family, double size, XBrush brush, XRect r, int align = 0, int valign = 1, bool bold = false, double lineGap = 1.35)
    {
        List<string> lines;
        while (true)
        {
            lines = Wrap(g, text, family, size, Math.Max(4, r.Width), bold);
            if (size <= 4 || (lines.Count * size * lineGap <= r.Height + size * (lineGap - 1) + 0.5)) break;
            size *= 0.94;
        }
        double total = lines.Count * size * lineGap - size * (lineGap - 1);
        double y = r.Y + (valign == 0 ? 0 : valign == 1 ? (r.Height - total) / 2 : r.Height - total) + size * 0.86;
        foreach (var l in lines)
        {
            Draw(g, l, family, size, brush, r.X + (align == 1 ? r.Width / 2 : align == 2 ? r.Width : 0), y, align, bold);
            y += size * lineGap;
        }
        return size;
    }
}
