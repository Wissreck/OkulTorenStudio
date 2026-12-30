using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.App.Styling;

public enum AppIconKey
{
    // Shell & navigation
    Home,
    Menu,
    Settings,
    Plus,
    Close,
    PopOut,
    DockIn,
    ChevronDown,
    ChevronLeft,
    ChevronRight,
    ArrowLeft,
    ArrowRight,
    FolderOpen,
    Save,
    Export,
    FileText,
    Clock,
    Bell,
    BellOff,
    Update,
    Search,
    Filter,
    Trash,
    Copy,
    Edit,
    Refresh,
    Undo,
    Redo,
    Lock,
    Unlock,
    Check,
    Warning,
    Error,
    Info,
    Wizard,
    Grip,
    Palette,
    School,
    HardDrive,
    ExternalLink,
    Download,
    Upload,
    Dot,

    // Modules
    Stage,
    Presentation,
    PosterA4,
    Photo,
    VideoDownload,
    BellSchedule,
    Timetable,
    Petition,
    ExamSeating,
    DutyRoster,
    QrCode,

    // Ceremony, media & formatting (shared across Phases 2-3)
    Play,
    Pause,
    Stop,
    SkipNext,
    SkipPrev,
    Volume,
    VolumeMute,
    Flag,
    Blackout,
    Whiteout,
    LogoHold,
    Mic,
    Music,
    Sliders,
    Monitor,
    Subtitles,
    Bold,
    Italic,
    Underline,
    AlignLeft,
    AlignCenter,
    AlignRight,
    Layers,
    Shapes,
    Image,
    Table,
    Type,
    ZoomIn,
    ZoomOut,
    FitScreen,
    Users,
    Calendar,
    Printer,
    ArrowUp,
    ArrowDown,
    Pin,
    MapPin,
    Ban,
    Crop,
    RotateCw,
    FlipHorizontal,
    FlipVertical,
    Pipette,
    Sparkles,
    Clipboard,
    StickyNote
}

/// <summary>
/// Lightweight vector icon rendered from a 24x24 viewBox geometry using Stroke or Fill.
/// Inherits TextElement.Foreground so Button, Tab, and MenuItem state colors apply automatically.
/// </summary>
public sealed class VectorIcon : Control
{
    public static readonly StyledProperty<AppIconKey> IconKeyProperty =
        AvaloniaProperty.Register<VectorIcon, AppIconKey>(nameof(IconKey), AppIconKey.FileText);

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<VectorIcon, double>(nameof(StrokeThickness), 1.85);

    public static readonly StyledProperty<IBrush?> IconBrushProperty =
        AvaloniaProperty.Register<VectorIcon, IBrush?>(nameof(IconBrush), null);

    static VectorIcon()
    {
        AffectsRender<VectorIcon>(
            IconKeyProperty,
            StrokeThicknessProperty,
            IconBrushProperty,
            TextElement.ForegroundProperty);
    }

