using ToolBox.Core;
using ToolBox.Tools;
namespace ToolBox;
/// <summary>命令列自我測試：--selftest 素材資料夾 輸出資料夾。每個工具都實際執行一次。</summary>
static partial class SelfTest
{
    static string _in = "", _out = ""; static string[]? _only; static int _bad; static List<InputFile> _fs = new();
    static void T(string name, string id, string files, Action<Tool>? set = null, string? expectError = null, string? pw = null, bool preview = false)
    {
        if (_only != null && !_only.Contains(name.TrimStart((char)0x9810)) && !_only.Contains(id)) return; var dir = Path.Combine(_out, name); if (Directory.Exists(dir)) Directory.Delete(dir, true);
        try
        {
            var t = Registry.New(id); var fs = files == "" ? new List<InputFile>() : files.Split('|').Select(f => InputFile.For(t, Path.Combine(_in, f), pw)).ToList();
            _fs = fs; t.FilesChanged(fs); set?.Invoke(t); var nr = t.NotReady(fs); if (nr != null) throw new UserError("NotReady：" + nr);
            var sw = System.Diagnostics.Stopwatch.StartNew(); var j = t.Execute(fs, dir, preview, default); var info = new List<string>();
            foreach (var o in j.Outputs) if (o.EndsWith(".pdf") && id != "encrypt") { using var v = new PdfView(File.ReadAllBytes(o)); info.Add(v.PageCount + "p"); } else info.Add(Path.GetExtension(o) + new FileInfo(o).Length / 1024 + "K");
            if (expectError == null && WorkFile.Supports(t)) foreach (var embed in new[] { false, true }) Round(t, fs, dir, preview, embed, pw, j);
            var ok = expectError == null; if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name} {sw.ElapsedMilliseconds}ms [{string.Join(",", info.Take(8))}] {new DirectoryInfo(dir).GetFiles().Sum(f => f.Length) / 1024}K {string.Join(" / ", j.Notes).Replace("\n", " ")}");
        }
        catch (Exception e) { bool ok = expectError != null && e is UserError && e.Message.Contains(expectError); if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name} → {(e is UserError ? e.Message : e.ToString())}"); }
    }
    static void Rounds() => Console.WriteLine($"工作檔讀回相同：{_round.Count} 個工具（{string.Join(" ", _round)}）");
    /// <summary>讀回後還能繼續修改、檔案不見、檔案壞掉等情況。</summary>
    static void Works()
    {
        if (_only != null && !_only.Contains("工作檔")) return; void Ck(string n, Func<bool> f) { bool ok; string m = ""; try { ok = f(); } catch (Exception e) { ok = false; m = e.ToString(); } if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} 工作檔・{n} {m}"); } bool Err(Action a, string has) { try { a(); return false; } catch (UserError e) { return e.Message.Contains(has); } }
        var dir = Path.Combine(_out, "工作檔測試"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); string g = Path.Combine(dir, "a.gbox"); (Tool T, List<InputFile> F, List<string> N) Open(string p, string? extra = null, string? pw = null) { var w = WorkFile.Read(p); w.Locate(p, extra); var n = new List<string>(); var (t, f) = w.Build(n, (_, _) => Task.FromResult(pw)).GetAwaiter().GetResult(); return (t, f, n); }
        Ck("考試時鐘", () => { var t = Registry.New("clock"); C(t, t.Opts.OfType<Choice>().First().Label, t.Opts.OfType<Choice>().First().Items[^1]); foreach (var o in t.Opts.OfType<Text>()) o.V = "國文 08:20-09:05\n數學 09:15-10:00"; foreach (var o in t.Opts.OfType<Num>()) o.V = o.Min + o.Step; var w = WorkFile.From(t, new()); w.Write(g, false); return WorkFile.From(Open(g).T, new()).Print() == w.Print(); });
        Ck("yt-dlp 參數", () => { var t = (DownloadTool)Registry.New("download"); var u = Ytdl.Urls("看這個 https://a.test/v?x=1，還有\nhttps://b.test/2 https://b.test/2"); var a = Ytdl.Args("--exec=x", t.Options); t.what.V = "聲音（MP3）"; var b = Ytdl.Args(u[0], t.Options); return u.Count == 2 && u[0] == "https://a.test/v?x=1" && a[^2] == "--" && a[^1] == "--exec=x" && b.Contains("-x") && !b.Contains("--merge-output-format"); });
        Ck("壞掉的檔案", () => { File.WriteAllText(g, "abc"); return Err(() => WorkFile.Read(g), "損壞"); }); Ck("沒有檔案", () => Err(() => WorkFile.Read(g + "x"), "找不到")); Ck("較新版本", () => { var w = WorkFile.From(Registry.New("clock"), new()); w.Format = 99; w.Write(g, false); return Err(() => WorkFile.Read(g), "較新"); });
        Ck("存檔失敗不弄壞舊檔", () => { WorkFile.From(Registry.New("clock"), new()).Write(g, false); var a = File.ReadAllBytes(g); var t = Registry.New("photobook"); var p = Path.Combine(dir, "x.jpg"); File.Copy(Directory.GetFiles(_in, "*.jpg")[0], p); var w = WorkFile.From(t, new() { InputFile.For(t, p) }); File.Delete(p); return Err(() => w.Write(g, true), "找不到") && File.ReadAllBytes(g).SequenceEqual(a) && !File.Exists(g + ".tmp"); });
        Ck("資料夾搬家", () => { var a = Path.Combine(dir, "舊"); Directory.CreateDirectory(Path.Combine(a, "照片")); int k = 0; foreach (var f in Directory.GetFiles(_in, "*.jpg").Concat(Directory.GetFiles(_in, "*.png")).Take(2)) File.Copy(f, Path.Combine(a, "照片", $"活動{++k}{Path.GetExtension(f)}")); var t = Registry.New("photobook"); var w = WorkFile.From(t, Directory.GetFiles(Path.Combine(a, "照片")).OrderBy(x => x).Select(f => InputFile.For(t, f)).ToList()); w.Write(Path.Combine(a, "冊.gbox"), false); var b = Path.Combine(dir, "新"); Directory.Move(a, b); if (Open(Path.Combine(b, "冊.gbox")).F.Count != 2) return false; Directory.Move(Path.Combine(b, "照片"), Path.Combine(dir, "別處")); var r = WorkFile.Read(Path.Combine(b, "冊.gbox")); if (r.Locate(Path.Combine(b, "冊.gbox")).Count != 2) return false; File.Delete(Directory.GetFiles(Path.Combine(dir, "別處"))[0]); var o = Open(Path.Combine(b, "冊.gbox"), Path.Combine(dir, "別處")); return o.F.Count == 1 && o.N.Count == 1; });
        if (File.Exists(P("考卷.pdf")))
        {
            Ck("有密碼的 PDF", () => { var t = Registry.New("sign"); var w = WorkFile.From(t, new() { InputFile.For(t, P("加密.pdf"), "1234") }); foreach (var f in w.Files) f.Time = 0; w.Write(g, true); if (w.Print().Contains("1234")) return false; return Open(g, null, "1234").F.Count == 1 && Err(() => Open(g), "需要密碼"); });
            Ck("簽名圖片和筆跡", () => { var t = (AnnotTool)Registry.New("sign"); t.Items.Add(new Annot { Kind = AK.Image, Image = new byte[] { 1, 2, 3 }, W = 10, H = 10 }); t.Items.Add(new Annot { Kind = AK.Pen, Points = { (1.5, 2), (3, 4.25) } }); WorkFile.From(t, new() { InputFile.For(t, P("考卷.pdf")) }).Write(g, false); var n = (AnnotTool)Open(g).T; return n.Items.Count == 2 && n.Items[0].Image!.Length == 3 && n.Items[1].Points[1] == (3, 4.25); });
            Ck("少一份 PDF 的頁面", () => { var p = Path.Combine(dir, "b.pdf"); File.Copy(P("旋轉.pdf"), p); var t = (OrganizeTool)Registry.New("organize"); var f = new List<InputFile> { InputFile.For(t, P("考卷.pdf")), InputFile.For(t, p) }; t.FilesChanged(f); int n = f[0].Pages; t.Pages.Reverse(); WorkFile.From(t, f).Write(g, false); File.Delete(p); var o = Open(g); var x = (OrganizeTool)o.T; return x.Pages.Count == n && x.Pages[0].Page == n - 1 && o.N.Count == 1; });
        }
        if (File.Exists(P("橫片.mp4")))
        {
            void Same(string id, string file, Action<Tool, List<InputFile>> set, Func<Tool, bool> check, bool run = true) => Ck(Registry.New(id).Name, () => { var t = Registry.New(id); var f = file == "" ? new List<InputFile>() : new() { InputFile.For(t, P(file)) }; t.FilesChanged(f); set(t, f); var w = WorkFile.From(t, f); w.Write(g, true); var o = Open(g); if (WorkFile.From(o.T, o.F).Print() != w.Print() || !check(o.T)) return false; if (run) o.T.Execute(o.F, Path.Combine(dir, id), true, default); return true; });
            var raw = new List<SubLine> { new(0.5, 6, "這是第一句比較長的字幕，會被切成好幾段來顯示在畫面上"), new(7, 9, "第二句") };
            Same("autosub", "橫片.mp4", (t, _) => { var l = (ILines)t; l.SetLines(raw, true); var c = l.Lines.Select(x => new SubLine(x.Start, x.End, x.Text)).ToList(); c[0].Text = "改過"; l.SetLines(c, false); }, t => { bool a = ((ILines)t).Lines[0].Text == "改過"; N(t, "每句最多", 30); return a && ((ILines)t).Lines[0].Text != "改過"; });
            Same("transcribe", "演講.m4a", (t, _) => ((ILines)t).SetLines(raw, false), t => ((ILines)t).Lines.Count == 2); Same("subtitle", "橫片.mp4", (t, _) => { F(t, "字幕檔", "字幕.srt"); N(t, "字幕提早", 1.5); ((ILines)t).Lines[0].Text = "改過"; }, t => { var l = ((ILines)t).Lines; double a = l[0].Start; N(t, "字幕提早", 2); return l[0].Text == "改過" && Math.Abs(l[0].Start - a - 0.5) < 1e-6; });
            Same("record", "", (t, _) => { var p = Path.Combine(dir, "錄音.wav"); File.Copy(P("題1.wav"), p); ((RecordTool)t).Wav = p; }, t => { File.Delete(Path.Combine(dir, "錄音.wav")); return File.Exists(((RecordTool)t).Wav); });
            // 已經解開到暫存區的檔案，再存一次仍然會存進去
            Ck("再存一次", () => { var p = Path.Combine(dir, "配.mp3"); File.Copy(P("配樂.mp3"), p); var t = Registry.New("vmusic"); var f = new List<InputFile> { InputFile.For(t, P("橫片.mp4")) }; G<FileOpt>(t, "配樂").V = p; WorkFile.From(t, f).Write(g, true); File.Delete(p); var o = Open(g); if (o.N.Count > 0) return false; var w = WorkFile.From(o.T, o.F); w.Write(g, false); o = Open(g); return o.N.Count == 0 && WorkFile.From(o.T, o.F).Print() == w.Print() && WorkFile.FromWork(G<FileOpt>(o.T, "配樂").V!); });
        }
    }
    static readonly HashSet<string> _round = new();
    /// <summary>存成工作檔再讀回來，內容和輸出都要一樣。embed 時當作原檔已經不在。</summary>
    static void Round(Tool t, List<InputFile> fs, string dir, bool preview, bool embed, string? pw, Job a)
    {
        var p = Path.Combine(_out, "工作檔.gbox"); var w = WorkFile.From(t, fs); if (embed) foreach (var f in w.Files) f.Time = 0; var was = w.Print(); w.Write(p, embed); var r = WorkFile.Read(p); var miss = r.Locate(p); if (miss.Count > 0) throw new Exception("工作檔找不到檔案：" + miss[0].Path); var notes = new List<string>(); var (n, files) = r.Build(notes, (_, _) => Task.FromResult(pw)).GetAwaiter().GetResult(); if (notes.Count > 0) throw new Exception("工作檔：" + string.Join("／", notes));
        if (embed && r.Inputs > 0 && !WorkFile.FromWork(files[0].Path)) throw new Exception("工作檔沒有用裡面的檔案"); var x = WorkFile.From(n, files); foreach (var f in x.Files) if (embed) f.Time = 0; var now = x.Print(); if (now != was) { File.WriteAllText(p + ".1", was); File.WriteAllText(p + ".2", now); throw new Exception("工作檔讀回後內容不同"); }
        var d = dir + "_工作檔"; if (Directory.Exists(d)) Directory.Delete(d, true); var b = n.Execute(files, d, preview, default); if (a.Outputs.Count != b.Outputs.Count) throw new Exception($"工作檔輸出 {b.Outputs.Count} 個，原本 {a.Outputs.Count} 個"); for (int i = 0; i < a.Outputs.Count; i++) { long s1 = new FileInfo(a.Outputs[i]).Length, s2 = new FileInfo(b.Outputs[i]).Length; if (Path.GetFileName(a.Outputs[i]) != Path.GetFileName(b.Outputs[i]) || Math.Abs(s1 - s2) > 64 + s1 * 0.01) throw new Exception($"工作檔輸出不同：{Path.GetFileName(a.Outputs[i])} {s1} / {Path.GetFileName(b.Outputs[i])} {s2}"); } Directory.Delete(d, true); _round.Add(t.Id);
    }
    static O G<O>(Tool t, string label) where O : Opt => t.Opts.OfType<O>().First(o => o.Label.StartsWith(label));
    static void C(Tool t, string l, string v) { var c = G<Choice>(t, l); if (!c.Items.Contains(v)) throw new Exception($"沒有選項 {v}"); c.V = v; }
    static void B(Tool t, string l, bool v = true) => G<Check>(t, l).V = v;
    static void X(Tool t, string l, string v) => G<Text>(t, l).V = v;
    static void N(Tool t, string l, double v) => G<Num>(t, l).V = v;

    /// <summary>素材裡沒有大檔案時，用雜訊照片做一份 20 MB 以上的 PDF。</summary>
    static void BigFile(string path)
    {
        if (File.Exists(path)) return; using var d = Pdf.New(); var r = new Random(1);
        for (int i = 0; i < 4; i++)
        {
            using var b = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(2400, 3200, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Opaque)); var px = new SkiaSharp.SKColor[2400 * 3200]; for (int k = 0; k < px.Length; k++) { byte v = (byte)r.Next(80, 200); px[k] = new SkiaSharp.SKColor(v, (byte)(v / 2 + i * 20), (byte)(255 - v)); }
            b.Pixels = px; var p = Pdf.AddPage(d, 595, 793); using var g = PdfSharp.Drawing.XGraphics.FromPdfPage(p); using var im = Pdf.Image(Img.Encode(b, ".jpg", 95)); g.DrawImage(im, 0, 0, 595, 793);
        }
        File.WriteAllBytes(path, Pdf.Bytes(d));
    }

    public static int Run(string[] a)
    {
        _in = a[0]; _out = a[1]; if (a.Length > 2) _only = a[2].Split(','); Fonts.Init(); Console.WriteLine("字型：" + string.Join("、", Fonts.Names)); if (File.Exists(Path.Combine(_in, "橫片.mp4"))) return Media(); BigFile(Path.Combine(_in, "大檔.pdf"));
        T("期末評語", "comment", "", t =>
        {
            var c = (CommentTool)t; c.format.V = "Excel＋PDF"; var a = c.New("王小明"); a.Traits = "樂於助人、上課認真聽講"; var b = c.New("陳美麗"); b.Traits = "王小明的好搭檔"; b.Style = "詩意文藝";
            var p = c.Prompt(); if (p.Contains("王小明") || p.Contains("陳美麗") || !p.Contains("【1】學生01") || !p.Contains("詩意文藝")) throw new Exception("提示詞不對");
            if (c.Apply("**【1】** 學生01：你很熱心。\n\n【2】學生01的好搭檔，像春天。\n---") != 2 || a.Result != "你很熱心。" || b.Result != "王小明的好搭檔，像春天。") throw new Exception("回覆對不上：" + a.Result + "／" + b.Result);
            if (c.Apply("王小明：熱心又認真。\n陳美麗：溫柔細心。") != 2 || b.Result != "溫柔細心。") throw new Exception("姓名格式對不上");
            foreach (var end in new[] { "\n\n---\n希望這些評語對您有幫助！", "\n\n以上評語供您參考。" }) if (c.Apply("【1】你很棒。\n\n【2】你很細心。" + end) != 2 || b.Result != "你很細心。") throw new Exception("結語沒有去掉：" + b.Result);
            if (c.Apply("【2】（一）甲\n---\n（二）乙") != 1 || !b.Result.Contains("乙")) throw new Exception("第二種寫法不見了");
            if (CommentTool.Names("座號\t姓名\n1\t林一\n2\t黃二\n3. 張三").Count != 3) throw new Exception("名單");
            for (int i = 0; i < 30; i++) c.New("學生" + i).Result = string.Concat(Enumerable.Repeat("上課很專心，也樂於幫助同學。", 1 + i % 6));
        });
        T("練習紙", "practice", "", t => X(t, "標題", "第三課 生字")); T("練習紙橫", "practice", "", t => { C(t, "書寫", "橫書"); C(t, "格線", "田字格"); C(t, "範字", Fonts.Hand); });
        foreach (var k in new[] { "作文稿紙", "英文四線", "方格紙", "橫線筆記", "五線譜" }) T("紙_" + k, "practice", "", t => { C(t, "紙張種類", k); if (k == "作文稿紙") C(t, "方向", "橫式"); });
        T("套印", "names", "旋轉.pdf", t => { for (int i = 0; i < 4; i++) ((NameMergeTool)t).Fields.Add(new Annot { Page = i, Kind = AK.Text, Text = "{座號}號 {姓名}堃", X = 40, Y = 40, Size = 28, Font = Fonts.Round }); });
        T("套印分檔", "names", "考卷.pdf", t => { ((NameMergeTool)t).Fields.Add(new Annot { Kind = AK.Text, Text = "{姓名}", X = 400, Y = 40, Size = 28 }); C(t, "輸出方式", "每人一個檔"); });
        T("學生版", "cover", "考卷.pdf"); T("學生版旋轉", "cover", "旋轉.pdf", t => { B(t, "自動清除紅", true); ((AnnotTool)t).Items.Add(new Annot { Page = 1, Kind = AK.White, X = 40, Y = 40, W = 200, H = 60 }); });
        T("分給每人", "classsplit", "考卷.pdf", t => { X(t, "姓名", "王小明\n李小花\n張大同\n陳"); X(t, "缺考", "2"); });
        T("併頁2A3", "nup", "考卷.pdf", t => C(t, "紙張大小", "A3")); T("併頁4旋轉", "nup", "旋轉.pdf", t => C(t, "每張", "4")); T("併頁筆記", "nup", "考卷.pdf", t => C(t, "每張", "3（右邊附筆記線）")); T("併頁重複", "nup", "表單.pdf", t => { C(t, "每張", "4"); B(t, "同一頁"); });
        T("對切", "half", "A3考卷.pdf", t => C(t, "先後", "右邊在前")); T("小冊子", "booklet", "考卷.pdf"); T("海報", "poster", "旋轉.pdf", t => t.Pick.V = "2"); T("海報直", "poster", "A3考卷.pdf", t => C(t, "放大到", "寬 3 張"));
        T("成冊", "merge", "考卷.pdf|旋轉.pdf|照片2.jpg|表單.pdf", t => { B(t, "加上封面"); X(t, "封面標題", "校務會議資料"); B(t, "加上目錄"); B(t, "每份檔案右上"); B(t, "加上連續"); B(t, "每份從單數"); });
        T("成冊A4", "merge", "A3考卷.pdf|旋轉.pdf", t => B(t, "全部統一"));
        T("簽章", "sign", "旋轉.pdf", t => { var l = ((AnnotTool)t).Items; for (int i = 0; i < 4; i++) { l.Add(new Annot { Page = i, Kind = AK.Stamp, Text = "與正本相符", X = 300, Y = 60, W = 150, H = 50 }); l.Add(new Annot { Page = i, Kind = AK.Arrow, Points = { (100, 200), (250, 260) } }); l.Add(new Annot { Page = i, Kind = AK.Text, Text = "左上角\n第二行", X = 5, Y = 5 }); l.Add(new Annot { Page = i, Kind = AK.Highlight, Color = "#FFD84D", X = 40, Y = 100, W = 200, H = 20 }); } });
        T("遮蔽", "redact", "考卷.pdf", t => { X(t, "要遮", "王小明"); B(t, "姓名只"); t.Opts.OfType<Text>().First(); }); T("遮蔽旋轉", "redact", "旋轉.pdf"); T("遮蔽掃描", "redact", "掃描.pdf", null, "掃描圖片");
        T("浮水印", "watermark", "旋轉.pdf"); T("浮水印單", "watermark", "旋轉.pdf", t => { C(t, "排列", "單一位置"); t.Opts.OfType<Pos>().First().V = 8; }); T("浮水印圖", "watermark", "考卷.pdf", t => { C(t, "種類", "圖片"); G<FileOpt>(t, "選擇").V = Path.Combine(_in, "照片2.jpg"); }); T("騎縫章", "watermark", "旋轉.pdf", t => { C(t, "種類", "騎縫章"); X(t, "文字", "快樂國小校印"); });
        T("頁碼", "pagenumber", "旋轉.pdf|考卷.pdf", t => { X(t, "頁首右", "＿年＿班 姓名：＿＿＿＿"); X(t, "頁尾右", "校-{流水號}"); X(t, "頁首左", "{檔名} {日期}"); X(t, "頁尾中間", "第 {頁} 頁，共 {總頁} 頁"); });
        T("壓縮目標", "compress", "大檔.pdf", t => N(t, "縮到", 1)); T("壓縮普通", "compress", "大檔.pdf|考卷.pdf|掃描.pdf", t => C(t, "縮小方式", "普通"));
        T("成果冊", "photobook", "照片1.jpg|照片2.jpg|照片3.jpg|照片4.jpg|照片5.jpg", t => { X(t, "標題", "校慶運動會 活動成果"); X(t, "照片說明", "開幕\n大隊接力"); X(t, "標題下方", "日期：民國115年11月1日\n地點：操場"); }); T("成果冊2", "photobook", "照片1.jpg|照片2.jpg", t => { C(t, "版面", "簡單無框"); B(t, "照片填滿"); C(t, "每頁", "2"); });
        T("表單", "form", "表單.pdf", t => { X(t, "姓名", "王小明"); B(t, "同意"); C(t, "假別", "B"); }); T("表單無", "form", "考卷.pdf", null, "沒有可以填寫");
        T("整理", "organize", "考卷.pdf|旋轉.pdf", t => { var o = (OrganizeTool)t; o.Pages.Reverse(); o.Pages[0].Rotate = 90; o.Pages.Insert(1, new PageItem()); });
        T("拆頁", "split", "考卷.pdf", t => { C(t, "拆分", "取出指定頁面"); X(t, "頁碼", "1－2、5"); }); T("拆N", "split", "考卷.pdf", t => { C(t, "拆分", "每幾頁一份"); N(t, "每份頁數", 4); }); T("拆段", "split", "考卷.pdf", t => { C(t, "拆分", "分成幾段"); X(t, "頁碼", "1-3，4-6"); }); T("拆大小", "split", "大檔.pdf", t => { C(t, "拆分", "依檔案大小"); N(t, "每份最大", 8); }); T("拆書籤", "split", "考卷.pdf", t => C(t, "拆分", "依書籤")); T("拆錯", "split", "考卷.pdf", t => X(t, "頁碼", "20-30"), "沒有符合的頁面"); T("拆錯2", "split", "考卷.pdf", t => X(t, "頁碼", "abc"), "看不懂");
        T("去白邊", "crop", "旋轉.pdf"); T("自訂裁切", "crop", "旋轉.pdf", t => ((CropTool)t).SetBox((0, 0, 0.6, 0.3))); T("統一A4", "resize", "A3考卷.pdf|旋轉.pdf"); T("交錯", "interleave", "考卷.pdf|旋轉.pdf");
        T("美化bw", "enhance", "掃描.pdf"); T("美化color", "enhance", "掃描.pdf", t => C(t, "效果", "彩色去底")); T("美化gray", "enhance", "掃描.pdf|考卷.pdf", t => C(t, "效果", "灰階去底"), null, null, true);
        T("圖轉PDF", "img2pdf", "照片1.jpg|照片2.jpg|掃描.tif|掃描.png"); T("圖轉PDF去陰影", "img2pdf", "掃描.jpg", t => { C(t, "拍照", "黑白清晰"); C(t, "紙張", "配合圖片"); });
        foreach (var k in new[] { "JPG", "PNG", "WebP", "BMP", "TIFF（多頁）" }) T("轉圖" + k, "pdf2img", "旋轉.pdf", t => C(t, "圖片格式", k)); T("長圖", "pdf2img", "考卷.pdf", t => C(t, "輸出成", "直式長圖"));
        T("取文字", "text", "考卷.pdf|旋轉.pdf"); T("取文字掃描", "text", "掃描.pdf", null, "掃描圖片"); T("表格", "table", "名冊.pdf"); T("表格csv", "table", "名冊.pdf", t => C(t, "格式", "CSV")); T("取圖", "images", "大檔.pdf|掃描.pdf");
        T("文字轉", "txt2pdf", "", t => { X(t, "貼上", "# 校外教學通知\n\n親愛的家長您好：本校訂於 **11 月 1 日** 舉辦 field trip to the museum，請準時集合。\n\n- 帶水壺\n- 帶雨具\n\n| 項目 | 金額 |\n|---|---|\n| 車資 | 200 |\n\n```\ncode  here\n```"); }); T("文字注音", "txt2pdf", "", t => { X(t, "貼上", "春眠不覺曉，處處聞啼鳥。"); C(t, "字體", Fonts.Bpmf); N(t, "字的", 30); }); T("文字big5", "txt2pdf", "big5.txt");
        T("OCR", "ocr", "掃描.pdf", t => C(t, "輸出成", "兩種都要"));
        T("加密", "encrypt", "考卷.pdf", t => { X(t, "打開檔案", "密碼abc"); X(t, "再輸入", "密碼abc"); }); T("解密", "decrypt", "加密.pdf", null, null, "1234"); T("解密錯", "decrypt", "加密.pdf", null, "不正確", "9"); T("解密無", "decrypt", "加密.pdf", null, "請輸入密碼"); T("限制檔", "resize", "限制.pdf", null, "權限密碼"); T("限制檔ok", "resize", "限制.pdf", null, null, "own");
        T("清屬性", "meta", "考卷.pdf"); T("改屬性", "meta", "考卷.pdf", t => { C(t, "要做", "修改內容"); X(t, "作者", "快樂國小"); }); T("比對", "compare", "考卷.pdf|旋轉.pdf"); T("比對同", "compare", "考卷.pdf|考卷.pdf"); T("書籤", "bookmark", "考卷.pdf", t => { X(t, "書籤", "壹、緣起｜1\n　一、目的|２\n貳、實施 | 3"); B(t, "在最前面"); }); T("搜尋", "find", "旋轉.pdf", t => X(t, "要找", "春眠不覺曉\nA123456789")); T("健檢", "inspect", "考卷.pdf|旋轉.pdf|掃描.pdf");
        Works(); Rounds(); Console.WriteLine(_bad == 0 ? "全部通過" : $"失敗 {_bad} 項"); return _bad;
    }
}
