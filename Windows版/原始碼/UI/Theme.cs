using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using ToolBox.Core;
using ToolBox.Tools;
using Path = Avalonia.Controls.Shapes.Path;

namespace ToolBox.UI;

/// <summary>配色、圖示和小元件。</summary>
public static class Ui
{
    public static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    public static readonly IBrush Ink = B("#2B2A45"), Sub = B("#5F6380"), Line = B("#DFE5F2"), Blue = B("#2B59FF"), Rose = B("#B8325A");
    /// <summary>每個分類一種顏色：淺（底色）、亮（貼紙）、深（文字）。</summary>
    public static (string Light, string Mid, string Dark) Col(Cat c) => c switch
    {
        Cat.影片 => ("#FFE9E4", "#FF5A45", "#B32D1A"), Cat.聲音 => ("#D9F7F3", "#00A79D", "#00706A"), Cat.圖片 => ("#E2F7E3", "#2FAE50", "#1C7434"), Cat.小幫手 => ("#FFE4F1", "#F2479C", "#AE2168"),
        Cat.教學 => ("#FFEDD9", "#FA7A0A", "#A04900"), Cat.行政 => ("#E3EBFF", "#2F6BFF", "#1E4DC4"), Cat.整理 => ("#DDF2FF", "#159BEA", "#0A659E"),
        Cat.轉換 => ("#FFF5CC", "#FFC81F", "#7F5900"), _ => ("#ECE6FF", "#7F52FF", "#5730C4")
    };
    static readonly Dictionary<string, Geometry> Geo = new(); static readonly Dictionary<string, string> Raw = Load();
    static Dictionary<string, string> Load() { using var r = new StreamReader(AssetLoader.Open(new Uri("avares://ToolBox/assets/icons.txt"))); return r.ReadToEnd().Split('\n').Select(l => l.Split('|')).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1].Trim()); }
    public static Geometry Glyph(string n) => Geo.TryGetValue(n, out var g) ? g : Geo[n] = Geometry.Parse(Raw[n]);
    public static Control Icon(string n, double size = 18, IBrush? fill = null)
    {
        // 24×24 的圖示座標，縮放時保留原本留白
        var p = new Path { Data = Glyph(n), Fill = fill ?? Ink }; var c = new Canvas { Width = 24, Height = 24 }; c.Children.Add(p); return new Viewbox { Width = size, Height = size, Child = c };
    }
    public static TextBlock T(string s, string cls = "", double size = 0) { var t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; if (cls != "") t.Classes.Add(cls); if (size > 0) t.FontSize = size; return t; }
    public static Button Btn(string? icon, string? text, Action click, string cls = "", string? tip = null)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 }; bool pri = cls.Contains("primary");
        if (icon != null) s.Children.Add(Icon(icon, 18, pri ? Brushes.White : Ink)); if (text != null) s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Content = s }; foreach (var c in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries)) b.Classes.Add(c); if (text == null) b.Classes.Add("icon"); if (tip != null) { ToolTip.SetTip(b, tip); Avalonia.Automation.AutomationProperties.SetName(b, tip); }
        else if (text != null) Avalonia.Automation.AutomationProperties.SetName(b, text); b.Click += (_, _) => click(); return b;
    }
    public static Border Card(Control c, double pad = 18) { var b = new Border { Child = c, Padding = new Thickness(pad) }; b.Classes.Add("card"); return b; }
    public static StackPanel Row(double gap, params Control[] c) { var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap }; foreach (var x in c) s.Children.Add(x); return s; }
    public static StackPanel Col(double gap, params Control[] c) { var s = new StackPanel { Spacing = gap }; foreach (var x in c) s.Children.Add(x); return s; }
    /// <summary>工具的貼紙圖示：每個分類有自己的形狀和顏色。</summary>
    public static Control Badge(Tool t, double size = 52) => new Sticker { Width = size, Height = size, Cat = t.Cat, IconName = t.Icon };
    /// <summary>處理 PDF 的分類。</summary>
    public static bool IsPdf(Cat c) => c is Cat.教學 or Cat.行政 or Cat.整理 or Cat.轉換 or Cat.檢查;
    public static Border PdfTag(string text = "PDF", double size = 11) => new() { Background = B("#D92D20"), CornerRadius = new CornerRadius(size * 0.6), Padding = new Thickness(size * 0.6, size * 0.12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = text, FontSize = size, Foreground = Brushes.White } };
    /// <summary>加入或移出「我的最愛」的愛心。</summary>
    public static Button Heart(Tool t, Action? changed = null)
    {
        var b = new Button { Width = 32, Height = 32 }; b.Classes.Add("like");
        void Draw() { bool on = Mine.IsFav(t.Id); b.Content = Icon(on ? "heart" : "heart-outline", 18, B(on ? "#F0356B" : "#7C82A0")); var s = on ? "從我的最愛移除" : "加到我的最愛"; ToolTip.SetTip(b, s); Avalonia.Automation.AutomationProperties.SetName(b, $"{s} {t.Name}"); }
        Draw(); b.Click += (_, _) => { Mine.Toggle(t.Id); Draw(); changed?.Invoke(); }; return b;
    }
    public static FontFamily Font(string name) => name switch
    {
        Fonts.Sans => new("avares://ToolBox/assets#Noto Sans TC"), Fonts.Round => new("avares://ToolBox/assets#Huninn"), Fonts.Hand => new("avares://ToolBox/assets#Iansui"), Fonts.Bpmf => new("avares://ToolBox/assets#Bpmf Iansui"),
        "標楷體" => new("DFKai-SB, BiauKaiTC, BiauKai, 標楷體"), "新細明體" => new("PMingLiU"), _ => new("Microsoft JhengHei")
    };
}

