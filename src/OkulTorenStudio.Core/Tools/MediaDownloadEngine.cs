using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.Tools;

public enum MediaDownloadFormat
{
    Mp4Video = 0,
    WebmVideo,
    Mp3Audio,
    M4aAudio,
    WavAudio
}

public class MediaDownloadRequest
{
    public string Url { get; set; } = string.Empty;
    public string OutputDir { get; set; } = string.Empty;
    public MediaDownloadFormat Format { get; set; } = MediaDownloadFormat.Mp4Video;
    public int MaxHeight { get; set; } = 1080;
    public string ClipStartTime { get; set; } = string.Empty;
    public string ClipEndTime { get; set; } = string.Empty;
}

public class MediaDownloadProgress
{
    public bool HasPercent { get; set; }
    public double Percent { get; set; }
    public string Speed { get; set; } = string.Empty;
    public string Eta { get; set; } = string.Empty;
    public string StageText { get; set; } = string.Empty;
    public string DestinationFile { get; set; } = string.Empty;
}

public partial class MediaDownloadEngine : IDisposable
{
    private readonly object _procLock = new();
    private Process? _activeProc;
    private bool _operationActive;
    private bool _disposed;
    private volatile bool _canceled;
    private string _lastDest = string.Empty;
    private string _lastError = string.Empty;

    [GeneratedRegex(@"\[download\]\s+(\d+(?:\.\d+)?)%(?:.*?\sat\s+([^\s]+))?(?:.*?\sETA\s+([^\s]+))?", RegexOptions.None, 250)]
    private static partial Regex PercentProgressRegex();

    [GeneratedRegex(@"^\[(?:download|ExtractAudio)\]\s+Destination:\s+(.+)$", RegexOptions.None, 250)]
    private static partial Regex DestinationLineRegex();

    [GeneratedRegex("^\\[Merger\\]\\s+Merging formats into\\s+\"([^\"]+)\"$", RegexOptions.None, 250)]
    private static partial Regex MergerLineRegex();

    [GeneratedRegex(@"^\[download\]\s+(.+)\s+has already been downloaded$", RegexOptions.None, 250)]
    private static partial Regex AlreadyDownloadedRegex();

    public bool IsBusy
    {
        get
        {
            lock (_procLock)
            {
                if (_operationActive) return true;
                try { return _activeProc is not null && !_activeProc.HasExited; }
                catch { return false; }
            }
        }
    }

    private bool TryBeginOperation()
    {
        lock (_procLock)
        {
            if (_disposed || _operationActive || (_activeProc is not null && !IsProcessExitedSafe(_activeProc)))
                return false;
            _operationActive = true;
            return true;
        }
    }

    private void EndOperation(Process? proc)
    {
        lock (_procLock)
        {
            if (ReferenceEquals(_activeProc, proc))
                _activeProc = null;
            _operationActive = false;
        }
    }

    private static bool IsProcessExitedSafe(Process p)
    {
        try { return p.HasExited; }
        catch { return true; }
    }

    public static bool IsValidMediaUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var trimmed = url.Trim();
        if (trimmed.StartsWith('-')) return false;
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public event Action<int, string>? DownloadProgress;
    public event Action<string>? LogLine;
    public event Action<bool, string, string>? DownloadFinished;
    public event Action<bool, string, string>? ToolInstallFinished;

    public static bool IsAudioOnlyFormat(MediaDownloadFormat fmt) =>
        fmt is MediaDownloadFormat.Mp3Audio or MediaDownloadFormat.M4aAudio or MediaDownloadFormat.WavAudio;

    public static string FormatDisplayName(MediaDownloadFormat fmt) => fmt switch
    {
        MediaDownloadFormat.Mp4Video => "MP4 (Video + Ses)",
        MediaDownloadFormat.WebmVideo => "WEBM (Video + Ses)",
        MediaDownloadFormat.Mp3Audio => "MP3 (Sadece Ses)",
        MediaDownloadFormat.M4aAudio => "M4A (Yüksek Kalite Ses)",
        MediaDownloadFormat.WavAudio => "WAV (Kayıpsız Ses — Zil/Tören)",
        _ => "MP4"
    };

