using OkulTorenStudio.Core.Photo;
using SkiaSharp;

namespace OkulTorenStudio.Tests;

internal sealed class TempDirectoryScope : IDisposable
{
    public string Path { get; }

    public TempDirectoryScope(string prefix = "okul_test_")
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path);
    }

    public string Combine(params string[] segments) =>
        System.IO.Path.Combine(new[] { Path }.Concat(segments).ToArray());

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch
        {
            // Ignore cleanup lock races in temp directory teardown
        }
        GC.SuppressFinalize(this);
    }
}

internal static class TestHelpers
{
    public static string CreateSampleLogoBase64(SKColor? color = null)
    {
        using var bmp = new SKBitmap(16, 16, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        bmp.Erase(color ?? SKColors.Navy);
        return Convert.ToBase64String(ImageProcessor.EncodePng(bmp));
    }

    public static void WriteZipTextEntry(System.IO.Compression.ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName);
        using var sw = new StreamWriter(entry.Open(), System.Text.Encoding.UTF8);
        sw.Write(content);
    }

    public static void WritePdf(string path, Action<SKDocument> draw)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var wstream = new SKManagedWStream(fs, false);
        using var doc = SKDocument.CreatePdf(wstream);
        draw(doc);
        doc.Close();
    }
}
