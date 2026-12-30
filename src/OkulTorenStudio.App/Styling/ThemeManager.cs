using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Styling;

public enum AppTheme
{
    CleanLight = 0,   // Aydınlık #1
    DarkStudio = 1,   // Gece #1
    OceanSlate = 2,   // Gece #2
    WarmPaper = 3,    // Aydınlık #2
    IndigoHour = 4,   // Dokulu Gradient #1
    KyotoDusk = 5,    // Dokulu Gradient #2
    AuroraField = 6,  // Dokulu Gradient #3
    FujiMorning = 7,  // Dokulu Gradient #4
    ShrineGate = 8    // Dokulu Gradient #5
}

public enum ThemeCategory
{
    Light = 0,
    Dark = 1,
    TexturedGradient = 2
}

public sealed record ThemeDescriptor(
    AppTheme Theme,
    string DisplayName,
    ThemeCategory Category,
    string Subtitle,
    string PreviewBgHex,
    string PreviewSurfaceHex,
    string PreviewAccentHex,
    string? PreviewBgEndHex,
    bool IsDark);

internal sealed record ThemePalette(
    bool IsDark,
    string WindowBg,
    string ChromeBg,
    string SurfaceAlt,
    string CardBg,
    string SurfaceElevated,
    string TabActiveBg,
    string Border,
    string Divider,
    string Accent,
    string Muted,
    string Text,
    string RailBg,
    string InputBg,
    string TableHeaderBg,
    string TableHeaderFg,
    string CellBg,
    string CellAltBg,
    string CellBorder,
    string CellOpenBg,
    string CellOpenFg,
    string CellClosedBg,
    string CellClosedFg,
    string Success,
    string Warning,
    string Danger);

public static class ThemeManager
{
    public static AppTheme CurrentTheme { get; private set; } = AppTheme.CleanLight;

    public static int MaxThemeIndex => (int)AppTheme.ShrineGate;

    public static event Action<AppTheme>? ThemeChanged;

    public static int NormalizeThemeIndex(int index) =>
        (index >= 0 && index <= MaxThemeIndex) ? index : 0;

    public static IReadOnlyList<ThemeDescriptor> AllThemes { get; } = new ThemeDescriptor[]
    {
        // 2 Aydınlık Tema
        new(
            AppTheme.CleanLight,
            "Aydınlık Stüdyo",
            ThemeCategory.Light,
            "Ferah arduvaz yüzeyler, net kurumsal mavi vurgu",
            "#F3F6FA", "#FFFFFF", "#1D4ED8", null, IsDark: false),
        new(
            AppTheme.WarmPaper,
            "Sıcak Kağıt",
            ThemeCategory.Light,
            "Uzun okuma ve planlama için göz yormayan krem ton",
            "#F6F2EA", "#FFFDF9", "#B45309", null, IsDark: false),

        // 2 Gece Tema
        new(
            AppTheme.DarkStudio,
            "Gece Stüdyosu",
            ThemeCategory.Dark,
            "Konferans salonu ve gece kullanımı için düşük parlama",
            "#0C111C", "#162033", "#2563EB", null, IsDark: true),
        new(
            AppTheme.OceanSlate,
            "Okyanus Arduvaz",
            ThemeCategory.Dark,
            "Derin petrol-lacivert yüzeyler ve camgöbeği vurgu",
            "#07131D", "#11273A", "#0369A1", null, IsDark: true),

        // 5 Dokulu Gradient Tema
        new(
            AppTheme.IndigoHour,
            "Indigo Hour",
            ThemeCategory.TexturedGradient,
            "Diyagonal tarama dokulu gece moru-şeftali geçiş",
            "#23284F", "#252950", "#6D4FC2", "#F4C99E", IsDark: true),
        new(
            AppTheme.KyotoDusk,
            "Kyoto Dusk",
            ThemeCategory.TexturedGradient,
            "Izgara dokulu lacivert-bakır akşam geçişi",
            "#0A1432", "#13264D", "#C25114", "#E6631C", IsDark: true),
        new(
            AppTheme.AuroraField,
            "Aurora Field",
            ThemeCategory.TexturedGradient,
            "Nokta-matris dokulu derin zümrüt-mavi geçiş",
            "#0E2816", "#163B24", "#1E7F4F", "#7594D6", IsDark: true),
        new(
            AppTheme.FujiMorning,
            "Fuji Morning",
            ThemeCategory.TexturedGradient,
            "Kontur çizgili yumuşak sabah krem-arduvaz geçiş",
            "#F4EAE2", "#FCF9F6", "#3E5079", "#7989A7", IsDark: false),
        new(
            AppTheme.ShrineGate,
            "Shrine Gate",
            ThemeCategory.TexturedGradient,
            "İnce tarama çizgili bordo-gece laciverti geçiş",
            "#10121E", "#281926", "#B53841", "#7C2D32", IsDark: true)
    };

