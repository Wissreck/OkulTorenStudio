using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Photo;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class QrCodeView : UserControl, IDisposable
{
    public event Action<byte[], string>? SendQrToActiveDesign;

    private readonly ComboBox _modeCombo;
    private readonly TextBox _urlBox, _wifiSsid, _wifiPass, _plainBox;
    private readonly TextBox _captionBox = new() { Text = "Okul Web Sitesi", Watermark = "İsteğe bağlı alt başlık" };
    private readonly TextBox _fgBox = new() { Text = "#0F172A", Watermark = "#0F172A" };
    private readonly TextBox _bgBox = new() { Text = "#FFFFFF", Watermark = "#FFFFFF" };
    private readonly Border _fgSwatch, _bgSwatch;
    private readonly Slider _quietZoneSlider = new() { Minimum = 1, Maximum = 8, Value = 4, IsSnapToTickEnabled = true, TickFrequency = 1 };
    private readonly TextBlock _quietZoneLabel = new() { Text = "4 modül", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _wifiAuth;
    private readonly StackPanel _wifiPanel;
    private readonly Image _preview = new() { MaxWidth = 360, MaxHeight = 400, Stretch = Stretch.Uniform };
    private readonly TextBlock _metaLabel = new() { Classes = { "muted" }, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };

    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;
    private readonly Button _btnCopyImg, _btnSendDesign, _btnSavePng, _btnSaveSvg;

    // Center logo controls
    private readonly CheckBox _chkUseLogo = new() { Content = "QR kod ortasına logo yerleştir" };
    private readonly Slider _logoScaleSlider = new() { Minimum = 14, Maximum = 22, Value = 20 };
    private readonly TextBlock _logoStatusLabel = new() { Text = "Logo seçilmedi", Classes = { "muted" }, FontSize = 11.5 };

    private readonly DispatcherTimer _debounceTimer;
    private byte[]? _logoBytes;
    private string? _logoBase64;
    private Bitmap? _previewBitmap;
    private QrMatrix _currentQr = new();
    private bool _disposed;

    public QrCodeView()
    {
        _debounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _debounceTimer.Tick += (_, _) =>
        {
            _debounceTimer.Stop();
            Regenerate();
        };

        // ─── Single-row Header Bar ───
        var headerIcon = AppIcons.Create(AppIconKey.QrCode, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Hızlı QR Kod Oluşturucu", Classes = { "h2" }, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        _btnCopyImg = UiHelpers.MakeIconButton(AppIconKey.Copy, "Panoya Kopyala", null, () => _ = CopyImageToClipboardAsync(), "QR görselini panoya kopyala");
        _btnSendDesign = UiHelpers.MakeIconButton(AppIconKey.ExternalLink, "Tasarıma Ekle", "success", () =>
        {
            if (!_currentQr.IsValid) return;
            var (bytes, ratio) = GetActiveLogo();
            int qz = (int)Math.Round(_quietZoneSlider.Value);
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 640, qz, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text, bytes, ratio);
            SendQrToActiveDesign?.Invoke(ImageProcessor.EncodePng(bmp), string.IsNullOrWhiteSpace(_captionBox.Text) ? "QR Kod" : _captionBox.Text);
            ShowStatus("QR kod aktif tasarıma gönderildi.", StatusBannerKind.Success);
        }, "QR kodu aktif sunum/afiş tasarımına ekle");
        _btnSavePng = UiHelpers.MakeIconButton(AppIconKey.Download, "PNG İndir", "primary", () => _ = SavePngAsync(), "Yüksek çözünürlüklü PNG kaydet");
        _btnSaveSvg = UiHelpers.MakeIconButton(AppIconKey.FileText, "SVG İndir", null, () => _ = SaveSvgAsync(), "Vektör SVG olarak kaydet");

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _btnCopyImg, _btnSendDesign, _btnSavePng, _btnSaveSvg }
        };
        var topBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);

        (_statusBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner();
        _statusBanner.Margin = new Thickness(0, 8, 0, 0);
        _statusBanner.IsVisible = false;

        // ─── Left Panel ───
        var left = new StackPanel { Spacing = 8 };
        left.Children.Add(UiHelpers.SectionTitle("QR Kod Türü ve İçeriği"));
        _modeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _modeCombo.ItemsSource = new[] { "Web Adresi (URL / EBA / Okul Sitesi)", "Okul Wi-Fi Ağı", "Düz Metin / Duyuru" };
        _modeCombo.SelectedIndex = 0;
        left.Children.Add(_modeCombo);

        _urlBox = new TextBox { Text = "https://www.meb.gov.tr", Watermark = "https://..." };
        left.Children.Add(_urlBox);

        _wifiSsid = new TextBox { Watermark = "Wi-Fi Ağ Adı (SSID)" };
        _wifiPass = new TextBox { Watermark = "Wi-Fi Şifresi" };
        _wifiAuth = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = new[] { "WPA", "WEP", "nopass" }, SelectedIndex = 0 };
        _wifiPanel = new StackPanel { Spacing = 6, IsVisible = false, Children = { _wifiSsid, _wifiPass, _wifiAuth } };
        left.Children.Add(_wifiPanel);

        _plainBox = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 82, Watermark = "Duyuru veya metin...", IsVisible = false };
        left.Children.Add(_plainBox);

        left.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        left.Children.Add(UiHelpers.SectionTitle("Görünüm, Renk ve Kenar Boşluğu"));
        left.Children.Add(UiHelpers.MakeLabeled("Alt Başlık (isteğe bağlı)", _captionBox));

        _fgSwatch = CreateSwatch("#0F172A");
        _bgSwatch = CreateSwatch("#FFFFFF");

        var fgRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,6,*") };
        Grid.SetColumn(_fgSwatch, 0);
        Grid.SetColumn(_fgBox, 2);
        fgRow.Children.Add(_fgSwatch);
        fgRow.Children.Add(_fgBox);

        var bgRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,6,*") };
        Grid.SetColumn(_bgSwatch, 0);
        Grid.SetColumn(_bgBox, 2);
        bgRow.Children.Add(_bgSwatch);
        bgRow.Children.Add(_bgBox);

        var colGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        var fgField = UiHelpers.MakeLabeled("Kod Rengi", fgRow);
        var bgField = UiHelpers.MakeLabeled("Arka Plan", bgRow);
        Grid.SetColumn(fgField, 0);
        Grid.SetColumn(bgField, 2);
        colGrid.Children.Add(fgField);
        colGrid.Children.Add(bgField);
        left.Children.Add(colGrid);

        var presetsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        (string Name, string Fg, string Bg)[] colorPresets =
        {
            ("Klasik", "#0F172A", "#FFFFFF"),
            ("Lacivert", "#1E3A8A", "#FFFFFF"),
            ("Cumhuriyet", "#991B1B", "#FFFFFF"),
            ("Zümrüt", "#065F46", "#F0FDF4")
        };
        foreach (var (name, fg, bg) in colorPresets)
        {
            var dot = new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.Parse(fg)),
                VerticalAlignment = VerticalAlignment.Center
            };
            var chip = new Button
            {
                Padding = new Thickness(7, 3),
                MinHeight = 24,
                Margin = new Thickness(0, 0, 4, 3),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    Children = { dot, new TextBlock { Text = name, FontSize = 11, VerticalAlignment = VerticalAlignment.Center } }
                }
            };
            chip.Classes.Add("chip");
            chip.Click += (_, _) =>
            {
                _fgBox.Text = fg;
                _bgBox.Text = bg;
                UpdateSwatches();
                Regenerate();
            };
            presetsWrap.Children.Add(chip);
        }
        left.Children.Add(presetsWrap);

        var qzHeader = new DockPanel();
        DockPanel.SetDock(_quietZoneLabel, Dock.Right);
        qzHeader.Children.Add(_quietZoneLabel);
        qzHeader.Children.Add(new TextBlock { Text = "Kenar Boşluğu (Quiet Zone)", FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });
        left.Children.Add(qzHeader);
        _quietZoneSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty)
            {
                _quietZoneLabel.Text = $"{(int)Math.Round(_quietZoneSlider.Value)} modül";
                ScheduleRegenerate();
            }
        };
        left.Children.Add(_quietZoneSlider);

        left.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        left.Children.Add(UiHelpers.SectionTitle("Orta Logo (Okul Logosu / Özel)"));
        _chkUseLogo.IsCheckedChanged += (_, _) => Regenerate();
        left.Children.Add(_chkUseLogo);

        var logoBtns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*,6,*") };
        var bSchoolLogo = UiHelpers.MakeIconButton(AppIconKey.School, "Okul", "primary compact", () => _ = LoadSchoolLogoAsync(), "Okul profilindeki logoyu kullan", 13);
        bSchoolLogo.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bPickLogo = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Dosya", "compact", () => _ = PickCustomLogoAsync(), "Bilgisayardan özel logo seç", 13);
        bPickLogo.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bClearLogo = UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", ClearLogo, "Orta logoyu kaldır", 13);
        bClearLogo.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(bSchoolLogo, 0);
        Grid.SetColumn(bPickLogo, 2);
        Grid.SetColumn(bClearLogo, 4);
        logoBtns.Children.Add(bSchoolLogo);
        logoBtns.Children.Add(bPickLogo);
        logoBtns.Children.Add(bClearLogo);
        left.Children.Add(logoBtns);

        var scaleRow = new DockPanel();
        var scaleValLbl = new TextBlock { Text = "%20", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(scaleValLbl, Dock.Right);
        scaleRow.Children.Add(scaleValLbl);
        scaleRow.Children.Add(new TextBlock { Text = "Logo Boyutu", FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });
        left.Children.Add(scaleRow);

        _logoScaleSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty)
            {
                scaleValLbl.Text = $"%{Math.Round(_logoScaleSlider.Value)}";
                ScheduleRegenerate();
            }
        };
        left.Children.Add(_logoScaleSlider);
        left.Children.Add(_logoStatusLabel);

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Padding = new Thickness(0, 0, 4, 0), Content = left }, 14);
        leftCard.Margin = new Thickness(0);

        // ─── Right Preview Desk ───
        var previewFrame = new Border
        {
            Background = Brushes.White,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(44, 0, 0, 0)
            }),
            Child = _preview
        };
        previewFrame[!Border.BorderBrushProperty] = previewFrame.GetResourceObservable("CardBorderBrush").ToBinding();

        var rTitle = UiHelpers.SectionTitle("Canlı QR Kod Önizleme");
        rTitle.HorizontalAlignment = HorizontalAlignment.Center;
        rTitle.Margin = new Thickness(0, 0, 0, 12);

        var rightLayout = new DockPanel();
        DockPanel.SetDock(rTitle, Dock.Top);
        DockPanel.SetDock(_metaLabel, Dock.Bottom);
        _metaLabel.Margin = new Thickness(0, 12, 0, 0);
        rightLayout.Children.Add(rTitle);
        rightLayout.Children.Add(_metaLabel);
        rightLayout.Children.Add(previewFrame);

        var rightDesk = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20),
            Child = rightLayout
        };
        rightDesk[!Border.BackgroundProperty] = rightDesk.GetResourceObservable("SurfaceAltBrush").ToBinding();
        rightDesk[!Border.BorderBrushProperty] = rightDesk.GetResourceObservable("CardBorderBrush").ToBinding();

        var grid = new Grid
        {
            Margin = new Thickness(0, 8, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("380,6,*")
        };
        grid.ColumnDefinitions[0].MinWidth = 310;
        grid.ColumnDefinitions[0].MaxWidth = 480;
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };

        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(rightDesk, 2);
        grid.Children.Add(leftCard);
        grid.Children.Add(splitter);
        grid.Children.Add(rightDesk);

        var root = new Grid
        {
            Margin = new Thickness(14, 10, 14, 14),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(_statusBanner, 1);
        Grid.SetRow(grid, 2);
        root.Children.Add(topBar);
        root.Children.Add(_statusBanner);
        root.Children.Add(grid);
        Content = root;

        _modeCombo.SelectionChanged += (_, _) =>
        {
            _urlBox.IsVisible = _modeCombo.SelectedIndex == 0;
            _wifiPanel.IsVisible = _modeCombo.SelectedIndex == 1;
            _plainBox.IsVisible = _modeCombo.SelectedIndex == 2;
            Regenerate();
        };
        foreach (var tb in new[] { _urlBox, _wifiSsid, _wifiPass, _plainBox, _captionBox, _fgBox, _bgBox })
            tb.TextChanged += (_, _) => ScheduleRegenerate();
        _wifiAuth.SelectionChanged += (_, _) => Regenerate();

        Regenerate();
    }

    private static Border CreateSwatch(string hex)
    {
        var b = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.Parse(hex))
        };
        b[!Border.BorderBrushProperty] = b.GetResourceObservable("CardBorderBrush").ToBinding();
        return b;
    }

    private void UpdateSwatches()
    {
        if (Color.TryParse(_fgBox.Text?.Trim(), out var fg))
            _fgSwatch.Background = new SolidColorBrush(fg);
        if (Color.TryParse(_bgBox.Text?.Trim(), out var bg))
            _bgSwatch.Background = new SolidColorBrush(bg);
    }

    private void ShowStatus(string message, StatusBannerKind kind)
    {
        _statusBanner.IsVisible = true;
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, message, kind, _statusIcon);
    }

    private void ScheduleRegenerate()
    {
        if (_disposed) return;
        UpdateSwatches();
        _debounceTimer.Stop();
        _debounceTimer.Start();
    }

    private (byte[]? Bytes, double Ratio) GetActiveLogo()
    {
        if (_chkUseLogo.IsChecked != true || _logoBytes is null || _logoBytes.Length == 0)
            return (null, 0.20);
        return (_logoBytes, Math.Clamp(_logoScaleSlider.Value / 100.0, 0.14, 0.22));
    }

    private async Task LoadSchoolLogoAsync()
    {
        var profile = SchoolProfileStore.Load();
        if (string.IsNullOrWhiteSpace(profile.LogoBase64))
        {
            ShowStatus("Henüz Okul Profili bölümünden logo yüklenmemiş.", StatusBannerKind.Warning);
            return;
        }
        try
        {
            _logoBytes = Convert.FromBase64String(profile.LogoBase64);
            _logoBase64 = profile.LogoBase64;
            _logoStatusLabel.Text = "Okul logosu yüklendi.";
            _chkUseLogo.IsChecked = true;
            Regenerate();
            ShowStatus("Okul logosu QR merkezine eklendi.", StatusBannerKind.Success);
        }
        catch
        {
            ShowStatus("Okul logosu okunamadı.", StatusBannerKind.Error);
        }
        await Task.CompletedTask;
    }

    private async Task PickCustomLogoAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "QR Orta Logo Seç", ("Görseller", UiHelpers.BasicImagePatterns));
        if (string.IsNullOrEmpty(path)) return;
        _logoBytes = await File.ReadAllBytesAsync(path);
        _logoBase64 = Convert.ToBase64String(_logoBytes);
        _logoStatusLabel.Text = "Logo: " + Path.GetFileName(path);
        _chkUseLogo.IsChecked = true;
        Regenerate();
    }

    private void ClearLogo()
    {
        _logoBytes = null;
        _logoBase64 = null;
        _chkUseLogo.IsChecked = false;
        _logoStatusLabel.Text = "Logo seçilmedi";
        Regenerate();
    }

    private string BuildPayload() => _modeCombo.SelectedIndex switch
    {
        1 => QrCodeEncoder.BuildWifiPayload(
            _wifiSsid.Text ?? string.Empty,
            _wifiPass.Text ?? string.Empty,
            _wifiAuth.SelectedItem as string ?? "WPA"),
        2 => _plainBox.Text ?? string.Empty,
        _ => _urlBox.Text ?? string.Empty
    };

    private void Regenerate()
    {
        if (_disposed) return;
        UpdateSwatches();
        var payload = BuildPayload();
        _currentQr = QrCodeEncoder.EncodeText(string.IsNullOrEmpty(payload) ? " " : payload);
        bool valid = _currentQr.IsValid;
        _btnCopyImg.IsEnabled = valid;
        _btnSendDesign.IsEnabled = valid;
        _btnSavePng.IsEnabled = valid;
        _btnSaveSvg.IsEnabled = valid;

        if (valid)
        {
            var (logoBytes, ratio) = GetActiveLogo();
            int qz = (int)Math.Round(_quietZoneSlider.Value);
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 480, qz, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text, logoBytes, ratio);
            var nextBmp = UiHelpers.ToAvaloniaBitmap(bmp);
            var prev = _previewBitmap;
            _previewBitmap = nextBmp;
            _preview.Source = nextBmp;
            prev?.Dispose();
            _metaLabel.Text = $"ISO/IEC 18004 • Sürüm {_currentQr.Version} ({_currentQr.Size}×{_currentQr.Size} modül) • Kenar: {qz} • ECC: M";
        }
        else
        {
            _metaLabel.Text = "Metin QR kapasitesini aşıyor (en fazla ~210 bayt).";
            ShowStatus("Metin çok uzun; QR kod oluşturmak için kısaltın.", StatusBannerKind.Warning);
        }
    }

    private async Task CopyImageToClipboardAsync()
    {
        if (!_currentQr.IsValid) return;
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (cb is null)
        {
            ShowStatus("Panoya erişilemedi.", StatusBannerKind.Warning);
            return;
        }
        try
        {
            var (logoBytes, ratio) = GetActiveLogo();
            int qz = (int)Math.Round(_quietZoneSlider.Value);
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 640, qz, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text, logoBytes, ratio);
            var png = ImageProcessor.EncodePng(bmp);
            var data = new DataObject();
            data.Set("image/png", png);
            data.Set(DataFormats.Text, BuildPayload());
            await cb.SetDataObjectAsync(data);
            ShowStatus("QR görseli panoya kopyalandı.", StatusBannerKind.Success);
        }
        catch
        {
            await cb.SetTextAsync(BuildPayload());
            ShowStatus("Görsel kopyalanamadı; QR metni panoya kopyalandı.", StatusBannerKind.Info);
        }
    }

    private async Task SavePngAsync()
    {
        if (!_currentQr.IsValid) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "QR Kodu PNG Kaydet", "qr_kod.png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        var (logoBytes, ratio) = GetActiveLogo();
        int qz = (int)Math.Round(_quietZoneSlider.Value);
        var fg = _fgBox.Text ?? "#0F172A";
        var bg = _bgBox.Text ?? "#FFFFFF";
        var cap = _captionBox.Text;
        var qr = _currentQr;
        var res = await Task.Run(() => (Ok: QrCodeEncoder.SavePng(qr, path, 1024, qz, fg, bg, cap, logoBytes, ratio, out var err), Err: err));
        ShowStatus(res.Ok ? $"PNG kaydedildi: {Path.GetFileName(path)}" : res.Err, res.Ok ? StatusBannerKind.Success : StatusBannerKind.Error);
    }

    private async Task SaveSvgAsync()
    {
        if (!_currentQr.IsValid) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "QR Kodu SVG Kaydet", "qr_kod.svg", "svg", "SVG Vektör", "*.svg");
        if (string.IsNullOrEmpty(path)) return;
        int qz = (int)Math.Round(_quietZoneSlider.Value);
        var fg = _fgBox.Text ?? "#0F172A";
        var bg = _bgBox.Text ?? "#FFFFFF";
        string? b64 = _chkUseLogo.IsChecked == true ? _logoBase64 : null;
        double ratio = Math.Clamp(_logoScaleSlider.Value / 100.0, 0.14, 0.22);
        var qr = _currentQr;
        try
        {
            await Task.Run(() =>
            {
                var svg = QrCodeEncoder.RenderToSvg(qr, fg, bg, qz, b64, ratio);
                AtomicFileWriter.WriteTextAtomic(path, svg);
            });
            ShowStatus($"SVG kaydedildi: {Path.GetFileName(path)}", StatusBannerKind.Success);
        }
        catch (Exception ex)
        {
            ShowStatus($"SVG kaydetme hatası: {ex.Message}", StatusBannerKind.Error);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _debounceTimer.Stop();
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
