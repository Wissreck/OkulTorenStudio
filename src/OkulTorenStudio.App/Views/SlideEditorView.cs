using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using OkulTorenStudio.Core.Tools;

namespace OkulTorenStudio.App.Views;

public class SlideEditorView : UserControl
{
    public string ProjectFilePath { get; set; } = string.Empty;
    public string BaseTabTitle { get; set; } = "Tasarım";
    public string RecoveryId { get; } = Guid.NewGuid().ToString("N")[..12];

    private bool _isModified;
    public bool IsModified
    {
        get => _isModified;
        set
        {
            if (_isModified == value) return;
            _isModified = value;
            ModifiedChanged?.Invoke(_isModified);
        }
    }

    public event Action<bool>? ModifiedChanged;
    public event Action? SaveProjectRequested;
    public event Action? SaveProjectAsRequested;
    public event Action<int>? StartPresentationRequested;

    private List<SlideData> _slides = new();
    private int _currentIndex = 0;
    private CanvasElementData? _selectedElement;
    private readonly Stack<List<SlideData>> _undoStack = new();
    private readonly Stack<List<SlideData>> _redoStack = new();

    private readonly ListBox _slideList;
    private readonly Image _canvasImage;
    private readonly Border _canvasHost;
    private readonly ComboBox _presetCombo;
    private readonly TextBox _propText;
    private readonly NumericUpDown _propFontSize;
    private readonly CheckBox _propBold;
    private readonly TextBox _propTextColor;
    private readonly TextBox _propFillColor;
    private readonly TextBox _notesBox;
    private readonly TextBlock _selectionLabel;

    private bool _syncingInspector;
    private bool _dragging;
    private Point _dragStartCanvas;
    private double _dragStartElX, _dragStartElY;

    public SlideEditorView(PagePreset initialPreset = PagePreset.Presentation_16_9)
    {
        var root = new DockPanel { Margin = new Thickness(10, 8, 10, 10) };

        // 1. TOP TOOLBAR
        var topRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        topRow.Children.Add(UiHelpers.MakeButton("Dosya Aç", "primary", () => _ = OpenExternalAsync()));
        topRow.Children.Add(UiHelpers.MakeButton("Kaydet", null, () => SaveProjectRequested?.Invoke()));
        topRow.Children.Add(UiHelpers.MakeButton("Farklı Kaydet", null, () => SaveProjectAsRequested?.Invoke()));

        var btnExport = UiHelpers.MakeButton("Dışa Aktar ▾");
        var exportMenu = new ContextMenu();
        var miPptx = new MenuItem { Header = "PowerPoint Sunumu (.pptx)" };
        miPptx.Click += (_, _) => _ = ExportPptxAsync();
        var miPdf = new MenuItem { Header = "PDF Belgesi (.pdf)" };
        miPdf.Click += (_, _) => _ = ExportPdfAsync();
        var miPng = new MenuItem { Header = "Aktif Sayfa PNG" };
        miPng.Click += (_, _) => _ = ExportPngAsync();
        exportMenu.ItemsSource = new[] { miPptx, miPdf, miPng };
        btnExport.Click += (_, _) => exportMenu.Open(btnExport);
        topRow.Children.Add(btnExport);

        var btnLayout = UiHelpers.MakeButton("Düzen ▾");
        var layoutMenu = new ContextMenu();
        (string Label, int Kind)[] layouts =
        {
            ("Kapak Slaytı", 1),
            ("Başlık ve İçerik", 2),
            ("İki Sütunlu Karşılaştırma", 3),
            ("Büyük Vurgu / Alıntı", 4),
            ("Boş Sayfa (Temizle)", 0)
        };
        layoutMenu.ItemsSource = layouts.Select(l =>
        {
            var mi = new MenuItem { Header = l.Label };
            mi.Click += (_, _) => ApplyLayout(l.Kind);
            return mi;
        }).ToList();
        btnLayout.Click += (_, _) => layoutMenu.Open(btnLayout);
        topRow.Children.Add(btnLayout);

        topRow.Children.Add(UiHelpers.MakeButton("Geri Al", null, Undo));
        topRow.Children.Add(UiHelpers.MakeButton("Yinele", null, Redo));

        _presetCombo = new ComboBox { Width = 175 };
        for (int i = 0; i <= (int)PagePreset.Social_Square; i++)
            _presetCombo.Items.Add(PagePresetHelper.GetDisplayName((PagePreset)i));
        _presetCombo.SelectedIndex = (int)initialPreset;
        _presetCombo.SelectionChanged += (_, _) => OnPresetChanged();
        topRow.Children.Add(_presetCombo);

        var topDock = new DockPanel();
        var btnStart = UiHelpers.MakeButton("▶ Sunumu Başlat (F5)", "success", () => StartPresentationRequested?.Invoke(_currentIndex));
        DockPanel.SetDock(btnStart, Dock.Right);
        topDock.Children.Add(btnStart);
        topDock.Children.Add(topRow);

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // 2. WORKSPACE GRID: Tool Rail | Slide List | Canvas | Inspector
        var workGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("124,185,*,280")
        };

