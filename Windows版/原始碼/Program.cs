using Avalonia;
namespace ToolBox;
static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") { Console.OutputEncoding = new System.Text.UTF8Encoding(false); BuildAvaloniaApp().SetupWithoutStarting(); return Task.Run(() => SelfTest.Run(args.Skip(1).ToArray())).GetAwaiter().GetResult(); }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