    public static string GetDisplayName(AppTheme theme) =>
        AllThemes.FirstOrDefault(t => t.Theme == theme)?.DisplayName ?? "Aydınlık Stüdyo";

    public static string GetCategoryTitle(ThemeCategory category) => category switch
    {
        ThemeCategory.Light => "Aydınlık Temalar (2)",
        ThemeCategory.Dark => "Gece Temaları (2)",
        ThemeCategory.TexturedGradient => "Dokulu Gradient Temalar (5)",
        _ => "Temalar"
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
        var map = new Dictionary<(AppTheme Theme, bool Dark), LoaderColorPalette>(20);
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
        AppTheme.DarkStudio => new LoaderColorPalette("Gece Stüdyosu", "#EFF6FF", "#60A5FA", "#2563EB", "#0C111C"),
        AppTheme.OceanSlate => new LoaderColorPalette("Okyanus Arduvaz", "#E0F2FE", "#38BDF8", "#0284C7", "#07131D"),
        AppTheme.WarmPaper => onDarkBackdrop
            ? LoaderColorPalette.WarmEmber
            : new LoaderColorPalette("Sıcak Kağıt", "#78350F", "#B45309", "#D97706", "#F6F2EA"),
        _ => onDarkBackdrop
            ? new LoaderColorPalette("Aydınlık Stüdyo", "#EFF6FF", "#60A5FA", "#1D4ED8", "#0C111C")
            : new LoaderColorPalette("Aydınlık Stüdyo", "#1E3A8A", "#1D4ED8", "#60A5FA", "#F3F6FA")
    };

    public static LoaderColorPalette GetActiveLoaderPalette(AppTheme theme, bool onDarkBackdrop = false) =>
        LoaderPaletteCache.TryGetValue((theme, onDarkBackdrop), out var cached)
            ? cached
            : LoaderPaletteCache[(AppTheme.CleanLight, onDarkBackdrop)];

