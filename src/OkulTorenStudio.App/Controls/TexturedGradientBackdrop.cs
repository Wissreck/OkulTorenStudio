using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.App.Views;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Controls;

public class TexturedGradientBackdrop : Control
{
    public static readonly StyledProperty<TexturedGradientPreset> PresetProperty =
        AvaloniaProperty.Register<TexturedGradientBackdrop, TexturedGradientPreset>(nameof(Preset), TexturedGradientPreset.None);

    public static readonly StyledProperty<double> TextureOpacityProperty =
        AvaloniaProperty.Register<TexturedGradientBackdrop, double>(nameof(TextureOpacity), 1.0);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<TexturedGradientBackdrop, double>(nameof(CornerRadius), 0.0);

    private Bitmap? _cachedBitmap;
    private TexturedGradientPreset _cachedPreset = TexturedGradientPreset.None;
    private int _cachedW;
    private int _cachedH;
    private double _cachedOp = -1;

    static TexturedGradientBackdrop()
    {
        AffectsRender<TexturedGradientBackdrop>(PresetProperty, TextureOpacityProperty, CornerRadiusProperty);
    }

    public TexturedGradientBackdrop()
    {
        IsHitTestVisible = false;
    }

    public TexturedGradientPreset Preset
    {
        get => GetValue(PresetProperty);
        set => SetValue(PresetProperty, value);
    }

    public double TextureOpacity
    {
        get => GetValue(TextureOpacityProperty);
        set => SetValue(TextureOpacityProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ReleaseCache();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PresetProperty || change.Property == TextureOpacityProperty)
        {
            if (Preset == TexturedGradientPreset.None)
            {
                ReleaseCache();
            }
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var preset = Preset;
        if (preset == TexturedGradientPreset.None) return;

        var bounds = Bounds;
        if (bounds.Width < 2 || bounds.Height < 2) return;

        // Bucket dimensions in 64px steps (capped at 1440px wide) to avoid re-rendering during smooth window resizes
        int rawW = (int)Math.Ceiling(bounds.Width);
        int rawH = (int)Math.Ceiling(bounds.Height);
        int targetW = Math.Clamp(((rawW + 63) / 64) * 64, 64, 1440);
        double aspect = bounds.Height / Math.Max(1.0, bounds.Width);
        int targetH = Math.Clamp((int)Math.Round(targetW * aspect), 48, 1200);
        double op = Math.Clamp(TextureOpacity, 0.0, 1.5);

        if (_cachedBitmap is null ||
            _cachedPreset != preset ||
            _cachedW != targetW ||
            _cachedH != targetH ||
            Math.Abs(_cachedOp - op) > 0.02)
        {
            float scale = Math.Clamp((float)targetW / Math.Max(220f, rawW), 0.55f, 1.25f);
            using var sk = TexturedGradientRenderer.RenderToBitmap(preset, targetW, targetH, (float)op, scale);
            var next = UiHelpers.ToAvaloniaBitmap(sk);
            var prev = _cachedBitmap;
            _cachedBitmap = next;
            _cachedPreset = preset;
            _cachedW = targetW;
            _cachedH = targetH;
            _cachedOp = op;
            prev?.Dispose();
        }

        if (_cachedBitmap is null) return;

        var destRect = new Rect(0, 0, bounds.Width, bounds.Height);
        var srcRect = new Rect(0, 0, _cachedBitmap.PixelSize.Width, _cachedBitmap.PixelSize.Height);

        double cr = CornerRadius;
        if (cr > 0.5)
        {
            using var clip = context.PushClip(new RoundedRect(destRect, cr));
            context.DrawImage(_cachedBitmap, srcRect, destRect);
        }
        else
        {
            context.DrawImage(_cachedBitmap, srcRect, destRect);
        }
    }

    private void ReleaseCache()
    {
        var prev = _cachedBitmap;
        _cachedBitmap = null;
        _cachedPreset = TexturedGradientPreset.None;
        _cachedW = 0;
        _cachedH = 0;
        _cachedOp = -1;
        prev?.Dispose();
    }
}
