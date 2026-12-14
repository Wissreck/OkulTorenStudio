using System.Text;
using OkulTorenStudio.Core.Config;
using SkiaSharp;

namespace OkulTorenStudio.Core.Ceremony;

public static class StageRenderer
{
    public static SKBitmap RenderLogoHoldBitmap(
        SchoolProfile profile,
        string heading,
        string subheading,
        int width = 1920,
        int height = 1080)
    {
        var bmp = new SKBitmap(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        float sx = width / 1920f;
        float sy = height / 1080f;
        canvas.Scale(sx, sy);

        const float w = 1920f;
        const float h = 1080f;

        using (var bgShader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0),
            new SKPoint(w, h),
            new[] { new SKColor(0x0B, 0x16, 0x2C), new SKColor(0x16, 0x2B, 0x52), new SKColor(0x0F, 0x17, 0x2A) },
            new[] { 0f, 0.55f, 1f },
            SKShaderTileMode.Clamp))
        using (var bgPaint = new SKPaint { IsAntialias = true, Shader = bgShader })
        {
            canvas.DrawRect(0, 0, w, h, bgPaint);
        }

        // Subtle gold framing bars
        using (var accentPaint = new SKPaint { Color = new SKColor(0xF5, 0x9E, 0x0B, 210), IsAntialias = true })
        {
            canvas.DrawRect(120, 74, w - 240, 4, accentPaint);
            canvas.DrawRect(120, h - 78, w - 240, 4, accentPaint);
        }

        float centerY = 230f;
        if (!string.IsNullOrWhiteSpace(profile.LogoBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(profile.LogoBase64);
                using var logoBmp = SKBitmap.Decode(bytes);
                if (logoBmp is not null)
                {
                    float maxBox = 240f;
                    float scale = Math.Min(maxBox / Math.Max(1, logoBmp.Width), maxBox / Math.Max(1, logoBmp.Height));
                    float dw = logoBmp.Width * scale;
                    float dh = logoBmp.Height * scale;
                    float lx = (w - dw) / 2f;
                    float ly = 138f;

                    using var haloPaint = new SKPaint { Color = new SKColor(255, 255, 255, 22), IsAntialias = true };
                    canvas.DrawRoundRect(new SKRect(lx - 26, ly - 22, lx + dw + 26, ly + dh + 22), 28, 28, haloPaint);

                    using var imgPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                    canvas.DrawBitmap(logoBmp, new SKRect(lx, ly, lx + dw, ly + dh), imgPaint);
                    centerY = ly + dh + 95f;
                }
            }
            catch
            {
                centerY = 340f;
            }
        }
        else
        {
            centerY = 350f;
        }