    public AppIconKey IconKey
    {
        get => GetValue(IconKeyProperty);
        set => SetValue(IconKeyProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public IBrush? IconBrush
    {
        get => GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;

        var entry = AppIcons.GetEntry(IconKey);
        var fg = IconBrush ?? TextElement.GetForeground(this) ?? Brushes.Black;

        double size = Math.Min(w, h);
        double scale = size / 24.0;
        double offsetX = (w - size) * 0.5;
        double offsetY = (h - size) * 0.5;

        var transform = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
        using (context.PushTransform(transform))
        {
            if (entry.Filled)
            {
                context.DrawGeometry(fg, null, entry.Geometry);
            }
            else
            {
                // Keep stroke visually balanced across small (12-14px) and larger (20-24px) sizes
                double strokeUnits = StrokeThickness / Math.Max(0.45, Math.Pow(scale, 0.85));
                var pen = new Pen(fg, strokeUnits, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                context.DrawGeometry(null, pen, entry.Geometry);
            }
        }
    }
}

public static class AppIcons
{
    internal readonly record struct IconEntry(Geometry Geometry, bool Filled);

    private static readonly Dictionary<AppIconKey, IconEntry> Cache = BuildCache();

    internal static IconEntry GetEntry(AppIconKey key) =>
        Cache.TryGetValue(key, out var entry) ? entry : Cache[AppIconKey.FileText];

    public static VectorIcon Create(
        AppIconKey key,
        double size = 16,
        IBrush? foreground = null,
        double strokeThickness = 1.85)
    {
        var icon = new VectorIcon
        {
            IconKey = key,
            Width = size,
            Height = size,
            StrokeThickness = strokeThickness,
            IconBrush = foreground,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        return icon;
    }

    public static AppIconKey ForModule(AppModuleId id) => id switch
    {
        AppModuleId.CeremonyConsole => AppIconKey.Stage,
        AppModuleId.Presentation => AppIconKey.Presentation,
        AppModuleId.PosterA4 => AppIconKey.PosterA4,
        AppModuleId.PhotoEditor => AppIconKey.Photo,
        AppModuleId.MediaDownloader => AppIconKey.VideoDownload,
        AppModuleId.BellSchedule => AppIconKey.BellSchedule,
        AppModuleId.Timetable => AppIconKey.Timetable,
        AppModuleId.Petition => AppIconKey.Petition,
        AppModuleId.ExamSeating => AppIconKey.ExamSeating,
        AppModuleId.DutyRoster => AppIconKey.DutyRoster,
        AppModuleId.QrCode => AppIconKey.QrCode,
        _ => AppIconKey.FileText
    };

    public static AppIconKey ForFilePath(string path)
    {
        var ext = Path.GetExtension(path ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".pptx" or ".ppt" => AppIconKey.Presentation,
            ".toren" => AppIconKey.Presentation,
            ".torenpak" => AppIconKey.Stage,
            ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" => AppIconKey.Photo,
            ".mp4" or ".webm" or ".mkv" or ".mov" or ".avi" or ".mp3" or ".wav" or ".m4a" => AppIconKey.VideoDownload,
            ".sinavproj" => AppIconKey.ExamSeating,
            ".nobetproj" => AppIconKey.DutyRoster,
            ".pdf" or ".docx" or ".doc" => AppIconKey.Petition,
            _ => AppIconKey.FileText
        };
    }

    private static IconEntry Stroke(string pathData) => new(StreamGeometry.Parse(pathData), Filled: false);
    private static IconEntry Fill(string pathData) => new(StreamGeometry.Parse(pathData), Filled: true);

    private static Dictionary<AppIconKey, IconEntry> BuildCache() => new()
    {
        // Shell & navigation
        [AppIconKey.Home] = Stroke("M3 10.5 L12 3 L21 10.5 M5 9.5 V19.5 C5 20.3 5.7 21 6.5 21 H9.5 V15 C9.5 14.4 9.9 14 10.5 14 H13.5 C14.1 14 14.5 14.4 14.5 15 V21 H17.5 C18.3 21 19 20.3 19 19.5 V9.5"),
        [AppIconKey.Menu] = Stroke("M4 7 H20 M4 12 H20 M4 17 H20"),
        [AppIconKey.Settings] = Stroke("M12 15.2 C10.2 15.2 8.8 13.8 8.8 12 C8.8 10.2 10.2 8.8 12 8.8 C13.8 8.8 15.2 10.2 15.2 12 C15.2 13.8 13.8 15.2 12 15.2 Z M19.4 15 A1.65 1.65 0 0 0 19.7 16.8 L19.8 16.9 A2 2 0 1 1 17 19.7 L16.9 19.6 A1.65 1.65 0 0 0 15.1 19.3 A1.65 1.65 0 0 0 14.1 20.8 V21 A2 2 0 1 1 10.1 21 V20.9 A1.65 1.65 0 0 0 9 19.4 A1.65 1.65 0 0 0 7.2 19.7 L7.1 19.8 A2 2 0 1 1 4.3 17 L4.4 16.9 A1.65 1.65 0 0 0 4.7 15.1 A1.65 1.65 0 0 0 3.2 14.1 H3 A2 2 0 1 1 3 10.1 H3.1 A1.65 1.65 0 0 0 4.6 9 A1.65 1.65 0 0 0 4.3 7.2 L4.2 7.1 A2 2 0 1 1 7 4.3 L7.1 4.4 A1.65 1.65 0 0 0 8.9 4.7 H9 A1.65 1.65 0 0 0 10 3.2 V3 A2 2 0 1 1 14 3 V3.1 A1.65 1.65 0 0 0 15 4.6 A1.65 1.65 0 0 0 16.8 4.3 L16.9 4.2 A2 2 0 1 1 19.7 7 L19.6 7.1 A1.65 1.65 0 0 0 19.3 8.9 V9 A1.65 1.65 0 0 0 20.8 10 H21 A2 2 0 1 1 21 14 H20.9 A1.65 1.65 0 0 0 19.4 15 Z"),
        [AppIconKey.Plus] = Stroke("M12 5 V19 M5 12 H19"),
        [AppIconKey.Close] = Stroke("M6 6 L18 18 M18 6 L6 18"),
        [AppIconKey.PopOut] = Stroke("M14 4 H20 V10 M20 4 L11 13 M18 14 V19 C18 19.6 17.6 20 17 20 H5 C4.4 20 4 19.6 4 19 V7 C4 6.4 4.4 6 5 6 H10"),
        [AppIconKey.DockIn] = Stroke("M19 5 L10 14 M10 8 V14 H16 M20 15 V19 C20 19.6 19.6 20 19 20 H5 C4.4 20 4 19.6 4 19 V5 C4 4.4 4.4 4 5 4 H9"),
        [AppIconKey.ChevronDown] = Stroke("M6 9 L12 15 L18 9"),
        [AppIconKey.ChevronLeft] = Stroke("M15 6 L9 12 L15 18"),
        [AppIconKey.ChevronRight] = Stroke("M9 6 L15 12 L9 18"),
        [AppIconKey.ArrowLeft] = Stroke("M19 12 H5 M11 6 L5 12 L11 18"),
        [AppIconKey.ArrowRight] = Stroke("M5 12 H19 M13 6 L19 12 L13 18"),
        [AppIconKey.FolderOpen] = Stroke("M3 7 C3 5.9 3.9 5 5 5 H9.5 L11.5 7.5 H19 C20.1 7.5 21 8.4 21 9.5 V18 C21 19.1 20.1 20 19 20 H5 C3.9 20 3 19.1 3 18 Z M3 10.5 H21"),
        [AppIconKey.Save] = Stroke("M5 4 H16 L20 8 V19 C20 19.6 19.6 20 19 20 H5 C4.4 20 4 19.6 4 19 V5 C4 4.4 4.4 4 5 4 Z M8 4 V9 H15 V4 M8 20 V14 H16 V20"),
        [AppIconKey.Export] = Stroke("M12 3 V15 M7 8 L12 3 L17 8 M4 16 V19 C4 19.6 4.4 20 5 20 H19 C19.6 20 20 19.6 20 19 V16"),
        [AppIconKey.FileText] = Stroke("M6 3 H14 L19 8 V20 C19 20.6 18.6 21 18 21 H6 C5.4 21 5 20.6 5 20 V4 C5 3.4 5.4 3 6 3 Z M14 3 V8 H19 M8 13 H16 M8 17 H13"),
        [AppIconKey.Clock] = Stroke("M12 3 C17 3 21 7 21 12 C21 17 17 21 12 21 C7 21 3 17 3 12 C3 7 7 3 12 3 Z M12 7 V12 L15.5 14"),
        [AppIconKey.Bell] = Stroke("M18 9 C18 5.7 15.3 3 12 3 C8.7 3 6 5.7 6 9 C6 15 3.5 16.5 3.5 16.5 H20.5 C20.5 16.5 18 15 18 9 Z M10 19.5 C10.4 20.4 11.1 21 12 21 C12.9 21 13.6 20.4 14 19.5"),
        [AppIconKey.BellOff] = Stroke("M3 3 L21 21 M13.7 20 C13.2 20.6 12.6 21 12 21 C11.1 21 10.4 20.4 10 19.5 M18 13 C18 11.5 18 9.8 18 9 C18 5.7 15.3 3 12 3 C10.8 3 9.7 3.3 8.8 3.9 M6.2 8.2 C6 8.5 6 8.7 6 9 C6 15 3.5 16.5 3.5 16.5 H14.5"),
        [AppIconKey.Update] = Stroke("M20 6 V11 H15 M4 18 V13 H9 M6.1 9 C7.2 6.1 10.1 4.2 13.3 4.6 C15.7 4.9 17.8 6.4 18.8 8.6 L20 11 M17.9 15 C16.8 17.9 13.9 19.8 10.7 19.4 C8.3 19.1 6.2 17.6 5.2 15.4 L4 13"),
        [AppIconKey.Search] = Stroke("M11 4 C14.9 4 18 7.1 18 11 C18 14.9 14.9 18 11 18 C7.1 18 4 14.9 4 11 C4 7.1 7.1 4 11 4 Z M20.5 20.5 L16 16"),
        [AppIconKey.Filter] = Stroke("M3 5 H21 L14 13 V19 L10 21 V13 Z"),
        [AppIconKey.Trash] = Stroke("M4 7 H20 M9 7 V4 H15 V7 M6 7 L7 20 H17 L18 7 M10 11 V16 M14 11 V16"),
        [AppIconKey.Copy] = Stroke("M9 9 H19 C19.6 9 20 9.4 20 10 V20 C20 20.6 19.6 21 19 21 H9 C8.4 21 8 20.6 8 20 V10 C8 9.4 8.4 9 9 9 Z M5 15 H4 C3.4 15 3 14.6 3 14 V4 C3 3.4 3.4 3 4 3 H14 C14.6 3 15 3.4 15 4 V5"),
        [AppIconKey.Edit] = Stroke("M4 20 H8 L19.2 8.8 C19.8 8.2 19.8 7.2 19.2 6.6 L17.4 4.8 C16.8 4.2 15.8 4.2 15.2 4.8 L4 16 Z M13.5 6.5 L17.5 10.5"),
        [AppIconKey.Refresh] = Stroke("M20 5 V10 H15 M19.5 14 C18.6 17.5 15.6 20 12 20 C7.6 20 4 16.4 4 12 C4 7.6 7.6 4 12 4 C14.9 4 17.5 5.6 18.9 8 L20 10"),
        [AppIconKey.Undo] = Stroke("M9 14 L4 9 L9 4 M4 9 H15 C18.3 9 21 11.7 21 15 C21 18.3 18.3 21 15 21 H12"),
        [AppIconKey.Redo] = Stroke("M15 14 L20 9 L15 4 M20 9 H9 C5.7 9 3 11.7 3 15 C3 18.3 5.7 21 9 21 H12"),
        [AppIconKey.Lock] = Stroke("M6 11 H18 C18.6 11 19 11.4 19 12 V20 C19 20.6 18.6 21 18 21 H6 C5.4 21 5 20.6 5 20 V12 C5 11.4 5.4 11 6 11 Z M8 11 V7.5 C8 5 9.8 3 12 3 C14.2 3 16 5 16 7.5 V11"),
        [AppIconKey.Unlock] = Stroke("M6 11 H18 C18.6 11 19 11.4 19 12 V20 C19 20.6 18.6 21 18 21 H6 C5.4 21 5 20.6 5 20 V12 C5 11.4 5.4 11 6 11 Z M8 11 V7.5 C8 5 9.8 3 12 3 C13.7 3 15.1 4.1 15.7 5.7"),
        [AppIconKey.Check] = Stroke("M5 12.5 L9.5 17 L19 7"),
        [AppIconKey.Warning] = Stroke("M12 3.5 L21 19.5 H3 Z M12 9.5 V14 M12 17 V17.2"),
        [AppIconKey.Error] = Stroke("M12 3 C17 3 21 7 21 12 C21 17 17 21 12 21 C7 21 3 17 3 12 C3 7 7 3 12 3 Z M9 9 L15 15 M15 9 L9 15"),
        [AppIconKey.Info] = Stroke("M12 3 C17 3 21 7 21 12 C21 17 17 21 12 21 C7 21 3 17 3 12 C3 7 7 3 12 3 Z M12 11 V16 M12 8 V8.2"),
        [AppIconKey.Wizard] = Stroke("M4 20 L14 10 M11 7 L17 13 M15 3 V6 M13.5 4.5 H16.5 M19.5 8 V10.5 M18.2 9.2 H20.8 M8.5 3.5 V5.5 M7.5 4.5 H9.5"),
        [AppIconKey.Grip] = Fill("M9 5.5 C9.8 5.5 10.5 6.2 10.5 7 C10.5 7.8 9.8 8.5 9 8.5 C8.2 8.5 7.5 7.8 7.5 7 C7.5 6.2 8.2 5.5 9 5.5 Z M15 5.5 C15.8 5.5 16.5 6.2 16.5 7 C16.5 7.8 15.8 8.5 15 8.5 C14.2 8.5 13.5 7.8 13.5 7 C13.5 6.2 14.2 5.5 15 5.5 Z M9 10.5 C9.8 10.5 10.5 11.2 10.5 12 C10.5 12.8 9.8 13.5 9 13.5 C8.2 13.5 7.5 12.8 7.5 12 C7.5 11.2 8.2 10.5 9 10.5 Z M15 10.5 C15.8 10.5 16.5 11.2 16.5 12 C16.5 12.8 15.8 13.5 15 13.5 C14.2 13.5 13.5 12.8 13.5 12 C13.5 11.2 14.2 10.5 15 10.5 Z M9 15.5 C9.8 15.5 10.5 16.2 10.5 17 C10.5 17.8 9.8 18.5 9 18.5 C8.2 18.5 7.5 17.8 7.5 17 C7.5 16.2 8.2 15.5 9 15.5 Z M15 15.5 C15.8 15.5 16.5 16.2 16.5 17 C16.5 17.8 15.8 18.5 15 18.5 C14.2 18.5 13.5 17.8 13.5 17 C13.5 16.2 14.2 15.5 15 15.5 Z"),
        [AppIconKey.Palette] = Stroke("M12 3 C7 3 3 6.8 3 11.5 C3 15.7 6.3 19.2 10.4 19.8 C11.4 19.9 12.2 19.1 12.2 18.1 C12.2 17.6 12 17.2 11.7 16.8 C11.3 16.3 11.6 15.5 12.3 15.5 H14.5 C18.1 15.5 21 12.8 21 9.5 C21 5.9 17 3 12 3 Z M7.5 10.5 H7.7 M10 7 H10.2 M14.5 7 H14.7 M17 10 H17.2"),
        [AppIconKey.School] = Stroke("M3 10 L12 4.5 L21 10 M5 10.5 V19.5 H19 V10.5 M9 19.5 V14.5 H15 V19.5 M10.5 10 H13.5"),
        [AppIconKey.HardDrive] = Stroke("M4 13 L6 6 C6.3 5.2 7 4.7 7.8 4.7 H16.2 C17 4.7 17.7 5.2 18 6 L20 13 M4 13 H20 V18.5 C20 19.3 19.3 20 18.5 20 H5.5 C4.7 20 4 19.3 4 18.5 Z M7.5 16.5 H7.7 M11 16.5 H11.2"),
        [AppIconKey.ExternalLink] = Stroke("M14 4 H20 V10 M10 14 L20 4 M18 13 V19 C18 19.6 17.6 20 17 20 H5 C4.4 20 4 19.6 4 19 V7 C4 6.4 4.4 6 5 6 H11"),
        [AppIconKey.Download] = Stroke("M12 4 V15 M7 10 L12 15 L17 10 M4 19 H20"),
        [AppIconKey.Upload] = Stroke("M12 15 V4 M7 9 L12 4 L17 9 M4 19 H20"),
        [AppIconKey.Dot] = Fill("M12 7 C14.8 7 17 9.2 17 12 C17 14.8 14.8 17 12 17 C9.2 17 7 14.8 7 12 C7 9.2 9.2 7 12 7 Z"),

        // Modules
        [AppIconKey.Stage] = Stroke("M3 5 H21 V15 H3 Z M8 20 L12 15 L16 20 M6 20 H18 M7 9 L10 11.5 L7 14 M12.5 11.5 H17"),
        [AppIconKey.Presentation] = Stroke("M3 5 H21 V15 H3 Z M12 15 V19 M8 21 L12 19 L16 21 M7 9 H12 M7 12 H15"),
        [AppIconKey.PosterA4] = Stroke("M6 3 H18 C18.6 3 19 3.4 19 4 V20 C19 20.6 18.6 21 18 21 H6 C5.4 21 5 20.6 5 20 V4 C5 3.4 5.4 3 6 3 Z M8 7 H16 V11 H8 Z M8 14 H16 M8 17 H13"),
        [AppIconKey.Photo] = Stroke("M4 5 H20 C20.6 5 21 5.4 21 6 V18 C21 18.6 20.6 19 20 19 H4 C3.4 19 3 18.6 3 18 V6 C3 5.4 3.4 5 4 5 Z M8.5 9 C9.3 9 10 9.7 10 10.5 C10 11.3 9.3 12 8.5 12 C7.7 12 7 11.3 7 10.5 C7 9.7 7.7 9 8.5 9 Z M21 15.5 L16.5 11 L8 19"),
        [AppIconKey.VideoDownload] = Stroke("M4 5 H20 C20.6 5 21 5.4 21 6 V14 C21 14.6 20.6 15 20 15 H4 C3.4 15 3 14.6 3 14 V6 C3 5.4 3.4 5 4 5 Z M10 8 L15 10 L10 12 Z M12 15 V21 M9 18 L12 21 L15 18"),
        [AppIconKey.BellSchedule] = Stroke("M18 9 C18 5.7 15.3 3 12 3 C8.7 3 6 5.7 6 9 C6 15 3.5 16.5 3.5 16.5 H20.5 C20.5 16.5 18 15 18 9 Z M10 19.5 C10.4 20.4 11.1 21 12 21 C12.9 21 13.6 20.4 14 19.5 M12 7 V10 L14 11.5"),
        [AppIconKey.Timetable] = Stroke("M3.5 5 H20.5 V19.5 H3.5 Z M3.5 9.5 H20.5 M3.5 14.5 H20.5 M9 5 V19.5 M15 5 V19.5"),
        [AppIconKey.Petition] = Stroke("M6 3 H14 L19 8 V20 C19 20.6 18.6 21 18 21 H6 C5.4 21 5 20.6 5 20 V4 C5 3.4 5.4 3 6 3 Z M14 3 V8 H19 M8 12 H16 M8 15.5 H16 M8 18.5 L11.5 18.5"),
        [AppIconKey.ExamSeating] = Stroke("M4 5 H10 V10 H4 Z M14 5 H20 V10 H14 Z M4 14 H10 V19 H4 Z M14 14 H20 V19 H14 Z M10 7.5 H14 M7 10 V14 M17 10 V14"),
        [AppIconKey.DutyRoster] = Stroke("M8 4 H16 C16.6 4 17 4.4 17 5 V20 C17 20.6 16.6 21 16 21 H8 C7.4 21 7 20.6 7 20 V5 C7 4.4 7.4 4 8 4 Z M9.5 3 H14.5 V6 H9.5 Z M10 11 L11.5 12.5 L14.5 9.5 M10 16 H14.5"),
        [AppIconKey.QrCode] = Stroke("M4 4 H10 V10 H4 Z M14 4 H20 V10 H14 Z M4 14 H10 V20 H4 Z M14 14 H16 V16 H14 Z M18 14 H20 V16 H18 Z M14 18 H16 V20 H14 Z M18 18 H20 V20 H18 Z"),

        // Ceremony, media & formatting
        [AppIconKey.Play] = Fill("M7 5 L19 12 L7 19 Z"),
        [AppIconKey.Pause] = Fill("M6.5 5 H10.5 V19 H6.5 Z M13.5 5 H17.5 V19 H13.5 Z"),
        [AppIconKey.Stop] = Fill("M6 6 H18 V18 H6 Z"),
        [AppIconKey.SkipNext] = Fill("M5 5 L14.5 12 L5 19 Z M16.5 5 H19.5 V19 H16.5 Z"),
        [AppIconKey.SkipPrev] = Fill("M19 5 L9.5 12 L19 19 Z M4.5 5 H7.5 V19 H4.5 Z"),
        [AppIconKey.Volume] = Stroke("M4 9 H8 L13 5 V19 L8 15 H4 Z M16.5 8.5 C17.8 9.8 17.8 14.2 16.5 15.5 M19.5 6 C22 8.7 22 15.3 19.5 18"),
        [AppIconKey.VolumeMute] = Stroke("M4 9 H8 L13 5 V19 L8 15 H4 Z M16.5 9.5 L21 14.5 M21 9.5 L16.5 14.5"),
        [AppIconKey.Flag] = Stroke("M5 21 V4 M5 5 H19 L16 9.5 L19 14 H5"),
        [AppIconKey.Blackout] = Fill("M4 6 C4 4.9 4.9 4 6 4 H18 C19.1 4 20 4.9 20 6 V18 C20 19.1 19.1 20 18 20 H6 C4.9 20 4 19.1 4 18 Z"),
        [AppIconKey.Whiteout] = Stroke("M4 6 C4 4.9 4.9 4 6 4 H18 C19.1 4 20 4.9 20 6 V18 C20 19.1 19.1 20 18 20 H6 C4.9 20 4 19.1 4 18 Z"),
        [AppIconKey.LogoHold] = Stroke("M3 10 L12 4.5 L21 10 M5 10.5 V19 H19 V10.5 M9 19 V13 H15 V19"),
        [AppIconKey.Mic] = Stroke("M12 3 C10.3 3 9 4.3 9 6 V11 C9 12.7 10.3 14 12 14 C13.7 14 15 12.7 15 11 V6 C15 4.3 13.7 3 12 3 Z M5.5 11 C5.5 14.6 8.4 17.5 12 17.5 C15.6 17.5 18.5 14.6 18.5 11 M12 17.5 V21 M9 21 H15"),
        [AppIconKey.Music] = Stroke("M9 18 V6 L19 4 V16 M9 18 C9 19.4 7.7 20.5 6.2 20.5 C4.8 20.5 3.5 19.4 3.5 18 C3.5 16.6 4.8 15.5 6.2 15.5 C7.7 15.5 9 16.6 9 18 Z M19 16 C19 17.4 17.7 18.5 16.2 18.5 C14.8 18.5 13.5 17.4 13.5 16 C13.5 14.6 14.8 13.5 16.2 13.5 C17.7 13.5 19 14.6 19 16 Z"),
        [AppIconKey.Sliders] = Stroke("M4 7 H10 M14 7 H20 M12 5 V9 M4 12 H6 M10 12 H20 M8 10 V14 M4 17 H14 M18 17 H20 M16 15 V19"),
        [AppIconKey.Monitor] = Stroke("M3 5 H21 V16 H3 Z M8 20 H16 M12 16 V20"),
        [AppIconKey.Subtitles] = Stroke("M3 6 H21 V18 H3 Z M6.5 12 H11.5 M14 12 H17.5 M6.5 15 H14 M16.5 15 H17.5"),
        [AppIconKey.Bold] = Stroke("M7 5 H13.5 C15.7 5 17.5 6.5 17.5 8.5 C17.5 10.5 15.7 12 13.5 12 H7 Z M7 12 H14.5 C16.7 12 18.5 13.5 18.5 15.5 C18.5 17.5 16.7 19 14.5 19 H7 Z"),
        [AppIconKey.Italic] = Stroke("M10 5 H18 M6 19 H14 M14.5 5 L9.5 19"),
        [AppIconKey.Underline] = Stroke("M7 4 V11 C7 13.8 9.2 16 12 16 C14.8 16 17 13.8 17 11 V4 M5 20 H19"),
        [AppIconKey.AlignLeft] = Stroke("M4 6 H20 M4 10.5 H14 M4 15 H18 M4 19.5 H12"),
        [AppIconKey.AlignCenter] = Stroke("M4 6 H20 M7 10.5 H17 M5 15 H19 M8 19.5 H16"),
        [AppIconKey.AlignRight] = Stroke("M4 6 H20 M10 10.5 H20 M6 15 H20 M12 19.5 H20"),
        [AppIconKey.Layers] = Stroke("M12 3 L3 8 L12 13 L21 8 Z M3 12.5 L12 17.5 L21 12.5 M3 16.5 L12 21.5 L21 16.5"),
        [AppIconKey.Shapes] = Stroke("M12 3 L18 11 H6 Z M6 14 H12 V20 H6 Z M17.5 14 C19.4 14 21 15.6 21 17.5 C21 19.4 19.4 21 17.5 21 C15.6 21 14 19.4 14 17.5 C14 15.6 15.6 14 17.5 14 Z"),
        [AppIconKey.Image] = Stroke("M4 5 H20 V19 H4 Z M8.5 9.5 C9.3 9.5 10 10.2 10 11 C10 11.8 9.3 12.5 8.5 12.5 C7.7 12.5 7 11.8 7 11 C7 10.2 7.7 9.5 8.5 9.5 Z M20 15.5 L15.5 11 L7 19"),
        [AppIconKey.Table] = Stroke("M3.5 5 H20.5 V19 H3.5 Z M3.5 9.5 H20.5 M3.5 14.5 H20.5 M9.5 5 V19 M15 5 V19"),
        [AppIconKey.Type] = Stroke("M5 6 V4.5 H19 V6 M12 4.5 V19.5 M9 19.5 H15"),
        [AppIconKey.ZoomIn] = Stroke("M11 4 C14.9 4 18 7.1 18 11 C18 14.9 14.9 18 11 18 C7.1 18 4 14.9 4 11 C4 7.1 7.1 4 11 4 Z M20.5 20.5 L16 16 M11 8 V14 M8 11 H14"),
        [AppIconKey.ZoomOut] = Stroke("M11 4 C14.9 4 18 7.1 18 11 C18 14.9 14.9 18 11 18 C7.1 18 4 14.9 4 11 C4 7.1 7.1 4 11 4 Z M20.5 20.5 L16 16 M8 11 H14"),
        [AppIconKey.FitScreen] = Stroke("M4 9 V4 H9 M15 4 H20 V9 M20 15 V20 H15 M9 20 H4 V15"),
        [AppIconKey.Users] = Stroke("M9 11 C11.2 11 13 9.2 13 7 C13 4.8 11.2 3 9 3 C6.8 3 5 4.8 5 7 C5 9.2 6.8 11 9 11 Z M3 20 C3 16.7 5.7 14 9 14 C12.3 14 15 16.7 15 20 M16 4 C17.7 4.4 19 5.9 19 7.8 C19 9.7 17.7 11.2 16 11.6 M21 20 C21 17.5 19.3 15.4 17 14.7"),
        [AppIconKey.Calendar] = Stroke("M4 6 H20 V20 H4 Z M4 10 H20 M8 3 V7 M16 3 V7 M8.5 14 H10.5 M13.5 14 H15.5 M8.5 17 H10.5"),
        [AppIconKey.Printer] = Stroke("M7 9 V4 H17 V9 M7 16 H4 V11 C4 9.9 4.9 9 6 9 H18 C19.1 9 20 9.9 20 11 V16 H17 M7 13 H17 V20 H7 Z"),
        [AppIconKey.ArrowUp] = Stroke("M12 19 V5 M5 12 L12 5 L19 12"),
        [AppIconKey.ArrowDown] = Stroke("M12 5 V19 M5 12 L12 19 L19 12"),
        [AppIconKey.Pin] = Stroke("M12 17 V22 M8 3 H16 L15 10 L18 13 V15 H6 V13 L9 10 Z"),
        [AppIconKey.MapPin] = Stroke("M12 21 C12 21 5 14.5 5 9.5 A7 7 0 1 1 19 9.5 C19 14.5 12 21 12 21 Z M12 12 A2.5 2.5 0 1 0 12 7 A2.5 2.5 0 1 0 12 12 Z"),
        [AppIconKey.Ban] = Stroke("M12 21 A9 9 0 1 1 12 3 A9 9 0 1 1 12 21 Z M5.6 5.6 L18.4 18.4"),
        [AppIconKey.Crop] = Stroke("M6 2 V16 C6 17.1 6.9 18 8 18 H22 M18 22 V8 C18 6.9 17.1 6 16 6 H2"),
        [AppIconKey.RotateCw] = Stroke("M20 5 V10 H15 M19.2 14.5 C18.2 17.7 15.2 20 11.7 20 C7.4 20 4 16.4 4 12 C4 7.6 7.4 4 11.7 4 C14.5 4 17 5.5 18.4 7.8 L20 10"),
        [AppIconKey.FlipHorizontal] = Stroke("M12 4 V20 M4 8 L9 12 L4 16 Z M20 8 L15 12 L20 16 Z"),
        [AppIconKey.FlipVertical] = Stroke("M4 12 H20 M8 4 L12 9 L16 4 Z M8 20 L12 15 L16 20 Z"),
        [AppIconKey.Pipette] = Stroke("M19.5 4.5 C18.4 3.4 16.6 3.4 15.5 4.5 L13.5 6.5 L12 5 L10.5 6.5 L12 8 L5 15 V19 H9 L16 12 L17.5 13.5 L19 12 L17.5 10.5 L19.5 8.5 C20.6 7.4 20.6 5.6 19.5 4.5 Z"),
        [AppIconKey.Sparkles] = Stroke("M12 3 L13.8 8.2 L19 10 L13.8 11.8 L12 17 L10.2 11.8 L5 10 L10.2 8.2 Z M18.5 16 L19.3 18.2 L21.5 19 L19.3 19.8 L18.5 22 L17.7 19.8 L15.5 19 L17.7 18.2 Z"),
        [AppIconKey.Clipboard] = Stroke("M9 4 H15 V7 H9 Z M9 5 H6 C5.4 5 5 5.4 5 6 V20 C5 20.6 5.4 21 6 21 H18 C18.6 21 19 20.6 19 20 V6 C19 5.4 18.6 5 18 5 H15"),
        [AppIconKey.StickyNote] = Stroke("M5 4 H19 C19.6 4 20 4.4 20 5 V14 L14 20 H5 C4.4 20 4 19.6 4 19 V5 C4 4.4 4.4 4 5 4 Z M14 20 V14 H20")
    };
}
