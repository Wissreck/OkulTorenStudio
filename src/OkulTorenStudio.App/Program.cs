using Avalonia;

namespace OkulTorenStudio.App;

public static class Program
{
    public static string? ScreenshotOutDir { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--capture-screenshots")
            {
                ScreenshotOutDir = args[i + 1];
                break;
            }
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
