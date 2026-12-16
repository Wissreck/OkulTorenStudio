using System.Collections.Concurrent;
using System.Text;
using OkulTorenStudio.Core.IO;
using SkiaSharp;

namespace OkulTorenStudio.Core.Tools;

public class QrMatrix
{
    public int Version { get; init; }
    public int Size { get; init; }
    public bool[] Modules { get; init; } = Array.Empty<bool>();
    public bool IsValid => Version >= 1 && Size >= 21 && Modules.Length == Size * Size;
    public bool At(int row, int col) => Modules[row * Size + col];
}

/// <summary>
/// Pure C# offline ISO/IEC 18004 QR Code encoder (Versions 1-10, ECC-M, Byte mode, 8-mask penalty evaluation).
/// </summary>
public static class QrCodeEncoder
{
    private static readonly byte[] PadBytes = { 0xEC, 0x11 };
    private static readonly byte[] GfExp = new byte[512];
    private static readonly byte[] GfLog = new byte[256];
    private static readonly ConcurrentDictionary<int, byte[]> RsGeneratorCache = new();

    static QrCodeEncoder()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            GfExp[i] = (byte)x;
            GfLog[x] = (byte)i;
            x <<= 1;
            if ((x & 0x100) != 0) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++)
            GfExp[i] = GfExp[i - 255];
    }

    // (totalCodewords, ecPerBlock, g1Blocks, g1Data, g2Blocks, g2Data) for ECC-M, Versions 1..10
    private static readonly (int Total, int EcPerBlock, int G1Blocks, int G1Data, int G2Blocks, int G2Data)[] SpecM =
    {
        (0,0,0,0,0,0),
        (26, 10, 1, 16, 0, 0),    // V1
        (44, 16, 1, 28, 0, 0),    // V2
        (70, 26, 1, 44, 0, 0),    // V3
        (100, 18, 2, 32, 0, 0),   // V4
        (134, 24, 2, 43, 0, 0),   // V5
        (172, 16, 4, 27, 0, 0),   // V6
        (196, 18, 4, 31, 0, 0),   // V7
        (242, 22, 2, 38, 2, 39),  // V8
        (292, 22, 3, 36, 2, 37),  // V9
        (346, 26, 4, 43, 1, 44),  // V10
    };

    private static readonly int[][] AlignCoords =
    {
        Array.Empty<int>(),
        Array.Empty<int>(),
        new[] { 6, 18 },
        new[] { 6, 22 },
        new[] { 6, 26 },
        new[] { 6, 30 },
        new[] { 6, 34 },
        new[] { 6, 22, 38 },
        new[] { 6, 24, 42 },
        new[] { 6, 26, 46 },
        new[] { 6, 28, 50 }
    };

    private static readonly int[] VersionInfoBits =
    {
        0, 0, 0, 0, 0, 0, 0,
        0x07C94, // V7
        0x085BC, // V8
        0x09A99, // V9
        0x0A4D3  // V10
    };

    // Precomputed format info bits for ECC-M (00) and masks 0..7
    private static readonly int[] FormatBitsM =
    {
        0x5412, 0x5125, 0x5E7C, 0x5B4B, 0x45F9, 0x40CE, 0x4F97, 0x4AA0
    };

    public static QrMatrix EncodeText(string text)
    {
        var payload = Encoding.UTF8.GetBytes(text ?? string.Empty);
        int version = -1;
        for (int v = 1; v <= 10; v++)
        {
            var s = SpecM[v];
            int dataCap = s.G1Blocks * s.G1Data + s.G2Blocks * s.G2Data;
            int countBits = v <= 9 ? 8 : 16;
            int neededBits = 4 + countBits + payload.Length * 8;
            if (neededBits <= dataCap * 8)
            {
                version = v;
                break;
            }
        }
        if (version < 0) return new QrMatrix();

        var spec = SpecM[version];
        int dataCodewords = spec.G1Blocks * spec.G1Data + spec.G2Blocks * spec.G2Data;

        // Build bit stream
        var bits = new List<bool>(dataCodewords * 8);
        void AppendBits(int val, int len)
        {
            for (int i = len - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0);
        }

        AppendBits(0b0100, 4); // Byte mode
        AppendBits(payload.Length, version <= 9 ? 8 : 16);
        foreach (byte b in payload) AppendBits(b, 8);
        int term = Math.Min(4, dataCodewords * 8 - bits.Count);
        AppendBits(0, term);
        while (bits.Count % 8 != 0) bits.Add(false);

        var dataBytes = new List<byte>(dataCodewords);
        for (int i = 0; i < bits.Count; i += 8)
        {
            byte b = 0;
            for (int k = 0; k < 8; k++) b = (byte)((b << 1) | (bits[i + k] ? 1 : 0));
            dataBytes.Add(b);
        }
        int padIdx = 0;
        while (dataBytes.Count < dataCodewords) dataBytes.Add(PadBytes[padIdx++ & 1]);

        // Split into blocks & compute Reed-Solomon EC
        var dataBlocks = new List<byte[]>(spec.G1Blocks + spec.G2Blocks);
        var ecBlocks = new List<byte[]>(spec.G1Blocks + spec.G2Blocks);
        int offset = 0;
        for (int b = 0; b < spec.G1Blocks; b++)
        {
            var blk = dataBytes.GetRange(offset, spec.G1Data).ToArray();
            offset += spec.G1Data;
            dataBlocks.Add(blk);
            ecBlocks.Add(ComputeReedSolomon(blk, spec.EcPerBlock));
        }
        for (int b = 0; b < spec.G2Blocks; b++)
        {
            var blk = dataBytes.GetRange(offset, spec.G2Data).ToArray();
            offset += spec.G2Data;
            dataBlocks.Add(blk);
            ecBlocks.Add(ComputeReedSolomon(blk, spec.EcPerBlock));
        }

        // Interleave data and EC codewords
        var interleaved = new List<byte>(spec.Total);
        int maxDataLen = Math.Max(spec.G1Data, spec.G2Data);
        for (int i = 0; i < maxDataLen; i++)
            foreach (var blk in dataBlocks)
                if (i < blk.Length) interleaved.Add(blk[i]);
        for (int i = 0; i < spec.EcPerBlock; i++)
            foreach (var ec in ecBlocks)
                interleaved.Add(ec[i]);

        int size = 17 + 4 * version;
        var baseModules = new bool[size * size];
        var isFunction = new bool[size * size];

        void SetFn(int r, int c, bool dark)
        {
            if (r < 0 || c < 0 || r >= size || c >= size) return;
            baseModules[r * size + c] = dark;
            isFunction[r * size + c] = true;
        }

        void DrawFinder(int r0, int c0)
        {
            for (int dr = -1; dr <= 7; dr++)
            {
                for (int dc = -1; dc <= 7; dc++)
                {
                    int r = r0 + dr, c = c0 + dc;
                    if (r < 0 || c < 0 || r >= size || c >= size) continue;
                    bool inOuter = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
                    bool dark = inOuter && (dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
                    SetFn(r, c, dark);
                }
            }
        }

        DrawFinder(0, 0);
        DrawFinder(0, size - 7);
        DrawFinder(size - 7, 0);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            SetFn(6, i, (i & 1) == 0);
            SetFn(i, 6, (i & 1) == 0);
        }

        // Alignment patterns
        var ac = AlignCoords[version];
        foreach (int r in ac)
        {
            foreach (int c in ac)
            {
                if (isFunction[r * size + c]) continue;
                for (int dr = -2; dr <= 2; dr++)
                    for (int dc = -2; dc <= 2; dc++)
                        SetFn(r + dr, c + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
            }
        }

        // Dark module
        SetFn(4 * version + 9, 8, true);

        // Reserve format info areas
        for (int i = 0; i <= 8; i++)
        {
            if (!isFunction[8 * size + i]) isFunction[8 * size + i] = true;
            if (!isFunction[i * size + 8]) isFunction[i * size + 8] = true;
        }
        for (int i = 0; i < 8; i++)
        {
            isFunction[8 * size + (size - 1 - i)] = true;
            isFunction[(size - 1 - i) * size + 8] = true;
        }

        // Version info (V7+)
        if (version >= 7)
        {
            int vbits = VersionInfoBits[version];
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((vbits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                SetFn(b, a, bit);
                SetFn(a, b, bit);
            }
        }

        // Place data bits in zigzag
        int bitIdx = 0;
        int totalBits = interleaved.Count * 8;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool upward = (((size - 1 - right) / 2) & 1) == 0;
            for (int step = 0; step < size; step++)
            {
                int r = upward ? (size - 1 - step) : step;
                for (int dx = 0; dx < 2; dx++)
                {
                    int c = right - dx;
                    if (isFunction[r * size + c]) continue;
                    bool dark = false;
                    if (bitIdx < totalBits)
                    {
                        dark = ((interleaved[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1) != 0;
                        bitIdx++;
                    }
                    baseModules[r * size + c] = dark;
                }
            }
        }

        // Evaluate all 8 masks and pick lowest penalty
        int bestPenalty = int.MaxValue;
        bool[] bestModules = baseModules;
        for (int mask = 0; mask < 8; mask++)
        {
            var m = (bool[])baseModules.Clone();
            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    if (isFunction[r * size + c]) continue;
                    bool invert = mask switch
                    {
                        0 => (r + c) % 2 == 0,
                        1 => r % 2 == 0,
                        2 => c % 3 == 0,
                        3 => (r + c) % 3 == 0,
                        4 => (r / 2 + c / 3) % 2 == 0,
                        5 => (r * c) % 2 + (r * c) % 3 == 0,
                        6 => ((r * c) % 2 + (r * c) % 3) % 2 == 0,
                        _ => ((r + c) % 2 + (r * c) % 3) % 2 == 0
                    };
                    if (invert) m[r * size + c] = !m[r * size + c];
                }
            }
            ApplyFormatBits(m, size, FormatBitsM[mask]);
            int pen = ComputePenalty(m, size);
            if (pen < bestPenalty)
            {
                bestPenalty = pen;
                bestModules = m;
            }
        }

        return new QrMatrix { Version = version, Size = size, Modules = bestModules };
    }

    private static void ApplyFormatBits(bool[] m, int size, int fmt)
    {
        for (int i = 0; i <= 5; i++) m[8 * size + i] = ((fmt >> (14 - i)) & 1) != 0;
        m[8 * size + 7] = ((fmt >> 8) & 1) != 0;
        m[8 * size + 8] = ((fmt >> 7) & 1) != 0;
        m[7 * size + 8] = ((fmt >> 6) & 1) != 0;
        for (int i = 9; i < 15; i++) m[(14 - i) * size + 8] = ((fmt >> (14 - i)) & 1) != 0;

        for (int i = 0; i < 8; i++) m[8 * size + (size - 1 - i)] = ((fmt >> i) & 1) != 0;
        for (int i = 8; i < 15; i++) m[(size - 15 + i) * size + 8] = ((fmt >> i) & 1) != 0;
    }

    private static int ComputePenalty(bool[] m, int size)
    {
        int pen = 0;
        for (int r = 0; r < size; r++)
        {
            int run = 1;
            for (int c = 1; c < size; c++)
            {
                if (m[r * size + c] == m[r * size + c - 1]) { if (++run == 5) pen += 3; else if (run > 5) pen += 1; }
                else run = 1;
            }
        }
        for (int c = 0; c < size; c++)
        {
            int run = 1;
            for (int r = 1; r < size; r++)
            {
                if (m[r * size + c] == m[(r - 1) * size + c]) { if (++run == 5) pen += 3; else if (run > 5) pen += 1; }
                else run = 1;
            }
        }
        for (int r = 0; r < size - 1; r++)
            for (int c = 0; c < size - 1; c++)
            {
                bool v = m[r * size + c];
                if (v == m[r * size + c + 1] && v == m[(r + 1) * size + c] && v == m[(r + 1) * size + c + 1]) pen += 3;
            }
        return pen;
    }

    private static byte GfMulFast(byte a, byte b) =>
        (a == 0 || b == 0) ? (byte)0 : GfExp[GfLog[a] + GfLog[b]];

    private static byte[] GetRsGenerator(int ecCount) =>
        RsGeneratorCache.GetOrAdd(ecCount, static count =>
        {
            var g = new byte[count + 1];
            g[0] = 1;
            for (int i = 0; i < count; i++)
            {
                byte r = GfExp[i];
                for (int j = i; j >= 0; j--)
                    g[j + 1] ^= GfMulFast(g[j], r);
            }
            return g;
        });

    private static byte[] ComputeReedSolomon(byte[] data, int ecCount)
    {
        var g = GetRsGenerator(ecCount);
        var rem = new byte[ecCount];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, ecCount - 1);
            rem[ecCount - 1] = 0;
            if (factor == 0) continue;
            int logFactor = GfLog[factor];
            for (int j = 0; j < ecCount; j++)
            {
                byte gj = g[j + 1];
                if (gj != 0)
                    rem[j] ^= GfExp[logFactor + GfLog[gj]];
            }
        }
        return rem;
    }

    public static string BuildWifiPayload(string ssid, string password, string authType, bool hidden = false)
    {
        static string EscapeWifi(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var sb = new StringBuilder(value.Length);
            foreach (var ch in value)
            {
                if (ch is '\\' or ';' or ',' or ':' or '"') sb.Append('\\');
                sb.Append(ch);
            }
            return sb.ToString();
        }

        var auth = string.IsNullOrWhiteSpace(authType) ? "WPA" : authType.Trim();
        var hiddenPart = hidden ? "H:true;" : string.Empty;
        if (string.Equals(auth, "nopass", StringComparison.OrdinalIgnoreCase))
        {
            return $"WIFI:T:nopass;S:{EscapeWifi(ssid)};{hiddenPart};";
        }
        return $"WIFI:T:{auth};S:{EscapeWifi(ssid)};P:{EscapeWifi(password)};{hiddenPart};";
    }

    public static string RenderToSvg(
        QrMatrix qr,
        string fgHex = "#0F172A",
        string bgHex = "#FFFFFF",
        int quietZone = 4,
        string? centerLogoBase64 = null,
        double logoScaleRatio = 0.20)
    {
        if (!qr.IsValid) return string.Empty;
        int total = qr.Size + quietZone * 2;
        var safeFg = string.IsNullOrWhiteSpace(fgHex) ? "#0F172A" : fgHex.Trim().Replace("\"", "");
        var safeBg = string.IsNullOrWhiteSpace(bgHex) ? "#FFFFFF" : bgHex.Trim().Replace("\"", "");

        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total} {total}\" shape-rendering=\"crispEdges\">");
        sb.Append($"<rect width=\"{total}\" height=\"{total}\" fill=\"{safeBg}\"/>");
        sb.Append($"<path fill=\"{safeFg}\" d=\"");
        for (int r = 0; r < qr.Size; r++)
            for (int c = 0; c < qr.Size; c++)
                if (qr.At(r, c))
                    sb.Append($"M{c + quietZone},{r + quietZone}h1v1h-1z");
        sb.Append("\"/>");

        if (!string.IsNullOrWhiteSpace(centerLogoBase64))
        {
            double ratio = Math.Clamp(logoScaleRatio, 0.12, 0.24);
            double box = qr.Size * ratio;
            double boxXY = quietZone + (qr.Size - box) / 2.0;
            double pad = Math.Max(0.45, box * 0.14);
            double imgSize = Math.Max(1.0, box - pad * 2);
            double imgXY = boxXY + pad;
            var safeB64 = centerLogoBase64.Trim().Replace("\"", "").Replace("<", "").Replace(">", "");
            sb.Append(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"<rect x=\"{boxXY:F2}\" y=\"{boxXY:F2}\" width=\"{box:F2}\" height=\"{box:F2}\" rx=\"0.8\" fill=\"{safeBg}\"/>"));
            sb.Append(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"<image href=\"data:image/png;base64,{safeB64}\" x=\"{imgXY:F2}\" y=\"{imgXY:F2}\" width=\"{imgSize:F2}\" height=\"{imgSize:F2}\" preserveAspectRatio=\"xMidYMid meet\"/>"));
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    public static SKBitmap RenderToBitmap(
        QrMatrix qr,
        int sizePx = 512,
        int quietZone = 4,
        string fgHex = "#0F172A",
        string bgHex = "#FFFFFF",
        string? caption = null,
        byte[]? centerLogoBytes = null,
        double logoScaleRatio = 0.20)
    {
        int captionH = string.IsNullOrWhiteSpace(caption) ? 0 : Math.Max(42, sizePx / 9);
        var bmp = new SKBitmap(sizePx, sizePx + captionH, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            using var canvas = new SKCanvas(bmp);
            var bg = SKColor.TryParse(bgHex, out var bgc) ? bgc : SKColors.White;
            var fg = SKColor.TryParse(fgHex, out var fgc) ? fgc : new SKColor(0x0F, 0x17, 0x2A);
            canvas.Clear(bg);

            if (qr.IsValid)
            {
                int total = qr.Size + quietZone * 2;
                float cell = (float)sizePx / total;
                using (var paint = new SKPaint { Color = fg, Style = SKPaintStyle.Fill, IsAntialias = false })
                using (var modulesPath = new SKPath())
                {
                    for (int r = 0; r < qr.Size; r++)
                    {
                        float y = (r + quietZone) * cell;
                        for (int c = 0; c < qr.Size; c++)
                        {
                            if (qr.At(r, c))
                            {
                                float x = (c + quietZone) * cell;
                                modulesPath.AddRect(new SKRect(x, y, x + cell + 0.25f, y + cell + 0.25f));
                            }
                        }
                    }
                    canvas.DrawPath(modulesPath, paint);
                }

                if (centerLogoBytes is { Length: > 0 })
                {
                    try
                    {
                        using var logo = SKBitmap.Decode(centerLogoBytes);
                        if (logo is not null && logo.Width > 0 && logo.Height > 0)
                        {
                            double ratio = Math.Clamp(logoScaleRatio, 0.12, 0.24);
                            float codeSize = sizePx * ((float)qr.Size / total);
                            float badgeSize = codeSize * (float)ratio;
                            float bx = (sizePx - badgeSize) / 2f;
                            float by = (sizePx - badgeSize) / 2f;
                            var badgeRect = new SKRect(bx, by, bx + badgeSize, by + badgeSize);
                            float corner = Math.Max(6f, badgeSize * 0.14f);

                            using var badgeFill = new SKPaint { Color = bg, IsAntialias = true, Style = SKPaintStyle.Fill };
                            using var badgeBorder = new SKPaint { Color = fg.WithAlpha(60), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1.5f, sizePx * 0.004f) };
                            canvas.DrawRoundRect(badgeRect, corner, corner, badgeFill);
                            canvas.DrawRoundRect(badgeRect, corner, corner, badgeBorder);

                            float pad = Math.Max(4f, badgeSize * 0.12f);
                            float avail = Math.Max(4f, badgeSize - pad * 2f);
                            float scale = Math.Min(avail / logo.Width, avail / logo.Height);
                            float dw = logo.Width * scale;
                            float dh = logo.Height * scale;
                            float lx = (sizePx - dw) / 2f;
                            float ly = (sizePx - dh) / 2f;
                            using var lp = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                            canvas.DrawBitmap(logo, new SKRect(lx, ly, lx + dw, ly + dh), lp);
                        }
                    }
                    catch { }
                }
            }

            if (!string.IsNullOrWhiteSpace(caption))
            {
                using var tp = new SKPaint { Color = fg, IsAntialias = true, TextSize = Math.Max(16f, sizePx * 0.055f), FakeBoldText = true };
                float tw = tp.MeasureText(caption);
                canvas.DrawText(caption, (sizePx - tw) / 2f, sizePx + captionH * 0.62f, tp);
            }
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    public static bool SavePng(
        QrMatrix qr,
        string filePath,
        int sizePx,
        int quietZone,
        string fgHex,
        string bgHex,
        string? caption,
        byte[]? centerLogoBytes,
        double logoScaleRatio,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            using var bmp = RenderToBitmap(qr, sizePx, quietZone, fgHex, bgHex, caption, centerLogoBytes, logoScaleRatio);
            using var img = SKImage.FromBitmap(bmp);
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            if (data is null)
            {
                errorMessage = "QR PNG kodlama başarısız oldu.";
                return false;
            }
            AtomicFileWriter.WriteWithTempFile(filePath, temp =>
            {
                using var fs = File.Open(temp, FileMode.Create, FileAccess.Write, FileShare.None);
                data.SaveTo(fs);
            });
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "QR PNG kaydedilemedi: " + ex.Message;
            return false;
        }
    }
}
