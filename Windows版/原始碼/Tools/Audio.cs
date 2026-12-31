using System.Text;
using System.Text.RegularExpressions;
using ToolBox.Core;

namespace ToolBox.Tools;

/// <summary>聲音工具共用的設定。放影片進來時會取影片的聲音。</summary>
public abstract class AudioTool : Tool
{
    public const double Sec = 300;     // 預覽最多做 5 分鐘
    protected AudioTool() { Cat = Cat.聲音; Input = In.Audio; Slow = true; SampleNote = "先預覽一部分，輸出時會處理完整聲音。"; }
    protected static string N(double v) => Ff.N(v);
    protected static Choice Format() => new("輸出格式", Ff.AudioFormats);
    public static string Ext(string fmt) => "." + fmt.ToLowerInvariant();
}

public class AudioConvertTool : AudioTool
{
    readonly Choice fmt, rate, ch;
    public AudioConvertTool()
    {
        Id = "aconvert"; Name = "聲音轉檔"; Icon = "music-box"; Desc = "MP3、WAV、M4A、FLAC 等格式互轉"; Keys = "轉檔 mp3 wav m4a flac ogg wma aac amr 錄音 格式"; Tip = "也可以放影片，會自動取出聲音。";
        fmt = Add(Format()); rate = Add(new Choice("音質", "一般（192k）", "最好（320k）", "檔案小（96k）") { When = () => fmt.V is not ("WAV" or "FLAC") }); ch = Add(new Choice("聲道", "和原本一樣", "單聲道"));
    }
    public override void Run(Job job) => Convert(job, fmt.V, rate.V, ch.V == "單聲道");
    public static void Convert(Job job, string fmt, string rate, bool mono = false)
    {
        int k = rate.Contains("320") ? 320 : rate.Contains("96") ? 96 : 192, i = 0;
        foreach (var f in job.Files) { var m = f.Media!; int n = i++; double len = job.Limit(m.Duration, AudioTool.Sec); var a = new List<string> { "-t", Ff.N(len), "-i", m.Path, "-map", "0:a:0", "-map_metadata", "0" }; a.AddRange(new[] { "-ac", mono ? "1" : "2" }); if (fmt is "MP3" or "WMA" && m.ARate > 48000) a.AddRange(new[] { "-ar", "48000" }); a.AddRange(Ff.AudioCodec(fmt, k)); a.Add(job.NewPath(f.Name + AudioTool.Ext(fmt))); job.Ff(a, len, n, job.Files.Count, f.Name); }
        job.Notes.Add($"{Units.Size(job.Files.Sum(f => f.Size))} → {Units.Size(job.Outputs.Sum(o => new FileInfo(o).Length))}{(job.Sampled ? "（預覽的部分）" : "")}");
    }
}

