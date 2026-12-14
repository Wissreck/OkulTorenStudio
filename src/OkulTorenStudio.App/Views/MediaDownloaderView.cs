using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class MediaDownloaderView : UserControl, IDisposable
{
    public event Action<string, bool>? SendDownloadedMediaToCeremony;
    public event Action<string, string>? SendDownloadedAudioToBell;

    private readonly MediaDownloadEngine _engine = new();
    private readonly TextBlock _lblYt, _lblJs, _lblFf, _infoLabel;
    private readonly HarmonicDotLoader _busyLoader = new()
    {
        Width = 30,
        Height = 30,
        DotCount = 20,
        CycleDurationSeconds = 1.65,
        PaletteMode = LoaderPaletteMode.ActiveTheme,
        IsActive = false,
        IsVisible = false,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _progressLabel = new() { Text = "Hazır", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _btnInstallYt, _btnInstallFf, _btnFetch, _btnDownload;
    private readonly TextBox _urlBox, _outDirBox, _logBox;
    private readonly TextBox _clipStartBox = new() { Width = 86, Watermark = "00:00" };
    private readonly TextBox _clipEndBox = new() { Width = 86, Watermark = "00:45" };
    private readonly ComboBox _formatCombo, _qualityCombo;
    private readonly ProgressBar _progressBar = new() { Minimum = 0, Maximum = 100, Value = 0, Height = 18, ShowProgressText = true };
    private readonly ObservableCollection<string> _history = new();
    private readonly List<string> _downloadedPaths = new();

    public MediaDownloaderView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // Top Bar
        var topDock = new DockPanel();
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _btnInstallFf = UiHelpers.MakeButton("FFmpeg Kur (1080p / MP3)", null, () =>
        {
            SetBusy(true);
            _progressBar.IsIndeterminate = true;
            _progressLabel.Text = "FFmpeg kuruluyor...";
            _engine.InstallFfmpeg();
        });
        _btnInstallYt = UiHelpers.MakeButton("Motoru Kur / Güncelle", null, () =>
        {
            SetBusy(true);
            _progressBar.IsIndeterminate = true;
            _progressLabel.Text = "yt-dlp ve Deno JS motoru indiriliyor...";
            _engine.InstallOrUpdateYtDlpAndDeno();
        });
        rightBtns.Children.Add(_btnInstallFf);
        rightBtns.Children.Add(_btnInstallYt);
        DockPanel.SetDock(rightBtns, Dock.Right);

        _lblYt = new TextBlock { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _lblJs = new TextBlock { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _lblFf = new TextBlock { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

        var leftTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Video ve Ses İndirici", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
                _lblYt, _lblJs, _lblFf
            }
        };
        topDock.Children.Add(rightBtns);
        topDock.Children.Add(leftTop);

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // Main 2-column split
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*") };

        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(UiHelpers.SectionTitle("1. VİDEO VEYA SES BAĞLANTISI"));

        var urlRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        _urlBox = new TextBox { Watermark = "Video bağlantısını buraya yapıştırın (https://...)" };
        var btnPaste = UiHelpers.MakeButton("Yapıştır", null, async () =>
        {
            var cb = TopLevel.GetTopLevel(this)?.Clipboard;
            if (cb is not null)
            {
                var txt = await cb.GetTextAsync();
                if (!string.IsNullOrWhiteSpace(txt)) _urlBox.Text = txt.Trim();
            }
        });
        _btnFetch = UiHelpers.MakeButton("Bilgi Getir", null, () => _ = FetchInfoAsync());
        Grid.SetColumn(_urlBox, 0);
        Grid.SetColumn(btnPaste, 1);
        Grid.SetColumn(_btnFetch, 2);
        urlRow.Children.AddRange(new Control[] { _urlBox, btnPaste, _btnFetch });
        left.Children.Add(urlRow);

        _infoLabel = new TextBlock
        {
            Text = "Bağlantı yapıştırıp format seçin; MP4 (1080p'ye kadar) veya MP3/M4A/WAV olarak indirin.",
            Classes = { "muted" },
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        };
        left.Children.Add(_infoLabel);

        left.Children.Add(UiHelpers.SectionTitle("2. FORMAT, KALİTE VE KESİT / KAYIT KLASÖRÜ"));

        var optGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("140,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto")
        };

        _formatCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var fmts = new[]
        {
            MediaDownloadFormat.Mp4Video,
            MediaDownloadFormat.Mp3Audio,
            MediaDownloadFormat.M4aAudio,
            MediaDownloadFormat.WavAudio,
            MediaDownloadFormat.WebmVideo
        };
        foreach (var f in fmts) _formatCombo.Items.Add(MediaDownloadEngine.FormatDisplayName(f));
        _formatCombo.SelectedIndex = 0;

        _qualityCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _qualityCombo.ItemsSource = new[] { "1080p Full HD", "720p HD", "480p SD", "360p (Düşük Boyut)" };
        _qualityCombo.SelectedIndex = 0;

        _formatCombo.SelectionChanged += (_, _) =>
        {
            var sel = fmts[Math.Clamp(_formatCombo.SelectedIndex, 0, fmts.Length - 1)];
            _qualityCombo.IsEnabled = !MediaDownloadEngine.IsAudioOnlyFormat(sel);
        };

        var clipRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                _clipStartBox,
                new TextBlock { Text = "—", VerticalAlignment = VerticalAlignment.Center },
                _clipEndBox,
                new TextBlock { Text = "(Opsiyonel kesit • ör. 00:15 - 00:45)", FontSize = 11, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var dirRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        _outDirBox = new TextBox
        {
            Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        var btnBrowse = UiHelpers.MakeButton("Seç...", null, async () =>
        {
            var picked = await UiHelpers.PickFolderAsync(this, "Kayıt Klasörü Seç");
            if (!string.IsNullOrEmpty(picked)) _outDirBox.Text = picked;
        });
        var btnOpenDir = UiHelpers.MakeButton("Klasörü Aç", null, () => OpenPathInShell(_outDirBox.Text ?? ""));
        Grid.SetColumn(_outDirBox, 0);
        Grid.SetColumn(btnBrowse, 1);
        Grid.SetColumn(btnOpenDir, 2);
        dirRow.Children.AddRange(new Control[] { _outDirBox, btnBrowse, btnOpenDir });

        void AddRow(int r, string lbl, Control ctrl)
        {
            var tb = new TextBlock { Text = lbl, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(tb, r); Grid.SetColumn(tb, 0);
            Grid.SetRow(ctrl, r); Grid.SetColumn(ctrl, 1);
            optGrid.Children.Add(tb); optGrid.Children.Add(ctrl);
        }
        AddRow(0, "Format:", _formatCombo);
        AddRow(1, "En Yüksek Kalite:", _qualityCombo);
        AddRow(2, "Zaman Aralığı:", clipRow);
        AddRow(3, "Kayıt Klasörü:", dirRow);
        left.Children.Add(optGrid);

        _btnDownload = UiHelpers.MakeButton("⬇  İndirmeyi Başlat", "primary", () => _ = StartOrCancelAsync(fmts));
        _btnDownload.Height = 42;
        _btnDownload.HorizontalAlignment = HorizontalAlignment.Stretch;
        left.Children.Add(_btnDownload);

        left.Children.Add(_progressBar);
        left.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _busyLoader, _progressLabel }
        });

        var leftCard = UiHelpers.CreateCard(left, 18);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        // Right Card: History + Log
        var rightGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,*") };
        var hTitle = UiHelpers.SectionTitle("İNDİRİLEN DOSYALAR");
        var histList = new ListBox { ItemsSource = _history };

        string? PickSelectedDownloadedPath()
        {
            if (_downloadedPaths.Count == 0) return null;
            int idx = histList.SelectedIndex >= 0 && histList.SelectedIndex < _downloadedPaths.Count ? histList.SelectedIndex : 0;
            var path = _downloadedPaths[idx];
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }

        var btnSendBell = UiHelpers.MakeButton("Zil Planına Aktar ▾", "primary");
        var bellMenu = new ContextMenu();
        bellMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Öğrenci Giriş Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "entry"); }),
            MakeMenuItem("Öğretmen Giriş Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "teacher"); }),
            MakeMenuItem("Çıkış / Teneffüs Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "exit"); }),
            MakeMenuItem("Özel Zil / Duyuru Olarak Ekle", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "special"); })
        };
        btnSendBell.Click += (_, _) => bellMenu.Open(btnSendBell);

        var histActions = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 8),
            Children =
            {
                UiHelpers.MakeButton("Tören Masasına Ekle", "success", () =>
                {
                    if (PickSelectedDownloadedPath() is not { } path) return;
                    var ext = Path.GetExtension(path).ToLowerInvariant();
                    bool isVideo = ext is ".mp4" or ".webm" or ".mkv" or ".avi" or ".mov";
                    SendDownloadedMediaToCeremony?.Invoke(path, isVideo);
                }),
                btnSendBell,
                UiHelpers.MakeButton("Klasörde Göster", null, () =>
                {
                    if (_downloadedPaths.Count > 0)
                    {
                        int idx = histList.SelectedIndex >= 0 && histList.SelectedIndex < _downloadedPaths.Count ? histList.SelectedIndex : 0;
                        var dir = Path.GetDirectoryName(_downloadedPaths[idx]);
                        if (!string.IsNullOrEmpty(dir)) OpenPathInShell(dir);
                    }
                    else
                    {
                        OpenPathInShell(_outDirBox.Text ?? "");
                    }
                })
            }
        };
        foreach (var child in histActions.Children)
        {
            if (child is Control c) c.Margin = new Thickness(0, 2, 6, 2);
        }

        var lTitle = UiHelpers.SectionTitle("İŞLEM GÜNLÜĞÜ");
        _logBox = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 11 };

        Grid.SetRow(hTitle, 0); Grid.SetRow(histList, 1); Grid.SetRow(histActions, 2);
        Grid.SetRow(lTitle, 3); Grid.SetRow(_logBox, 4);
        rightGrid.Children.AddRange(new Control[] { hTitle, histList, histActions, lTitle, _logBox });

        var rightCard = UiHelpers.CreateCard(rightGrid, 16);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;

        // Wire engine events to UI thread
        _engine.LogLine += line => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            _logBox.Text = string.IsNullOrEmpty(_logBox.Text) ? line : _logBox.Text + "\n" + line;
            _logBox.CaretIndex = _logBox.Text.Length;
        });
        _engine.DownloadProgress += (pct, text) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            if (pct >= 0) { _progressBar.IsIndeterminate = false; _progressBar.Value = pct; }
            if (!string.IsNullOrEmpty(text)) _progressLabel.Text = text;
        });
        _engine.DownloadFinished += (ok, file, msg) => Dispatcher.UIThread.Post(async () =>
        {
            if (_disposed) return;
            try
            {
                SetBusy(false);
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = ok ? 100 : 0;
                _progressLabel.Text = msg;
                if (ok)
                {
                    _downloadedPaths.Insert(0, file);
                    _history.Insert(0, "✓  " + (string.IsNullOrEmpty(file) ? "Tamamlandı" : Path.GetFileName(file)));
                }
                else if (TopLevel.GetTopLevel(this) is Window w)
                {
                    await UiHelpers.ShowInfoAsync(w, "İndirme Durumu", msg);
                }
            }
            catch { }
        });
        _engine.ToolInstallFinished += (ok, tool, msg) => Dispatcher.UIThread.Post(async () =>
        {
            if (_disposed) return;
            try
            {
                SetBusy(false);
                _progressBar.IsIndeterminate = false;
                _progressBar.Value = ok ? 100 : 0;
                _progressLabel.Text = msg;
                RefreshStatus();
                if (TopLevel.GetTopLevel(this) is Window w)
                    await UiHelpers.ShowInfoAsync(w, tool, msg);
            }
            catch { }
        });

        RefreshStatus();
    }

    private static MenuItem MakeMenuItem(string header, Action act)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => act();
        return mi;
    }

    private void RefreshStatus()
    {
        bool hasYt = !string.IsNullOrEmpty(MediaDownloadEngine.LocateYtDlp());
        bool hasJs = !string.IsNullOrEmpty(MediaDownloadEngine.LocateJsRuntime(out var jsName));
        bool hasFf = !string.IsNullOrEmpty(MediaDownloadEngine.LocateFfmpeg());

        _lblYt.Text = hasYt ? "● yt-dlp: Hazır" : "● yt-dlp: Kurulu Değil";
        _lblYt.Foreground = new SolidColorBrush(Color.Parse(hasYt ? "#16A34A" : "#DC2626"));

        _lblJs.Text = hasJs ? $"● JS ({(jsName == "deno" ? "Deno" : "Node")}): Hazır" : "● JS (Deno): Eksik";
        _lblJs.Foreground = new SolidColorBrush(Color.Parse(hasJs ? "#16A34A" : "#D97706"));

        _lblFf.Text = hasFf ? "● FFmpeg: Hazır" : "● FFmpeg: Eksik (1080p/MP3 için)";
        _lblFf.Foreground = new SolidColorBrush(Color.Parse(hasFf ? "#16A34A" : "#D97706"));

        _btnInstallFf.IsVisible = !hasFf;
    }

    private async Task FetchInfoAsync()
    {
        var url = (_urlBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(url)) return;
        _btnFetch.IsEnabled = false;
        _busyLoader.IsVisible = true;
        _busyLoader.IsActive = true;
        _infoLabel.Text = "Video bilgisi getiriliyor...";
        try
        {
            var res = await _engine.FetchInfoAsync(url);
            _infoLabel.Text = res.Ok
                ? $"✓ {res.Title} ({res.Duration}) — {res.Uploader}"
                : "Bilgi alınamadı: " + res.Error;
        }
        finally
        {
            _btnFetch.IsEnabled = true;
            if (!_engine.IsBusy)
            {
                _busyLoader.IsActive = false;
                _busyLoader.IsVisible = false;
            }
        }
    }

    private async Task StartOrCancelAsync(MediaDownloadFormat[] fmts)
    {
        if (_engine.IsBusy)
        {
            _engine.CancelCurrent();
            SetBusy(false);
            _progressLabel.Text = "İşlem durduruldu.";
            return;
        }
        var url = (_urlBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(url)) return;

        var startText = (_clipStartBox.Text ?? string.Empty).Trim();
        var endText = (_clipEndBox.Text ?? string.Empty).Trim();
        if ((startText.Length > 0 || endText.Length > 0) &&
            !MediaDownloadEngine.TryBuildDownloadSection(startText, endText, out _, out var clipErr))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Geçersiz Zaman Aralığı", clipErr);
            return;
        }

        int[] heights = { 1080, 720, 480, 360 };
        var req = new MediaDownloadRequest
        {
            Url = url,
            OutputDir = (_outDirBox.Text ?? string.Empty).Trim(),
            Format = fmts[Math.Clamp(_formatCombo.SelectedIndex, 0, fmts.Length - 1)],
            MaxHeight = heights[Math.Clamp(_qualityCombo.SelectedIndex, 0, heights.Length - 1)],
            ClipStartTime = startText,
            ClipEndTime = endText
        };

        _logBox.Text = string.Empty;
        SetBusy(true);
        _progressBar.Value = 0;
        _engine.StartDownload(req);
    }

    private void SetBusy(bool busy)
    {
        _busyLoader.IsVisible = busy;
        _busyLoader.IsActive = busy;
        _urlBox.IsEnabled = !busy;
        _formatCombo.IsEnabled = !busy;
        _clipStartBox.IsEnabled = !busy;
        _clipEndBox.IsEnabled = !busy;
        _btnInstallYt.IsEnabled = !busy;
        _btnInstallFf.IsEnabled = !busy;
        _btnFetch.IsEnabled = !busy;
        _btnDownload.Content = busy ? "■  İndirmeyi Durdur" : "⬇  İndirmeyi Başlat";
        _btnDownload.Classes.Clear();
        _btnDownload.Classes.Add(busy ? "danger" : "primary");
    }

    private bool _disposed;

    private static void OpenPathInShell(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Directory.CreateDirectory(path);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var psi = new ProcessStartInfo("open") { UseShellExecute = false };
                psi.ArgumentList.Add(path);
                Process.Start(psi);
            }
            else
            {
                var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                psi.ArgumentList.Add(path);
                Process.Start(psi);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        _engine.Dispose();
    }
}
