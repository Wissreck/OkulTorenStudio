using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using LibVLCSharp.Shared;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.Core.Audio;

public class AudioEngine : IDisposable
{
    private readonly object _sync = new();

    // Native LibVLC dual-channel mixer
    private MediaPlayer? _mainPlayer;
    private Media? _mainMedia;
    private CancellationTokenSource? _mainLimitCts;
    private CancellationTokenSource? _mainFadeCts;

    private MediaPlayer? _bgPlayer;
    private Media? _bgMedia;
    private CancellationTokenSource? _bgFadeCts;
    private string _bgResolvedPath = string.Empty;
    private bool _bgLoop;
    private bool _bgShouldRun;

    // Fallback process player (when LibVLC native library is absent)
    private Process? _activeProcess;
    private CancellationTokenSource? _procCts;

    // Moment of Silence & Anthem chain
    private System.Timers.Timer? _silenceTimer;
    private string _pendingAnthemPath = string.Empty;

    private int _mainVolumePercent = 90;
    private int _bgVolumePercent = 40;
    private bool _ducking;
    private bool _disposed;

    public int VolumePercent
    {
        get => _mainVolumePercent;
        set => SetMainVolume(value);
    }

    private static readonly string[] LinuxFallbackPlayers = { "ffplay", "mpv", "paplay", "aplay" };
    private static readonly Lazy<(string Name, string Path)> CachedLinuxPlayer = new(FindLinuxPlayerCore);

    internal Action<string, string?, int?, int?>? PlayFileOverride { get; set; }
    internal bool AutoStartSilenceTimer { get; set; } = true;

    public int MaxDurationSeconds { get; set; } = 0;

    public static bool IsNativeMixerAvailable => LibVlcHost.EnsureInitialized();
    public bool IsPlaying { get; private set; }
    public bool IsMainPaused { get; private set; }
    public long MainPositionMs { get; private set; }
    public long MainDurationMs { get; private set; }
    public string ActiveMainTitle { get; private set; } = string.Empty;

    public bool IsBackgroundPlaying { get; private set; }
    public bool IsBackgroundPaused { get; private set; }
    public int BackgroundVolumePercent => _bgVolumePercent;
    public bool IsDuckingActive => _ducking;
    public string ActiveBackgroundTitle { get; private set; } = string.Empty;

    public bool IsSilenceActive { get; private set; }
    public int SilenceRemainingSeconds { get; private set; }
    public int SilenceTotalSeconds { get; private set; }

    public event Action<string, bool>? StatusChanged;
    public event Action<long, long>? MainPositionChanged;
    public event Action? MixerStateChanged;
    public event Action<int>? SilenceStarted;
    public event Action<int, int>? SilenceTick;
    public event Action<bool>? SilenceFinished;

    private bool TryEnsureNativePlayers()
    {
        if (_disposed) return false;
        if (!LibVlcHost.EnsureInitialized() || LibVlcHost.Instance is null) return false;

        lock (_sync)
        {
            if (_disposed || LibVlcHost.Instance is null) return false;

            if (_mainPlayer is null)
            {
                var mp = new MediaPlayer(LibVlcHost.Instance);
                mp.TimeChanged += (_, e) =>
                {
                    if (_disposed) return;
                    long len = 0;
                    try { len = mp.Length; } catch { return; }
                    MainPositionMs = e.Time;
                    MainDurationMs = len;
                    MainPositionChanged?.Invoke(e.Time, len);
                };
                mp.EndReached += (_, _) => _ = Task.Run(() => HandleNativeMainEnded(isError: false));
                mp.EncounteredError += (_, _) => _ = Task.Run(() => HandleNativeMainEnded(isError: true));
                _mainPlayer = mp;
            }

            if (_bgPlayer is null)
            {
                var bp = new MediaPlayer(LibVlcHost.Instance);
                bp.EndReached += (_, _) => _ = Task.Run(HandleNativeBgEnded);
                bp.EncounteredError += (_, _) => _ = Task.Run(() =>
                {
                    lock (_sync)
                    {
                        _bgShouldRun = false;
                        IsBackgroundPlaying = false;
                        IsBackgroundPaused = false;
                    }
                    MixerStateChanged?.Invoke();
                });
                _bgPlayer = bp;
            }
            return true;
        }
    }

