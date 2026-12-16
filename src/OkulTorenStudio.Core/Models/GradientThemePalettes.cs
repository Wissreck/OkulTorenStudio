using System.Globalization;

namespace OkulTorenStudio.Core.Models;

public enum TexturedGradientPreset
{
    None = 0,
    IndigoHour = 1,
    KyotoDusk = 2,
    AuroraField = 3,
    FujiMorning = 4,
    ShrineGate = 5
}

public enum TexturedGradientTextureKind
{
    None = 0,
    DiagonalHatching,
    DigitsGrid,
    DotMatrixHalftone,
    ContourBands,
    CrtScanlines
}

public record LoaderColorPalette(
    string Name,
    string PeakHex,
    string MidHex,
    string TrailHex,
    string DefaultBackdropHex)
{
    public static LoaderColorPalette WarmEmber { get; } = new(
        "Warm Ember",
        "#FFF5EB",
        "#F4B886",
        "#E86F3A",
        "#0A0A0A");

    public static LoaderColorPalette IndigoHour { get; } = new(
        "Indigo Hour",
        "#FFF4E6",
        "#F4C99E",
        "#826897",
        "#14172E");

    public static LoaderColorPalette KyotoDusk { get; } = new(
        "Kyoto Dusk",
        "#FFF5EB",
        "#E59862",
        "#E6631C",
        "#0A1432");

    public static LoaderColorPalette AuroraField { get; } = new(
        "Aurora Field",
        "#ECFFF1",
        "#8FC59B",
        "#7594D6",
        "#0E2816");

    public static LoaderColorPalette FujiMorning { get; } = new(
        "Fuji Morning",
        "#3E5079",
        "#7989A7",
        "#C0B7BE",
        "#F4EAE2");

    public static LoaderColorPalette FujiMorningDark { get; } = new(
        "Fuji Morning (Koyu)",
        "#F4EAE2",
        "#ECC8B8",
        "#7989A7",
        "#1A2236");

    public static LoaderColorPalette ShrineGate { get; } = new(
        "Shrine Gate",
        "#F5ECE9",
        "#C57B71",
        "#7C2D32",
        "#10121E");
}

public record GradientPaletteDefinition(
    TexturedGradientPreset Preset,
    string CssVariableName,
    string DisplayName,
    TexturedGradientTextureKind TextureKind,
    string TextureDescription,
    bool IsDarkTheme,
    string[] Stops,
    LoaderColorPalette LoaderPalette);

public static class GradientThemePalettes
{
    public static readonly GradientPaletteDefinition IndigoHour = new(
        TexturedGradientPreset.IndigoHour,
        "--gradient-indigo-hour",
        "Indigo Hour",
        TexturedGradientTextureKind.DiagonalHatching,
        "Diagonal Hatching (45° / 11px)",
        IsDarkTheme: true,
        new[] { "#23284F", "#403D6E", "#826897", "#DBA29E", "#F4C99E" },
        LoaderColorPalette.IndigoHour);

    public static readonly GradientPaletteDefinition KyotoDusk = new(
        TexturedGradientPreset.KyotoDusk,
        "--gradient-kyoto-dusk",
        "Kyoto Dusk",
        TexturedGradientTextureKind.DigitsGrid,
        "Digits Grid (16px)",
        IsDarkTheme: true,
        new[] { "#0A1432", "#1D3C78", "#6E89AE", "#E59862", "#E6631C" },
        LoaderColorPalette.KyotoDusk);

    public static readonly GradientPaletteDefinition AuroraField = new(
        TexturedGradientPreset.AuroraField,
        "--gradient-aurora-field",
        "Aurora Field",
        TexturedGradientTextureKind.DotMatrixHalftone,
        "Dot-Matrix Halftone Grid",
        IsDarkTheme: true,
        new[] { "#7594D6", "#8FC59B", "#4C915B", "#1C4828", "#0E2816" },
        LoaderColorPalette.AuroraField);

    public static readonly GradientPaletteDefinition FujiMorning = new(
        TexturedGradientPreset.FujiMorning,
        "--gradient-fuji-morning",
        "Fuji Morning",
        TexturedGradientTextureKind.ContourBands,
        "Contour Bands (~5.5% step)",
        IsDarkTheme: false,
        new[] { "#F4EAE2", "#ECC8B8", "#C0B7BE", "#7989A7", "#3E5079" },
        LoaderColorPalette.FujiMorning);

    public static readonly GradientPaletteDefinition ShrineGate = new(
        TexturedGradientPreset.ShrineGate,
        "--gradient-shrine-gate",
        "Shrine Gate",
        TexturedGradientTextureKind.CrtScanlines,
        "CRT Scanlines (18px RGB Triad)",
        IsDarkTheme: true,
        new[] { "#10121E", "#2D1827", "#7C2D32", "#C57B71", "#E2D3CE" },
        LoaderColorPalette.ShrineGate);

    public static IReadOnlyList<GradientPaletteDefinition> All { get; } = new[]
    {
        IndigoHour,
        KyotoDusk,
        AuroraField,
        FujiMorning,
        ShrineGate
    };

    public static GradientPaletteDefinition Get(TexturedGradientPreset preset) => preset switch
    {
        TexturedGradientPreset.IndigoHour => IndigoHour,
        TexturedGradientPreset.KyotoDusk => KyotoDusk,
        TexturedGradientPreset.AuroraField => AuroraField,
        TexturedGradientPreset.FujiMorning => FujiMorning,
        TexturedGradientPreset.ShrineGate => ShrineGate,
        _ => IndigoHour
    };
}

