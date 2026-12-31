using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace ToolBox.Core;

/// <summary>紙張尺寸（公釐）。B4、B5 採學校影印機用的 JIS 規格。</summary>
public static class Paper
{
    public static readonly (string Name, double W, double H)[] All =
    { ("A4", 210, 297), ("A3", 297, 420), ("B4", 257, 364), ("B5", 182, 257), ("A5", 148, 210), ("Letter", 215.9, 279.4) };
    public static string[] Names => All.Select(p => p.Name).ToArray();
    public static (double W, double H) Pt(string name, bool landscape = false)
    {
        var p = All.FirstOrDefault(a => name.StartsWith(a.Name)); if (p.Name == null) p = All[0];
        return landscape ? (Mm(p.H), Mm(p.W)) : (Mm(p.W), Mm(p.H));
    }
    public static double Mm(double mm) => mm * 72 / 25.4;
    public static string Describe(double wPt, double hPt)
    {
        double w = Math.Min(wPt, hPt) * 25.4 / 72, h = Math.Max(wPt, hPt) * 25.4 / 72;
        foreach (var p in All) if (Math.Abs(p.W - w) < 3 && Math.Abs(p.H - h) < 3) return p.Name + (wPt > hPt ? " 橫式" : " 直式");
        return $"{wPt * 25.4 / 72:F0} × {hPt * 25.4 / 72:F0} mm";
    }
}

