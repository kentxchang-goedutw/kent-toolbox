using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace ToolBox.Core;

/// <summary>PDFium 原生函式。PDFium 不支援多執行緒，所以一律經過 PdfView 的鎖。</summary>
static unsafe class Native
{
    const string L = "pdfium";
    [DllImport(L)] public static extern void FPDF_InitLibrary();
    [DllImport(L)] public static extern IntPtr FPDF_LoadMemDocument64(byte* data, nuint size, byte[]? password);
    [DllImport(L)] public static extern uint FPDF_GetLastError();
    [DllImport(L)] public static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport(L)] public static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport(L)] public static extern uint FPDF_GetDocPermissions(IntPtr doc);
    [DllImport(L)] public static extern int FPDF_GetSecurityHandlerRevision(IntPtr doc);
    [DllImport(L)] public static extern int FPDF_GetFileVersion(IntPtr doc, out int version);
    [DllImport(L)] public static extern uint FPDF_GetMetaText(IntPtr doc, [MarshalAs(UnmanagedType.LPStr)] string tag, byte[]? buf, uint len);
    [DllImport(L)] public static extern IntPtr FPDF_LoadPage(IntPtr doc, int index);
    [DllImport(L)] public static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(L)] public static extern int FPDF_GetPageSizeByIndexF(IntPtr doc, int index, out SizeF size);
    [DllImport(L)] public static extern int FPDF_GetPageBoundingBox(IntPtr page, out RectF rect);
    [DllImport(L)] public static extern int FPDFPage_GetRotation(IntPtr page);
    [DllImport(L)] public static extern IntPtr FPDFBitmap_CreateEx(int w, int h, int format, IntPtr scan0, int stride);
    [DllImport(L)] public static extern int FPDFBitmap_FillRect(IntPtr bmp, int x, int y, int w, int h, uint color);
    [DllImport(L)] public static extern void FPDFBitmap_Destroy(IntPtr bmp);
    [DllImport(L)] public static extern void FPDF_RenderPageBitmap(IntPtr bmp, IntPtr page, int x, int y, int w, int h, int rotate, int flags);
    [DllImport(L)] public static extern IntPtr FPDF_CreateNewDocument();
    [DllImport(L)] public static extern int FPDF_ImportPagesByIndex(IntPtr dest, IntPtr src, int[]? pages, uint len, int index);
    [DllImport(L)] public static extern int FPDF_SaveAsCopy(IntPtr doc, FileWrite* w, uint flags);
    [DllImport(L)] public static extern int FPDFPage_Flatten(IntPtr page, int flag);
    [DllImport(L)] public static extern int FPDFPage_GetAnnotCount(IntPtr page);
    [DllImport(L)] public static extern IntPtr FPDFPage_GetAnnot(IntPtr page, int index);
    [DllImport(L)] public static extern int FPDFPage_RemoveAnnot(IntPtr page, int index);
    [DllImport(L)] public static extern void FPDFPage_CloseAnnot(IntPtr annot);
    [DllImport(L)] public static extern int FPDFAnnot_GetSubtype(IntPtr annot);
    [DllImport(L)] public static extern int FPDFAnnot_GetRect(IntPtr annot, out RectF rect);
    [DllImport(L)] public static extern IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr doc, IntPtr info);
    [DllImport(L)] public static extern void FPDFDOC_ExitFormFillEnvironment(IntPtr form);
    [DllImport(L)] public static extern int FPDFAnnot_GetFormFieldType(IntPtr form, IntPtr annot);
    [DllImport(L)] public static extern int FPDFAnnot_GetFormFieldFlags(IntPtr form, IntPtr annot);
    [DllImport(L)] public static extern uint FPDFAnnot_GetFormFieldName(IntPtr form, IntPtr annot, byte[]? buf, uint len);
    [DllImport(L)] public static extern uint FPDFAnnot_GetFormFieldAlternateName(IntPtr form, IntPtr annot, byte[]? buf, uint len);
    [DllImport(L)] public static extern uint FPDFAnnot_GetFormFieldValue(IntPtr form, IntPtr annot, byte[]? buf, uint len);
    [DllImport(L)] public static extern int FPDFAnnot_GetOptionCount(IntPtr form, IntPtr annot);
    [DllImport(L)] public static extern uint FPDFAnnot_GetOptionLabel(IntPtr form, IntPtr annot, int index, byte[]? buf, uint len);
    [DllImport(L)] public static extern int FPDFAnnot_IsChecked(IntPtr form, IntPtr annot);
    [DllImport(L)] public static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(L)] public static extern void FPDFText_ClosePage(IntPtr tp);
    [DllImport(L)] public static extern int FPDFText_CountChars(IntPtr tp);
    [DllImport(L)] public static extern uint FPDFText_GetUnicode(IntPtr tp, int index);
    [DllImport(L)] public static extern int FPDFText_GetCharBox(IntPtr tp, int index, out double l, out double r, out double b, out double t);
    [DllImport(L)] public static extern uint FPDFText_GetFontInfo(IntPtr tp, int index, byte[]? buf, uint len, out int flags);
    [DllImport(L)] public static extern int FPDFPage_CountObjects(IntPtr page);
    [DllImport(L)] public static extern IntPtr FPDFPage_GetObject(IntPtr page, int index);
    [DllImport(L)] public static extern int FPDFPageObj_GetType(IntPtr obj);
    [DllImport(L)] public static extern int FPDFFormObj_CountObjects(IntPtr obj);
    [DllImport(L)] public static extern IntPtr FPDFFormObj_GetObject(IntPtr obj, uint index);
    [DllImport(L)] public static extern int FPDFImageObj_GetImagePixelSize(IntPtr obj, out uint w, out uint h);
    [DllImport(L)] public static extern int FPDFImageObj_GetImageFilterCount(IntPtr obj);
    [DllImport(L)] public static extern uint FPDFImageObj_GetImageFilter(IntPtr obj, int index, byte[]? buf, uint len);
    [DllImport(L)] public static extern uint FPDFImageObj_GetImageDataRaw(IntPtr obj, byte[]? buf, uint len);
    [DllImport(L)] public static extern IntPtr FPDFImageObj_GetBitmap(IntPtr obj);
    [DllImport(L)] public static extern int FPDFBitmap_GetWidth(IntPtr b);
    [DllImport(L)] public static extern int FPDFBitmap_GetHeight(IntPtr b);
    [DllImport(L)] public static extern int FPDFBitmap_GetStride(IntPtr b);
    [DllImport(L)] public static extern int FPDFBitmap_GetFormat(IntPtr b);
    [DllImport(L)] public static extern byte* FPDFBitmap_GetBuffer(IntPtr b);
    [DllImport(L)] public static extern IntPtr FPDFBookmark_GetFirstChild(IntPtr doc, IntPtr bm);
    [DllImport(L)] public static extern IntPtr FPDFBookmark_GetNextSibling(IntPtr doc, IntPtr bm);
    [DllImport(L)] public static extern uint FPDFBookmark_GetTitle(IntPtr bm, byte[]? buf, uint len);
    [DllImport(L)] public static extern IntPtr FPDFBookmark_GetDest(IntPtr doc, IntPtr bm);
    [DllImport(L)] public static extern IntPtr FPDFBookmark_GetAction(IntPtr bm);
    [DllImport(L)] public static extern IntPtr FPDFAction_GetDest(IntPtr doc, IntPtr action);
    [DllImport(L)] public static extern int FPDFDest_GetDestPageIndex(IntPtr doc, IntPtr dest);

    [StructLayout(LayoutKind.Sequential)] public struct SizeF { public float W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct RectF { public float L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    public struct FileWrite { public int Version; public delegate* unmanaged<FileWrite*, byte*, uint, int> Write; }

    static MemoryStream? _sink;
    [UnmanagedCallersOnly]
    static int WriteBlock(FileWrite* self, byte* data, uint size) { _sink!.Write(new ReadOnlySpan<byte>(data, (int)size)); return 1; }

    /// <summary>flags：0 一般、3 移除加密。</summary>
    public static byte[] Save(IntPtr doc, uint flags = 0)
    {
        _sink = new MemoryStream();
        var fw = new FileWrite { Version = 1, Write = &WriteBlock };
        int ok = FPDF_SaveAsCopy(doc, &fw, flags);
        var r = _sink.ToArray(); _sink = null;
        if (ok == 0) throw new UserError("PDF 內容有問題，無法重新儲存。");
        return r;
    }

    public delegate uint TextFn(byte[]? buf, uint len);
    public static string Utf16(TextFn f)
    {
        uint n = f(null, 0);
        if (n <= 2) return "";
        var b = new byte[n]; f(b, n);
        return Encoding.Unicode.GetString(b, 0, (int)n - 2);
    }
}

/// <summary>要直接顯示給使用者看的錯誤。</summary>
public class UserError(string msg) : Exception(msg);
public class PasswordNeeded(bool wrong, bool owner) : UserError(
    wrong ? "密碼不正確，請再試一次。" : owner ? "這份 PDF 有權限保護，請輸入權限密碼才能修改。" : "這份 PDF 有設定密碼，請輸入密碼。");

/// <summary>一個字和它在畫面上的位置（左上角為原點，單位 pt）。</summary>
public record struct Glyph(char C, double X0, double Y0, double X1, double Y1);
public record BookmarkInfo(string Title, int Page, int Level);
public class FormFieldInfo
{
    public string Name = "", Label = "", Value = "";
    public int Type;            // 2 勾選、3 單選、4 下拉、5 清單、6 文字
    public bool Checked, Multiline, ReadOnly;
    public List<string> Options = new();
    public int Page;            // 0 起算
    public double X, Y, W, H;   // 顯示座標（pt）
}

/// <summary>用 PDFium 開啟的文件：畫面、文字、書籤、表單、圖片。</summary>
public sealed unsafe class PdfView : IDisposable
{
    public static readonly object Lock = new();
    static bool _init;
    readonly byte* _mem; IntPtr _doc;
    public int PageCount { get; }
    public bool Encrypted { get; }
    readonly (float W, float H)[] _sizes;

    static void Init() { if (!_init) { Native.FPDF_InitLibrary(); _init = true; } }

    public PdfView(byte[] data, string? password = null)
    {
        lock (Lock)
        {
            Init();
            _mem = (byte*)NativeMemory.Alloc((nuint)Math.Max(1, data.Length));
            Marshal.Copy(data, 0, (IntPtr)_mem, data.Length);
            byte[]? pw = string.IsNullOrEmpty(password) ? null : Encoding.UTF8.GetBytes(password + "\0");
            _doc = Native.FPDF_LoadMemDocument64(_mem, (nuint)data.Length, pw);
            if (_doc == IntPtr.Zero)
            {
                uint err = Native.FPDF_GetLastError();
                NativeMemory.Free(_mem);
                if (err == 4) throw new PasswordNeeded(pw != null, false);
                throw new UserError(err == 5 ? "這份 PDF 使用不支援的加密方式。" : "無法讀取這份 PDF，檔案可能已損壞，或不是 PDF 檔。");
            }
            Encrypted = Native.FPDF_GetSecurityHandlerRevision(_doc) >= 0;
            PageCount = Native.FPDF_GetPageCount(_doc);
            _sizes = new (float, float)[PageCount];
            for (int i = 0; i < PageCount; i++)
            {
                Native.FPDF_GetPageSizeByIndexF(_doc, i, out var s);
                _sizes[i] = s.W > 0 && s.H > 0 ? (s.W, s.H) : (595f, 842f);
            }
        }
    }

    /// <summary>true 代表有限制修改，而且目前不是用權限密碼開啟。</summary>
    public bool Restricted { get { lock (Lock) return Encrypted && (Native.FPDF_GetDocPermissions(_doc) & 8) == 0; } }

    public (float W, float H) Size(int i) => _sizes[i];
    public string Version { get { lock (Lock) return Native.FPDF_GetFileVersion(_doc, out int v) != 0 ? $"{v / 10}.{v % 10}" : "?"; } }
    public string Meta(string tag) { lock (Lock) return Native.Utf16((b, n) => Native.FPDF_GetMetaText(_doc, tag, b, n)); }

    /// <summary>把頁面畫到 BGRA 記憶體。</summary>
    public void RenderTo(int page, IntPtr pixels, int w, int h, int stride)
    {
        lock (Lock)
        {
            if (_doc == IntPtr.Zero) return;
            var bmp = Native.FPDFBitmap_CreateEx(w, h, 4, pixels, stride);
            Native.FPDFBitmap_FillRect(bmp, 0, 0, w, h, 0xFFFFFFFF);
            var pg = Native.FPDF_LoadPage(_doc, page);
            if (pg != IntPtr.Zero)
            {
                Native.FPDF_RenderPageBitmap(bmp, pg, 0, 0, w, h, 0, 1 | 2); // 註解＋清晰文字
                Native.FPDF_ClosePage(pg);
            }
            Native.FPDFBitmap_Destroy(bmp);
        }
    }

    public SKBitmap Render(int page, double dpi)
    {
        var (pw, ph) = Size(page);
        // 避免超大海報把記憶體用完
        double scale = Math.Min(dpi / 72.0, Math.Sqrt(60_000_000.0 / Math.Max(1, pw * ph)));
        int w = Math.Max(1, (int)Math.Round(pw * scale)), h = Math.Max(1, (int)Math.Round(ph * scale));
        var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        RenderTo(page, bmp.GetPixels(), w, h, bmp.RowBytes);
        return bmp;
    }

    public byte[] Save(bool removeSecurity = false) { lock (Lock) return Native.Save(_doc, removeSecurity ? 3u : 0u); }

    /// <summary>把所有頁面匯入新的文件，用來整理結構損壞的檔案。</summary>
    public byte[] Rebuild()
    {
        lock (Lock)
        {
            var d = Native.FPDF_CreateNewDocument();
            try
            {
                if (Native.FPDF_ImportPagesByIndex(d, _doc, null, 0, 0) == 0) throw new UserError("這份 PDF 的結構損壞，無法處理。");
                return Native.Save(d);
            }
            finally { Native.FPDF_CloseDocument(d); }
        }
    }

    /// <summary>頁面座標轉成顯示座標（左上角為原點）。</summary>
    static (double X, double Y) ToDisplay(double x, double y, Native.RectF b, int rot)
    {
        double w = b.R - b.L, h = b.T - b.B; x -= b.L; y -= b.B;
        return rot switch { 1 => (y, x), 2 => (w - x, y), 3 => (h - y, w - x), _ => (x, h - y) };
    }

    T WithPage<T>(int i, Func<IntPtr, T> f)
    {
        lock (Lock)
        {
            if (_doc == IntPtr.Zero) throw new ObjectDisposedException(nameof(PdfView));
            var p = Native.FPDF_LoadPage(_doc, i);
            if (p == IntPtr.Zero) throw new UserError($"第 {i + 1} 頁無法讀取。");
            try { return f(p); } finally { Native.FPDF_ClosePage(p); }
        }
    }

    /// <summary>依閱讀順序取得頁面文字；換行以 '\n' 表示（座標為 0）。</summary>
    public List<Glyph> Glyphs(int page) => WithPage(page, p =>
    {
        var list = new List<Glyph>();
        Native.FPDF_GetPageBoundingBox(p, out var box);
        int rot = Native.FPDFPage_GetRotation(p);
        var tp = Native.FPDFText_LoadPage(p);
        if (tp == IntPtr.Zero) return list;
        try
        {
            int n = Native.FPDFText_CountChars(tp);
            for (int i = 0; i < n; i++)
            {
                uint u = Native.FPDFText_GetUnicode(tp, i);
                if (u == '\r' || u == 0 || u == 0xFFFE) continue;
                if (u == '\n') { list.Add(new('\n', 0, 0, 0, 0)); continue; }
                Native.FPDFText_GetCharBox(tp, i, out double l, out double r, out double b, out double t);
                var a = ToDisplay(l, b, box, rot); var c = ToDisplay(r, t, box, rot);
                double x0 = Math.Min(a.X, c.X), x1 = Math.Max(a.X, c.X), y0 = Math.Min(a.Y, c.Y), y1 = Math.Max(a.Y, c.Y);
                if (u > 0xFFFF)
                {
                    var s = char.ConvertFromUtf32((int)u);
                    list.Add(new(s[0], x0, y0, x1, y1)); list.Add(new(s[1], x1, y0, x1, y1));
                }
                else list.Add(new((char)u, x0, y0, x1, y1));
            }
        }
        finally { Native.FPDFText_ClosePage(tp); }
        return list;
    });

    public string Text(int page) => new string(Glyphs(page).Select(g => g.C).ToArray());

    public HashSet<string> Fonts(int page) => WithPage(page, p =>
    {
        var set = new HashSet<string>();
        var tp = Native.FPDFText_LoadPage(p);
        int n = Math.Min(3000, Native.FPDFText_CountChars(tp));
        for (int i = 0; i < n; i += 7)
        {
            uint len = Native.FPDFText_GetFontInfo(tp, i, null, 0, out _);
            if (len < 2) continue;
            var b = new byte[len]; Native.FPDFText_GetFontInfo(tp, i, b, len, out _);
            var name = Encoding.UTF8.GetString(b, 0, (int)len - 1);
            if (name.Length > 7 && name[6] == '+') name = name[7..];
            if (name.Length > 0) set.Add(name);
        }
        Native.FPDFText_ClosePage(tp);
        return set;
    });

    public List<BookmarkInfo> Bookmarks()
    {
        var list = new List<BookmarkInfo>();
        lock (Lock) Walk(IntPtr.Zero, 0);
        return list;
        void Walk(IntPtr parent, int level)
        {
            var seen = 0;
            for (var b = Native.FPDFBookmark_GetFirstChild(_doc, parent); b != IntPtr.Zero && seen++ < 5000 && level < 8; b = Native.FPDFBookmark_GetNextSibling(_doc, b))
            {
                var bm = b;
                var title = Native.Utf16((buf, n) => Native.FPDFBookmark_GetTitle(bm, buf, n));
                var dest = Native.FPDFBookmark_GetDest(_doc, b);
                if (dest == IntPtr.Zero)
                {
                    var act = Native.FPDFBookmark_GetAction(b);
                    if (act != IntPtr.Zero) dest = Native.FPDFAction_GetDest(_doc, act);
                }
                int pg = dest == IntPtr.Zero ? 0 : Math.Max(0, Native.FPDFDest_GetDestPageIndex(_doc, dest));
                list.Add(new(title, pg + 1, level));
                Walk(b, level + 1);
            }
        }
    }

    /// <summary>不含超連結的註解數量（註記、表單欄位、印章等）。</summary>
    public int AnnotCount(int page) => WithPage(page, p =>
    {
        int c = 0, n = Native.FPDFPage_GetAnnotCount(p);
        for (int i = 0; i < n; i++)
        {
            var a = Native.FPDFPage_GetAnnot(p, i);
            if (a == IntPtr.Zero) continue;
            if (Native.FPDFAnnot_GetSubtype(a) != 2) c++;
            Native.FPDFPage_CloseAnnot(a);
        }
        return c;
    });

    /// <summary>把註解和表單變成頁面內容。沒有註解時傳回 null。</summary>
    public byte[]? Flattened()
    {
        bool any = false;
        for (int i = 0; i < PageCount; i++)
        {
            if (AnnotCount(i) == 0) continue;
            if (WithPage(i, p => Native.FPDFPage_Flatten(p, 0)) == 1) any = true;
        }
        return any ? Save() : null;
    }

    public List<FormFieldInfo> FormFields()
    {
        var res = new List<FormFieldInfo>();
        lock (Lock)
        {
            var info = NativeMemory.AllocZeroed(512); *(int*)info = 2;
            var form = Native.FPDFDOC_InitFormFillEnvironment(_doc, (IntPtr)info);
            try
            {
                if (form == IntPtr.Zero) return res;
                for (int i = 0; i < PageCount; i++)
                    WithPage(i, p =>
                    {
                        Native.FPDF_GetPageBoundingBox(p, out var box);
                        int rot = Native.FPDFPage_GetRotation(p);
                        int n = Native.FPDFPage_GetAnnotCount(p);
                        for (int k = 0; k < n; k++)
                        {
                            var a = Native.FPDFPage_GetAnnot(p, k);
                            if (a == IntPtr.Zero) continue;
                            if (Native.FPDFAnnot_GetSubtype(a) == 20)
                            {
                                int type = Native.FPDFAnnot_GetFormFieldType(form, a);
                                int flags = Native.FPDFAnnot_GetFormFieldFlags(form, a);
                                Native.FPDFAnnot_GetRect(a, out var r);
                                var q = ToDisplay(r.L, r.B, box, rot); var s = ToDisplay(r.R, r.T, box, rot);
                                var f = new FormFieldInfo
                                {
                                    Type = type, Page = i, ReadOnly = (flags & 1) != 0, Multiline = (flags & 4096) != 0,
                                    X = Math.Min(q.X, s.X), Y = Math.Min(q.Y, s.Y), W = Math.Abs(q.X - s.X), H = Math.Abs(q.Y - s.Y),
                                    Name = Native.Utf16((b, l) => Native.FPDFAnnot_GetFormFieldName(form, a, b, l)),
                                    Label = Native.Utf16((b, l) => Native.FPDFAnnot_GetFormFieldAlternateName(form, a, b, l)),
                                    Value = Native.Utf16((b, l) => Native.FPDFAnnot_GetFormFieldValue(form, a, b, l)),
                                };
                                if (type is 2 or 3) f.Checked = Native.FPDFAnnot_IsChecked(form, a) != 0;
                                int oc = type is 4 or 5 ? Native.FPDFAnnot_GetOptionCount(form, a) : 0;
                                for (int o = 0; o < oc; o++) { int oi = o; f.Options.Add(Native.Utf16((b, l) => Native.FPDFAnnot_GetOptionLabel(form, a, oi, b, l))); }
                                if (type is >= 2 and <= 6) res.Add(f);
                            }
                            Native.FPDFPage_CloseAnnot(a);
                        }
                        return 0;
                    });
            }
            finally { if (form != IntPtr.Zero) Native.FPDFDOC_ExitFormFillEnvironment(form); NativeMemory.Free(info); }
        }
        return res;
    }

    /// <summary>移除表單欄位（填好的內容由上層另外畫上去），其他註解保留。</summary>
    public byte[] WithoutWidgets()
    {
        for (int i = 0; i < PageCount; i++)
            WithPage(i, p =>
            {
                for (int k = Native.FPDFPage_GetAnnotCount(p) - 1; k >= 0; k--)
                {
                    var a = Native.FPDFPage_GetAnnot(p, k);
                    if (a == IntPtr.Zero) continue;
                    int t = Native.FPDFAnnot_GetSubtype(a);
                    Native.FPDFPage_CloseAnnot(a);
                    if (t == 20) Native.FPDFPage_RemoveAnnot(p, k);
                }
                return 0;
            });
        return Save();
    }

    /// <summary>取出頁面內嵌的圖片：JPEG 保留原檔，其他轉成 PNG。</summary>
    public List<(byte[] Data, string Ext, int W, int H)> Images(int page, int minSize) => WithPage(page, p =>
    {
        var res = new List<(byte[], string, int, int)>();
        int n = Native.FPDFPage_CountObjects(p);
        for (int i = 0; i < n; i++) Visit(Native.FPDFPage_GetObject(p, i), 0);
        return res;
        void Visit(IntPtr o, int depth)
        {
            int type = Native.FPDFPageObj_GetType(o);
            if (type == 5 && depth < 5)
            {
                int c = Native.FPDFFormObj_CountObjects(o);
                for (int i = 0; i < c; i++) Visit(Native.FPDFFormObj_GetObject(o, (uint)i), depth + 1);
            }
            if (type != 3) return;
            Native.FPDFImageObj_GetImagePixelSize(o, out uint w, out uint h);
            if (w < minSize || h < minSize) return;
            if (Native.FPDFImageObj_GetImageFilterCount(o) == 1)
            {
                var fb = new byte[64]; uint fl = Native.FPDFImageObj_GetImageFilter(o, 0, fb, 64);
                if (fl > 1 && Encoding.ASCII.GetString(fb, 0, (int)fl - 1) == "DCTDecode")
                {
                    uint len = Native.FPDFImageObj_GetImageDataRaw(o, null, 0);
                    var raw = new byte[len]; Native.FPDFImageObj_GetImageDataRaw(o, raw, len);
                    res.Add((raw, ".jpg", (int)w, (int)h)); return;
                }
            }
            var b = Native.FPDFImageObj_GetBitmap(o);
            if (b == IntPtr.Zero) return;
            try
            {
                int bw = Native.FPDFBitmap_GetWidth(b), bh = Native.FPDFBitmap_GetHeight(b), st = Native.FPDFBitmap_GetStride(b), fmt = Native.FPDFBitmap_GetFormat(b);
                byte* src = Native.FPDFBitmap_GetBuffer(b);
                using var bmp = new SKBitmap(new SKImageInfo(bw, bh, SKColorType.Bgra8888, fmt == 4 ? SKAlphaType.Unpremul : SKAlphaType.Opaque));
                byte* dst = (byte*)bmp.GetPixels();
                int bpp = fmt switch { 1 => 1, 2 => 3, _ => 4 };
                for (int y = 0; y < bh; y++)
                    for (int x = 0; x < bw; x++)
                    {
                        byte* s = src + y * st + x * bpp; byte* d = dst + y * bmp.RowBytes + x * 4;
                        d[0] = s[0]; d[1] = bpp == 1 ? s[0] : s[1]; d[2] = bpp == 1 ? s[0] : s[2]; d[3] = fmt == 4 ? s[3] : (byte)255;
                    }
                using var img = SKImage.FromBitmap(bmp);
                using var png = img.Encode(SKEncodedImageFormat.Png, 100);
                res.Add((png.ToArray(), ".png", bw, bh));
            }
            finally { Native.FPDFBitmap_Destroy(b); }
        }
    });

    public void Dispose()
    {
        lock (Lock)
        {
            if (_doc == IntPtr.Zero) return;
            Native.FPDF_CloseDocument(_doc); _doc = IntPtr.Zero;
            NativeMemory.Free(_mem);
        }
    }
}
