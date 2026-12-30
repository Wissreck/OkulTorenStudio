using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class MediaDownloaderView : UserControl, IDisposable
{
    public event Action<string, bool>? SendDownloadedMediaToCeremony;
    public event Action<string, string>? SendDownloadedAudioToBell;

    private readonly MediaDownloadEngine _engine = new();
    private readonly Border _pillYt, _pillJs, _pillFf;
    private readonly VectorIcon _icoYt, _icoJs, _icoFf;
    private readonly TextBlock _lblYt, _lblJs, _lblFf, _infoLabel;
    private readonly HarmonicDotLoader _busyLoader = new()
    {
        Width = 26,
        Height = 26,
        DotCount = 20,
        CycleDurationSeconds = 1.65,
        PaletteMode = LoaderPaletteMode.ActiveTheme,
        IsActive = false,
        IsVisible = false,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _progressLabel = new() { Text = "Hazır", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _btnInstallYt, _btnInstallFf, _btnFetch, _btnDownload;
    private readonly Button _btnSendCeremony, _btnSendBell;
    private readonly VectorIcon _downloadBtnIcon;
    private readonly TextBlock _downloadBtnLabel;
    private readonly TextBox _urlBox, _outDirBox, _logBox;
    private readonly TextBox _clipStartBox = new() { Width = 86, Watermark = "00:00" };
    private readonly TextBox _clipEndBox = new() { Width = 86, Watermark = "00:45" };
    private readonly ComboBox _formatCombo, _qualityCombo;
    private readonly ProgressBar _progressBar = new() { Minimum = 0, Maximum = 100, Value = 0, Height = 16, ShowProgressText = true };
    private readonly ObservableCollection<string> _history = new();
    private readonly List<string> _downloadedPaths = new();
    private readonly TextBlock _emptyHistoryHint;

    public MediaDownloaderView()
    {
        // ─── Engine Status Pills ───
        (_pillYt, _icoYt, _lblYt) = CreateStatusPill();
        (_pillJs, _icoJs, _lblJs) = CreateStatusPill();
        (_pillFf, _icoFf, _lblFf) = CreateStatusPill();

        var headerIcon = AppIcons.Create(AppIconKey.VideoDownload, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var leftTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Video & Ses İndirici", Classes = { "h2" }, VerticalAlignment = VerticalAlignment.Center },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Children = { _pillYt, _pillJs, _pillFf } }
            }
        };

        _btnInstallFf = UiHelpers.MakeIconButton(AppIconKey.Download, "FFmpeg Kur", "compact", () =>
        {
            SetBusy(true);
            _progressBar.IsIndeterminate = true;
            _progressLabel.Text = "FFmpeg kuruluyor...";
            _engine.InstallFfmpeg();
        }, "1080p birleştirme ve MP3 dönüştürme için FFmpeg kur", 13);

        _btnInstallYt = UiHelpers.MakeIconButton(AppIconKey.Refresh, "Motoru Kur / Güncelle", "compact", () =>
        {
            SetBusy(true);
            _progressBar.IsIndeterminate = true;
            _progressLabel.Text = "yt-dlp ve Deno JS motoru indiriliyor...";
            _engine.InstallOrUpdateYtDlpAndDeno();
        }, "yt-dlp ve JS çalıştırma motorunu kur veya güncelle", 13);

        var rightBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _btnInstallFf, _btnInstallYt }
        };

        var topBar = UiHelpers.CreateModuleHeaderBar(leftTop, null, rightBtns);

        // ─── Left Card (Scrollable) ───
        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(UiHelpers.SectionTitle("1. Video veya Ses Bağlantısı"));

        var urlRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto,6,Auto") };
        _urlBox = new TextBox { Watermark = "Video bağlantısını buraya yapıştırın (https://...)" };
        var btnPaste = UiHelpers.MakeIconButton(AppIconKey.Clipboard, "Yapıştır", null, async () =>
        {
            var cb = TopLevel.GetTopLevel(this)?.Clipboard;
            if (cb is not null)
            {
                var txt = await cb.GetTextAsync();
                if (!string.IsNullOrWhiteSpace(txt)) _urlBox.Text = txt.Trim();
            }
        }, "Panodaki bağlantıyı yapıştır", 14);
        _btnFetch = UiHelpers.MakeIconButton(AppIconKey.Search, "Bilgi Getir", null, () => _ = FetchInfoAsync(), "Video başlığı ve süresini getir", 14);
        Grid.SetColumn(_urlBox, 0);
        Grid.SetColumn(btnPaste, 2);
        Grid.SetColumn(_btnFetch, 4);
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

        left.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        left.Children.Add(UiHelpers.SectionTitle("2. Format, Kalite ve Kayıt Klasörü"));

        var optGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("136,8,*"),
            RowDefinitions = new RowDefinitions("Auto,8,Auto,8,Auto,8,Auto")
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

        var clipRow = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        clipRow.Children.Add(_clipStartBox);
        clipRow.Children.Add(new TextBlock { Text = "–", Margin = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center });
        clipRow.Children.Add(_clipEndBox);
        clipRow.Children.Add(new TextBlock { Text = "(İsteğe bağlı • ör. 00:15 - 00:45)", FontSize = 11, Classes = { "muted" }, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        var dirRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto,6,Auto") };
        _outDirBox = new TextBox
        {
            Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        var btnBrowse = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Seç", null, async () =>
        {
            var picked = await UiHelpers.PickFolderAsync(this, "Kayıt Klasörü Seç");
            if (!string.IsNullOrEmpty(picked)) _outDirBox.Text = picked;
        }, "Kayıt klasörünü seç", 14);
        var btnOpenDir = UiHelpers.MakeIconOnlyButton(AppIconKey.ExternalLink, "Kayıt klasörünü aç", () =>
        {
            var d = _outDirBox.Text;
            if (string.IsNullOrWhiteSpace(d)) return;
            try { Directory.CreateDirectory(d); } catch { }
            UiHelpers.OpenInShell(d);
        }, "ghost", 15, 32);
        Grid.SetColumn(_outDirBox, 0);
        Grid.SetColumn(btnBrowse, 2);
        Grid.SetColumn(btnOpenDir, 4);
        dirRow.Children.AddRange(new Control[] { _outDirBox, btnBrowse, btnOpenDir });

        void AddRow(int rowIdx, string lbl, Control ctrl)
        {
            var tb = new TextBlock { Text = lbl, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5, Classes = { "muted" } };
            Grid.SetRow(tb, rowIdx); Grid.SetColumn(tb, 0);
            Grid.SetRow(ctrl, rowIdx); Grid.SetColumn(ctrl, 2);
            optGrid.Children.Add(tb); optGrid.Children.Add(ctrl);
        }
        AddRow(0, "Format:", _formatCombo);
        AddRow(2, "En Yüksek Kalite:", _qualityCombo);
        AddRow(4, "Zaman Aralığı:", clipRow);
        AddRow(6, "Kayıt Klasörü:", dirRow);
        left.Children.Add(optGrid);

        _downloadBtnIcon = AppIcons.Create(AppIconKey.Download, 16);
        _downloadBtnLabel = new TextBlock { Text = "İndirmeyi Başlat", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _btnDownload = new Button
        {
            Height = 40,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _downloadBtnIcon, _downloadBtnLabel }
            }
        };
        _btnDownload.Classes.Add("primary");
        _btnDownload.Click += (_, _) => _ = StartOrCancelAsync(fmts);
        left.Children.Add(_btnDownload);

        left.Children.Add(_progressBar);
        left.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _busyLoader, _progressLabel }
        });

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Padding = new Thickness(0, 0, 4, 0), Content = left }, 16);
        leftCard.Margin = new Thickness(0);

        // ─── Right Card: History + Log ───
        var hTitle = UiHelpers.SectionTitle("İndirilen Dosyalar");
        var histList = new ListBox { ItemsSource = _history };
        _emptyHistoryHint = new TextBlock
        {
            Text = "Bu oturumda henüz indirilen dosya yok.",
            Classes = { "muted" },
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        string? PickSelectedDownloadedPath()
        {
            if (_downloadedPaths.Count == 0) return null;
            int idx = histList.SelectedIndex >= 0 && histList.SelectedIndex < _downloadedPaths.Count ? histList.SelectedIndex : 0;
            var path = _downloadedPaths[idx];
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }

        var bellFlyout = new MenuFlyout();
        bellFlyout.Items.Add(UiHelpers.MakeMenuItem("Öğrenci Giriş Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "entry"); }, AppIconKey.Bell));
        bellFlyout.Items.Add(UiHelpers.MakeMenuItem("Öğretmen Giriş Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "teacher"); }, AppIconKey.Users));
        bellFlyout.Items.Add(UiHelpers.MakeMenuItem("Çıkış / Teneffüs Zili Olarak Ata", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "exit"); }, AppIconKey.Clock));
        bellFlyout.Items.Add(UiHelpers.MakeMenuItem("Özel Zil / Duyuru Olarak Ekle", () => { if (PickSelectedDownloadedPath() is { } p) SendDownloadedAudioToBell?.Invoke(p, "special"); }, AppIconKey.Flag));

        _btnSendCeremony = UiHelpers.MakeIconButton(AppIconKey.Stage, "Törene Ekle", "success compact", () =>
        {
            if (PickSelectedDownloadedPath() is not { } path) return;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            bool isVideo = ext is ".mp4" or ".webm" or ".mkv" or ".avi" or ".mov";
            SendDownloadedMediaToCeremony?.Invoke(path, isVideo);
        }, "Seçili dosyayı Tören & Sahne Masası akışına gönder", 13);
        _btnSendCeremony.IsEnabled = false;

        _btnSendBell = UiHelpers.MakeDropdownButton(AppIconKey.Bell, "Zil Planına Aktar", bellFlyout, "primary compact", "Seçili ses dosyasını zil planına ata", 13);
        _btnSendBell.IsEnabled = false;

        var btnShowDir = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Klasörde Göster", "compact", () =>
        {
            var targetDir = _downloadedPaths.Count > 0
                ? Path.GetDirectoryName(_downloadedPaths[histList.SelectedIndex >= 0 && histList.SelectedIndex < _downloadedPaths.Count ? histList.SelectedIndex : 0])
                : _outDirBox.Text;
            if (!string.IsNullOrWhiteSpace(targetDir))
            {
                try { Directory.CreateDirectory(targetDir); } catch { }
                UiHelpers.OpenInShell(targetDir);
            }
        }, "İndirme klasörünü dosya yöneticisinde aç", 13);

        var histActions = UiHelpers.MakeWrapRow(6, 4, _btnSendCeremony, _btnSendBell, btnShowDir);
        histActions.Margin = new Thickness(0, 6, 0, 8);

        var histFrame = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            MinHeight = 110,
            Margin = new Thickness(0, 6, 0, 0),
            Child = new Grid { Children = { _emptyHistoryHint, histList } }
        };
        histFrame[!Border.BackgroundProperty] = histFrame.GetResourceObservable("SurfaceAltBrush").ToBinding();
        histFrame[!Border.BorderBrushProperty] = histFrame.GetResourceObservable("CardBorderBrush").ToBinding();

        var lTitle = UiHelpers.SectionTitle("İşlem Günlüğü");
        lTitle.Margin = new Thickness(0, 4, 0, 4);
        _logBox = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 11 };

        var rightGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,*") };
        Grid.SetRow(hTitle, 0); Grid.SetRow(histFrame, 1); Grid.SetRow(histActions, 2);
        Grid.SetRow(lTitle, 3); Grid.SetRow(_logBox, 4);
        rightGrid.Children.AddRange(new Control[] { hTitle, histFrame, histActions, lTitle, _logBox });

        var rightCard = UiHelpers.CreateCard(rightGrid, 16);
        rightCard.Margin = new Thickness(0);

        var grid = new Grid
        {
            Margin = new Thickness(0, 8, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("3*,6,2*")
        };
        grid.ColumnDefinitions[0].MinWidth = 420;
        grid.ColumnDefinitions[2].MinWidth = 300;
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };

        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(rightCard, 2);
        grid.Children.Add(leftCard);
        grid.Children.Add(splitter);
        grid.Children.Add(rightCard);

        var root = new Grid
        {
            Margin = new Thickness(14, 10, 14, 14),
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(grid, 1);
        root.Children.Add(topBar);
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
                    _history.Insert(0, string.IsNullOrEmpty(file) ? "Tamamlandı" : Path.GetFileName(file));
                    _emptyHistoryHint.IsVisible = false;
                    _btnSendCeremony.IsEnabled = true;
                    _btnSendBell.IsEnabled = true;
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

    private static (Border Pill, VectorIcon Icon, TextBlock Label) CreateStatusPill()
    {
        var icon = AppIcons.Create(AppIconKey.Info, 12);
        var lbl = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var pill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { icon, lbl }
            }
        };
        return (pill, icon, lbl);
    }

    private static void ApplyPillState(Border pill, VectorIcon icon, TextBlock lbl, string text, StatusBannerKind kind)
    {
        var (bgKey, fgKey, iconKey) = kind switch
        {
            StatusBannerKind.Success => ("SuccessSoftBrush", "SuccessBrush", AppIconKey.Check),
            StatusBannerKind.Warning => ("WarningSoftBrush", "WarningBrush", AppIconKey.Warning),
            _ => ("DangerSoftBrush", "DangerBrush", AppIconKey.Error)
        };
        lbl.Text = text;
        icon.IconKey = iconKey;
        pill[!Border.BackgroundProperty] = pill.GetResourceObservable(bgKey).ToBinding();
        pill[!Border.BorderBrushProperty] = pill.GetResourceObservable(fgKey).ToBinding();
        icon[!VectorIcon.IconBrushProperty] = icon.GetResourceObservable(fgKey).ToBinding();
        lbl[!TextBlock.ForegroundProperty] = lbl.GetResourceObservable(fgKey).ToBinding();
    }

    private void RefreshStatus()
    {
        bool hasYt = !string.IsNullOrEmpty(MediaDownloadEngine.LocateYtDlp());
        bool hasJs = !string.IsNullOrEmpty(MediaDownloadEngine.LocateJsRuntime(out var jsName));
        bool hasFf = !string.IsNullOrEmpty(MediaDownloadEngine.LocateFfmpeg());

        ApplyPillState(_pillYt, _icoYt, _lblYt, hasYt ? "yt-dlp Hazır" : "yt-dlp Eksik", hasYt ? StatusBannerKind.Success : StatusBannerKind.Error);
        ApplyPillState(_pillJs, _icoJs, _lblJs, hasJs ? $"{(jsName == "deno" ? "Deno" : "Node")} Hazır" : "JS Eksik", hasJs ? StatusBannerKind.Success : StatusBannerKind.Warning);
        ApplyPillState(_pillFf, _icoFf, _lblFf, hasFf ? "FFmpeg Hazır" : "FFmpeg Eksik", hasFf ? StatusBannerKind.Success : StatusBannerKind.Warning);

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
            var res = await MediaDownloadEngine.FetchInfoAsync(url);
            _infoLabel.Text = res.Ok
                ? $"{res.Title} ({res.Duration}) — {res.Uploader}"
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
        _downloadBtnIcon.IconKey = busy ? AppIconKey.Stop : AppIconKey.Download;
        _downloadBtnLabel.Text = busy ? "İndirmeyi Durdur" : "İndirmeyi Başlat";
        _btnDownload.Classes.Set("danger", busy);
        _btnDownload.Classes.Set("primary", !busy);
    }

    private bool _disposed;

    public void Dispose()
    {
        _disposed = true;
        _engine.Dispose();
        GC.SuppressFinalize(this);
    }
}
