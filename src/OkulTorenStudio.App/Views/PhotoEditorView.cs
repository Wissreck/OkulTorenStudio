using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.IO;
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

    private readonly Border _fileInfoPill;
    private readonly TextBlock _fileInfoText = new() { FontSize = 11.5, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 };
    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;
    private readonly Button _btnReset;
    private readonly Button _btnSendDesign;
    private readonly Button _btnSavePng;
    private readonly ScrollViewer _controlsScroll;
    private readonly Border _emptyStateHost;

    private readonly Image _preview = new() { Stretch = Stretch.Uniform, IsVisible = false };
    private readonly Slider _sBright, _sContrast, _sSat, _sWarmth, _sTol;
    private readonly CheckBox _chkGray, _chkSepia, _chkBg;

    // Crop & Eyedropper controls
    private readonly ComboBox _cropRatioCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ToggleButton _btnCropSelect;
    private readonly TextBlock _cropInfoLabel = new() { Text = "Kırpma: Tam Görsel", FontSize = 11.5, Classes = { "muted" } };
    private readonly ToggleButton _btnPickColor;
    private readonly Border _pickedSwatch;
    private readonly TextBox _pickedHexBox = new() { Text = "#FFFFFF", IsReadOnly = true, Width = 92, FontSize = 12 };
    private readonly TextBlock _bgKeyModeLabel = new() { Text = "Arka Plan Anahtarı: Köşe Ortalaması", FontSize = 11.5, Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };

    private bool _syncing;
    private bool _draggingCrop;
    private double _dragStartNormX, _dragStartNormY;
    private double _activeCropL, _activeCropT, _activeCropR, _activeCropB;
    private bool _hasActiveDragRect;

    public PhotoEditorView()
    {
        _pickedSwatch = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };
        _pickedSwatch[!Border.BorderBrushProperty] = _pickedSwatch.GetResourceObservable("CardBorderBrush").ToBinding();

        _btnCropSelect = new ToggleButton
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    AppIcons.Create(AppIconKey.Crop, 14),
                    new TextBlock { Text = "Alan Seç", VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };

        _btnPickColor = new ToggleButton
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    AppIcons.Create(AppIconKey.Pipette, 14),
                    new TextBlock { Text = "Görselden Renk Seç", VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };

        // ─── Single-row Header Bar ───
        var headerIcon = AppIcons.Create(AppIconKey.Photo, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        _fileInfoPill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(9, 3),
            BorderThickness = new Thickness(1),
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center,
            Child = _fileInfoText
        };
        _fileInfoPill[!Border.BackgroundProperty] = _fileInfoPill.GetResourceObservable("SurfaceAltBrush").ToBinding();
        _fileInfoPill[!Border.BorderBrushProperty] = _fileInfoPill.GetResourceObservable("CardBorderBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Fotoğraf Editörü", Classes = { "h2" }, VerticalAlignment = VerticalAlignment.Center },
                _fileInfoPill
            }
        };

        _btnReset = UiHelpers.MakeIconButton(AppIconKey.Refresh, "Sıfırla", null, ResetAll, "Tüm düzenlemeleri sıfırla");
        _btnSendDesign = UiHelpers.MakeIconButton(AppIconKey.ExternalLink, "Tasarıma Ekle", "success", () =>
        {
            if (_source is null) return;
            using var full = ImageProcessor.ApplyAdjustments(_source, _adj);
            SendPhotoToActiveDesign?.Invoke(ImageProcessor.EncodePng(full), _fileName);
            ShowStatus("Fotoğraf aktif sunum/afiş tasarımına gönderildi.", StatusBannerKind.Success);
        }, "Düzenlenmiş fotoğrafı aktif tasarıma ekle");
        _btnSavePng = UiHelpers.MakeIconButton(AppIconKey.Save, "PNG Kaydet", "primary", () => _ = SavePngAsync(), "Tam çözünürlüklü PNG olarak kaydet");

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Fotoğraf Aç", "primary", () => _ = OpenPhotoAsync(), "Bilgisayardan fotoğraf seç"),
                _btnReset,
                _btnSendDesign,
                _btnSavePng
            }
        };

        var headerBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);

        (_statusBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner();
        _statusBanner.Margin = new Thickness(0, 8, 0, 0);
        _statusBanner.IsVisible = false;

        // ─── Left Tools Panel ───
        var ctrl = new StackPanel { Spacing = 8 };
        ctrl.Children.Add(UiHelpers.SectionTitle("Işık ve Renk"));
        _sBright = MakeSlider(ctrl, "Parlaklık", -100, 100, 0, signed: true);
        _sContrast = MakeSlider(ctrl, "Kontrast", -100, 100, 0, signed: true);
        _sSat = MakeSlider(ctrl, "Doygunluk", -100, 100, 0, signed: true);
        _sWarmth = MakeSlider(ctrl, "Sıcaklık", -100, 100, 0, signed: true);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("Kırpma ve Döndürme"));
        var rotRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*,6,*") };
        var bRot = UiHelpers.MakeIconButton(AppIconKey.RotateCw, "90°", "compact", () => { _adj.RotationDegrees = (_adj.RotationDegrees + 90) % 360; ResetCropOnly(); }, "Saat yönünde 90° döndür", 13);
        bRot.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bFlipH = UiHelpers.MakeIconButton(AppIconKey.FlipHorizontal, "Yatay", "compact", () => { _adj.FlipHorizontal = !_adj.FlipHorizontal; UpdatePreview(); }, "Yatay çevir", 13);
        bFlipH.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bFlipV = UiHelpers.MakeIconButton(AppIconKey.FlipVertical, "Dikey", "compact", () => { _adj.FlipVertical = !_adj.FlipVertical; UpdatePreview(); }, "Dikey çevir", 13);
        bFlipV.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(bRot, 0);
        Grid.SetColumn(bFlipH, 2);
        Grid.SetColumn(bFlipV, 4);
        rotRow.Children.Add(bRot);
        rotRow.Children.Add(bFlipH);
        rotRow.Children.Add(bFlipV);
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

        var cropBtns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var bResetCrop = UiHelpers.MakeButton("Kırpmayı Sıfırla", "compact", ResetCropOnly);
        bResetCrop.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(_btnCropSelect, 0);
        Grid.SetColumn(bResetCrop, 2);
        cropBtns.Children.Add(_btnCropSelect);
        cropBtns.Children.Add(bResetCrop);
        ctrl.Children.Add(cropBtns);
        ctrl.Children.Add(_cropInfoLabel);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("Filtre ve Arka Plan Silme"));
        _chkGray = new CheckBox { Content = "Siyah Beyaz (Grayscale)" };
        _chkSepia = new CheckBox { Content = "Sepya (Nostaljik)" };
        _chkGray.IsCheckedChanged += (_, _) => UpdatePreview();
        _chkSepia.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkGray);
        ctrl.Children.Add(_chkSepia);

        _chkBg = new CheckBox { Content = "Arka Planı Sil (Damalı Önizleme)" };
        _chkBg.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkBg);
        _sTol = MakeSlider(ctrl, "Arka Plan Hassasiyeti", 10, 120, 36, signed: false);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("Damlalık / Renk Seçici"));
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
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                _pickedSwatch,
                _pickedHexBox,
                UiHelpers.MakeIconButton(AppIconKey.Copy, "Kopyala", "compact", () => _ = CopyPickedHexAsync(), "Renk kodunu panoya kopyala", 13)
            }
        };
        ctrl.Children.Add(pickRow);

        var bgKeyBtns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var bSetKey = UiHelpers.MakeButton("Arka Plan Yap", "primary compact", () =>
        {
            _adj.CustomBgKeyColorHex = _pickedHexBox.Text;
            _bgKeyModeLabel.Text = $"Arka Plan Anahtarı: {_pickedHexBox.Text}";
            _syncing = true;
            _chkBg.IsChecked = true;
            _syncing = false;
            UpdatePreview();
        });
        bSetKey.HorizontalAlignment = HorizontalAlignment.Stretch;
        var bCornerKey = UiHelpers.MakeButton("Köşe Ortalaması", "compact", () =>
        {
            _adj.CustomBgKeyColorHex = null;
            _bgKeyModeLabel.Text = "Arka Plan Anahtarı: Köşe Ortalaması";
            UpdatePreview();
        });
        bCornerKey.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(bSetKey, 0);
        Grid.SetColumn(bCornerKey, 2);
        bgKeyBtns.Children.Add(bSetKey);
        bgKeyBtns.Children.Add(bCornerKey);
        ctrl.Children.Add(bgKeyBtns);
        ctrl.Children.Add(_bgKeyModeLabel);

        _controlsScroll = new ScrollViewer
        {
            Padding = new Thickness(0, 0, 4, 0),
            Content = ctrl
        };
        var leftCard = UiHelpers.CreateCard(_controlsScroll, 14);
        leftCard.Margin = new Thickness(0);

        // ─── Right Canvas / Empty State ───
        _preview.PointerPressed += OnPreviewPointerPressed;
        _preview.PointerMoved += OnPreviewPointerMoved;
        _preview.PointerReleased += OnPreviewPointerReleased;

        _emptyStateHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = UiHelpers.MakeEmptyState(
                AppIconKey.Photo,
                "Düzenlemeye Başlayın",
                "Işık, renk, kırpma veya arka plan temizleme yapmak için bilgisayardan bir fotoğraf açın.",
                "Fotoğraf Aç",
                () => _ = OpenPhotoAsync())
        };

        var previewHost = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            Child = new Grid
            {
                Children = { _emptyStateHost, _preview }
            }
        };
        previewHost[!Border.BackgroundProperty] = previewHost.GetResourceObservable("SurfaceAltBrush").ToBinding();
        previewHost[!Border.BorderBrushProperty] = previewHost.GetResourceObservable("CardBorderBrush").ToBinding();

        var grid = new Grid
        {
            Margin = new Thickness(0, 8, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("336,6,*")
        };
        grid.ColumnDefinitions[0].MinWidth = 280;
        grid.ColumnDefinitions[0].MaxWidth = 440;
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };

        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(previewHost, 2);
        grid.Children.Add(leftCard);
        grid.Children.Add(splitter);
        grid.Children.Add(previewHost);

        var root = new Grid
        {
            Margin = new Thickness(14, 10, 14, 14),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };
        Grid.SetRow(headerBar, 0);
        Grid.SetRow(_statusBanner, 1);
        Grid.SetRow(grid, 2);
        root.Children.Add(headerBar);
        root.Children.Add(_statusBanner);
        root.Children.Add(grid);

        Content = root;
        SyncLoadedState();
    }

    private void SyncLoadedState()
    {
        bool hasImage = _source is not null;
        _btnReset.IsEnabled = hasImage;
        _btnSendDesign.IsEnabled = hasImage;
        _btnSavePng.IsEnabled = hasImage;
        _controlsScroll.IsEnabled = hasImage;
        _preview.IsVisible = hasImage;
        _emptyStateHost.IsVisible = !hasImage;
        _fileInfoPill.IsVisible = hasImage;
    }

    private void ShowStatus(string message, StatusBannerKind kind)
    {
        _statusBanner.IsVisible = true;
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, message, kind, _statusIcon);
    }

    private Slider MakeSlider(StackPanel host, string label, double min, double max, double defaultVal, bool signed)
    {
        string FormatVal(double v)
        {
            int iv = (int)Math.Round(v);
            return signed && iv > 0 ? $"+{iv}" : $"{iv}";
        }

        var valText = new TextBlock
        {
            Text = FormatVal(defaultVal),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        valText[!TextBlock.ForegroundProperty] = valText.GetResourceObservable("AccentTextBrush").ToBinding();

        var s = new Slider { Minimum = min, Maximum = max, Value = defaultVal };
        var resetBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Refresh, $"{label} değerini sıfırla", () => s.Value = defaultVal, "ghost", 11, 20);

        var header = new DockPanel
        {
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { valText, resetBtn }
                }.Also(sp => DockPanel.SetDock(sp, Dock.Right)),
                new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        s.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty)
            {
                valText.Text = FormatVal(s.Value);
                if (!_syncing) UpdatePreview();
            }
        };

        host.Children.Add(new StackPanel { Spacing = 1, Children = { header, s } });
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
        var path = await UiHelpers.PickOpenFileAsync(this, "Fotoğraf Aç", ("Görseller", UiHelpers.ImagePatterns));
        if (string.IsNullOrEmpty(path)) return;
        var decoded = SKBitmap.Decode(path);
        if (decoded is null)
        {
            ShowStatus("Seçilen görsel dosyası okunamadı.", StatusBannerKind.Error);
            return;
        }

        _source?.Dispose();
        _previewSource?.Dispose();
        _source = decoded;
        _previewSource = ImageProcessor.CreatePreviewCopy(_source, 1200);
        _fileName = Path.GetFileNameWithoutExtension(path);
        _fileInfoText.Text = $"{Path.GetFileName(path)} • {_source.Width}×{_source.Height}";
        SyncLoadedState();
        ResetAll();
        ShowStatus("Fotoğraf yüklendi. Soldaki araçlarla düzenleyebilirsiniz.", StatusBannerKind.Info);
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
            ShowStatus($"Renk seçildi: {hex}", StatusBannerKind.Info);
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
        {
            await cb.SetTextAsync(_pickedHexBox.Text);
            ShowStatus($"Renk kodu panoya kopyalandı: {_pickedHexBox.Text}", StatusBannerKind.Success);
        }
    }

    private async Task SavePngAsync()
    {
        if (_source is null) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "PNG Olarak Kaydet", _fileName + ".png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        var src = _source;
        var adjSnapshot = CloneAdjustmentsForPreview(includeCrop: true);
        await Task.Run(() =>
        {
            using var fullOut = ImageProcessor.ApplyAdjustments(src, adjSnapshot);
            var bytes = ImageProcessor.EncodePng(fullOut);
            AtomicFileWriter.WriteWithTempFile(path, tmp => File.WriteAllBytes(tmp, bytes));
        });
        ShowStatus($"PNG kaydedildi: {Path.GetFileName(path)}", StatusBannerKind.Success);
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
        GC.SuppressFinalize(this);
    }
}
