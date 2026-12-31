using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using ToolBox.Core;
using ToolBox.UI;
namespace ToolBox;
public class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            Fonts.Init(); var w = new MainWindow(); d.MainWindow = w; d.Exit += (_, _) => Temp.Cleanup();
            // Mac：從 Finder 拖到程式圖示，或用「打開檔案的應用程式」
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime al) al.Activated += async (_, e) => { if (e is FileActivatedEventArgs f) { var l = f.Files.Select(x => x.TryGetLocalPath()).Where(x => x != null).ToList(); if (l.Count > 0) await w.Dropped(l!); } };
            Shot.Hook(w, d.Args ?? Array.Empty<string>());
        }
        base.OnFrameworkInitializationCompleted();
    }
}