        // 2A. Canva-Style Left Tool Rail
        var railStack = new StackPanel { Spacing = 6 };
        railStack.Children.Add(UiHelpers.SectionTitle("EKLE"));
        railStack.Children.Add(MakeRailBtn("T  Metin", InsertTextBox));
        railStack.Children.Add(MakeRailBtn("◆  Kutu", () => InsertShape(ShapeKind.RoundedRect)));
        railStack.Children.Add(MakeRailBtn("●  Daire", () => InsertShape(ShapeKind.Ellipse)));
        railStack.Children.Add(MakeRailBtn("▲  Üçgen", () => InsertShape(ShapeKind.Triangle)));
        railStack.Children.Add(MakeRailBtn("🖼  Görsel", () => _ = InsertImageAsync()));
        railStack.Children.Add(MakeRailBtn("◰  QR Kod", () => _ = InsertQrCodeAsync()));
        railStack.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        railStack.Children.Add(UiHelpers.SectionTitle("ÖĞE"));
        railStack.Children.Add(MakeRailBtn("Öne Al", () => ChangeZOrder(+1)));
        railStack.Children.Add(MakeRailBtn("Arkaya Al", () => ChangeZOrder(-1)));
        railStack.Children.Add(MakeRailBtn("Çoğalt", DuplicateSelectedElement));
        var btnDelEl = MakeRailBtn("Sil", DeleteSelectedElement);
        btnDelEl.Classes.Add("danger");
        railStack.Children.Add(btnDelEl);
        var railCard = UiHelpers.CreateCard(railStack, 8);
        Grid.SetColumn(railCard, 0);
        workGrid.Children.Add(railCard);

        // 2B. Slides Sidebar
        var slidesDock = new DockPanel();
        var sTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var btnNewSlide = UiHelpers.MakeButton("+ Yeni", "primary", AddNewSlide);
        DockPanel.SetDock(btnNewSlide, Dock.Right);
        sTop.Children.Add(btnNewSlide);
        sTop.Children.Add(UiHelpers.SectionTitle("SAYFALAR"));
        DockPanel.SetDock(sTop, Dock.Top);
        slidesDock.Children.Add(sTop);

        var sBot = new UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
        sBot.Children.Add(UiHelpers.MakeButton("Çoğalt", null, DuplicateCurrentSlide));
        sBot.Children.Add(UiHelpers.MakeButton("Sil", "danger", DeleteCurrentSlide));
        DockPanel.SetDock(sBot, Dock.Bottom);
        slidesDock.Children.Add(sBot);

        _slideList = new ListBox();
        _slideList.SelectionChanged += (_, _) =>
        {
            if (_slideList.SelectedIndex >= 0 && _slideList.SelectedIndex < _slides.Count)
            {
                _currentIndex = _slideList.SelectedIndex;
                _selectedElement = null;
                SyncInspector();
                RenderActiveCanvas();
            }
        };
        slidesDock.Children.Add(_slideList);
        var slidesCard = UiHelpers.CreateCard(slidesDock, 10);
        Grid.SetColumn(slidesCard, 1);
        workGrid.Children.Add(slidesCard);

