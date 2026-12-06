using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace OkulTorenStudio.App.Styling;

public enum AppTheme
{
    CleanLight = 0,
    DarkStudio,
    OceanSlate,
    WarmPaper
}

public static class ThemeManager
{
    public static AppTheme CurrentTheme { get; private set; } = AppTheme.CleanLight;

    public static string GetDisplayName(AppTheme theme) => theme switch
    {
        AppTheme.CleanLight => "Aydınlık Stüdyo",
        AppTheme.DarkStudio => "Gece Stüdyosu",
        AppTheme.OceanSlate => "Okyanus Arduvaz",
        AppTheme.WarmPaper => "Sıcak Kağıt",
        _ => "Aydınlık Stüdyo"
    };

    public static void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        var app = Application.Current;
        if (app is null) return;

        bool isDark = theme is AppTheme.DarkStudio or AppTheme.OceanSlate;
        app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var (windowBg, cardBg, border, accent, muted, text) = theme switch
        {
            AppTheme.DarkStudio => ("#0F172A", "#1E293B", "#334155", "#3B82F6", "#94A3B8", "#F8FAFC"),
            AppTheme.OceanSlate => ("#0B192C", "#132944", "#244369", "#0EA5E9", "#94B3D1", "#F1F5F9"),
            AppTheme.WarmPaper => ("#FBF8F3", "#FFFFFF", "#E6DEC8", "#D97706", "#78716C", "#1C1917"),
            _ => ("#F1F5F9", "#FFFFFF", "#E2E8F0", "#2563EB", "#64748B", "#0F172A")
        };

        app.Resources["WindowBgBrush"] = new SolidColorBrush(Color.Parse(windowBg));
        app.Resources["CardBgBrush"] = new SolidColorBrush(Color.Parse(cardBg));
        app.Resources["CardBorderBrush"] = new SolidColorBrush(Color.Parse(border));
        app.Resources["AccentBrush"] = new SolidColorBrush(Color.Parse(accent));
        app.Resources["MutedTextBrush"] = new SolidColorBrush(Color.Parse(muted));
        app.Resources["PrimaryTextBrush"] = new SolidColorBrush(Color.Parse(text));
    }
}
