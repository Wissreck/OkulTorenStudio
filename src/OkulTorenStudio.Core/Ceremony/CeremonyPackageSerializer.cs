using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.Ceremony;

public static class CeremonyPackageSerializer
{
    public static bool SavePackage(CeremonyRundown rundown, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var fullPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            if (fullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                AppStoragePaths.WriteJsonAtomic(fullPath, rundown);
                return true;
            }

            var manifest = rundown.Clone(newIds: false);
            var bundledMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var filesToPack = new List<(string SourcePath, string EntryName)>();
            int mediaCounter = 0;

            string BundlePath(string? rawPath)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
                var resolved = AppStoragePaths.ResolveStoredPath(rawPath);
                if (string.IsNullOrWhiteSpace(resolved) || !File.Exists(resolved))
                {
                    return rawPath.Trim();
                }

                var canonical = Path.GetFullPath(resolved);
                if (bundledMap.TryGetValue(canonical, out var existingEntry))
                {
                    return existingEntry;
                }

                mediaCounter++;
                var safeName = SanitizeFileName(Path.GetFileName(canonical));
                var entryName = $"media/{mediaCounter:D2}_{safeName}";
                bundledMap[canonical] = entryName;
                filesToPack.Add((canonical, entryName));
                return entryName;
            }

            manifest.DefaultAnthemPath = BundlePath(manifest.DefaultAnthemPath);
            manifest.DefaultSilenceAudioPath = BundlePath(manifest.DefaultSilenceAudioPath);
            manifest.DefaultBackgroundMusicPath = BundlePath(manifest.DefaultBackgroundMusicPath);

            foreach (var cue in manifest.Cues)
            {
                cue.MediaPath = BundlePath(cue.MediaPath);
                cue.SilenceAudioPath = BundlePath(cue.SilenceAudioPath);
                cue.AnthemAudioPath = BundlePath(cue.AnthemAudioPath);
            }

            AtomicFileWriter.WriteWithTempFile(fullPath, tempZip =>
            {
                using var fs = new FileStream(tempZip, FileMode.Create, FileAccess.Write);
                using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

                var manifestEntry = zip.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using (var sw = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false)))
                {
                    sw.Write(JsonSerializer.Serialize(manifest, StudioJsonOptions.Default));
                }

