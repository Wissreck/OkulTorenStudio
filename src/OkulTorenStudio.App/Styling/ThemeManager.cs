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

        var (windowBg, surfaceAlt, cardBg, border, accent, muted, text, railBg) = theme switch
        {
            AppTheme.DarkStudio => ("#0B1120", "#162033", "#1E293B", "#334155", "#3B82F6", "#94A3B8", "#F8FAFC", "#0F172A"),
            AppTheme.OceanSlate => ("#091526", "#102238", "#162F4D", "#25466E", "#0EA5E9", "#94B3D1", "#F1F5F9", "#0D1E33"),
            AppTheme.WarmPaper => ("#FAF6EE", "#F3EDE0", "#FFFFFF", "#E5DCC8", "#D97706", "#78716C", "#1C1917", "#F5EFE4"),
            _ => ("#F1F5F9", "#E9EFF6", "#FFFFFF", "#DCE4EE", "#2563EB", "#64748B", "#0F172A", "#FFFFFF")
        };

        var winColor = Color.Parse(windowBg);
        var altColor = Color.Parse(surfaceAlt);
        var cardColor = Color.Parse(cardBg);
        var borderColor = Color.Parse(border);
        var accentColor = Color.Parse(accent);
        var mutedColor = Color.Parse(muted);
        var textColor = Color.Parse(text);
        var railColor = Color.Parse(railBg);

        var accentLight1 = Blend(accentColor, Colors.White, 0.18);
        var accentLight2 = Blend(accentColor, Colors.White, 0.36);
        var accentLight3 = Blend(accentColor, Colors.White, 0.56);
        var accentDark1 = Blend(accentColor, Colors.Black, 0.16);
        var accentDark2 = Blend(accentColor, Colors.Black, 0.32);
        var accentDark3 = Blend(accentColor, Colors.Black, 0.48);

        var accentSoft = Color.FromArgb((byte)(isDark ? 48 : 26), accentColor.R, accentColor.G, accentColor.B);
        var selectedBg = Color.FromArgb((byte)(isDark ? 64 : 30), accentColor.R, accentColor.G, accentColor.B);
        var selectedBorder = Color.FromArgb((byte)(isDark ? 160 : 125), accentColor.R, accentColor.G, accentColor.B);
        var hoverBg = Color.FromArgb((byte)(isDark ? 28 : 16), accentColor.R, accentColor.G, accentColor.B);
        var inputBg = isDark ? Blend(cardColor, winColor, 0.35) : Colors.White;

        var successColor = Color.Parse(isDark ? "#22C55E" : "#16A34A");
        var warningColor = Color.Parse(isDark ? "#F59E0B" : "#D97706");
        var dangerColor = Color.Parse(isDark ? "#EF4444" : "#DC2626");

        var res = app.Resources;
        res["WindowBgBrush"] = new SolidColorBrush(winColor);
        res["SurfaceAltBrush"] = new SolidColorBrush(altColor);
        res["CardBgBrush"] = new SolidColorBrush(cardColor);
        res["CardBorderBrush"] = new SolidColorBrush(borderColor);
        res["AccentBrush"] = new SolidColorBrush(accentColor);
        res["AccentHoverBrush"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["AccentPressedBrush"] = new SolidColorBrush(accentDark2);
        res["AccentSoftBrush"] = new SolidColorBrush(accentSoft);
        res["MutedTextBrush"] = new SolidColorBrush(mutedColor);
        res["PrimaryTextBrush"] = new SolidColorBrush(textColor);
        res["RailBgBrush"] = new SolidColorBrush(railColor);
        res["InputBgBrush"] = new SolidColorBrush(inputBg);
        res["SelectedItemBgBrush"] = new SolidColorBrush(selectedBg);
        res["SelectedItemBorderBrush"] = new SolidColorBrush(selectedBorder);
        res["HoverItemBgBrush"] = new SolidColorBrush(hoverBg);
        res["SuccessBrush"] = new SolidColorBrush(successColor);
        res["SuccessSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 42 : 24), successColor.R, successColor.G, successColor.B));
        res["WarningBrush"] = new SolidColorBrush(warningColor);
        res["WarningSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 42 : 24), warningColor.R, warningColor.G, warningColor.B));
        res["DangerBrush"] = new SolidColorBrush(dangerColor);
        res["DangerSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 42 : 24), dangerColor.R, dangerColor.G, dangerColor.B));

        // Override Avalonia Fluent default purple accent colors across all controls
        res["SystemAccentColor"] = accentColor;
        res["SystemAccentColorLight1"] = accentLight1;
        res["SystemAccentColorLight2"] = accentLight2;
        res["SystemAccentColorLight3"] = accentLight3;
        res["SystemAccentColorDark1"] = accentDark1;
        res["SystemAccentColorDark2"] = accentDark2;
        res["SystemAccentColorDark3"] = accentDark3;

        res["SystemControlHighlightAccentBrush"] = new SolidColorBrush(accentColor);
        res["SystemControlHighlightListAccentLowBrush"] = new SolidColorBrush(selectedBg);
        res["SystemControlHighlightListAccentMediumBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 88 : 48), accentColor.R, accentColor.G, accentColor.B));
        res["SystemControlHighlightListAccentHighBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 120 : 72), accentColor.R, accentColor.G, accentColor.B));
        res["AccentButtonBackground"] = new SolidColorBrush(accentColor);
        res["AccentButtonBackgroundPointerOver"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["AccentButtonBackgroundPressed"] = new SolidColorBrush(accentDark2);
        res["ToggleSwitchFillOn"] = new SolidColorBrush(accentColor);
        res["ToggleSwitchFillOnPointerOver"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["ToggleSwitchFillOnPressed"] = new SolidColorBrush(accentDark2);
        res["ToggleSwitchStrokeOn"] = new SolidColorBrush(accentColor);
        res["CheckBoxCheckBackgroundFillChecked"] = new SolidColorBrush(accentColor);
        res["CheckBoxCheckBackgroundFillCheckedPointerOver"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["CheckBoxCheckBackgroundStrokeChecked"] = new SolidColorBrush(accentColor);
        res["TextControlBorderBrushFocused"] = new SolidColorBrush(accentColor);
        res["ComboBoxBorderBrushFocused"] = new SolidColorBrush(accentColor);
        res["SliderTrackValueFill"] = new SolidColorBrush(accentColor);
        res["SliderTrackValueFillPointerOver"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["SliderThumbBackground"] = new SolidColorBrush(accentColor);
        res["SliderThumbBackgroundPointerOver"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["TabItemHeaderSelectedPipeFill"] = new SolidColorBrush(accentColor);
    }

    private static Color Blend(Color a, Color b, double t)
    {
        byte r = (byte)Math.Clamp(Math.Round(a.R + (b.R - a.R) * t), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(a.G + (b.G - a.G) * t), 0, 255);
        byte bl = (byte)Math.Clamp(Math.Round(a.B + (b.B - a.B) * t), 0, 255);
        return Color.FromArgb(255, r, g, bl);
    }
}
