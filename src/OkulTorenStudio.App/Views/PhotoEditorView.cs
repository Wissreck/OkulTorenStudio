using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.Core.Photo;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class PhotoEditorView : UserControl, IDisposable
{
    public event Action<byte[], string>? SendPhotoToActiveDesign;

    private SKBitmap? _source;
    private SKBitmap? _previewSource;
    private SKBitmap? _processedPreview;
    private Bitmap? _previewBitmap;
    private string _fileName = "duzenlenen_foto";
    private readonly PhotoAdjustments _adj = new();

    private readonly Image _preview = new() { Stretch = Stretch.Uniform };
    private readonly Slider _sBright, _sContrast, _sSat, _sWarmth, _sTol;
    private readonly CheckBox _chkGray, _chkSepia, _chkBg;

    // Crop & Eyedropper controls
    private readonly ComboBox _cropRatioCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ToggleButton _btnCropSelect = new() { Content = "✂ Kırpma Alanı Seç" };
    private readonly TextBlock _cropInfoLabel = new() { Text = "Kırpma: Tam Görsel", FontSize = 11, Classes = { "muted" } };
    private readonly ToggleButton _btnPickColor = new() { Content = "💧 Görselden Renk Seç" };
    private readonly Border _pickedSwatch = new()
    {
        Width = 28,
        Height = 24,
        CornerRadius = new CornerRadius(5),
        BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
        BorderThickness = new Thickness(1),
        Background = Brushes.White
    };
    private readonly TextBox _pickedHexBox = new() { Text = "#FFFFFF", IsReadOnly = true, Width = 88, FontSize = 11.5 };
    private readonly TextBlock _bgKeyModeLabel = new() { Text = "Arka Plan Anahtarı: Köşe Ortalaması", FontSize = 11, Classes = { "muted" } };

    private bool _syncing;
    private bool _draggingCrop;
    private double _dragStartNormX, _dragStartNormY;
    private double _activeCropL, _activeCropT, _activeCropR, _activeCropB;
    private bool _hasActiveDragRect;

    public PhotoEditorView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        rightBtns.Children.Add(UiHelpers.MakeButton("Aktif Tasarıma Ekle", "success", () =>
        {
            if (_source is null) return;
            using var full = ImageProcessor.ApplyAdjustments(_source, _adj);
            SendPhotoToActiveDesign?.Invoke(ImageProcessor.EncodePng(full), _fileName);
        }));
        rightBtns.Children.Add(UiHelpers.MakeButton("PNG Kaydet", "primary", () => _ = SavePngAsync()));
        DockPanel.SetDock(rightBtns, Dock.Right);

        var leftBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        leftBtns.Children.Add(new TextBlock { Text = "Fotoğraf Editörü", FontSize = 16, FontWeight = FontWeight.ExtraBold, VerticalAlignment = VerticalAlignment.Center });
        leftBtns.Children.Add(UiHelpers.MakeButton("Fotoğraf Aç...", "primary", () => _ = OpenPhotoAsync()));
        leftBtns.Children.Add(UiHelpers.MakeButton("Sıfırla", null, ResetAll));

        topDock.Children.Add(rightBtns);
        topDock.Children.Add(leftBtns);
        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("330,*") };

        var ctrl = new StackPanel { Spacing = 8 };
        ctrl.Children.Add(UiHelpers.SectionTitle("IŞIK VE RENK"));
        _sBright = MakeSlider(ctrl, "Parlaklık", -100, 100, 0);
        _sContrast = MakeSlider(ctrl, "Kontrast", -100, 100, 0);
        _sSat = MakeSlider(ctrl, "Doygunluk", -100, 100, 0);
        _sWarmth = MakeSlider(ctrl, "Sıcaklık", -100, 100, 0);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("KIRPMA (CROP) VE DÖNDÜRME"));
        var rotRow = new UniformGrid { Columns = 3 };
        rotRow.Children.Add(UiHelpers.MakeButton("↻ 90°", null, () => { _adj.RotationDegrees = (_adj.RotationDegrees + 90) % 360; ResetCropOnly(); }));
        rotRow.Children.Add(UiHelpers.MakeButton("⇆ Yatay", null, () => { _adj.FlipHorizontal = !_adj.FlipHorizontal; UpdatePreview(); }));
        rotRow.Children.Add(UiHelpers.MakeButton("⇅ Dikey", null, () => { _adj.FlipVertical = !_adj.FlipVertical; UpdatePreview(); }));
        ctrl.Children.Add(rotRow);

        _cropRatioCombo.ItemsSource = new[] { "Serbest Kırpma", "1:1 (Kare)", "4:3", "16:9", "3:4 (Vesikalık / Dikey)" };
        _cropRatioCombo.SelectedIndex = 0;
        ctrl.Children.Add(_cropRatioCombo);

        _btnCropSelect.IsCheckedChanged += (_, _) =>
        {
            if (_btnCropSelect.IsChecked == true)
            {
                _btnPickColor.IsChecked = false;
                _activeCropL = _adj.CropLeft;
                _activeCropT = _adj.CropTop;
                _activeCropR = _adj.CropRight;
                _activeCropB = _adj.CropBottom;
                _hasActiveDragRect = true;
            }
            else
            {
                _hasActiveDragRect = false;
            }
            UpdatePreview();
        };

        var cropBtns = new UniformGrid { Columns = 2 };
        cropBtns.Children.Add(_btnCropSelect);
        cropBtns.Children.Add(UiHelpers.MakeButton("Kırpmayı Sıfırla", null, ResetCropOnly));
        ctrl.Children.Add(cropBtns);
        ctrl.Children.Add(_cropInfoLabel);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("FİLTRE VE ARKA PLAN SİLME"));
        _chkGray = new CheckBox { Content = "Siyah Beyaz (Grayscale)" };
        _chkSepia = new CheckBox { Content = "Sepya (Nostaljik)" };
        _chkGray.IsCheckedChanged += (_, _) => UpdatePreview();
        _chkSepia.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkGray);
        ctrl.Children.Add(_chkSepia);

        _chkBg = new CheckBox { Content = "Arka Planı Sil (Damalı Önizleme)" };
        _chkBg.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkBg);
        _sTol = MakeSlider(ctrl, "Arka Plan Hassasiyeti", 10, 120, 36);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("DAMLALIK / RENK SEÇİCİ"));
        _btnPickColor.HorizontalAlignment = HorizontalAlignment.Stretch;
        _btnPickColor.IsCheckedChanged += (_, _) =>
        {
            if (_btnPickColor.IsChecked == true && _btnCropSelect.IsChecked == true)
                _btnCropSelect.IsChecked = false;
        };
        ctrl.Children.Add(_btnPickColor);

        var pickRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                _pickedSwatch,
                _pickedHexBox,
                UiHelpers.MakeButton("Kopyala", null, () => _ = CopyPickedHexAsync())
            }
        };
        ctrl.Children.Add(pickRow);

        var bgKeyBtns = new UniformGrid { Columns = 2 };
        bgKeyBtns.Children.Add(UiHelpers.MakeButton("Arka Plan Rengi Yap", "primary", () =>
        {
            _adj.CustomBgKeyColorHex = _pickedHexBox.Text;
            _bgKeyModeLabel.Text = $"Arka Plan Anahtarı: {_pickedHexBox.Text}";
            _syncing = true;
            _chkBg.IsChecked = true;
            _syncing = false;
            UpdatePreview();
        }));
        bgKeyBtns.Children.Add(UiHelpers.MakeButton("Köşe Ortalaması", null, () =>
        {
            _adj.CustomBgKeyColorHex = null;
            _bgKeyModeLabel.Text = "Arka Plan Anahtarı: Köşe Ortalaması";
            UpdatePreview();
        }));
        ctrl.Children.Add(bgKeyBtns);
        ctrl.Children.Add(_bgKeyModeLabel);

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Content = ctrl }, 14);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        _preview.PointerPressed += OnPreviewPointerPressed;
        _preview.PointerMoved += OnPreviewPointerMoved;
        _preview.PointerReleased += OnPreviewPointerReleased;

        var previewHost = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F1F5F9")),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            Child = _preview
        };
        var rightCard = UiHelpers.CreateCard(previewHost, 12);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;
    }

    private Slider MakeSlider(StackPanel host, string label, double min, double max, double val)
    {
        host.Children.Add(new TextBlock { Text = label, FontSize = 11.5 });
        var s = new Slider { Minimum = min, Maximum = max, Value = val };
        s.PropertyChanged += (_, e) => { if (!_syncing && e.Property == Slider.ValueProperty) UpdatePreview(); };
        host.Children.Add(s);
        return s;
    }

    private void ResetCropOnly()
    {
        _adj.CropLeft = 0; _adj.CropTop = 0; _adj.CropRight = 1; _adj.CropBottom = 1;
        _hasActiveDragRect = false;
        _btnCropSelect.IsChecked = false;
        _cropInfoLabel.Text = "Kırpma: Tam Görsel";
        UpdatePreview();
    }

    private void ResetAll()
    {
        _syncing = true;
        _sBright.Value = 0; _sContrast.Value = 0; _sSat.Value = 0; _sWarmth.Value = 0; _sTol.Value = 36;
        _chkGray.IsChecked = false; _chkSepia.IsChecked = false; _chkBg.IsChecked = false;
        _adj.RotationDegrees = 0; _adj.FlipHorizontal = false; _adj.FlipVertical = false;
        _adj.CropLeft = 0; _adj.CropTop = 0; _adj.CropRight = 1; _adj.CropBottom = 1;
        _adj.CustomBgKeyColorHex = null;
        _bgKeyModeLabel.Text = "Arka Plan Anahtarı: Köşe Ortalaması";
        _cropInfoLabel.Text = "Kırpma: Tam Görsel";
        _btnCropSelect.IsChecked = false;
        _btnPickColor.IsChecked = false;
        _hasActiveDragRect = false;
        _syncing = false;
        UpdatePreview();
    }

    private async Task OpenPhotoAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Fotoğraf Aç", ("Görseller", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;
        var decoded = SKBitmap.Decode(path);
        if (decoded is null) return;

        _source?.Dispose();
        _previewSource?.Dispose();
        _source = decoded;
        _previewSource = ImageProcessor.CreatePreviewCopy(_source, 1200);
        _fileName = Path.GetFileNameWithoutExtension(path);
        ResetAll();
    }

    private PhotoAdjustments CloneAdjustmentsForPreview(bool includeCrop) => new()
    {
        Brightness = _adj.Brightness,
        Contrast = _adj.Contrast,
        Saturation = _adj.Saturation,
        Warmth = _adj.Warmth,
        Grayscale = _adj.Grayscale,
        Sepia = _adj.Sepia,
        RotationDegrees = _adj.RotationDegrees,
        FlipHorizontal = _adj.FlipHorizontal,
        FlipVertical = _adj.FlipVertical,
        RemoveBackground = _adj.RemoveBackground,
        BgTolerance = _adj.BgTolerance,
        CustomBgKeyColorHex = _adj.CustomBgKeyColorHex,
        CropLeft = includeCrop ? _adj.CropLeft : 0.0,
        CropTop = includeCrop ? _adj.CropTop : 0.0,
        CropRight = includeCrop ? _adj.CropRight : 1.0,
        CropBottom = includeCrop ? _adj.CropBottom : 1.0
    };

    private void UpdatePreview()
    {
        if (_previewSource is null || _syncing) return;
        _adj.Brightness = _sBright.Value;
        _adj.Contrast = _sContrast.Value;
        _adj.Saturation = _sSat.Value;
        _adj.Warmth = _sWarmth.Value;
        _adj.Grayscale = _chkGray.IsChecked ?? false;
        _adj.Sepia = _chkSepia.IsChecked ?? false;
        _adj.RemoveBackground = _chkBg.IsChecked ?? false;
        _adj.BgTolerance = (int)_sTol.Value;

        bool cropMode = _btnCropSelect.IsChecked == true;
        _processedPreview?.Dispose();
        _processedPreview = ImageProcessor.ApplyAdjustments(_previewSource, CloneAdjustmentsForPreview(includeCrop: !cropMode));

        using var checker = ImageProcessor.RenderWithCheckerboard(_processedPreview, 14);
        if (cropMode && _hasActiveDragRect)
        {
            using var canvas = new SKCanvas(checker);
            float l = (float)(Math.Min(_activeCropL, _activeCropR) * checker.Width);
            float t = (float)(Math.Min(_activeCropT, _activeCropB) * checker.Height);
            float r = (float)(Math.Max(_activeCropL, _activeCropR) * checker.Width);
            float b = (float)(Math.Max(_activeCropT, _activeCropB) * checker.Height);
            var cropRect = new SKRect(l, t, r, b);

            using var dim = new SKPaint { Color = new SKColor(0, 0, 0, 120), Style = SKPaintStyle.Fill };
            canvas.DrawRect(0, 0, checker.Width, cropRect.Top, dim);
            canvas.DrawRect(0, cropRect.Bottom, checker.Width, checker.Height - cropRect.Bottom, dim);
            canvas.DrawRect(0, cropRect.Top, cropRect.Left, cropRect.Height, dim);
            canvas.DrawRect(cropRect.Right, cropRect.Top, checker.Width - cropRect.Right, cropRect.Height, dim);

            using var border = new SKPaint { Color = new SKColor(0x25, 0x63, 0xEB), Style = SKPaintStyle.Stroke, StrokeWidth = 3f, IsAntialias = true };
            canvas.DrawRect(cropRect, border);
        }

        var nextBmp = UiHelpers.ToAvaloniaBitmap(checker);
        var prev = _previewBitmap;
        _previewBitmap = nextBmp;
        _preview.Source = nextBmp;
        prev?.Dispose();
    }

    private (double NormX, double NormY, int PixelX, int PixelY, bool Inside) MapPointerToBitmap(Point pt)
    {
        if (_processedPreview is null) return (0, 0, 0, 0, false);
        var b = _preview.Bounds;
        double bw = Math.Max(1.0, b.Width);
        double bh = Math.Max(1.0, b.Height);
        double iw = Math.Max(1.0, _processedPreview.Width);
        double ih = Math.Max(1.0, _processedPreview.Height);
        double scale = Math.Min(bw / iw, bh / ih);
        double dispW = iw * scale;
        double dispH = ih * scale;
        double offX = (bw - dispW) / 2.0;
        double offY = (bh - dispH) / 2.0;

        double nx = (pt.X - offX) / dispW;
        double ny = (pt.Y - offY) / dispH;
        bool inside = nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1;
        double cnx = Math.Clamp(nx, 0, 1);
        double cny = Math.Clamp(ny, 0, 1);
        int px = Math.Clamp((int)Math.Floor(cnx * (_processedPreview.Width - 1)), 0, Math.Max(0, _processedPreview.Width - 1));
        int py = Math.Clamp((int)Math.Floor(cny * (_processedPreview.Height - 1)), 0, Math.Max(0, _processedPreview.Height - 1));
        return (cnx, cny, px, py, inside);
    }

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_processedPreview is null || !e.GetCurrentPoint(_preview).Properties.IsLeftButtonPressed) return;
        var mapped = MapPointerToBitmap(e.GetPosition(_preview));

        if (_btnPickColor.IsChecked == true && mapped.Inside)
        {
            var c = _processedPreview.GetPixel(mapped.PixelX, mapped.PixelY);
            var hex = $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
            _pickedHexBox.Text = hex;
            _pickedSwatch.Background = new SolidColorBrush(Color.FromRgb(c.Red, c.Green, c.Blue));
            return;
        }

        if (_btnCropSelect.IsChecked == true)
        {
            _draggingCrop = true;
            _hasActiveDragRect = true;
            _dragStartNormX = mapped.NormX;
            _dragStartNormY = mapped.NormY;
            _activeCropL = mapped.NormX;
            _activeCropT = mapped.NormY;
            _activeCropR = mapped.NormX;
            _activeCropB = mapped.NormY;
            UpdatePreview();
        }
    }

    private void OnPreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_draggingCrop || _processedPreview is null) return;
        var mapped = MapPointerToBitmap(e.GetPosition(_preview));
        double nx = mapped.NormX;
        double ny = mapped.NormY;

        double? ratio = _cropRatioCombo.SelectedIndex switch
        {
            1 => 1.0,
            2 => 4.0 / 3.0,
            3 => 16.0 / 9.0,
            4 => 3.0 / 4.0,
            _ => null
        };

        if (ratio is { } targetRatio && _processedPreview.Width > 0 && _processedPreview.Height > 0)
        {
            double dxPx = (nx - _dragStartNormX) * _processedPreview.Width;
            double reqDyPx = Math.Abs(dxPx) / targetRatio;
            double signY = ny >= _dragStartNormY ? 1.0 : -1.0;
            ny = Math.Clamp(_dragStartNormY + signY * (reqDyPx / _processedPreview.Height), 0.0, 1.0);
        }

        _activeCropL = Math.Min(_dragStartNormX, nx);
        _activeCropR = Math.Max(_dragStartNormX, nx);
        _activeCropT = Math.Min(_dragStartNormY, ny);
        _activeCropB = Math.Max(_dragStartNormY, ny);
        UpdatePreview();
    }

    private void OnPreviewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_draggingCrop) return;
        _draggingCrop = false;

        double l = Math.Clamp(Math.Min(_activeCropL, _activeCropR), 0, 0.98);
        double t = Math.Clamp(Math.Min(_activeCropT, _activeCropB), 0, 0.98);
        double r = Math.Clamp(Math.Max(_activeCropL, _activeCropR), l + 0.02, 1.0);
        double b = Math.Clamp(Math.Max(_activeCropT, _activeCropB), t + 0.02, 1.0);

        if (r - l >= 0.03 && b - t >= 0.03)
        {
            _adj.CropLeft = l;
            _adj.CropTop = t;
            _adj.CropRight = r;
            _adj.CropBottom = b;
            _cropInfoLabel.Text = $"Kırpıldı: %{Math.Round((r - l) * 100)} × %{Math.Round((b - t) * 100)}";
        }
        _hasActiveDragRect = false;
        _btnCropSelect.IsChecked = false;
        UpdatePreview();
    }

    private async Task CopyPickedHexAsync()
    {
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (cb is not null && !string.IsNullOrWhiteSpace(_pickedHexBox.Text))
            await cb.SetTextAsync(_pickedHexBox.Text);
    }

    private async Task SavePngAsync()
    {
        if (_source is null) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "PNG Olarak Kaydet", _fileName + ".png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        using var fullOut = ImageProcessor.ApplyAdjustments(_source, _adj);
        await File.WriteAllBytesAsync(path, ImageProcessor.EncodePng(fullOut));
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Kaydedildi", "Fotoğraf tam çözünürlüklü PNG olarak kaydedildi.");
    }

    public void Dispose()
    {
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        _processedPreview?.Dispose();
        _processedPreview = null;
        _previewSource?.Dispose();
        _previewSource = null;
        _source?.Dispose();
        _source = null;
    }
}