                foreach (var (src, entryName) in filesToPack)
                {
                    zip.CreateEntryFromFile(src, entryName, CompressionLevel.NoCompression);
                }
            });
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Tören paketi kaydedilemedi: " + ex.Message;
            return false;
        }
    }

    public static bool LoadPackage(
        string filePath,
        out CeremonyRundown rundown,
        out string extractedWorkDir,
        out string errorMessage,
        string? sessionsRootDir = null)
    {
        rundown = new CeremonyRundown();
        extractedWorkDir = string.Empty;
        errorMessage = string.Empty;
        string? workDir = null;

        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Tören paketi bulunamadı: " + filePath;
                return false;
            }

            var fullPath = Path.GetFullPath(filePath);
            if (fullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var json = File.ReadAllText(fullPath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<CeremonyRundown>(json, StudioJsonOptions.Default);
                if (parsed is null)
                {
                    errorMessage = "Geçersiz tören akışı dosyası.";
                    return false;
                }
                rundown = parsed;
                extractedWorkDir = Path.GetDirectoryName(fullPath) ?? string.Empty;
                return true;
            }

            using var zip = ZipFile.OpenRead(fullPath);
            ZipArchiveEntry? manifestEntry = null;
            var entriesToExtract = new List<(ZipArchiveEntry Entry, string RelPath)>();

            foreach (var entry in zip.Entries)
            {
                var raw = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrEmpty(raw) || raw.EndsWith('/')) continue;

                if (!ArchiveSecurityHelper.IsSafeRelativeEntryPath(raw, out var segments))
                {
                    errorMessage = "Güvenlik hatası: Tören paketinde geçersiz arşiv yolu tespit edildi.";
                    return false;
                }

                if (segments.Length == 1 && string.Equals(segments[0], "manifest.json", StringComparison.OrdinalIgnoreCase))
                {
                    manifestEntry = entry;
                }
                else if (segments.Length >= 2 && string.Equals(segments[0], "media", StringComparison.OrdinalIgnoreCase))
                {
                    entriesToExtract.Add((entry, Path.Combine(segments)));
                }
            }

            if (manifestEntry is null)
            {
                errorMessage = "Geçersiz .torenpak paketi: manifest.json bulunamadı.";
                return false;
            }

            var rootSessions = string.IsNullOrWhiteSpace(sessionsRootDir)
                ? Path.Combine(AppStoragePaths.GetDataDirectory(), "ceremony_sessions")
                : Path.GetFullPath(sessionsRootDir);
            workDir = Path.GetFullPath(Path.Combine(rootSessions, Guid.NewGuid().ToString("N")[..10]));
            Directory.CreateDirectory(workDir);
            var workPrefix = workDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            CeremonyRundown? loaded;
            using (var ms = manifestEntry.Open())
            using (var sr = new StreamReader(ms, Encoding.UTF8))
            {
                loaded = JsonSerializer.Deserialize<CeremonyRundown>(sr.ReadToEnd(), StudioJsonOptions.Default);
            }
            if (loaded is null)
            {
                TryDeleteDirectory(workDir);
                errorMessage = "manifest.json okunamadı.";
                return false;
            }

            foreach (var (entry, rel) in entriesToExtract)
            {
                if (!ArchiveSecurityHelper.TryResolveSafeExtractPath(workDir, rel, out var dest))
                {
                    TryDeleteDirectory(workDir);
                    errorMessage = "Güvenlik hatası: Hedef klasör dışına çıkarım engellendi.";
                    return false;
                }
                var parent = Path.GetDirectoryName(dest);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                using var es = entry.Open();
                using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write);
                es.CopyTo(fs);
            }

            string ResolveBundled(string? path)
            {
                if (string.IsNullOrWhiteSpace(path)) return string.Empty;
                var trimmed = path.Trim();
                if (!Path.IsPathRooted(trimmed))
                {
                    var candidate = Path.GetFullPath(Path.Combine(workDir, trimmed.Replace('/', Path.DirectorySeparatorChar)));
                    if (candidate.StartsWith(workPrefix, cmp) && File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                return AppStoragePaths.ResolveStoredPath(trimmed);
            }

            loaded.DefaultAnthemPath = ResolveBundled(loaded.DefaultAnthemPath);
            loaded.DefaultSilenceAudioPath = ResolveBundled(loaded.DefaultSilenceAudioPath);
            loaded.DefaultBackgroundMusicPath = ResolveBundled(loaded.DefaultBackgroundMusicPath);

            foreach (var cue in loaded.Cues)
            {
                cue.MediaPath = ResolveBundled(cue.MediaPath);
                cue.SilenceAudioPath = ResolveBundled(cue.SilenceAudioPath);
                cue.AnthemAudioPath = ResolveBundled(cue.AnthemAudioPath);
            }

            rundown = loaded;
            extractedWorkDir = workDir;
            return true;
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(workDir)) TryDeleteDirectory(workDir);
            errorMessage = "Tören paketi açılamadı: " + ex.Message;
            return false;
        }
    }

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch
        {
        }
    }

    public static bool ImportSlidesIntoCue(string filePath, out CeremonyCue cue, out string errorMessage)
    {
        cue = new CeremonyCue();
        errorMessage = string.Empty;

        if (!File.Exists(filePath))
        {
            errorMessage = "Dosya bulunamadı: " + filePath;
            return false;
        }

        var title = Path.GetFileNameWithoutExtension(filePath);
        if (filePath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase))
        {
            if (!PptxHandler.ImportPptx(filePath, out var slides, out errorMessage))
                return false;

            cue = new CeremonyCue
            {
                Title = title,
                Type = CeremonyCueType.SlideDeck,
                Slides = slides
            };
            return true;
        }

        if (filePath.EndsWith(".toren", StringComparison.OrdinalIgnoreCase))
        {
            if (!ProjectSerializer.LoadProject(filePath, out var proj, out errorMessage))
                return false;

            cue = new CeremonyCue
            {
                Title = string.IsNullOrWhiteSpace(proj.ProjectTitle) ? title : proj.ProjectTitle,
                Type = CeremonyCueType.SlideDeck,
                Slides = proj.Slides
            };
            return true;
        }

        errorMessage = "Yalnızca .toren ve .pptx dosyaları slayt öğesi olarak içe aktarılabilir.";
        return false;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "dosya.bin";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
        {
            sb.Append(Array.IndexOf(invalid, ch) >= 0 || ch == '/' || ch == '\\' ? '_' : ch);
        }
        return sb.ToString();
    }
}
