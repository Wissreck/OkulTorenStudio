namespace OkulTorenStudio.Core.Config;

public class AppSettings
{
    public int ThemeIndex { get; set; } = 0;
    public string RoleFilter { get; set; } = "All"; // All, Auditorium, Admin
    public bool MinimizeToTrayWhenBellActive { get; set; } = true;
    public string LastExportDirectory { get; set; } = string.Empty;
}

public static class AppSettingsStore
{
    public static string GetSettingsPath(string? dataDir = null)
    {
        var dir = string.IsNullOrWhiteSpace(dataDir) ? AppStoragePaths.GetDataDirectory() : Path.GetFullPath(dataDir);
        return Path.Combine(dir, "app_settings.json");
    }

    public static AppSettings Load(string? dataDir = null) =>
        AppStoragePaths.ReadJsonOrDefault(GetSettingsPath(dataDir), () => new AppSettings());

    public static void Save(AppSettings settings, string? dataDir = null) =>
        AppStoragePaths.WriteJsonAtomic(GetSettingsPath(dataDir), settings);
}