        // 2C. Interactive Skia Canvas
        _canvasImage = new Image { Stretch = Stretch.Uniform };
        _canvasHost = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#CBD5E1")),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(18),
            Child = _canvasImage
        };

        // Right-click ContextMenu on canvas
        var ctxMenu = new ContextMenu();
        var cAddText = new MenuItem { Header = "Metin Kutusu Ekle" };
        cAddText.Click += (_, _) => InsertTextBox();
        var cAddRect = new MenuItem { Header = "Şekil Ekle (Yuvarlatılmış Kutu)" };
        cAddRect.Click += (_, _) => InsertShape(ShapeKind.RoundedRect);
        var cAddQr = new MenuItem { Header = "QR Kod Ekle..." };
        cAddQr.Click += (_, _) => _ = InsertQrCodeAsync();
        var cDup = new MenuItem { Header = "Seçili Öğeyi Çoğalt" };
        cDup.Click += (_, _) => DuplicateSelectedElement();
        var cDel = new MenuItem { Header = "Seçili Öğeyi Sil" };
        cDel.Click += (_, _) => DeleteSelectedElement();
        ctxMenu.ItemsSource = new Control[] { cAddText, cAddRect, cAddQr, new Separator(), cDup, cDel };
        _canvasHost.ContextMenu = ctxMenu;

        _canvasImage.PointerPressed += OnCanvasPointerPressed;
        _canvasImage.PointerMoved += OnCanvasPointerMoved;
        _canvasImage.PointerReleased += (_, _) => _dragging = false;

        Grid.SetColumn(_canvasHost, 2);
        workGrid.Children.Add(_canvasHost);

        // 2D. Right Inspector
        var inspStack = new StackPanel { Spacing = 8 };
        inspStack.Children.Add(UiHelpers.SectionTitle("SEÇİLİ ÖĞE ÖZELLİKLERİ"));
        _selectionLabel = new TextBlock { Text = "Bir öğeyi düzenlemek için tuvalden tıklayın.", Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        inspStack.Children.Add(_selectionLabel);

        _propText = new TextBox { AcceptsReturn = true, Height = 72, Watermark = "Metin içeriği" };
        _propText.TextChanged += (_, _) => ApplyInspectorToSelected();
        inspStack.Children.Add(new TextBlock { Text = "Metin:", FontSize = 12 });
        inspStack.Children.Add(_propText);

        var fontRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _propFontSize = new NumericUpDown { Minimum = 10, Maximum = 180, Value = 42, Width = 110 };
        _propFontSize.ValueChanged += (_, _) => ApplyInspectorToSelected();
        _propBold = new CheckBox { Content = "Kalın", VerticalAlignment = VerticalAlignment.Center };
        _propBold.IsCheckedChanged += (_, _) => ApplyInspectorToSelected();
        fontRow.Children.Add(_propFontSize);
        fontRow.Children.Add(_propBold);
        inspStack.Children.Add(fontRow);

        var colRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _propTextColor = new TextBox { Text = "#0F172A", Watermark = "Yazı #HEX" };
        _propTextColor.TextChanged += (_, _) => ApplyInspectorToSelected();
        _propFillColor = new TextBox { Text = "#00000000", Watermark = "Dolgu #HEX" };
        _propFillColor.TextChanged += (_, _) => ApplyInspectorToSelected();
        Grid.SetColumn(_propTextColor, 0);
        Grid.SetColumn(_propFillColor, 1);
        colRow.Children.Add(_propTextColor);
        colRow.Children.Add(_propFillColor);
        inspStack.Children.Add(new TextBlock { Text = "Yazı Rengi / Dolgu Rengi (#HEX):", FontSize = 12 });
        inspStack.Children.Add(colRow);

        inspStack.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        inspStack.Children.Add(UiHelpers.SectionTitle("ARKA PLAN PALETLERİ"));
        var palGrid = new UniformGrid { Columns = 4 };
        (string C1, string C2, bool Grad)[] palettes =
        {
            ("#FFFFFF", "#F8FAFC", false),
            ("#FEFCE8", "#FEF3C7", true),
            ("#0F172A", "#1E293B", true),
            ("#1D4ED8", "#3B82F6", true),
            ("#047857", "#10B981", true),
            ("#6D28D9", "#8B5CF6", true),
            ("#B45309", "#F59E0B", true),
            ("#111827", "#374151", true)
        };
        foreach (var pal in palettes)
        {
            var b = new Button
            {
                Background = new SolidColorBrush(Color.Parse(pal.C1)),
                Height = 26,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(6)
            };
            b.Click += (_, _) => ApplyBackground(pal.C1, pal.C2, pal.Grad, allSlides: false);
            palGrid.Children.Add(b);
        }
        inspStack.Children.Add(palGrid);
        inspStack.Children.Add(UiHelpers.MakeButton("Arka Planı Tüm Sayfalara Uygula", null, () =>
        {
            var bg = ActiveSlide.Background;
            PushUndo();
            foreach (var s in _slides) s.Background = bg.Clone();
            IsModified = true;
            RenderActiveCanvas();
        }));

        inspStack.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        inspStack.Children.Add(UiHelpers.SectionTitle("KONUŞMACI NOTLARI"));
        _notesBox = new TextBox { AcceptsReturn = true, Height = 85, Watermark = "Bu slayt için sunucu notları..." };
        _notesBox.TextChanged += (_, _) =>
        {
            if (_syncingInspector) return;
            ActiveSlide.SpeakerNotes = _notesBox.Text ?? string.Empty;
            IsModified = true;
        };
        inspStack.Children.Add(_notesBox);

        var inspCard = UiHelpers.CreateCard(new ScrollViewer { Content = inspStack }, 12);
        Grid.SetColumn(inspCard, 3);
        workGrid.Children.Add(inspCard);

        root.Children.Add(workGrid);
        Content = root;

        SetSlides(new List<SlideData> { SlideData.CreateBlank("Sayfa 1", initialPreset) }, markModified: false);
    }

    private SlideData ActiveSlide => _slides[Math.Clamp(_currentIndex, 0, _slides.Count - 1)];
    public int CurrentSlideIndex => _currentIndex;
    public PagePreset CurrentPagePreset => (PagePreset)Math.Clamp(_presetCombo.SelectedIndex, 0, (int)PagePreset.Social_Square);

    public List<SlideData> ExportSlides() => _slides.Select(s => s.Clone()).ToList();

    public void SetSlides(List<SlideData> slides, bool markModified = false)
    {
        _slides = slides.Count > 0 ? slides : new List<SlideData> { SlideData.CreateBlank() };
        _currentIndex = 0;
        _selectedElement = null;
        RebuildSlideList();
        SyncInspector();
        RenderActiveCanvas();
        IsModified = markModified;
    }

    public void InsertEditedPhoto(byte[] pngBytes, string name)
    {
        PushUndo();
        ActiveSlide.Elements.Add(new CanvasElementData
        {
            Name = name,
            Type = ElementType.Image,
            X = ActiveSlide.Width * 0.25,
            Y = ActiveSlide.Height * 0.2,
            Width = Math.Min(640, ActiveSlide.Width * 0.5),
            Height = Math.Min(480, ActiveSlide.Height * 0.5),
            ZIndex = NextZ(),
            ImageBase64 = Convert.ToBase64String(pngBytes)
        });
        IsModified = true;
        RenderActiveCanvas();
    }

    private Button MakeRailBtn(string label, Action onClick)
    {
        var b = UiHelpers.MakeButton(label, null, onClick);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Left;
        b.FontSize = 12;
        return b;
    }

    private double NextZ() => ActiveSlide.Elements.Count == 0 ? 1 : ActiveSlide.Elements.Max(e => e.ZIndex) + 1;

    private void PushUndo()
    {
        _undoStack.Push(_slides.Select(s => s.Clone()).ToList());
        _redoStack.Clear();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0) return;
        _redoStack.Push(_slides.Select(s => s.Clone()).ToList());
        _slides = _undoStack.Pop();
        _currentIndex = Math.Clamp(_currentIndex, 0, _slides.Count - 1);
        _selectedElement = null;
        RebuildSlideList();
        SyncInspector();
        RenderActiveCanvas();
        IsModified = true;
    }

    private void Redo()
    {
        if (_redoStack.Count == 0) return;
        _undoStack.Push(_slides.Select(s => s.Clone()).ToList());
        _slides = _redoStack.Pop();
        _currentIndex = Math.Clamp(_currentIndex, 0, _slides.Count - 1);
        _selectedElement = null;
        RebuildSlideList();
        SyncInspector();
        RenderActiveCanvas();
        IsModified = true;
    }

    private void RebuildSlideList()
    {
        var items = _slides.Select((s, i) => $"{i + 1}. {s.Title}").ToList();
        _slideList.ItemsSource = items;
        _slideList.SelectedIndex = _currentIndex;
    }

    private void RenderActiveCanvas()
    {
        using var bmp = SlideRenderer.RenderSlideToBitmap(ActiveSlide, 1280, (int)Math.Round(1280.0 * ActiveSlide.Height / Math.Max(1.0, ActiveSlide.Width)));
        if (_selectedElement is not null)
        {
            using var canvas = new SkiaSharp.SKCanvas(bmp);
            float sx = (float)(bmp.Width / Math.Max(1.0, ActiveSlide.Width));
            float sy = (float)(bmp.Height / Math.Max(1.0, ActiveSlide.Height));
            var r = new SkiaSharp.SKRect(
                (float)_selectedElement.X * sx,
                (float)_selectedElement.Y * sy,
                (float)(_selectedElement.X + _selectedElement.Width) * sx,
                (float)(_selectedElement.Y + _selectedElement.Height) * sy);
            using var p = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(0x25, 0x63, 0xEB), Style = SkiaSharp.SKPaintStyle.Stroke, StrokeWidth = 3f, IsAntialias = true };
            canvas.DrawRect(r, p);
        }
        _canvasImage.Source = UiHelpers.ToAvaloniaBitmap(bmp);
    }

    private void SyncInspector()
    {
        _syncingInspector = true;
        _notesBox.Text = ActiveSlide.SpeakerNotes;
        if (_selectedElement is null)
        {
            _selectionLabel.Text = "Bir öğeyi düzenlemek için tuvalden tıklayın.";
            _propText.Text = string.Empty;
            _propText.IsEnabled = false;
            _propFontSize.IsEnabled = false;
            _propBold.IsEnabled = false;
            _propTextColor.IsEnabled = false;
            _propFillColor.IsEnabled = false;
        }
        else
        {
            _selectionLabel.Text = $"Seçili: {_selectedElement.Name} ({_selectedElement.Type})";
            _propText.IsEnabled = true;
            _propFontSize.IsEnabled = true;
            _propBold.IsEnabled = true;
            _propTextColor.IsEnabled = true;
            _propFillColor.IsEnabled = true;
            _propText.Text = _selectedElement.Text;
            _propFontSize.Value = (decimal)Math.Clamp(_selectedElement.FontSize, 10, 180);
            _propBold.IsChecked = _selectedElement.Bold;
            _propTextColor.Text = _selectedElement.TextColor;
            _propFillColor.Text = _selectedElement.FillColor;
        }
        _syncingInspector = false;
    }

    private void ApplyInspectorToSelected()
    {
        if (_syncingInspector || _selectedElement is null) return;
        _selectedElement.Text = _propText.Text ?? string.Empty;
        _selectedElement.FontSize = (double)(_propFontSize.Value ?? 42);
        _selectedElement.Bold = _propBold.IsChecked ?? false;
        if (!string.IsNullOrWhiteSpace(_propTextColor.Text)) _selectedElement.TextColor = _propTextColor.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_propFillColor.Text)) _selectedElement.FillColor = _propFillColor.Text.Trim();
        IsModified = true;
        RenderActiveCanvas();
    }

    private (double X, double Y) MapPointerToSlide(Point pt)
    {
        var bounds = _canvasImage.Bounds;
        if (bounds.Width <= 1 || bounds.Height <= 1) return (0, 0);
        return (pt.X / bounds.Width * ActiveSlide.Width, pt.Y / bounds.Height * ActiveSlide.Height);
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var pt = e.GetPosition(_canvasImage);
        var (sx, sy) = MapPointerToSlide(pt);
        _selectedElement = ActiveSlide.Elements
            .OrderByDescending(el => el.ZIndex)
            .FirstOrDefault(el => sx >= el.X && sx <= el.X + el.Width && sy >= el.Y && sy <= el.Y + el.Height);

        if (_selectedElement is not null && e.GetCurrentPoint(_canvasImage).Properties.IsLeftButtonPressed)
        {
            PushUndo();
            _dragging = true;
            _dragStartCanvas = new Point(sx, sy);
            _dragStartElX = _selectedElement.X;
            _dragStartElY = _selectedElement.Y;
        }
        SyncInspector();
        RenderActiveCanvas();
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _selectedElement is null) return;
        var (sx, sy) = MapPointerToSlide(e.GetPosition(_canvasImage));
        _selectedElement.X = _dragStartElX + (sx - _dragStartCanvas.X);
        _selectedElement.Y = _dragStartElY + (sy - _dragStartCanvas.Y);
        IsModified = true;
        RenderActiveCanvas();
    }

    private void InsertTextBox()
    {
        PushUndo();
        var el = new CanvasElementData
        {
            Name = "Metin",
            Type = ElementType.Text,
            X = ActiveSlide.Width * 0.15,
            Y = ActiveSlide.Height * 0.32,
            Width = ActiveSlide.Width * 0.70,
            Height = 160,
            Text = "Metin eklemek için sağ panelden düzenleyin",
            FontSize = 48,
            Bold = true,
            ZIndex = NextZ()
        };
        ActiveSlide.Elements.Add(el);
        _selectedElement = el;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private void InsertShape(ShapeKind kind)
    {
        PushUndo();
        var el = new CanvasElementData
        {
            Name = PagePresetHelper.GetShapeDisplayName(kind),
            Type = ElementType.Shape,
            ShapeKind = kind,
            X = ActiveSlide.Width * 0.35,
            Y = ActiveSlide.Height * 0.32,
            Width = 340,
            Height = 220,
            FillColor = "#2563EB",
            StrokeColor = "#1D4ED8",
            StrokeWidth = 3,
            ZIndex = NextZ()
        };
        ActiveSlide.Elements.Add(el);
        _selectedElement = el;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private async Task InsertImageAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Görsel Seç", ("Görseller", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;
        InsertEditedPhoto(await File.ReadAllBytesAsync(path), Path.GetFileNameWithoutExtension(path));
    }

    private async Task InsertQrCodeAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var text = await UiHelpers.PromptTextAsync(owner, "QR Kod Ekle", "QR kod içeriği (URL, duyuru veya metin):", "https://www.meb.gov.tr");
        if (string.IsNullOrWhiteSpace(text)) return;
        var qr = QrCodeEncoder.EncodeText(text.Trim());
        if (!qr.IsValid) return;
        using var bmp = QrCodeEncoder.RenderToBitmap(qr, 480, 4);
        InsertEditedPhoto(Core.Photo.ImageProcessor.EncodePng(bmp), "QR Kod");
    }

    private void ChangeZOrder(int delta)
    {
        if (_selectedElement is null) return;
        PushUndo();
        _selectedElement.ZIndex += delta * 2;
        IsModified = true;
        RenderActiveCanvas();
    }

    private void DuplicateSelectedElement()
    {
        if (_selectedElement is null) return;
        PushUndo();
        var copy = _selectedElement.Clone();
        copy.Id = Guid.NewGuid().ToString("N")[..12];
        copy.X += 36;
        copy.Y += 36;
        copy.ZIndex = NextZ();
        ActiveSlide.Elements.Add(copy);
        _selectedElement = copy;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private void DeleteSelectedElement()
    {
        if (_selectedElement is null) return;
        PushUndo();
        ActiveSlide.Elements.Remove(_selectedElement);
        _selectedElement = null;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private void ApplyBackground(string c1, string c2, bool grad, bool allSlides)
    {
        PushUndo();
        var bg = new BackgroundStyle
        {
            Mode = grad ? BackgroundFillMode.LinearGradient : BackgroundFillMode.Solid,
            PrimaryColor = c1,
            SecondaryColor = c2
        };
        if (allSlides)
            foreach (var s in _slides) s.Background = bg.Clone();
        else
            ActiveSlide.Background = bg;
        IsModified = true;
        RenderActiveCanvas();
    }

    private void ApplyLayout(int kind)
    {
        PushUndo();
        var s = ActiveSlide;
        s.Elements.Clear();
        double w = s.Width, h = s.Height;
        if (kind == 1)
        {
            s.Elements.Add(new CanvasElementData { Name = "Ana Başlık", Type = ElementType.Text, X = w * 0.1, Y = h * 0.30, Width = w * 0.8, Height = h * 0.18, Text = "Sunum Başlığı", FontSize = 72, Bold = true, TextAlignment = "Center", ZIndex = 1 });
            s.Elements.Add(new CanvasElementData { Name = "Alt Başlık", Type = ElementType.Text, X = w * 0.16, Y = h * 0.52, Width = w * 0.68, Height = h * 0.12, Text = "Alt başlık, tarih veya konuşmacı bilgisi", FontSize = 34, TextColor = "#475569", TextAlignment = "Center", ZIndex = 2 });
        }
        else if (kind == 2)
        {
            s.Elements.Add(new CanvasElementData { Name = "Başlık", Type = ElementType.Text, X = w * 0.06, Y = h * 0.07, Width = w * 0.88, Height = h * 0.12, Text = "Slayt Başlığı", FontSize = 54, Bold = true, ZIndex = 1 });
            s.Elements.Add(new CanvasElementData { Name = "İçerik", Type = ElementType.Text, X = w * 0.06, Y = h * 0.23, Width = w * 0.88, Height = h * 0.68, Text = "• Birinci madde\n• İkinci madde\n• Üçüncü madde", FontSize = 32, TextColor = "#334155", ZIndex = 2 });
        }
        else if (kind == 3)
        {
            s.Elements.Add(new CanvasElementData { Name = "Başlık", Type = ElementType.Text, X = w * 0.06, Y = h * 0.07, Width = w * 0.88, Height = h * 0.12, Text = "İki Sütunlu Karşılaştırma", FontSize = 52, Bold = true, ZIndex = 1 });
            s.Elements.Add(new CanvasElementData { Name = "Sol Kutu", Type = ElementType.Shape, ShapeKind = ShapeKind.RoundedRect, X = w * 0.06, Y = h * 0.23, Width = w * 0.42, Height = h * 0.68, FillColor = "#F1F5F9", Text = "Birinci Bölüm", FontSize = 30, ZIndex = 2 });
            s.Elements.Add(new CanvasElementData { Name = "Sağ Kutu", Type = ElementType.Shape, ShapeKind = ShapeKind.RoundedRect, X = w * 0.52, Y = h * 0.23, Width = w * 0.42, Height = h * 0.68, FillColor = "#F1F5F9", Text = "İkinci Bölüm", FontSize = 30, ZIndex = 3 });
        }
        else if (kind == 4)
        {
            s.Elements.Add(new CanvasElementData { Name = "Vurgu", Type = ElementType.Text, X = w * 0.12, Y = h * 0.28, Width = w * 0.76, Height = h * 0.34, Text = "“Önemli bir söz veya ana mesajı burada öne çıkarın.”", FontSize = 54, Bold = true, TextAlignment = "Center", ZIndex = 1 });
        }
        _selectedElement = null;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private void OnPresetChanged()
    {
        if (_slides.Count == 0) return;
        var (w, h) = PagePresetHelper.GetDimensions(CurrentPagePreset);
        ActiveSlide.Width = w;
        ActiveSlide.Height = h;
        IsModified = true;
        RenderActiveCanvas();
    }

    private void AddNewSlide()
    {
        PushUndo();
        var s = SlideData.CreateBlank($"Sayfa {_slides.Count + 1}", CurrentPagePreset);
        _slides.Insert(_currentIndex + 1, s);
        _currentIndex++;
        _selectedElement = null;
        RebuildSlideList();
        SyncInspector();
        RenderActiveCanvas();
        IsModified = true;
    }

    private void DuplicateCurrentSlide()
    {
        PushUndo();
        var copy = ActiveSlide.Clone(newIds: true);
        copy.Title += " (Kopya)";
        _slides.Insert(_currentIndex + 1, copy);
        _currentIndex++;
        RebuildSlideList();
        RenderActiveCanvas();
        IsModified = true;
    }

    private void DeleteCurrentSlide()
    {
        if (_slides.Count <= 1) return;
        PushUndo();
        _slides.RemoveAt(_currentIndex);
        _currentIndex = Math.Clamp(_currentIndex, 0, _slides.Count - 1);
        _selectedElement = null;
        RebuildSlideList();
        SyncInspector();
        RenderActiveCanvas();
        IsModified = true;
    }

    private async Task OpenExternalAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Dosya Aç (PPTX / Görsel)",
            ("Sunum ve Görseller", new[] { "*.pptx", "*.png", "*.jpg", "*.jpeg", "*.bmp" }));
        if (string.IsNullOrEmpty(path)) return;
        if (path.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase))
        {
            if (PptxHandler.ImportPptx(path, out var imported, out var err))
                SetSlides(imported, markModified: false);
            else if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "PPTX Hatası", err);
        }
        else
        {
            InsertEditedPhoto(await File.ReadAllBytesAsync(path), Path.GetFileNameWithoutExtension(path));
        }
    }

    private async Task ExportPptxAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "PowerPoint Olarak Kaydet", "Sunum.pptx", "pptx", "PowerPoint Sunumu", "*.pptx");
        if (string.IsNullOrEmpty(path)) return;
        bool ok = PptxHandler.ExportPptx(_slides, path, out var err);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, ok ? "Başarılı" : "Hata", ok ? "PPTX dosyası kaydedildi." : err);
    }

    private async Task ExportPdfAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "PDF Olarak Dışa Aktar", "Sunum.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        SlideRenderer.ExportSlidesToPdf(_slides, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Başarılı", "PDF belgesi oluşturuldu.");
    }

    private async Task ExportPngAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Sayfayı PNG Olarak Kaydet", "Sayfa.png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        SlideRenderer.ExportSlideToPng(ActiveSlide, path, (int)ActiveSlide.Width, (int)ActiveSlide.Height);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Başarılı", "PNG görseli kaydedildi.");
    }
}