/// <summary>貼紙：彩色形狀加白色圖案，或是有表情的角色。</summary>
public class Sticker : Control
{
    public Cat Cat; public string? IconName; public bool Face; public string? Tint;
    /// <summary>形狀：起伏數、起伏幅度、轉角。</summary>
    static (int N, double A, double Turn) Form(Cat c) => c switch { Cat.影片 => (0, 0, 0), Cat.聲音 => (11, 0.045, 0), Cat.圖片 => (6, 0.09, 30), Cat.小幫手 => (8, 0.07, 0), Cat.教學 => (5, 0.085, -90), Cat.行政 => (6, 0.03, 0), Cat.整理 => (4, 0.1, 45), Cat.轉換 => (3, 0.075, -90), _ => (1, 0, 0) };
    static Geometry Shape(Cat c, double cx, double cy, double r)
    {
        var (n, a, turn) = Form(c); var g = new StreamGeometry(); using var p = g.Open(); const int M = 120;
        for (int i = 0; i < M; i++)
        {
            double t = i * Math.PI * 2 / M, co = Math.Cos(t), si = Math.Sin(t), k = n == 0 ? 0.88 / Math.Pow(Math.Pow(Math.Abs(co), 4.5) + Math.Pow(Math.Abs(si), 4.5), 1 / 4.5) : (1 + a * Math.Cos(n * (t - turn * Math.PI / 180))) / (1 + a);
            var q = new Point(cx + r * k * co, cy + r * k * si); if (i == 0) p.BeginFigure(q, true); else p.LineTo(q);
        }
        p.EndFigure(true); return g;
    }
    public override void Render(DrawingContext g)
    {
        double s = Math.Min(Bounds.Width, Bounds.Height), x = Bounds.Width / 2, y = Bounds.Height / 2; string mid = Tint ?? Ui.Col(Cat).Mid; bool pale = mid == Ui.Col(Cat.轉換).Mid; var ink = Ui.B("#2B2A45");
        double dy = Cat == Cat.轉換 ? s * 0.05 : 0; g.DrawGeometry(Ui.B(mid), null, Shape(Cat, x, y + dy, s * 0.49));
        if (IconName != null) { double k = s * 0.52 / 24; using (g.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(x - s * 0.26, y + dy - s * 0.26))) g.DrawGeometry(pale ? ink : Brushes.White, null, Ui.Glyph(IconName)); return; }
        if (!Face) return; y += dy; foreach (var e in new[] { -0.13, 0.13 }) { g.DrawEllipse(Brushes.White, null, new Point(x + s * e, y - s * 0.06), s * 0.085, s * 0.1); g.DrawEllipse(ink, null, new Point(x + s * (e + 0.015), y - s * 0.045), s * 0.045, s * 0.055); }
        var sm = new StreamGeometry(); using (var c = sm.Open()) { c.BeginFigure(new(x - s * 0.11, y + s * 0.11), true); c.QuadraticBezierTo(new(x, y + s * 0.3), new(x + s * 0.11, y + s * 0.11)); c.EndFigure(true); } g.DrawGeometry(ink, new Pen(ink, s * 0.02, lineJoin: PenLineJoin.Round), sm);
    }
}