public class AudioTrimTool : AudioTool, ITimeline
{
    public List<Seg> Segs { get; } = new(); public bool Single => false; public string SegHint => mode.V == "留下" ? "拖曳框出要留下的片段，可以框很多段" : "拖曳框出要刪掉的片段，可以框很多段"; readonly Choice mode, output, fmt; readonly Num fade;
    public AudioTrimTool()
    {
        Id = "atrim"; Name = "聲音剪切"; Icon = "content-cut"; EditorKind = "timeline"; MaxFiles = 1; Slow = false; Desc = "看著波形，留下或刪掉片段"; Keys = "剪輯 剪接 裁 片段 波形 鈴聲 分割"; SampleNote = "預覽只接上每段的開頭和結尾，方便檢查接點。輸出時會是完整片段。";
        mode = Add(new Choice("框起來的片段", "留下", "刪掉")); output = Add(new Choice("輸出成", "接成一個", "每段一個檔")); fade = Add(new Num("每段頭尾淡入淡出", 0, 0, 5, 0.5, "秒")); fmt = Add(Format());
    }
    public override string? NotReady(List<InputFile> f) => Segs.Count == 0 ? "請到「編輯」，在波形上拖曳，框出片段。" : Cuts.Keep(Segs, f[0].Media!.Duration, mode.V == "刪掉").Count == 0 ? "整段聲音都被刪掉了，請留下一些片段。" : null;
    public override void FilesChanged(List<InputFile> f) { if (f.Count == 0) Segs.Clear(); else Segs.RemoveAll(s => s.A >= f[0].Media!.Duration); }
    public override void Run(Job job)
    {
        var f = job.Files[0]; var m = f.Media!; var keep = Cuts.Keep(Segs, m.Duration, mode.V == "刪掉"); var clips = keep.Select(s => new Clip(m, s.A, s.Len)).ToList(); double fd = Math.Max(fade.V, 0.008); int rate = Rate(m); var codec = Ff.AudioCodec(fmt.V);
        if (output.V == "接成一個") Ff.Join(Cuts.Clips(job, clips, 90), 0, 0, 0, "", codec, job.NewPath($"{f.Name}_剪輯{Ext(fmt.V)}"), job.Ct, p => job.Step(p, 1, "剪接聲音"), fd, rate: rate);
        else for (int i = 0; i < clips.Count; i++) { int k = i; Ff.Join(new() { clips[i] }, 0, 0, 0, "", codec, job.NewPath($"{f.Name}_片段{i + 1:00}{Ext(fmt.V)}"), job.Ct, p => job.Step(k + p, clips.Count, $"第 {k + 1} 段"), fd, rate: rate); }
        job.Notes.Add($"共 {keep.Count} 段，完整長度 {MediaInfo.Clock(keep.Sum(s => s.Len), true)}");
    }
    public static int Rate(MediaInfo m) => m.ARate is 44100 or 48000 ? m.ARate : 44100;
}

public class AudioMergeTool : AudioTool
{
    readonly Num gap, fade; readonly Choice fmt; readonly Text name; readonly Check level;
    public AudioMergeTool()
    {
        Id = "amerge"; Name = "聲音合併"; Icon = "merge"; Input = In.Sound; MinFiles = 2; Ordered = OneOutput = true; Slow = false; Desc = "很多段接成一個，中間可以留空白"; Keys = "合併 串接 接起來 組曲 運動會 音樂"; Tip = "檔案旁邊的箭頭可以調整先後順序。"; SampleNote = "預覽只接上每段的開頭和結尾，輸出時會是完整聲音。";
        gap = Add(new Num("中間空白", 0, 0, 60, 0.5, "秒")); fade = Add(new Num("每段淡入淡出", 0, 0, 10, 0.5, "秒")); level = Add(new Check("把每段音量調成差不多", true)); fmt = Add(Format()); name = Add(new Text("檔名", "聲音合併"));
    }
    public override void Run(Job job)
    {
        var tmp = Directory.CreateTempSubdirectory("ToolBox_").FullName;
        try
        {
            var src = new List<MediaInfo>(); int i = 0;
            foreach (var f in job.Files) { int n = i++; if (!level.V) { src.Add(f.Media!); continue; } var o = Path.Combine(tmp, n + ".wav"); double len = f.Media!.Duration; var g = Loud.Gain(f.Media!, -16, job.Ct); job.Ff(new[] { "-i", f.Path, "-map", "0:a:0", "-af", g, "-ar", "48000", "-c:a", "pcm_s16le", o }, len, n, job.Files.Count * 2, "調整音量"); src.Add(Ff.Probe(o)); }
            Ff.Join(Cuts.Clips(job, src.Select(m => new Clip(m, 0, m.Duration)), 20), 0, 0, 0, "", Ff.AudioCodec(fmt.V), job.NewPath((name.V.Trim() == "" ? "聲音合併" : name.V) + Ext(fmt.V)), job.Ct, p => job.Step(0.5 + p / 2, 1, "合併聲音"), Math.Max(fade.V, 0.008), gap.V);
            job.Notes.Add($"{src.Count} 段，完整長度 {MediaInfo.Clock(src.Sum(m => m.Duration) + gap.V * (src.Count - 1))}");
        }
        finally { Directory.Delete(tmp, true); }
    }
}

