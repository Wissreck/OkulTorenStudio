using System.Text;
using System.Text.Json;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.Config;

public static class AppStoragePaths
{
    internal static readonly string[] BackupConfigFiles =
    {
        "school_profile.json",
        "app_settings.json",
        "bell_schedule.json",
        "petitions.json",
        "recent_files.json"
    };

    public static string GetDataDirectory()
    {
        var envDir = Environment.GetEnvironmentVariable("OKULTOREN_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
        {
            var fullEnv = Path.GetFullPath(envDir.Trim());
            Directory.CreateDirectory(fullEnv);
            return fullEnv;
        }

        var baseDir = AppContext.BaseDirectory;
        var portableFlag = Path.Combine(baseDir, ".portable");
        var portableData = Path.Combine(baseDir, "data");
        if (File.Exists(portableFlag) || Directory.Exists(portableData))
        {
            var fullPortable = Path.GetFullPath(portableData);
            Directory.CreateDirectory(fullPortable);
            return fullPortable;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
        {
            appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        }

        var stdDir = Path.GetFullPath(Path.Combine(appData, "OkulTorenStudio"));
        Directory.CreateDirectory(stdDir);
        return stdDir;
    }

    public static bool IsPortableMode
    {
        get
        {
            var current = Path.GetFullPath(GetDataDirectory())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var baseFull = Path.GetFullPath(AppContext.BaseDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var portableData = Path.GetFullPath(Path.Combine(baseFull, "data"))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            var cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            return string.Equals(current, portableData, cmp)
                || current.StartsWith(baseFull + Path.DirectorySeparatorChar, cmp);
        }
    }

    public static string GetSoundsDirectory(string? dataDir = null)
    {
        var root = string.IsNullOrWhiteSpace(dataDir) ? GetDataDirectory() : Path.GetFullPath(dataDir);
        var dir = Path.Combine(root, "sounds");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string GetAutoSaveDirectory(string? dataDir = null)
    {
        var root = string.IsNullOrWhiteSpace(dataDir) ? GetDataDirectory() : Path.GetFullPath(dataDir);
        var dir = Path.Combine(root, "autosave");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static bool EnablePortableMode(out string targetDir, out string error)
    {
        error = string.Empty;
        var baseDir = Path.GetFullPath(AppContext.BaseDirectory);
        targetDir = Path.GetFullPath(Path.Combine(baseDir, "data"));

        try
        {
            var sourceDir = GetDataDirectory();
            Directory.CreateDirectory(targetDir);
            File.WriteAllText(
                Path.Combine(baseDir, ".portable"),
                "OkulTorenStudio Portable Data Mode\n",
                new UTF8Encoding(false));

            var cmp = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            if (!string.Equals(
                sourceDir.TrimEnd(Path.DirectorySeparatorChar),
                targetDir.TrimEnd(Path.DirectorySeparatorChar),
                cmp))
            {
                foreach (var fileName in BackupConfigFiles)
                {
                    var srcFile = Path.Combine(sourceDir, fileName);
                    var dstFile = Path.Combine(targetDir, fileName);
                    if (File.Exists(srcFile) && !File.Exists(dstFile))
                    {
                        File.Copy(srcFile, dstFile, overwrite: false);
                    }
                }

                var srcSounds = Path.Combine(sourceDir, "sounds");
                if (Directory.Exists(srcSounds))
                {
                    var dstSounds = Path.Combine(targetDir, "sounds");
                    Directory.CreateDirectory(dstSounds);
                    foreach (var file in Directory.GetFiles(srcSounds, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(srcSounds, file);
                        var dst = Path.Combine(dstSounds, rel);
                        var dstParent = Path.GetDirectoryName(dst);
                        if (!string.IsNullOrEmpty(dstParent)) Directory.CreateDirectory(dstParent);
                        if (!File.Exists(dst)) File.Copy(file, dst, overwrite: false);
                    }
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "Taşınabilir mod etkinleştirilemedi: " + ex.Message;
            return false;
        }
    }

    public static string ToPortablePath(string? filePath, string? dataDir = null)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return string.Empty;
        var trimmed = filePath.Trim();

        if (!Path.IsPathRooted(trimmed))
        {
            return trimmed.Replace('\\', '/');
        }

        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(dataDir) ? GetDataDirectory() : dataDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var full = Path.GetFullPath(trimmed);
        var rootPrefix = root + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (full.StartsWith(rootPrefix, cmp))
        {
            return Path.GetRelativePath(root, full).Replace('\\', '/');
        }

        return full;
    }

    public static string ResolveStoredPath(string? storedPath, string? dataDir = null)
    {
        if (string.IsNullOrWhiteSpace(storedPath)) return string.Empty;
        var trimmed = storedPath.Trim();

        if (Path.IsPathRooted(trimmed))
        {
            return trimmed;
        }

        var root = Path.GetFullPath(string.IsNullOrWhiteSpace(dataDir) ? GetDataDirectory() : dataDir);
        var normalized = trimmed
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(root, normalized));
    }

    public static void WriteJsonAtomic<T>(string path, T value)
    {
        var json = JsonSerializer.Serialize(value, StudioJsonOptions.Default);
        AtomicFileWriter.WriteTextAtomic(path, json);
    }

    public static T ReadJsonOrDefault<T>(string path, Func<T> fallback)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<T>(json, StudioJsonOptions.Default);
                if (parsed is not null) return parsed;
            }
        }
        catch (JsonException)
        {
            try
            {
                if (File.Exists(path))
                {
                    var backupPath = $"{path}.corrupt.{DateTime.Now:yyyyMMdd_HHmmss}";
                    File.Copy(path, backupPath, overwrite: true);
                }
            }
            catch
            {
            }
        }
        catch
        {
        }

        return fallback();
    }
}
