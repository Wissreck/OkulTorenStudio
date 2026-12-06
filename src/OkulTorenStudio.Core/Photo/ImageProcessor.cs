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
}

public static class ImageProcessor
{
    public static SKBitmap ApplyAdjustments(SKBitmap source, PhotoAdjustments adj)
    {
        // Step 1: Rotate & flip
        int rot = ((adj.RotationDegrees % 360) + 360) % 360;
        bool swap = rot == 90 || rot == 270;
        int outW = swap ? source.Height : source.Width;
        int outH = swap ? source.Width : source.Height;

        var working = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Unpremul);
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

        // Step 2: Pixel-level color adjustments
        double bright = adj.Brightness * 2.2;
        double contrastFactor = (259.0 * (adj.Contrast * 2.0 + 255.0)) / (255.0 * (259.0 - adj.Contrast * 2.0));
        double satFactor = 1.0 + adj.Saturation / 100.0;
        double warmR = adj.Warmth * 0.45;
        double warmB = -adj.Warmth * 0.45;

        var pixels = working.Pixels;
        for (int i = 0; i < pixels.Length; i++)
        {
            var c = pixels[i];
            if (c.Alpha == 0) continue;

            double r = c.Red;
            double g = c.Green;
            double b = c.Blue;

            // Brightness & contrast
            r = contrastFactor * (r - 128.0) + 128.0 + bright + warmR;
            g = contrastFactor * (g - 128.0) + 128.0 + bright;
            b = contrastFactor * (b - 128.0) + 128.0 + bright + warmB;

            // Saturation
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

            pixels[i] = new SKColor(
                (byte)Math.Clamp((int)Math.Round(r), 0, 255),
                (byte)Math.Clamp((int)Math.Round(g), 0, 255),
                (byte)Math.Clamp((int)Math.Round(b), 0, 255),
                c.Alpha);
        }

        // Step 3: Flood-fill border transparent background removal (1-click)
        if (adj.RemoveBackground && outW > 2 && outH > 2)
        {
            RemoveBorderBackground(pixels, outW, outH, Math.Clamp(adj.BgTolerance, 5, 140));
        }

        working.Pixels = pixels;
        return working;
    }

    private static void RemoveBorderBackground(SKColor[] pixels, int w, int h, int tolerance)
    {
        // Sample average of 4 corners as key color
        SKColor[] corners =
        {
            pixels[0],
            pixels[w - 1],
            pixels[(h - 1) * w],
            pixels[h * w - 1]
        };
        int keyR = (int)corners.Average(c => c.Red);
        int keyG = (int)corners.Average(c => c.Green);
        int keyB = (int)corners.Average(c => c.Blue);
        int tolSq = tolerance * tolerance * 3;

        bool Matches(int idx)
        {
            var c = pixels[idx];
            int dr = c.Red - keyR;
            int dg = c.Green - keyG;
            int db = c.Blue - keyB;
            return dr * dr + dg * dg + db * db <= tolSq;
        }

        var visited = new bool[w * h];
        var queue = new Queue<int>();

        void EnqueueIfMatch(int x, int y)
        {
            int idx = y * w + x;
            if (!visited[idx] && Matches(idx))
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
            pixels[idx] = new SKColor(pixels[idx].Red, pixels[idx].Green, pixels[idx].Blue, 0);
            int x = idx % w;
            int y = idx / w;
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
