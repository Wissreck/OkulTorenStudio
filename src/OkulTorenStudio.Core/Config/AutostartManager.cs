using System.Diagnostics;
using System.Text;

namespace OkulTorenStudio.Core.Config;

public static class AutostartManager
{
    private const string WinRunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WinValueName = "OkulTorenStudio";

    public static string GetLinuxDesktopFilePath()
    {
        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var baseCfg = !string.IsNullOrWhiteSpace(xdg)
            ? xdg.Trim()
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(baseCfg, "autostart", "okultorenstudio.desktop");
    }

    public static bool IsEnabled()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("reg.exe")
                {
                    RedirectStandardOutput = false,
                    RedirectStandardError = false,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("query");
                psi.ArgumentList.Add(WinRunKey);
                psi.ArgumentList.Add("/v");
                psi.ArgumentList.Add(WinValueName);

                using var p = Process.Start(psi);
                if (p is null) return false;
                if (!p.WaitForExit(3000))
                {
                    try { p.Kill(true); } catch { }
                    return false;
                }
                return p.ExitCode == 0;
            }

            if (OperatingSystem.IsLinux())
            {
                return File.Exists(GetLinuxDesktopFilePath());
            }
        }
        catch
        {
        }

        return false;
    }

    public static bool SetEnabled(bool enable, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var exePath = Environment.ProcessPath;
            if (enable && string.IsNullOrWhiteSpace(exePath))
            {
                errorMessage = "Uygulama yürütülebilir dosya yolu alınamadı.";
                return false;
            }

            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("reg.exe")
                {
                    RedirectStandardOutput = false,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                if (enable)
                {
                    psi.ArgumentList.Add("add");
                    psi.ArgumentList.Add(WinRunKey);
                    psi.ArgumentList.Add("/v");
                    psi.ArgumentList.Add(WinValueName);
                    psi.ArgumentList.Add("/t");
                    psi.ArgumentList.Add("REG_SZ");
                    psi.ArgumentList.Add("/d");
                    psi.ArgumentList.Add($"\"{exePath}\" --minimized-tray");
                    psi.ArgumentList.Add("/f");
                }
                else
                {
                    psi.ArgumentList.Add("delete");
                    psi.ArgumentList.Add(WinRunKey);
                    psi.ArgumentList.Add("/v");
                    psi.ArgumentList.Add(WinValueName);
                    psi.ArgumentList.Add("/f");
                }

                using var p = Process.Start(psi);
                if (p is null)
                {
                    errorMessage = "reg.exe başlatılamadı.";
                    return false;
                }
                var stderrTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(4000))
                {
                    try { p.Kill(true); } catch { }
                    errorMessage = "Kayıt defteri işlemi zaman aşımına uğradı.";
                    return false;
                }
                var stderr = stderrTask.GetAwaiter().GetResult();
                if (p.ExitCode != 0 && enable)
                {
                    errorMessage = string.IsNullOrWhiteSpace(stderr) ? "Kayıt defteri güncellenemedi." : stderr.Trim();
                    return false;
                }
                return true;
            }

            if (OperatingSystem.IsLinux())
            {
                var desktopPath = GetLinuxDesktopFilePath();
                if (enable)
                {
                    var dir = Path.GetDirectoryName(desktopPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    var content =
                        "[Desktop Entry]\n" +
                        "Type=Application\n" +
                        "Name=Okul Stüdyo\n" +
                        "Comment=Okul Stüdyo — Okul Yönetim, Tören ve Tasarım Platformu\n" +
                        $"Exec=\"{exePath}\" --minimized-tray\n" +
                        "Terminal=false\n" +
                        "Categories=Education;Office;\n" +
                        "X-GNOME-Autostart-enabled=true\n";
                    File.WriteAllText(desktopPath, content, new UTF8Encoding(false));
                }
                else if (File.Exists(desktopPath))
                {
                    File.Delete(desktopPath);
                }
                return true;
            }

            errorMessage = "Bu işletim sisteminde otomatik başlatma desteklenmiyor.";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = "Otomatik başlatma ayarlanamadı: " + ex.Message;
            return false;
        }
    }
}
