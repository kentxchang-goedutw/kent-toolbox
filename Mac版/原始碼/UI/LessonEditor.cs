using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

/// <summary>講義影片的編輯畫面：左邊是每一頁，右邊替這一頁配聲音。</summary>
public class LessonEditor : DockPanel, IEditor
{
    public event Action? Edited; public bool Working => _mic != null || _busy;
    readonly LessonTool _t; List<InputFile> _f = new(); InputFile? _cur; readonly StackPanel _rows = new() { Spacing = 6 }; readonly WrapPanel _top = new(); readonly TextBlock _info = Ui.T("", "sub", 13.5), _head = Ui.T("", "h2", 16), _state = Ui.T("", "sub", 13.5);
    readonly Image _pic = new() { Height = 150, Stretch = Stretch.Uniform }; readonly MediaView _play = new(true) { Height = 195 }; readonly TextBox _script = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 150, Watermark = "旁白文字（要用電腦朗讀時才需要）" };
    readonly StackPanel _pair = new() { Spacing = 8 }, _bgm = new() { Spacing = 7 }; readonly Button _rec; Mic? _mic; InputFile? _recFor; string _recPath = ""; bool _busy, _setting; string? _shown; readonly Dictionary<InputFile, Avalonia.Media.Imaging.Bitmap?> _thumbs = new();
    readonly DispatcherTimer _tm = new() { Interval = TimeSpan.FromMilliseconds(200) };
    public LessonEditor(LessonTool t)
    {
        _t = t;
        void B(Panel p, string icon, string text, Action a) { var b = Ui.Btn(icon, text, a); b.Padding = new Thickness(11, 7); b.FontSize = 13.5; b.Margin = new Thickness(0, 0, 6, 6); p.Children.Add(b); }
        B(_top, "music-box", "匯入聲音（可多選、ZIP）", async () => await Import()); B(_top, "sort-variant", "聲音依檔名重排", SortSounds); B(_top, "account-voice", "全部朗讀", async () => await Speak(_f.ToList())); B(_top, "delete", "清除全部聲音", Clear);
        var top = Ui.Col(3, _top, _info); top.Margin = new Thickness(0, 0, 0, 8); SetDock(top, Dock.Top); Children.Add(top);
        var list = new ScrollViewer { Content = _rows, Width = 215, Margin = new Thickness(0, 0, 12, 0) }; SetDock(list, Dock.Left); Children.Add(list);
        _rec = Ui.Btn("microphone", "錄音", Record); var row = new WrapPanel(); B(row, "music-box", "選聲音檔", async () => await One()); _rec.Padding = new Thickness(11, 7); _rec.FontSize = 13.5; _rec.Margin = new Thickness(0, 0, 6, 6); row.Children.Add(_rec); B(row, "account-voice", "產生這一頁", async () => { if (_cur != null) await Speak(new() { _cur }); }); B(row, "delete", "移除聲音", () => { if (_cur == null) return; _t.Of(_cur).Audio = null; Changed(); });
        _pair.Children.Add(_play); _pair.Children.Add(row); _pair.Children.Add(_script);
        var right = new ScrollViewer { Content = Ui.Col(8, _head, new Border { Background = Ui.B("#1E2033"), CornerRadius = new CornerRadius(12), Padding = new Thickness(6), Child = _pic }, _state, _pair, _bgm) }; Children.Add(right);
        _script.TextChanged += (_, _) => { if (_setting || _cur == null) return; var p = _t.Of(_cur); if (p.Script == (_script.Text ?? "")) return; p.Script = _script.Text ?? ""; if (p.Kind == 2) p.Audio = null; Build(); Detail(); Edited?.Invoke(); };
        _t.ModeChanged += () => { if (_f.Count > 0) Refresh(); }; _tm.Tick += (_, _) => { if (_mic != null) _state.Text = $"錄音中… {MediaInfo.Clock(_mic.Seconds, true)}　按「停止錄音」結束"; };
    }
    public void SetFiles(List<InputFile> f)
    {
        _f = f.ToList(); if (_cur == null || !_f.Contains(_cur)) _cur = _f.FirstOrDefault(); foreach (var k in _thumbs.Keys.Where(k => !_f.Contains(k)).ToList()) { _thumbs[k]?.Dispose(); _thumbs.Remove(k); }
        if (_f.Count == 0) { _play.Unload(); _shown = null; } Refresh();
    }
    void Refresh() { Build(); Detail(); }
    void Changed() { Refresh(); Edited?.Invoke(); }
    string Status(InputFile f) { var p = _t.Of(f); return p.Audio != null ? (p.Kind == 1 ? "錄音" : p.Kind == 2 ? "朗讀" : Path.GetFileName(p.Audio)) : p.Script.Trim() != "" ? "待產生聲音" : "沒有聲音（3 秒）"; }
    Avalonia.Media.Imaging.Bitmap? Thumb(InputFile f, int side)
    {
        try { var l = Img.Load(f.Path); using var s = l[0]; foreach (var x in l.Skip(1)) x.Dispose(); using var k = Img.Fit(s, side); return new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Img.Encode(k, ".jpg", 85))); } catch { return null; }
    }
    void Build()
    {
        _rows.Children.Clear();
        for (int i = 0; i < _f.Count; i++)
        {
            var f = _f[i]; var im = new Image { Width = 70, Height = 50, Stretch = Stretch.Uniform }; if (_thumbs.TryGetValue(f, out var t)) im.Source = t; else { _thumbs[f] = null; Task.Run(() => Thumb(f, 140)).ContinueWith(r => Dispatcher.UIThread.Post(() => { if (!_thumbs.ContainsKey(f)) return; _thumbs[f] = r.Result; Build(); })); }
            var name = new TextBlock { Text = $"第 {i + 1} 頁", FontSize = 13.5 }; var st = new TextBlock { Text = _t.Bgm ? f.Name : Status(f), FontSize = 12, Foreground = Ui.Sub, MaxWidth = 105, TextTrimming = TextTrimming.CharacterEllipsis };
            var v = Ui.Col(2, name, st); v.VerticalAlignment = VerticalAlignment.Center; var b = new Button { Content = Ui.Row(8, im, v), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Stretch, Background = Ui.B(f == _cur ? "#FFE27A" : "#EDF1FB") }; Avalonia.Automation.AutomationProperties.SetName(b, $"第 {i + 1} 頁"); b.Click += (_, _) => { if (Working) return; _cur = f; Refresh(); }; _rows.Children.Add(b);
        }
        _info.Text = _t.Describe(_f);
    }
    void Detail()
    {
        _pair.IsVisible = !_t.Bgm; _bgm.IsVisible = _t.Bgm; if (_cur == null) return; _head.Text = $"第 {_f.IndexOf(_cur) + 1} 頁"; _pic.Source = Thumb(_cur, 640);
        var p = _t.Of(_cur); _setting = true; _script.Text = p.Script; _setting = false; _state.Text = "";
        _play.IsVisible = !_t.Bgm && p.Audio != null; if (p.Audio != _shown) { _shown = p.Audio; if (p.Audio == null) _play.Unload(); else try { _play.Load(Ff.Probe(p.Audio)); } catch (UserError e) { _state.Text = e.Message; } }
        if (!_t.Bgm) return; _bgm.Children.Clear(); _bgm.Children.Add(Ui.T("背景音樂（依序播放，可以設定重複次數）", "sub", 13));
        foreach (var s in _t.Songs.ToList())
        {
            var g = new DockPanel(); var r = Ui.Row(2, Ui.Btn("minus", null, () => { if (s.Repeat > 1) { s.Repeat--; Changed(); } }, "flat", "少播一次"), Ui.T($"{s.Repeat} 次", "", 13.5), Ui.Btn("plus", null, () => { if (s.Repeat < 50) { s.Repeat++; Changed(); } }, "flat", "多播一次"), Ui.Btn("close", null, () => { _t.Songs.Remove(s); Changed(); }, "flat", "移除")); DockPanel.SetDock(r, Dock.Right); g.Children.Add(r); g.Children.Add(Ui.T(Path.GetFileName(s.Path), "", 13.5)); _bgm.Children.Add(g);
        }
    }
    /// <summary>匯入的聲音：配對模式依序放進還沒有聲音的頁面，背景音樂模式加到清單。</summary>
    public void AddSounds(List<string> paths, List<string> errors)
    {
        var free = new Queue<InputFile>(_f.Where(f => _t.Of(f).Audio == null)); int extra = 0;
        foreach (var p in paths)
        {
            try { LessonTool.Duration(p); } catch (UserError e) { errors.Add(e.Message); continue; }
            if (_t.Bgm) _t.Songs.Add(new LessonSong { Path = p }); else if (free.Count > 0) { var x = _t.Of(free.Dequeue()); x.Audio = p; x.Kind = 0; } else extra++;
        }
        if (extra > 0) errors.Add($"聲音檔比頁數多，有 {extra} 個沒有放進去。"); Changed();
    }
    async Task Import()
    {
        if (Working) return; var p = await Files.Pick(this, true, In.Sound); if (p.Count == 0) return; var errors = new List<string>(); var (pages, sounds) = await Task.Run(() => LessonTool.Expand(p, Temp.New, errors, _ => null));
        if (pages.Count > 0) errors.Add("壓縮檔裡的圖片和 PDF，請從左邊的「放入檔案」加入。"); AddSounds(sounds, errors); if (errors.Count > 0) await Dialogs.Message(this, "請留意", string.Join("\n", errors.Distinct()));
    }
    async Task One()
    {
        if (Working || _cur is not { } f) return; var p = await Files.Pick(this, false, In.Audio); if (p.Count == 0) return;
        try { await Task.Run(() => LessonTool.Duration(p[0])); var x = _t.Of(f); x.Audio = p[0]; x.Kind = 0; Changed(); } catch (UserError e) { await Dialogs.Message(this, "無法使用", e.Message); }
    }
    void SortSounds()
    {
        if (Working) return; var l = _f.Select(_t.Of).Where(p => p.Audio != null).Select(p => (p.Audio, p.Kind)).OrderBy(p => LessonTool.Natural(Path.GetFileName(p.Audio!)), StringComparer.CurrentCulture).ToList();
        for (int i = 0; i < _f.Count; i++) { var p = _t.Of(_f[i]); (p.Audio, p.Kind) = i < l.Count ? l[i] : (null, 0); } _t.Songs.Sort((a, b) => string.Compare(LessonTool.Natural(Path.GetFileName(a.Path)), LessonTool.Natural(Path.GetFileName(b.Path)), StringComparison.CurrentCulture)); Changed();
    }
    async void Clear()
    {
        if (Working || !await Dialogs.Ask(this, "清除全部聲音", "每一頁的聲音和背景音樂都會移除，錄音也會消失。旁白文字會保留。", "清除")) return; foreach (var f in _f) _t.Of(f).Audio = null; _t.Songs.Clear(); Changed();
    }
    async Task Speak(List<InputFile> pages)
    {
        if (Working) return; if (!_t.HasVoice) { await Dialogs.Message(this, "沒有語音", Platform.NoVoice); return; }
        // 匯入和錄音的聲音不覆蓋
        var todo = pages.Where(f => _t.Of(f) is { } p && p.Script.Trim() != "" && (pages.Count == 1 || p.Audio == null || p.Kind == 2)).ToList(); if (todo.Count == 0) { await Dialogs.Message(this, "沒有可以朗讀的頁面", "請先在右邊輸入旁白文字。已經有匯入或錄音的頁面，「全部朗讀」不會覆蓋。"); return; }
        _busy = true; _top.IsEnabled = _pair.IsEnabled = false; string voice = _t.Voice; double speed = _t.Speed;
        try
        {
            int n = 0; foreach (var f in todo)
            {
                _state.Text = $"正在產生語音 {++n}／{todo.Count}…"; var text = _t.Of(f).Script.Trim(); var dir = Temp.New();
                var mp3 = await Task.Run(() => { var wav = Path.Combine(dir, "a.wav"); File.WriteAllBytes(wav, Platform.Speak(text, voice, speed, 1)); var o = Path.Combine(dir, $"朗讀{_f.IndexOf(f) + 1:000}.mp3"); Ff.Run(new[] { "-i", wav }.Concat(Ff.AudioCodec("MP3", 160)).Append(o)); File.Delete(wav); WorkFile.Generated(o, o); return o; });
                var p = _t.Of(f); p.Audio = mp3; p.Kind = 2;
            }
        }
        catch (Exception e) { ToolPage.Log(e); await Dialogs.Message(this, "沒有產生成功", e.Message); }
        finally { _busy = false; _top.IsEnabled = _pair.IsEnabled = true; Changed(); }
    }
    async void Record()
    {
        if (_mic != null) { StopRecording(true); return; } if (_busy || _cur is not { } f) return;
        try { _play.Stop(); _recFor = f; _recPath = Path.Combine(Temp.New(), $"錄音{_f.IndexOf(f) + 1:000}.wav"); _rec.IsEnabled = false; try { _mic = await Mic.Open(_recPath); } finally { _rec.IsEnabled = true; } if (TopLevel.GetTopLevel(this) == null) { _mic.Dispose(); _mic = null; return; } _top.IsEnabled = false; Label("停止錄音"); Platform.KeepAwake(true); _tm.Start(); }
        catch (Exception e) { _mic = null; await Dialogs.Message(this, "無法錄音", e.Message); }
    }
    void Label(string s) => ((TextBlock)((StackPanel)_rec.Content!).Children[1]).Text = s;
    void StopRecording(bool keep)
    {
        if (_mic == null) return; _tm.Stop(); _mic.Dispose(); double s = _mic.Seconds; _mic = null; Platform.KeepAwake(false); Label("錄音"); _top.IsEnabled = true;
        if (keep && s > 0.3 && _recFor != null)
        {
            try { var o = Path.ChangeExtension(_recPath, ".mp3"); Ff.Run(new[] { "-i", _recPath }.Concat(Ff.AudioCodec("MP3", 160)).Append(o)); File.Delete(_recPath); WorkFile.Generated(o, o); var p = _t.Of(_recFor); p.Audio = o; p.Kind = 1; } catch (Exception e) { ToolPage.Log(e); }
        }
        Changed(); if (keep && s <= 0.3) _state.Text = "錄音時間太短，請再錄一次。";
    }
    public void Stop() { StopRecording(false); _play.Stop(); }
}