public class PresentationWindow : Window
{
    private readonly List<SlideData> _slides;
    private int _index;
    private readonly Image _img = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _hud = new() { Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(12, 6) };

    public PresentationWindow(List<SlideData> slides, int startIndex)
    {
        _slides = slides;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, slides.Count - 1));
        Title = "OkulTorenStudio — Canlı Sunum (ESC: Çıkış, ←/→: Gezin)";
        Background = Brushes.Black;
        WindowState = WindowState.FullScreen;

        var overlay = new Grid();
        overlay.Children.Add(_img);
        var hudBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(140, 15, 23, 42)),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16),
            Child = _hud
        };
        overlay.Children.Add(hudBar);
        Content = overlay;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key is Key.Right or Key.Space or Key.Enter or Key.PageDown) { if (_index + 1 < _slides.Count) { _index++; Render(); } }
            else if (e.Key is Key.Left or Key.Back or Key.PageUp) { if (_index > 0) { _index--; Render(); } }
        };
        PointerPressed += (_, _) => { if (_index + 1 < _slides.Count) { _index++; Render(); } };
        Render();
    }

    private void Render()
    {
        if (_slides.Count == 0) return;
        var s = _slides[_index];
        using var bmp = SlideRenderer.RenderSlideToBitmap(s, 1920, 1080);
        _img.Source = UiHelpers.ToAvaloniaBitmap(bmp);
        _hud.Text = $"Slayt {_index + 1} / {_slides.Count}   •   ←/→ Gezin   •   ESC Çıkış";
    }
}