/// <summary>量測音量，換算成要調整多少。用整段同一個倍數，不會忽大忽小。</summary>
public static class Loud
{
    public static string Gain(MediaInfo m, double target, CancellationToken ct, double len = 0)
    {
        var a = new List<string>(); if (len > 0) a.AddRange(new[] { "-t", Ff.N(len) }); a.AddRange(new[] { "-i", m.Path, "-map", "0:a:0", "-af", "ebur128=peak=true:framelog=quiet", "-f", "null", "-" }); var s = Ff.Run(a, ct, level: "info");
        var i = Regex.Matches(s, @"I:\s+(-?[\d.]+) LUFS").LastOrDefault(); if (i == null) return "anull"; double v = double.Parse(i.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture); if (v < -65) return "anull"; double g = Math.Clamp(target - v, -30, 30); return $"volume={Ff.N(g)}dB,alimiter=limit=0.95:level=0:attack=5:release=80";
    }
}

public class AudioLevelTool : AudioTool
{
    readonly Choice mode, fmt; readonly Num gain, fin, fout;
    public AudioLevelTool()
    {
        Id = "alevel"; Name = "音量一致、淡入淡出"; Icon = "volume-high"; Desc = "忽大忽小的錄音調成一樣大聲"; Keys = "音量 大聲 小聲 放大 一致 平均 淡入 淡出 正規化";
        mode = Add(new Choice("音量", "調成一樣大聲", "自己調", "不改變") { Hint = "「調成一樣大聲」會讓每個檔案聽起來差不多" }); gain = Add(new Num("音量", 150, 10, 500, 10, "%") { When = () => mode.V == "自己調" }); fin = Add(new Num("開頭淡入", 0, 0, 20, 0.5, "秒")); fout = Add(new Num("結尾淡出", 0, 0, 20, 0.5, "秒")); fmt = Add(Format());
    }
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; double len = job.Limit(m.Duration, Sec); var af = new List<string>(); job.Step(n, job.Files.Count, "量測音量"); if (mode.V == "調成一樣大聲") af.Add(Loud.Gain(m, -16, job.Ct)); else if (mode.V == "自己調") af.Add($"volume={N(gain.V / 100)},alimiter=limit=0.97:level=0");
            if (fin.V > 0) af.Add($"afade=t=in:d={N(Math.Min(fin.V, len / 2))}"); if (fout.V > 0) af.Add($"afade=t=out:st={N(Math.Max(0, len - fout.V))}:d={N(Math.Min(fout.V, len))}"); if (af.Count == 0) af.Add("anull");
            job.Ff(new[] { "-t", N(len), "-i", m.Path, "-map", "0:a:0", "-af", string.Join(",", af), "-ar", AudioTrimTool.Rate(m).ToString() }.Concat(Ff.AudioCodec(fmt.V)).Append(job.NewPath($"{f.Name}_音量{Ext(fmt.V)}")), len, n, job.Files.Count, f.Name);
        }
    }
}

