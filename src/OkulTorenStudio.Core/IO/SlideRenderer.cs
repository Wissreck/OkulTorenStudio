using System.Globalization;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class SlideRenderer
{
    private static readonly object FontLock = new();
    private static readonly Dictionary<string, SKTypeface> TypefaceCache = new(StringComparer.OrdinalIgnoreCase);

    public static SKTypeface ResolveTypeface(string? fontFamily, bool bold, bool italic)
    {
        var style = (bold, italic) switch
        {
            (true, true) => SKFontStyle.BoldItalic,
            (true, false) => SKFontStyle.Bold,
            (false, true) => SKFontStyle.Italic,
            _ => SKFontStyle.Normal
        };

        string key = $"{fontFamily ?? "default"}|{bold}|{italic}";
        lock (FontLock)
        {
            if (TypefaceCache.TryGetValue(key, out var cached)) return cached;

            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(fontFamily)) candidates.Add(fontFamily.Trim());
            candidates.AddRange(new[]
            {
                "Inter", "Liberation Sans", "DejaVu Sans", "Noto Sans",
                "Ubuntu", "Segoe UI", "Arial", "Calibri", "FreeSans"
            });

            SKTypeface? chosen = null;
            foreach (var name in candidates)
            {
                var tf = SKTypeface.FromFamilyName(name, style);
                if (tf is not null && tf.ContainsGlyph('Ğ') && tf.ContainsGlyph('Ş') && tf.ContainsGlyph('İ'))
                {
                    chosen = tf;
                    break;
                }
                tf?.Dispose();
            }

            chosen ??= SKTypeface.FromFamilyName(null, style) ?? SKTypeface.Default;
            TypefaceCache[key] = chosen;
            return chosen;
        }
    }

    public static SKBitmap RenderThumbnail(SlideData slide, int maxWidth = 220)
    {
        double w = Math.Max(1.0, slide.Width);
        double h = Math.Max(1.0, slide.Height);
        int tw = Math.Clamp(maxWidth, 64, 640);
        int th = Math.Max(48, (int)Math.Round(tw * (h / w)));
        return RenderSlideToBitmap(slide, tw, th);
    }

    public static SKBitmap RenderSlideToBitmap(SlideData slide, int width, int height)
    {
        int w = Math.Max(1, width);
        int h = Math.Max(1, height);
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        DrawSlide(canvas, slide, w, h);
        return bmp;
    }

    public static void DrawSlide(SKCanvas canvas, SlideData slide, int targetW, int targetH)
    {
        canvas.Clear(SKColors.White);
        DrawBackground(canvas, slide, targetW, targetH);

        float sx = (float)(targetW / Math.Max(1.0, slide.Width));
        float sy = (float)(targetH / Math.Max(1.0, slide.Height));

        foreach (var el in slide.Elements.OrderBy(e => e.ZIndex))
        {
            DrawElement(canvas, el, sx, sy);
        }
    }

    private static void DrawBackground(SKCanvas canvas, SlideData slide, int targetW, int targetH)
    {
        var bg = slide.Background ?? new BackgroundStyle();
        var c1 = ParseColor(bg.PrimaryColor, SKColors.White);
        var c2 = ParseColor(bg.SecondaryColor, new SKColor(0xE2, 0xE8, 0xF0));
        var rect = new SKRect(0, 0, targetW, targetH);

        if (bg.Mode == BackgroundFillMode.Image && !string.IsNullOrWhiteSpace(bg.ImageBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(bg.ImageBase64);
                using var skImg = SKImage.FromEncodedData(bytes);
                if (skImg is not null)
                {
                    using var imgPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                    DrawImageCover(canvas, skImg, rect, imgPaint);
                    return;
                }
            }
            catch { }
        }

        if (bg.Mode == BackgroundFillMode.TexturedGradient && bg.GradientPreset != TexturedGradientPreset.None)
        {
            float texScale = Math.Max(0.35f, Math.Min(targetW / 1920f, targetH / 1080f) * 1.6f);
            TexturedGradientRenderer.DrawTexturedGradient(canvas, rect, bg.GradientPreset, 1.0f, texScale);
            return;
        }

        if (bg.Mode == BackgroundFillMode.LinearGradient)
        {
            double rad = bg.GradientAngle * Math.PI / 180.0;
            float dx = (float)(Math.Cos(rad) * targetW * 0.5);
            float dy = (float)(Math.Sin(rad) * targetH * 0.5);
            var p0 = new SKPoint(targetW * 0.5f - dx, targetH * 0.5f - dy);
            var p1 = new SKPoint(targetW * 0.5f + dx, targetH * 0.5f + dy);
            using var shader = SKShader.CreateLinearGradient(p0, p1, new[] { c1, c2 }, null, SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, IsAntialias = true };
            canvas.DrawRect(rect, paint);
            return;
        }

        using var solid = new SKPaint { Color = c1, Style = SKPaintStyle.Fill };
        canvas.DrawRect(rect, solid);
    }

    public static void DrawElement(SKCanvas canvas, CanvasElementData el, float sx, float sy)
    {
        float x = (float)(el.X * sx);
        float y = (float)(el.Y * sy);
        float w = Math.Max(2f, (float)(el.Width * sx));
        float h = Math.Max(2f, (float)(el.Height * sy));
        float uniformScale = Math.Min(sx, sy);

        byte alpha = (byte)Math.Clamp(Math.Round(el.Opacity * 255.0), 0, 255);
        if (alpha == 0) return;

        canvas.Save();

        if (Math.Abs(el.Rotation) > 0.01)
        {
            canvas.RotateDegrees((float)el.Rotation, x + w * 0.5f, y + h * 0.5f);
        }

        var bounds = new SKRect(x, y, x + w, y + h);
        using var shadowFilter = CreateDropShadowFilter(el, uniformScale);

        if (alpha < 255)
        {
            using var layerPaint = new SKPaint { Color = new SKColor(255, 255, 255, alpha) };
            canvas.SaveLayer(layerPaint);
        }

        switch (el.Type)
        {
            case ElementType.Shape:
                DrawShapeElement(canvas, el, bounds, uniformScale, shadowFilter);
                break;

            case ElementType.Image:
                DrawImageElement(canvas, el, bounds, uniformScale, shadowFilter);
                break;

            case ElementType.Table:
                DrawTableElement(canvas, el, bounds, uniformScale, shadowFilter);
                break;

            case ElementType.Media:
                DrawMediaPlaceholderElement(canvas, el, bounds, uniformScale, shadowFilter);
                break;

            case ElementType.SvgVector:
            case ElementType.Text:
            default:
                DrawTextBoxBackground(canvas, el, bounds, uniformScale, shadowFilter);
                DrawTextBlock(canvas, el, bounds, uniformScale, shadowFilter);
                break;
        }

        if (alpha < 255)
        {
            canvas.Restore();
        }

        canvas.Restore();
    }

    private static SKImageFilter? CreateDropShadowFilter(CanvasElementData el, float scale)
    {
        if (!el.ShadowEnabled) return null;
        var sc = ParseColor(el.ShadowColor, new SKColor(0, 0, 0, 0x55));
        float blur = Math.Max(0.5f, (float)(el.ShadowBlur * scale * 0.5));
        float dx = (float)(el.ShadowOffsetX * scale);
        float dy = (float)(el.ShadowOffsetY * scale);
        return SKImageFilter.CreateDropShadow(dx, dy, blur, blur, sc);
    }

    private static void DrawTextBoxBackground(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow)
    {
        var fill = ParseColor(el.FillColor, SKColors.Transparent);
        var stroke = ParseColor(el.StrokeColor, SKColors.Transparent);
        if (fill.Alpha == 0 && (stroke.Alpha == 0 || el.StrokeWidth <= 0)) return;

        float r = Math.Max(0f, (float)(el.CornerRadius * scale));
        if (fill.Alpha > 0)
        {
            using var fp = new SKPaint { Color = fill, Style = SKPaintStyle.Fill, IsAntialias = true, ImageFilter = shadow };
            if (r > 0.5f) canvas.DrawRoundRect(bounds, r, r, fp);
            else canvas.DrawRect(bounds, fp);
        }
        if (stroke.Alpha > 0 && el.StrokeWidth > 0)
        {
            using var sp = new SKPaint
            {
                Color = stroke,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, (float)(el.StrokeWidth * scale)),
                IsAntialias = true
            };
            if (r > 0.5f) canvas.DrawRoundRect(bounds, r, r, sp);
            else canvas.DrawRect(bounds, sp);
        }
    }

    private static void DrawShapeElement(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow)
    {
        var fill = ParseColor(el.FillColor, new SKColor(0x25, 0x63, 0xEB));
        var stroke = ParseColor(el.StrokeColor, SKColors.Transparent);
        float sw = Math.Max(0f, (float)(el.StrokeWidth * scale));

        if (el.ShapeKind == ShapeKind.Line)
        {
            var lineColor = stroke.Alpha > 0 ? stroke : fill;
            using var lp = new SKPaint
            {
                Color = lineColor.Alpha > 0 ? lineColor : SKColors.Black,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(2f, sw > 0 ? sw : 4f * scale),
                StrokeCap = SKStrokeCap.Round,
                IsAntialias = true,
                ImageFilter = shadow
            };
            float cy = bounds.MidY;
            canvas.DrawLine(bounds.Left, cy, bounds.Right, cy, lp);
            return;
        }

        using var path = BuildShapePath(el.ShapeKind, bounds, (float)(el.CornerRadius * scale));

        if (fill.Alpha > 0)
        {
            using var fp = new SKPaint
            {
                Color = fill,
                Style = SKPaintStyle.Fill,
                IsAntialias = true,
                ImageFilter = shadow
            };
            canvas.DrawPath(path, fp);
        }

        if (stroke.Alpha > 0 && sw > 0)
        {
            using var sp = new SKPaint
            {
                Color = stroke,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = sw,
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true,
                ImageFilter = fill.Alpha == 0 ? shadow : null
            };
            canvas.DrawPath(path, sp);
        }

        if (!string.IsNullOrWhiteSpace(el.Text))
        {
            var textRect = new SKRect(
                bounds.Left + Math.Max(4f, 10f * scale),
                bounds.Top + Math.Max(2f, 6f * scale),
                bounds.Right - Math.Max(4f, 10f * scale),
                bounds.Bottom - Math.Max(2f, 6f * scale));
            DrawTextBlock(canvas, el, textRect, scale, shadow: null, centerVertically: true);
        }
    }

    private static SKPath BuildShapePath(ShapeKind kind, SKRect r, float radius)
    {
        var path = new SKPath();
        switch (kind)
        {
            case ShapeKind.RoundedRect:
                float rr = Math.Clamp(radius, 2f, Math.Min(r.Width, r.Height) * 0.48f);
                path.AddRoundRect(r, rr, rr);
                break;

            case ShapeKind.Ellipse:
                path.AddOval(r);
                break;

            case ShapeKind.Triangle:
                path.MoveTo(r.MidX, r.Top);
                path.LineTo(r.Right, r.Bottom);
                path.LineTo(r.Left, r.Bottom);
                path.Close();
                break;

            case ShapeKind.Diamond:
                path.MoveTo(r.MidX, r.Top);
                path.LineTo(r.Right, r.MidY);
                path.LineTo(r.MidX, r.Bottom);
                path.LineTo(r.Left, r.MidY);
                path.Close();
                break;

            case ShapeKind.Star:
                AddStarPath(path, r, 5, 0.42f);
                break;

            case ShapeKind.BadgeRosette:
                AddStarPath(path, r, 12, 0.78f);
                break;

            case ShapeKind.ArrowRight:
            {
                float shaftTop = r.Top + r.Height * 0.26f;
                float shaftBot = r.Bottom - r.Height * 0.26f;
                float headX = r.Left + r.Width * 0.58f;
                path.MoveTo(r.Left, shaftTop);
                path.LineTo(headX, shaftTop);
                path.LineTo(headX, r.Top);
                path.LineTo(r.Right, r.MidY);
                path.LineTo(headX, r.Bottom);
                path.LineTo(headX, shaftBot);
                path.LineTo(r.Left, shaftBot);
                path.Close();
                break;
            }

            case ShapeKind.BannerRibbon:
            {
                float notch = Math.Min(r.Width * 0.08f, r.Height * 0.45f);
                path.MoveTo(r.Left, r.Top);
                path.LineTo(r.Right, r.Top);
                path.LineTo(r.Right - notch, r.MidY);
                path.LineTo(r.Right, r.Bottom);
                path.LineTo(r.Left, r.Bottom);
                path.LineTo(r.Left + notch, r.MidY);
                path.Close();
                break;
            }

            default:
                path.AddRect(r);
                break;
        }
        return path;
    }

    private static void AddStarPath(SKPath path, SKRect r, int points, float innerRatio)
    {
        float cx = r.MidX;
        float cy = r.MidY;
        float rx = r.Width * 0.5f;
        float ry = r.Height * 0.5f;
        int total = points * 2;
        for (int i = 0; i < total; i++)
        {
            double angle = -Math.PI / 2.0 + i * Math.PI / points;
            float ratio = (i % 2 == 0) ? 1.0f : innerRatio;
            float px = cx + (float)(Math.Cos(angle) * rx * ratio);
            float py = cy + (float)(Math.Sin(angle) * ry * ratio);
            if (i == 0) path.MoveTo(px, py);
            else path.LineTo(px, py);
        }
        path.Close();
    }

    private static void DrawImageElement(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow)
    {
        if (!string.IsNullOrWhiteSpace(el.ImageBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(el.ImageBase64);
                using var skImg = SKImage.FromEncodedData(bytes);
                if (skImg is not null)
                {
                    float cr = (float)(el.CornerRadius * scale);
                    if (shadow is not null)
                    {
                        using var sh = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Fill, ImageFilter = shadow, IsAntialias = true };
                        if (cr > 0.5f) canvas.DrawRoundRect(bounds, cr, cr, sh);
                        else canvas.DrawRect(bounds, sh);
                    }

                    canvas.Save();
                    if (cr > 0.5f)
                    {
                        using var clipPath = new SKPath();
                        clipPath.AddRoundRect(bounds, cr, cr);
                        canvas.ClipPath(clipPath, antialias: true);
                    }
                    else
                    {
                        canvas.ClipRect(bounds);
                    }
                    using (var imgPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High })
                        DrawImageCover(canvas, skImg, bounds, imgPaint);
                    canvas.Restore();

                    var st = ParseColor(el.StrokeColor, SKColors.Transparent);
                    if (st.Alpha > 0 && el.StrokeWidth > 0)
                    {
                        using var sp = new SKPaint
                        {
                            Color = st,
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = Math.Max(1f, (float)(el.StrokeWidth * scale)),
                            IsAntialias = true
                        };
                        if (cr > 0.5f) canvas.DrawRoundRect(bounds, cr, cr, sp);
                        else canvas.DrawRect(bounds, sp);
                    }
                    return;
                }
            }
            catch { }
        }

        using var bg = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), Style = SKPaintStyle.Fill };
        canvas.DrawRoundRect(bounds, 8f * scale, 8f * scale, bg);
        using var tp = new SKPaint
        {
            Color = new SKColor(0x64, 0x74, 0x8B),
            IsAntialias = true,
            Typeface = ResolveTypeface(null, true, false),
            TextSize = Math.Clamp(18f * scale, 8f, 36f),
            TextAlign = SKTextAlign.Center
        };
        canvas.DrawText("Görsel", bounds.MidX, bounds.MidY + tp.TextSize * 0.35f, tp);
    }

    private static void DrawMediaPlaceholderElement(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow)
    {
        float cr = Math.Max(4f * scale, (float)(el.CornerRadius * scale));
        using var bg = new SKPaint
        {
            Color = new SKColor(0x0F, 0x17, 0x2A),
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            ImageFilter = shadow
        };
        canvas.DrawRoundRect(bounds, cr, cr, bg);

        using var bd = new SKPaint
        {
            Color = new SKColor(0x3B, 0x82, 0xF6),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(1.5f, 3f * scale),
            IsAntialias = true
        };
        canvas.DrawRoundRect(bounds, cr, cr, bd);

        string label = string.IsNullOrWhiteSpace(el.MediaPath)
            ? (string.IsNullOrWhiteSpace(el.Text) ? "Medya / Video" : el.Text)
            : "▶ " + Path.GetFileName(el.MediaPath);
        using var tp = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true,
            Typeface = ResolveTypeface(el.FontFamily, true, false),
            TextSize = Math.Clamp(22f * scale, 8f, 44f),
            TextAlign = SKTextAlign.Center
        };
        canvas.DrawText(label, bounds.MidX, bounds.MidY + tp.TextSize * 0.35f, tp);
    }

    private static void DrawTableElement(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow)
    {
        var rows = el.TableCells is { Count: > 0 }
            ? el.TableCells
            : new List<List<string>> { new() { "Sütun 1", "Sütun 2" }, new() { "Veri 1", "Veri 2" } };

        int rowCount = rows.Count;
        int colCount = Math.Max(1, rows.Max(r => r.Count));
        float cellW = bounds.Width / colCount;
        float cellH = bounds.Height / rowCount;

        if (shadow is not null)
        {
            using var sh = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Fill, ImageFilter = shadow, IsAntialias = true };
            canvas.DrawRoundRect(bounds, 6f * scale, 6f * scale, sh);
        }

        var hdrColor = ParseColor(el.FillColor, new SKColor(0x1E, 0x3A, 0x8A));
        if (hdrColor.Alpha == 0) hdrColor = new SKColor(0x1E, 0x3A, 0x8A);
        var borderColor = ParseColor(el.StrokeColor, new SKColor(0xCB, 0xD5, 0xE1));
        if (borderColor.Alpha == 0) borderColor = new SKColor(0xCB, 0xD5, 0xE1);

        using var hdrPaint = new SKPaint { Color = hdrColor, Style = SKPaintStyle.Fill };
        using var oddPaint = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill };
        using var evenPaint = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };
        using var linePaint = new SKPaint { Color = borderColor, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, (float)(Math.Max(1, el.StrokeWidth) * scale)) };

        float fontSize = Math.Clamp((float)(el.FontSize * scale), 6f, 48f);
        using var hdrText = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true,
            Typeface = ResolveTypeface(el.FontFamily, true, false),
            TextSize = fontSize
        };
        using var cellText = new SKPaint
        {
            Color = new SKColor(0x0F, 0x17, 0x2A),
            IsAntialias = true,
            Typeface = ResolveTypeface(el.FontFamily, el.Bold, el.Italic),
            TextSize = fontSize
        };

        for (int r = 0; r < rowCount; r++)
        {
            for (int c = 0; c < colCount; c++)
            {
                var cr = new SKRect(bounds.Left + c * cellW, bounds.Top + r * cellH, bounds.Left + (c + 1) * cellW, bounds.Top + (r + 1) * cellH);
                canvas.DrawRect(cr, r == 0 ? hdrPaint : (r % 2 == 1 ? oddPaint : evenPaint));
                canvas.DrawRect(cr, linePaint);

                string txt = c < rows[r].Count ? rows[r][c] : string.Empty;
                if (!string.IsNullOrEmpty(txt))
                {
                    var paint = r == 0 ? hdrText : cellText;
                    float pad = Math.Max(4f, 10f * scale);
                    var trimmed = FitSingleLine(txt, paint, Math.Max(8f, cellW - pad * 2f));
                    canvas.DrawText(trimmed, cr.Left + pad, cr.MidY + fontSize * 0.35f, paint);
                }
            }
        }
    }

    private static void DrawTextBlock(SKCanvas canvas, CanvasElementData el, SKRect bounds, float scale, SKImageFilter? shadow, bool centerVertically = false)
    {
        if (string.IsNullOrEmpty(el.Text)) return;

        float fontSize = Math.Clamp((float)(el.FontSize * scale), 6f, 240f);
        var tf = ResolveTypeface(el.FontFamily, el.Bold, el.Italic);
        var color = ParseColor(el.TextColor, new SKColor(0x0F, 0x17, 0x2A));

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Typeface = tf,
            TextSize = fontSize,
            ImageFilter = shadow
        };

        float pad = Math.Max(2f, 6f * scale);
        float maxW = Math.Max(10f, bounds.Width - pad * 2f);
        double lhMult = Math.Clamp(el.LineHeight <= 0 ? 1.25 : el.LineHeight, 0.8, 3.0);
        float lineStep = (float)(fontSize * lhMult);
        var wrapped = WrapLines(el.Text, paint, maxW);

        float startY = centerVertically
            ? bounds.MidY - (wrapped.Count * lineStep) * 0.5f + fontSize * 0.88f
            : bounds.Top + pad + fontSize * 0.90f;

        float curY = startY;
        foreach (var line in wrapped)
        {
            if (curY - fontSize > bounds.Bottom) break;
            float lw = paint.MeasureText(line);
            float tx = (el.TextAlignment ?? "Left").ToLowerInvariant() switch
            {
                "center" => bounds.Left + (bounds.Width - lw) * 0.5f,
                "right" => bounds.Right - pad - lw,
                _ => bounds.Left + pad
            };

            canvas.DrawText(line, tx, curY, paint);
            if (el.Underline && line.Length > 0)
            {
                using var ulPaint = new SKPaint
                {
                    Color = color,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = Math.Max(1f, fontSize * 0.065f),
                    IsAntialias = true
                };
                float uy = curY + Math.Max(1.5f, fontSize * 0.12f);
                canvas.DrawLine(tx, uy, tx + lw, uy, ulPaint);
            }

            curY += lineStep;
        }
    }

    private static List<string> WrapLines(string text, SKPaint paint, float maxWidth)
    {
        var result = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrEmpty(raw))
            {
                result.Add(string.Empty);
                continue;
            }
            var words = raw.Split(' ');
            var current = words[0];
            for (int i = 1; i < words.Length; i++)
            {
                var candidate = current + " " + words[i];
                if (paint.MeasureText(candidate) <= maxWidth)
                {
                    current = candidate;
                }
                else
                {
                    result.Add(current);
                    current = words[i];
                }
            }
            result.Add(current);
        }
        return result;
    }

    private static string FitSingleLine(string text, SKPaint paint, float maxW)
    {
        var clean = text.Replace("\r", "").Replace("\n", " ");
        if (paint.MeasureText(clean) <= maxW) return clean;
        while (clean.Length > 1 && paint.MeasureText(clean + "…") > maxW)
            clean = clean[..^1];
        return clean + "…";
    }

    private static void DrawImageCover(SKCanvas canvas, SKImage img, SKRect dest, SKPaint paint)
    {
        float srcW = Math.Max(1, img.Width);
        float srcH = Math.Max(1, img.Height);
        float scale = Math.Max(dest.Width / srcW, dest.Height / srcH);
        float drawW = srcW * scale;
        float drawH = srcH * scale;
        float left = dest.MidX - drawW * 0.5f;
        float top = dest.MidY - drawH * 0.5f;
        canvas.DrawImage(img, new SKRect(left, top, left + drawW, top + drawH), paint);
    }

    private static SKColor ParseColor(string? hex, SKColor fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        return SKColor.TryParse(hex.Trim(), out var parsed) ? parsed : fallback;
    }

    public static bool ExportSlideToPng(SlideData slide, string filePath, int width = 1920, int height = 1080)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var bmp = RenderSlideToBitmap(slide, width, height);
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            using var fs = File.Open(filePath, FileMode.Create, FileAccess.Write);
            data.SaveTo(fs);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool ExportSlidesToPdf(IReadOnlyList<SlideData> slides, string filePath)
    {
        if (slides.Count == 0) return false;
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var temp = filePath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
            using (var doc = SKDocument.CreatePdf(temp))
            {
                foreach (var slide in slides)
                {
                    float pw = (float)(Math.Max(320.0, slide.Width) * 0.5);
                    float ph = (float)(Math.Max(240.0, slide.Height) * 0.5);
                    using var canvas = doc.BeginPage(pw, ph);
                    DrawSlide(canvas, slide, (int)Math.Round(pw), (int)Math.Round(ph));
                    doc.EndPage();
                }
                doc.Close();
            }
            File.Move(temp, filePath, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool ExportA4TextDocumentToPdf(string title, string subtitle, string bodyText, string filePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            const float pageW = 595f;
            const float pageH = 842f;
            const float margin = 52f;

            string? temp = null;
            try
            {
                temp = filePath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
                using (var doc = SKDocument.CreatePdf(temp))
                using (var titlePaint = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = ResolveTypeface(null, true, false), TextSize = 15f })
                using (var subPaint = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true, Typeface = ResolveTypeface(null, false, false), TextSize = 10.5f })
                using (var bodyPaint = new SKPaint { Color = new SKColor(0x1E, 0x29, 0x3B), IsAntialias = true, Typeface = ResolveTypeface(null, false, false), TextSize = 11f })
                using (var linePaint = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 1f })
                {
                    var canvas = doc.BeginPage(pageW, pageH);
                    try
                    {
                        canvas.Clear(SKColors.White);
                        float y = margin + 12f;
                        canvas.DrawText(title, margin, y, titlePaint);
                        y += 18f;
                        canvas.DrawText(subtitle, margin, y, subPaint);
                        y += 10f;
                        canvas.DrawLine(margin, y, pageW - margin, y, linePaint);
                        y += 22f;

                        var lines = WrapLines(bodyText ?? string.Empty, bodyPaint, pageW - margin * 2f);
                        foreach (var line in lines)
                        {
                            if (y > pageH - margin)
                            {
                                doc.EndPage();
                                canvas.Dispose();
                                canvas = doc.BeginPage(pageW, pageH);
                                canvas.Clear(SKColors.White);
                                y = margin + 12f;
                            }
                            canvas.DrawText(line, margin, y, bodyPaint);
                            y += 16.5f;
                        }

                        doc.EndPage();
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                    doc.Close();
                }
                File.Move(temp, filePath, overwrite: true);
                return true;
            }
            catch
            {
                if (temp is not null) { try { File.Delete(temp); } catch { } }
                throw;
            }
        }
        catch
        {
            return false;
        }
    }
}
