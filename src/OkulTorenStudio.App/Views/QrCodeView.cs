using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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
    private readonly TextBox _fgBox = new() { Text = "#0F172A", Watermark = "Kod Rengi (#HEX)" };
    private readonly TextBox _bgBox = new() { Text = "#FFFFFF", Watermark = "Arka Plan (#HEX)" };
    private readonly ComboBox _wifiAuth;
    private readonly StackPanel _wifiPanel;
    private readonly Image _preview = new() { MaxWidth = 340, MaxHeight = 380, Stretch = Stretch.Uniform };
    private readonly TextBlock _metaLabel = new() { Classes = { "muted" }, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };

    // Center logo controls
    private readonly CheckBox _chkUseLogo = new() { Content = "QR kod ortasına logo yerleştir" };
    private readonly Slider _logoScaleSlider = new() { Minimum = 14, Maximum = 22, Value = 20 };
    private readonly TextBlock _logoStatusLabel = new() { Text = "Logo seçilmedi", Classes = { "muted" }, FontSize = 11.5 };

    private byte[]? _logoBytes;
    private string? _logoBase64;
    private Bitmap? _previewBitmap;
    private QrMatrix _currentQr = new();

    public QrCodeView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var btns = UiHelpers.MakeWrapRow(6, 4,
            UiHelpers.MakeButton("Aktif Tasarıma Ekle", "success", () =>
            {
                if (!_currentQr.IsValid) return;
                var (bytes, ratio) = GetActiveLogo();
                using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 640, 4, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text, bytes, ratio);
                SendQrToActiveDesign?.Invoke(ImageProcessor.EncodePng(bmp), string.IsNullOrWhiteSpace(_captionBox.Text) ? "QR Kod" : _captionBox.Text);
            }),
            UiHelpers.MakeButton("PNG İndir", "primary", () => _ = SavePngAsync()),
            UiHelpers.MakeButton("SVG İndir", null, () => _ = SaveSvgAsync()));

        var topBar = UiHelpers.CreateToolbar(UiHelpers.CreateResponsiveBar(
            new TextBlock { Text = "Hızlı QR Kod Oluşturucu", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center },
            btns));
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("370,*") };

        var left = new StackPanel { Spacing = 10 };
        left.Children.Add(UiHelpers.SectionTitle("QR KOD TÜRÜ VE İÇERİĞİ"));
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

        _plainBox = new TextBox { AcceptsReturn = true, Height = 80, Watermark = "Duyuru veya metin...", IsVisible = false };
        left.Children.Add(_plainBox);

        left.Children.Add(UiHelpers.SectionTitle("GÖRÜNÜM VE ALT BAŞLIK"));
        left.Children.Add(_captionBox);

        var colGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _fgBox.Margin = new Thickness(0, 0, 4, 0);
        _bgBox.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_fgBox, 0);
        Grid.SetColumn(_bgBox, 1);
        colGrid.Children.Add(_fgBox);
        colGrid.Children.Add(_bgBox);
        left.Children.Add(colGrid);

        left.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        left.Children.Add(UiHelpers.SectionTitle("ORTA LOGO (OKUL LOGOSU / ÖZEL)"));
        _chkUseLogo.IsCheckedChanged += (_, _) => Regenerate();
        left.Children.Add(_chkUseLogo);

        var logoBtns = UiHelpers.MakeWrapRow(6, 4,
            UiHelpers.MakeButton("Okul Profilinden Al", "primary", () => _ = LoadSchoolLogoAsync()),
            UiHelpers.MakeButton("Dosyadan Seç...", null, () => _ = PickCustomLogoAsync()),
            UiHelpers.MakeButton("Temizle", "danger", ClearLogo));
        left.Children.Add(logoBtns);

        var scaleRow = new DockPanel();
        var scaleValLbl = new TextBlock { Text = "%20", FontSize = 11.5, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(scaleValLbl, Dock.Right);
        scaleRow.Children.Add(scaleValLbl);
        scaleRow.Children.Add(new TextBlock { Text = "Logo Boyutu:", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });
        left.Children.Add(scaleRow);

        _logoScaleSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty)
            {
                scaleValLbl.Text = $"%{Math.Round(_logoScaleSlider.Value)}";
                Regenerate();
            }
        };
        left.Children.Add(_logoScaleSlider);
        left.Children.Add(_logoStatusLabel);

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Content = left }, 16);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        var right = new DockPanel();
        var rTitle = UiHelpers.SectionTitle("CANLI QR KOD ÖNİZLEME");
        rTitle.HorizontalAlignment = HorizontalAlignment.Center;
        DockPanel.SetDock(rTitle, Dock.Top);
        DockPanel.SetDock(_metaLabel, Dock.Bottom);
        right.Children.Add(rTitle);
        right.Children.Add(_metaLabel);
        right.Children.Add(_preview);

        var rightCard = UiHelpers.CreateCard(right, 20);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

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
            tb.TextChanged += (_, _) => Regenerate();
        _wifiAuth.SelectionChanged += (_, _) => Regenerate();

        Regenerate();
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
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Okul Logosu Yok", "Henüz Okul Profili bölümünden logo yüklenmemiş.");
            return;
        }
        try
        {
            _logoBytes = Convert.FromBase64String(profile.LogoBase64);
            _logoBase64 = profile.LogoBase64;
            _logoStatusLabel.Text = "Okul logosu yüklendi.";
            _chkUseLogo.IsChecked = true;
            Regenerate();
        }
        catch { }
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
        var payload = BuildPayload();
        _currentQr = QrCodeEncoder.EncodeText(string.IsNullOrEmpty(payload) ? " " : payload);
        if (_currentQr.IsValid)
        {
            var (logoBytes, ratio) = GetActiveLogo();
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 480, 4, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text, logoBytes, ratio);
            var nextBmp = UiHelpers.ToAvaloniaBitmap(bmp);
            var prev = _previewBitmap;
            _previewBitmap = nextBmp;
            _preview.Source = nextBmp;
            prev?.Dispose();
            _metaLabel.Text = $"ISO/IEC 18004 • Sürüm {_currentQr.Version} ({_currentQr.Size}×{_currentQr.Size} modül) • Hata Düzeltme: M";
        }
        else
        {
            _metaLabel.Text = "Metin QR kapasitesini aşıyor (en fazla ~210 bayt).";
        }
    }

    private async Task SavePngAsync()
    {
        if (!_currentQr.IsValid) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "QR Kodu PNG Kaydet", "qr_kod.png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        var (logoBytes, ratio) = GetActiveLogo();
        var fg = _fgBox.Text ?? "#0F172A";
        var bg = _bgBox.Text ?? "#FFFFFF";
        var cap = _captionBox.Text;
        var qr = _currentQr;
        var res = await Task.Run(() => (Ok: QrCodeEncoder.SavePng(qr, path, 1024, 4, fg, bg, cap, logoBytes, ratio, out var err), Err: err));
        if (!res.Ok && TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PNG Kaydetme Hatası", res.Err);
    }

    private async Task SaveSvgAsync()
    {
        if (!_currentQr.IsValid) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "QR Kodu SVG Kaydet", "qr_kod.svg", "svg", "SVG Vektör", "*.svg");
        if (string.IsNullOrEmpty(path)) return;
        var fg = _fgBox.Text ?? "#0F172A";
        var bg = _bgBox.Text ?? "#FFFFFF";
        string? b64 = _chkUseLogo.IsChecked == true ? _logoBase64 : null;
        double ratio = Math.Clamp(_logoScaleSlider.Value / 100.0, 0.14, 0.22);
        var qr = _currentQr;
        try
        {
            await Task.Run(() =>
            {
                var svg = QrCodeEncoder.RenderToSvg(qr, fg, bg, 4, b64, ratio);
                AtomicFileWriter.WriteTextAtomic(path, svg);
            });
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "SVG Kaydetme Hatası", ex.Message);
        }
    }

    public void Dispose()
    {
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