        var trCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        if (!string.IsNullOrWhiteSpace(profile.SchoolName))
        {
            using var schoolPaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xFB, 0xBF, 0x24),
                TextSize = 36f,
                FakeBoldText = true
            };
            DrawCenteredText(canvas, profile.SchoolName.ToUpper(trCulture), w, centerY, schoolPaint);
            centerY += 86f;
        }

        var mainText = string.IsNullOrWhiteSpace(heading) ? "HOŞ GELDİNİZ" : heading.Trim();
        using (var headPaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White,
            TextSize = 72f,
            FakeBoldText = true
        })
        {
            foreach (var line in WrapLines(mainText, headPaint, 1620f))
            {
                DrawCenteredText(canvas, line, w, centerY, headPaint);
                centerY += 92f;
            }
        }

        var sub = !string.IsNullOrWhiteSpace(subheading)
            ? subheading.Trim()
            : (!string.IsNullOrWhiteSpace(profile.Motto) ? profile.Motto.Trim() : profile.AcademicYear);

        if (!string.IsNullOrWhiteSpace(sub))
        {
            centerY += 18f;
            using var subPaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xCB, 0xD5, 0xE1),
                TextSize = 36f
            };
            foreach (var line in WrapLines(sub, subPaint, 1520f))
            {
                DrawCenteredText(canvas, line, w, centerY, subPaint);
                centerY += 48f;
            }
        }

        return bmp;
    }

    public static SKBitmap RenderSilenceOrAnthemBitmap(
        SchoolProfile profile,
        bool isAnthemPhase,
        int remainingSec,
        int totalSec,
        int width = 1920,
        int height = 1080)
    {
        var bmp = new SKBitmap(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(width / 1920f, height / 1080f);

        const float w = 1920f;
        const float h = 1080f;

        using (var bgPaint = new SKPaint { IsAntialias = true })
        {
            var topColor = isAnthemPhase ? new SKColor(0x28, 0x09, 0x10) : new SKColor(0x09, 0x0D, 0x16);
            var botColor = isAnthemPhase ? new SKColor(0x11, 0x18, 0x27) : new SKColor(0x12, 0x19, 0x28);
            bgPaint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, h),
                new[] { topColor, botColor }, SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, w, h, bgPaint);
        }

        var accentColor = isAnthemPhase ? new SKColor(0xDC, 0x26, 0x26) : new SKColor(0xD9, 0x77, 0x06);
        using (var linePaint = new SKPaint { Color = accentColor, IsAntialias = true })
        {
            canvas.DrawRect(180, 96, w - 360, 4, linePaint);
            canvas.DrawRect(180, h - 100, w - 360, 4, linePaint);
        }

        if (!string.IsNullOrWhiteSpace(profile.SchoolName))
        {
            using var schPaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0x94, 0xA3, 0xB8),
                TextSize = 30f,
                FakeBoldText = true
            };
            DrawCenteredText(canvas, profile.SchoolName.ToUpperInvariant(), w, 175f, schPaint);
        }

        if (!isAnthemPhase)
        {
            using var titlePaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xF8, 0xFA, 0xFC),
                TextSize = 72f,
                FakeBoldText = true
            };
            DrawCenteredText(canvas, "SAYGI DURUŞU", w, 390f, titlePaint);

            int rem = Math.Max(0, remainingSec);
            int tot = Math.Max(1, totalSec);
            var timeStr = $"{rem / 60:D2}:{rem % 60:D2}";
            using var clockPaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xFB, 0xBF, 0x24),
                TextSize = 152f,
                FakeBoldText = true
            };
            DrawCenteredText(canvas, timeStr, w, 585f, clockPaint);

            // Thin progress bar
            const float barW = 720f;
            const float barH = 12f;
            float barX = (w - barW) / 2f;
            const float barY = 665f;
            using var trackPaint = new SKPaint { Color = new SKColor(255, 255, 255, 35), IsAntialias = true };
            canvas.DrawRoundRect(new SKRect(barX, barY, barX + barW, barY + barH), 6, 6, trackPaint);

            float frac = Math.Clamp(1f - (float)rem / tot, 0f, 1f);
            using var fillPaint = new SKPaint { Color = new SKColor(0xF5, 0x9E, 0x0B), IsAntialias = true };
            canvas.DrawRoundRect(new SKRect(barX, barY, barX + barW * frac, barY + barH), 6, 6, fillPaint);

            using var hintPaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xCB, 0xD5, 0xE1),
                TextSize = 32f
            };
            DrawCenteredText(canvas, "Lütfen ayağa kalkınız", w, 775f, hintPaint);
        }
        else
        {
            using var badgePaint = new SKPaint { Color = new SKColor(0xDC, 0x26, 0x26), IsAntialias = true };
            canvas.DrawRoundRect(new SKRect(760, 290, 1160, 344), 27, 27, badgePaint);

            using var badgeText = new SKPaint { Color = SKColors.White, IsAntialias = true, TextSize = 24f, FakeBoldText = true };
            DrawCenteredText(canvas, "MİLLÎ MARŞIMIZ", w, 326f, badgeText);

            using var anthemTitle = new SKPaint
            {
                IsAntialias = true,
                Color = SKColors.White,
                TextSize = 96f,
                FakeBoldText = true
            };
            DrawCenteredText(canvas, "İSTİKLAL MARŞI", w, 520f, anthemTitle);

            using var versePaint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xE2, 0xE8, 0xF0),
                TextSize = 36f
            };
            DrawCenteredText(canvas, "Korkma, sönmez bu şafaklarda yüzen al sancak!", w, 650f, versePaint);
        }

        return bmp;
    }

    public static SKBitmap RenderVideoPlaceholderBitmap(
        string title,
        string statusText,
        int width = 1920,
        int height = 1080)
    {
        var bmp = new SKBitmap(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Scale(width / 1920f, height / 1080f);

        canvas.Clear(new SKColor(0x0B, 0x11, 0x20));
        using var circlePaint = new SKPaint { Color = new SKColor(0x25, 0x63, 0xEB, 210), IsAntialias = true };
        canvas.DrawCircle(960f, 430f, 78f, circlePaint);

        using var tri = new SKPath();
        tri.MoveTo(938f, 388f);
        tri.LineTo(1008f, 430f);
        tri.LineTo(938f, 472f);
        tri.Close();
        using var triPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawPath(tri, triPaint);

        using var titlePaint = new SKPaint { Color = SKColors.White, IsAntialias = true, TextSize = 48f, FakeBoldText = true };
        DrawCenteredText(canvas, string.IsNullOrWhiteSpace(title) ? "Video Gösterimi" : title, 1920f, 600f, titlePaint);

        using var subPaint = new SKPaint { Color = new SKColor(0x94, 0xA3, 0xB8), IsAntialias = true, TextSize = 30f };
        DrawCenteredText(canvas, string.IsNullOrWhiteSpace(statusText) ? "Sahnede Video Oynatılıyor" : statusText, 1920f, 665f, subPaint);

        return bmp;
    }

    public static void DrawLowerThirdOverlay(SKCanvas canvas, float width, float height, string kjTitle, string kjSubtitle)
    {
        if (string.IsNullOrWhiteSpace(kjTitle) && string.IsNullOrWhiteSpace(kjSubtitle)) return;

        float scale = Math.Min(width / 1920f, height / 1080f);
        float marginX = 72f * scale;
        float marginBottom = 64f * scale;
        float padX = 28f * scale;
        float padY = 18f * scale;
        float accentW = 10f * scale;

        using var titlePaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White,
            TextSize = Math.Max(14f, 40f * scale),
            FakeBoldText = true
        };
        using var subPaint = new SKPaint
        {
            IsAntialias = true,
            Color = new SKColor(0xCB, 0xD5, 0xE1),
            TextSize = Math.Max(11f, 26f * scale)
        };

        float w1 = string.IsNullOrWhiteSpace(kjTitle) ? 0f : titlePaint.MeasureText(kjTitle.Trim());
        float w2 = string.IsNullOrWhiteSpace(kjSubtitle) ? 0f : subPaint.MeasureText(kjSubtitle.Trim());
        float boxW = Math.Clamp(Math.Max(w1, w2) + padX * 2 + accentW + 16f * scale, 260f * scale, width * 0.72f);

        bool hasTitle = !string.IsNullOrWhiteSpace(kjTitle);
        bool hasSub = !string.IsNullOrWhiteSpace(kjSubtitle);
        float boxH = padY * 2 + (hasTitle ? titlePaint.TextSize * 1.15f : 0f) + (hasSub ? subPaint.TextSize * 1.35f : 0f);
        float top = height - marginBottom - boxH;
        var rect = new SKRect(marginX, top, marginX + boxW, top + boxH);

        using var bgPaint = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A, 228), IsAntialias = true };
        canvas.DrawRoundRect(rect, 12f * scale, 12f * scale, bgPaint);

        using var barPaint = new SKPaint { Color = new SKColor(0x25, 0x63, 0xEB), IsAntialias = true };
        canvas.DrawRoundRect(new SKRect(rect.Left, rect.Top, rect.Left + accentW, rect.Bottom), 6f * scale, 6f * scale, barPaint);

        float textX = rect.Left + accentW + padX * 0.75f;
        float curY = rect.Top + padY;
        if (hasTitle)
        {
            curY += titlePaint.TextSize;
            canvas.DrawText(kjTitle.Trim(), textX, curY, titlePaint);
            curY += 10f * scale;
        }
        if (hasSub)
        {
            curY += subPaint.TextSize;
            canvas.DrawText(kjSubtitle.Trim(), textX, curY, subPaint);
        }
    }

    private static void DrawCenteredText(SKCanvas canvas, string text, float canvasW, float y, SKPaint paint)
    {
        float tw = paint.MeasureText(text);
        canvas.DrawText(text, (canvasW - tw) / 2f, y, paint);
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
}
