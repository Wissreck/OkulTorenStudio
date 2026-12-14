using System.Text.Json;
using System.Text.Json.Serialization;

namespace OkulTorenStudio.Core.Models;

public enum PagePreset
{
    Presentation_16_9 = 0,
    Presentation_4_3,
    Poster_A4_Portrait,
    Poster_A4_Landscape,
    Social_Square
}

public enum BackgroundFillMode
{
    Solid = 0,
    LinearGradient,
    Image,
    TexturedGradient
}

public enum ElementType
{
    Text = 0,
    Shape,
    Image,
    SvgVector,
    Table,
    Media
}

public enum ShapeKind
{
    Rectangle = 0,
    RoundedRect,
    Ellipse,
    Triangle,
    Diamond,
    Star,
    ArrowRight,
    Line,
    BannerRibbon,
    BadgeRosette
}

public enum SlideTransitionType
{
    None = 0,
    Fade,
    PushLeft,
    PushUp,
    WipeRight,
    ZoomIn
}

public static class PagePresetHelper
{
    public static (double Width, double Height) GetDimensions(PagePreset preset) => preset switch
    {
        PagePreset.Presentation_16_9 => (1920, 1080),
        PagePreset.Presentation_4_3 => (1600, 1200),
        PagePreset.Poster_A4_Portrait => (1240, 1754),
        PagePreset.Poster_A4_Landscape => (1754, 1240),
        PagePreset.Social_Square => (1080, 1080),
        _ => (1920, 1080)
    };

    public static string GetDisplayName(PagePreset preset) => preset switch
    {
        PagePreset.Presentation_16_9 => "Sunum (16:9 Geniş)",
        PagePreset.Presentation_4_3 => "Sunum (4:3 Klasik)",
        PagePreset.Poster_A4_Portrait => "A4 Afiş (Dikey)",
        PagePreset.Poster_A4_Landscape => "A4 Afiş (Yatay)",
        PagePreset.Social_Square => "Kare Duyuru (1:1)",
        _ => "Sunum (16:9 Geniş)"
    };

    public static string GetShapeDisplayName(ShapeKind kind) => kind switch
    {
        ShapeKind.Rectangle => "Dikdörtgen",
        ShapeKind.RoundedRect => "Yuvarlatılmış Kutu",
        ShapeKind.Ellipse => "Elips / Daire",
        ShapeKind.Triangle => "Üçgen",
        ShapeKind.Diamond => "Eşkenar Dörtgen",
        ShapeKind.Star => "Yıldız",
        ShapeKind.ArrowRight => "Sağ Ok",
        ShapeKind.Line => "Çizgi",
        ShapeKind.BannerRibbon => "Şerit / Kurdele",
        ShapeKind.BadgeRosette => "Rozet",
        _ => "Şekil"
    };
}

public class BackgroundStyle
{
    public BackgroundFillMode Mode { get; set; } = BackgroundFillMode.Solid;
    public TexturedGradientPreset GradientPreset { get; set; } = TexturedGradientPreset.None;
    public string PrimaryColor { get; set; } = "#FFFFFF";
    public string SecondaryColor { get; set; } = "#E2E8F0";
    public double GradientAngle { get; set; } = 135.0;
    public string ImageBase64 { get; set; } = string.Empty;

    public BackgroundStyle Clone() => new()
    {
        Mode = Mode,
        GradientPreset = GradientPreset,
        PrimaryColor = PrimaryColor,
        SecondaryColor = SecondaryColor,
        GradientAngle = GradientAngle,
        ImageBase64 = ImageBase64
    };
}

