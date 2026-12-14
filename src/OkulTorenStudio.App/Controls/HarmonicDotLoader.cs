using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Controls;

public enum LoaderPaletteMode
{
    WarmEmber = 0,
    ActiveTheme,
    IndigoHour,
    KyotoDusk,
    AuroraField,
    FujiMorning,
    ShrineGate,
    Custom
}

public class HarmonicDotLoader : Control
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, bool>(nameof(IsActive), true);

    public static readonly StyledProperty<int> DotCountProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, int>(nameof(DotCount), 20);

    public static readonly StyledProperty<double> CycleDurationSecondsProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, double>(nameof(CycleDurationSeconds), 1.65);

    public static readonly StyledProperty<LoaderPaletteMode> PaletteModeProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, LoaderPaletteMode>(nameof(PaletteMode), LoaderPaletteMode.WarmEmber);

    public static readonly StyledProperty<Color?> AccentColorProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, Color?>(nameof(AccentColor), null);

    public static readonly StyledProperty<bool> ShowDarkBackdropProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, bool>(nameof(ShowDarkBackdrop), false);

    public static readonly StyledProperty<double> BackdropCornerRadiusProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, double>(nameof(BackdropCornerRadius), 14.0);

    private readonly DispatcherTimer _timer;
    private long _startTimestamp = Stopwatch.GetTimestamp();
    private bool _isAttached;
    private bool _subscribedTheme;

    static HarmonicDotLoader()
    {
        AffectsRender<HarmonicDotLoader>(
            IsActiveProperty,
            DotCountProperty,
            CycleDurationSecondsProperty,
            PaletteModeProperty,
            AccentColorProperty,
            ShowDarkBackdropProperty,
            BackdropCornerRadiusProperty);
    }

    public HarmonicDotLoader()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _timer.Tick += (_, _) =>
        {
            if (_isAttached && IsActive && IsVisible)
                InvalidateVisual();
        };
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public int DotCount
    {
        get => GetValue(DotCountProperty);
        set => SetValue(DotCountProperty, value);
    }

    public double CycleDurationSeconds
    {
        get => GetValue(CycleDurationSecondsProperty);
        set => SetValue(CycleDurationSecondsProperty, value);
    }

    public LoaderPaletteMode PaletteMode
    {
        get => GetValue(PaletteModeProperty);
        set => SetValue(PaletteModeProperty, value);
    }

    public Color? AccentColor
    {
        get => GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public bool ShowDarkBackdrop
    {
        get => GetValue(ShowDarkBackdropProperty);
        set => SetValue(ShowDarkBackdropProperty, value);
    }

    public double BackdropCornerRadius
    {
        get => GetValue(BackdropCornerRadiusProperty);
        set => SetValue(BackdropCornerRadiusProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (!_subscribedTheme)
        {
            ThemeManager.ThemeChanged += OnThemeChanged;
            _subscribedTheme = true;
        }
        UpdateTimerState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        _timer.Stop();
        if (_subscribedTheme)
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            _subscribedTheme = false;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty || change.Property == IsVisibleProperty)
        {
            if (IsActive && IsVisible && !_timer.IsEnabled)
                _startTimestamp = Stopwatch.GetTimestamp();
            UpdateTimerState();
        }
    }

    private void OnThemeChanged(AppTheme _)
    {
        if (_isAttached && PaletteMode == LoaderPaletteMode.ActiveTheme)
            InvalidateVisual();
    }

    private void UpdateTimerState()
    {
        if (_isAttached && IsActive && IsVisible)
        {
            if (!_timer.IsEnabled) _timer.Start();
            InvalidateVisual();
        }
        else
        {
            _timer.Stop();
        }
    }

    private LoaderColorPalette ResolvePalette()
    {
        if (AccentColor is { } c && (PaletteMode == LoaderPaletteMode.Custom || PaletteMode == LoaderPaletteMode.WarmEmber))
        {
            bool darkSurface = ShowDarkBackdrop ||
                ThemeManager.CurrentTheme is AppTheme.DarkStudio or AppTheme.OceanSlate
                or AppTheme.IndigoHour or AppTheme.KyotoDusk or AppTheme.AuroraField or AppTheme.ShrineGate;
            return HarmonicLoaderMath.CreateCustomPalette(c.R, c.G, c.B, darkSurface);
        }

        return PaletteMode switch
        {
            LoaderPaletteMode.ActiveTheme => ThemeManager.GetActiveLoaderPalette(ThemeManager.CurrentTheme, ShowDarkBackdrop),
            LoaderPaletteMode.IndigoHour => LoaderColorPalette.IndigoHour,
            LoaderPaletteMode.KyotoDusk => LoaderColorPalette.KyotoDusk,
            LoaderPaletteMode.AuroraField => LoaderColorPalette.AuroraField,
            LoaderPaletteMode.FujiMorning => ShowDarkBackdrop ? LoaderColorPalette.FujiMorningDark : LoaderColorPalette.FujiMorning,
            LoaderPaletteMode.ShrineGate => LoaderColorPalette.ShrineGate,
            LoaderPaletteMode.Custom when AccentColor is { } cc => HarmonicLoaderMath.CreateCustomPalette(cc.R, cc.G, cc.B, ShowDarkBackdrop),
            _ => LoaderColorPalette.WarmEmber
        };
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        double size = Math.Min(bounds.Width, bounds.Height);
        if (size < 8) return;

        if (ShowDarkBackdrop)
        {
            var bgRect = new Rect(0, 0, bounds.Width, bounds.Height);
            var bgBrush = new ImmutableSolidColorBrush(Color.Parse("#0A0A0A"));
            context.DrawRectangle(bgBrush, null, new RoundedRect(bgRect, BackdropCornerRadius));
        }

        double cx = bounds.Width * 0.5;
        double cy = bounds.Height * 0.5;
        double ringRadius = size * (ShowDarkBackdrop ? 0.28 : 0.34);

        double elapsed = (Stopwatch.GetTimestamp() - _startTimestamp) / (double)Stopwatch.Frequency;
        var palette = ResolvePalette();
        var beads = HarmonicLoaderMath.ComputeBeads(elapsed, DotCount, ringRadius, CycleDurationSeconds, palette);

        for (int i = 0; i < beads.Length; i++)
        {
            var b = beads[i];
            byte alpha = (byte)Math.Clamp(Math.Round(b.Opacity * 255.0), 0, 255);
            var brush = new ImmutableSolidColorBrush(Color.FromArgb(alpha, b.R, b.G, b.B));
            context.DrawEllipse(brush, null, new Point(cx + b.X, cy + b.Y), b.Radius, b.Radius);
        }
    }
}