/// <summary>等寬的格子，依視窗寬度決定一列幾個。</summary>
public class Tiles : Panel
{
    public double Min = 218, Gap = 12, RowH = 132; public int Fixed;
    int Cols(double w) => Fixed > 0 ? Fixed : Math.Max(1, (int)((w + Gap) / (Min + Gap)));
    protected override Size MeasureOverride(Size a) { double w = double.IsInfinity(a.Width) ? 1000 : a.Width; int n = Cols(w); var one = new Size((w - Gap * (n - 1)) / n, RowH); foreach (var c in Children) c.Measure(one); int r = (Children.Count + n - 1) / n; return new Size(w, Math.Max(0, r * (RowH + Gap) - Gap)); }
    protected override Size ArrangeOverride(Size f) { int n = Cols(f.Width); double w = (f.Width - Gap * (n - 1)) / n; for (int i = 0; i < Children.Count; i++) Children[i].Arrange(new Rect(i % n * (w + Gap), i / n * (RowH + Gap), w, RowH)); return f; }
}

/// <summary>最近使用的工具和我的最愛。</summary>
public static class Mine
{
    public const int Max = 5; class Data { public List<string> Recent { get; set; } = new(); public List<string> Fav { get; set; } = new(); }
    static readonly string F = System.IO.Path.Combine(Store.Dir, "mine.json"); static readonly Data D = Read();
    static Data Read() { try { var d = JsonSerializer.Deserialize<Data>(File.ReadAllText(F)) ?? new(); d.Recent = Ok(d.Recent).Take(Max).ToList(); d.Fav = Ok(d.Fav); return d; } catch { return new(); } }
    static List<string> Ok(List<string>? l) => (l ?? new()).Distinct().Where(i => Registry.All.Any(t => t.Id == i)).ToList();
    static void Write() { try { Directory.CreateDirectory(Store.Dir); File.WriteAllText(F, JsonSerializer.Serialize(D)); } catch { } }
    static List<Tool> Of(List<string> l) => l.Select(i => Registry.All.First(t => t.Id == i)).ToList();
    public static List<Tool> Recent => Of(D.Recent); public static List<Tool> Favs => Of(D.Fav); public static bool IsFav(string id) => D.Fav.Contains(id);
    public static void Use(string id) { D.Recent.Remove(id); D.Recent.Insert(0, id); if (D.Recent.Count > Max) D.Recent.RemoveRange(Max, D.Recent.Count - Max); Write(); }
    public static void Toggle(string id) { if (!D.Fav.Remove(id)) D.Fav.Add(id); Write(); }
    public static void Move(string id, int by) { int i = D.Fav.IndexOf(id), j = Math.Clamp(i + by, 0, D.Fav.Count - 1); if (i < 0 || i == j) return; D.Fav.RemoveAt(i); D.Fav.Insert(j, id); Write(); }
}

/// <summary>預覽用的暫存資料夾，結束時清除。</summary>
public static class Temp
{
    static readonly string Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ToolBox_" + Environment.ProcessId); static int _n;
    public static string New() { var d = System.IO.Path.Combine(Root, (++_n).ToString()); Directory.CreateDirectory(d); return d; }
    public static void Drop(string? d) { try { if (d != null && Directory.Exists(d)) Directory.Delete(d, true); } catch { } }
    public static void Cleanup() => Drop(Root);
}

/// <summary>記住各工具上次的設定和常用簽名。</summary>
public static class Store
{
    public static readonly string Dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "剛好全能工具箱");
    /// <summary>改名前的設定和簽名，第一次開啟時複製過來。</summary>
    static Store()
    {
        try
        {
            var old = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Dir)!, "剛好PDF百寶箱"); if (!Directory.Exists(Dir) && Directory.Exists(old)) foreach (var f in Directory.GetFiles(old, "*", SearchOption.AllDirectories)) { var t = System.IO.Path.Combine(Dir, System.IO.Path.GetRelativePath(old, f)); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(t)!); File.Copy(f, t); }
        }
        catch { }
        Data = Read();
    }
    static readonly string FilePath = System.IO.Path.Combine(Dir, "settings.json"); static readonly Dictionary<string, Dictionary<string, string>> Data;
    static Dictionary<string, Dictionary<string, string>> Read() { try { return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(FilePath)) ?? new(); } catch { return new(); } }
    static void Write() { try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(Data)); } catch { } }
    public static void Load(Tool t) { if (!Data.TryGetValue(t.Id, out var d)) return; foreach (var o in t.Opts.Where(o => !o.NoSave)) if (d.TryGetValue(o.Label, out var v)) o.Restore(v); }
    public static void Save(Tool t) { var d = new Dictionary<string, string>(); foreach (var o in t.Opts.Where(o => !o.NoSave)) if (o.Save() is { } v) d[o.Label] = v; Data[t.Id] = d; Write(); }
    public static string Images { get { var d = System.IO.Path.Combine(Dir, "簽名和印章"); Directory.CreateDirectory(d); return d; } }
}
