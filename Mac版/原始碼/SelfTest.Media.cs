using ToolBox.Core;
using ToolBox.Tools;
namespace ToolBox;
/// <summary>影音、圖片工具的自我測試。每項都測預覽和輸出，並檢查成品的長度和大小。</summary>
static partial class SelfTest
{
    static void M(string name, string id, string files, Action<Tool>? set = null, double dur = 0, int w = 0, int h = 0, double tol = 0.25, string? expectError = null)
    {
        if (_only != null && !_only.Contains(name) && !_only.Contains(id)) return; if (files != "" && files.Split('|').Any(f => !File.Exists(P(f)))) { Console.WriteLine($"略過 {name}（沒有素材）"); return; } T("預" + name, id, files, set, expectError, preview: true); T(name, id, files, set, expectError); if (expectError != null) return;
        var d = Path.Combine(_out, name); if (!Directory.Exists(d)) return; var o = Directory.GetFiles(d).Where(Ff.IsMedia).OrderBy(x => x).FirstOrDefault(); if (o == null) { if (dur > 0) { _bad++; Console.WriteLine("FAIL  沒有影音輸出"); } return; }
        var m = Ff.Probe(o); bool ok = (dur == 0 || Math.Abs(m.Duration - dur) <= tol) && (w == 0 || m.W == w && m.H == h); if (!ok) _bad++; Console.WriteLine($"     {(ok ? "" : "FAIL 不符 ")}{m.Describe()} {m.Duration:F2}s {m.W}x{m.H} 聲音 {m.HasAudio}{(ok ? "" : $"，應為 {dur}s {w}x{h}")}");
    }
    static string P(string f) => Path.Combine(_in, f);
    static void F(Tool t, string l, string f) => G<FileOpt>(t, l).V = P(f);
    static void S(Tool t, params double[] v) { for (int i = 0; i < v.Length; i += 2) ((ITimeline)t).Segs.Add(new(v[i], v[i + 1])); }
    static int Media()
    {
        Devices(); if (!File.Exists(P("長片.mp4")) && File.Exists(P("手機直拍.mov"))) { var c = Ff.Probe(P("橫片.mp4")); Ff.Join(Enumerable.Repeat(new Clip(c, 0, 20), 3).ToList(), 1920, 1080, 30, "黑邊", new[] { "-c:v", "libx264", "-preset", "ultrafast", "-crf", "8", "-c:a", "aac" }, P("長片.mp4"), default); }
        string v = "橫片.mp4", all = "橫片.mp4|舊片.avi|手機直拍.mov|無聲奇數.mkv";
        foreach (var k in new Choice("", "MP4（最通用）", "MOV（Mac、iPhone）", "WMV（舊版 PowerPoint）", "AVI（舊電腦）", "MKV", "WebM（網頁）", "MPG（DVD 播放機）").Items) M("轉" + k[..3], "vconvert", all, t => { C(t, "轉成", k); B(t, "能直接", false); if (k.StartsWith("WebM")) C(t, "畫面大小", "最高 480p"); }, 5, tol: 0.3);
        M("直接換", "vconvert", v, t => C(t, "轉成", "MKV"), 20, 1280, 720); M("轉480", "vconvert", "手機直拍.mov", t => C(t, "畫面", "最高 480p"), 5, 480, 854);
        M("剪留", "vtrim", v, t => S(t, 2, 5, 10, 14.5), 7.5, 1280, 720); M("剪刪", "vtrim", v, t => { S(t, 5, 15); C(t, "框起來", "刪掉"); B(t, "每段頭尾"); }, 10); M("剪直", "vtrim", "手機直拍.mov", t => S(t, 1, 3), 2, 720, 1280); M("剪分", "vtrim", v, t => { S(t, 2, 5, 10, 12); C(t, "輸出成", "每段一個檔"); }, 3); M("剪無聲", "vtrim", "無聲奇數.mkv", t => S(t, 1, 3), 2);
        M("併", "vmerge", all, null, 35, 1280, 720, 0.4); M("併直模糊", "vmerge", "橫片.mp4|手機直拍.mov", t => { C(t, "畫面", "直式 1080×1920"); C(t, "比例", "模糊背景"); C(t, "接在", "淡出再淡入"); }, 25, 1080, 1920); M("併方裁", "vmerge", "舊片.avi|無聲奇數.mkv", t => { C(t, "畫面", "方形 1080×1080"); C(t, "比例", "裁滿"); }, 10, 1080, 1080);
        foreach (var k in Ff.AudioFormats) { M("影轉" + k, "vaudio", "橫片.mp4", t => C(t, "聲音", k), 20); M("聲轉" + k, "aconvert", "配樂.mp3|演講.m4a|jfk.wav|舊片.avi", t => C(t, "輸出格式", k)); }
        M("無聲取聲", "vaudio", "無聲奇數.mkv", expectError: "沒有聲音");
        M("壓縮", "vcompress", "長片.mp4", t => N(t, "縮到", 8), 60); M("壓縮小", "vcompress", "長片.mp4", t => N(t, "縮到", 2), 60);
        M("轉正", "vshape", v, t => C(t, "旋轉", "右轉 90°"), 20, 720, 1280); M("直式", "vshape", v, t => { C(t, "改成", "直式 9:16"); }, 20); M("裁切", "vshape", v, t => { var r = (IRegions)t; foreach (var f in _fs) r.Areas[f] = new() { new Region { X = .25, Y = .25, W = .5, H = .5 } }; B(t, "左右相反"); }, 20);
        M("配樂", "vmusic", v, t => F(t, "配樂", "配樂.mp3"), 20); M("換配樂", "vmusic", "長片.mp4", t => { C(t, "要做", "換成配樂"); F(t, "配樂", "配樂.mp3"); }, 60); M("音量", "vmusic", v, t => { C(t, "要做", "調整音量"); N(t, "原本", 200); }, 20); M("靜音", "vmusic", v, t => C(t, "要做", "變成靜音"), 20); M("無聲配", "vmusic", "無聲奇數.mkv", t => F(t, "配樂", "配樂.mp3"), 4);
        M("影浮", "vmark", v, t => { F(t, "校徽", "校徽.png"); C(t, "文字出現", "只在開頭"); }, 20); M("影浮直", "vmark", "手機直拍.mov", null, 5, 720, 1280); M("變速", "vspeed", v, null, 10); M("變速慢", "vspeed", "舊片.avi", t => N(t, "速度", 0.5), 12); M("變速16", "vspeed", "長片.mp4", t => N(t, "速度", 16), 3.75);
        M("動圖", "vgif", v, t => S(t, 2, 6)); M("畫面", "vgif", v, t => { C(t, "要做", "指定時間的畫面"); S(t, 2, 2, 19.99, 19.99); }); M("每隔", "vgif", v, t => { C(t, "要做", "每隔幾秒一張"); N(t, "每隔", 5); });
        M("字幕", "subtitle", v, t => { F(t, "字幕檔", "字幕.srt"); ((ILines)t).SetLines(Srt.Read(P("字幕.srt")), true); }, 20); M("字幕big5", "subtitle", "手機直拍.mov", t => { F(t, "字幕檔", "字幕big5.srt"); ((ILines)t).SetLines(Srt.Read(P("字幕big5.srt")), true); C(t, "文字底色", "半透明底"); C(t, "位置", "上方"); }, 5, 720, 1280);
        M("聲剪", "atrim", "配樂.mp3", t => S(t, 1, 4, 10, 15), 8); M("聲剪刪", "atrim", "配樂.mp3", t => { S(t, 1, 4); C(t, "框起來", "刪掉"); }, 27); M("聲剪分", "atrim", "演講.m4a", t => { S(t, 1, 4, 5, 6); C(t, "輸出成", "每段一個檔"); }, 3); M("聲併", "amerge", "題1.wav|題2.wav|演講.m4a", t => N(t, "中間", 1), 19); M("音量一致", "alevel", "題1.wav|題3.wav", t => { N(t, "開頭", 1); N(t, "結尾", 1); }, 3); M("去空白", "aclean", "有空白.wav", null, 17.5, tol: 3); M("去噪強", "aclean", "演講.m4a", t => { C(t, "去除", "加強"); B(t, "剪掉長", false); }, 11);
        M("聲變速", "aspeed", "演講.m4a", t => N(t, "速度", 50), 22); M("升key", "aspeed", "配樂.mp3", t => { N(t, "速度", 100); N(t, "升降", 3); }, 30); M("聽力", "listening", "題1.wav|題2.wav|題3.wav"); M("朗讀", "speak", ""); M("聽寫", "speak", "", t => { C(t, "方式", "聽寫（每行一題）"); X(t, "要念", "學校\n老師\napple"); });
        T("逐字稿", "transcribe", "演講.m4a", Listen); M("自動字幕", "autosub", "演講.mp4", t => { Listen(t); C(t, "輸出成", "兩種都要"); }, 11);
        string pics = "地點照片.jpg|astronaut.png|地點.webp|校徽.png"; foreach (var k in new[] { "JPG", "PNG", "WebP", "BMP", "TIFF", "和原本一樣" }) M("圖轉" + k, "iconvert", pics, t => { C(t, "轉成", k); C(t, "尺寸", "最長邊"); N(t, "最長邊", 300); }); M("圖限", "iconvert", pics, t => { B(t, "每張不"); N(t, "每張最多", 40); C(t, "檔名", "重新編號"); });
        M("圖浮", "imark", pics, t => F(t, "校徽", "校徽.png")); M("圖鋪", "imark", "地點照片.jpg", t => B(t, "斜排")); foreach (var k in new[] { "馬賽克", "模糊", "塗黑", "笑臉" }) M("遮" + k, "ihide", "地點照片.jpg|coffee.png", t => { C(t, "遮住", k); var r = (IRegions)t; foreach (var f in _fs) { using var b = Img.Load(f.Path)[0]; r.Areas[f] = Vision.Faces(b).Select(x => new Region { X = x.Left / b.Width, Y = x.Top / b.Height, W = x.Width / b.Width, H = x.Height / b.Height }).ToList(); Console.WriteLine($"     找到 {r.Areas[f].Count} 張臉"); } });
        M("清照片", "iclean", "地點照片.jpg|地點.png|地點.webp"); foreach (var f in Directory.Exists(Path.Combine(_out, "清照片")) ? Directory.GetFiles(Path.Combine(_out, "清照片")) : Array.Empty<string>()) { var e = Exif.Read(File.ReadAllBytes(f)); Console.WriteLine($"     {Path.GetFileName(f)} 地點 {e.Gps} 相機 {e.Camera} 方向 {e.Orientation}"); if (e.Gps || e.Camera != null) _bad++; }
        M("拼貼", "collage", "地點照片.jpg|astronaut.png|coffee.png|coffee.png|chelsea.png", t => { X(t, "標題", "校外教學"); B(t, "每張加上"); }); M("長圖", "collage", "astronaut.png|coffee.png|coffee.png", t => C(t, "排法", "直式長圖")); foreach (var k in new[] { "背景變透明", "換底色", "證件照" }) M("去背" + k[..2], "cutout", "astronaut.png|coffee.png", t => C(t, "要做", k)); M("去背圖", "cutout", "地點照片.jpg", t => { C(t, "要做", "換背景圖"); F(t, "背景圖", "coffee.png"); }); M("證件排", "cutout", "astronaut.png", t => { C(t, "要做", "證件照"); C(t, "輸出成", "4×6 相紙排滿"); });
        M("QR", "qr", "", t => X(t, "網址", "學校, https://a.edu.tw\n表單, https://forms.gle/abc")); M("QR頁", "qr", "", t => { X(t, "網址", string.Join("\n", Enumerable.Range(1, 15).Select(i => $"第{i}組, https://a.edu.tw/{i}"))); C(t, "輸出成", "A4 排列（PDF）"); }); M("QR WiFi", "qr", "", t => { C(t, "內容", "WiFi 連線"); X(t, "WiFi 名稱", "School;1"); X(t, "WiFi 密碼", "a,b:c12345"); F(t, "中間", "校徽.png"); B(t, "圓點"); });
        void Rl(string n, string f, double dur, int w, int h, Action<ReelTool> set, double tol = 0.12) => M(n, "reel", f, t => { var r = (ReelTool)t; r.FilesChanged(_fs); set(r); var m = r.Make(_fs); if (m.Note != null) Console.WriteLine("     " + m.Note.Replace("\n", " ")); if (dur > 0 && _fs != null) { } }, dur, w, h, tol);
        string ph = "地點照片.jpg|astronaut.png|coffee.png|chelsea.png";
        Rl("成果照片", ph, 4 * 4 - 3 * 0.8, 1920, 1080, _ => { }); Rl("成果音樂優先", ph + "|橫片.mp4", 30, 1280, 720, r => { F(r, "音樂（", "配樂.mp3"); C(r, "以什麼", "音樂長度優先"); C(r, "清晰度", "720p"); X(r, "片頭標題", "校慶運動會\n活動成果"); X(r, "標題下方", "快樂國小\n115 年 11 月 1 日"); X(r, "片尾文字", "感謝大家\n學務處製作"); F(r, "校徽", "校徽.png"); C(r, "角落一直", "校徽"); r.Of(_fs[0]).Caption = "開幕典禮"; r.Of(_fs[4]).A = 2; r.Of(_fs[4]).B = 8; });
        Rl("成果影像優先", ph + "|手機直拍.mov", 0, 720, 1280, r => { F(r, "音樂（", "配樂.mp3"); C(r, "清晰度", "720p"); C(r, "畫面形狀", "直式 9:16"); C(r, "換場效果", "隨機搭配"); C(r, "片頭片尾的", "用照片當背景"); X(r, "片頭標題", "校外教學"); r.Of(_fs[1]).Secs = 7; r.Of(_fs[1]).Turn = 90; r.Of(_fs[2]).Area = new Region { X = .2, Y = .2, W = .5, H = .5 }; }); Rl("成果指定長度", "astronaut.png|無聲奇數.mkv|coffee.png", 60, 720, 720, r => { C(r, "以什麼", "指定總長度"); N(r, "總長度", 60); C(r, "清晰度", "720p"); C(r, "畫面形狀", "方形 1:1"); C(r, "比例不同", "單色底"); C(r, "換場效果", "直接切換"); }); Rl("成果太多", ph + "|長片.mp4", 0, 1280, 720, r => { F(r, "音樂（", "題1.wav"); F(r, "接著播第 2", "題2.wav"); C(r, "以什麼", "音樂長度優先"); C(r, "清晰度", "720p"); C(r, "比例不同", "裁滿"); });
        void Ls(string n, string f, double dur, int w, int h, Action<LessonTool> set) => M(n, "lesson", f, t => { var l = (LessonTool)t; l.FilesChanged(_fs); set(l); }, dur, w, h, 0.15);
        void Snd(LessonTool l, int i, string f) { l.Of(_fs[i]).Audio = P(f); }
        double D(string f) => File.Exists(P(f)) ? Ff.Probe(P(f)).Duration : 0; string sheets = "地點照片.jpg|astronaut.png|coffee.png";
        Ls("講義影片", sheets, D("題1.wav") + D("題2.wav") + 3 + 1.5, 1920, 1080, l => { Snd(l, 0, "題1.wav"); Snd(l, 1, "題2.wav"); C(l, "聲音延遲", "0.5 秒"); C(l, "轉場效果", "百葉擦除"); });
        Ls("講義背景", sheets, 41, 1920, 1080, l => { C(l, "合併模式", "背景音樂"); l.Songs.Add(new LessonSong { Path = P("配樂.mp3") }); l.Songs.Add(new LessonSong { Path = P("jfk.wav"), Repeat = 1 }); C(l, "轉場效果", "向左滑動"); });
        void Tp(string n, string f, double dur, Action<TapSubTool> set) => M(n, "tapsub", f, t => { var x = (TapSubTool)t; set(x); }, dur);
        void Lines(TapSubTool x) { x.SetLines(new[] { new SubLine(1, 3, "第一句有 \"引號\""), new SubLine(3, 5.5, "第二句\n兩行"), new SubLine(0, 0, "還沒打點") }, false); }
        Tp("打點字幕", "橫片.mp4", 0, Lines); Tp("打點燒錄", "橫片.mp4", 20, x => { Lines(x); B(x, "同時輸出有"); }); Tp("打點聲音", "配樂.mp3", 0, Lines);
        void Cl(string n, Action<CalendarTool> set) => T(n, "calendar", "", t => set((CalendarTool)t));
        Cl("行事曆", c => { c.title.V = "115 學年度第 2 學期行事曆"; c.start.V = new DateTime(2027, 2, 11); c.Cycle(new DateTime(2027, 2, 10)); c.Cycle(new DateTime(2027, 2, 10)); B(c, "同時輸出 PDF"); B(c, "同時輸出網頁版"); });
        Cl("行事曆橫", c => { c.start.V = new DateTime(2026, 8, 31); c.weekStart.V = "週一"; c.dateStyle.V = "月/日"; c.paper.V = "A4 橫式"; c.weeks.V = 45; c.rows.V = "緊湊"; c.fields.V = "學校行事 50%\n教務 & <處>\n備註"; });
        if (_only != null && _only.Contains("行事曆匯入"))
        {
            var a = (CalendarTool)Registry.New("calendar"); a.title.V = "測試 \"引號\""; a.start.V = new DateTime(2027, 2, 11); a.weeks.V = 6; a.weekStart.V = "週一"; a.dateStyle.V = "月/日"; a.fields.V = "行事 60%\n備註 40%"; a.SetColor(new DateTime(2027, 2, 9), CalendarTool.Yellow); a.SetColor(new DateTime(2027, 2, 13), CalendarTool.White);
            var b = (CalendarTool)Registry.New("calendar"); b.FromJson(a.ToJson()); bool ok = a.ToJson() == b.ToJson() && b.Marks.Count == 2; if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} 行事曆匯入");
        }
        if (_only != null && _only.Contains("講義匯入"))
        {
            var zip = Path.Combine(_out, "講義.zip"); Directory.CreateDirectory(_out); File.Delete(zip); using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create)) foreach (var f in new[] { "講義.pdf", "題1.wav", "coffee.png", "題2.wav" }) System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, P(f), "夾/" + f);
            var err = new List<string>(); var (pages, sounds) = LessonTool.Expand(new() { zip }, UI.Temp.New, err, _ => null); var t = (LessonTool)Registry.New("lesson"); var fs = pages.Select(p => InputFile.For(t, p)).ToList(); t.FilesChanged(fs); for (int i = 0; i < sounds.Count; i++) t.Of(fs[i]).Audio = sounds[i]; t.Of(fs[^1]).Script = "旁白";
            var g = Path.Combine(_out, "講義.gbox"); var w = WorkFile.From(t, fs); w.Write(g, false); var r = WorkFile.Read(g); var miss = r.Locate(g); var notes = new List<string>(); var (t2, f2) = r.Build(notes, (_, _) => Task.FromResult<string?>(null)).GetAwaiter().GetResult(); var l2 = (LessonTool)t2;
            bool ok = err.Count == 0 && pages.Count >= 2 && sounds.Count == 2 && miss.Count == 0 && f2.Count == fs.Count && l2.Of(f2[0]).Audio != null && File.Exists(l2.Of(f2[0]).Audio) && l2.Of(f2[^1]).Script == "旁白"; if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} 講義匯入 {pages.Count} 頁 {sounds.Count} 個聲音，錯誤 {string.Join("；", err)}；{string.Join("；", notes)}");
        }
        Works(); Rounds(); Console.WriteLine(_bad == 0 ? "全部通過" : $"失敗 {_bad} 項"); return _bad;
    }
    /// <summary>喇叭、麥克風、電腦語音和中文辨識（用電腦語音念一句，再辨識回來）。只有指定「裝置」或「中文辨識」時才測。</summary>
    static void Devices()
    {
        if (_only == null) return; if (_only.Contains("裝置"))
        {
            foreach (var (a, b) in new[] { ("大家好,今天第1,234次開會.", "大家好，今天第1,234次開會。"), ("OK, let's go", "OK, let's go"), ("請問, 3.5公里?", "請問，3.5公里？") }) if (Zh.Punct(a) != b) { _bad++; Console.WriteLine("FAIL 標點 " + Zh.Punct(a)); }
            Console.WriteLine("     語音：" + string.Join("、", Platform.Voices())); Console.WriteLine("     麥克風：" + string.Join("、", Mic.Devices()));
            var pcm = new byte[AudioOut.Rate * 4 * 2]; for (int i = 0; i < pcm.Length / 4; i++) BitConverter.TryWriteBytes(pcm.AsSpan(i * 4), (short)(600 * Math.Sin(i * 0.05))); using (var o = new AudioOut(new MemoryStream(pcm))) { o.Start(); Thread.Sleep(1000); double a = o.Seconds; o.Pause(); Thread.Sleep(300); double b = o.Seconds; o.Start(); Thread.Sleep(1600); bool ok = a is > 0.6 and < 1.2 && b - a < 0.2 && o.Ended; if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} 播放 1 秒後 {a:F2}，暫停後 {b:F2}，結束 {o.Ended}，有喇叭 {o.HasDevice}"); }
            { var ask = MicAccess.Ask(true); bool ok = ask.Wait(60000); if (!ok) _bad++; Console.WriteLine($"{(ok ? "OK  " : "FAIL")} 麥克風權限回覆：{(ok ? ask.Result : "沒有回覆")}"); }
            var w = Path.Combine(_out, "麥克風.wav"); Directory.CreateDirectory(_out); try { using (var m = new Mic(-1, w)) Thread.Sleep(1500); var q = Ff.Probe(w); Console.WriteLine($"{(q.Duration > 1 ? "OK  " : "FAIL")} 錄音 {q.Duration:F2} 秒"); if (q.Duration <= 1) _bad++; } catch (UserError e) { Console.WriteLine("     沒有錄音：" + e.Message.Replace("\n", " ")); }
        }
        foreach (var md in SpeechModel.All) if (_only.Contains("中文辨識" + md.Name[..2]))
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); if (!md.Ready) md.Download(_ => { }, default).GetAwaiter().GetResult(); Console.WriteLine($"     下載 {sw.Elapsed.TotalSeconds:F0} 秒"); var f = Path.Combine(_out, "念.wav"); Directory.CreateDirectory(_out);
                var say = "各位老師大家好，今天的校務會議要討論三件事情。第一，下學期的課程計畫；第二，校慶運動會的分工；第三，圖書館的整修時間。"; File.WriteAllBytes(f, Platform.Speak(say, Platform.Voices()[0], 1, 1)); var m = Ff.Probe(f); var l = new List<SubLine>(); sw.Restart(); Speech.Run(f, m.Duration, md, "zh", "", l.Add, _ => { }, default); Console.WriteLine($"OK   {md.Name} {m.Duration:F1} 秒的錄音，辨識 {sw.Elapsed.TotalSeconds:F1} 秒\n     原文 {say}\n     結果 {string.Join("｜", l.Select(x => x.Text))}");
            }
            catch (Exception e) { _bad++; Console.WriteLine("FAIL 中文辨識 " + e); }
        }
    }
    static void Listen(Tool t)
    {
        C(t, "辨識方式", SpeechModel.All[1].Name); C(t, "說的語言", "英文"); var l = (ILines)t; var o = new List<SubLine>(); var f = P(t.Input == In.Video ? "演講.mp4" : "演講.m4a"); Speech.Run(f, Ff.Probe(f).Duration, l.Model, l.Lang, "", o.Add, _ => { }, default); l.SetLines(o, true); Console.WriteLine("     " + string.Join(" / ", l.Lines.Select(x => $"{x.Start:F1}-{x.End:F1} {x.Text}")));
    }
}