    public static string ToolsDirectory()
    {
        var dir = Path.Combine(ProjectSerializer.GetAppDataDirectory(), "tools");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string LocateYtDlp() => FindToolBinary("yt-dlp");
    public static string LocateFfmpeg() => FindToolBinary("ffmpeg");

    public static string LocateJsRuntime(out string runtimeName)
    {
        var deno = FindToolBinary("deno");
        if (!string.IsNullOrEmpty(deno)) { runtimeName = "deno"; return deno; }
        var node = FindToolBinary("node");
        if (!string.IsNullOrEmpty(node)) { runtimeName = "node"; return node; }
        runtimeName = string.Empty;
        return string.Empty;
    }

    private static string FindToolBinary(string baseName)
    {
        var suffix = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : string.Empty;
        var fileName = baseName + suffix;
        var appDir = AppContext.BaseDirectory;

        var c1 = Path.Combine(appDir, "tools", fileName);
        if (File.Exists(c1)) return Path.GetFullPath(c1);
        var c2 = Path.Combine(appDir, fileName);
        if (File.Exists(c2)) return Path.GetFullPath(c2);
        var c3 = Path.Combine(ToolsDirectory(), fileName);
        if (File.Exists(c3)) return Path.GetFullPath(c3);

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            var full = Path.Combine(dir.Trim(), fileName);
            if (File.Exists(full)) return full;
        }
        return string.Empty;
    }

    public static bool TryBuildDownloadSection(string? start, string? end, out string sectionArg, out string error)
    {
        sectionArg = string.Empty;
        error = string.Empty;
        var sRaw = (start ?? string.Empty).Trim();
        var eRaw = (end ?? string.Empty).Trim();
        if (sRaw.Length == 0 && eRaw.Length == 0)
            return false;

        int sSec = 0;
        string sNorm = "00:00";
        if (sRaw.Length > 0 && !TryParseTimestamp(sRaw, out sSec, out sNorm))
        {
            error = "Başlangıç zamanı geçersiz. SS, DD:SS veya SS:DD:SN biçiminde yazın (ör. 00:45).";
            return false;
        }

        if (eRaw.Length == 0)
        {
            sectionArg = $"*{sNorm}-inf";
            return true;
        }

        if (!TryParseTimestamp(eRaw, out int eSec, out string eNorm))
        {
            error = "Bitiş zamanı geçersiz. SS, DD:SS veya SS:DD:SN biçiminde yazın (ör. 01:30).";
            return false;
        }

        if (eSec <= sSec)
        {
            error = "Bitiş zamanı başlangıç zamanından büyük olmalıdır.";
            return false;
        }

        sectionArg = $"*{sNorm}-{eNorm}";
        return true;
    }

