using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Photo;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class PhotoEditorView : UserControl
{
    public event Action<byte[], string>? SendPhotoToActiveDesign;

    private SKBitmap? _source;
    private SKBitmap? _processed;
    private string _fileName = "duzenlenen_foto";
    private readonly PhotoAdjustments _adj = new();

    private readonly Image _preview = new() { Stretch = Stretch.Uniform };
    private readonly Slider _sBright, _sContrast, _sSat, _sWarmth, _sTol;
    private readonly CheckBox _chkGray, _chkSepia, _chkBg;

    public PhotoEditorView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        var topDock = new DockPanel();
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        rightBtns.Children.Add(UiHelpers.MakeButton("Aktif Tasarıma Ekle", "success", () =>
        {
            if (_processed is not null)
                SendPhotoToActiveDesign?.Invoke(ImageProcessor.EncodePng(_processed), _fileName);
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

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("310,*") };

        var ctrl = new StackPanel { Spacing = 8 };
        ctrl.Children.Add(UiHelpers.SectionTitle("IŞIK VE RENK"));
        _sBright = MakeSlider(ctrl, "Parlaklık", -100, 100, 0);
        _sContrast = MakeSlider(ctrl, "Kontrast", -100, 100, 0);
        _sSat = MakeSlider(ctrl, "Doygunluk", -100, 100, 0);
        _sWarmth = MakeSlider(ctrl, "Sıcaklık", -100, 100, 0);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("FİLTRE VE DÖNDÜRME"));
        _chkGray = new CheckBox { Content = "Siyah Beyaz (Grayscale)" };
        _chkSepia = new CheckBox { Content = "Sepya (Nostaljik)" };
        _chkGray.IsCheckedChanged += (_, _) => UpdatePreview();
        _chkSepia.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkGray);
        ctrl.Children.Add(_chkSepia);

        var rotRow = new UniformGrid { Columns = 3 };
        rotRow.Children.Add(UiHelpers.MakeButton("↻ 90°", null, () => { _adj.RotationDegrees = (_adj.RotationDegrees + 90) % 360; UpdatePreview(); }));
        rotRow.Children.Add(UiHelpers.MakeButton("⇆ Yatay", null, () => { _adj.FlipHorizontal = !_adj.FlipHorizontal; UpdatePreview(); }));
        rotRow.Children.Add(UiHelpers.MakeButton("⇅ Dikey", null, () => { _adj.FlipVertical = !_adj.FlipVertical; UpdatePreview(); }));
        ctrl.Children.Add(rotRow);

        ctrl.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        ctrl.Children.Add(UiHelpers.SectionTitle("ŞEFFAF ARKA PLAN SİLME"));
        _chkBg = new CheckBox { Content = "Tek Tıkla Arka Planı Sil (Şeffaf PNG)" };
        _chkBg.IsCheckedChanged += (_, _) => UpdatePreview();
        ctrl.Children.Add(_chkBg);
        _sTol = MakeSlider(ctrl, "Hassasiyet", 10, 120, 36);

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Content = ctrl }, 14);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        var rightCard = UiHelpers.CreateCard(_preview, 16);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        root.Children.Add(grid);
        Content = root;
    }

    private Slider MakeSlider(StackPanel host, string label, double min, double max, double val)
    {
        host.Children.Add(new TextBlock { Text = label, FontSize = 12 });
        var s = new Slider { Minimum = min, Maximum = max, Value = val };
        s.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) UpdatePreview(); };
        host.Children.Add(s);
        return s;
    }

    private void ResetAll()
    {
        _sBright.Value = 0; _sContrast.Value = 0; _sSat.Value = 0; _sWarmth.Value = 0; _sTol.Value = 36;
        _chkGray.IsChecked = false; _chkSepia.IsChecked = false; _chkBg.IsChecked = false;
        _adj.RotationDegrees = 0; _adj.FlipHorizontal = false; _adj.FlipVertical = false;
        UpdatePreview();
    }

    private async Task OpenPhotoAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Fotoğraf Aç", ("Görseller", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;
        _source?.Dispose();
        _source = SKBitmap.Decode(path);
        _fileName = Path.GetFileNameWithoutExtension(path);
        ResetAll();
    }

    private void UpdatePreview()
    {
        if (_source is null) return;
        _adj.Brightness = _sBright.Value;
        _adj.Contrast = _sContrast.Value;
        _adj.Saturation = _sSat.Value;
        _adj.Warmth = _sWarmth.Value;
        _adj.Grayscale = _chkGray.IsChecked ?? false;
        _adj.Sepia = _chkSepia.IsChecked ?? false;
        _adj.RemoveBackground = _chkBg.IsChecked ?? false;
        _adj.BgTolerance = (int)_sTol.Value;

        _processed?.Dispose();
        _processed = ImageProcessor.ApplyAdjustments(_source, _adj);
        _preview.Source = UiHelpers.ToAvaloniaBitmap(_processed);
    }

    private async Task SavePngAsync()
    {
        if (_processed is null) return;
        var path = await UiHelpers.PickSaveFileAsync(this, "PNG Olarak Kaydet", _fileName + ".png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        await File.WriteAllBytesAsync(path, ImageProcessor.EncodePng(_processed));
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Kaydedildi", "Fotoğraf PNG olarak kaydedildi.");
    }
}