public class AudioCleanTool : AudioTool
{
    readonly Choice noise, fmt; readonly Check gap; readonly Num min, keep, level;
    public AudioCleanTool()
    {
        Id = "aclean"; Name = "去除底噪、剪掉空白"; Icon = "auto-fix"; Desc = "減少冷氣聲，自動剪掉沒聲音的地方"; Keys = "降噪 雜音 底噪 冷氣 嗡嗡 靜音 空白 停頓 會議"; Tip = "突然的聲音（關門、咳嗽）去不掉。";
        noise = Add(new Choice("去除底噪", "一般", "加強", "不處理") { Hint = "「加強」可能讓人聲聽起來有點悶" }); gap = Add(new Check("剪掉長時間沒聲音的地方", true)); min = Add(new Num("安靜超過", 1.5, 0.3, 30, 0.1, "秒才剪") { When = () => gap.V }); keep = Add(new Num("剪完保留", 0.5, 0, 5, 0.1, "秒") { When = () => gap.V }); level = Add(new Num("多小聲算安靜", 38, 20, 60, 1, "") { When = () => gap.V, Hint = "剪太多就調大，剪太少就調小" }); fmt = Add(Format());
    }
    public override string? NotReady(List<InputFile> f) => noise.V == "不處理" && !gap.V ? "請至少選擇一項要做的處理。" : null;
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; double len = job.Limit(m.Duration, Sec); var af = new List<string>(); if (noise.V != "不處理") af.Add(noise.V == "加強" ? "highpass=f=90,afftdn=nr=24:nf=-38:tn=1,afftdn=nr=10:nf=-45" : "highpass=f=70,afftdn=nr=14:nf=-42:tn=1");
            var o = job.NewPath($"{f.Name}_整理{Ext(fmt.V)}"); int r = AudioTrimTool.Rate(m); if (af.Count == 0) af.Add("anull"); var src = new[] { "-t", N(len), "-i", m.Path, "-map", "0:a:0", "-af", string.Join(",", af), "-ar", r.ToString() };
            if (!gap.V) { job.Ff(src.Concat(Ff.AudioCodec(fmt.V)).Append(o), len, n, job.Files.Count, f.Name); continue; }
            var raw = Path.GetTempFileName(); try
            {
                double left = Tighten(src, raw, r, len, p => job.Step(n + p * 0.7, job.Files.Count, f.Name), job.Ct); if (left < 0.05) throw new UserError($"「{f.Name}」整段都被當成安靜。\n請把「多小聲算安靜」調大。");
                Ff.Run(new[] { "-f", "s16le", "-ar", r.ToString(), "-ac", "2", "-i", raw }.Concat(Ff.AudioCodec(fmt.V)).Append(o), job.Ct, left, p => job.Step(n + 0.7 + p * 0.3, job.Files.Count, f.Name)); job.Notes.Add($"「{f.Name}」{MediaInfo.Clock(len)} → {MediaInfo.Clock(left)}");
            }
            finally { File.Delete(raw); }
        }
    }
    /// <summary>把超過指定長度的安靜縮短，接點用很短的淡入淡出，不會有爆音。傳回剩下的秒數。</summary>
    double Tighten(string[] src, string raw, int rate, double len, Action<double> step, CancellationToken ct)
    {
        using var p = Ff.Decode(src.Concat(new[] { "-ac", "2", "-f", "s16le", "pipe:1" })); using var reg = ct.Register(() => Ff.Kill(p)); using var o = new BufferedStream(File.Create(raw), 1 << 20); var st = p.StandardOutput.BaseStream;
        int win = rate / 50; double lim = Math.Pow(10, -level.V / 20) * 32768; int max = (int)(min.V * 50), hold = (int)(Math.Min(keep.V, min.V) * 50), side = Math.Max(1, hold / 2); long outN = 0, inN = 0; bool begun = false; var quiet = new List<byte[]>(); long run = 0; var buf = new byte[win * 4]; int got;
        while ((got = st.ReadAtLeast(buf, buf.Length, false)) > 0)
        {
            ct.ThrowIfCancellationRequested(); got -= got % 4; if (got == 0) break; double e = 0; for (int i = 0; i + 1 < got; i += 2) { double v = BitConverter.ToInt16(buf, i); e += v * v; } e = Math.Sqrt(e / (got / 2)); var b = buf.AsSpan(0, got).ToArray(); inN += got / 4; if (inN / win % 100 == 0) step(Math.Min(1, inN / (double)rate / len));
            if (e < lim) { quiet.Add(b); run++; if (run > max && quiet.Count > side * 2 + 2) quiet.RemoveAt(side); } else { Flush(false); Put(b); begun = true; }
        }
        ct.ThrowIfCancellationRequested(); if (begun) Flush(true); return outN / (double)rate;
        void Flush(bool end)
        {
            if (run > max) { if (!begun) quiet = quiet.TakeLast(Math.Min(side, 15)).ToList(); else if (end) quiet = quiet.Take(side).ToList(); else { var a = quiet.Take(side).ToList(); var z = quiet.TakeLast(side).ToList(); Fade(a[^1], true); Fade(z[0], false); quiet = a.Concat(z).ToList(); } } foreach (var q in quiet) Put(q); quiet = new(); run = 0;
        }
        void Put(byte[] b) { o.Write(b); outN += b.Length / 4; }
        static void Fade(byte[] b, bool down) { int n = b.Length / 4; for (int i = 0; i < n; i++) for (int c = 0; c < 2; c++) { int at = i * 4 + c * 2; double k = (double)i / n; BitConverter.TryWriteBytes(b.AsSpan(at), (short)(BitConverter.ToInt16(b, at) * (down ? 1 - k : k))); } }
    }
}

