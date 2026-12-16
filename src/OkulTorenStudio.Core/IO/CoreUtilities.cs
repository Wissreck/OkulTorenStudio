using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class AtomicFileWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteWithTempFile(string targetPath, Action<string> writeTempFile)
    {
        var fullTarget = Path.GetFullPath(targetPath);
        var dir = Path.GetDirectoryName(fullTarget);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = fullTarget + ".tmp." + Guid.NewGuid().ToString("N")[..8];
        try
        {
            writeTempFile(tempPath);
            File.Move(tempPath, fullTarget, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch
            {
            }
            throw;
        }
    }

    public static void WriteTextAtomic(string targetPath, string content, Encoding? encoding = null)
    {
        var enc = encoding ?? Utf8NoBom;
        WriteWithTempFile(targetPath, temp => File.WriteAllText(temp, content, enc));
    }

    public static void WriteBytesAtomic(string targetPath, byte[] bytes)
    {
        WriteWithTempFile(targetPath, temp => File.WriteAllBytes(temp, bytes));
    }
}

public static partial class TurkishTextHelper
{
    public static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    public static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    public static readonly string[] DayNames =
    {
        "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar"
    };

    public static readonly string[] ShortDayNames =
    {
        "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz"
    };

    [GeneratedRegex(@"\s+", RegexOptions.None, 200)]
    private static partial Regex MultiSpaceRegex();

    public static bool IsAllDigits(string? s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            if (!char.IsDigit(s[i])) return false;
        }
        return true;
    }

    public static string CollapseSpaces(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return MultiSpaceRegex().Replace(s.Trim(), " ");
    }
}

public static class ArchiveSecurityHelper
{
    private static readonly char[] PathSeparators = { '/', '\\' };

    public static bool ValidateEntryPaths(IEnumerable<string> entryPaths)
    {
        foreach (var raw in entryPaths)
        {
            if (!IsSafeRelativeEntryPath(raw, out _)) return false;
        }
        return true;
    }

    public static bool IsSafeRelativeEntryPath(string? rawPath, out string[] segments)
    {
        segments = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(rawPath)) return false;

        var s = rawPath.Trim();
        if (s.StartsWith('/') || s.StartsWith('\\')) return false;
        if (s.Length >= 2 && char.IsLetter(s[0]) && s[1] == ':') return false;
        if (Path.IsPathRooted(s)) return false;

        var parts = s.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] is ".." or ".") return false;
        }

        segments = parts;
        return true;
    }

    public static bool TryResolveSafeExtractPath(string rootDir, string relativePath, out string fullDestPath)
    {
        fullDestPath = string.Empty;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath)) return false;

        var normalizedRoot = Path.GetFullPath(rootDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rootPrefix = normalizedRoot + Path.DirectorySeparatorChar;
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        var candidate = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath));
        if (!candidate.StartsWith(rootPrefix, cmp)) return false;

        fullDestPath = candidate;
        return true;
    }
}

public static class OpenXmlHelper
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static XDocument LoadSafeXml(Stream stream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader);
    }

    public static void WriteZipText(ZipArchive zip, string entryPath, string content, CompressionLevel level = CompressionLevel.Fastest)
    {
        var entry = zip.CreateEntry(entryPath, level);
        using var sw = new StreamWriter(entry.Open(), Utf8NoBom);
        sw.Write(content);
    }

    public static string EscapeXml(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (char ch in value)
        {
            if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') continue;
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }
}

public static class SkiaTextHelper
{
    private static readonly char[] LineBreakChars = { '\n' };

