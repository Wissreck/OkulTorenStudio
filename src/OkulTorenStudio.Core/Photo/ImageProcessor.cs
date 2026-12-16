using System.Runtime.InteropServices;
using SkiaSharp;

namespace OkulTorenStudio.Core.Photo;

public class PhotoAdjustments
{
    public double Brightness { get; set; } = 0.0;   // -100 .. +100
    public double Contrast { get; set; } = 0.0;     // -100 .. +100
    public double Saturation { get; set; } = 0.0;   // -100 .. +100
    public double Warmth { get; set; } = 0.0;       // -100 .. +100
    public bool Grayscale { get; set; } = false;
    public bool Sepia { get; set; } = false;
    public int RotationDegrees { get; set; } = 0;   // 0, 90, 180, 270
    public bool FlipHorizontal { get; set; } = false;
    public bool FlipVertical { get; set; } = false;
    public bool RemoveBackground { get; set; } = false;
    public int BgTolerance { get; set; } = 36;

    // Normalized crop region [0..1] applied after rotate/flip
    public double CropLeft { get; set; } = 0.0;
    public double CropTop { get; set; } = 0.0;
    public double CropRight { get; set; } = 1.0;
    public double CropBottom { get; set; } = 1.0;

    // Optional eyedropper key color (#RRGGBB) used instead of 4-corner average
    public string? CustomBgKeyColorHex { get; set; }
}

public static class ImageProcessor
{
    public static SKBitmap CreatePreviewCopy(SKBitmap source, int maxDimension = 1280)
    {
        int sw = Math.Max(1, source.Width);
        int sh = Math.Max(1, source.Height);
        double scale = Math.Max(sw, sh) > maxDimension
            ? (double)maxDimension / Math.Max(sw, sh)
            : 1.0;

        int nw = Math.Max(1, (int)Math.Round(sw * scale));
        int nh = Math.Max(1, (int)Math.Round(sh * scale));
        SKBitmap? bmp = new SKBitmap(nw, nh, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        try
        {
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(SKColors.Transparent);
            using var p = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
            canvas.DrawBitmap(source, new SKRect(0, 0, nw, nh), p);
            var result = bmp;
            bmp = null;
            return result;
        }
        finally
        {
            bmp?.Dispose();
        }
    }

    public static SKBitmap RenderWithCheckerboard(SKBitmap image, int tileSize = 14)
    {
        int w = Math.Max(1, image.Width);
        int h = Math.Max(1, image.Height);
        int ts = Math.Max(4, tileSize);
        SKBitmap? outBmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            using var canvas = new SKCanvas(outBmp);

            int patternSize = ts * 2;
            using (var tileBmp = new SKBitmap(patternSize, patternSize, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                using (var tc = new SKCanvas(tileBmp))
                {
                    tc.Clear(SKColors.White);
                    using var dark = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), Style = SKPaintStyle.Fill };
                    tc.DrawRect(ts, 0, ts, ts, dark);
                    tc.DrawRect(0, ts, ts, ts, dark);
                }

                using var shader = SKShader.CreateBitmap(tileBmp, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
                using var bgPaint = new SKPaint { Shader = shader };
                canvas.DrawRect(0, 0, w, h, bgPaint);
            }

            using var imgPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
            canvas.DrawBitmap(image, 0, 0, imgPaint);
            var result = outBmp;
            outBmp = null;
            return result;
        }
        finally
        {
            outBmp?.Dispose();
        }
    }

