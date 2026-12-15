namespace OkulTorenStudio.Core.Config;

public class AppSettings
{
    public int ThemeIndex { get; set; } = 0;
    public string RoleFilter { get; set; } = "All"; // All, Auditorium, Admin
    public bool MinimizeToTrayWhenBellActive { get; set; } = true;
    public string LastExportDirectory { get; set; } = string.Empty;

    public bool FirstRunCompleted { get; set; } = false;
    public List<string>? EnabledModules { get; set; } = null; // null => all modules enabled
    public bool ShowThemeShowcaseOnHome { get; set; } = true;
    public bool ShowRecentFilesOnHome { get; set; } = true;
    public int AutoSaveIntervalSeconds { get; set; } = 60; // 0 = off, 30, 60, 120, 300
    public bool ConfirmUnsavedOnClose { get; set; } = true;
    public string StartupPage { get; set; } = "Home"; // "Home" or AppModuleId key
    public bool RememberWindowBounds { get; set; } = true;
    public int SavedWindowWidth { get; set; } = 0;
    public int SavedWindowHeight { get; set; } = 0;
    public bool CheckUpdatesOnStartup { get; set; } = true;
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    public AppSettings Clone() => new()
    {
        ThemeIndex = ThemeIndex,
        RoleFilter = RoleFilter,
        MinimizeToTrayWhenBellActive = MinimizeToTrayWhenBellActive,
        LastExportDirectory = LastExportDirectory,
        FirstRunCompleted = FirstRunCompleted,
        EnabledModules = EnabledModules is null ? null : new List<string>(EnabledModules),
        ShowThemeShowcaseOnHome = ShowThemeShowcaseOnHome,
        ShowRecentFilesOnHome = ShowRecentFilesOnHome,
        AutoSaveIntervalSeconds = AutoSaveIntervalSeconds,
        ConfirmUnsavedOnClose = ConfirmUnsavedOnClose,
        StartupPage = StartupPage,
        RememberWindowBounds = RememberWindowBounds,
        SavedWindowWidth = SavedWindowWidth,
        SavedWindowHeight = SavedWindowHeight,
        CheckUpdatesOnStartup = CheckUpdatesOnStartup,
        SkippedUpdateVersion = SkippedUpdateVersion
    };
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

    public static AppSettings ResetToDefaults(bool keepFirstRunCompleted = true, string? dataDir = null)
    {
        var fresh = new AppSettings { FirstRunCompleted = keepFirstRunCompleted };
        Save(fresh, dataDir);
        return fresh;
    }
}
