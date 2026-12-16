using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Styling;

public enum AppTheme
{
    CleanLight = 0,
    DarkStudio,
    OceanSlate,
    WarmPaper,
    IndigoHour,
    KyotoDusk,
    AuroraField,
    FujiMorning,
    ShrineGate,
    ClassicAcademic,
    VibrantStudent,
    CalmFocused,
    EnergeticCreative,
    PrestigiousTradition
}

public static class ThemeManager
{
    public static AppTheme CurrentTheme { get; private set; } = AppTheme.CleanLight;

    public static int MaxThemeIndex => (int)AppTheme.PrestigiousTradition;

    public static event Action<AppTheme>? ThemeChanged;

    public static string GetDisplayName(AppTheme theme) => theme switch
    {
        AppTheme.CleanLight => "Aydınlık Stüdyo",
        AppTheme.DarkStudio => "Gece Stüdyosu",
        AppTheme.OceanSlate => "Okyanus Arduvaz",
        AppTheme.WarmPaper => "Sıcak Kağıt",
        AppTheme.IndigoHour => "Indigo Hour (Dokulu)",
        AppTheme.KyotoDusk => "Kyoto Dusk (Dokulu)",
        AppTheme.AuroraField => "Aurora Field (Dokulu)",
        AppTheme.FujiMorning => "Fuji Morning (Dokulu)",
        AppTheme.ShrineGate => "Shrine Gate (Dokulu)",
        AppTheme.ClassicAcademic => "Klasik Akademik & Güven",
        AppTheme.VibrantStudent => "Canlı & Genç Öğrenci",
        AppTheme.CalmFocused => "Sakin, Dengeli & Odaklanmış",
        AppTheme.EnergeticCreative => "Enerjik & Yaratıcı Eğitim",
        AppTheme.PrestigiousTradition => "Prestijli & Akademik Gelenek",
        _ => "Aydınlık Stüdyo"
    };

    public static TexturedGradientPreset GetGradientPreset(AppTheme theme) => theme switch
    {
        AppTheme.IndigoHour => TexturedGradientPreset.IndigoHour,
        AppTheme.KyotoDusk => TexturedGradientPreset.KyotoDusk,
        AppTheme.AuroraField => TexturedGradientPreset.AuroraField,
        AppTheme.FujiMorning => TexturedGradientPreset.FujiMorning,
        AppTheme.ShrineGate => TexturedGradientPreset.ShrineGate,
        _ => TexturedGradientPreset.None
    };

    private static readonly Dictionary<(AppTheme Theme, bool Dark), LoaderColorPalette> LoaderPaletteCache = CreateLoaderPaletteCache();

    private static Dictionary<(AppTheme Theme, bool Dark), LoaderColorPalette> CreateLoaderPaletteCache()
    {
        var map = new Dictionary<(AppTheme Theme, bool Dark), LoaderColorPalette>(32);
        foreach (AppTheme t in Enum.GetValues<AppTheme>())
        {
            map[(t, false)] = BuildLoaderPalette(t, false);
            map[(t, true)] = BuildLoaderPalette(t, true);
        }
        return map;
    }