    public static List<string> WrapLines(string text, SKPaint paint, float maxWidth)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text))
        {
            lines.Add(string.Empty);
            return lines;
        }

        float effectiveMax = Math.Max(16f, maxWidth);
        foreach (var rawPara in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split(LineBreakChars))
        {
            if (string.IsNullOrWhiteSpace(rawPara))
            {
                lines.Add(string.Empty);
                continue;
            }

            if (paint.MeasureText(rawPara) <= effectiveMax)
            {
                lines.Add(rawPara);
                continue;
            }

            var words = rawPara.Split(' ');
            var current = new StringBuilder();
            for (int wi = 0; wi < words.Length; wi++)
            {
                var word = words[wi];
                if (current.Length == 0)
                {
                    if (paint.MeasureText(word) <= effectiveMax)
                    {
                        current.Append(word);
                    }
                    else
                    {
                        AppendBrokenWord(word, paint, effectiveMax, lines, current);
                    }
                    continue;
                }

                int prevLen = current.Length;
                current.Append(' ').Append(word);
                if (paint.MeasureText(current.ToString()) > effectiveMax)
                {
                    current.Length = prevLen;
                    lines.Add(current.ToString());
                    current.Clear();

                    if (paint.MeasureText(word) <= effectiveMax)
                    {
                        current.Append(word);
                    }
                    else
                    {
                        AppendBrokenWord(word, paint, effectiveMax, lines, current);
                    }
                }
            }

            if (current.Length > 0)
            {
                lines.Add(current.ToString());
            }
        }

        if (lines.Count == 0) lines.Add(string.Empty);
        return lines;
    }

    private static void AppendBrokenWord(string word, SKPaint paint, float maxWidth, List<string> lines, StringBuilder current)
    {
        int start = 0;
        while (start < word.Length)
        {
            int fit = (int)paint.BreakText(word.AsSpan(start), maxWidth);
            if (fit <= 0) fit = 1;
            int end = Math.Min(word.Length, start + fit);
            if (end < word.Length)
            {
                lines.Add(word[start..end]);
            }
            else
            {
                current.Append(word.AsSpan(start));
            }
            start = end;
        }
    }

    public static string FitTextWithEllipsis(string? text, SKPaint paint, float maxWidth)
    {
        var clean = (text ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        if (clean.Length == 0 || maxWidth <= 8f) return string.Empty;
        if (paint.MeasureText(clean) <= maxWidth) return clean;

        float ellipsisW = paint.MeasureText("…");
        float avail = Math.Max(0f, maxWidth - ellipsisW);
        int lo = 0;
        int hi = clean.Length - 1;
        int best = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (paint.MeasureText(clean.AsSpan(0, mid)) <= avail)
            {
                best = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return best > 0 ? clean[..best] + "…" : "…";
    }
}

public static class DecodedImageCache
{
    private const int MaxEntries = 64;
    private static readonly ConcurrentDictionary<string, SKImage> Images = new(StringComparer.Ordinal);
    private static readonly ConcurrentQueue<string> Order = new();

    /// <summary>
    /// Returns a cache-owned immutable SKImage decoded from base64 (do NOT dispose the returned SKImage at call sites).
    /// </summary>
    public static SKImage? GetOrDecode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        var trimmed = base64.Trim();
        if (Images.TryGetValue(trimmed, out var cached))
            return cached;

        try
        {
            var bytes = Convert.FromBase64String(trimmed);
            var decoded = SKImage.FromEncodedData(bytes);
            if (decoded is null) return null;

            if (Images.TryAdd(trimmed, decoded))
            {
                Order.Enqueue(trimmed);
                while (Images.Count > MaxEntries && Order.TryDequeue(out var oldKey))
                {
                    // Drop reference without calling Dispose() so concurrent draws never observe a disposed handle;
                    // GC finalizer safely reclaims unreferenced SKImages.
                    Images.TryRemove(oldKey, out _);
                }
                return decoded;
            }

            decoded.Dispose();
            return Images.TryGetValue(trimmed, out var winner) ? winner : null;
        }
        catch
        {
            return null;
        }
    }
}

public static class JsonDatasetHelper
{
    public static bool SaveToFile<T>(T dataset, string filePath, string errorPrefix, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            AppStoragePaths.WriteJsonAtomic(filePath, dataset);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = errorPrefix + ": " + ex.Message;
            return false;
        }
    }

    public static bool LoadFromFile<T>(string filePath, Func<T> emptyFactory, string errorPrefix, out T dataset, out string errorMessage)
        where T : class
    {
        dataset = emptyFactory();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı.";
                return false;
            }
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<T>(json, StudioJsonOptions.Default);
            if (parsed is null)
            {
                errorMessage = "Dosya biçimi geçersiz.";
                return false;
            }
            dataset = parsed;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = errorPrefix + ": " + ex.Message;
            return false;
        }
    }
}
