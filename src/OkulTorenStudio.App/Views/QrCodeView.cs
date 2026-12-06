using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Photo;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class QrCodeView : UserControl
{
    public event Action<byte[], string>? SendQrToActiveDesign;

    private readonly ComboBox _modeCombo;
    private readonly TextBox _urlBox, _wifiSsid, _wifiPass, _plainBox, _captionBox, _fgBox, _bgBox;
    private readonly ComboBox _wifiAuth;
    private readonly StackPanel _wifiPanel;
    private readonly Image _preview = new() { MaxWidth = 340, MaxHeight = 380, Stretch = Stretch.Uniform };
    private readonly TextBlock _metaLabel = new() { Classes = { "muted" }, HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };

    private QrMatrix _currentQr = new();

    public QrCodeView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        btns.Children.Add(UiHelpers.MakeButton("Aktif Tasarıma Ekle", "success", () =>
        {
            if (!_currentQr.IsValid) return;
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 640, 4, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text);
            SendQrToActiveDesign?.Invoke(ImageProcessor.EncodePng(bmp), string.IsNullOrWhiteSpace(_captionBox.Text) ? "QR Kod" : _captionBox.Text);
        }));
        btns.Children.Add(UiHelpers.MakeButton("PNG İndir", "primary", () => _ = SavePngAsync()));
        btns.Children.Add(UiHelpers.MakeButton("SVG İndir", null, () => _ = SaveSvgAsync()));
        DockPanel.SetDock(btns, Dock.Right);
        topDock.Children.Add(btns);
        topDock.Children.Add(new TextBlock { Text = "Hızlı QR Kod Oluşturucu", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center });

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("380,*") };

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
        _captionBox = new TextBox { Text = "Okul Web Sitesi", Watermark = "İsteğe bağlı alt başlık" };
        left.Children.Add(_captionBox);

        var colGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _fgBox = new TextBox { Text = "#0F172A", Watermark = "Kod Rengi (#HEX)" };
        _bgBox = new TextBox { Text = "#FFFFFF", Watermark = "Arka Plan (#HEX)" };
        Grid.SetColumn(_fgBox, 0);
        Grid.SetColumn(_bgBox, 1);
        colGrid.Children.Add(_fgBox);
        colGrid.Children.Add(_bgBox);
        left.Children.Add(colGrid);

        var leftCard = UiHelpers.CreateCard(left, 16);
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

    private string BuildPayload() => _modeCombo.SelectedIndex switch
    {
        1 => $"WIFI:T:{_wifiAuth.SelectedItem ?? "WPA"};S:{_wifiSsid.Text};P:{_wifiPass.Text};;",
        2 => _plainBox.Text ?? string.Empty,
        _ => _urlBox.Text ?? string.Empty
    };

    private void Regenerate()
    {
        var payload = BuildPayload();
        _currentQr = QrCodeEncoder.EncodeText(string.IsNullOrEmpty(payload) ? " " : payload);
        if (_currentQr.IsValid)
        {
            using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 480, 4, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text);
            _preview.Source = UiHelpers.ToAvaloniaBitmap(bmp);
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
        using var bmp = QrCodeEncoder.RenderToBitmap(_currentQr, 1024, 4, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF", _captionBox.Text);
        await File.WriteAllBytesAsync(path, ImageProcessor.EncodePng(bmp));
    }

    private async Task SaveSvgAsync()
    {
        if (!_currentQr.IsValid) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "QR Kodu SVG Kaydet", "qr_kod.svg", "svg", "SVG Vektör", "*.svg");
        if (string.IsNullOrEmpty(path)) return;
        await File.WriteAllTextAsync(path, QrCodeEncoder.RenderToSvg(_currentQr, _fgBox.Text ?? "#0F172A", _bgBox.Text ?? "#FFFFFF"));
    }
}