    private static LoaderColorPalette BuildLoaderPalette(AppTheme theme, bool onDarkBackdrop) => theme switch
    {
        AppTheme.IndigoHour => LoaderColorPalette.IndigoHour,
        AppTheme.KyotoDusk => LoaderColorPalette.KyotoDusk,
        AppTheme.AuroraField => LoaderColorPalette.AuroraField,
        AppTheme.FujiMorning => onDarkBackdrop ? LoaderColorPalette.FujiMorningDark : LoaderColorPalette.FujiMorning,
        AppTheme.ShrineGate => LoaderColorPalette.ShrineGate,
        AppTheme.DarkStudio => new LoaderColorPalette("Gece Stüdyosu", "#EFF6FF", "#60A5FA", "#2563EB", "#0B1120"),
        AppTheme.OceanSlate => new LoaderColorPalette("Okyanus Arduvaz", "#E0F2FE", "#38BDF8", "#0284C7", "#091526"),
        AppTheme.WarmPaper => onDarkBackdrop
            ? LoaderColorPalette.WarmEmber
            : new LoaderColorPalette("Sıcak Kağıt", "#78350F", "#D97706", "#F59E0B", "#FAF6EE"),
        AppTheme.ClassicAcademic => onDarkBackdrop
            ? new LoaderColorPalette("Klasik Akademik & Güven", "#FEF3C7", "#3B82F6", "#1E3A8A", "#0F172A")
            : new LoaderColorPalette("Klasik Akademik & Güven", "#1E3A8A", "#3B82F6", "#F59E0B", "#F1F5F9"),
        AppTheme.VibrantStudent => onDarkBackdrop
            ? new LoaderColorPalette("Canlı & Genç Öğrenci", "#E0F2FE", "#06B6D4", "#4F46E5", "#1E1B4B")
            : new LoaderColorPalette("Canlı & Genç Öğrenci", "#4F46E5", "#06B6D4", "#F97316", "#F0F9FF"),
        AppTheme.CalmFocused => onDarkBackdrop
            ? new LoaderColorPalette("Sakin, Dengeli & Odaklanmış", "#D1FAE5", "#10B981", "#0D9488", "#111827")
            : new LoaderColorPalette("Sakin, Dengeli & Odaklanmış", "#0D9488", "#10B981", "#F59E0B", "#F8FAFC"),
        AppTheme.EnergeticCreative => onDarkBackdrop
            ? new LoaderColorPalette("Enerjik & Yaratıcı Eğitim", "#FCE7F3", "#EC4899", "#6366F1", "#18181B")
            : new LoaderColorPalette("Enerjik & Yaratıcı Eğitim", "#6366F1", "#EC4899", "#EAB308", "#FAFAF9"),
        AppTheme.PrestigiousTradition => onDarkBackdrop
            ? new LoaderColorPalette("Prestijli & Akademik Gelenek", "#FEF3C7", "#B45309", "#881337", "#27272A")
            : new LoaderColorPalette("Prestijli & Akademik Gelenek", "#881337", "#B45309", "#059669", "#FFFDF5"),
        _ => onDarkBackdrop
            ? new LoaderColorPalette("Aydınlık Stüdyo", "#EFF6FF", "#60A5FA", "#2563EB", "#0F172A")
            : new LoaderColorPalette("Aydınlık Stüdyo", "#1E3A8A", "#2563EB", "#60A5FA", "#F1F5F9")
    };

    public static LoaderColorPalette GetActiveLoaderPalette(AppTheme theme, bool onDarkBackdrop = false) =>
        LoaderPaletteCache.TryGetValue((theme, onDarkBackdrop), out var cached)
            ? cached
            : LoaderPaletteCache[(AppTheme.CleanLight, onDarkBackdrop)];