public readonly record struct HarmonicLoaderBead(
    double X,
    double Y,
    double Radius,
    double Opacity,
    byte R,
    byte G,
    byte B,
    double Energy);

public static class HarmonicLoaderMath
{
    public static HarmonicLoaderBead[] ComputeBeads(
        double elapsedSeconds,
        int dotCount = 20,
        double baseRadius = 22.0,
        double cycleDurationSeconds = 1.65,
        LoaderColorPalette? palette = null)
    {
        int n = Math.Clamp(dotCount, 12, 36);
        var beads = new HarmonicLoaderBead[n];
        ComputeBeads(elapsedSeconds, beads.AsSpan(), baseRadius, cycleDurationSeconds, palette);
        return beads;
    }

    public static void ComputeBeads(
        double elapsedSeconds,
        Span<HarmonicLoaderBead> destination,
        double baseRadius = 22.0,
        double cycleDurationSeconds = 1.65,
        LoaderColorPalette? palette = null)
    {
        int n = Math.Clamp(destination.Length, 12, 36);
        double duration = cycleDurationSeconds > 0.1 ? cycleDurationSeconds : 1.65;
        double u = ((elapsedSeconds % duration) + duration) % duration / duration;
        double alpha = 2.0 * Math.PI * u;

        int shiftSlots = Math.Max(1, n / 4);
        double rotOffset = u * (2.0 * Math.PI * shiftSlots / n);

        var pal = palette ?? LoaderColorPalette.WarmEmber;
        var (pR, pG, pB) = ParseHexRgb(pal.PeakHex, (255, 245, 235));
        var (mR, mG, mB) = ParseHexRgb(pal.MidHex, (244, 184, 134));
        var (tR, tG, tB) = ParseHexRgb(pal.TrailHex, (232, 111, 58));

        for (int i = 0; i < n; i++)
        {
            double theta = (2.0 * Math.PI * i / n) + rotOffset;
            double rFactor = 1.0
                + 0.14 * Math.Sin(4.0 * theta - alpha)
                + 0.08 * Math.Sin(4.0 * theta + alpha)
                + 0.055 * Math.Sin(alpha) * Math.Cos(2.0 * theta - alpha);
            double r = baseRadius * rFactor;

            double peakNorm = Math.Clamp((rFactor - 0.78) / 0.44, 0.0, 1.0);
            double travel = 0.5 + 0.5 * Math.Sin(theta - alpha);
            double energy = Math.Clamp(0.55 * travel + 0.45 * peakNorm, 0.0, 1.0);

            double dotR = baseRadius * (0.048 + 0.046 * energy);
            double opacity = Math.Clamp(0.28 + 0.72 * Math.Pow(energy, 0.85), 0.0, 1.0);

            byte cR, cG, cB;
            if (energy <= 0.5)
            {
                double k = energy * 2.0;
                cR = LerpByte(tR, mR, k);
                cG = LerpByte(tG, mG, k);
                cB = LerpByte(tB, mB, k);
            }
            else
            {
                double k = (energy - 0.5) * 2.0;
                cR = LerpByte(mR, pR, k);
                cG = LerpByte(mG, pG, k);
                cB = LerpByte(mB, pB, k);
            }

            destination[i] = new HarmonicLoaderBead(
                X: r * Math.Cos(theta),
                Y: r * Math.Sin(theta),
                Radius: dotR,
                Opacity: opacity,
                R: cR,
                G: cG,
                B: cB,
                Energy: energy);
        }
    }

    public static LoaderColorPalette CreateCustomPalette(byte r, byte g, byte b, bool onDarkSurface = true)
    {
        byte peakR, peakG, peakB, trailR, trailG, trailB;
        if (onDarkSurface)
        {
            peakR = LerpByte(r, 255, 0.72);
            peakG = LerpByte(g, 255, 0.72);
            peakB = LerpByte(b, 255, 0.72);
            trailR = LerpByte(r, 10, 0.25);
            trailG = LerpByte(g, 10, 0.25);
            trailB = LerpByte(b, 10, 0.25);
        }
        else
        {
            peakR = LerpByte(r, 12, 0.42);
            peakG = LerpByte(g, 18, 0.42);
            peakB = LerpByte(b, 32, 0.42);
            trailR = LerpByte(r, 240, 0.55);
            trailG = LerpByte(g, 244, 0.55);
            trailB = LerpByte(b, 248, 0.55);
        }

        return new LoaderColorPalette(
            "Custom",
            $"#{peakR:X2}{peakG:X2}{peakB:X2}",
            $"#{r:X2}{g:X2}{b:X2}",
            $"#{trailR:X2}{trailG:X2}{trailB:X2}",
            onDarkSurface ? "#0A0A0A" : "#F4F6FA");
    }

    private static byte LerpByte(byte a, byte b, double t) =>
        (byte)Math.Clamp(Math.Round(a + (b - a) * t), 0, 255);

    private static (byte R, byte G, byte B) ParseHexRgb(string? hex, (byte R, byte G, byte B) fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        ReadOnlySpan<char> s = hex.AsSpan().Trim();
        if (s.Length > 0 && s[0] == '#') s = s[1..];
        if (s.Length == 8) s = s[2..];
        if (s.Length != 6) return fallback;
        if (byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return (r, g, b);
        }
        return fallback;
    }
}
