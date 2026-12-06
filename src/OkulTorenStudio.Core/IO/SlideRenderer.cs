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
                bgPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(w, h),
                    new[] { c1, c2 }, SKShaderTileMode.Clamp);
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
                        canvas.DrawBitmap(img, pageRect, bgPaint);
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
        var fill = ParseColor(el.FillColor, SKColors.Transparent).WithAlpha((byte)(ParseColor(el.FillColor, SKColors.Transparent).Alpha * alpha / 255));
        var stroke = ParseColor(el.StrokeColor, SKColors.Transparent).WithAlpha((byte)(ParseColor(el.StrokeColor, SKColors.Transparent).Alpha * alpha / 255));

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
        if (fill.Alpha > 0 || (stroke.Alpha > 0 && el.StrokeWidth > 0))
        {
            using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = fill };
            using var strokePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = stroke, StrokeWidth = (float)el.StrokeWidth };

            if (el.ShapeKind == ShapeKind.Ellipse && el.Type == ElementType.Shape)
            {
                if (fill.Alpha > 0) canvas.DrawOval(rect, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawOval(rect, strokePaint);
            }
            else if (el.ShapeKind == ShapeKind.Triangle && el.Type == ElementType.Shape)
            {
                using var path = new SKPath();
                path.MoveTo(rect.MidX, rect.Top);
                path.LineTo(rect.Right, rect.Bottom);
                path.LineTo(rect.Left, rect.Bottom);
                path.Close();
                if (fill.Alpha > 0) canvas.DrawPath(path, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawPath(path, strokePaint);
            }
            else if (el.ShapeKind == ShapeKind.Diamond && el.Type == ElementType.Shape)
            {
                using var path = new SKPath();
                path.MoveTo(rect.MidX, rect.Top);
                path.LineTo(rect.Right, rect.MidY);
                path.LineTo(rect.MidX, rect.Bottom);
                path.LineTo(rect.Left, rect.MidY);
                path.Close();
                if (fill.Alpha > 0) canvas.DrawPath(path, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawPath(path, strokePaint);
            }
            else
            {
                float r = el.ShapeKind == ShapeKind.RoundedRect ? (float)el.CornerRadius : 0f;
                if (fill.Alpha > 0) canvas.DrawRoundRect(rect, r, r, fillPaint);
                if (stroke.Alpha > 0 && el.StrokeWidth > 0) canvas.DrawRoundRect(rect, r, r, strokePaint);
            }
        }

        // Text rendering with word wrap
        if (!string.IsNullOrEmpty(el.Text))
        {
            var tc = ParseColor(el.TextColor, new SKColor(0x0F, 0x17, 0x2A));
            tc = tc.WithAlpha((byte)(tc.Alpha * alpha / 255));
            var style = new SKFontStyle(
                el.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal,
                el.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
            using var tf = SKTypeface.FromFamilyName(el.FontFamily, style) ?? SKTypeface.Default;
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = tc,
                Typeface = tf,
                TextSize = (float)Math.Clamp(el.FontSize, 8, 220)
            };

            float pad = 12f;
            float maxW = Math.Max(20f, rect.Width - pad * 2);
            var lines = WrapLines(el.Text, paint, maxW);
            float lineH = paint.TextSize * 1.28f;
            float y = rect.Top + pad + paint.TextSize;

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
                y += lineH;
            }
        }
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

        using var titlePaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x0F, 0x17, 0x2A), TextSize = 15f, FakeBoldText = true };
        using var subPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x47, 0x55, 0x69), TextSize = 10f };
        using var bodyPaint = new SKPaint { IsAntialias = true, Color = new SKColor(0x1E, 0x29, 0x3B), TextSize = 10.5f };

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