public class CanvasElementData
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "Öğe";
    public ElementType Type { get; set; } = ElementType.Text;
    public ShapeKind ShapeKind { get; set; } = ShapeKind.RoundedRect;

    public double X { get; set; } = 120;
    public double Y { get; set; } = 120;
    public double Width { get; set; } = 560;
    public double Height { get; set; } = 140;
    public double Rotation { get; set; } = 0;
    public double Opacity { get; set; } = 1.0;
    public double ZIndex { get; set; } = 1.0;
    public bool Locked { get; set; } = false;

    public string Text { get; set; } = string.Empty;
    public string FontFamily { get; set; } = "Inter";
    public double FontSize { get; set; } = 42.0;
    public bool Bold { get; set; } = false;
    public bool Italic { get; set; } = false;
    public bool Underline { get; set; } = false;
    public string TextColor { get; set; } = "#0F172A";
    public string TextAlignment { get; set; } = "Left"; // Left, Center, Right

    public string FillColor { get; set; } = "#00000000";
    public string StrokeColor { get; set; } = "#00000000";
    public double StrokeWidth { get; set; } = 0.0;
    public double CornerRadius { get; set; } = 12.0;
    public bool ShadowEnabled { get; set; }
    public string ShadowColor { get; set; } = "#44000000";
    public double ShadowBlur { get; set; } = 12.0;
    public double ShadowOffsetX { get; set; } = 0.0;
    public double ShadowOffsetY { get; set; } = 6.0;
    public double LineHeight { get; set; } = 1.25;
    public double LetterSpacing { get; set; } = 0.0;

    public string ImageBase64 { get; set; } = string.Empty;
    public string SvgContent { get; set; } = string.Empty;
    public string MediaPath { get; set; } = string.Empty;
    public List<List<string>> TableCells { get; set; } = new();

    public CanvasElementData Clone() => new()
    {
        Id = Id,
        Name = Name,
        Type = Type,
        ShapeKind = ShapeKind,
        X = X,
        Y = Y,
        Width = Width,
        Height = Height,
        Rotation = Rotation,
        Opacity = Opacity,
        ZIndex = ZIndex,
        Locked = Locked,
        Text = Text,
        FontFamily = FontFamily,
        FontSize = FontSize,
        Bold = Bold,
        Italic = Italic,
        Underline = Underline,
        TextColor = TextColor,
        TextAlignment = TextAlignment,
        FillColor = FillColor,
        StrokeColor = StrokeColor,
        StrokeWidth = StrokeWidth,
        CornerRadius = CornerRadius,
        ShadowEnabled = ShadowEnabled,
        ShadowColor = ShadowColor,
        ShadowBlur = ShadowBlur,
        ShadowOffsetX = ShadowOffsetX,
        ShadowOffsetY = ShadowOffsetY,
        LineHeight = LineHeight,
        LetterSpacing = LetterSpacing,
        ImageBase64 = ImageBase64,
        SvgContent = SvgContent,
        MediaPath = MediaPath,
        TableCells = TableCells.Select(r => new List<string>(r)).ToList()
    };
}

public class SlideData
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Title { get; set; } = "Sayfa 1";
    public double Width { get; set; } = 1920;
    public double Height { get; set; } = 1080;
    public BackgroundStyle Background { get; set; } = new();
    public List<CanvasElementData> Elements { get; set; } = new();
    public string SpeakerNotes { get; set; } = string.Empty;
    public SlideTransitionType Transition { get; set; } = SlideTransitionType.None;

    public static SlideData CreateBlank(string title = "Sayfa 1", PagePreset preset = PagePreset.Presentation_16_9)
    {
        var (w, h) = PagePresetHelper.GetDimensions(preset);
        return new SlideData
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Title = title,
            Width = w,
            Height = h,
            Background = new BackgroundStyle { Mode = BackgroundFillMode.Solid, PrimaryColor = "#FFFFFF" }
        };
    }

    public SlideData Clone(bool newIds = false)
    {
        var copy = new SlideData
        {
            Id = newIds ? Guid.NewGuid().ToString("N")[..12] : Id,
            Title = Title,
            Width = Width,
            Height = Height,
            Background = Background.Clone(),
            SpeakerNotes = SpeakerNotes,
            Transition = Transition,
            Elements = Elements.Select(e =>
            {
                var c = e.Clone();
                if (newIds) c.Id = Guid.NewGuid().ToString("N")[..12];
                return c;
            }).ToList()
        };
        return copy;
    }
}

public class ProjectData
{
    public int SchemaVersion { get; set; } = 2;
    public string ProjectTitle { get; set; } = "Yeni Tasarım";
    public PagePreset PagePreset { get; set; } = PagePreset.Presentation_16_9;
    public List<SlideData> Slides { get; set; } = new();

    public static ProjectData CreateBlank(PagePreset preset = PagePreset.Presentation_16_9, string title = "Yeni Tasarım") => new()
    {
        ProjectTitle = title,
        PagePreset = preset,
        Slides = new List<SlideData> { SlideData.CreateBlank("Sayfa 1", preset) }
    };
}

public static class StudioJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
}
