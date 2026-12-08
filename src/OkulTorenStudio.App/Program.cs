using Avalonia;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App;

public static class Program
{
    public static string? ScreenshotOutDir { get; private set; }
    public static bool StartMinimizedToTray { get; private set; }
    public static string? StartupFilePath { get; private set; }
    public static SingleInstanceGuard? InstanceGuard { get; private set; }
    public static bool IsDuplicateInstance { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--capture-screenshots" && i + 1 < args.Length)
            {
                ScreenshotOutDir = args[++i];
            }
            else if (arg == "--minimized-tray")
            {
                StartMinimizedToTray = true;
            }
            else if (!arg.StartsWith("--", StringComparison.Ordinal) && string.IsNullOrEmpty(StartupFilePath) && File.Exists(arg))
            {
                StartupFilePath = Path.GetFullPath(arg);
            }
        }

        if (string.IsNullOrEmpty(ScreenshotOutDir))
        {
            InstanceGuard = SingleInstanceGuard.TryAcquire();
            IsDuplicateInstance = !InstanceGuard.IsPrimaryInstance;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            InstanceGuard?.Dispose();
            InstanceGuard = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