    public static SKBitmap ApplyAdjustments(SKBitmap source, PhotoAdjustments adj)
    {
        // Step 1: Rotate & flip
        int rot = ((adj.RotationDegrees % 360) + 360) % 360;
        bool swap = rot == 90 || rot == 270;
        int outW = swap ? source.Height : source.Width;
        int outH = swap ? source.Width : source.Height;

        SKBitmap? working = new SKBitmap(Math.Max(1, outW), Math.Max(1, outH), SKColorType.Bgra8888, SKAlphaType.Unpremul);
        try
        {
            using (var canvas = new SKCanvas(working))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate(outW / 2f, outH / 2f);
                if (adj.FlipHorizontal) canvas.Scale(-1f, 1f);
                if (adj.FlipVertical) canvas.Scale(1f, -1f);
                if (rot != 0) canvas.RotateDegrees(rot);
                canvas.Translate(-source.Width / 2f, -source.Height / 2f);
                canvas.DrawBitmap(source, 0, 0);
            }

            // Step 1b: Normalized Crop
            double cl = Math.Clamp(adj.CropLeft, 0.0, 0.99);
            double ct = Math.Clamp(adj.CropTop, 0.0, 0.99);
            double cr = Math.Clamp(adj.CropRight, cl + 0.01, 1.0);
            double cb = Math.Clamp(adj.CropBottom, ct + 0.01, 1.0);
            if (cl > 0.001 || ct > 0.001 || cr < 0.999 || cb < 0.999)
            {
                int x0 = Math.Clamp((int)Math.Floor(cl * outW), 0, Math.Max(0, outW - 1));
                int y0 = Math.Clamp((int)Math.Floor(ct * outH), 0, Math.Max(0, outH - 1));
                int x1 = Math.Clamp((int)Math.Ceiling(cr * outW), x0 + 1, outW);
                int y1 = Math.Clamp((int)Math.Ceiling(cb * outH), y0 + 1, outH);
                int cw = Math.Max(1, x1 - x0);
                int ch = Math.Max(1, y1 - y0);

                SKBitmap? cropped = new SKBitmap(cw, ch, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                try
                {
                    using var cc = new SKCanvas(cropped);
                    cc.Clear(SKColors.Transparent);
                    cc.DrawBitmap(working, new SKRect(x0, y0, x0 + cw, y0 + ch), new SKRect(0, 0, cw, ch));
                    working.Dispose();
                    working = cropped;
                    cropped = null;
                }
                finally
                {
                    cropped?.Dispose();
                }
                outW = cw;
                outH = ch;
            }

            bool hasColorAdj =
                Math.Abs(adj.Brightness) > 1e-6 ||
                Math.Abs(adj.Contrast) > 1e-6 ||
                Math.Abs(adj.Saturation) > 1e-6 ||
                Math.Abs(adj.Warmth) > 1e-6 ||
                adj.Grayscale ||
                adj.Sepia;

            bool needsBgRemove = adj.RemoveBackground && outW > 2 && outH > 2;
            if (!hasColorAdj && !needsBgRemove)
            {
                var fastResult = working;
                working = null;
                return fastResult;
            }

            int rowBytes = working.RowBytes;
            int byteCount = working.ByteCount;
            IntPtr pixelsPtr = working.GetPixels();
            byte[] bgra = new byte[byteCount];
            Marshal.Copy(pixelsPtr, bgra, 0, byteCount);

            // Step 2: In-place BGRA pixel-level color adjustments
            if (hasColorAdj)
            {
                double bright = Math.Clamp(adj.Brightness, -100, 100) * 2.2;
                double clampedContrast = Math.Clamp(adj.Contrast, -100, 100);
                double contrastFactor = (259.0 * (clampedContrast * 2.0 + 255.0)) / (255.0 * (259.0 - clampedContrast * 2.0));
                double satFactor = 1.0 + Math.Clamp(adj.Saturation, -100, 100) / 100.0;
                double clampedWarmth = Math.Clamp(adj.Warmth, -100, 100);
                double warmR = clampedWarmth * 0.45;
                double warmB = -clampedWarmth * 0.45;

                for (int y = 0; y < outH; y++)
                {
                    int rowOffset = y * rowBytes;
                    for (int x = 0; x < outW; x++)
                    {
                        int off = rowOffset + x * 4;
                        byte alpha = bgra[off + 3];
                        if (alpha == 0) continue;

                        double b = bgra[off];
                        double g = bgra[off + 1];
                        double r = bgra[off + 2];

                        r = contrastFactor * (r - 128.0) + 128.0 + bright + warmR;
                        g = contrastFactor * (g - 128.0) + 128.0 + bright;
                        b = contrastFactor * (b - 128.0) + 128.0 + bright + warmB;

                        double luma = 0.299 * r + 0.587 * g + 0.114 * b;
                        r = luma + (r - luma) * satFactor;
                        g = luma + (g - luma) * satFactor;
                        b = luma + (b - luma) * satFactor;

                        if (adj.Grayscale)
                        {
                            double gr = 0.299 * r + 0.587 * g + 0.114 * b;
                            r = g = b = gr;
                        }
                        else if (adj.Sepia)
                        {
                            double sr = r * 0.393 + g * 0.769 + b * 0.189;
                            double sg = r * 0.349 + g * 0.686 + b * 0.168;
                            double sb = r * 0.272 + g * 0.534 + b * 0.131;
                            r = sr; g = sg; b = sb;
                        }

                        bgra[off] = (byte)Math.Clamp((int)Math.Round(b), 0, 255);
                        bgra[off + 1] = (byte)Math.Clamp((int)Math.Round(g), 0, 255);
                        bgra[off + 2] = (byte)Math.Clamp((int)Math.Round(r), 0, 255);
                    }
                }
            }

            // Step 3: Flood-fill border transparent background removal
            if (needsBgRemove)
            {
                SKColor? customKey = null;
                if (!string.IsNullOrWhiteSpace(adj.CustomBgKeyColorHex) && SKColor.TryParse(adj.CustomBgKeyColorHex.Trim(), out var parsedKey))
                {
                    customKey = parsedKey;
                }
                RemoveBorderBackground(bgra, rowBytes, outW, outH, Math.Clamp(adj.BgTolerance, 5, 140), customKey);
            }

            Marshal.Copy(bgra, 0, pixelsPtr, byteCount);
            working.NotifyPixelsChanged();
            var result = working;
            working = null;
            return result;
        }
        finally
        {
            working?.Dispose();
        }
    }

