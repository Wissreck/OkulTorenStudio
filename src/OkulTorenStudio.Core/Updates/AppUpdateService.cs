using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.Updates;

public enum UpdateInstallMode
{
    WindowsPortableZip,
    LinuxTarball,
    LinuxAppImage,
    LinuxSystemDeb,
    DevelopmentSourceBuild
}

public sealed record ReleaseAssetInfo(string Name, string DownloadUrl, long SizeBytes);

public sealed record UpdateCheckResult(
    bool Success,
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseName,
    string ReleaseNotes,
    string HtmlUrl,
    ReleaseAssetInfo? SelectedAsset,
    UpdateInstallMode InstallMode,
    string ErrorMessage);

public sealed record StagedUpdateResult(
    bool Success,
    UpdateInstallMode InstallMode,
    string StagingRoot,
    string PayloadRoot,
    string DownloadedFilePath,
    string Version,
    string ErrorMessage);

public static class AppUpdateService
{
    public const string RepoOwner = "Wissreck";
    public const string RepoName = "OkulTorenStudio";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
    public const string ReleasesPageUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";

    public const string WindowsAppUpdateAssetName = "OkulTorenStudio-Windows-x64-AppUpdate.zip";
    public const string WindowsPortableAssetName = "OkulTorenStudio-Windows-x64-Portable.zip";
    public const string LinuxAppUpdateAssetName = "OkulTorenStudio-Linux-x64-AppUpdate.tar.gz";
    public const string LinuxTarballAssetName = "OkulTorenStudio-Linux-Pardus-x64.tar.gz";
    public const string LinuxDebAssetName = "OkulTorenStudio-Linux-Pardus-x64.deb";
    public const string LinuxAppImageAssetName = "OkulTorenStudio-Linux-x64.AppImage";