    private static ThemePalette GetPalette(AppTheme theme) => theme switch
    {
        AppTheme.WarmPaper => new ThemePalette(
            IsDark: false,
            WindowBg: "#F6F2EA",
            ChromeBg: "#ECE5D8",
            SurfaceAlt: "#EFE9DD",
            CardBg: "#FFFDF9",
            SurfaceElevated: "#FFFFFF",
            TabActiveBg: "#F6F2EA",
            Border: "#DDD4C3",
            Divider: "#E6DEC9",
            Accent: "#B45309",
            Muted: "#665C50",
            Text: "#1F1B16",
            RailBg: "#FAF7F0",
            InputBg: "#FFFFFF",
            TableHeaderBg: "#2E261E",
            TableHeaderFg: "#FAF7F0",
            CellBg: "#FFFDF9",
            CellAltBg: "#F5EFE4",
            CellBorder: "#DFD5C3",
            CellOpenBg: "#EEF6EE",
            CellOpenFg: "#1B5E20",
            CellClosedBg: "#FDECEC",
            CellClosedFg: "#991B1B",
            Success: "#15803D",
            Warning: "#B45309",
            Danger: "#B91C1C"),

        AppTheme.DarkStudio => new ThemePalette(
            IsDark: true,
            WindowBg: "#0C111C",
            ChromeBg: "#090D16",
            SurfaceAlt: "#121A2A",
            CardBg: "#162033",
            SurfaceElevated: "#1C2940",
            TabActiveBg: "#0C111C",
            Border: "#26354F",
            Divider: "#1F2D45",
            Accent: "#2563EB",
            Muted: "#94A3B8",
            Text: "#F1F5F9",
            RailBg: "#0F1624",
            InputBg: "#101828",
            TableHeaderBg: "#1E2F4D",
            TableHeaderFg: "#F1F5F9",
            CellBg: "#162033",
            CellAltBg: "#131C2D",
            CellBorder: "#26354F",
            CellOpenBg: "#122B22",
            CellOpenFg: "#6EE7B7",
            CellClosedBg: "#311820",
            CellClosedFg: "#FCA5A5",
            Success: "#22C55E",
            Warning: "#F59E0B",
            Danger: "#EF4444"),

        AppTheme.OceanSlate => new ThemePalette(
            IsDark: true,
            WindowBg: "#07131D",
            ChromeBg: "#050E16",
            SurfaceAlt: "#0D1F2E",
            CardBg: "#11273A",
            SurfaceElevated: "#173249",
            TabActiveBg: "#07131D",
            Border: "#21445E",
            Divider: "#19364C",
            Accent: "#0369A1",
            Muted: "#8EB0CA",
            Text: "#EDF6FC",
            RailBg: "#0A1A28",
            InputBg: "#0B1D2C",
            TableHeaderBg: "#163854",
            TableHeaderFg: "#EDF6FC",
            CellBg: "#11273A",
            CellAltBg: "#0E2131",
            CellBorder: "#21445E",
            CellOpenBg: "#0E2C28",
            CellOpenFg: "#5EEAD4",
            CellClosedBg: "#301A24",
            CellClosedFg: "#FDA4AF",
            Success: "#22C55E",
            Warning: "#F59E0B",
            Danger: "#EF4444"),

        AppTheme.IndigoHour => new ThemePalette(
            IsDark: true,
            WindowBg: "#1E2244",
            ChromeBg: "#EE141733",
            SurfaceAlt: "#DC191D3D",
            CardBg: "#E622264B",
            SurfaceElevated: "#F02B305C",
            TabActiveBg: "#E6202448",
            Border: "#789882BE",
            Divider: "#528E7AB5",
            Accent: "#6D4FC2",
            Muted: "#D4CBE6",
            Text: "#FAF8FD",
            RailBg: "#F0181B38",
            InputBg: "#EB171A36",
            TableHeaderBg: "#F0313468",
            TableHeaderFg: "#FAF8FD",
            CellBg: "#E0202448",
            CellAltBg: "#E01B1E3E",
            CellBorder: "#669882BE",
            CellOpenBg: "#D817362A",
            CellOpenFg: "#86EFAC",
            CellClosedBg: "#D83B1F2C",
            CellClosedFg: "#FCA5A5",
            Success: "#34D399",
            Warning: "#FBBF24",
            Danger: "#F87171"),

        AppTheme.KyotoDusk => new ThemePalette(
            IsDark: true,
            WindowBg: "#0A1432",
            ChromeBg: "#F0070F27",
            SurfaceAlt: "#DD0C1A3C",
            CardBg: "#E612244B",
            SurfaceElevated: "#F01A315E",
            TabActiveBg: "#E6102044",
            Border: "#7A7090BC",
            Divider: "#526382AD",
            Accent: "#C25114",
            Muted: "#CED9EB",
            Text: "#F8FAFC",
            RailBg: "#F00A1633",
            InputBg: "#EB0B1836",
            TableHeaderBg: "#F21E3A6E",
            TableHeaderFg: "#F8FAFC",
            CellBg: "#E0112246",
            CellAltBg: "#E00E1C3C",
            CellBorder: "#667090BC",
            CellOpenBg: "#D813322A",
            CellOpenFg: "#86EFAC",
            CellClosedBg: "#D83A1C24",
            CellClosedFg: "#FCA5A5",
            Success: "#34D399",
            Warning: "#FBBF24",
            Danger: "#F87171"),

        AppTheme.AuroraField => new ThemePalette(
            IsDark: true,
            WindowBg: "#0E2816",
            ChromeBg: "#F0091C10",
            SurfaceAlt: "#DD102D1A",
            CardBg: "#E6153A23",
            SurfaceElevated: "#F01C4B2E",
            TabActiveBg: "#E612331E",
            Border: "#7885C496",
            Divider: "#5278B388",
            Accent: "#1E7F4F",
            Muted: "#C7E3D1",
            Text: "#F3FCF6",
            RailBg: "#F00C2314",
            InputBg: "#EB0D2616",
            TableHeaderBg: "#F21E4D31",
            TableHeaderFg: "#F3FCF6",
            CellBg: "#E0143621",
            CellAltBg: "#E0102C1B",
            CellBorder: "#6685C496",
            CellOpenBg: "#D81A452C",
            CellOpenFg: "#A7F3D0",
            CellClosedBg: "#D83A1E24",
            CellClosedFg: "#FCA5A5",
            Success: "#4ADE80",
            Warning: "#FBBF24",
            Danger: "#F87171"),

        AppTheme.FujiMorning => new ThemePalette(
            IsDark: false,
            WindowBg: "#F4EAE2",
            ChromeBg: "#F0ECE0D7",
            SurfaceAlt: "#E8F0E6DD",
            CardBg: "#F2FCF9F6",
            SurfaceElevated: "#FAFFFFFF",
            TabActiveBg: "#F5FBF8F4",
            Border: "#A69E929E",
            Divider: "#808F8490",
            Accent: "#3E5079",
            Muted: "#4D5A6E",
            Text: "#1E293B",
            RailBg: "#F2F5EEE8",
            InputBg: "#FAFFFFFF",
            TableHeaderBg: "#334366",
            TableHeaderFg: "#F8FAFC",
            CellBg: "#F0FCF9F6",
            CellAltBg: "#ECEFE7E0",
            CellBorder: "#8CA69BA5",
            CellOpenBg: "#E6E8F6EC",
            CellOpenFg: "#14532D",
            CellClosedBg: "#E8FDE8E8",
            CellClosedFg: "#991B1B",
            Success: "#15803D",
            Warning: "#B45309",
            Danger: "#B91C1C"),

        AppTheme.ShrineGate => new ThemePalette(
            IsDark: true,
            WindowBg: "#10121E",
            ChromeBg: "#F00C0D16",
            SurfaceAlt: "#DD1A111B",
            CardBg: "#E6261824",
            SurfaceElevated: "#F0332030",
            TabActiveBg: "#E6211520",
            Border: "#7AC48078",
            Divider: "#52B07069",
            Accent: "#B53841",
            Muted: "#E5CFD0",
            Text: "#FAF6F6",
            RailBg: "#F0140E17",
            InputBg: "#EB19111A",
            TableHeaderBg: "#F244212B",
            TableHeaderFg: "#FAF6F6",
            CellBg: "#E0241622",
            CellAltBg: "#E01D121B",
            CellBorder: "#66C48078",
            CellOpenBg: "#D8163226",
            CellOpenFg: "#86EFAC",
            CellClosedBg: "#D8421B22",
            CellClosedFg: "#FCA5A5",
            Success: "#34D399",
            Warning: "#FBBF24",
            Danger: "#F87171"),

        _ => new ThemePalette( // CleanLight
            IsDark: false,
            WindowBg: "#F3F6FA",
            ChromeBg: "#E9EEF5",
            SurfaceAlt: "#EEF2F7",
            CardBg: "#FFFFFF",
            SurfaceElevated: "#FFFFFF",
            TabActiveBg: "#F3F6FA",
            Border: "#D8E1EC",
            Divider: "#E2E8F0",
            Accent: "#1D4ED8",
            Muted: "#52627A",
            Text: "#0F172A",
            RailBg: "#F8FAFC",
            InputBg: "#FFFFFF",
            TableHeaderBg: "#1E3254",
            TableHeaderFg: "#F8FAFC",
            CellBg: "#FFFFFF",
            CellAltBg: "#F4F7FB",
            CellBorder: "#DCE4EE",
            CellOpenBg: "#ECFDF5",
            CellOpenFg: "#065F46",
            CellClosedBg: "#FEF2F2",
            CellClosedFg: "#991B1B",
            Success: "#15803D",
            Warning: "#B45309",
            Danger: "#B91C1C")
    };