    public void SetMainVolume(int percent)
    {
        int clamped = Math.Clamp(percent, 0, 100);
        lock (_sync)
        {
            _mainVolumePercent = clamped;
            if (_mainPlayer is not null)
            {
                _mainPlayer.Volume = clamped;
            }
        }
        MixerStateChanged?.Invoke();
    }

    public void SetBackgroundVolume(int percent)
    {
        lock (_sync)
        {
            _bgVolumePercent = Math.Clamp(percent, 0, 100);
            ApplyEffectiveBgVolumeLocked();
        }
        MixerStateChanged?.Invoke();
    }

    public void SetDuckingActive(bool duck)
    {
        lock (_sync)
        {
            _ducking = duck;
            ApplyEffectiveBgVolumeLocked();
        }
        MixerStateChanged?.Invoke();
    }

    private int GetEffectiveBgVolumeLocked() =>
        _ducking ? Math.Clamp((int)Math.Round(_bgVolumePercent * 0.25), 0, 100) : _bgVolumePercent;

    private void ApplyEffectiveBgVolumeLocked()
    {
        if (_bgPlayer is not null)
            _bgPlayer.Volume = GetEffectiveBgVolumeLocked();
    }

    public void PlayFile(string filePath, string? displayLabel = null) =>
        PlayFile(filePath, displayLabel, null, null);

    public void PlayFile(string filePath, string? displayLabel, int? volumeOverride, int? maxDurationSecondsOverride)
    {
        if (_disposed) return;

        if (PlayFileOverride is { } overridePlay)
        {
            overridePlay(filePath, displayLabel, volumeOverride, maxDurationSecondsOverride);
            return;
        }

        var resolvedPath = AppStoragePaths.ResolveStoredPath(filePath);
        if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
        {
            StopMainCore(emitStoppedStatus: false);
            StatusChanged?.Invoke("Ses dosyası bulunamadı.", false);
            MixerStateChanged?.Invoke();
            return;
        }

        int vol = Math.Clamp(volumeOverride ?? _mainVolumePercent, 0, 100);
        int maxSec = Math.Max(0, maxDurationSecondsOverride ?? MaxDurationSeconds);
        var label = string.IsNullOrWhiteSpace(displayLabel) ? Path.GetFileName(resolvedPath) : displayLabel;

        if (TryEnsureNativePlayers() && LibVlcHost.Instance is not null)
        {
            PlayMainWithLibVlc(resolvedPath, label, vol, maxSec);
            return;
        }

        PlayMainWithFallbackProcess(resolvedPath, label, vol, maxSec);
    }

