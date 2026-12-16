using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;
using LibVLCSharp.Shared;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public enum StageVisualMode
{
    LogoHold = 0,
    Slide = 1,
    Video = 2,
    SilenceAndAnthem = 3,
    Blackout = 4,
    Whiteout = 5
}

public class StageProjectionWindow : Window, IDisposable
{
    private readonly Image _stageImage = new() { Stretch = Stretch.Uniform };
    private Avalonia.Media.Imaging.Bitmap? _stageBitmap;
    private readonly TranslateTransform _slideTranslate = new();
    private readonly Border _blackoutOverlay = new() { IsVisible = false };
    private readonly Border _rasterKjOverlay;
    private readonly TextBlock _rasterKjTitle = new() { Foreground = Brushes.White, FontSize = 24, FontWeight = FontWeight.Bold };
    private readonly TextBlock _rasterKjSub = new() { Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), FontSize = 16 };

    private VideoView? _videoView;
    private MediaPlayer? _videoPlayer;
    private Media? _videoMedia;
    private Border? _videoKjOverlay;
    private TextBlock? _videoKjTitle;
    private TextBlock? _videoKjSub;
    private Process? _fallbackVideoProc;

    private readonly DispatcherTimer _animTimer;
    private double _animProgress = 1.0;
    private SlideTransitionType _animTransition = SlideTransitionType.None;

    private StageVisualMode _logicalMode = StageVisualMode.LogoHold;
    private SlideData? _currentSlide;
    private SchoolProfile _holdProfile = new();
    private string _holdHeading = "HOŞ GELDİNİZ";
    private string _holdSubheading = string.Empty;
    private bool _silenceAnthemPhase;
    private int _silenceRemSec;
    private int _silenceTotalSec = 60;

    private string _videoPath = string.Empty;
    private bool _videoLoop;
    private int _videoVolume = 90;
    private bool _closed;

    public StageVisualMode Mode => BlackoutMode switch
    {
        1 => StageVisualMode.Blackout,
        2 => StageVisualMode.Whiteout,
        _ => _logicalMode
    };

    public int BlackoutMode { get; private set; }
    public bool IsKjVisible { get; private set; }
    public string KjTitle { get; private set; } = string.Empty;
    public string KjSubtitle { get; private set; } = string.Empty;
    public bool IsVideoPlaying { get; private set; }
    public bool IsVideoPaused { get; private set; }
    public string CurrentVideoTitle { get; private set; } = string.Empty;
    public static bool IsNativeVideoAvailable => LibVlcHost.EnsureInitialized();

    public event Action? StageStateChanged;
    public event Action<int>? StageNavigationRequested;
    public event Action<long, long>? VideoPositionChanged;
    public event Action? VideoEnded;

    public StageProjectionWindow()
    {
        Title = "Okul Stüdyo — Sahne / Projeksiyon Ekranı";
        Background = Brushes.Black;
        Width = 960;
        Height = 540;
        _stageImage.RenderTransform = _slideTranslate;

        var root = new Grid();
        root.Children.Add(_stageImage);

        if (LibVlcHost.EnsureInitialized() && LibVlcHost.Instance is not null)
        {
            _videoPlayer = new MediaPlayer(LibVlcHost.Instance);
            _videoPlayer.TimeChanged += (_, e) =>
            {
                if (_closed) return;
                long len = 0;
                try { len = _videoPlayer?.Length ?? 0; } catch { return; }
                Dispatcher.UIThread.Post(() => { if (!_closed) VideoPositionChanged?.Invoke(e.Time, len); });
            };
            _videoPlayer.EndReached += (_, _) => _ = Task.Run(() =>
            {
                if (_closed) return;
                Dispatcher.UIThread.Post(HandleNativeVideoEnded);
            });
            _videoPlayer.EncounteredError += (_, _) => _ = Task.Run(() =>
            {
                if (_closed) return;
                Dispatcher.UIThread.Post(() =>
                {
                    IsVideoPlaying = false;
                    IsVideoPaused = false;
                    StageStateChanged?.Invoke();
                });
            });

            _videoKjOverlay = CreateKjControl(out _videoKjTitle, out _videoKjSub);
            _videoView = new VideoView
            {
                MediaPlayer = _videoPlayer,
                IsVisible = false,
                Content = new Grid { Children = { _videoKjOverlay } }
            };
            root.Children.Add(_videoView);
        }

        _rasterKjOverlay = CreateKjControl(out _rasterKjTitle, out _rasterKjSub);
        root.Children.Add(_rasterKjOverlay);
        root.Children.Add(_blackoutOverlay);

        Content = root;

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += (_, _) => TickTransition();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (BlackoutMode != 0) SetBlackoutMode(0);
                else Close();
            }
            else if (e.Key == Key.B)
            {
                SetBlackoutMode(BlackoutMode == 1 ? 0 : 1);
            }
            else if (e.Key == Key.W)
            {
                SetBlackoutMode(BlackoutMode == 2 ? 0 : 2);
            }
            else if (e.Key is Key.Right or Key.Space or Key.Enter or Key.PageDown)
            {
                StageNavigationRequested?.Invoke(+1);
            }
            else if (e.Key is Key.Left or Key.Back or Key.PageUp)
            {
                StageNavigationRequested?.Invoke(-1);
            }
        };

        Closed += (_, _) => CleanupOnClose();
    }

    private static Border CreateKjControl(out TextBlock titleTb, out TextBlock subTb)
    {
        titleTb = new TextBlock { Foreground = Brushes.White, FontSize = 24, FontWeight = FontWeight.Bold };
        subTb = new TextBlock { Foreground = new SolidColorBrush(Color.Parse("#CBD5E1")), FontSize = 15 };

        var accent = new Border
        {
            Width = 6,
            CornerRadius = new CornerRadius(3),
            Background = new SolidColorBrush(Color.Parse("#2563EB")),
            Margin = new Thickness(0, 2, 12, 2)
        };
        var textCol = new StackPanel
        {
            Spacing = 2,
            Children = { titleTb, subTb }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(accent, 0);
        Grid.SetColumn(textCol, 1);
        row.Children.Add(accent);
        row.Children.Add(textCol);

        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(226, 15, 23, 42)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 20, 10),
            Margin = new Thickness(40, 0, 40, 36),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false,
            Child = row
        };
    }

    public void ShowOnScreen(Screen? targetScreen, bool fullScreen)
    {
        if (_closed) return;

        if (fullScreen && targetScreen is not null)
        {
            WindowState = WindowState.Normal;
            SystemDecorations = SystemDecorations.None;
            Position = targetScreen.Bounds.Position;
            double scale = Math.Max(1.0, targetScreen.Scaling);
            Width = Math.Max(320, targetScreen.Bounds.Width / scale);
            Height = Math.Max(240, targetScreen.Bounds.Height / scale);
            Show();
            WindowState = WindowState.FullScreen;
            Activate();
        }
        else if (fullScreen)
        {
            WindowState = WindowState.Normal;
            SystemDecorations = SystemDecorations.None;
            Show();
            WindowState = WindowState.FullScreen;
            Activate();
        }
        else
        {
            WindowState = WindowState.Normal;
            SystemDecorations = SystemDecorations.Full;
            Width = 960;
            Height = 540;
            Show();
            Activate();
        }
    }

    private void SetStageBitmap(SKBitmap bmp)
    {
        var next = UiHelpers.ToAvaloniaBitmap(bmp);
        var prev = _stageBitmap;
        _stageBitmap = next;
        _stageImage.Source = next;
        prev?.Dispose();
    }

    public void ShowLogoHold(SchoolProfile profile, string heading, string subheading)
    {
        StopVideoInternal();
        _logicalMode = StageVisualMode.LogoHold;
        _holdProfile = profile;
        _holdHeading = heading;
        _holdSubheading = subheading;

        using var bmp = StageRenderer.RenderLogoHoldBitmap(profile, heading, subheading, 1920, 1080);
        SetStageBitmap(bmp);
        ResetTransition();
        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public void ShowSilenceAndAnthem(SchoolProfile profile, bool isAnthemPhase, int remainingSec, int totalSec)
    {
        StopVideoInternal();
        _logicalMode = StageVisualMode.SilenceAndAnthem;
        _holdProfile = profile;
        _silenceAnthemPhase = isAnthemPhase;
        _silenceRemSec = remainingSec;
        _silenceTotalSec = Math.Max(1, totalSec);

        using var bmp = StageRenderer.RenderSilenceOrAnthemBitmap(profile, isAnthemPhase, remainingSec, _silenceTotalSec, 1920, 1080);
        SetStageBitmap(bmp);
        ResetTransition();
        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public void ShowSlide(SlideData slide, bool animate = true)
    {
        StopVideoInternal();
        _logicalMode = StageVisualMode.Slide;
        _currentSlide = slide;

        double sw = Math.Max(1.0, slide.Width);
        double sh = Math.Max(1.0, slide.Height);
        double scale = Math.Min(1920.0 / sw, 1080.0 / sh);
        int targetW = Math.Max(1, (int)Math.Round(sw * scale));
        int targetH = Math.Max(1, (int)Math.Round(sh * scale));

        using var bmp = SlideRenderer.RenderSlideToBitmap(slide, targetW, targetH);
        SetStageBitmap(bmp);

        if (animate && slide.Transition != SlideTransitionType.None)
        {
            StartTransition(slide.Transition);
        }
        else
        {
            ResetTransition();
        }

        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public void ShowVideo(string filePath, string title, bool loop, int volumePercent)
    {
        StopVideoInternal();
        _logicalMode = StageVisualMode.Video;
        _videoPath = AppStoragePaths.ResolveStoredPath(filePath);
        CurrentVideoTitle = string.IsNullOrWhiteSpace(title) ? Path.GetFileName(_videoPath) : title;
        _videoLoop = loop;
        _videoVolume = Math.Clamp(volumePercent, 0, 100);

        if (string.IsNullOrWhiteSpace(_videoPath) || !File.Exists(_videoPath))
        {
            using var errBmp = StageRenderer.RenderVideoPlaceholderBitmap(CurrentVideoTitle, "Video dosyası bulunamadı.", 1920, 1080);
            SetStageBitmap(errBmp);
            IsVideoPlaying = false;
            IsVideoPaused = false;
            SyncLayerVisibility();
            StageStateChanged?.Invoke();
            return;
        }

        if (_videoPlayer is not null && _videoView is not null && LibVlcHost.Instance is not null)
        {
            try
            {
                _videoMedia?.Dispose();
                _videoMedia = new Media(LibVlcHost.Instance, new Uri(Path.GetFullPath(_videoPath)));
                _videoPlayer.Media = _videoMedia;
                _videoPlayer.Volume = _videoVolume;
                IsVideoPlaying = true;
                IsVideoPaused = false;
                SyncLayerVisibility();
                _videoPlayer.Play();
            }
            catch
            {
                IsVideoPlaying = false;
                IsVideoPaused = false;
                SyncLayerVisibility();
            }
        }
        else
        {
            using var phBmp = StageRenderer.RenderVideoPlaceholderBitmap(CurrentVideoTitle, "Harici video oynatıcı başlatılıyor...", 1920, 1080);
            SetStageBitmap(phBmp);
            LaunchFallbackVideoProcess(_videoPath, _videoLoop, _videoVolume);
            SyncLayerVisibility();
        }

        StageStateChanged?.Invoke();
    }

    private void HandleNativeVideoEnded()
    {
        if (_videoLoop && _logicalMode == StageVisualMode.Video && BlackoutMode == 0 && !string.IsNullOrEmpty(_videoPath) && File.Exists(_videoPath))
        {
            var path = _videoPath;
            var title = CurrentVideoTitle;
            var vol = _videoVolume;
            _ = Task.Run(() =>
            {
                if (_closed) return;
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_closed && _logicalMode == StageVisualMode.Video)
                        ShowVideo(path, title, true, vol);
                });
            });
            return;
        }

        IsVideoPlaying = false;
        IsVideoPaused = false;
        VideoEnded?.Invoke();
        StageStateChanged?.Invoke();
    }

    public void PauseOrResumeVideo()
    {
        if (_videoPlayer is null || _logicalMode != StageVisualMode.Video || !IsVideoPlaying) return;
        if (IsVideoPaused)
        {
            _videoPlayer.SetPause(false);
            IsVideoPaused = false;
        }
        else
        {
            _videoPlayer.SetPause(true);
            IsVideoPaused = true;
        }
        StageStateChanged?.Invoke();
    }

    public void SeekVideoMs(long positionMs)
    {
        if (_videoPlayer is null || _logicalMode != StageVisualMode.Video || !IsVideoPlaying) return;
        long clamped = Math.Max(0, positionMs);
        if (_videoPlayer.Length > 0) clamped = Math.Min(clamped, _videoPlayer.Length);
        _videoPlayer.Time = clamped;
    }

    public void SetVideoVolume(int percent)
    {
        _videoVolume = Math.Clamp(percent, 0, 100);
        if (_videoPlayer is not null) _videoPlayer.Volume = _videoVolume;
    }

    public void StopVideo()
    {
        StopVideoInternal();
        if (_logicalMode == StageVisualMode.Video)
        {
            using var phBmp = StageRenderer.RenderVideoPlaceholderBitmap(CurrentVideoTitle, "Video durduruldu", 1920, 1080);
            SetStageBitmap(phBmp);
        }
        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public void SetBlackoutMode(int mode)
    {
        BlackoutMode = Math.Clamp(mode, 0, 2);
        if (BlackoutMode != 0 && _videoPlayer is not null && IsVideoPlaying && !IsVideoPaused)
        {
            _videoPlayer.SetPause(true);
            IsVideoPaused = true;
        }
        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public void SetLowerThird(string title, string subtitle, bool visible)
    {
        KjTitle = title?.Trim() ?? string.Empty;
        KjSubtitle = subtitle?.Trim() ?? string.Empty;
        IsKjVisible = visible && (!string.IsNullOrWhiteSpace(KjTitle) || !string.IsNullOrWhiteSpace(KjSubtitle));

        _rasterKjTitle.Text = KjTitle;
        _rasterKjSub.Text = KjSubtitle;
        _rasterKjSub.IsVisible = !string.IsNullOrWhiteSpace(KjSubtitle);

        if (_videoKjTitle is not null && _videoKjSub is not null)
        {
            _videoKjTitle.Text = KjTitle;
            _videoKjSub.Text = KjSubtitle;
            _videoKjSub.IsVisible = !string.IsNullOrWhiteSpace(KjSubtitle);
        }

        SyncLayerVisibility();
        StageStateChanged?.Invoke();
    }

    public SKBitmap RenderPreviewBitmap(int width = 640, int height = 360)
    {
        if (BlackoutMode == 1)
        {
            var black = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var c = new SKCanvas(black);
            c.Clear(SKColors.Black);
            return black;
        }
        if (BlackoutMode == 2)
        {
            var white = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var c = new SKCanvas(white);
            c.Clear(SKColors.White);
            return white;
        }

        SKBitmap bmp = _logicalMode switch
        {
            StageVisualMode.Slide when _currentSlide is not null =>
                RenderFittedSlidePreview(_currentSlide, width, height),
            StageVisualMode.SilenceAndAnthem =>
                StageRenderer.RenderSilenceOrAnthemBitmap(_holdProfile, _silenceAnthemPhase, _silenceRemSec, _silenceTotalSec, width, height),
            StageVisualMode.Video =>
                StageRenderer.RenderVideoPlaceholderBitmap(
                    CurrentVideoTitle,
                    IsVideoPlaying ? (IsVideoPaused ? "Video Duraklatıldı" : "Sahnede Video Oynatılıyor") : "Video Hazır",
                    width,
                    height),
            _ =>
                StageRenderer.RenderLogoHoldBitmap(_holdProfile, _holdHeading, _holdSubheading, width, height)
        };

        if (IsKjVisible)
        {
            using var canvas = new SKCanvas(bmp);
            StageRenderer.DrawLowerThirdOverlay(canvas, bmp.Width, bmp.Height, KjTitle, KjSubtitle);
        }
        return bmp;
    }

    private static SKBitmap RenderFittedSlidePreview(SlideData slide, int maxW, int maxH)
    {
        double sw = Math.Max(1.0, slide.Width);
        double sh = Math.Max(1.0, slide.Height);
        double scale = Math.Min(maxW / sw, maxH / sh);
        int w = Math.Max(1, (int)Math.Round(sw * scale));
        int h = Math.Max(1, (int)Math.Round(sh * scale));
        return SlideRenderer.RenderSlideToBitmap(slide, w, h);
    }

    private void SyncLayerVisibility()
    {
        bool blacked = BlackoutMode != 0;
        if (blacked)
        {
            _blackoutOverlay.Background = BlackoutMode == 1 ? Brushes.Black : Brushes.White;
            _blackoutOverlay.IsVisible = true;
            _stageImage.IsVisible = false;
            if (_videoView is not null) _videoView.IsVisible = false;
            _rasterKjOverlay.IsVisible = false;
            if (_videoKjOverlay is not null) _videoKjOverlay.IsVisible = false;
            return;
        }

        _blackoutOverlay.IsVisible = false;
        bool videoActive = _logicalMode == StageVisualMode.Video && _videoView is not null && IsVideoPlaying;
        if (_videoView is not null) _videoView.IsVisible = videoActive;
        _stageImage.IsVisible = !videoActive;

        _rasterKjOverlay.IsVisible = !videoActive && IsKjVisible;
        if (_videoKjOverlay is not null) _videoKjOverlay.IsVisible = videoActive && IsKjVisible;
    }

    private void StartTransition(SlideTransitionType transition)
    {
        _animTimer.Stop();
        _animTransition = transition;
        _animProgress = 0.0;
        ApplyTransitionFrame();
        _animTimer.Start();
    }

    private void ResetTransition()
    {
        _animTimer.Stop();
        _animTransition = SlideTransitionType.None;
        _animProgress = 1.0;
        _stageImage.Opacity = 1.0;
        _slideTranslate.X = 0;
        _slideTranslate.Y = 0;
    }

    private void TickTransition()
    {
        _animProgress = Math.Min(1.0, _animProgress + 0.085);
        ApplyTransitionFrame();
        if (_animProgress >= 1.0)
        {
            _animTimer.Stop();
        }
    }

    private void ApplyTransitionFrame()
    {
        double t = 1.0 - Math.Pow(1.0 - _animProgress, 3.0);
        switch (_animTransition)
        {
            case SlideTransitionType.Fade:
            case SlideTransitionType.ZoomIn:
                _stageImage.Opacity = t;
                _slideTranslate.X = 0;
                _slideTranslate.Y = 0;
                break;
            case SlideTransitionType.PushLeft:
                _stageImage.Opacity = 1.0;
                _slideTranslate.X = (1.0 - t) * 140.0;
                _slideTranslate.Y = 0;
                break;
            case SlideTransitionType.PushUp:
                _stageImage.Opacity = 1.0;
                _slideTranslate.X = 0;
                _slideTranslate.Y = (1.0 - t) * 100.0;
                break;
            default:
                _stageImage.Opacity = 1.0;
                _slideTranslate.X = 0;
                _slideTranslate.Y = 0;
                break;
        }
    }

    private void StopVideoInternal()
    {
        IsVideoPlaying = false;
        IsVideoPaused = false;
        if (_videoPlayer is not null)
        {
            try { _videoPlayer.Stop(); } catch { }
        }
        try { _videoMedia?.Dispose(); } catch { }
        _videoMedia = null;

        if (_fallbackVideoProc is not null)
        {
            try { if (!_fallbackVideoProc.HasExited) _fallbackVideoProc.Kill(true); } catch { }
            try { _fallbackVideoProc.Dispose(); } catch { }
            _fallbackVideoProc = null;
        }
    }

    private void LaunchFallbackVideoProcess(string path, bool loop, int volume)
    {
        try
        {
            var psi = BuildFallbackVideoStartInfo(path, loop, volume);
            if (psi is null) return;
            _fallbackVideoProc = Process.Start(psi);
            IsVideoPlaying = _fallbackVideoProc is not null;
        }
        catch
        {
            IsVideoPlaying = false;
        }
    }

    private static ProcessStartInfo? BuildFallbackVideoStartInfo(string path, bool loop, int volume)
    {
        var ext = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : string.Empty;
        string? FindTool(string cmd)
        {
            var bundled = Path.Combine(AppContext.BaseDirectory, "tools", cmd + ext);
            if (File.Exists(bundled)) return bundled;
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var d in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var full = Path.Combine(d.Trim(), cmd + ext);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        var ffplay = FindTool("ffplay");
        if (!string.IsNullOrEmpty(ffplay))
        {
            var psi = new ProcessStartInfo(ffplay) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("-fs");
            psi.ArgumentList.Add("-autoexit");
            psi.ArgumentList.Add("-loglevel");
            psi.ArgumentList.Add("quiet");
            psi.ArgumentList.Add("-volume");
            psi.ArgumentList.Add(volume.ToString());
            if (loop) { psi.ArgumentList.Add("-loop"); psi.ArgumentList.Add("0"); }
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(path);
            return psi;
        }

        var mpv = FindTool("mpv");
        if (!string.IsNullOrEmpty(mpv))
        {
            var psi = new ProcessStartInfo(mpv) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("--fs");
            psi.ArgumentList.Add($"--volume={volume}");
            if (loop) psi.ArgumentList.Add("--loop=inf");
            psi.ArgumentList.Add("--");
            psi.ArgumentList.Add(path);
            return psi;
        }

        return null;
    }

    private void CleanupOnClose()
    {
        if (_closed) return;
        _closed = true;
        _animTimer.Stop();
        StopVideoInternal();
        _stageImage.Source = null;
        try { _stageBitmap?.Dispose(); } catch { }
        _stageBitmap = null;
        try { _videoPlayer?.Dispose(); } catch { }
        _videoPlayer = null;
        _videoView = null;
        StageStateChanged?.Invoke();
    }

    public void Dispose()
    {
        CleanupOnClose();
        GC.SuppressFinalize(this);
    }
}
