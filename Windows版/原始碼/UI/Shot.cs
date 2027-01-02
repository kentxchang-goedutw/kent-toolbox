using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;
namespace ToolBox.UI;
/// <summary>開發用：--shot 工具 輸出.png [edit|prev] 檔案…，開啟畫面、等預覽完成後截圖。</summary>
static class Shot
{
    public static void Hook(MainWindow w, string[] a)
    {
        if (a.Length > 0 && a[0] != "--shot") { var f = a.Where(File.Exists).ToList(); if (f.Count > 0) w.Opened += async (_, _) => await w.Dropped(f); return; } if (a.Length < 3) return;
        w.Opened += async (_, _) =>
        {
            try
            {
                if (a[1].StartsWith("home")) { if (a[1] is "homefav" or "homerecent") w.Home(null, a[1][4..]); else if (a[1].Length > 4) w.Home(Enum.Parse<Cat>(a[1][4..])); await Task.Delay(900); }
                else if (a[1] == "work") { await w.OpenWork(a[4]); await Task.Delay(1500); }
                else if (a[1] == "help") { Dialogs.Help(w); await Task.Delay(900); }
                else if (a[1] is "notebook" or "examfig") { await w.Open(a[1]); await Task.Delay(900); }
                else if (a[1] == "download") { await w.Open("download"); await Task.Delay(900); }
                else if (a[1] == "clock") { await w.Open("clock"); await Task.Delay(1500); }
                else { await w.Open(a[1]); var p = w.Page!; await p.Add(a.Skip(4).ToList()); if (a.Length > 3 && p.Editor != null) p.Switch(a[3] == "edit"); Prep(p); if (a[3] == "prev" && p.Editor != null) p.Switch(false); for (int i = 0; i < 80 && p.Current == null && a[3] != "edit"; i++) await Task.Delay(150); if (a[3] == "work") { await Task.Delay(700); var g = a[2] + ".gbox"; await p.Work!.SaveTo(g, Environment.GetEnvironmentVariable("SHOT_EMBED") == "1"); Console.WriteLine($"存檔 {new FileInfo(g).Length} 有修改 {p.Work.Dirty}"); await w.OpenWork(g); p = w.Page!; await Task.Delay(1800); if (p.Editor != null) p.Switch(Environment.GetEnvironmentVariable("SHOT_TAB") != "prev"); await Task.Delay(1500); Console.WriteLine($"重開後 {a[1]} 有修改 {p.Work!.Dirty}"); }
                    if (a[3] == "export") _ = p.SaveTo(a[2] + ".out.mp4", false); if (a[3] == "save") await p.SaveTo(a[2] + ".out" + Path.GetExtension(p.Current!.Outputs[0]), p.Current.Outputs.Count > 1); await Task.Delay(900); }
                if (!OperatingSystem.IsLinux()) { Console.WriteLine("READY"); await Task.Delay(8000); w.Close(); return; } w.Topmost = true; if (Environment.GetEnvironmentVariable("SHOT_CMD") is { } cmd) { await System.Diagnostics.Process.Start("bash", new[] { "-c", cmd })!.WaitForExitAsync(); } var q = System.Diagnostics.Process.Start("import", new[] { "-window", "root", a[2] })!; await q.WaitForExitAsync();
            }
            catch (Exception e) { Console.WriteLine(e); }
            w.Close();
        };
    }
    /// <summary>截圖前先放進示範內容：SHOT_SEG 片段、SHOT_SRT 字幕、SHOT_OPT 設定。</summary>
    static void Prep(ToolPage p)
    {
        string? E(string k) => Environment.GetEnvironmentVariable(k); var t = p.Tool; foreach (var kv in (E("SHOT_OPT") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) { var x = kv.Split('='); foreach (var o in t.Opts.Where(o => o.Label.StartsWith(x[0]))) { if (o is Choice c) c.V = x[1]; else if (o is Num n) n.V = double.Parse(x[1]); else if (o is Check k) k.V = x[1] == "1"; else if (o is Text s) s.V = x[1].Replace("\\n", "\n"); else if (o is FileOpt f) f.V = x[1]; } }
        if (t is ITimeline tl && E("SHOT_SEG") is { } sg) { foreach (var q in sg.Split(';')) { var x = q.Split('-'); tl.Segs.Add(new(double.Parse(x[0]), double.Parse(x[1]))); } } if (t is ILines l && E("SHOT_SRT") is { } sr) l.SetLines(Srt.Read(sr), true); (p.Editor as TimelineEditor)?.Redraw(); (p.Editor as LinesEditor)?.Reload();
    }
}
