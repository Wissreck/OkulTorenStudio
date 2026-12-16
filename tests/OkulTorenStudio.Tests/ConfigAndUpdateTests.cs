using System.Formats.Tar;
using System.IO.Compression;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Updates;
using Xunit;

namespace OkulTorenStudio.Tests;

public class ConfigAndUpdateTests
{
    private static readonly string[] ValidArchiveEntries = { "OkulTorenStudio.exe", "runtimes/win-x64/native/libSkiaSharp.dll" };
    private static readonly string[] TraversalEntryRel = { "../../evil.dll" };
    private static readonly string[] TraversalEntryUnixAbs = { "/etc/passwd" };
    private static readonly string[] TraversalEntryWinAbs = { "C:\\Windows\\System32\\x.dll" };

    [Fact]
    public void SchoolProfileAndBackup_PortableRelativePathsAndZipRoundTrip()
    {
        using var scope = new TempDirectoryScope("okul_bak_");
        var srcDir = scope.Combine("src");
        var dstDir = scope.Combine("dst");
        var zipPath = scope.Combine("backup.zip");
        var evilZipPath = scope.Combine("evil.zip");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(dstDir);

        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(srcDir);
        var rel = AppStoragePaths.ToPortablePath(sounds[0].FilePath, srcDir);
        Assert.Equal("sounds/klasik_okul_zili.wav", rel);

        var resolvedInDst = AppStoragePaths.ResolveStoredPath(rel, dstDir);
        Assert.Equal(Path.GetFullPath(Path.Combine(dstDir, "sounds", "klasik_okul_zili.wav")), resolvedInDst);

        var profile = new SchoolProfile
        {
            SchoolName = "Cumhuriyet Fen Lisesi",
            Province = "Ankara",
            District = "Çankaya",
            PrincipalName = "Kemal Aydın",
            AcademicYear = "2026-2027",
            Phone = "0312 111 22 33"
        };
        SchoolProfileStore.Save(profile, srcDir);
        var petitionMap = profile.BuildDefaultPetitionValues();
        Assert.Equal("Cumhuriyet Fen Lisesi", petitionMap["OKUL_ADI"]);
        Assert.Equal("Kemal Aydın", petitionMap["MUDUR_ADI"]);

        AppSettingsStore.Save(new AppSettings { ThemeIndex = 2, RoleFilter = "Auditorium" }, srcDir);

        Assert.True(SchoolProfileStore.ExportBackupZip(zipPath, srcDir, out var err), err);
        Assert.True(File.Exists(zipPath));

        Assert.True(SchoolProfileStore.ImportBackupZip(zipPath, dstDir, out err), err);
        var loadedProfile = SchoolProfileStore.Load(dstDir);
        var loadedSettings = AppSettingsStore.Load(dstDir);
        Assert.Equal("Cumhuriyet Fen Lisesi", loadedProfile.SchoolName);
        Assert.Equal(2, loadedSettings.ThemeIndex);
        Assert.Equal("Auditorium", loadedSettings.RoleFilter);
        Assert.True(File.Exists(resolvedInDst));

        using (var fs = new FileStream(evilZipPath, FileMode.Create))
        using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(za, "../escape.txt", "malicious");
        }
        Assert.False(SchoolProfileStore.ImportBackupZip(evilZipPath, dstDir, out var secErr));
        Assert.Contains("Güvenlik", secErr);
        Assert.False(File.Exists(scope.Combine("escape.txt")));
    }

    [Fact]
    public void SingleInstanceGuard_BlocksSecondInstanceAndReleasesOnDispose()
    {
        using var scope = new TempDirectoryScope("okul_lock_");
        using (var g1 = SingleInstanceGuard.TryAcquire(scope.Path))
        {
            Assert.True(g1.IsPrimaryInstance);
            using var g2 = SingleInstanceGuard.TryAcquire(scope.Path);
            Assert.False(g2.IsPrimaryInstance);
        }

        using var g3 = SingleInstanceGuard.TryAcquire(scope.Path);
        Assert.True(g3.IsPrimaryInstance);
    }

    [Fact]
    public void AppModuleCatalog_PresetsAndToggle_WorkWithBackwardCompatibleNullList()
    {
        using var scope = new TempDirectoryScope("okul_mods_");
        var settings = new AppSettings();
        Assert.Null(settings.EnabledModules);
        Assert.Equal(11, AppModuleCatalog.GetEnabledModuleKeys(settings).Count);
        Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.Timetable));

        AppModuleCatalog.SetEnabled(settings, AppModuleId.MediaDownloader, false);
        Assert.NotNull(settings.EnabledModules);
        Assert.Equal(10, settings.EnabledModules!.Count);
        Assert.False(AppModuleCatalog.IsEnabled(settings, AppModuleId.MediaDownloader));
        Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.ExamSeating));

        AppModuleCatalog.ApplyPreset(settings, "Admin");
        Assert.Equal(6, settings.EnabledModules.Count);
        Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.BellSchedule));
        Assert.False(AppModuleCatalog.IsEnabled(settings, AppModuleId.CeremonyConsole));

        settings.FirstRunCompleted = true;
        settings.AutoSaveIntervalSeconds = 120;
        settings.ShowThemeShowcaseOnHome = false;
        settings.ShowRecentFilesOnHome = false;
        settings.StartupPage = "Timetable";
        settings.CheckUpdatesOnStartup = false;
        AppSettingsStore.Save(settings, scope.Path);

        var reloaded = AppSettingsStore.Load(scope.Path);
        Assert.True(reloaded.FirstRunCompleted);
        Assert.Equal(120, reloaded.AutoSaveIntervalSeconds);
        Assert.False(reloaded.ShowThemeShowcaseOnHome);
        Assert.False(reloaded.ShowRecentFilesOnHome);
        Assert.Equal("Timetable", reloaded.StartupPage);
        Assert.False(reloaded.CheckUpdatesOnStartup);
        Assert.Equal(6, AppModuleCatalog.GetEnabledModuleKeys(reloaded).Count);
    }

    [Fact]
    public void AppUpdateService_VersionComparison_AssetSelection_AndZipSlipRejection()
    {
        Assert.True(AppUpdateService.CompareVersions("v2.10.0", "2.9.0") > 0);
        Assert.True(AppUpdateService.CompareVersions("2.10.0", "2.10.0") == 0);
        Assert.True(AppUpdateService.CompareVersions("2.8.9", "v2.10.0") < 0);

        var assets = new List<ReleaseAssetInfo>
        {
            new("OkulTorenStudio-Windows-x64-Portable.zip", "https://example.invalid/full.zip", 250_000_000),
            new("OkulTorenStudio-Windows-x64-AppUpdate.zip", "https://example.invalid/lite.zip", 40_000_000),
            new("OkulTorenStudio-Linux-x64-AppUpdate.tar.gz", "https://example.invalid/lite.tar.gz", 38_000_000),
            new("OkulTorenStudio-Linux-Pardus-x64.tar.gz", "https://example.invalid/full.tar.gz", 90_000_000),
            new("OkulTorenStudio-Linux-Pardus-x64.deb", "https://example.invalid/app.deb", 70_000_000),
            new("OkulTorenStudio-Linux-x64.AppImage", "https://example.invalid/app.AppImage", 83_000_000)
        };

        var winLite = AppUpdateService.SelectBestAsset(
            assets, UpdateInstallMode.WindowsPortableZip, hasExistingLibVlc: true);
        Assert.Equal("OkulTorenStudio-Windows-x64-AppUpdate.zip", winLite?.Name);

        var winFull = AppUpdateService.SelectBestAsset(
            assets, UpdateInstallMode.WindowsPortableZip, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Windows-x64-Portable.zip", winFull?.Name);

        var linLite = AppUpdateService.SelectBestAsset(
            assets, UpdateInstallMode.LinuxTarball, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Linux-x64-AppUpdate.tar.gz", linLite?.Name);

        var linDeb = AppUpdateService.SelectBestAsset(
            assets, UpdateInstallMode.LinuxSystemDeb, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Linux-Pardus-x64.deb", linDeb?.Name);

        Assert.True(AppUpdateService.ValidateArchiveEntryPaths(ValidArchiveEntries));
        Assert.False(AppUpdateService.ValidateArchiveEntryPaths(TraversalEntryRel));
        Assert.False(AppUpdateService.ValidateArchiveEntryPaths(TraversalEntryUnixAbs));
        Assert.False(AppUpdateService.ValidateArchiveEntryPaths(TraversalEntryWinAbs));
    }

    [Fact]
    public async Task AppUpdateService_ExtractAndValidateTarGzAsync_RejectsTraversalAndExtractsSafeArchive()
    {
        using var scope = new TempDirectoryScope("okul_tar_");
        var cleanTarGz = scope.Combine("clean.tar.gz");
        var evilTarGz = scope.Combine("evil.tar.gz");
        var cleanDest = scope.Combine("clean_out");
        var evilDest = scope.Combine("evil_out");
        Directory.CreateDirectory(cleanDest);
        Directory.CreateDirectory(evilDest);

        using (var fs = File.Create(cleanTarGz))
        using (var gz = new GZipStream(fs, CompressionMode.Compress))
        using (var tw = new TarWriter(gz, TarEntryFormat.Pax))
        {
            var data = System.Text.Encoding.UTF8.GetBytes("ok");
            using var ms = new MemoryStream(data);
            await tw.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, "OkulTorenStudio/readme.txt") { DataStream = ms });
        }

        var okRes = await AppUpdateService.ExtractAndValidateTarGzAsync(cleanTarGz, cleanDest);
        Assert.True(okRes.Ok, okRes.Error);
        Assert.True(File.Exists(Path.Combine(cleanDest, "OkulTorenStudio", "readme.txt")));

        using (var fs = File.Create(evilTarGz))
        using (var gz = new GZipStream(fs, CompressionMode.Compress))
        using (var tw = new TarWriter(gz, TarEntryFormat.Pax))
        {
            var data = System.Text.Encoding.UTF8.GetBytes("bad");
            using var ms = new MemoryStream(data);
            await tw.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, "../escaped.txt") { DataStream = ms });
        }

        var badRes = await AppUpdateService.ExtractAndValidateTarGzAsync(evilTarGz, evilDest);
        Assert.False(badRes.Ok);
        Assert.Contains("Güvenlik", badRes.Error);
        Assert.False(File.Exists(scope.Combine("escaped.txt")));
    }
}
