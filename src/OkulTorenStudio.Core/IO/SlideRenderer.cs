using System.Text;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class SlideRenderer
{
    public static SKColor ParseColor(string? hex, SKColor fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        return SKColor.TryParse(hex.Trim(), out var c) ? c : fallback;
    }

    public static SKTypeface ResolveTypeface(string? family, SKFontStyle style)
    {
        var fm = SKFontManager.Default;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(family))
            candidates.Add(family.Trim());
        candidates.AddRange(new[] { "DejaVu Sans", "Liberation Sans", "Noto Sans", "Segoe UI", "Arial", "Ubuntu", "Inter" });

        foreach (var cand in candidates)
        {
            var tf = fm.MatchFamily(cand, style);
            if (tf is not null) return tf;
        }
        return SKTypeface.Default;
    }

    public static SKBitmap RenderSlideToBitmap(SlideData slide, int targetWidth = 1920, int targetHeight = 1080)
    {
        var bmp = new SKBitmap(Math.Max(1, targetWidth), Math.Max(1, targetHeight), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        float sx = (float)(targetWidth / Math.Max(1.0, slide.Width));
        float sy = (float)(targetHeight / Math.Max(1.0, slide.Height));
        canvas.Scale(sx, sy);
        DrawSlide(canvas, slide);
        return bmp;
    }

    public static void DrawSlide(SKCanvas canvas, SlideData slide)
    {
        float w = (float)Math.Max(1.0, slide.Width);
        float h = (float)Math.Max(1.0, slide.Height);
        var pageRect = new SKRect(0, 0, w, h);

        // Background
        using (var bgPaint = new SKPaint { IsAntialias = true })
        {
            var c1 = ParseColor(slide.Background.PrimaryColor, SKColors.White);
            var c2 = ParseColor(slide.Background.SecondaryColor, new SKColor(0xE2, 0xE8, 0xF0));
            if (slide.Background.Mode == BackgroundFillMode.LinearGradient)
            {
                double rad = slide.Background.GradientAngle * Math.PI / 180.0;
                float cx = w * 0.5f;
                float cy = h * 0.5f;
                float dx = (float)(Math.Cos(rad) * w * 0.5);
                float dy = (float)(Math.Sin(rad) * h * 0.5);
                bgPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(cx - dx, cy - dy),
                    new SKPoint(cx + dx, cy + dy),
                    new[] { c1, c2 },
                    SKShaderTileMode.Clamp);
                canvas.DrawRect(pageRect, bgPaint);
            }
            else if (slide.Background.Mode == BackgroundFillMode.Image && !string.IsNullOrEmpty(slide.Background.ImageBase64))
            {
                canvas.Clear(c1);
                try
                {
                    var bytes = Convert.FromBase64String(slide.Background.ImageBase64);
                    using var img = SKBitmap.Decode(bytes);
                    if (img is not null)
                    {
                        bgPaint.FilterQuality = SKFilterQuality.High;
                        canvas.DrawBitmap(img, pageRect, bgPaint);
                    }
                }
                catch { }
            }
            else
            {
                bgPaint.Color = c1;
                canvas.DrawRect(pageRect, bgPaint);
            }
        }

        // Elements
        foreach (var el in slide.Elements.OrderBy(e => e.ZIndex))
        {
            canvas.Save();
            var rect = new SKRect((float)el.X, (float)el.Y, (float)(el.X + el.Width), (float)(el.Y + el.Height));
            if (Math.Abs(el.Rotation) > 0.01)
            {
                canvas.RotateDegrees((float)el.Rotation, rect.MidX, rect.MidY);
            }

            byte alpha = (byte)Math.Clamp((int)Math.Round(el.Opacity * 255.0), 0, 255);
            DrawElement(canvas, el, rect, alpha);
            canvas.Restore();
        }
    }

    private static void DrawElement(SKCanvas canvas, CanvasElementData el, SKRect rect, byte alpha)
    {
        var rawFill = ParseColor(el.FillColor, SKColors.Transparent);
        var rawStroke = ParseColor(el.StrokeColor, SKColors.Transparent);
        var fill = rawFill.WithAlpha((byte)(rawFill.Alpha * alpha / 255));
        var stroke = rawStroke.WithAlpha((byte)(rawStroke.Alpha * alpha / 255));

        if (el.Type == ElementType.Table)
        {
            DrawTable(canvas, el, rect, fill, stroke, alpha);
            return;
        }

        if (el.Type == ElementType.Image && !string.IsNullOrEmpty(el.ImageBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(el.ImageBase64);
                using var bmp = SKBitmap.Decode(bytes);
                if (bmp is not null)
                {
                    using var p = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High, Color = SKColors.White.WithAlpha(alpha) };
                    canvas.DrawBitmap(bmp, rect, p);
                    return;
                }
            }
            catch { }
        }

        // Fill & stroke for shapes or boxed text
        if (el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Line)
        {
            var lineColor = stroke.Alpha > 0 ? stroke : (fill.Alpha > 0 ? fill : new SKColor(0x0F, 0x17, 0x2A, alpha));
            using var linePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                Color = lineColor,
                StrokeWidth = Math.Max(4f, (float)el.StrokeWidth),
                StrokeCap = SKStrokeCap.Round
            };
            canvas.DrawLine(rect.Left, rect.MidY, rect.Right, rect.MidY, linePaint);
        }
        else if (fill.Alpha > 0 || (stroke.Alpha > 0 && el.StrokeWidth > 0))
        {
            using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = fill };
            using var strokePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = stroke, StrokeWidth = (float)el.StrokeWidth };

            if (el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Ellipse)
            {
                if (fill.Alpha > 0) canvas.DrawOval(rect, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawOval(rect, strokePaint);
            }
            else if (el.Type == ElementType.Shape && el.ShapeKind is ShapeKind.Triangle or ShapeKind.Diamond or ShapeKind.Star or ShapeKind.ArrowRight or ShapeKind.BannerRibbon or ShapeKind.BadgeRosette)
            {
                using var path = BuildShapePath(el.ShapeKind, rect);
                if (fill.Alpha > 0) canvas.DrawPath(path, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawPath(path, strokePaint);

                if (el.ShapeKind == ShapeKind.BadgeRosette)
                {
                    float r = Math.Min(rect.Width, rect.Height) * 0.34f;
                    var ringCol = stroke.Alpha > 0 ? stroke.WithAlpha((byte)(stroke.Alpha * 0.65f)) : new SKColor(255, 255, 255, (byte)(alpha * 0.55f));
                    using var innerRing = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = ringCol, StrokeWidth = Math.Max(2f, (float)el.StrokeWidth * 0.8f) };
                    canvas.DrawCircle(rect.MidX, rect.MidY, r, innerRing);
                }
            }
            else
            {
                float r = el.ShapeKind == ShapeKind.RoundedRect ? (float)el.CornerRadius : 0f;
                if (fill.Alpha > 0) canvas.DrawRoundRect(rect, r, r, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawRoundRect(rect, r, r, strokePaint);
            }
        }

        // Text rendering with word wrap & underline
        if (!string.IsNullOrEmpty(el.Text))
        {
            var tc = ParseColor(el.TextColor, new SKColor(0x0F, 0x17, 0x2A));
            tc = tc.WithAlpha((byte)(tc.Alpha * alpha / 255));
            var style = new SKFontStyle(
                el.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal,
                el.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
            using var tf = ResolveTypeface(el.FontFamily, style);
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = tc,
                Typeface = tf,
                TextSize = (float)Math.Clamp(el.FontSize, 8, 220)
            };

            float pad = el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.BannerRibbon
                ? Math.Max(14f, rect.Width * 0.10f)
                : 12f;
            float maxW = Math.Max(20f, rect.Width - pad * 2);
            var lines = WrapLines(el.Text, paint, maxW);
            float lineH = paint.TextSize * 1.28f;

            float y;
            if (el.Type == ElementType.Shape)
            {
                float blockH = lines.Count * lineH;
                y = rect.MidY - blockH * 0.5f + paint.TextSize * 0.85f;
                if (y < rect.Top + pad + paint.TextSize)
                    y = rect.Top + pad + paint.TextSize;
            }
            else
            {
                y = rect.Top + pad + paint.TextSize;
            }

            using var underlinePaint = el.Underline
                ? new SKPaint
                {
                    IsAntialias = true,
                    Color = tc,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = Math.Max(1.5f, paint.TextSize * 0.06f)
                }
                : null;

            foreach (var line in lines)
            {
                if (y > rect.Bottom + lineH) break;
                float lw = paint.MeasureText(line);
                float x = el.TextAlignment switch
                {
                    "Center" => rect.Left + (rect.Width - lw) / 2f,
                    "Right" => rect.Right - pad - lw,
                    _ => rect.Left + pad
                };
                canvas.DrawText(line, x, y, paint);
                if (underlinePaint is not null && !string.IsNullOrWhiteSpace(line))
                {
                    float uy = y + Math.Max(2f, paint.TextSize * 0.10f);
                    canvas.DrawLine(x, uy, x + lw, uy, underlinePaint);
                }
                y += lineH;
            }
        }
    }

    private static SKPath BuildShapePath(ShapeKind kind, SKRect rect)
    {
        var path = new SKPath();
        switch (kind)
        {
            case ShapeKind.Triangle:
                path.MoveTo(rect.MidX, rect.Top);
                path.LineTo(rect.Right, rect.Bottom);
                path.LineTo(rect.Left, rect.Bottom);
                path.Close();
                break;

            case ShapeKind.Diamond:
                path.MoveTo(rect.MidX, rect.Top);
                path.LineTo(rect.Right, rect.MidY);
                path.LineTo(rect.MidX, rect.Bottom);
                path.LineTo(rect.Left, rect.MidY);
                path.Close();
                break;

            case ShapeKind.Star:
            {
                float rx = rect.Width * 0.5f;
                float ry = rect.Height * 0.5f;
                for (int i = 0; i < 10; i++)
                {
                    double ang = (-90.0 + i * 36.0) * Math.PI / 180.0;
                    float scale = (i % 2 == 0) ? 1.0f : 0.42f;
                    float px = rect.MidX + (float)Math.Cos(ang) * rx * scale;
                    float py = rect.MidY + (float)Math.Sin(ang) * ry * scale;
                    if (i == 0) path.MoveTo(px, py);
                    else path.LineTo(px, py);
                }
                path.Close();
                break;
            }

            case ShapeKind.ArrowRight:
            {
                float shaftTop = rect.Top + rect.Height * 0.25f;
                float shaftBot = rect.Bottom - rect.Height * 0.25f;
                float headX = rect.Left + rect.Width * 0.62f;
                path.MoveTo(rect.Left, shaftTop);
                path.LineTo(headX, shaftTop);
                path.LineTo(headX, rect.Top);
                path.LineTo(rect.Right, rect.MidY);
                path.LineTo(headX, rect.Bottom);
                path.LineTo(headX, shaftBot);
                path.LineTo(rect.Left, shaftBot);
                path.Close();
                break;
            }

            case ShapeKind.BannerRibbon:
            {
                float notch = Math.Min(rect.Width * 0.14f, rect.Height * 0.45f);
                path.MoveTo(rect.Left, rect.Top);
                path.LineTo(rect.Right, rect.Top);
                path.LineTo(rect.Right - notch, rect.MidY);
                path.LineTo(rect.Right, rect.Bottom);
                path.LineTo(rect.Left, rect.Bottom);
                path.LineTo(rect.Left + notch, rect.MidY);
                path.Close();
                break;
            }

            case ShapeKind.BadgeRosette:
            {
                float rx = rect.Width * 0.5f;
                float ry = rect.Height * 0.5f;
                const int pts = 32; // 16 scallops
                for (int i = 0; i < pts; i++)
                {
                    double ang = (i * (360.0 / pts) - 90.0) * Math.PI / 180.0;
                    float scale = (i % 2 == 0) ? 1.0f : 0.86f;
                    float px = rect.MidX + (float)Math.Cos(ang) * rx * scale;
                    float py = rect.MidY + (float)Math.Sin(ang) * ry * scale;
                    if (i == 0) path.MoveTo(px, py);
                    else path.LineTo(px, py);
                }
                path.Close();
                break;
            }
        }
        return path;
    }

    private static void DrawTable(SKCanvas canvas, CanvasElementData el, SKRect rect, SKColor fill, SKColor stroke, byte alpha)
    {
        var rows = el.TableCells is { Count: > 0 }
            ? el.TableCells
            : new List<List<string>>
            {
                new() { "Başlık 1", "Başlık 2", "Başlık 3" },
                new() { "Veri 1", "Veri 2", "Veri 3" },
                new() { "Veri 4", "Veri 5", "Veri 6" }
            };

        int rowCount = rows.Count;
        int colCount = Math.Max(1, rows.Max(r => r.Count));
        float rowH = rect.Height / rowCount;
        float colW = rect.Width / colCount;

        var hdrColor = fill.Alpha > 0 ? fill : new SKColor(0x1E, 0x3A, 0x8A, alpha);
        var borderColor = stroke.Alpha > 0 ? stroke : new SKColor(0xCB, 0xD5, 0xE1, alpha);

        using var hdrFill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = hdrColor };
        using var evenFill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0xFF, 0xFF, 0xFF, alpha) };
        using var oddFill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(0xF8, 0xFA, 0xFC, alpha) };
        using var borderPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = borderColor, StrokeWidth = Math.Max(1.5f, (float)el.StrokeWidth) };

        using var tfReg = ResolveTypeface(el.FontFamily, SKFontStyle.Normal);
        using var tfBold = ResolveTypeface(el.FontFamily, SKFontStyle.Bold);
        float textSize = Math.Clamp((float)el.FontSize, 12f, Math.Min(42f, rowH * 0.42f));
        using var hdrText = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = textSize, Color = new SKColor(0xFF, 0xFF, 0xFF, alpha) };
        using var cellText = new SKPaint { IsAntialias = true, Typeface = tfReg, TextSize = textSize, Color = new SKColor(0x0F, 0x17, 0x2A, alpha) };

        for (int r = 0; r < rowCount; r++)
        {
            float cy = rect.Top + r * rowH;
            var bgPaint = r == 0 ? hdrFill : (r % 2 == 1 ? evenFill : oddFill);
            var txtPaint = r == 0 ? hdrText : cellText;

            for (int c = 0; c < colCount; c++)
            {
                float cx = rect.Left + c * colW;
                var cellRect = new SKRect(cx, cy, cx + colW, cy + rowH);
                canvas.DrawRect(cellRect, bgPaint);
                canvas.DrawRect(cellRect, borderPaint);

                var val = c < rows[r].Count ? (rows[r][c] ?? string.Empty) : string.Empty;
                if (!string.IsNullOrEmpty(val))
                {
                    var fitted = FitTextToWidth(val, txtPaint, colW - 18f);
                    canvas.Save();
                    canvas.ClipRect(cellRect);
                    float ty = cellRect.MidY + txtPaint.TextSize * 0.34f;
                    canvas.DrawText(fitted, cx + 10f, ty, txtPaint);
                    canvas.Restore();
                }
            }
        }
    }

    private static string FitTextToWidth(string text, SKPaint paint, float maxWidth)
    {
        if (maxWidth <= 8f || string.IsNullOrEmpty(text)) return string.Empty;
        if (paint.MeasureText(text) <= maxWidth) return text;
        const string ell = "…";
        int len = text.Length;
        while (len > 1 && paint.MeasureText(text[..len] + ell) > maxWidth)
            len--;
        return len <= 1 ? ell : text[..len] + ell;
    }

    private static List<string> WrapLines(string text, SKPaint paint, float maxWidth)
    {
        var result = new List<string>();
        foreach (var rawPara in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrEmpty(rawPara))
            {
                result.Add(string.Empty);
                continue;
            }
            var words = rawPara.Split(' ');
            var current = new StringBuilder();
            foreach (var word in words)
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (paint.MeasureText(candidate) <= maxWidth || current.Length == 0)
                {
                    current.Clear();
                    current.Append(candidate);
                }
                else
                {
                    result.Add(current.ToString());
                    current.Clear();
                    current.Append(word);
                }
            }
            if (current.Length > 0) result.Add(current.ToString());
        }
        return result;
    }

    public static bool ExportSlideToPng(SlideData slide, string filePath, int width = 1920, int height = 1080)
    {
        using var bmp = RenderSlideToBitmap(slide, width, height);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 95);
        using var fs = File.Open(filePath, FileMode.Create, FileAccess.Write);
        data.SaveTo(fs);
        return true;
    }

    public static bool ExportSlidesToPdf(IReadOnlyList<SlideData> slides, string filePath)
    {
        if (slides.Count == 0) return false;
        using var fs = File.Open(filePath, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);
        foreach (var slide in slides)
        {
            float pw = (float)Math.Max(100, slide.Width * 0.5);
            float ph = (float)Math.Max(100, slide.Height * 0.5);
            using var canvas = doc.BeginPage(pw, ph);
            canvas.Scale(0.5f, 0.5f);
            DrawSlide(canvas, slide);
            doc.EndPage();
        }
        doc.Close();
        return true;
    }

    /// <summary>
    /// Exports a clean A4 official school document (petition, timetable, exam plan, duty roster) to PDF via SkiaSharp.
    /// </summary>
    public static bool ExportA4TextDocumentToPdf(string title, string subtitle, string bodyText, string filePath)
    {
        using var fs = File.Open(filePath, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);
        const float pageW = 595f;  // A4 pt
        const float pageH = 842f;
        const float margin = 48f;
        const float maxW = pageW - margin * 2;

        using var tfReg = ResolveTypeface(null, SKFontStyle.Normal);
        using var tfBold = ResolveTypeface(null, SKFontStyle.Bold);
        using var titlePaint = new SKPaint { IsAntialias = true, Typeface = tfBold, Color = new SKColor(0x0F, 0x17, 0x2A), TextSize = 15f };
        using var subPaint = new SKPaint { IsAntialias = true, Typeface = tfReg, Color = new SKColor(0x47, 0x55, 0x69), TextSize = 10f };
        using var bodyPaint = new SKPaint { IsAntialias = true, Typeface = tfReg, Color = new SKColor(0x1E, 0x29, 0x3B), TextSize = 10.5f };

        var lines = WrapLines(bodyText, bodyPaint, maxW);
        int idx = 0;
        bool firstPage = true;
        while (idx < lines.Count || firstPage)
        {
            using var canvas = doc.BeginPage(pageW, pageH);
            canvas.Clear(SKColors.White);
            float y = margin + 12f;
            if (firstPage)
            {
                if (!string.IsNullOrWhiteSpace(title))
                {
                    canvas.DrawText(title, margin, y, titlePaint);
                    y += 20f;
                }
                if (!string.IsNullOrWhiteSpace(subtitle))
                {
                    canvas.DrawText(subtitle, margin, y, subPaint);
                    y += 18f;
                }
                using var lineP = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 1f };
                canvas.DrawLine(margin, y, pageW - margin, y, lineP);
                y += 18f;
                firstPage = false;
            }

            while (idx < lines.Count && y < pageH - margin)
            {
                canvas.DrawText(lines[idx], margin, y, bodyPaint);
                y += 15f;
                idx++;
            }
            doc.EndPage();
        }
        doc.Close();
        return true;
    }
}