public class AudioSpeedTool : AudioTool
{
    readonly Num k, key; readonly Choice fmt;
    public AudioSpeedTool()
    {
        Id = "aspeed"; Name = "聲音變速、升降 Key"; Icon = "speedometer"; Desc = "放慢練聽力、練舞，或升降音高"; Keys = "速度 變慢 變快 升降 key 移調 音高 跳舞 聽力 倍速 伴奏"; k = Add(new Num("速度", 80, 25, 400, 5, "%") { Hint = "100% 是原速。改變速度時，音高不變" }); key = Add(new Num("升降 Key", 0, -12, 12, 1, "個半音") { Hint = "合唱太高就往下調。改變音高時，速度不變" }); fmt = Add(Format());
    }
    public override string? NotReady(List<InputFile> f) => k.V == 100 && key.V == 0 ? "請調整速度或音高。" : null;
    public override void Run(Job job)
    {
        int i = 0; foreach (var f in job.Files)
        {
            var m = f.Media!; int n = i++; double s = k.V / 100, p = Math.Pow(2, key.V / 12), len = job.Limit(m.Duration / s, Sec); int r = AudioTrimTool.Rate(m); var af = $"aresample={r}" + (key.V != 0 ? $",asetrate={N(r * p)},aresample={r}" : "") + "," + Ff.Atempo(s / p);
            job.Ff(new[] { "-t", N(len * s), "-i", m.Path, "-map", "0:a:0", "-af", af }.Concat(Ff.AudioCodec(fmt.V)).Append(job.NewPath($"{f.Name}_{(k.V != 100 ? N(k.V) + "%" : "")}{(key.V != 0 ? (key.V > 0 ? "升" : "降") + Math.Abs(key.V) : "")}{Ext(fmt.V)}")), len, n, job.Files.Count, f.Name); job.Notes.Add($"「{f.Name}」{MediaInfo.Clock(m.Duration)} → {MediaInfo.Clock(m.Duration / s)}");
        }
    }
}