/// <summary>矩陣 [a b c d e f]，PDF 慣例：x' = a x + c y + e。</summary>
public readonly record struct Mat(double A, double B, double C, double D, double E, double F)
{
    public static readonly Mat I = new(1, 0, 0, 1, 0, 0);
    /// <summary>先套用 this，再套用 n。</summary>
    public Mat Then(Mat n) => new(A * n.A + B * n.C, A * n.B + B * n.D, C * n.A + D * n.C, C * n.B + D * n.D, E * n.A + F * n.C + n.E, E * n.B + F * n.D + n.F);
    public static Mat Move(double x, double y) => new(1, 0, 0, 1, x, y);
    public static Mat Scale(double s) => new(s, 0, 0, s, 0, 0);
    static string N(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
    public override string ToString() => $"{N(A)} {N(B)} {N(C)} {N(D)} {N(E)} {N(F)}";
    public Mat Inverse()
    {
        double det = A * D - B * C;
        return new(D / det, -B / det, -C / det, A / det, (C * F - D * E) / det, (B * E - A * F) / det);
    }
}

/// <summary>PDFsharp 的輔助方法。所有座標都用「看到的畫面」計算，旋轉過或裁切過的頁面也不會跑位。</summary>
public static class Pdf
{
    static int _seq;

    public static PdfDocument Open(byte[] data, PdfDocumentOpenMode mode = PdfDocumentOpenMode.Modify)
    {
        Fonts.Init();
        try { return Try(data); }
        catch (Exception) { }
        byte[] fixedData;
        using (var v = new PdfView(data)) fixedData = v.Save(true);
        try { return Try(fixedData); }
        catch (Exception) { }
        using (var v = new PdfView(data)) fixedData = v.Rebuild();
        return Try(fixedData);

        PdfDocument Try(byte[] b)
        {
            var d = PdfReader.Open(new MemoryStream(b, 0, b.Length, false, true), mode);
            if (d.PageCount == 0) throw new UserError("這份 PDF 沒有頁面。");
            _ = d.Pages[0].MediaBox;
            // 舊版（1.3）檔案不支援半透明，浮水印和螢光筆會變成實心，所以一律升級版本
            if (mode == PdfDocumentOpenMode.Modify && d.Version < 17) d.Version = 17;
            return d;
        }
    }

    public static PdfDocument New() { Fonts.Init(); var d = new PdfDocument { Version = 17 }; d.Info.Creator = "剛好全能工具箱"; return d; }

    public static byte[] Bytes(PdfDocument doc)
    {
        doc.Options.CompressContentStreams = true;
        doc.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        using var ms = new MemoryStream(); doc.Save(ms, false); return ms.ToArray();
    }

    public static PdfPage AddPage(PdfDocument doc, double w, double h)
    {
        var p = doc.AddPage();
        p.MediaBox = new PdfRectangle(new XRect(0, 0, w, h));
        p.Width = XUnitPt.FromPoint(w); p.Height = XUnitPt.FromPoint(h);
        return p;
    }

    static (double L, double B, double R, double T) Box(PdfPage page)
    {
        (double, double, double, double)? Get(string key)
        {
            var a = page.Elements.GetArray(key);
            if (a == null || a.Elements.Count < 4)
            {
                var r = page.Elements.GetRectangle(key);
                if (r == null || r.IsZero) return null;
                return (Math.Min(r.X1, r.X2), Math.Min(r.Y1, r.Y2), Math.Max(r.X1, r.X2), Math.Max(r.Y1, r.Y2));
            }
            double x1 = a.Elements.GetReal(0), y1 = a.Elements.GetReal(1), x2 = a.Elements.GetReal(2), y2 = a.Elements.GetReal(3);
            return (Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
        }
        var m = Get("/MediaBox") ?? (0, 0, 612, 792);
        var c = Get("/CropBox");
        if (c is { } q)
        {
            var i = (Math.Max(m.Item1, q.Item1), Math.Max(m.Item2, q.Item2), Math.Min(m.Item3, q.Item3), Math.Min(m.Item4, q.Item4));
            if (i.Item3 - i.Item1 > 1 && i.Item4 - i.Item2 > 1) return i;
        }
        return m;
    }

    static int Rot(PdfPage p) => ((p.Elements.GetInteger("/Rotate") % 360) + 360) % 360;

    /// <summary>頁面在畫面上看到的大小（pt）。</summary>
    public static (double W, double H) Size(PdfPage p)
    {
        var b = Box(p); double w = b.R - b.L, h = b.T - b.B;
        return Rot(p) is 90 or 270 ? (h, w) : (w, h);
    }

    /// <summary>頁面座標轉成顯示座標（左下角為原點）。</summary>
    static Mat Display(PdfPage p)
    {
        var b = Box(p); double w = b.R - b.L, h = b.T - b.B;
        var m = Mat.Move(-b.L, -b.B);
        return Rot(p) switch
        {
            90 => m.Then(new(0, -1, 1, 0, 0, w)),
            180 => m.Then(new(-1, 0, 0, -1, w, h)),
            270 => m.Then(new(0, 1, -1, 0, h, 0)),
            _ => m
        };
    }

    /// <summary>依看到的畫面裁切（左上角原點）。</summary>
    public static void Crop(PdfPage page, double x0, double y0, double x1, double y1)
    {
        var (_, h) = Size(page); var m = Display(page).Inverse();
        if (x1 - x0 < 5 || y1 - y0 < 5) return;
        (double X, double Y) T(double x, double y) => (m.A * x + m.C * (h - y) + m.E, m.B * x + m.D * (h - y) + m.F);
        var a = T(x0, y0); var b = T(x1, y1);
        var r = new PdfRectangle(new XPoint(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new XPoint(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        page.Elements.SetRectangle("/MediaBox", r); page.Elements.SetRectangle("/CropBox", r);
        foreach (var k in new[] { "/TrimBox", "/BleedBox", "/ArtBox" }) page.Elements.Remove(k);
    }

    static byte[] Content(PdfPage page)
    {
        var ms = new MemoryStream();
        foreach (var item in page.Contents)
        {
            if (item.Stream == null) continue;
            var b = item.Stream.UnfilteredValue;
            ms.Write(b); ms.WriteByte((byte)'\n');
        }
        return ms.ToArray();
    }

    /// <summary>把頁面變成可以重複放置的物件（同一份文件內共用資源，檔案不會變大）。</summary>
    public static PdfDictionary Form(PdfDocument doc, PdfPage page, string prefix = "")
    {
        var b = Box(page);
        var d = new PdfDictionary(doc);
        d.Elements.SetName("/Type", "/XObject");
        d.Elements.SetName("/Subtype", "/Form");
        d.Elements["/BBox"] = new PdfLiteral(string.Create(CultureInfo.InvariantCulture, $"[{b.L:0.####} {b.B:0.####} {b.R:0.####} {b.T:0.####}]"));
        d.Elements["/Matrix"] = new PdfLiteral($"[{Display(page)}]");
        var res = page.Elements["/Resources"];
        if (res != null) d.Elements["/Resources"] = res is PdfReference ? res : (page.Elements.GetDictionary("/Resources")!.Reference as PdfItem ?? res.Clone());
        var grp = page.Elements["/Group"];
        if (grp is PdfReference) d.Elements["/Group"] = grp;
        else if (grp != null) d.Elements["/Group"] = grp.Clone();
        d.CreateStream(Encoding.Latin1.GetBytes(prefix).Concat(Content(page)).ToArray());
        d.Stream!.Zip();
        doc.Internals.AddObject(d);
        return d;
    }

    static string Register(PdfPage page, PdfDictionary form)
    {
        var res = page.Elements.GetDictionary("/Resources");
        if (res == null) { res = new PdfDictionary(page.Owner); page.Elements["/Resources"] = res; }
        var xo = res.Elements.GetDictionary("/XObject");
        if (xo == null) { xo = new PdfDictionary(page.Owner); res.Elements["/XObject"] = xo; }
        var name = "/Gh" + Interlocked.Increment(ref _seq);
        xo.Elements[name] = form.Reference;
        return name;
    }

    static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    static void Append(PdfPage page, string ops, bool behind)
    {
        // 原內容先包起來，避免原檔留下的座標設定影響後面加的內容
        var pre = page.Contents.PrependContent(); pre.CreateStream(Encoding.Latin1.GetBytes(behind ? ops + "q\n" : "q\n"));
        var post = page.Contents.AppendContent(); post.CreateStream(Encoding.Latin1.GetBytes(behind ? "\nQ\n" : "\nQ\n" + ops));
    }

    /// <summary>放到新頁面上。x、y 是左上角（pt），clip 為限制範圍（左上座標 x,y,w,h）。</summary>
    public static void Place(PdfPage target, double targetH, PdfDictionary form, double srcH, double x, double y, double scale, XRect? clip = null, int rotate = 0, double srcW = 0)
    {
        var name = Register(target, form);
        Mat m = Mat.Scale(scale);
        double w = srcW * scale, h = srcH * scale;
        if (rotate == 90) { m = m.Then(new(0, -1, 1, 0, 0, w)); h = w; }          // 順時針
        else if (rotate == 270) { m = m.Then(new(0, 1, -1, 0, h, 0)); h = w; }
        else if (rotate == 180) m = m.Then(new(-1, 0, 0, -1, w, h));
        m = m.Then(Mat.Move(x, targetH - y - h));
        var c = clip is { } r ? $"{N(r.X)} {N(targetH - r.Y - r.Height)} {N(r.Width)} {N(r.Height)} re W n " : "";
        var s = target.Contents.AppendContent();
        s.CreateStream(Encoding.Latin1.GetBytes($"q {c}{m} cm {name} Do Q\n"));
    }

    /// <summary>在既有頁面疊上內容。draw 使用左上角原點，(w,h) 是看到的頁面大小。</summary>
    public static void Stamp(PdfDocument doc, PdfPage page, Action<XGraphics, double, double> draw, bool behind = false, string prefix = "")
    {
        var (w, h) = Size(page);
        var form = Drawing(doc, w, h, draw, prefix);
        StampForm(page, form, behind);
    }

    public static void StampForm(PdfPage page, PdfDictionary form, bool behind = false)
        => Append(page, $"q {Display(page).Inverse()} cm {Register(page, form)} Do Q\n", behind);

    /// <summary>先畫在暫時頁面，再轉成可重複使用的物件。</summary>
    public static PdfDictionary Drawing(PdfDocument doc, double w, double h, Action<XGraphics, double, double> draw, string prefix = "")
    {
        var tmp = AddPage(doc, w, h);
        using (var g = XGraphics.FromPdfPage(tmp)) draw(g, w, h);
        var form = Form(doc, tmp, prefix);
        doc.Pages.RemoveAt(doc.PageCount - 1);
        return form;
    }

    /// <summary>重新排版用：原頁面全部轉成物件並移除，回傳物件和大小。</summary>
    public static List<(PdfDictionary Form, double W, double H)> TakeForms(PdfDocument doc)
    {
        var list = new List<(PdfDictionary, double, double)>();
        for (int i = 0; i < doc.PageCount; i++) { var p = doc.Pages[i]; var (w, h) = Size(p); list.Add((Form(doc, p), w, h)); }
        while (doc.PageCount > 0) doc.Pages.RemoveAt(0);
        foreach (var k in new[] { "/Outlines", "/AcroForm", "/StructTreeRoot", "/MarkInfo", "/PageLabels", "/Names", "/Dests", "/OpenAction" })
            doc.Internals.Catalog.Elements.Remove(k);
        return list;
    }

    /// <summary>只保留頁面內容真的有用到的圖片，避免被遮蔽的原圖藏在別頁的資源裡。</summary>
    public static void PruneXObjects(PdfDocument doc)
    {
        foreach (var page in doc.Pages)
        {
            var res = page.Elements.GetDictionary("/Resources"); var xo = res?.Elements.GetDictionary("/XObject");
            if (res == null || xo == null) continue;
            var used = Regex.Matches(Encoding.Latin1.GetString(Content(page)), @"/([^\s/<>\[\]()]+)\s+Do\b").Select(m => "/" + m.Groups[1].Value).ToHashSet();
            var r2 = new PdfDictionary(doc); foreach (var k in res.Elements.Keys) r2.Elements[k] = res.Elements[k]!.Clone();
            var x2 = new PdfDictionary(doc); foreach (var k in xo.Elements.Keys) if (used.Contains(k)) x2.Elements[k] = xo.Elements[k]!.Clone();
            r2.Elements["/XObject"] = x2; page.Elements["/Resources"] = r2;
        }
    }

    /// <summary>合併內容完全相同的字型、圖片等資料流，縮小檔案。</summary>
    public static void Dedupe(PdfDocument doc)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var seen = new Dictionary<string, PdfReference>(); var map = new Dictionary<PdfObjectID, PdfReference>();
            foreach (var o in doc.Internals.GetAllObjects())
            {
                if (o is not PdfDictionary { Stream: not null } d || d.Reference == null) continue;
                var sb = new StringBuilder();
                foreach (var k in d.Elements.Keys.OrderBy(k => k, StringComparer.Ordinal)) sb.Append(k).Append('=').Append(d.Elements[k]).Append(';');
                sb.Append(Convert.ToHexString(SHA256.HashData(d.Stream.Value)));
                if (seen.TryGetValue(sb.ToString(), out var first)) map[d.Reference.ObjectID] = first; else seen[sb.ToString()] = d.Reference;
            }
            if (map.Count == 0) return;
            foreach (var o in doc.Internals.GetAllObjects()) Swap(o, map, 0);
        }
    }

    static void Swap(PdfItem o, Dictionary<PdfObjectID, PdfReference> map, int depth)
    {
        if (depth > 12) return;
        if (o is PdfDictionary d)
            foreach (var k in d.Elements.Keys.ToArray())
            {
                var v = d.Elements[k];
                if (v is PdfReference r) { if (map.TryGetValue(r.ObjectID, out var n)) d.Elements[k] = n; }
                else if (v is PdfDictionary or PdfArray) Swap(v, map, depth + 1);
            }
        else if (o is PdfArray a)
            for (int i = 0; i < a.Elements.Count; i++)
            {
                var v = a.Elements[i];
                if (v is PdfReference r) { if (map.TryGetValue(r.ObjectID, out var n)) a.Elements[i] = n; }
                else if (v is PdfDictionary or PdfArray) Swap(v, map, depth + 1);
            }
    }

    /// <summary>取出指定頁面（1 起算，可重複、可改順序）。</summary>
    public static byte[] Extract(byte[] data, IEnumerable<int> pages)
    {
        using var src = Open(data, PdfDocumentOpenMode.Import);
        using var d = New();
        foreach (var p in pages) d.AddPage(src.Pages[p - 1]);
        return Bytes(d);
    }

    public static void SetBookmarks(PdfDocument doc, IEnumerable<BookmarkInfo> items)
    {
        doc.Outlines.Clear();
        var last = new Dictionary<int, PdfOutline>();
        foreach (var it in items)
        {
            var page = doc.Pages[Math.Clamp(it.Page, 1, doc.PageCount) - 1];
            int lv = it.Level; while (lv > 0 && !last.ContainsKey(lv - 1)) lv--;
            var o = lv > 0 ? last[lv - 1].Outlines.Add(it.Title, page, true) : doc.Outlines.Add(it.Title, page, true);
            last[lv] = o; foreach (var k in last.Keys.Where(k => k > lv).ToArray()) last.Remove(k);
        }
        if (doc.Outlines.Count > 0) doc.PageMode = PdfPageMode.UseOutlines;
    }

    public static XColor Color(string hex, double opacity = 1)
    {
        var v = Convert.ToUInt32(hex.TrimStart('#'), 16);
        return XColor.FromArgb((int)Math.Round(Math.Clamp(opacity, 0, 1) * 255), (int)(v >> 16 & 255), (int)(v >> 8 & 255), (int)(v & 255));
    }
    public static XSolidBrush Brush(string hex, double opacity = 1) => new(Color(hex, opacity));
    public static XPen Pen(string hex, double w, double opacity = 1) => new(Color(hex, opacity), w);

    public static XImage Image(byte[] data) => XImage.FromStream(new MemoryStream(data, 0, data.Length, false, true));
}
