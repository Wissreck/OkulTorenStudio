using System.Runtime.InteropServices;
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
        catch (Exception ex)
        {
            var logPath = WriteCrashLog("StartupException", ex);
            ShowFatalStartupError(ex, logPath);
            Environment.ExitCode = 1;
        }
        finally
        {
            InstanceGuard?.Dispose();
            InstanceGuard = null;
        }
    }

    private static string? WriteCrashLog(string kind, Exception ex)
    {
        try
        {
            var dir = AppStoragePaths.GetDataDirectory();
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {kind}: {ex}\n\n";
            File.AppendAllText(logPath, line);
            return logPath;
        }
        catch
        {
            return null;
        }
    }

    private static void ShowFatalStartupError(Exception ex, string? logPath)
    {
        var details = ex is FileLoadException flex && flex.HResult == unchecked((int)0x800711C7)
            ? "Windows Uygulama Denetimi ilkesi (Smart App Control / WDAC) bir uygulama dosyasını engelledi (0x800711C7).\n\n"
            : string.Empty;

        var message =
            $"{details}Uygulama başlatılırken beklenmeyen bir hata oluştu:\n{ex.Message}" +
            (string.IsNullOrEmpty(logPath) ? string.Empty : $"\n\nAyrıntılı kayıt:\n{logPath}");

        try
        {
            if (OperatingSystem.IsWindows())
            {
                const uint MB_OK = 0x00000000;
                const uint MB_ICONERROR = 0x00000010;
                _ = MessageBoxW(IntPtr.Zero, message, "Okul Stüdyo — Başlatma Hatası", MB_OK | MB_ICONERROR);
            }
            else
            {
                Console.Error.WriteLine(message);
            }
        }
        catch
        {
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