public class ListeningTool : AudioTool
{
    readonly Num times, inner, answer, start; readonly Choice bell, fmt, voice; readonly Check say, level; readonly Text intro, outro, name; readonly string[] _v = Platform.Voices();
    public ListeningTool()
    {
        Id = "listening"; Name = "聽力考題製作"; Icon = "headphones"; Input = In.Sound; Ordered = true; Slow = false; Desc = "自動重複、留作答時間、報題號"; Keys = "聽力 考試 測驗 英聽 題目 重複 間隔 本土語 聽寫"; Tip = "每一題放一個聲音檔，順序就是題號。"; SampleNote = "先預覽前 3 題，輸出時會做完全部。";
        times = Add(new Num("每題播放", 2, 1, 5, 1, "次")); inner = Add(new Num("重複之間隔", 3, 0, 60, 1, "秒")); answer = Add(new Num("每題作答時間", 10, 0, 300, 1, "秒")); bell = Add(new Choice("每題開始前", "叮咚聲", "單聲「叮」", "沒有")); say = Add(new Check("念出題號（第一題…）", _v.Length > 0) { When = () => _v.Length > 0 }); voice = Add(new Choice("念題號的聲音", _v) { When = () => _v.Length > 0, Segments = false });
        intro = Add(new Text("開場說明（用電腦語音念）", "", 2) { Placeholder = "例如：英語聽力測驗，現在開始。每題播放兩次。", When = () => _v.Length > 0 }); outro = Add(new Text("結束時念", "聽力測驗結束。") { When = () => _v.Length > 0 }); start = Add(new Num("開頭先空", 2, 0, 60, 1, "秒")); level = Add(new Check("把每題音量調成差不多", true)); fmt = Add(Format()); name = Add(new Text("檔名", "聽力測驗"));
    }
    public override void Run(Job job)
    {
        var tmp = Directory.CreateTempSubdirectory("ToolBox_").FullName; var list = job.Files; if (job.Preview && list.Count > 3) { list = list.Take(3).ToList(); job.Sampled = true; }
        try
        {
            int k = 0; string T(string e = ".wav") => Path.Combine(tmp, k++ + e); var clips = new List<Clip>(); void Gap(double s) { if (s < 0.02) return; var p = T(); WavFile.Write(p, new float[(int)(s * 24000)], 24000); clips.Add(new(Ff.Probe(p), 0, s)); } Clip Of(string p) { var m = Ff.Probe(p); return new(m, 0, m.Duration); }
            Clip? Say(string s) { if (_v.Length == 0 || s.Trim() == "") return null; var raw = T(); File.WriteAllBytes(raw, Platform.Speak(s, voice.V, 0.95, 1)); var o = T(); Ff.Run(new[] { "-i", raw, "-af", Loud.Gain(Ff.Probe(raw), -16, job.Ct), "-ar", "48000", o }, job.Ct); return Of(o); }
            Clip? ding = null; if (bell.V != "沒有") { var p = T(); WavFile.Write(p, bell.V == "叮咚聲" ? WavFile.Chime(24000, 659.3, 523.3) : WavFile.Chime(24000, 880), 24000); ding = Of(p); }
            var tl = new StringBuilder(); double Now() => clips.Sum(c => c.Len); Gap(start.V); if (Say(intro.V) is { } it) { clips.Add(it); Gap(2); } int q = 0;
            foreach (var f in list)
            {
                job.Step(q * 0.6, list.Count, f.Name); q++; tl.Append($"{MediaInfo.Clock(Now())}　第 {q} 題　{f.Name}\n"); if (ding != null) { clips.Add(ding); Gap(0.4); } if (say.V && Say($"第{Units.CnNum(q)}題。") is { } no) { clips.Add(no); Gap(0.8); }
                Clip one; if (level.V) { var o = T(); Ff.Run(new[] { "-i", f.Path, "-map", "0:a:0", "-af", Loud.Gain(f.Media!, -16, job.Ct), "-ar", "48000", o }, job.Ct); one = Of(o); } else one = new(f.Media!, 0, f.Media!.Duration);
                for (int t = 0; t < times.I; t++) { clips.Add(one); if (t < times.I - 1) Gap(inner.V); } Gap(answer.V);
            }
            if (Say(outro.V) is { } ed) { if (ding != null) { clips.Add(ding); Gap(0.4); } clips.Add(ed); }
            var b = name.V.Trim() == "" ? "聽力測驗" : name.V; Ff.Join(clips, 0, 0, 0, "", Ff.AudioCodec(fmt.V), job.NewPath(b + Ext(fmt.V)), job.Ct, p => job.Step(0.6 + p * 0.4, 1, "製作聲音檔"), 0.005); job.WriteText(b + "_時間表.txt", $"{b}\n全長 {MediaInfo.Clock(Now())}\n\n{tl}"); job.Notes.Add($"共 {job.Files.Count} 題，{(job.Sampled ? "前 3 題" : "全長")} {MediaInfo.Clock(Now())}");
        }
        finally { Directory.Delete(tmp, true); }
    }
}

public class RecordTool : AudioTool
{
    public string? Wav; public MediaInfo? Info; readonly Choice fmt; readonly Check level, noise; readonly Text name;
    public RecordTool()
    {
        Id = "record"; Name = "錄音機"; Icon = "microphone"; Input = In.None; EditorKind = "record"; Slow = false; Desc = "用麥克風錄課文、廣播、口說範例"; Keys = "錄音 麥克風 廣播 朗讀 範讀 旁白"; fmt = Add(Format()); level = Add(new Check("自動調整音量", true)); noise = Add(new Check("去除底噪")); name = Add(new Text("檔名", "錄音"));
    }
    public override string? NotReady(List<InputFile> f) => Wav == null ? "按「開始錄音」，錄好後會在這裡預覽。" : null;
    public override void Run(Job job) { var m = Info ??= Ff.Probe(Wav!); var af = new List<string>(); if (noise.V) af.Add("highpass=f=70,afftdn=nr=14:nf=-42:tn=1"); if (level.V) af.Add(Loud.Gain(m, -16, job.Ct)); if (af.Count == 0) af.Add("anull"); job.Ff(new[] { "-i", Wav!, "-af", string.Join(",", af), "-ar", "44100" }.Concat(Ff.AudioCodec(fmt.V)).Append(job.NewPath((name.V.Trim() == "" ? "錄音" : name.V) + Ext(fmt.V))), m.Duration); }
}

