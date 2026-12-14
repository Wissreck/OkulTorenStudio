using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class TexturedGradientRenderer
{
    private static readonly float[] FiveStopPositions = { 0f, 0.25f, 0.50f, 0.75f, 1.0f };

    // 7-segment bitmasks: bit0=top(a), bit1=topRight(b), bit2=botRight(c), bit3=bot(d), bit4=botLeft(e), bit5=topLeft(f), bit6=mid(g)
    private static readonly byte[] SevenSegmentDigits =
    {
        0b0111111, // 0
        0b0000110, // 1
        0b1011011, // 2
        0b1001111, // 3
        0b1100110, // 4
        0b1101101, // 5
        0b1111101, // 6
        0b0000111, // 7
        0b1111111, // 8
        0b1101111  // 9
    };

    public static SKBitmap RenderToBitmap(
        TexturedGradientPreset preset,
        int width,
        int height,
        float textureOpacity = 1.0f,
        float scale = 1.0f)
    {
        int w = Math.Max(1, width);
        int h = Math.Max(1, height);
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        DrawTexturedGradient(canvas, new SKRect(0, 0, w, h), preset, textureOpacity, scale);
        return bmp;
    }

    public static void DrawTexturedGradient(
        SKCanvas canvas,
        SKRect bounds,
        TexturedGradientPreset preset,
        float textureOpacity = 1.0f,
        float scale = 1.0f)
    {
        if (bounds.Width <= 0f || bounds.Height <= 0f) return;

        var def = GradientThemePalettes.Get(preset);
        var colors = new SKColor[5];
        for (int i = 0; i < 5; i++)
        {
            colors[i] = SKColor.TryParse(def.Stops[i], out var c) ? c : SKColors.Black;
        }

        // 1. Base 5-stop 180deg vertical linear gradient
        using (var bgShader = SKShader.CreateLinearGradient(
            new SKPoint(bounds.Left, bounds.Top),
            new SKPoint(bounds.Left, bounds.Bottom),
            colors,
            FiveStopPositions,
            SKShaderTileMode.Clamp))
        using (var bgPaint = new SKPaint { Shader = bgShader, IsAntialias = true })
        {
            canvas.DrawRect(bounds, bgPaint);
        }

        float texOp = Math.Clamp(textureOpacity, 0f, 1.5f);
        if (preset == TexturedGradientPreset.None || def.TextureKind == TexturedGradientTextureKind.None || texOp <= 0.001f)
            return;

        float effScale = Math.Clamp(scale, 0.35f, 4.0f);

        // 2. Isolated texture overlay layer with vertical edge fade-out mask
        canvas.Save();
        canvas.ClipRect(bounds);

        using var layerPaint = new SKPaint();
        canvas.SaveLayer(bounds, layerPaint);

        switch (def.TextureKind)
        {
            case TexturedGradientTextureKind.DiagonalHatching:
                DrawDiagonalHatching(canvas, bounds, texOp, effScale);
                break;
            case TexturedGradientTextureKind.DigitsGrid:
                DrawDigitsGrid(canvas, bounds, texOp, effScale);
                break;
            case TexturedGradientTextureKind.DotMatrixHalftone:
                DrawDotMatrixHalftone(canvas, bounds, texOp, effScale);
                break;
            case TexturedGradientTextureKind.ContourBands:
                DrawContourBands(canvas, bounds, texOp, effScale);
                break;
            case TexturedGradientTextureKind.CrtScanlines:
                DrawCrtScanlines(canvas, bounds, texOp, effScale);
                break;
        }

        // Soft fade-out towards top and bottom edges via DstIn alpha mask
        float fadeEdge = preset == TexturedGradientPreset.AuroraField ? 0.14f : 0.22f;
        using (var maskShader = SKShader.CreateLinearGradient(
            new SKPoint(bounds.Left, bounds.Top),
            new SKPoint(bounds.Left, bounds.Bottom),
            new[]
            {
                new SKColor(255, 255, 255, 0),
                new SKColor(255, 255, 255, 255),
                new SKColor(255, 255, 255, 255),
                new SKColor(255, 255, 255, 0)
            },
            new[] { 0f, fadeEdge, 1f - fadeEdge, 1f },
            SKShaderTileMode.Clamp))
        using (var maskPaint = new SKPaint { Shader = maskShader, BlendMode = SKBlendMode.DstIn })
        {
            canvas.DrawRect(bounds, maskPaint);
        }

        canvas.Restore(); // End SaveLayer
        canvas.Restore(); // End ClipRect
    }

    private static void DrawDiagonalHatching(SKCanvas canvas, SKRect bounds, float texOp, float scale)
    {
        float period = Math.Max(4f, 11f * scale);
        float diagStep = period * 1.4142135f; // perpendicular period of 11px => horizontal offset 11*sqrt(2)
        byte alpha = (byte)Math.Clamp(Math.Round(46 * texOp), 1, 255);

        using var linePaint = new SKPaint
        {
            Color = new SKColor(255, 250, 245, alpha),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(0.8f, 1.0f * scale),
            IsAntialias = true
        };

        float h = bounds.Height;
        for (float x = bounds.Left - h; x <= bounds.Right + h; x += diagStep)
        {
            canvas.DrawLine(x, bounds.Bottom, x + h, bounds.Top, linePaint);
        }
    }

    private static void DrawDigitsGrid(SKCanvas canvas, SKRect bounds, float texOp, float scale)
    {
        float cell = Math.Max(8f, 16f * scale);
        float gw = Math.Max(3.2f, 5.4f * scale);
        float gh = Math.Max(5.2f, 8.6f * scale);
        float halfH = gh * 0.5f;

        int cols = (int)Math.Ceiling(bounds.Width / cell) + 1;
        int rows = (int)Math.Ceiling(bounds.Height / cell) + 1;

        using var glyphPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(0.75f, 0.9f * scale),
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true
        };

        for (int r = 0; r < rows; r++)
        {
            float cy = bounds.Top + r * cell + (cell - gh) * 0.5f;
            for (int c = 0; c < cols; c++)
            {
                int hash = unchecked((c * 73856093) ^ (r * 19349663) ^ ((c + r) * 83492791));
                int absHash = hash == int.MinValue ? 0 : Math.Abs(hash);
                int digit = absHash % 10;
                byte mask = SevenSegmentDigits[digit];

                float aNorm = 0.55f + 0.45f * ((absHash % 100) / 99f);
                byte alpha = (byte)Math.Clamp(Math.Round(48f * aNorm * texOp), 4, 255);
                glyphPaint.Color = new SKColor(235, 244, 255, alpha);

                float cx = bounds.Left + c * cell + (cell - gw) * 0.5f;
                float x0 = cx;
                float x1 = cx + gw;
                float y0 = cy;
                float ym = cy + halfH;
                float y1 = cy + gh;

                if ((mask & 0b0000001) != 0) canvas.DrawLine(x0, y0, x1, y0, glyphPaint); // a
                if ((mask & 0b0000010) != 0) canvas.DrawLine(x1, y0, x1, ym, glyphPaint); // b
                if ((mask & 0b0000100) != 0) canvas.DrawLine(x1, ym, x1, y1, glyphPaint); // c
                if ((mask & 0b0001000) != 0) canvas.DrawLine(x0, y1, x1, y1, glyphPaint); // d
                if ((mask & 0b0010000) != 0) canvas.DrawLine(x0, ym, x0, y1, glyphPaint); // e
                if ((mask & 0b0100000) != 0) canvas.DrawLine(x0, y0, x0, ym, glyphPaint); // f
                if ((mask & 0b1000000) != 0) canvas.DrawLine(x0, ym, x1, ym, glyphPaint); // g
            }
        }
    }

    private static void DrawDotMatrixHalftone(SKCanvas canvas, SKRect bounds, float texOp, float scale)
    {
        float pitch = Math.Max(4f, 7f * scale);
        int cols = (int)Math.Ceiling(bounds.Width / pitch) + 1;
        int rows = (int)Math.Ceiling(bounds.Height / pitch) + 1;

        using var dotPaint = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            IsAntialias = false
        };

        for (int r = 0; r < rows; r++)
        {
            float y = bounds.Top + r * pitch;
            for (int c = 0; c < cols; c++)
            {
                int hash = unchecked((c * 48611) ^ (r * 96557));
                int absHash = hash == int.MinValue ? 0 : Math.Abs(hash);
                double wave = 0.5 + 0.5 * Math.Sin(c * 0.27 + r * 0.19);
                double tone = 0.6 * wave + 0.4 * ((absHash % 31) / 30.0);

                float dotSz = (float)(pitch * (0.30 + 0.16 * tone));
                byte alpha = (byte)Math.Clamp(Math.Round((20.0 + 34.0 * tone) * texOp), 4, 255);
                dotPaint.Color = new SKColor(232, 255, 240, alpha);

                float x = bounds.Left + c * pitch + (pitch - dotSz) * 0.5f;
                float dy = y + (pitch - dotSz) * 0.5f;
                canvas.DrawRect(x, dy, dotSz, dotSz, dotPaint);
            }
        }
    }

    private static void DrawContourBands(SKCanvas canvas, SKRect bounds, float texOp, float scale)
    {
        float bandH = Math.Clamp(bounds.Height / 15f, 18f * scale, 54f * scale);
        int bandCount = Math.Max(4, (int)Math.Ceiling(bounds.Height / bandH) + 2);
        int xSteps = Math.Clamp((int)Math.Ceiling(bounds.Width / Math.Max(8f, 18f * scale)), 12, 96);

        float amp1 = Math.Max(4f, bandH * 0.24f);
        float amp2 = Math.Max(2f, bandH * 0.11f);
        float w = bounds.Width;

        float EvalWaveY(int idx, float xNorm)
        {
            float baseY = bounds.Top + (idx - 0.5f) * bandH;
            double p1 = idx * 0.72;
            double p2 = idx * 1.35 + 0.9;
            return baseY
                + (float)(amp1 * Math.Sin(xNorm * Math.PI * 2.4 + p1))
                + (float)(amp2 * Math.Cos(xNorm * Math.PI * 5.1 + p2));
        }

        // ~5.5% lightness step between adjacent contour bands + thin light contour border
        byte lightAlpha = (byte)Math.Clamp(Math.Round(15f * texOp), 2, 255);
        byte darkAlpha = (byte)Math.Clamp(Math.Round(14f * texOp), 2, 255);
        byte strokeAlpha = (byte)Math.Clamp(Math.Round(72f * texOp), 4, 255);

        using var lightBandPaint = new SKPaint { Color = new SKColor(255, 255, 255, lightAlpha), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var darkBandPaint = new SKPaint { Color = new SKColor(22, 30, 52, darkAlpha), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var contourLinePaint = new SKPaint
        {
            Color = new SKColor(255, 252, 248, strokeAlpha),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(0.8f, 1.0f * scale),
            IsAntialias = true
        };

        var topPts = new SKPoint[xSteps + 1];
        var botPts = new SKPoint[xSteps + 1];

        for (int b = 0; b < bandCount; b++)
        {
            for (int s = 0; s <= xSteps; s++)
            {
                float t = (float)s / xSteps;
                float px = bounds.Left + t * w;
                topPts[s] = new SKPoint(px, EvalWaveY(b, t));
                botPts[s] = new SKPoint(px, EvalWaveY(b + 1, t));
            }

            using var bandPath = new SKPath();
            bandPath.MoveTo(topPts[0]);
            for (int s = 1; s <= xSteps; s++) bandPath.LineTo(topPts[s]);
            for (int s = xSteps; s >= 0; s--) bandPath.LineTo(botPts[s]);
            bandPath.Close();

            canvas.DrawPath(bandPath, (b % 2 == 0) ? lightBandPaint : darkBandPaint);

            using var linePath = new SKPath();
            linePath.MoveTo(topPts[0]);
            for (int s = 1; s <= xSteps; s++) linePath.LineTo(topPts[s]);
            canvas.DrawPath(linePath, contourLinePaint);
        }
    }

    private static void DrawCrtScanlines(SKCanvas canvas, SKRect bounds, float texOp, float scale)
    {
        float triadW = Math.Max(9f, 18f * scale);
        float rowH = Math.Max(6f, 12f * scale);
        float capW = triadW * 0.25f;
        float capH = rowH * 0.72f;
        float capGap = triadW * 0.06f;
        float cornerR = Math.Max(1.0f, capW * 0.42f);

        byte phosphorAlpha = (byte)Math.Clamp(Math.Round(46 * texOp), 3, 255);
        byte scanAlpha = (byte)Math.Clamp(Math.Round(34 * texOp), 2, 255);

        using var redPaint = new SKPaint { Color = new SKColor(255, 82, 82, phosphorAlpha), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var greenPaint = new SKPaint { Color = new SKColor(82, 255, 118, phosphorAlpha), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var bluePaint = new SKPaint { Color = new SKColor(86, 148, 255, phosphorAlpha), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var scanPaint = new SKPaint { Color = new SKColor(0, 0, 0, scanAlpha), Style = SKPaintStyle.Fill };

        int rows = (int)Math.Ceiling(bounds.Height / rowH) + 1;
        int cols = (int)Math.Ceiling(bounds.Width / triadW) + 2;

        for (int r = 0; r < rows; r++)
        {
            float y = bounds.Top + r * rowH + (rowH - capH) * 0.5f;
            float stagger = (r % 2 == 1) ? triadW * 0.5f : 0f;
            for (int c = -1; c < cols; c++)
            {
                float x = bounds.Left + c * triadW + stagger + triadW * 0.08f;
                canvas.DrawRoundRect(new SKRect(x, y, x + capW, y + capH), cornerR, cornerR, redPaint);
                float gx = x + capW + capGap;
                canvas.DrawRoundRect(new SKRect(gx, y, gx + capW, y + capH), cornerR, cornerR, greenPaint);
                float bx = gx + capW + capGap;
                canvas.DrawRoundRect(new SKRect(bx, y, bx + capW, y + capH), cornerR, cornerR, bluePaint);
            }
        }

        float scanStep = Math.Max(2f, 3f * scale);
        float scanH = Math.Max(0.8f, 1.0f * scale);
        for (float sy = bounds.Top; sy < bounds.Bottom; sy += scanStep)
        {
            canvas.DrawRect(bounds.Left, sy, bounds.Width, scanH, scanPaint);
        }
    }
}