    private static void RemoveBorderBackground(byte[] bgra, int rowBytes, int w, int h, int tolerance, SKColor? customKeyColor = null)
    {
        int keyR, keyG, keyB;
        if (customKeyColor is { } ck)
        {
            keyR = ck.Red;
            keyG = ck.Green;
            keyB = ck.Blue;
        }
        else
        {
            int o0 = 0;
            int o1 = (w - 1) * 4;
            int o2 = (h - 1) * rowBytes;
            int o3 = (h - 1) * rowBytes + (w - 1) * 4;
            keyB = (bgra[o0] + bgra[o1] + bgra[o2] + bgra[o3]) / 4;
            keyG = (bgra[o0 + 1] + bgra[o1 + 1] + bgra[o2 + 1] + bgra[o3 + 1]) / 4;
            keyR = (bgra[o0 + 2] + bgra[o1 + 2] + bgra[o2 + 2] + bgra[o3 + 2]) / 4;
        }

        int tolSq = tolerance * tolerance * 3;
        var visited = new bool[w * h];
        var queue = new Queue<int>();

        bool Matches(int x, int y)
        {
            int off = y * rowBytes + x * 4;
            int db = bgra[off] - keyB;
            int dg = bgra[off + 1] - keyG;
            int dr = bgra[off + 2] - keyR;
            return dr * dr + dg * dg + db * db <= tolSq;
        }

        void EnqueueIfMatch(int x, int y)
        {
            int idx = y * w + x;
            if (!visited[idx] && Matches(x, y))
            {
                visited[idx] = true;
                queue.Enqueue(idx);
            }
        }

        for (int x = 0; x < w; x++) { EnqueueIfMatch(x, 0); EnqueueIfMatch(x, h - 1); }
        for (int y = 0; y < h; y++) { EnqueueIfMatch(0, y); EnqueueIfMatch(w - 1, y); }

        while (queue.Count > 0)
        {
            int idx = queue.Dequeue();
            int x = idx % w;
            int y = idx / w;
            bgra[y * rowBytes + x * 4 + 3] = 0;
            if (x > 0) EnqueueIfMatch(x - 1, y);
            if (x + 1 < w) EnqueueIfMatch(x + 1, y);
            if (y > 0) EnqueueIfMatch(x, y - 1);
            if (y + 1 < h) EnqueueIfMatch(x, y + 1);
        }
    }

    public static byte[] EncodePng(SKBitmap bitmap)
    {
        using var img = SKImage.FromBitmap(bitmap);
        using var data = img.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }
}