    private void PlayMainWithLibVlc(string resolvedPath, string label, int vol, int maxSec)
    {
        try
        {
            CancellationTokenSource limitCts;
            CancellationToken limitToken;
            lock (_sync)
            {
                if (_disposed || _mainPlayer is null || LibVlcHost.Instance is null) return;

                CancelTokenLocked(ref _mainFadeCts);
                CancelTokenLocked(ref _mainLimitCts);
                StopFallbackProcessLocked();

                try { _mainPlayer.Stop(); } catch { }
                try { _mainMedia?.Dispose(); } catch { }

                _mainMedia = new Media(LibVlcHost.Instance, new Uri(Path.GetFullPath(resolvedPath)));
                _mainPlayer.Media = _mainMedia;
                _mainPlayer.Volume = vol;

                limitCts = new CancellationTokenSource();
                _mainLimitCts = limitCts;
                limitToken = limitCts.Token;

                IsPlaying = true;
                IsMainPaused = false;
                MainPositionMs = 0;
                MainDurationMs = 0;
                ActiveMainTitle = label;

                _mainPlayer.Play();

                if (IsBackgroundPlaying)
                {
                    _ducking = true;
                    ApplyEffectiveBgVolumeLocked();
                }
            }

            if (maxSec > 0)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(maxSec), limitToken);
                        bool shouldStop;
                        lock (_sync)
                        {
                            shouldStop = ReferenceEquals(_mainLimitCts, limitCts) && !limitToken.IsCancellationRequested;
                        }
                        if (shouldStop)
                        {
                            StopMain();
                        }
                    }
                    catch (OperationCanceledException) { }
                });
            }

            StatusChanged?.Invoke($"Çalıyor: {label}", true);
            MixerStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            StopMainCore(emitStoppedStatus: false);
            StatusChanged?.Invoke("Ses çalma hatası: " + ex.Message, false);
            MixerStateChanged?.Invoke();
        }
    }

    private void HandleNativeMainEnded(bool isError)
    {
        bool wasPlaying;
        lock (_sync)
        {
            CancelTokenLocked(ref _mainLimitCts);
            CancelTokenLocked(ref _mainFadeCts);
            wasPlaying = IsPlaying;
            IsPlaying = false;
            IsMainPaused = false;
            MainPositionMs = 0;
            ActiveMainTitle = string.Empty;

            if (_ducking)
            {
                _ducking = false;
                ApplyEffectiveBgVolumeLocked();
            }
        }

        if (wasPlaying)
        {
            StatusChanged?.Invoke(isError ? "Ses oynatma hatası." : "Hazır", false);
            MixerStateChanged?.Invoke();
        }
    }

    public void PauseOrResumeMain()
    {
        bool isPaused;
        string title;
        lock (_sync)
        {
            if (_mainPlayer is null || !IsPlaying) return;
            isPaused = !IsMainPaused;
            _mainPlayer.SetPause(isPaused);
            IsMainPaused = isPaused;
            title = ActiveMainTitle;
        }
        StatusChanged?.Invoke(isPaused ? $"Duraklatıldı: {title}" : $"Çalıyor: {title}", !isPaused);
        MixerStateChanged?.Invoke();
    }

    public void StopMain() => StopMainCore(emitStoppedStatus: true);

    public Task FadeOutMainAsync(int durationMs = 1500) => FadeOutChannelAsync(isMain: true, durationMs);

    public void PlayBackgroundMusic(string filePath, string? displayLabel = null, bool loop = true)
    {
        if (_disposed) return;
        var resolvedPath = AppStoragePaths.ResolveStoredPath(filePath);
        if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
        {
            StatusChanged?.Invoke("Fon müziği dosyası bulunamadı.", false);
            return;
        }

        if (!TryEnsureNativePlayers() || LibVlcHost.Instance is null)
        {
            StatusChanged?.Invoke("Fon müziği kanalı için LibVLC kurulu olmalıdır.", false);
            return;
        }

        var label = string.IsNullOrWhiteSpace(displayLabel) ? Path.GetFileName(resolvedPath) : displayLabel;
        try
        {
            lock (_sync)
            {
                CancelTokenLocked(ref _bgFadeCts);
                if (_disposed || _bgPlayer is null || LibVlcHost.Instance is null) return;

                try { _bgPlayer.Stop(); } catch { }
                try { _bgMedia?.Dispose(); } catch { }

                _bgResolvedPath = Path.GetFullPath(resolvedPath);
                _bgLoop = loop;
                _bgShouldRun = true;
                ActiveBackgroundTitle = label;

                _bgMedia = new Media(LibVlcHost.Instance, new Uri(_bgResolvedPath));
                _bgPlayer.Media = _bgMedia;
                _ducking = IsPlaying;
                ApplyEffectiveBgVolumeLocked();
                _bgPlayer.Play();

                IsBackgroundPlaying = true;
                IsBackgroundPaused = false;
            }
            MixerStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("Fon müziği hatası: " + ex.Message, false);
        }
    }

    private void HandleNativeBgEnded()
    {
        lock (_sync)
        {
            if (!_bgShouldRun || !_bgLoop || _disposed || _bgPlayer is null || LibVlcHost.Instance is null)
            {
                IsBackgroundPlaying = false;
                IsBackgroundPaused = false;
                ActiveBackgroundTitle = string.Empty;
                _bgShouldRun = false;
                goto Notify;
            }

            if (File.Exists(_bgResolvedPath))
            {
                try
                {
                    _bgMedia?.Dispose();
                    _bgMedia = new Media(LibVlcHost.Instance, new Uri(_bgResolvedPath));
                    _bgPlayer.Media = _bgMedia;
                    ApplyEffectiveBgVolumeLocked();
                    _bgPlayer.Play();
                    return;
                }
                catch
                {
                    _bgShouldRun = false;
                    IsBackgroundPlaying = false;
                }
            }
            else
            {
                _bgShouldRun = false;
                IsBackgroundPlaying = false;
            }
        }

    Notify:
        MixerStateChanged?.Invoke();
    }

    public void PauseOrResumeBackground()
    {
        lock (_sync)
        {
            if (_bgPlayer is null || !IsBackgroundPlaying) return;
            bool paused = !IsBackgroundPaused;
            _bgPlayer.SetPause(paused);
            IsBackgroundPaused = paused;
        }
        MixerStateChanged?.Invoke();
    }

    public void StopBackgroundMusic()
    {
        lock (_sync)
        {
            CancelTokenLocked(ref _bgFadeCts);
            _bgShouldRun = false;
            _bgLoop = false;
            _ducking = false;
            IsBackgroundPlaying = false;
            IsBackgroundPaused = false;
            ActiveBackgroundTitle = string.Empty;
            if (_bgPlayer is not null)
            {
                try { _bgPlayer.Stop(); } catch { }
            }
            try { _bgMedia?.Dispose(); } catch { }
            _bgMedia = null;
        }
        MixerStateChanged?.Invoke();
    }

    public Task FadeOutBackgroundAsync(int durationMs = 1800) => FadeOutChannelAsync(isMain: false, durationMs);

    private async Task FadeOutChannelAsync(bool isMain, int durationMs)
    {
        CancellationTokenSource fadeCts;
        CancellationToken token;
        int startVol;

        lock (_sync)
        {
            if (_disposed) return;
            if (isMain)
            {
                if (!IsPlaying) return;
                CancelTokenLocked(ref _mainFadeCts);
                fadeCts = new CancellationTokenSource();
                _mainFadeCts = fadeCts;
                int rawVol = _mainPlayer?.Volume ?? _mainVolumePercent;
                startVol = rawVol >= 0 ? rawVol : _mainVolumePercent;
            }
            else
            {
                if (!IsBackgroundPlaying || _bgPlayer is null) return;
                CancelTokenLocked(ref _bgFadeCts);
                fadeCts = new CancellationTokenSource();
                _bgFadeCts = fadeCts;
                int rawVol = _bgPlayer.Volume;
                startVol = rawVol >= 0 ? rawVol : _bgVolumePercent;
            }
            token = fadeCts.Token;
        }

        bool canNativeFade = isMain ? (_mainPlayer is not null && IsNativeMixerAvailable) : IsNativeMixerAvailable;
        if (canNativeFade)
        {
            const int steps = 12;
            int stepDelay = Math.Max(20, durationMs / steps);
            for (int i = 1; i <= steps; i++)
            {
                if (token.IsCancellationRequested || _disposed) return;
                int v = Math.Clamp((int)Math.Round(startVol * (1.0 - (double)i / steps)), 0, 100);
                lock (_sync)
                {
                    if (_disposed) return;
                    if (isMain)
                    {
                        if (_mainPlayer is not null && IsPlaying) _mainPlayer.Volume = v;
                    }
                    else
                    {
                        if (_bgPlayer is not null && IsBackgroundPlaying) _bgPlayer.Volume = v;
                    }
                }
                try { await Task.Delay(stepDelay, token); }
                catch (OperationCanceledException) { return; }
            }
        }

        if (!token.IsCancellationRequested && !_disposed)
        {
            if (isMain)
            {
                StopMainCore(emitStoppedStatus: true);
                lock (_sync)
                {
                    if (_mainPlayer is not null) _mainPlayer.Volume = _mainVolumePercent;
                }
            }
            else
            {
                StopBackgroundMusic();
            }
        }
    }

    public void StopAll()
    {
        CancelMomentOfSilence();
        StopMainCore(emitStoppedStatus: true);
        StopBackgroundMusic();
    }

    private void StopMainCore(bool emitStoppedStatus)
    {
        bool hadActive;
        lock (_sync)
        {
            CancelTokenLocked(ref _mainFadeCts);
            CancelTokenLocked(ref _mainLimitCts);

            hadActive = IsPlaying || _activeProcess is not null;
            IsPlaying = false;
            IsMainPaused = false;
            MainPositionMs = 0;
            MainDurationMs = 0;
            ActiveMainTitle = string.Empty;

            if (_mainPlayer is not null)
            {
                try { _mainPlayer.Stop(); } catch { }
            }
            try { _mainMedia?.Dispose(); } catch { }
            _mainMedia = null;

            StopFallbackProcessLocked();

            if (_ducking)
            {
                _ducking = false;
                ApplyEffectiveBgVolumeLocked();
            }
        }

        if (emitStoppedStatus && hadActive)
        {
            StatusChanged?.Invoke("Ses durduruldu.", false);
        }
        MixerStateChanged?.Invoke();
    }

    // --- Moment of Silence (Saygı Duruşu) & Follow-up Anthem Chain ---

    public void StartMomentOfSilence(int durationSec, string? silenceOrSirenAudioPath, string? followUpAnthemPath)
    {
        if (_disposed) return;
        int clamped = Math.Clamp(durationSec, 5, 600);
        StopBackgroundMusic();

        lock (_sync)
        {
            if (_disposed) return;
            _silenceTimer?.Stop();
            if (AutoStartSilenceTimer && _silenceTimer is null)
            {
                _silenceTimer = new System.Timers.Timer(1000) { AutoReset = true };
                _silenceTimer.Elapsed += (_, _) => AdvanceSilenceOneSecond();
            }

            IsSilenceActive = true;
            SilenceTotalSeconds = clamped;
            SilenceRemainingSeconds = clamped;
            _pendingAnthemPath = (followUpAnthemPath ?? string.Empty).Trim();
        }

        if (!string.IsNullOrWhiteSpace(silenceOrSirenAudioPath))
        {
            var resolved = AppStoragePaths.ResolveStoredPath(silenceOrSirenAudioPath);
            if (!string.IsNullOrWhiteSpace(resolved) && (File.Exists(resolved) || PlayFileOverride is not null))
            {
                PlayFile(resolved, "Saygı Duruşu", _mainVolumePercent, clamped);
            }
        }

        SilenceStarted?.Invoke(clamped);
        SilenceTick?.Invoke(clamped, clamped);
        MixerStateChanged?.Invoke();

        lock (_sync)
        {
            if (!_disposed && AutoStartSilenceTimer && IsSilenceActive) _silenceTimer?.Start();
        }
    }

    public bool AdvanceSilenceOneSecond()
    {
        int rem;
        int tot;
        string anthemPath;
        bool finishedNow = false;

        lock (_sync)
        {
            if (_disposed || !IsSilenceActive) return false;

            SilenceRemainingSeconds = Math.Max(0, SilenceRemainingSeconds - 1);
            rem = SilenceRemainingSeconds;
            tot = SilenceTotalSeconds;
            anthemPath = _pendingAnthemPath;

            if (rem == 0)
            {
                IsSilenceActive = false;
                _pendingAnthemPath = string.Empty;
                _silenceTimer?.Stop();
                finishedNow = true;
            }
        }

        SilenceTick?.Invoke(rem, tot);

        if (!finishedNow) return true;

        var resolvedAnthem = AppStoragePaths.ResolveStoredPath(anthemPath);
        bool hasAnthem = !string.IsNullOrWhiteSpace(resolvedAnthem) && (File.Exists(resolvedAnthem) || PlayFileOverride is not null);
        SilenceFinished?.Invoke(hasAnthem);

        if (hasAnthem)
        {
            PlayFile(resolvedAnthem, "İstiklal Marşı", _mainVolumePercent, 0);
        }
        MixerStateChanged?.Invoke();
        return false;
    }

    public void CancelMomentOfSilence()
    {
        bool wasActive;
        lock (_sync)
        {
            wasActive = IsSilenceActive;
            IsSilenceActive = false;
            SilenceRemainingSeconds = 0;
            _pendingAnthemPath = string.Empty;
            _silenceTimer?.Stop();
        }

        if (wasActive)
        {
            StopMainCore(emitStoppedStatus: false);
            SilenceFinished?.Invoke(false);
            MixerStateChanged?.Invoke();
        }
    }

    // --- Fallback Process Playback (when LibVLC native library is unavailable) ---

    private void PlayMainWithFallbackProcess(string resolvedPath, string label, int vol, int maxSec)
    {
        try
        {
            ProcessStartInfo psi;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                var volStr = (vol / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
                var script =
                    "Add-Type -AssemblyName presentationCore\n" +
                    "$p = New-Object System.Windows.Media.MediaPlayer\n" +
                    $"$p.Volume = {volStr}\n" +
                    "$p.Open((New-Object System.Uri($env:OKULTOREN_AUDIO_PATH)))\n" +
                    "$p.Play()\n" +
                    "$i = 0\n" +
                    "Start-Sleep -Milliseconds 300\n" +
                    "while (-not $p.NaturalDuration.HasTimeSpan -and $i -lt 30) { Start-Sleep -Milliseconds 150; $i++ }\n" +
                    "$dur = if ($p.NaturalDuration.HasTimeSpan) { [Math]::Ceiling($p.NaturalDuration.TimeSpan.TotalSeconds) } else { 20 }\n" +
                    $"$maxSec = {maxSec}\n" +
                    "if ($maxSec -gt 0 -and $dur -gt $maxSec) { $dur = $maxSec }\n" +
                    "$elapsed = 0.0\n" +
                    "while ($elapsed -lt $dur) {\n" +
                    "  Start-Sleep -Milliseconds 250\n" +
                    "  $elapsed += 0.25\n" +
                    "  if ($p.NaturalDuration.HasTimeSpan -and $p.Position -ge $p.NaturalDuration.TimeSpan) { break }\n" +
                    "}\n" +
                    "$p.Stop()\n" +
                    "$p.Close()\n";

                var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                psi = new ProcessStartInfo("powershell.exe")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-NonInteractive");
                psi.ArgumentList.Add("-WindowStyle");
                psi.ArgumentList.Add("Hidden");
                psi.ArgumentList.Add("-EncodedCommand");
                psi.ArgumentList.Add(encoded);
                psi.Environment["OKULTOREN_AUDIO_PATH"] = resolvedPath;
            }
            else
            {
                var (playerName, playerPath) = CachedLinuxPlayer.Value;
                if (string.IsNullOrEmpty(playerPath))
                {
                    StopMainCore(emitStoppedStatus: false);
                    StatusChanged?.Invoke("Ses oynatıcı bulunamadı (libvlc, ffplay, mpv, paplay veya aplay gerekli).", false);
                    return;
                }

                var ext = Path.GetExtension(resolvedPath).ToLowerInvariant();
                if ((playerName == "aplay" && ext != ".wav") ||
                    (playerName == "paplay" && ext is ".mp3" or ".m4a" or ".aac" or ".wma"))
                {
                    StopMainCore(emitStoppedStatus: false);
                    StatusChanged?.Invoke("MP3/M4A çalmak için LibVLC veya FFmpeg (ffplay) kurulu olmalı; WAV zil sesleri doğrudan çalışır.", false);
                    return;
                }

                psi = new ProcessStartInfo(playerPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                if (playerName == "ffplay")
                {
                    psi.ArgumentList.Add("-nodisp");
                    psi.ArgumentList.Add("-autoexit");
                    psi.ArgumentList.Add("-loglevel");
                    psi.ArgumentList.Add("quiet");
                    psi.ArgumentList.Add("-volume");
                    psi.ArgumentList.Add(vol.ToString(CultureInfo.InvariantCulture));
                    if (maxSec > 0)
                    {
                        psi.ArgumentList.Add("-t");
                        psi.ArgumentList.Add(maxSec.ToString(CultureInfo.InvariantCulture));
                    }
                    psi.ArgumentList.Add("-i");
                    psi.ArgumentList.Add(resolvedPath);
                }
                else if (playerName == "mpv")
                {
                    psi.ArgumentList.Add("--no-video");
                    psi.ArgumentList.Add("--really-quiet");
                    psi.ArgumentList.Add($"--volume={vol}");
                    if (maxSec > 0) psi.ArgumentList.Add($"--length={maxSec}");
                    psi.ArgumentList.Add("--");
                    psi.ArgumentList.Add(resolvedPath);
                }
                else if (playerName == "paplay")
                {
                    int paVol = Math.Clamp((int)Math.Round(vol / 100.0 * 65536), 0, 65536);
                    psi.ArgumentList.Add($"--volume={paVol}");
                    psi.ArgumentList.Add("--");
                    psi.ArgumentList.Add(resolvedPath);
                }
                else
                {
                    psi.ArgumentList.Add("-q");
                    psi.ArgumentList.Add("--");
                    psi.ArgumentList.Add(resolvedPath);
                }
            }

            Process? started;
            CancellationTokenSource cts;
            CancellationToken procToken;
            lock (_sync)
            {
                if (_disposed) return;
                CancelTokenLocked(ref _mainLimitCts);
                StopFallbackProcessLocked();

                started = Process.Start(psi);
                if (started is null)
                {
                    StatusChanged?.Invoke("Ses oynatıcı başlatılamadı.", false);
                    return;
                }
                cts = new CancellationTokenSource();
                _activeProcess = started;
                _procCts = cts;
                procToken = cts.Token;
                IsPlaying = true;
                IsMainPaused = false;
                ActiveMainTitle = label;
            }

            StatusChanged?.Invoke($"Çalıyor: {label}", true);
            MixerStateChanged?.Invoke();

            _ = Task.Run(async () =>
            {
                try
                {
                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(procToken);
                    if (maxSec > 0) timeoutCts.CancelAfter(TimeSpan.FromSeconds(maxSec));

                    try { await started.WaitForExitAsync(timeoutCts.Token); }
                    catch (OperationCanceledException)
                    {
                        try { if (!started.HasExited) started.Kill(true); } catch { }
                    }
                }
                catch { }
                finally
                {
                    bool finishedNaturally = false;
                    lock (_sync)
                    {
                        if (ReferenceEquals(_activeProcess, started))
                        {
                            _activeProcess = null;
                            if (ReferenceEquals(_procCts, cts)) _procCts = null;
                            IsPlaying = false;
                            ActiveMainTitle = string.Empty;
                            finishedNaturally = !procToken.IsCancellationRequested;
                        }
                    }

                    try { started.Dispose(); } catch { }
                    try { cts.Dispose(); } catch { }

                    if (finishedNaturally)
                    {
                        StatusChanged?.Invoke("Hazır", false);
                        MixerStateChanged?.Invoke();
                    }
                }
            });
        }
        catch (Exception ex)
        {
            StopMainCore(emitStoppedStatus: false);
            StatusChanged?.Invoke("Ses çalma hatası: " + ex.Message, false);
        }
    }

    private void StopFallbackProcessLocked()
    {
        CancelTokenLocked(ref _procCts);
        var proc = _activeProcess;
        _activeProcess = null;
        if (proc is not null)
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
            try { proc.Dispose(); } catch { }
        }
    }

    private static void CancelTokenLocked(ref CancellationTokenSource? cts)
    {
        var cur = cts;
        cts = null;
        if (cur is not null)
        {
            try { cur.Cancel(); } catch { }
            try { cur.Dispose(); } catch { }
        }
    }

    private static (string Name, string Path) FindLinuxPlayerCore()
    {
        var appDir = AppContext.BaseDirectory;
        var dataTools = Path.Combine(AppStoragePaths.GetDataDirectory(), "tools");
        string[] bundledFfplay =
        {
            Path.Combine(appDir, "tools", "ffplay"),
            Path.Combine(appDir, "ffplay"),
            Path.Combine(dataTools, "ffplay")
        };
        foreach (var candidate in bundledFfplay)
        {
            if (File.Exists(candidate)) return ("ffplay", candidate);
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var dirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var cmd in LinuxFallbackPlayers)
        {
            foreach (var dir in dirs)
            {
                var full = Path.Combine(dir.Trim(), cmd);
                if (File.Exists(full)) return (cmd, full);
            }
        }
        return (string.Empty, string.Empty);
    }

    public void Dispose()
    {
        MediaPlayer? mainPlayer;
        Media? mainMedia;
        MediaPlayer? bgPlayer;
        Media? bgMedia;

        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;

            _silenceTimer?.Stop();
            _silenceTimer?.Dispose();
            _silenceTimer = null;

            CancelTokenLocked(ref _mainFadeCts);
            CancelTokenLocked(ref _mainLimitCts);
            CancelTokenLocked(ref _bgFadeCts);
            StopFallbackProcessLocked();

            _bgShouldRun = false;
            mainPlayer = _mainPlayer;
            mainMedia = _mainMedia;
            bgPlayer = _bgPlayer;
            bgMedia = _bgMedia;
            _mainPlayer = null;
            _mainMedia = null;
            _bgPlayer = null;
            _bgMedia = null;
        }

        try { mainPlayer?.Stop(); } catch { }
        try { mainMedia?.Dispose(); } catch { }
        try { mainPlayer?.Dispose(); } catch { }
        try { bgPlayer?.Stop(); } catch { }
        try { bgMedia?.Dispose(); } catch { }
        try { bgPlayer?.Dispose(); } catch { }
        GC.SuppressFinalize(this);
    }
}