    private static readonly SearchValues<char> VersionMetadataSeparators = SearchValues.Create("-+");
    private static readonly byte[] ElfMagic = { 0x7F, (byte)'E', (byte)'L', (byte)'F' };
    private static readonly char[] LineBreakChars = { '\r', '\n' };
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("OkulTorenStudio", CurrentVersion));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static string CurrentVersion
    {
        get
        {
            var v = typeof(AppUpdateService).Assembly.GetName().Version
                 ?? Assembly.GetEntryAssembly()?.GetName().Version;
            if (v is null) return "2.13.0";
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    public static int CompareVersions(string? left, string? right)
    {
        var l = ParseVersionSegments(left);
        var r = ParseVersionSegments(right);
        for (int i = 0; i < 4; i++)
        {
            int cmp = l[i].CompareTo(r[i]);
            if (cmp != 0) return cmp;
        }
        return 0;
    }

    private static int[] ParseVersionSegments(string? raw)
    {
        var result = new int[4];
        if (string.IsNullOrWhiteSpace(raw)) return result;

        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int dash = s.AsSpan().IndexOfAny(VersionMetadataSeparators);
        if (dash >= 0) s = s[..dash];

        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < Math.Min(4, parts.Length); i++)
        {
            var digits = new string(parts[i].TakeWhile(char.IsDigit).ToArray());
            if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
                result[i] = val;
        }
        return result;
    }

    public static UpdateInstallMode DetectInstallMode(string? appDir = null, string? appImageEnv = null)
    {
        var baseDir = Path.GetFullPath(string.IsNullOrWhiteSpace(appDir) ? AppContext.BaseDirectory : appDir);

        // Check if running directly from a source checkout bin/ directory
        var probe = baseDir;
        for (int i = 0; i < 6 && !string.IsNullOrEmpty(probe); i++)
        {
            if (File.Exists(Path.Combine(probe, "OkulTorenStudio.sln"))
                || File.Exists(Path.Combine(probe, "OkulTorenStudio.App.csproj"))
                || File.Exists(Path.Combine(probe, "OkulTorenStudio.Tests.csproj")))
            {
                return UpdateInstallMode.DevelopmentSourceBuild;
            }
            probe = Path.GetDirectoryName(probe) ?? string.Empty;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return UpdateInstallMode.WindowsPortableZip;
        }

        var appImage = appImageEnv ?? Environment.GetEnvironmentVariable("APPIMAGE");
        if (!string.IsNullOrWhiteSpace(appImage) && File.Exists(appImage))
        {
            return UpdateInstallMode.LinuxAppImage;
        }

        if (IsDirectoryWritable(baseDir))
        {
            return UpdateInstallMode.LinuxTarball;
        }

        return UpdateInstallMode.LinuxSystemDeb;
    }

    public static string GetInstallModeDisplayName(UpdateInstallMode mode) => mode switch
    {
        UpdateInstallMode.WindowsPortableZip => "Windows Taşınabilir / Yerinde Kurulum",
        UpdateInstallMode.LinuxTarball => "Linux / Pardus Taşınabilir Klasör",
        UpdateInstallMode.LinuxAppImage => "Linux AppImage",
        UpdateInstallMode.LinuxSystemDeb => "Linux Sistem Paketi (.deb — Yönetici Yetkisi)",
        UpdateInstallMode.DevelopmentSourceBuild => "Geliştirici / Kaynak Kod Çalıştırması",
        _ => "Standart"
    };

    public static ReleaseAssetInfo? SelectBestAsset(
        IReadOnlyList<ReleaseAssetInfo> assets,
        UpdateInstallMode mode,
        bool hasExistingLibVlc)
    {
        if (assets.Count == 0) return null;

        ReleaseAssetInfo? Find(string exactName) =>
            assets.FirstOrDefault(a => string.Equals(a.Name, exactName, StringComparison.OrdinalIgnoreCase));

        return mode switch
        {
            UpdateInstallMode.WindowsPortableZip =>
                (hasExistingLibVlc ? Find(WindowsAppUpdateAssetName) : null)
                ?? Find(WindowsPortableAssetName),

            UpdateInstallMode.LinuxTarball =>
                Find(LinuxAppUpdateAssetName)
                ?? Find(LinuxTarballAssetName),

            UpdateInstallMode.LinuxAppImage =>
                Find(LinuxAppImageAssetName)
                ?? Find(LinuxTarballAssetName),

            UpdateInstallMode.LinuxSystemDeb =>
                Find(LinuxDebAssetName)
                ?? Find(LinuxAppImageAssetName),

            _ => Find(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? WindowsPortableAssetName : LinuxTarballAssetName)
                 ?? assets[0]
        };
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var current = CurrentVersion;
        var mode = DetectInstallMode();

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(18));

            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            using var resp = await Http.SendAsync(req, timeoutCts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, false, current, current, string.Empty, string.Empty,
                    ReleasesPageUrl, null, mode, $"GitHub yanıt vermedi (HTTP {(int)resp.StatusCode}).");
            }

            var json = await resp.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            var release = JsonSerializer.Deserialize<GitHubReleaseDto>(json);
            if (release is null || string.IsNullOrWhiteSpace(release.TagName))
            {
                return new UpdateCheckResult(false, false, current, current, string.Empty, string.Empty,
                    ReleasesPageUrl, null, mode, "Sürüm bilgisi okunamadı.");
            }

            var latestNorm = release.TagName.Trim().TrimStart('v', 'V');
            bool hasUpdate = CompareVersions(latestNorm, current) > 0;
            var assets = (release.Assets ?? new List<GitHubAssetDto>())
                .Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.BrowserDownloadUrl))
                .Select(a => new ReleaseAssetInfo(a.Name!, a.BrowserDownloadUrl!, a.Size))
                .ToList();

            bool hasLibVlc = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64"));
            var best = SelectBestAsset(assets, mode, hasLibVlc);

            return new UpdateCheckResult(
                Success: true,
                HasUpdate: hasUpdate,
                CurrentVersion: current,
                LatestVersion: latestNorm,
                ReleaseName: string.IsNullOrWhiteSpace(release.Name) ? $"v{latestNorm}" : release.Name!,
                ReleaseNotes: release.Body ?? string.Empty,
                HtmlUrl: string.IsNullOrWhiteSpace(release.HtmlUrl) ? ReleasesPageUrl : release.HtmlUrl!,
                SelectedAsset: best,
                InstallMode: mode,
                ErrorMessage: string.Empty);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(false, false, current, current, string.Empty, string.Empty,
                ReleasesPageUrl, null, mode, "Güncelleme denetimi zaman aşımına uğradı veya iptal edildi.");
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, false, current, current, string.Empty, string.Empty,
                ReleasesPageUrl, null, mode, "Güncelleme sunucusuna ulaşılamadı: " + ex.Message);
        }
    }

    public static async Task<StagedUpdateResult> DownloadAndStageUpdateAsync(
        UpdateCheckResult check,
        IProgress<(double Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        if (check.SelectedAsset is null)
        {
            return new StagedUpdateResult(false, check.InstallMode, string.Empty, string.Empty, string.Empty,
                check.LatestVersion, "Bu işletim sistemi için uygun güncelleme paketi bulunamadı.");
        }

        var asset = check.SelectedAsset;
        var stageRoot = Path.Combine(
            Path.GetTempPath(),
            $"OkulTorenStudio_Update_{SanitizeFileToken(check.LatestVersion)}_{Guid.NewGuid():N}"[..48]);

        StagedUpdateResult FailAndCleanup(string message)
        {
            TryDeleteDir(stageRoot);
            return new StagedUpdateResult(false, check.InstallMode, string.Empty, string.Empty, string.Empty,
                check.LatestVersion, message);
        }

        try
        {
            Directory.CreateDirectory(stageRoot);

            string downloadTarget = check.InstallMode == UpdateInstallMode.LinuxSystemDeb
                ? Path.Combine(ResolveDownloadsDirectory(), asset.Name)
                : Path.Combine(stageRoot, asset.Name);

            progress?.Report((0, $"İndiriliyor: {asset.Name}..."));

            using (var dlCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                dlCts.CancelAfter(TimeSpan.FromMinutes(10));
                using var resp = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, dlCts.Token).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                long totalBytes = resp.Content.Headers.ContentLength ?? asset.SizeBytes;
                await using var netStream = await resp.Content.ReadAsStreamAsync(dlCts.Token).ConfigureAwait(false);
                await using var fileStream = new FileStream(downloadTarget, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long downloaded = 0;
                int lastReportedPct = -1;
                int read;
                while ((read = await netStream.ReadAsync(buffer, dlCts.Token).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), dlCts.Token).ConfigureAwait(false);
                    downloaded += read;
                    if (totalBytes > 0)
                    {
                        double pct = Math.Clamp(downloaded * 85.0 / totalBytes, 0, 85);
                        int intPct = (int)pct;
                        if (intPct != lastReportedPct)
                        {
                            lastReportedPct = intPct;
                            double mbDone = downloaded / (1024.0 * 1024.0);
                            double mbTotal = totalBytes / (1024.0 * 1024.0);
                            progress?.Report((pct, $"İndiriliyor: {mbDone:0.1} / {mbTotal:0.1} MB"));
                        }
                    }
                }
            }

            if (check.InstallMode == UpdateInstallMode.LinuxSystemDeb)
            {
                if (!HasFileMagic(downloadTarget, "!<arch>"u8))
                {
                    try { File.Delete(downloadTarget); } catch { }
                    return FailAndCleanup("İndirilen .deb dosyası geçerli görünmüyor.");
                }
                progress?.Report((100, $"Paket indirildi: {downloadTarget}"));
                return new StagedUpdateResult(true, check.InstallMode, stageRoot, Path.GetDirectoryName(downloadTarget) ?? string.Empty,
                    downloadTarget, check.LatestVersion, string.Empty);
            }

            if (check.InstallMode == UpdateInstallMode.LinuxAppImage)
            {
                if (!HasFileMagic(downloadTarget, ElfMagic))
                {
                    return FailAndCleanup("İndirilen AppImage dosyası geçerli ELF ikilisi değil.");
                }
                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    File.SetUnixFileMode(downloadTarget,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                        UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                }
                progress?.Report((100, "AppImage paketi hazır."));
                return new StagedUpdateResult(true, check.InstallMode, stageRoot, stageRoot, downloadTarget, check.LatestVersion, string.Empty);
            }

            progress?.Report((90, "Paket doğrulanıyor ve açılıyor..."));
            var extractDir = Path.Combine(stageRoot, "payload");
            Directory.CreateDirectory(extractDir);

            if (downloadTarget.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var zipOk = await Task.Run(() =>
                {
                    using var fs = new FileStream(downloadTarget, FileMode.Open, FileAccess.Read, FileShare.Read);
                    using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
                    if (!ValidateArchiveEntryPaths(zip.Entries.Select(e => e.FullName)))
                        return false;
                    zip.ExtractToDirectory(extractDir, overwriteFiles: true);
                    return true;
                }, ct).ConfigureAwait(false);

                if (!zipOk)
                {
                    return FailAndCleanup("Güvenlik denetimi: arşiv geçersiz yol içeriyor.");
                }
            }
            else if (downloadTarget.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            {
                var (tarOk, tarErr) = await ExtractAndValidateTarGzAsync(downloadTarget, extractDir, ct).ConfigureAwait(false);
                if (!tarOk)
                {
                    return FailAndCleanup(tarErr);
                }
            }
            else
            {
                return FailAndCleanup("Desteklenmeyen güncelleme paketi uzantısı.");
            }

            var payloadRoot = ResolvePayloadRoot(extractDir);
            if (string.IsNullOrEmpty(payloadRoot))
            {
                return FailAndCleanup("Güncelleme paketi beklenen uygulama ikilisini içermiyor.");
            }

            progress?.Report((100, "Güncelleme kuruluma hazır."));
            return new StagedUpdateResult(true, check.InstallMode, stageRoot, payloadRoot, downloadTarget, check.LatestVersion, string.Empty);
        }
        catch (Exception ex)
        {
            return FailAndCleanup("Güncelleme indirilemedi: " + ex.Message);
        }
    }

    public static bool LaunchStagedUpdateAndPrepareExit(StagedUpdateResult staged, out string errorMessage)
    {
        errorMessage = string.Empty;
        if (!staged.Success)
        {
            errorMessage = "Hazırlanmış geçerli güncelleme bulunamadı.";
            return false;
        }

        try
        {
            int pid = Environment.ProcessId;
            var targetDir = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (staged.InstallMode == UpdateInstallMode.WindowsPortableZip)
            {
                var exeName = File.Exists(Path.Combine(staged.PayloadRoot, "OkulTorenStudio.exe"))
                    ? "OkulTorenStudio.exe"
                    : "OkulTorenStudio";
                var psScriptPath = Path.Combine(staged.StagingRoot, "apply_update.ps1");
                var ps = BuildWindowsApplyScript(pid, staged.PayloadRoot, targetDir, staged.StagingRoot, exeName);
                File.WriteAllText(psScriptPath, ps, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                var psi = new ProcessStartInfo("powershell.exe")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-ExecutionPolicy");
                psi.ArgumentList.Add("Bypass");
                psi.ArgumentList.Add("-WindowStyle");
                psi.ArgumentList.Add("Hidden");
                psi.ArgumentList.Add("-File");
                psi.ArgumentList.Add(psScriptPath);
                using var launched = Process.Start(psi);
                if (launched is null) { errorMessage = "Güncelleyici süreç başlatılamadı."; return false; }
                return true;
            }

            if (staged.InstallMode == UpdateInstallMode.LinuxTarball)
            {
                var shPath = Path.Combine(staged.StagingRoot, "apply_update.sh");
                var sh = BuildLinuxTarballApplyScript(pid, staged.PayloadRoot, targetDir, staged.StagingRoot);
                File.WriteAllText(shPath, sh, new UTF8Encoding(false));
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(shPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

                var psi = new ProcessStartInfo("/bin/sh")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add(shPath);
                using var launched = Process.Start(psi);
                if (launched is null) { errorMessage = "Güncelleyici betik başlatılamadı."; return false; }
                return true;
            }

            if (staged.InstallMode == UpdateInstallMode.LinuxAppImage)
            {
                var currentAppImage = Environment.GetEnvironmentVariable("APPIMAGE") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(currentAppImage))
                {
                    errorMessage = "APPIMAGE yolu bulunamadı.";
                    return false;
                }
                var shPath = Path.Combine(staged.StagingRoot, "apply_appimage.sh");
                var sh = BuildLinuxAppImageApplyScript(pid, staged.DownloadedFilePath, currentAppImage, staged.StagingRoot);
                File.WriteAllText(shPath, sh, new UTF8Encoding(false));
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(shPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

                var psi = new ProcessStartInfo("/bin/sh")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add(shPath);
                using var launched = Process.Start(psi);
                if (launched is null) { errorMessage = "AppImage güncelleyici başlatılamadı."; return false; }
                return true;
            }

            errorMessage = "Bu kurulum biçimi otomatik yerinde güncellemeyi desteklemiyor.";
            return false;
        }
        catch (Exception ex)
        {
            errorMessage = "Güncelleyici başlatılamadı: " + ex.Message;
            return false;
        }
    }

    public static bool ValidateArchiveEntryPaths(IEnumerable<string> entryPaths) =>
        ArchiveSecurityHelper.ValidateEntryPaths(entryPaths);

    public static string ResolvePayloadRoot(string extractDir)
    {
        static bool HasBinary(string dir) =>
            File.Exists(Path.Combine(dir, "OkulTorenStudio.exe")) ||
            File.Exists(Path.Combine(dir, "OkulTorenStudio"));

        if (HasBinary(extractDir)) return extractDir;

        foreach (var sub in Directory.GetDirectories(extractDir))
        {
            if (HasBinary(sub)) return sub;
        }
        return string.Empty;
    }

    internal static async Task<(bool Ok, string Error)> ExtractAndValidateTarGzAsync(
        string tarGzPath,
        string destDir,
        CancellationToken ct = default)
    {
        var listPsi = new ProcessStartInfo("tar")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        listPsi.ArgumentList.Add("-tzf");
        listPsi.ArgumentList.Add(tarGzPath);

        using (var lp = Process.Start(listPsi))
        {
            if (lp is null)
                return (false, "tar aracı başlatılamadı.");

            var outTask = lp.StandardOutput.ReadToEndAsync(ct);
            var errTask = lp.StandardError.ReadToEndAsync(ct);
            await Task.WhenAll(outTask, errTask, lp.WaitForExitAsync(ct)).ConfigureAwait(false);
            if (lp.ExitCode != 0)
                return (false, "Güncelleme arşivi bozuk: " + errTask.Result);

            var lines = outTask.Result.Split(LineBreakChars, StringSplitOptions.RemoveEmptyEntries);
            if (!ValidateArchiveEntryPaths(lines))
                return (false, "Güvenlik denetimi: tar arşivi geçersiz yol içeriyor.");
        }

        var extPsi = new ProcessStartInfo("tar")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        extPsi.ArgumentList.Add("-xzf");
        extPsi.ArgumentList.Add(tarGzPath);
        extPsi.ArgumentList.Add("-C");
        extPsi.ArgumentList.Add(destDir);

        using var ep = Process.Start(extPsi);
        if (ep is null)
            return (false, "tar açma işlemi başlatılamadı.");

        var extOutTask = ep.StandardOutput.ReadToEndAsync(ct);
        var extErrTask = ep.StandardError.ReadToEndAsync(ct);
        await Task.WhenAll(extOutTask, extErrTask, ep.WaitForExitAsync(ct)).ConfigureAwait(false);
        if (ep.ExitCode != 0)
            return (false, "Arşiv açılamadı: " + extErrTask.Result);

        return (true, string.Empty);
    }

    private static string BuildWindowsApplyScript(int pid, string payloadRoot, string targetDir, string stagingRoot, string exeName)
    {
        static string PsEsc(string v) => v.Replace("'", "''");
        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine($"$waitPid = {pid}");
        sb.AppendLine("$deadline = (Get-Date).AddSeconds(25)");
        sb.AppendLine("while ((Get-Date) -lt $deadline) {");
        sb.AppendLine("  if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) { break }");
        sb.AppendLine("  Start-Sleep -Milliseconds 250");
        sb.AppendLine("}");
        sb.AppendLine("Start-Sleep -Milliseconds 700");
        sb.AppendLine($"$src = '{PsEsc(payloadRoot)}'");
        sb.AppendLine($"$dst = '{PsEsc(targetDir)}'");
        sb.AppendLine($"$tmp = '{PsEsc(stagingRoot)}'");
        sb.AppendLine($"$exe = Join-Path $dst '{PsEsc(exeName)}'");
        sb.AppendLine("$skipTop = @('data','tools','.portable','crash.log')");
        sb.AppendLine("Get-ChildItem -LiteralPath $src -Force | ForEach-Object {");
        sb.AppendLine("  if ($skipTop -contains $_.Name.ToLowerInvariant()) { return }");
        sb.AppendLine("  $destPath = Join-Path $dst $_.Name");
        sb.AppendLine("  for ($try = 0; $try -lt 6; $try++) {");
        sb.AppendLine("    try {");
        sb.AppendLine("      if ($_.PSIsContainer) {");
        sb.AppendLine("        Copy-Item -LiteralPath $_.FullName -Destination $dst -Recurse -Force -ErrorAction Stop");
        sb.AppendLine("      } else {");
        sb.AppendLine("        Copy-Item -LiteralPath $_.FullName -Destination $destPath -Force -ErrorAction Stop");
        sb.AppendLine("      }");
        sb.AppendLine("      break");
        sb.AppendLine("    } catch {");
        sb.AppendLine("      Start-Sleep -Milliseconds 400");
        sb.AppendLine("    }");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine("if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -WorkingDirectory $dst }");
        sb.AppendLine("Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue");
        return sb.ToString();
    }

    private static string BuildLinuxTarballApplyScript(int pid, string payloadRoot, string targetDir, string stagingRoot)
    {
        static string ShEsc(string v) => "'" + v.Replace("'", "'\"'\"'") + "'";
        return $@"#!/bin/sh
WAIT_PID={pid}
i=0
while [ $i -lt 100 ] && kill -0 ""$WAIT_PID"" 2>/dev/null; do
  sleep 0.25
  i=$((i + 1))
done
sleep 0.5
SRC={ShEsc(payloadRoot)}
DST={ShEsc(targetDir)}
TMP={ShEsc(stagingRoot)}
for entry in ""$SRC""/* ""$SRC""/.*; do
  base=$(basename ""$entry"")
  case ""$base"" in
    .|..|data|tools|.portable|crash.log) continue ;;
  esac
  [ -e ""$entry"" ] || continue
  cp -af ""$entry"" ""$DST/""
done
[ -f ""$DST/OkulTorenStudio"" ] && chmod +x ""$DST/OkulTorenStudio""
nohup ""$DST/OkulTorenStudio"" >/dev/null 2>&1 &
rm -rf ""$TMP""
";
    }

    private static string BuildLinuxAppImageApplyScript(int pid, string newAppImage, string targetAppImage, string stagingRoot)
    {
        static string ShEsc(string v) => "'" + v.Replace("'", "'\"'\"'") + "'";
        return $@"#!/bin/sh
WAIT_PID={pid}
i=0
while [ $i -lt 100 ] && kill -0 ""$WAIT_PID"" 2>/dev/null; do
  sleep 0.25
  i=$((i + 1))
done
sleep 0.4
NEW={ShEsc(newAppImage)}
CUR={ShEsc(targetAppImage)}
TMP={ShEsc(stagingRoot)}
cp -f ""$NEW"" ""$CUR.tmp"" && chmod +x ""$CUR.tmp"" && mv -f ""$CUR.tmp"" ""$CUR""
nohup ""$CUR"" >/dev/null 2>&1 &
rm -rf ""$TMP""
";
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N")[..8]);
            File.WriteAllText(probe, "1");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool HasFileMagic(string filePath, ReadOnlySpan<byte> magic)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < magic.Length) return false;
            var buf = new byte[magic.Length];
            int read = fs.Read(buf, 0, buf.Length);
            return read == magic.Length && buf.AsSpan().SequenceEqual(magic);
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveDownloadsDirectory()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dl = string.IsNullOrWhiteSpace(home) ? string.Empty : Path.Combine(home, "Downloads");
        if (!string.IsNullOrWhiteSpace(dl) && Directory.Exists(dl)) return dl;
        return Path.GetTempPath();
    }

    private static string SanitizeFileToken(string raw)
    {
        var chars = (raw ?? "update").Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray();
        return new string(chars);
    }

    private static void TryDeleteDir(string path)
    {
        try { if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("assets")]
        public List<GitHubAssetDto>? Assets { get; set; }
    }

    private sealed class GitHubAssetDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }

        [JsonPropertyName("size")]
        public long Size { get; set; }
    }
}