    private static bool TryParseTimestamp(string input, out int totalSeconds, out string normalized)
    {
        totalSeconds = 0;
        normalized = string.Empty;
        var parts = input.Trim().Split(':');
        if (parts.Length is < 1 or > 3) return false;

        var nums = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) || v < 0)
                return false;
            if (i > 0 && v >= 60) return false;
            nums[i] = v;
        }

        totalSeconds = parts.Length switch
        {
            1 => nums[0],
            2 => nums[0] * 60 + nums[1],
            _ => nums[0] * 3600 + nums[1] * 60 + nums[2]
        };

        int h = totalSeconds / 3600;
        int m = (totalSeconds % 3600) / 60;
        int sec = totalSeconds % 60;
        normalized = h > 0 ? $"{h:D2}:{m:D2}:{sec:D2}" : $"{m:D2}:{sec:D2}";
        return true;
    }

    private static void AppendJsRuntimeArgs(IList<string> args, string jsRuntimeName, string jsRuntimePath)
    {
        if (!string.IsNullOrWhiteSpace(jsRuntimeName) && !string.IsNullOrWhiteSpace(jsRuntimePath))
        {
            args.Add("--js-runtimes");
            args.Add($"{jsRuntimeName.Trim()}:{jsRuntimePath.Trim()}");
            args.Add("--remote-components");
            args.Add("ejs:github");
        }
        else
        {
            args.Add("--extractor-args");
            args.Add("youtube:player_client=android_vr,android,web");
        }
    }

    public static List<string> BuildYtDlpArguments(MediaDownloadRequest req, string ffmpegPath, string jsRuntimeName = "", string jsRuntimePath = "")
    {
        var args = new List<string>
        {
            "--no-playlist", "--newline", "--progress", "--no-color", "--windows-filenames"
        };

        bool hasFfmpeg = !string.IsNullOrWhiteSpace(ffmpegPath);
        if (hasFfmpeg)
        {
            args.Add("--ffmpeg-location");
            args.Add(Path.GetDirectoryName(ffmpegPath) ?? string.Empty);
        }

        AppendJsRuntimeArgs(args, jsRuntimeName, jsRuntimePath);

        int capped = Math.Clamp(req.MaxHeight > 0 ? req.MaxHeight : 1080, 144, 1080);

        if (IsAudioOnlyFormat(req.Format))
        {
            var audioFmt = req.Format switch
            {
                MediaDownloadFormat.M4aAudio => "m4a",
                MediaDownloadFormat.WavAudio => "wav",
                _ => "mp3"
            };
            args.Add("-x");
            args.Add("--audio-format");
            args.Add(audioFmt);
            args.Add("--audio-quality");
            args.Add("0");
        }
        else if (req.Format == MediaDownloadFormat.WebmVideo)
        {
            args.Add("-f");
            if (hasFfmpeg)
            {
                args.Add($"bestvideo[height<={capped}]+bestaudio/best[height<={capped}]/bestvideo+bestaudio/best");
                args.Add("--merge-output-format");
                args.Add("webm");
            }
            else
            {
                args.Add($"best[height<={capped}][ext=webm]/best[height<={capped}]/best");
            }
        }
        else
        {
            args.Add("-f");
            if (hasFfmpeg)
            {
                args.Add($"bestvideo[height<={capped}][ext=mp4]+bestaudio[ext=m4a]/bestvideo[height<={capped}]+bestaudio/best[height<={capped}][ext=mp4]/best[height<={capped}]/bestvideo+bestaudio/best");
                args.Add("--merge-output-format");
                args.Add("mp4");
            }
            else
            {
                args.Add($"best[height<={capped}][ext=mp4]/best[height<={capped}]/best");
            }
        }

        if ((!string.IsNullOrWhiteSpace(req.ClipStartTime) || !string.IsNullOrWhiteSpace(req.ClipEndTime))
            && TryBuildDownloadSection(req.ClipStartTime, req.ClipEndTime, out var secArg, out _))
        {
            args.Add("--download-sections");
            args.Add(secArg);
            args.Add("--force-keyframes-at-cuts");
        }

        var outDir = string.IsNullOrWhiteSpace(req.OutputDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            : req.OutputDir.Trim();
        args.Add("-o");
        args.Add(Path.Combine(outDir, "%(title).110s.%(ext)s"));
        args.Add("--");
        args.Add(req.Url.Trim());
        return args;
    }

    public static bool ParseProgressLine(string line, out MediaDownloadProgress progress)
    {
        progress = new MediaDownloadProgress();
        var trimmed = (line ?? string.Empty).Trim();
        if (trimmed.Length == 0) return false;

        var pctMatch = PercentProgressRegex().Match(trimmed);
        if (pctMatch.Success)
        {
            progress.HasPercent = true;
            progress.Percent = Math.Clamp(double.Parse(pctMatch.Groups[1].Value, CultureInfo.InvariantCulture), 0, 100);
            progress.Speed = pctMatch.Groups[2].Value;
            progress.Eta = pctMatch.Groups[3].Value;
            progress.StageText = !string.IsNullOrEmpty(progress.Speed) && !string.IsNullOrEmpty(progress.Eta)
                ? $"İndiriliyor: %{progress.Percent:F1}  •  {progress.Speed}  •  Kalan: {progress.Eta}"
                : $"İndiriliyor: %{progress.Percent:F1}";
            return true;
        }

        var destMatch = DestinationLineRegex().Match(trimmed);
        if (destMatch.Success)
        {
            progress.DestinationFile = destMatch.Groups[1].Value.Trim();
            progress.StageText = "Hedef dosya: " + Path.GetFileName(progress.DestinationFile);
            return true;
        }

        var mergeMatch = MergerLineRegex().Match(trimmed);
        if (mergeMatch.Success)
        {
            progress.DestinationFile = mergeMatch.Groups[1].Value.Trim();
            progress.HasPercent = true;
            progress.Percent = 98.0;
            progress.StageText = "Video ve ses birleştiriliyor (1080p MP4)...";
            return true;
        }

        var alreadyMatch = AlreadyDownloadedRegex().Match(trimmed);
        if (alreadyMatch.Success)
        {
            progress.DestinationFile = alreadyMatch.Groups[1].Value.Trim();
            progress.HasPercent = true;
            progress.Percent = 100.0;
            progress.StageText = "Dosya zaten indirilmiş.";
            return true;
        }

        return false;
    }

    public static async Task<(bool Ok, string Title, string Duration, string Uploader, string Error)> FetchInfoAsync(string url)
    {
        var ytDlp = LocateYtDlp();
        if (string.IsNullOrEmpty(ytDlp))
            return (false, "", "", "", "yt-dlp motoru bulunamadı. 'Motoru Kur / Güncelle' butonuna tıklayın.");

        if (!IsValidMediaUrl(url))
            return (false, "", "", "", "Geçerli bir http:// veya https:// video bağlantısı girin.");

        var psi = new ProcessStartInfo(ytDlp)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("--no-playlist");
        psi.ArgumentList.Add("--no-warnings");
        var jsPath = LocateJsRuntime(out var jsName);
        AppendJsRuntimeArgs(psi.ArgumentList, jsName, jsPath);

        psi.ArgumentList.Add("--print");
        psi.ArgumentList.Add("%(title)s\t%(duration_string)s\t%(uploader)s");
        psi.ArgumentList.Add("--");
        psi.ArgumentList.Add(url.Trim());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        Process? p = null;
        try
        {
            p = Process.Start(psi);
            if (p is null) return (false, "", "", "", "yt-dlp başlatılamadı.");
            var stdoutTask = p.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = p.StandardError.ReadToEndAsync(cts.Token);
            await Task.WhenAll(stdoutTask, stderrTask, p.WaitForExitAsync(cts.Token)).ConfigureAwait(false);
            var stdout = stdoutTask.Result.Trim();
            var stderr = stderrTask.Result.Trim();
            if (p.ExitCode != 0 || string.IsNullOrEmpty(stdout))
                return (false, "", "", "", string.IsNullOrEmpty(stderr) ? "Video bilgisi alınamadı." : stderr.Split('\n')[0]);

            var parts = stdout.Split('\n')[0].Split('\t');
            return (true, parts.ElementAtOrDefault(0) ?? "", parts.ElementAtOrDefault(1) ?? "", parts.ElementAtOrDefault(2) ?? "", "");
        }
        catch (OperationCanceledException)
        {
            try { if (p is not null && !p.HasExited) p.Kill(true); } catch { }
            return (false, "", "", "", "Video bilgisi alma isteği zaman aşımına uğradı (30 sn).");
        }
        catch (Exception ex)
        {
            return (false, "", "", "", ex.Message);
        }
        finally
        {
            try { p?.Dispose(); } catch { }
        }
    }

    public void StartDownload(MediaDownloadRequest req)
    {
        if (!TryBeginOperation())
        {
            DownloadFinished?.Invoke(false, "", "Devam eden bir işlem zaten var.");
            return;
        }

        try
        {
            if (!IsValidMediaUrl(req.Url))
            {
                EndOperation(null);
                DownloadFinished?.Invoke(false, "", "Geçerli bir http:// veya https:// video bağlantısı girin.");
                return;
            }
            var ytDlp = LocateYtDlp();
            if (string.IsNullOrEmpty(ytDlp))
            {
                EndOperation(null);
                DownloadFinished?.Invoke(false, "", "yt-dlp motoru bulunamadı. 'Motoru Kur / Güncelle' butonuna tıklayın.");
                return;
            }
            var ffmpeg = LocateFfmpeg();
            bool hasClip = !string.IsNullOrWhiteSpace(req.ClipStartTime) || !string.IsNullOrWhiteSpace(req.ClipEndTime);
            if (hasClip && !TryBuildDownloadSection(req.ClipStartTime, req.ClipEndTime, out _, out var clipErr))
            {
                EndOperation(null);
                DownloadFinished?.Invoke(false, "", clipErr);
                return;
            }
            if ((IsAudioOnlyFormat(req.Format) || hasClip) && string.IsNullOrEmpty(ffmpeg))
            {
                EndOperation(null);
                DownloadFinished?.Invoke(false, "", hasClip
                    ? "Belirli zaman aralığını keserek indirmek için FFmpeg gereklidir. Üstteki 'FFmpeg Kur' butonuna tıklayın."
                    : "MP3 / M4A / WAV dönüşümü için FFmpeg gereklidir. Üstteki 'FFmpeg Kur' butonuna tıklayın.");
                return;
            }

            var outDir = string.IsNullOrWhiteSpace(req.OutputDir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                : req.OutputDir.Trim();
            try
            {
                Directory.CreateDirectory(outDir);
            }
            catch (Exception ex)
            {
                EndOperation(null);
                DownloadFinished?.Invoke(false, "", "Kayıt klasörü oluşturulamadı: " + ex.Message);
                return;
            }

            _canceled = false;
            lock (_procLock)
            {
                _lastDest = string.Empty;
                _lastError = string.Empty;
            }

            var jsPath = LocateJsRuntime(out var jsName);
            var args = BuildYtDlpArguments(req, ffmpeg, jsName, jsPath);
            LogLine?.Invoke("> yt-dlp " + string.Join(' ', args));
            DownloadProgress?.Invoke(0, "Bağlantı çözümleniyor...");

            var psi = new ProcessStartInfo(ytDlp)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);

            _ = Task.Run(async () =>
            {
                Process? proc = null;
                try
                {
                    proc = Process.Start(psi);
                    if (proc is null)
                    {
                        DownloadFinished?.Invoke(false, "", "yt-dlp başlatılamadı.");
                        return;
                    }
                    lock (_procLock)
                    {
                        if (_disposed || _canceled)
                        {
                            try { proc.Kill(true); } catch { }
                            DownloadFinished?.Invoke(false, "", "İndirme kullanıcı tarafından iptal edildi.");
                            return;
                        }
                        _activeProc = proc;
                    }

                    void HandleLine(string? line)
                    {
                        if (string.IsNullOrWhiteSpace(line)) return;
                        var trimmed = line.Trim();
                        if (trimmed.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
                        {
                            lock (_procLock) { _lastError = trimmed; }
                        }
                        LogLine?.Invoke(trimmed);
                        if (ParseProgressLine(trimmed, out var p))
                        {
                            if (!string.IsNullOrEmpty(p.DestinationFile))
                            {
                                lock (_procLock) { _lastDest = p.DestinationFile; }
                            }
                            if (p.HasPercent) DownloadProgress?.Invoke((int)Math.Round(p.Percent), p.StageText);
                            else if (!string.IsNullOrEmpty(p.StageText)) DownloadProgress?.Invoke(-1, p.StageText);
                        }
                    }

                    proc.OutputDataReceived += (_, e) => HandleLine(e.Data);
                    proc.ErrorDataReceived += (_, e) => HandleLine(e.Data);
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    await proc.WaitForExitAsync().ConfigureAwait(false);
                    proc.WaitForExit();

                    int code = proc.ExitCode;
                    string lastDest, lastErr;
                    lock (_procLock)
                    {
                        lastDest = _lastDest;
                        lastErr = _lastError;
                    }

                    if (_canceled)
                        DownloadFinished?.Invoke(false, "", "İndirme kullanıcı tarafından iptal edildi.");
                    else if (code == 0)
                    {
                        DownloadProgress?.Invoke(100, "İndirme tamamlandı!");
                        DownloadFinished?.Invoke(true, lastDest, "İndirme başarıyla tamamlandı.");
                    }
                    else
                    {
                        var msg = $"İndirme başarısız oldu (kod {code}).";
                        if (!string.IsNullOrEmpty(lastErr)) msg += "\n\nDetay: " + lastErr;
                        DownloadFinished?.Invoke(false, "", msg);
                    }
                }
                catch (Exception ex)
                {
                    DownloadFinished?.Invoke(false, "", "İndirme hatası: " + ex.Message);
                }
                finally
                {
                    EndOperation(proc);
                    try { proc?.Dispose(); } catch { }
                }
            });
        }
        catch
        {
            EndOperation(null);
            throw;
        }
    }

    private static ProcessStartInfo CreatePowerShellEncodedCommand(string script)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        var psi = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-EncodedCommand");
        psi.ArgumentList.Add(encoded);
        return psi;
    }

    public void InstallOrUpdateYtDlpAndDeno()
    {
        if (!TryBeginOperation()) return;
        try
        {
            var dir = ToolsDirectory();
            LogLine?.Invoke("yt-dlp ve Deno JS motoru indiriliyor...");

            ProcessStartInfo psi;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var ytTarget = Path.Combine(dir, "yt-dlp.exe").Replace("'", "''");
                var denoTarget = Path.Combine(dir, "deno.exe").Replace("'", "''");
                var script =
                    "$ErrorActionPreference='Stop'; " +
                    $"curl.exe -fSL -o '{ytTarget}' 'https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe'; " +
                    $"if (-not (Test-Path '{denoTarget}')) {{ " +
                    "  $dz = Join-Path $env:TEMP ('okultoren_deno_' + [guid]::NewGuid().ToString('N') + '.zip'); " +
                    "  $de = Join-Path $env:TEMP ('okultoren_deno_' + [guid]::NewGuid().ToString('N')); " +
                    "  try { " +
                    "    curl.exe -fSL -o $dz 'https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip'; " +
                    "    Expand-Archive -Path $dz -DestinationPath $de -Force; " +
                    $"    $dn = Get-ChildItem -Path $de -Filter 'deno.exe' -Recurse | Select-Object -First 1; if ($dn) {{ Copy-Item $dn.FullName '{denoTarget}' -Force }}; " +
                    "  } finally { Remove-Item $dz -Force -ErrorAction SilentlyContinue; Remove-Item $de -Recurse -Force -ErrorAction SilentlyContinue; } " +
                    "}";
                psi = CreatePowerShellEncodedCommand(script);
            }
            else
            {
                string denoAsset = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                    ? "deno-aarch64-unknown-linux-gnu.zip"
                    : "deno-x86_64-unknown-linux-gnu.zip";
                var script =
                    "set -e; " +
                    "DIR=\"$1\"; YT=\"$DIR/yt-dlp\"; DENO=\"$DIR/deno\"; " +
                    "curl -fSL -o \"$YT\" \"https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp\"; chmod +x \"$YT\"; " +
                    "if [ ! -f \"$DENO\" ] && ! command -v deno >/dev/null 2>&1 && ! command -v node >/dev/null 2>&1 && command -v unzip >/dev/null 2>&1; then " +
                    "  TMPZIP=$(mktemp); trap 'rm -f \"$TMPZIP\"' EXIT; " +
                    $"  curl -fSL -o \"$TMPZIP\" \"https://github.com/denoland/deno/releases/latest/download/{denoAsset}\" && " +
                    "  unzip -o \"$TMPZIP\" deno -d \"$DIR\" && chmod +x \"$DENO\"; fi;";
                psi = new ProcessStartInfo("/bin/sh")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add(script);
                psi.ArgumentList.Add("--");
                psi.ArgumentList.Add(dir);
            }

            RunInstaller(psi, "yt-dlp & JS Motoru", () => !string.IsNullOrEmpty(LocateYtDlp()),
                "yt-dlp ve JS motoru başarıyla kuruldu ve güncellendi.",
                "Motor indirilemedi. İnternet bağlantınızı kontrol edin.");
        }
        catch
        {
            EndOperation(null);
            throw;
        }
    }

    public void InstallFfmpeg()
    {
        if (!TryBeginOperation()) return;
        try
        {
            var dir = ToolsDirectory();
            LogLine?.Invoke("FFmpeg kurulumu başlatılıyor...");

            ProcessStartInfo psi;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var ffTarget = Path.Combine(dir, "ffmpeg.exe").Replace("'", "''");
                var script =
                    "$ErrorActionPreference='Stop'; " +
                    "$zip = Join-Path $env:TEMP ('okultoren_ffmpeg_' + [guid]::NewGuid().ToString('N') + '.zip'); " +
                    "$ext = Join-Path $env:TEMP ('okultoren_ffmpeg_' + [guid]::NewGuid().ToString('N')); " +
                    "try { " +
                    "  curl.exe -fSL -o $zip 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip'; " +
                    "  Expand-Archive -Path $zip -DestinationPath $ext -Force; " +
                    $"  $ff = Get-ChildItem -Path $ext -Filter 'ffmpeg.exe' -Recurse | Select-Object -First 1; Copy-Item $ff.FullName '{ffTarget}' -Force; " +
                    "} finally { Remove-Item $zip -Force -ErrorAction SilentlyContinue; Remove-Item $ext -Recurse -Force -ErrorAction SilentlyContinue; }";
                psi = CreatePowerShellEncodedCommand(script);
            }
            else
            {
                if (!string.IsNullOrEmpty(LocateFfmpeg()))
                {
                    EndOperation(null);
                    ToolInstallFinished?.Invoke(true, "FFmpeg", "FFmpeg zaten kurulu ve kullanıma hazır.");
                    return;
                }
                psi = new ProcessStartInfo("/bin/sh")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add("command -v ffmpeg >/dev/null 2>&1 || (echo 'Linux/Pardus: sudo apt install ffmpeg'; exit 1)");
            }

            RunInstaller(psi, "FFmpeg", () => !string.IsNullOrEmpty(LocateFfmpeg()),
                "FFmpeg başarıyla kuruldu (1080p birleştirme ve MP3/WAV dönüşümü etkin).",
                "FFmpeg kurulamadı. Linux/Pardus'ta 'sudo apt install ffmpeg', Windows'ta internet bağlantısını kontrol edin.");
        }
        catch
        {
            EndOperation(null);
            throw;
        }
    }

    private void RunInstaller(ProcessStartInfo psi, string name, Func<bool> verify, string okMsg, string failMsg)
    {
        _ = Task.Run(async () =>
        {
            Process? proc = null;
            try
            {
                proc = Process.Start(psi);
                if (proc is null) { ToolInstallFinished?.Invoke(false, name, failMsg); return; }
                lock (_procLock) { _activeProc = proc; }
                proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) LogLine?.Invoke(e.Data); };
                proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) LogLine?.Invoke(e.Data); };
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                await proc.WaitForExitAsync().ConfigureAwait(false);
                proc.WaitForExit();
                int code = proc.ExitCode;
                bool ok = code == 0 && verify();
                ToolInstallFinished?.Invoke(ok, name, ok ? okMsg : failMsg);
            }
            catch (Exception ex)
            {
                ToolInstallFinished?.Invoke(false, name, failMsg + " (" + ex.Message + ")");
            }
            finally
            {
                EndOperation(proc);
                try { proc?.Dispose(); } catch { }
            }
        });
    }

    public void CancelCurrent()
    {
        _canceled = true;
        Process? proc;
        lock (_procLock) { proc = _activeProc; }
        try { if (proc is not null && !proc.HasExited) proc.Kill(true); } catch { }
    }

    public void Dispose()
    {
        lock (_procLock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        CancelCurrent();
        GC.SuppressFinalize(this);
    }
}
