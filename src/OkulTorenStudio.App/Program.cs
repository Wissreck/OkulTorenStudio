using Avalonia;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App;

public static class Program
{
    public static string? ScreenshotOutDir { get; private set; }
    public static int? WindowWidth { get; private set; }
    public static int? WindowHeight { get; private set; }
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
            else if (arg == "--window-size" && i + 1 < args.Length)
            {
                var parts = args[++i].Split('x', 'X');
                if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h))
                {
                    WindowWidth = Math.Clamp(w, 640, 3840);
                    WindowHeight = Math.Clamp(h, 480, 2160);
                }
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

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog("UnobservedTaskException", e.Exception);
            e.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                WriteCrashLog("UnhandledException", ex);
        };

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

    private static void WriteCrashLog(string kind, Exception ex)
    {
        try
        {
            var dir = AppStoragePaths.GetDataDirectory();
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {kind}: {ex}\n\n";
            File.AppendAllText(logPath, line);
        }
        catch
        {
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
