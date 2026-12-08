using System.IO.Compression;

namespace OkulTorenStudio.Core.Config;

public class SchoolProfile
{
    public string SchoolName { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string InstitutionHeader { get; set; } = string.Empty;
    public string PrincipalName { get; set; } = string.Empty;
    public string PrincipalTitle { get; set; } = "Okul Müdürü";
    public string VicePrincipalName { get; set; } = string.Empty;
    public string AcademicYear { get; set; } = GetDefaultAcademicYear();
    public string Phone { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string Motto { get; set; } = string.Empty;
    public string LogoBase64 { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SchoolName);

    public static string GetDefaultAcademicYear()
    {
        var now = DateTime.Now;
        int startYear = now.Month >= 8 ? now.Year : now.Year - 1;
        return $"{startYear}-{startYear + 1}";
    }

    public Dictionary<string, string> BuildDefaultPetitionValues() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["OKUL_ADI"] = SchoolName.Trim(),
        ["IL"] = Province.Trim(),
        ["ILCE"] = District.Trim(),
        ["MUDUR_ADI"] = PrincipalName.Trim(),
        ["MUDUR_YARDIMCISI"] = VicePrincipalName.Trim(),
        ["EGITIM_YILI"] = AcademicYear.Trim(),
        ["TELEFON"] = Phone.Trim(),
        ["EPOSTA"] = Email.Trim(),
        ["ADRES"] = Address.Trim(),
        ["WEB"] = Website.Trim(),
        ["TARIH"] = DateTime.Now.ToString("dd.MM.yyyy")
    };
}

public static class SchoolProfileStore
{
    private static readonly HashSet<string> AllowedConfigFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "school_profile.json",
        "app_settings.json",
        "bell_schedule.json",
        "petitions.json"
    };

    public static string GetProfilePath(string? dataDir = null)
    {
        var dir = string.IsNullOrWhiteSpace(dataDir) ? AppStoragePaths.GetDataDirectory() : Path.GetFullPath(dataDir);
        return Path.Combine(dir, "school_profile.json");
    }

    public static SchoolProfile Load(string? dataDir = null) =>
        AppStoragePaths.ReadJsonOrDefault(GetProfilePath(dataDir), () => new SchoolProfile());

    public static void Save(SchoolProfile profile, string? dataDir = null) =>
        AppStoragePaths.WriteJsonAtomic(GetProfilePath(dataDir), profile);

    public static bool ExportBackupZip(string zipPath, out string errorMessage) =>
        ExportBackupZip(zipPath, null, out errorMessage);

    public static bool ExportBackupZip(string zipPath, string? sourceDataDir, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var srcDir = string.IsNullOrWhiteSpace(sourceDataDir)
                ? AppStoragePaths.GetDataDirectory()
                : Path.GetFullPath(sourceDataDir);

            var fullZip = Path.GetFullPath(zipPath);
            var zipParent = Path.GetDirectoryName(fullZip);
            if (!string.IsNullOrEmpty(zipParent)) Directory.CreateDirectory(zipParent);

            var tempZip = fullZip + ".tmp." + Guid.NewGuid().ToString("N")[..8];
            using (var fs = new FileStream(tempZip, FileMode.Create, FileAccess.Write))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (var fileName in AllowedConfigFiles)
                {
                    var full = Path.Combine(srcDir, fileName);
                    if (File.Exists(full))
                    {
                        archive.CreateEntryFromFile(full, fileName, CompressionLevel.Optimal);
                    }
                }

                var soundsDir = Path.Combine(srcDir, "sounds");
                if (Directory.Exists(soundsDir))
                {
                    foreach (var file in Directory.GetFiles(soundsDir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(srcDir, file).Replace('\\', '/');
                        archive.CreateEntryFromFile(file, rel, CompressionLevel.Optimal);
                    }
                }
            }

            File.Move(tempZip, fullZip, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Yedek paketi oluşturulamadı: " + ex.Message;
            return false;
        }
    }

    public static bool ImportBackupZip(string zipPath, out string errorMessage) =>
        ImportBackupZip(zipPath, null, out errorMessage);

    public static bool ImportBackupZip(string zipPath, string? targetDataDir, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(zipPath))
            {
                errorMessage = "Yedek dosyası bulunamadı.";
                return false;
            }

            var dstDir = string.IsNullOrWhiteSpace(targetDataDir)
                ? AppStoragePaths.GetDataDirectory()
                : Path.GetFullPath(targetDataDir);
            Directory.CreateDirectory(dstDir);
            var dstSoundsDir = Path.GetFullPath(Path.Combine(dstDir, "sounds"));
            var dstDirPrefix = dstDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var dstSoundsPrefix = dstSoundsDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            using var archive = ZipFile.OpenRead(zipPath);
            var validEntries = new List<(ZipArchiveEntry Entry, string TargetPath)>();

            foreach (var entry in archive.Entries)
            {
                var normalized = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrEmpty(normalized) || normalized.EndsWith('/')) continue;

                var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Any(s => s == ".." || s == ".") || Path.IsPathRooted(normalized))
                {
                    errorMessage = "Güvenlik hatası: Arşivde geçersiz yol tespit edildi.";
                    return false;
                }

                if (segments.Length == 1 && AllowedConfigFiles.Contains(segments[0]))
                {
                    var dest = Path.GetFullPath(Path.Combine(dstDir, segments[0]));
                    if (!dest.StartsWith(dstDirPrefix, cmp))
                    {
                        errorMessage = "Güvenlik hatası: Hedef dizin dışına yazım engellendi.";
                        return false;
                    }
                    validEntries.Add((entry, dest));
                }
                else if (segments.Length >= 2 && string.Equals(segments[0], "sounds", StringComparison.OrdinalIgnoreCase))
                {
                    var subRel = Path.Combine(segments.Skip(1).ToArray());
                    var dest = Path.GetFullPath(Path.Combine(dstSoundsDir, subRel));
                    if (!dest.StartsWith(dstSoundsPrefix, cmp))
                    {
                        errorMessage = "Güvenlik hatası: Ses klasörü dışına yazım engellendi.";
                        return false;
                    }
                    validEntries.Add((entry, dest));
                }
            }

            if (validEntries.Count == 0)
            {
                errorMessage = "Yedek arşivinde geri yüklenecek geçerli ayar dosyası bulunamadı.";
                return false;
            }

            foreach (var (entry, targetPath) in validEntries)
            {
                var parent = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                var tempFile = targetPath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
                using (var es = entry.Open())
                using (var fs = new FileStream(tempFile, FileMode.Create, FileAccess.Write))
                {
                    es.CopyTo(fs);
                }
                File.Move(tempFile, targetPath, overwrite: true);
            }

            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Yedek geri yüklenemedi: " + ex.Message;
            return false;
        }
    }
}
