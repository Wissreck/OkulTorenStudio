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

    public static readonly StyledProperty<bool> ShowDarkBackdropProperty =
        AvaloniaProperty.Register<HarmonicDotLoader, bool>(nameof(ShowDarkBackdrop), false);

    private static readonly ImmutableSolidColorBrush DarkBackdropBrush = new(Color.Parse("#0A0A0A"));

    private readonly DispatcherTimer _timer;
    private readonly HarmonicLoaderBead[] _beadsBuffer = new HarmonicLoaderBead[36];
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
            ShowDarkBackdropProperty);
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
            if (_isAttached && IsActive && IsEffectivelyVisible)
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

    public bool ShowDarkBackdrop
    {
        get => GetValue(ShowDarkBackdropProperty);
        set => SetValue(ShowDarkBackdropProperty, value);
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
            if (IsEffectivelyVisible) InvalidateVisual();
        }
        else
        {
            _timer.Stop();
        }
    }

    private LoaderColorPalette ResolvePalette() => PaletteMode switch
    {
        LoaderPaletteMode.ActiveTheme => ThemeManager.GetActiveLoaderPalette(ThemeManager.CurrentTheme, ShowDarkBackdrop),
        LoaderPaletteMode.IndigoHour => LoaderColorPalette.IndigoHour,
        LoaderPaletteMode.KyotoDusk => LoaderColorPalette.KyotoDusk,
        LoaderPaletteMode.AuroraField => LoaderColorPalette.AuroraField,
        LoaderPaletteMode.FujiMorning => ShowDarkBackdrop ? LoaderColorPalette.FujiMorningDark : LoaderColorPalette.FujiMorning,
        LoaderPaletteMode.ShrineGate => LoaderColorPalette.ShrineGate,
        _ => LoaderColorPalette.WarmEmber
    };

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        double size = Math.Min(bounds.Width, bounds.Height);
        if (size < 8) return;

        if (ShowDarkBackdrop)
        {
            var bgRect = new Rect(0, 0, bounds.Width, bounds.Height);
            context.DrawRectangle(DarkBackdropBrush, null, new RoundedRect(bgRect, 14.0));
        }

        double cx = bounds.Width * 0.5;
        double cy = bounds.Height * 0.5;
        double ringRadius = size * (ShowDarkBackdrop ? 0.28 : 0.34);

        double elapsed = (Stopwatch.GetTimestamp() - _startTimestamp) / (double)Stopwatch.Frequency;
        var palette = ResolvePalette();
        int count = Math.Clamp(DotCount, 12, 36);
        var beads = _beadsBuffer.AsSpan(0, count);
        HarmonicLoaderMath.ComputeBeads(elapsed, beads, ringRadius, CycleDurationSeconds, palette);

        for (int i = 0; i < beads.Length; i++)
        {
            var b = beads[i];
            byte alpha = (byte)Math.Clamp(Math.Round(b.Opacity * 255.0), 0, 255);
            var brush = new ImmutableSolidColorBrush(Color.FromArgb(alpha, b.R, b.G, b.B));
            context.DrawEllipse(brush, null, new Point(cx + b.X, cy + b.Y), b.Radius, b.Radius);
        }
    }
}