public class SpeakTool : AudioTool
{
    readonly Text text, name; readonly Choice voice, mode, fmt; readonly Num rate, pitch, times, gap; readonly string[] _v = Platform.Voices();
    public SpeakTool()
    {
        Id = "speak"; Name = "文字轉語音"; Icon = "account-voice"; Input = In.TextFile; MinFiles = 0; MaxFiles = 1; Slow = false; Desc = "打字就能做廣播、聽寫音檔"; Keys = "朗讀 語音 廣播 聽寫 念 tts 生字 單字 英文"; Tip = "使用電腦內建的語音，不需要網路。"; SampleNote = "先預覽前面幾句，輸出時會念完全部。";
        text = Add(new Text("要念的文字", "各位同學早安，請到操場集合。", 7) { NoSave = true }); mode = Add(new Choice("方式", "整篇念完", "聽寫（每行一題）")); times = Add(new Num("每題念", 2, 1, 5, 1, "次") { When = Dict }); gap = Add(new Num("每題之間停", 5, 0, 60, 1, "秒") { When = Dict }); voice = Add(new Choice("聲音", _v) { Segments = false }); rate = Add(new Num("速度", 100, 50, 200, 5, "%")); pitch = Add(new Num("音高", 100, 50, 150, 5, "%")); fmt = Add(Format()); name = Add(new Text("檔名", "語音"));
    }
    bool Dict() => mode.V[0] == '聽'; public override void FilesChanged(List<InputFile> f) { if (f.Count > 0) text.V = ReadText(f[0].Path); }
    static string ReadText(string p) { var b = File.ReadAllBytes(p); try { return new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); } catch { Fonts.Init(); return Encoding.GetEncoding(950).GetString(b); } }
    public override string? NotReady(List<InputFile> f) => _v.Length == 0 ? Platform.NoVoice : text.V.Trim() == "" ? "請輸入要念的文字。" : null;
    public override void Run(Job job)
    {
        var tmp = Directory.CreateTempSubdirectory("ToolBox_").FullName; var parts = Dict() ? text.Rows.ToList() : Split(text.V); if (job.Preview && parts.Count > 12) { parts = parts.Take(12).ToList(); job.Sampled = true; }
        try
        {
            var clips = new List<Clip>(); MediaInfo Sil(double s) { var p = Path.Combine(tmp, "s" + clips.Count + ".wav"); WavFile.Write(p, new float[(int)(s * 22050)], 22050); return Ff.Probe(p); } int i = 0;
            foreach (var s in parts) { job.Step(i * 0.8, parts.Count, "產生語音"); var p = Path.Combine(tmp, i++ + ".wav"); File.WriteAllBytes(p, Platform.Speak(s, voice.V, rate.V / 100, pitch.V / 100)); var m = Ff.Probe(p); for (int t = 0; t < (Dict() ? times.I : 1); t++) { clips.Add(new(m, 0, m.Duration)); double g = Dict() ? t < times.I - 1 ? Math.Min(2, gap.V) : gap.V : 0.15; if (g > 0.02) { var q = Sil(g); clips.Add(new(q, 0, g)); } } }
            Ff.Join(clips, 0, 0, 0, "", Ff.AudioCodec(fmt.V), job.NewPath((name.V.Trim() == "" ? "語音" : name.V) + Ext(fmt.V)), job.Ct, p => job.Step(0.8 + p * 0.2, 1, "製作聲音檔"), 0.004, channels: 2, rate: 44100);
        }
        finally { Directory.Delete(tmp, true); }
    }
    /// <summary>太長的文章分段念，語音元件才不會失敗。</summary>
    static List<string> Split(string t) { var o = new List<string>(); foreach (var line in t.Replace("\r", "").Split('\n').Where(l => l.Trim() != "")) { var cur = new StringBuilder(); foreach (var s in Regex.Split(line, @"(?<=[。！？!?；;])")) { if (cur.Length + s.Length > 400 && cur.Length > 0) { o.Add(cur.ToString()); cur.Clear(); } cur.Append(s); } if (cur.Length > 0) o.Add(cur.ToString()); } return o; }
}
