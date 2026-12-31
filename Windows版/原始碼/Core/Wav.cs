namespace ToolBox.Core;
public static class WavFile
{
    public static void Header(Stream s, int rate, int ch, long bytes)
    {
        using var w = new BinaryWriter(s, System.Text.Encoding.ASCII, true); w.Write("RIFF"u8); w.Write((uint)(36 + bytes)); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((short)(ch * 2)); w.Write((short)16); w.Write("data"u8); w.Write((uint)bytes);
    }
    public static void Write(string path, float[] mono, int rate) { using var f = File.Create(path); Header(f, rate, 1, mono.Length * 2L); var b = new byte[mono.Length * 2]; for (int i = 0; i < mono.Length; i++) BitConverter.TryWriteBytes(b.AsSpan(i * 2), (short)(Math.Clamp(mono[i], -1, 1) * 32767)); f.Write(b); }
    /// <summary>考試用的「叮咚」提示音。</summary>
    public static float[] Chime(int rate, params double[] freq)
    {
        double each = 0.45, tail = 0.9; var o = new float[(int)((each * (freq.Length - 1) + tail) * rate)];
        for (int k = 0; k < freq.Length; k++) { int at = (int)(k * each * rate); for (int i = 0; at + i < o.Length; i++) { double t = (double)i / rate, e = Math.Exp(-t * 4.5) * Math.Min(1, t * 200); o[at + i] += (float)(e * 0.36 * (Math.Sin(2 * Math.PI * freq[k] * t) + 0.35 * Math.Sin(4 * Math.PI * freq[k] * t) + 0.12 * Math.Sin(6 * Math.PI * freq[k] * t))); } } return o;
    }
}