    public static void ApplyTheme(AppTheme theme)
    {
        CurrentTheme = theme;
        var app = Application.Current;
        if (app is null) return;

        var gradPreset = GetGradientPreset(theme);
        bool isDark = theme is AppTheme.DarkStudio or AppTheme.OceanSlate
            or AppTheme.IndigoHour or AppTheme.KyotoDusk or AppTheme.AuroraField or AppTheme.ShrineGate;
        app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var (windowBg, surfaceAlt, cardBg, border, accent, muted, text, railBg) = theme switch
        {
            AppTheme.DarkStudio => ("#0B1120", "#162033", "#1E293B", "#334155", "#3B82F6", "#94A3B8", "#F8FAFC", "#0F172A"),
            AppTheme.OceanSlate => ("#091526", "#102238", "#162F4D", "#25466E", "#0EA5E9", "#94B3D1", "#F1F5F9", "#0D1E33"),
            AppTheme.WarmPaper => ("#FAF6EE", "#F3EDE0", "#FFFFFF", "#E5DCC8", "#D97706", "#78716C", "#1C1917", "#F5EFE4"),
            AppTheme.IndigoHour => ("#23284F", "#CC191C3B", "#DE212448", "#669E88B5", "#7C5CBF", "#E2D4EC", "#FAF7FC", "#EB1A1D3D"),
            AppTheme.KyotoDusk => ("#0A1432", "#CC0D1B40", "#DE122452", "#666E89AE", "#D9621C", "#D4DFEE", "#F8FAFC", "#EB0B1738"),
            AppTheme.AuroraField => ("#0E2816", "#CC11301C", "#DE153B23", "#668FC59B", "#2E8555", "#CCE6D4", "#F4FBF6", "#EB0E2717"),
            AppTheme.FujiMorning => ("#F4EAE2", "#E6EFE3DA", "#EBFCF8F5", "#998B7F8D", "#3E5079", "#475569", "#1E293B", "#F2F7EFE9"),
            AppTheme.ShrineGate => ("#10121E", "#CC1C121D", "#DE251724", "#66C57B71", "#A8323B", "#E6CFCB", "#FAF6F5", "#EB150F1A"),
            AppTheme.ClassicAcademic => ("#F1F5F9", "#E2E8F0", "#FFFFFF", "#CBD5E1", "#1E3A8A", "#475569", "#0F172A", "#FFFFFF"),
            AppTheme.VibrantStudent => ("#F0F9FF", "#E0F2FE", "#FFFFFF", "#BAE6FD", "#4F46E5", "#4338CA", "#1E1B4B", "#F8FCFF"),
            AppTheme.CalmFocused => ("#F8FAFC", "#ECFDF5", "#FFFFFF", "#CBD5E1", "#0D9488", "#4B5563", "#111827", "#FFFFFF"),
            AppTheme.EnergeticCreative => ("#FAFAF9", "#F5F3FF", "#FFFFFF", "#E7E5E4", "#6366F1", "#52525B", "#18181B", "#FFFFFF"),
            AppTheme.PrestigiousTradition => ("#FFFDF5", "#F7F1E3", "#FFFFFF", "#E7DFCE", "#881337", "#57534E", "#27272A", "#FFFBF0"),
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

        var accentSoft = Color.FromArgb((byte)(isDark ? 56 : 28), accentColor.R, accentColor.G, accentColor.B);
        var selectedBg = Color.FromArgb((byte)(isDark ? 72 : 34), accentColor.R, accentColor.G, accentColor.B);
        var selectedBorder = Color.FromArgb((byte)(isDark ? 175 : 135), accentColor.R, accentColor.G, accentColor.B);
        var hoverBg = Color.FromArgb((byte)(isDark ? 36 : 18), accentColor.R, accentColor.G, accentColor.B);
        Color inputBg;
        if (isDark)
        {
            var darkInputBlend = Blend(Color.FromArgb(255, cardColor.R, cardColor.G, cardColor.B), winColor, 0.35);
            inputBg = Color.FromArgb(228, darkInputBlend.R, darkInputBlend.G, darkInputBlend.B);
        }
        else
        {
            inputBg = gradPreset != TexturedGradientPreset.None ? Color.FromArgb(245, 252, 248, 245) : Colors.White;
        }

        var successColor = Color.Parse(isDark ? "#22C55E" : "#16A34A");
        var warningColor = Color.Parse(isDark ? "#F59E0B" : "#D97706");
        var dangerColor = Color.Parse(isDark ? "#EF4444" : "#DC2626");

        var res = app.Resources;
        if (gradPreset != TexturedGradientPreset.None)
        {
            var def = GradientThemePalettes.Get(gradPreset);
            res["WindowBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse(def.Stops[0]), 0.00),
                    new GradientStop(Color.Parse(def.Stops[1]), 0.25),
                    new GradientStop(Color.Parse(def.Stops[2]), 0.50),
                    new GradientStop(Color.Parse(def.Stops[3]), 0.75),
                    new GradientStop(Color.Parse(def.Stops[4]), 1.00)
                }
            };
        }
        else
        {
            res["WindowBgBrush"] = new SolidColorBrush(winColor);
        }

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

        ThemeChanged?.Invoke(theme);
    }

    private static Color Blend(Color a, Color b, double t)
    {
        byte r = (byte)Math.Clamp(Math.Round(a.R + (b.R - a.R) * t), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(a.G + (b.G - a.G) * t), 0, 255);
        byte bl = (byte)Math.Clamp(Math.Round(a.B + (b.B - a.B) * t), 0, 255);
        return Color.FromArgb(255, r, g, bl);
    }
}