    public static void ApplyTheme(AppTheme theme)
    {
        var normalized = (AppTheme)NormalizeThemeIndex((int)theme);
        CurrentTheme = normalized;
        var app = Application.Current;
        if (app is null) return;

        var gradPreset = GetGradientPreset(normalized);
        var p = GetPalette(normalized);
        bool isDark = p.IsDark;
        app.RequestedThemeVariant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;

        var winColor = Color.Parse(p.WindowBg);
        var chromeColor = Color.Parse(p.ChromeBg);
        var altColor = Color.Parse(p.SurfaceAlt);
        var cardColor = Color.Parse(p.CardBg);
        var elevatedColor = Color.Parse(p.SurfaceElevated);
        var tabActiveColor = Color.Parse(p.TabActiveBg);
        var borderColor = Color.Parse(p.Border);
        var dividerColor = Color.Parse(p.Divider);
        var accentColor = Color.Parse(p.Accent);
        var mutedColor = Color.Parse(p.Muted);
        var textColor = Color.Parse(p.Text);
        var railColor = Color.Parse(p.RailBg);
        var inputColor = Color.Parse(p.InputBg);

        var successColor = Color.Parse(p.Success);
        var warningColor = Color.Parse(p.Warning);
        var dangerColor = Color.Parse(p.Danger);

        var accentLight1 = Blend(accentColor, Colors.White, 0.16);
        var accentLight2 = Blend(accentColor, Colors.White, 0.34);
        var accentLight3 = Blend(accentColor, Colors.White, 0.54);
        var accentDark1 = Blend(accentColor, Colors.Black, 0.15);
        var accentDark2 = Blend(accentColor, Colors.Black, 0.30);
        var accentDark3 = Blend(accentColor, Colors.Black, 0.46);

        var accentSoft = Color.FromArgb((byte)(isDark ? 54 : 24), accentColor.R, accentColor.G, accentColor.B);
        var selectedBg = Color.FromArgb((byte)(isDark ? 72 : 30), accentColor.R, accentColor.G, accentColor.B);
        var selectedBorder = Color.FromArgb((byte)(isDark ? 180 : 120), accentColor.R, accentColor.G, accentColor.B);
        var hoverBg = Color.FromArgb((byte)(isDark ? 34 : 16), accentColor.R, accentColor.G, accentColor.B);
        var tabInactiveHover = isDark
            ? Color.FromArgb(28, 255, 255, 255)
            : Color.FromArgb(16, 15, 23, 42);
        var overlayScrim = Color.FromArgb((byte)(isDark ? 185 : 135), 8, 12, 22);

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

        // Core & shell surfaces
        res["ChromeBgBrush"] = new SolidColorBrush(chromeColor);
        res["TabActiveBgBrush"] = new SolidColorBrush(tabActiveColor);
        res["TabInactiveHoverBrush"] = new SolidColorBrush(tabInactiveHover);
        res["SurfaceAltBrush"] = new SolidColorBrush(altColor);
        res["CardBgBrush"] = new SolidColorBrush(cardColor);
        res["SurfaceElevatedBrush"] = new SolidColorBrush(elevatedColor);
        res["CardBorderBrush"] = new SolidColorBrush(borderColor);
        res["DividerBrush"] = new SolidColorBrush(dividerColor);
        res["OverlayScrimBrush"] = new SolidColorBrush(overlayScrim);
        res["RailBgBrush"] = new SolidColorBrush(railColor);
        res["InputBgBrush"] = new SolidColorBrush(inputColor);

        // Text & accent
        res["AccentBrush"] = new SolidColorBrush(accentColor);
        res["AccentTextBrush"] = new SolidColorBrush(isDark ? accentLight2 : accentColor);
        res["AccentHoverBrush"] = new SolidColorBrush(isDark ? accentLight1 : accentDark1);
        res["AccentPressedBrush"] = new SolidColorBrush(accentDark2);
        res["AccentSoftBrush"] = new SolidColorBrush(accentSoft);
        res["TextOnAccentBrush"] = new SolidColorBrush(Colors.White);
        res["MutedTextBrush"] = new SolidColorBrush(mutedColor);
        res["PrimaryTextBrush"] = new SolidColorBrush(textColor);
        res["SelectedItemBgBrush"] = new SolidColorBrush(selectedBg);
        res["SelectedItemBorderBrush"] = new SolidColorBrush(selectedBorder);
        res["HoverItemBgBrush"] = new SolidColorBrush(hoverBg);

        // Status
        res["SuccessBrush"] = new SolidColorBrush(successColor);
        res["SuccessHoverBrush"] = new SolidColorBrush(Blend(successColor, isDark ? Colors.White : Colors.Black, 0.14));
        res["SuccessSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 46 : 24), successColor.R, successColor.G, successColor.B));
        res["WarningBrush"] = new SolidColorBrush(warningColor);
        res["WarningHoverBrush"] = new SolidColorBrush(Blend(warningColor, isDark ? Colors.White : Colors.Black, 0.14));
        res["WarningSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 46 : 24), warningColor.R, warningColor.G, warningColor.B));
        res["DangerBrush"] = new SolidColorBrush(dangerColor);
        res["DangerHoverBrush"] = new SolidColorBrush(Blend(dangerColor, isDark ? Colors.White : Colors.Black, 0.14));
        res["DangerSoftBrush"] = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 46 : 24), dangerColor.R, dangerColor.G, dangerColor.B));

