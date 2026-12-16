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

    private Bitmap? _cachedBitmap;
    private TexturedGradientPreset _cachedPreset = TexturedGradientPreset.None;
    private int _cachedW;
    private int _cachedH;

    static TexturedGradientBackdrop()
    {
        AffectsRender<TexturedGradientBackdrop>(PresetProperty);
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

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ReleaseCache();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PresetProperty)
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

        // Bucket dimensions in 64px steps to avoid re-rendering during smooth window resizes
        int rawW = (int)Math.Ceiling(bounds.Width);
        int targetW = Math.Clamp(((rawW + 63) / 64) * 64, 64, 1440);
        double aspect = bounds.Height / Math.Max(1.0, bounds.Width);
        int rawTargetH = (int)Math.Round(targetW * aspect);
        int targetH = Math.Clamp(((rawTargetH + 63) / 64) * 64, 64, 1200);

        if (_cachedBitmap is null ||
            _cachedPreset != preset ||
            _cachedW != targetW ||
            _cachedH != targetH)
        {
            float scale = Math.Clamp((float)targetW / Math.Max(220f, rawW), 0.55f, 1.25f);
            using var sk = TexturedGradientRenderer.RenderToBitmap(preset, targetW, targetH, 1.0f, scale);
            var next = UiHelpers.ToAvaloniaBitmap(sk);
            var prev = _cachedBitmap;
            _cachedBitmap = next;
            _cachedPreset = preset;
            _cachedW = targetW;
            _cachedH = targetH;
            prev?.Dispose();
        }

        if (_cachedBitmap is null) return;

        var destRect = new Rect(0, 0, bounds.Width, bounds.Height);
        var srcRect = new Rect(0, 0, _cachedBitmap.PixelSize.Width, _cachedBitmap.PixelSize.Height);
        context.DrawImage(_cachedBitmap, srcRect, destRect);
    }

    private void ReleaseCache()
    {
        var prev = _cachedBitmap;
        _cachedBitmap = null;
        _cachedPreset = TexturedGradientPreset.None;
        _cachedW = 0;
        _cachedH = 0;
        prev?.Dispose();
    }
}
