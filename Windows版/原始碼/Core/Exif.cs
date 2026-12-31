using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace ToolBox.Core;

/// <summary>照片裡的隱藏資料：讀出地點、時間、相機，並在不重新壓縮的情況下清掉。</summary>
public class Exif
{
    public bool Gps; public string? Place, Camera, Author; public DateTime? Taken; public int Orientation = 1; public bool Any;
    public static Exif Read(byte[] d)
    {
        var e = new Exif(); try
        {
            if (IsJpg(d)) { foreach (var (m, at, len) in Segments(d)) { if (m == 0xE1 && len > 8 && d.AsSpan(at, 6).SequenceEqual("Exif\0\0"u8)) e.Tiff(d.AsSpan(at + 6, len - 6)); if (m is 0xE1 or 0xED or 0xFE) e.Any = true; } }
            else if (IsPng(d)) foreach (var (t, at, len, _) in Chunks(d)) { if (t == "eXIf") e.Tiff(d.AsSpan(at, len)); if (Meta(t)) e.Any = true; }
            else if (IsWebp(d)) foreach (var (t, at, len) in Riff(d)) { if (t == "EXIF") { var s = d.AsSpan(at, len); e.Tiff(s.StartsWith("Exif\0\0"u8) ? s[6..] : s); } if (t is "EXIF" or "XMP ") e.Any = true; }
            else { int i = d.AsSpan().IndexOf("Exif\0\0"u8); if (i >= 0) { e.Any = true; e.Tiff(d.AsSpan(i + 6)); } }
        }
        catch (Exception x) when (x is ArgumentException or IndexOutOfRangeException or OverflowException) { } return e;
    }
    void Tiff(ReadOnlySpan<byte> t)
    {
        Any = true; bool le = t[0] == 'I'; int U16(ReadOnlySpan<byte> s, int o) => le ? BinaryPrimitives.ReadUInt16LittleEndian(s[o..]) : BinaryPrimitives.ReadUInt16BigEndian(s[o..]); uint U32(ReadOnlySpan<byte> s, int o) => le ? BinaryPrimitives.ReadUInt32LittleEndian(s[o..]) : BinaryPrimitives.ReadUInt32BigEndian(s[o..]);
        string make = "", model = ""; uint exif = 0, gps = 0; var b = t.ToArray();
        string Str(int p) { int n = (int)U32(b, p + 4), o = n <= 4 ? p + 8 : (int)U32(b, p + 8); return Encoding.UTF8.GetString(b, o, Math.Min(n, b.Length - o)).TrimEnd('\0', ' '); }
        double Rat(int o) { uint a = U32(b, o), c = U32(b, o + 4); return c == 0 ? 0 : (double)a / c; }
        void Dir(uint off, Action<int, int> f) { if (off == 0 || off + 2 > b.Length) return; int n = U16(b, (int)off); for (int i = 0; i < n; i++) { int p = (int)off + 2 + i * 12; if (p + 12 > b.Length) return; f(U16(b, p), p); } }
        Dir(U32(b, 4), (tag, p) => { switch (tag) { case 0x10F: make = Str(p); break; case 0x110: model = Str(p); break; case 0x112: Orientation = U16(b, p + 8); break; case 0x13B: Author = Str(p); break; case 0x132: Date(Str(p)); break; case 0x8769: exif = U32(b, p + 8); break; case 0x8825: gps = U32(b, p + 8); break; } });
        Dir(exif, (tag, p) => { if (tag == 0x9003) { Taken = null; Date(Str(p)); } }); double lat = 0, lon = 0; string ns = "", ew = "";
        Dir(gps, (tag, p) => { double Dms() { int o = (int)U32(b, p + 8); return Rat(o) + Rat(o + 8) / 60 + Rat(o + 16) / 3600; } switch (tag) { case 1: ns = Str(p); break; case 2: lat = Dms(); break; case 3: ew = Str(p); break; case 4: lon = Dms(); break; } });
        if (lat != 0 || lon != 0) { Gps = true; Place = $"{lat.ToString("F4", CultureInfo.InvariantCulture)}°{(ns.StartsWith('S') ? "S" : "N")}, {lon.ToString("F4", CultureInfo.InvariantCulture)}°{(ew.StartsWith('W') ? "W" : "E")}"; } Camera = (model.StartsWith(make) ? model : make + " " + model).Trim(); if (Camera == "") Camera = null;
        void Date(string s) { if (Taken == null && DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) Taken = d; }
    }
    static bool IsJpg(byte[] d) => d.Length > 4 && d[0] == 0xFF && d[1] == 0xD8; static bool IsPng(byte[] d) => d.Length > 8 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N'; static bool IsWebp(byte[] d) => d.Length > 16 && d.AsSpan(0, 4).SequenceEqual("RIFF"u8) && d.AsSpan(8, 4).SequenceEqual("WEBP"u8);
    static bool Meta(string t) => t is "eXIf" or "tEXt" or "zTXt" or "iTXt" or "tIME";
    static IEnumerable<(int Marker, int At, int Len)> Segments(byte[] d) { int i = 2; while (i + 4 <= d.Length && d[i] == 0xFF) { int m = d[i + 1]; if (m == 0xDA) yield break; if (m == 0xFF) { i++; continue; } int n = (d[i + 2] << 8 | d[i + 3]) - 2; if (n < 0 || i + 4 + n > d.Length) yield break; yield return (m, i + 4, n); i += 4 + n; } }
    static IEnumerable<(string Type, int At, int Len, int Start)> Chunks(byte[] d) { int i = 8; while (i + 12 <= d.Length) { int n = BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(i)); if (n < 0 || i + 12 + n > d.Length) yield break; yield return (Encoding.ASCII.GetString(d, i + 4, 4), i + 8, n, i); i += 12 + n; } }
    static IEnumerable<(string Type, int At, int Len)> Riff(byte[] d) { int i = 12; while (i + 8 <= d.Length) { int n = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(i + 4)); if (n < 0 || i + 8 + n > d.Length) yield break; yield return (Encoding.ASCII.GetString(d, i, 4), i + 8, n); i += 8 + n + (n & 1); } }

    /// <summary>清掉隱藏資料，影像本身完全不變；不支援的格式傳回 null。照片方向會保留。</summary>
    public static byte[]? Strip(byte[] d)
    {
        var o = new MemoryStream(d.Length); if (IsJpg(d))
        {
            int ori = Read(d).Orientation; o.Write(d, 0, 2); int end = 2; bool wrote = ori is <= 1 or > 8; void Ori() { if (wrote) return; wrote = true; byte[] e = { 0xFF, 0xE1, 0, 34, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)ori, 0, 0, 0, 0, 0, 0 }; o.Write(e); }
            foreach (var (m, at, len) in Segments(d)) { end = at + len; bool icc = m == 0xE2 && len > 11 && d.AsSpan(at, 11).SequenceEqual("ICC_PROFILE"u8); if (m != 0xE0) Ori(); if (m is >= 0xE1 and <= 0xEF && m != 0xEE && !icc || m == 0xFE) continue; o.Write(d, at - 4, len + 4); } Ori();
            // 影像結束後面可能還接著縮圖或另一張照片（人像模式），一起去掉
            int eoi = ScanEnd(d, end); o.Write(d, end, eoi - end); return o.ToArray();
        }
        if (IsPng(d)) { int ori = Read(d).Orientation; if (ori > 1) return null; o.Write(d, 0, 8); foreach (var (t, _, len, st) in Chunks(d)) if (!Meta(t)) o.Write(d, st, len + 12); return o.ToArray(); }
        if (IsWebp(d)) { if (Read(d).Orientation > 1) return null; o.Write(d, 0, 12); foreach (var (t, at, len) in Riff(d)) { if (t is "EXIF" or "XMP ") continue; int p = (int)o.Length; o.Write(d, at - 8, Math.Min(len + 8 + (len & 1), d.Length - at + 8)); if (t == "VP8X") { o.Position = p + 8; o.WriteByte((byte)(d[at] & ~0x0C)); o.Position = o.Length; } } var r = o.ToArray(); BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(4), r.Length - 8); return r; }
        return null;
    }
    static int ScanEnd(byte[] d, int i) { for (; i + 1 < d.Length; i++) if (d[i] == 0xFF && d[i + 1] == 0xD9) return i + 2; return d.Length; }
}
