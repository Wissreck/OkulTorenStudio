using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class MediaDownloaderView : UserControl
{
    private readonly MediaDownloadEngine _engine = new();
    private readonly TextBlock _lblYt, _lblJs, _lblFf, _infoLabel, _progressLabel;
    private readonly Button _btnInstallYt, _btnInstallFf, _btnFetch, _btnDownload;
    private readonly TextBox _urlBox, _outDirBox, _logBox;
    private readonly ComboBox _formatCombo, _qualityCombo;
    private readonly ProgressBar _progressBar;
    private readonly ObservableCollection<string> _history = new();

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

        left.Children.Add(UiHelpers.SectionTitle("2. FORMAT, KALİTE VE KAYIT KLASÖRÜ"));

        var optGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("140,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto")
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
        AddRow(2, "Kayıt Klasörü:", dirRow);
        left.Children.Add(optGrid);

        _btnDownload = UiHelpers.MakeButton("⬇  İndirmeyi Başlat", "primary", () => StartOrCancel(fmts));
        _btnDownload.Height = 42;
        _btnDownload.HorizontalAlignment = HorizontalAlignment.Stretch;
        left.Children.Add(_btnDownload);

        _progressBar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 18, ShowProgressText = true };
        left.Children.Add(_progressBar);

        _progressLabel = new TextBlock { Text = "Hazır", Classes = { "muted" }, FontSize = 12 };
        left.Children.Add(_progressLabel);

        var leftCard = UiHelpers.CreateCard(left, 18);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        // Right Card: History + Log
        var rightGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,*") };
        var hTitle = UiHelpers.SectionTitle("İNDİRİLEN DOSYALAR");
        var histList = new ListBox { ItemsSource = _history };
        var lTitle = UiHelpers.SectionTitle("İŞLEM GÜNLÜĞÜ");
        _logBox = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = FontFamily.Parse("monospace"), FontSize = 11 };

        Grid.SetRow(hTitle, 0); Grid.SetRow(histList, 1);
        Grid.SetRow(lTitle, 2); Grid.SetRow(_logBox, 3);
        rightGrid.Children.AddRange(new Control[] { hTitle, histList, lTitle, _logBox });

        var rightCard = UiHelpers.CreateCard(rightGrid, 16);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;

        // Wire engine events to UI thread
        _engine.LogLine += line => Dispatcher.UIThread.Post(() =>
        {
            _logBox.Text = string.IsNullOrEmpty(_logBox.Text) ? line : _logBox.Text + "\n" + line;
            _logBox.CaretIndex = _logBox.Text.Length;
        });
        _engine.DownloadProgress += (pct, text) => Dispatcher.UIThread.Post(() =>
        {
            if (pct >= 0) { _progressBar.IsIndeterminate = false; _progressBar.Value = pct; }
            if (!string.IsNullOrEmpty(text)) _progressLabel.Text = text;
        });
        _engine.DownloadFinished += (ok, file, msg) => Dispatcher.UIThread.Post(async () =>
        {
            SetBusy(false);
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = ok ? 100 : 0;
            _progressLabel.Text = msg;
            if (ok)
                _history.Insert(0, "✓  " + (string.IsNullOrEmpty(file) ? "Tamamlandı" : Path.GetFileName(file)));
            else if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İndirme Durumu", msg);
        });
        _engine.ToolInstallFinished += (ok, tool, msg) => Dispatcher.UIThread.Post(async () =>
        {
            SetBusy(false);
            _progressBar.IsIndeterminate = false;
            _progressBar.Value = ok ? 100 : 0;
            _progressLabel.Text = msg;
            RefreshStatus();
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, tool, msg);
        });

        RefreshStatus();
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
        _infoLabel.Text = "Video bilgisi getiriliyor...";
        var res = await _engine.FetchInfoAsync(url);
        _btnFetch.IsEnabled = true;
        _infoLabel.Text = res.Ok
            ? $"✓ {res.Title} ({res.Duration}) — {res.Uploader}"
            : "Bilgi alınamadı: " + res.Error;
    }

    private void StartOrCancel(MediaDownloadFormat[] fmts)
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

        int[] heights = { 1080, 720, 480, 360 };
        var req = new MediaDownloadRequest
        {
            Url = url,
            OutputDir = (_outDirBox.Text ?? string.Empty).Trim(),
            Format = fmts[Math.Clamp(_formatCombo.SelectedIndex, 0, fmts.Length - 1)],
            MaxHeight = heights[Math.Clamp(_qualityCombo.SelectedIndex, 0, heights.Length - 1)]
        };

        _logBox.Text = string.Empty;
        SetBusy(true);
        _progressBar.Value = 0;
        _engine.StartDownload(req);
    }

    private void SetBusy(bool busy)
    {
        _urlBox.IsEnabled = !busy;
        _formatCombo.IsEnabled = !busy;
        _btnInstallYt.IsEnabled = !busy;
        _btnInstallFf.IsEnabled = !busy;
        _btnFetch.IsEnabled = !busy;
        _btnDownload.Content = busy ? "■  İndirmeyi Durdur" : "⬇  İndirmeyi Başlat";
        _btnDownload.Classes.Clear();
        _btnDownload.Classes.Add(busy ? "danger" : "primary");
    }

    private static void OpenPathInShell(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("xdg-open", path) { UseShellExecute = false });
        }
        catch { }
    }
}