        // Tables & matrices (Phases 2-3 consume these instead of hardcoded hexes)
        res["TableHeaderBgBrush"] = new SolidColorBrush(Color.Parse(p.TableHeaderBg));
        res["TableHeaderFgBrush"] = new SolidColorBrush(Color.Parse(p.TableHeaderFg));
        res["CellBgBrush"] = new SolidColorBrush(Color.Parse(p.CellBg));
        res["CellAltBgBrush"] = new SolidColorBrush(Color.Parse(p.CellAltBg));
        res["CellBorderBrush"] = new SolidColorBrush(Color.Parse(p.CellBorder));
        res["CellOpenBgBrush"] = new SolidColorBrush(Color.Parse(p.CellOpenBg));
        res["CellOpenFgBrush"] = new SolidColorBrush(Color.Parse(p.CellOpenFg));
        res["CellClosedBgBrush"] = new SolidColorBrush(Color.Parse(p.CellClosedBg));
        res["CellClosedFgBrush"] = new SolidColorBrush(Color.Parse(p.CellClosedFg));
        res["CellHighlightBgBrush"] = new SolidColorBrush(selectedBg);
        res["CellHighlightBorderBrush"] = new SolidColorBrush(accentColor);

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

        ThemeChanged?.Invoke(normalized);
    }

    public readonly record struct AdaptiveCellPalette(
        Color Background,
        Color Border,
        Color Accent,
        Color TitleForeground,
        Color SubtitleForeground);

    public static AdaptiveCellPalette AdaptSubjectColors(string lightBgHex, string lightAccentHex)
    {
        var lightBg = Color.Parse(lightBgHex);
        var lightAccent = Color.Parse(lightAccentHex);
        var p = GetPalette(CurrentTheme);

        if (!p.IsDark)
        {
            return new AdaptiveCellPalette(
                lightBg,
                Blend(lightAccent, lightBg, 0.45),
                lightAccent,
                Color.Parse("#0F172A"),
                Color.Parse("#475569"));
        }

        var cellBase = Color.Parse(p.CellBg);
        var opaqueBase = Color.FromArgb(255, cellBase.R, cellBase.G, cellBase.B);
        var bgRgb = Blend(opaqueBase, lightAccent, 0.22);
        var borderRgb = Blend(lightAccent, Colors.White, 0.25);
        var accent = Blend(lightAccent, Colors.White, 0.48);
        return new AdaptiveCellPalette(
            Color.FromArgb(cellBase.A, bgRgb.R, bgRgb.G, bgRgb.B),
            Color.FromArgb(170, borderRgb.R, borderRgb.G, borderRgb.B),
            accent,
            Color.Parse("#F8FAFC"),
            Color.Parse("#CBD5E1"));
    }

    public static Color GetAdaptiveModuleColor(string hex)
    {
        var baseColor = Color.Parse(hex);
        bool isDark = GetPalette(CurrentTheme).IsDark;
        return isDark ? Blend(baseColor, Colors.White, 0.36) : baseColor;
    }

    public static bool IsCurrentThemeDark => GetPalette(CurrentTheme).IsDark;

    private static Color Blend(Color a, Color b, double t)
    {
        byte r = (byte)Math.Clamp(Math.Round(a.R + (b.R - a.R) * t), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(a.G + (b.G - a.G) * t), 0, 255);
        byte bl = (byte)Math.Clamp(Math.Round(a.B + (b.B - a.B) * t), 0, 255);
        return Color.FromArgb(255, r, g, bl);
    }
}
