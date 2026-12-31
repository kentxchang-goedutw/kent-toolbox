using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ToolBox.Core;
using ToolBox.Tools;

namespace ToolBox.UI;

public class RecordEditor : DockPanel, IEditor
{
    public event Action? Edited; public event Action? Finished; public bool Working => _mic != null; readonly RecordTool _t; Mic? _mic; string? _path; readonly Button _rec, _pause; readonly TextBlock _time = Ui.T("0:00.0", "", 54), _state = Ui.T("", "sub", 15); readonly Border _lv; readonly Border _track; readonly ComboBox _dev; readonly DispatcherTimer _tm = new() { Interval = TimeSpan.FromMilliseconds(50) }; double _peak; int _quiet;
    public RecordEditor(RecordTool t)
    {
        _t = t; _rec = Ui.Btn("microphone", "開始錄音", Toggle, "primary"); _rec.FontSize = 20; _rec.Padding = new Thickness(34, 16); _pause = Ui.Btn("pause", "暫停", () => { if (_mic == null) return; _mic.Paused = !_mic.Paused; Texts(); }); _pause.IsVisible = false; _pause.Padding = new Thickness(20, 14); _lv = new Border { Background = Ui.B("#3B6BFF"), CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; _track = new Border { Background = Ui.B("#DCE5F7"), CornerRadius = new CornerRadius(8), Height = 16, Width = 420, Child = _lv, ClipToBounds = true };
        var d = Mic.Devices(); _dev = new ComboBox { ItemsSource = d.Take(1).ToList(), SelectedIndex = 0, Width = 320, HorizontalAlignment = HorizontalAlignment.Center }; _time.TextAlignment = TextAlignment.Center; _state.TextAlignment = TextAlignment.Center; var row = Ui.Row(12, _rec, _pause); row.HorizontalAlignment = HorizontalAlignment.Center; var c = Ui.Col(18, new Sticker { Width = 130, Height = 112, Face = true, Cat = Cat.聲音 }, _time, _track, _state, row, _dev); c.VerticalAlignment = VerticalAlignment.Center; c.HorizontalAlignment = HorizontalAlignment.Center; Children.Add(new Border { Background = Ui.B("#F3F6FC"), CornerRadius = new CornerRadius(16), Child = c }); _tm.Tick += (_, _) => Tick(); _state.Text = d.Length == 0 ? "沒有找到麥克風，請接上後重新開啟這個工具。" : _t.Wav != null ? "已放回工作檔裡的錄音，請按「預覽結果」聽聽看。" : "按下後立刻開始錄音，也可以中途暫停。"; Texts();
    }
    void Texts() { bool on = _mic != null; ((TextBlock)((StackPanel)_rec.Content!).Children[1]).Text = on ? "停止" : _t.Wav == null ? "開始錄音" : "重新錄音"; _pause.IsVisible = on; if (on) ((TextBlock)((StackPanel)_pause.Content!).Children[1]).Text = _mic!.Paused ? "繼續" : "暫停"; _dev.IsVisible = !on; if (on) _state.Text = _mic!.Paused ? "已暫停" : "錄音中…"; }
    async void Toggle()
    {
        if (_mic != null) { Stop(); return; } if (_t.Wav != null && !await Dialogs.Ask(this, "重新錄音", "剛才錄的聲音還沒有輸出的話會消失，要重新錄嗎？", "重新錄音")) return;
        try { _path = Path.Combine(Temp.New(), "錄音.wav"); _rec.IsEnabled = false; try { _mic = await Mic.Open(_path); } finally { _rec.IsEnabled = true; } if (TopLevel.GetTopLevel(this) == null) { _mic.Dispose(); _mic = null; return; } _t.Wav = null; _t.Info = null; Edited?.Invoke(); _quiet = 0; Platform.KeepAwake(true); _tm.Start(); Texts(); } catch (Exception e) { _mic = null; await Dialogs.Message(this, "無法錄音", e.Message); }
    }
    void Tick() { if (_mic == null) return; _time.Text = MediaInfo.Clock(_mic.Seconds, true); _peak = Math.Max(_mic.Level, _peak * 0.86); _lv.Width = Math.Clamp(Math.Sqrt(_peak), 0, 1) * _track.Bounds.Width; _lv.Background = Ui.B(_peak > 0.97 ? "#E8527C" : "#3B6BFF"); if (_mic.Paused) return; _quiet = _mic.Level < 0.004 ? _quiet + 1 : 0; _state.Text = _mic.Error != null ? _mic.Error : _quiet > 60 ? "聽不到聲音，請檢查麥克風有沒有開啟。" : _peak > 0.97 ? "太大聲了，離麥克風遠一點。" : "錄音中…"; }
    public void Stop() { if (_mic == null) return; _tm.Stop(); _mic.Dispose(); double s = _mic.Seconds; _mic = null; Platform.KeepAwake(false); _lv.Width = 0; if (s > 0.2) { _t.Wav = _path; _t.Info = null; } Texts(); _state.Text = s > 0.2 ? "錄好了，請按上方「預覽結果」聽聽看。" : "錄音時間太短，請再錄一次。"; Edited?.Invoke(); if (s > 0.2) Finished?.Invoke(); }
    public void SetFiles(List<InputFile> f) { }
}
