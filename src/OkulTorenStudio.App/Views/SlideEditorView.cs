using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using OkulTorenStudio.Core.Photo;
using OkulTorenStudio.Core.Tools;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class SlideEditorView : UserControl, IDisposable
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
    public event Action? SendToCeremonyConsoleRequested;

    private enum DragMode
    {
        None = 0,
        Move,
        HandleNW,
        HandleN,
        HandleNE,
        HandleE,
        HandleSE,
        HandleS,
        HandleSW,
        HandleW,
        Rotate
    }

    private List<SlideData> _slides = new();
    private int _currentIndex = 0;
    private CanvasElementData? _selectedElement;
    private readonly Stack<List<SlideData>> _undoStack = new();
    private readonly Stack<List<SlideData>> _redoStack = new();
    private Bitmap? _activeCanvasBitmap;

    // Layout & Viewport
    private readonly ListBox _slideList;
    private readonly Image _canvasImage;
    private readonly ScrollViewer _canvasScroll;
    private readonly Border _canvasHost;
    private readonly ComboBox _presetCombo;
    private readonly TextBlock _zoomLabel = new() { FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _coordsLabel = new() { FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };

    // Inspector controls
    private readonly TextBlock _selectionLabel;
    private readonly NumericUpDown _propX, _propY, _propW, _propH, _propRot, _propOpacity, _propStrokeW;
    private readonly CheckBox _propLocked;
    private readonly TextBox _propText;
    private readonly NumericUpDown _propFontSize;
    private readonly CheckBox _propBold, _propItalic, _propUnderline;
    private readonly ComboBox _propAlignCombo, _propShapeCombo;
    private readonly Border _shapeSection, _tableSection;
    private readonly TextBox _propTextColor, _propFillColor, _propStrokeColor;
    private readonly Slider _bgAngleSlider;
    private readonly TextBlock _bgAngleLabel = new() { Text = "135°", FontSize = 11, Classes = { "muted" } };
    private readonly TextBox _notesBox;

    private bool _syncingInspector;
    private DragMode _dragMode = DragMode.None;
    private Point _dragStartSlide;
    private double _dragStartElX, _dragStartElY, _dragStartElW, _dragStartElH, _dragStartRot;
    private readonly List<double> _snapGuidesX = new();
    private readonly List<double> _snapGuidesY = new();

    private bool _zoomFit = true;
    private double _manualZoom = 1.0;
    private bool _panning;
    private Point _panStartPtr;
    private Vector _panStartOffset;

    public SlideEditorView(PagePreset initialPreset = PagePreset.Presentation_16_9)
    {
        Focusable = true;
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

        var btnMebTemplates = UiHelpers.MakeButton("MEB Şablonları ▾", "primary");
        var tplMenu = new ContextMenu();
        tplMenu.ItemsSource = SlideTemplateLibrary.GetAvailableTemplates().Select(t =>
        {
            var mi = new MenuItem { Header = $"{t.Name} — {t.Description}" };
            mi.Click += (_, _) => LoadMebTemplate(t.Id);
            return mi;
        }).ToList();
        btnMebTemplates.Click += (_, _) => tplMenu.Open(btnMebTemplates);
        topRow.Children.Add(btnMebTemplates);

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
        var btnStage = UiHelpers.MakeButton("🎛 Sahne Masasında Aç", "primary", () => SendToCeremonyConsoleRequested?.Invoke());
        var rightActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { btnStage, btnStart }
        };
        DockPanel.SetDock(rightActions, Dock.Right);
        topDock.Children.Add(rightActions);
        topDock.Children.Add(topRow);

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // 2. WORKSPACE GRID: Tool Rail | Slide List | Canvas | Inspector
        var workGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("132,185,*,310")
        };

        // 2A. Canva-Style Left Tool Rail
        var railStack = new StackPanel { Spacing = 6 };
        railStack.Children.Add(UiHelpers.SectionTitle("EKLE"));
        railStack.Children.Add(MakeRailBtn("T  Metin", InsertTextBox));

        var btnShapes = MakeRailBtn("◆  Şekiller ▾", () => { });
        var shapeMenu = new ContextMenu();
        shapeMenu.ItemsSource = Enum.GetValues<ShapeKind>().Select(sk =>
        {
            var mi = new MenuItem { Header = PagePresetHelper.GetShapeDisplayName(sk) };
            mi.Click += (_, _) => InsertShape(sk);
            return mi;
        }).ToList();
        btnShapes.Click += (_, _) => shapeMenu.Open(btnShapes);
        railStack.Children.Add(btnShapes);

        railStack.Children.Add(MakeRailBtn("▦  Tablo (3×3)", InsertTable));
        railStack.Children.Add(MakeRailBtn("🖼  Görsel", () => _ = InsertImageAsync()));
        railStack.Children.Add(MakeRailBtn("🏫  Okul Logosu", () => _ = InsertSchoolLogoAsync()));
        railStack.Children.Add(MakeRailBtn("◰  QR Kod", () => _ = InsertQrCodeAsync()));

        railStack.Children.Add(new Separator { Margin = new Thickness(0, 6) });
        railStack.Children.Add(UiHelpers.SectionTitle("ÖĞE"));
        railStack.Children.Add(MakeRailBtn("Öne Al", () => ChangeZOrder(+1)));
        railStack.Children.Add(MakeRailBtn("Arkaya Al", () => ChangeZOrder(-1)));
        railStack.Children.Add(MakeRailBtn("Çoğalt", DuplicateSelectedElement));
        var btnDelEl = MakeRailBtn("Sil (Del)", DeleteSelectedElement);
        btnDelEl.Classes.Add("danger");
        railStack.Children.Add(btnDelEl);
        var railCard = UiHelpers.CreateCard(new ScrollViewer { Content = railStack }, 8);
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
                ApplyCanvasDisplaySize();
                SyncInspector();
                RenderActiveCanvas();
            }
        };
        slidesDock.Children.Add(_slideList);
        var slidesCard = UiHelpers.CreateCard(slidesDock, 10);
        Grid.SetColumn(slidesCard, 1);
        workGrid.Children.Add(slidesCard);

        // 2C. Interactive Zoomable / Pannable Skia Canvas
        var canvasArea = new DockPanel();

        var zoomBarDock = new DockPanel { Margin = new Thickness(4, 6, 4, 2) };
        var zoomBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                UiHelpers.MakeButton("-", null, () => StepZoom(-0.15)),
                _zoomLabel,
                UiHelpers.MakeButton("+", null, () => StepZoom(+0.15)),
                UiHelpers.MakeButton("Sığdır", null, ResetZoomFit)
            }
        };
        DockPanel.SetDock(zoomBtns, Dock.Right);
        zoomBarDock.Children.Add(zoomBtns);
        zoomBarDock.Children.Add(_coordsLabel);
        var zoomToolbar = UiHelpers.CreateToolbar(zoomBarDock);
        zoomToolbar.Margin = new Thickness(4, 6, 4, 4);
        DockPanel.SetDock(zoomToolbar, Dock.Bottom);
        canvasArea.Children.Add(zoomToolbar);

        _canvasImage = new Image
        {
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var canvasCenterGrid = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _canvasImage }
        };
        _canvasScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = canvasCenterGrid
        };
        _canvasScroll.SizeChanged += (_, _) => { if (_zoomFit) ApplyCanvasDisplaySize(); };

        _canvasHost = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#CBD5E1")),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(4),
            Child = _canvasScroll
        };

        var ctxMenu = new ContextMenu();
        var cAddText = new MenuItem { Header = "Metin Kutusu Ekle" };
        cAddText.Click += (_, _) => InsertTextBox();
        var cAddRect = new MenuItem { Header = "Şekil Ekle (Yuvarlatılmış Kutu)" };
        cAddRect.Click += (_, _) => InsertShape(ShapeKind.RoundedRect);
        var cAddTbl = new MenuItem { Header = "Tablo Ekle (3×3)" };
        cAddTbl.Click += (_, _) => InsertTable();
        var cAddQr = new MenuItem { Header = "QR Kod Ekle..." };
        cAddQr.Click += (_, _) => _ = InsertQrCodeAsync();
        var cDup = new MenuItem { Header = "Seçili Öğeyi Çoğalt" };
        cDup.Click += (_, _) => DuplicateSelectedElement();
        var cDel = new MenuItem { Header = "Seçili Öğeyi Sil" };
        cDel.Click += (_, _) => DeleteSelectedElement();
        ctxMenu.ItemsSource = new Control[] { cAddText, cAddRect, cAddTbl, cAddQr, new Separator(), cDup, cDel };
        _canvasHost.ContextMenu = ctxMenu;

        _canvasHost.PointerWheelChanged += OnCanvasWheelChanged;
        _canvasImage.PointerPressed += OnCanvasPointerPressed;
        _canvasImage.PointerMoved += OnCanvasPointerMoved;
        _canvasImage.PointerReleased += OnCanvasPointerReleased;

        canvasArea.Children.Add(_canvasHost);
        Grid.SetColumn(canvasArea, 2);
        workGrid.Children.Add(canvasArea);

        // 2D. Right Inspector
        var inspStack = new StackPanel { Spacing = 8 };
        inspStack.Children.Add(UiHelpers.SectionTitle("SEÇİLİ ÖĞE ÖZELLİKLERİ"));
        _selectionLabel = new TextBlock { Text = "Bir öğeyi düzenlemek için tuvalden tıklayın.", Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        inspStack.Children.Add(_selectionLabel);

        // Geometry grid (X, Y, W, H, Rotation, Opacity)
        var geomGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto")
        };
        _propX = MakeSmallSpin(-2000, 4000, 0);
        _propY = MakeSmallSpin(-2000, 4000, 0);
        _propRot = MakeSmallSpin(-360, 360, 0);
        _propW = MakeSmallSpin(20, 4000, 200);
        _propH = MakeSmallSpin(8, 4000, 100);
        _propOpacity = MakeSmallSpin(5, 100, 100);

        void AddGeomCell(int r, int c, string lbl, NumericUpDown spin)
        {
            var box = new StackPanel
            {
                Spacing = 1,
                Margin = new Thickness(c == 0 ? 0 : 2, 1, c == 2 ? 0 : 2, 2),
                Children = { new TextBlock { Text = lbl, FontSize = 10.5, Classes = { "muted" } }, spin }
            };
            Grid.SetRow(box, r);
            Grid.SetColumn(box, c);
            geomGrid.Children.Add(box);
        }
        AddGeomCell(0, 0, "X:", _propX);
        AddGeomCell(0, 1, "Y:", _propY);
        AddGeomCell(0, 2, "Açı (°):", _propRot);
        AddGeomCell(1, 0, "Genişlik:", _propW);
        AddGeomCell(1, 1, "Yükseklik:", _propH);
        AddGeomCell(1, 2, "Saydam %:", _propOpacity);
        inspStack.Children.Add(geomGrid);

        _propLocked = new CheckBox { Content = "Öğeyi Kilitle (Taşıma / Boyut Korumalı)", FontSize = 11.5 };
        _propLocked.IsCheckedChanged += (_, _) => ApplyInspectorToSelected();
        inspStack.Children.Add(_propLocked);

        _propText = new TextBox { AcceptsReturn = true, Height = 64, Watermark = "Metin içeriği" };
        _propText.TextChanged += (_, _) => ApplyInspectorToSelected();
        inspStack.Children.Add(new TextBlock { Text = "Metin:", FontSize = 11.5, Classes = { "muted" } });
        inspStack.Children.Add(_propText);

        var fontRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _propFontSize = new NumericUpDown { Minimum = 8, Maximum = 220, Value = 42, Width = 92, ShowButtonSpinner = false };
        _propFontSize.ValueChanged += (_, _) => ApplyInspectorToSelected();
        _propBold = new CheckBox { Content = "K", FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        _propItalic = new CheckBox { Content = "İ", FontStyle = FontStyle.Italic, VerticalAlignment = VerticalAlignment.Center };
        _propUnderline = new CheckBox { Content = "A", VerticalAlignment = VerticalAlignment.Center };
        _propBold.IsCheckedChanged += (_, _) => ApplyInspectorToSelected();
        _propItalic.IsCheckedChanged += (_, _) => ApplyInspectorToSelected();
        _propUnderline.IsCheckedChanged += (_, _) => ApplyInspectorToSelected();

        _propAlignCombo = new ComboBox { Width = 84 };
        _propAlignCombo.ItemsSource = new[] { "Sol", "Orta", "Sağ" };
        _propAlignCombo.SelectedIndex = 0;
        _propAlignCombo.SelectionChanged += (_, _) => ApplyInspectorToSelected();

        fontRow.Children.AddRange(new Control[] { _propFontSize, _propBold, _propItalic, _propUnderline, _propAlignCombo });
        inspStack.Children.Add(fontRow);

        // Shape switcher section
        _propShapeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _propShapeCombo.ItemsSource = Enum.GetValues<ShapeKind>().Select(PagePresetHelper.GetShapeDisplayName).ToList();
        _propShapeCombo.SelectedIndex = 0;
        _propShapeCombo.SelectionChanged += (_, _) => ApplyInspectorToSelected();
        _shapeSection = new Border
        {
            IsVisible = false,
            Child = new StackPanel
            {
                Spacing = 4,
                Children = { new TextBlock { Text = "Şekil Türü:", FontSize = 11.5, Classes = { "muted" } }, _propShapeCombo }
            }
        };
        inspStack.Children.Add(_shapeSection);

        // Table editor button section
        _tableSection = new Border
        {
            IsVisible = false,
            Child = UiHelpers.MakeButton("▦  Tablo Hücrelerini Düzenle...", "primary", () => _ = EditSelectedTableAsync())
        };
        inspStack.Children.Add(_tableSection);

        // Colors & Stroke
        var colGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto")
        };
        _propTextColor = new TextBox { Text = "#0F172A", Watermark = "Yazı #HEX", Margin = new Thickness(0, 0, 3, 4) };
        _propFillColor = new TextBox { Text = "#00000000", Watermark = "Dolgu #HEX", Margin = new Thickness(3, 0, 0, 4) };
        _propStrokeColor = new TextBox { Text = "#00000000", Watermark = "Kenar #HEX", Margin = new Thickness(0, 0, 3, 0) };
        _propStrokeW = MakeSmallSpin(0, 24, 0);
        _propTextColor.TextChanged += (_, _) => ApplyInspectorToSelected();
        _propFillColor.TextChanged += (_, _) => ApplyInspectorToSelected();
        _propStrokeColor.TextChanged += (_, _) => ApplyInspectorToSelected();

        var strokeWRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(3, 0, 0, 0),
            Children = { new TextBlock { Text = "Kalın:", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } }, _propStrokeW }
        };
        Grid.SetRow(_propTextColor, 0); Grid.SetColumn(_propTextColor, 0);
        Grid.SetRow(_propFillColor, 0); Grid.SetColumn(_propFillColor, 1);
        Grid.SetRow(_propStrokeColor, 1); Grid.SetColumn(_propStrokeColor, 0);
        Grid.SetRow(strokeWRow, 1); Grid.SetColumn(strokeWRow, 1);
        colGrid.Children.AddRange(new Control[] { _propTextColor, _propFillColor, _propStrokeColor, strokeWRow });
        inspStack.Children.Add(new TextBlock { Text = "Renkler (Yazı / Dolgu / Kenarlık):", FontSize = 11.5, Classes = { "muted" } });
        inspStack.Children.Add(colGrid);

        // Quick swatches for selected fill/text
        var swatchPanel = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in new[] { "#0F172A", "#FFFFFF", "#DC2626", "#2563EB", "#059669", "#D97706", "#7C3AED", "#00000000" })
        {
            string hCopy = hex;
            var sw = new Button
            {
                Width = 24, Height = 20,
                Margin = new Thickness(0, 2, 4, 2),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.Parse(hex == "#00000000" ? "#F1F5F9" : hex)),
                BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
                BorderThickness = new Thickness(1),
                Content = hex == "#00000000" ? "∅" : "",
                FontSize = 10,
                Padding = new Thickness(0)
            };
            sw.Click += (_, _) =>
            {
                if (_selectedElement is null) return;
                PushUndo();
                if (_selectedElement.Type == ElementType.Text)
                    _propTextColor.Text = hCopy == "#00000000" ? "#0F172A" : hCopy;
                else
                    _propFillColor.Text = hCopy;
            };
            swatchPanel.Children.Add(sw);
        }
        inspStack.Children.Add(swatchPanel);

        inspStack.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        inspStack.Children.Add(UiHelpers.SectionTitle("ARKA PLAN PALETLERİ VE AÇI"));
        var palGrid = new UniformGrid { Columns = 4 };
        (string C1, string C2, bool Grad)[] palettes =
        {
            ("#FFFFFF", "#F8FAFC", false),
            ("#FEFCE8", "#FEF3C7", true),
            ("#0F172A", "#1E293B", true),
            ("#1D4ED8", "#3B82F6", true),
            ("#047857", "#10B981", true),
            ("#991B1B", "#DC2626", true),
            ("#B45309", "#F59E0B", true),
            ("#111827", "#374151", true)
        };
        foreach (var pal in palettes)
        {
            var b = new Button
            {
                Background = new SolidColorBrush(Color.Parse(pal.C1)),
                Height = 24,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(5)
            };
            b.Click += (_, _) => ApplyBackground(pal.C1, pal.C2, pal.Grad, allSlides: false);
            palGrid.Children.Add(b);
        }
        inspStack.Children.Add(palGrid);

        var angHdr = new DockPanel();
        DockPanel.SetDock(_bgAngleLabel, Dock.Right);
        angHdr.Children.Add(_bgAngleLabel);
        angHdr.Children.Add(new TextBlock { Text = "Gradyan Açısı:", FontSize = 11.5, Classes = { "muted" } });
        inspStack.Children.Add(angHdr);

        _bgAngleSlider = new Slider { Minimum = 0, Maximum = 360, Value = 135 };
        _bgAngleSlider.PropertyChanged += (_, e) =>
        {
            if (_syncingInspector || e.Property != Slider.ValueProperty) return;
            double ang = Math.Round(_bgAngleSlider.Value);
            _bgAngleLabel.Text = $"{ang}°";
            ActiveSlide.Background.GradientAngle = ang;
            if (ActiveSlide.Background.Mode == BackgroundFillMode.LinearGradient)
            {
                IsModified = true;
                RenderActiveCanvas();
            }
        };
        inspStack.Children.Add(_bgAngleSlider);

        var bgImgRow = new UniformGrid { Columns = 2 };
        bgImgRow.Children.Add(UiHelpers.MakeButton("Arka Plan Görseli...", null, () => _ = PickBackgroundImageAsync()));
        bgImgRow.Children.Add(UiHelpers.MakeButton("Görseli Kaldır", null, ClearBackgroundImage));
        inspStack.Children.Add(bgImgRow);

        inspStack.Children.Add(UiHelpers.MakeButton("Arka Planı Tüm Sayfalara Uygula", null, () =>
        {
            var bg = ActiveSlide.Background;
            PushUndo();
            foreach (var s in _slides) s.Background = bg.Clone();
            IsModified = true;
            RenderActiveCanvas();
        }));

        inspStack.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        inspStack.Children.Add(UiHelpers.SectionTitle("KONUŞMACI NOTLARI"));
        _notesBox = new TextBox { AcceptsReturn = true, Height = 80, Watermark = "Bu slayt için sunucu notları..." };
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

        KeyDown += OnEditorKeyDown;

        SetSlides(new List<SlideData> { SlideData.CreateBlank("Sayfa 1", initialPreset) }, markModified: false);
    }

    private NumericUpDown MakeSmallSpin(decimal min, decimal max, decimal val)
    {
        var sp = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = val,
            ShowButtonSpinner = false,
            Padding = new Thickness(6, 4),
            FontSize = 11.5
        };
        sp.ValueChanged += (_, _) => ApplyInspectorToSelected();
        return sp;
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
        ApplyCanvasDisplaySize();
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
        ApplyCanvasDisplaySize();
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
        ApplyCanvasDisplaySize();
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

    private double GetEffectiveDisplayScale()
    {
        if (!_zoomFit) return _manualZoom;
        double vw = Math.Max(320, _canvasScroll.Bounds.Width - 36);
        double vh = Math.Max(220, _canvasScroll.Bounds.Height - 36);
        double sw = Math.Max(1.0, ActiveSlide.Width);
        double sh = Math.Max(1.0, ActiveSlide.Height);
        return Math.Clamp(Math.Min(vw / sw, vh / sh), 0.20, 2.0);
    }

    private void ApplyCanvasDisplaySize()
    {
        double scale = GetEffectiveDisplayScale();
        _canvasImage.Width = Math.Max(160, Math.Round(ActiveSlide.Width * scale));
        _canvasImage.Height = Math.Max(120, Math.Round(ActiveSlide.Height * scale));
        _zoomLabel.Text = _zoomFit ? $"Sığdır (%{Math.Round(scale * 100)})" : $"%{Math.Round(scale * 100)}";
    }

    private void StepZoom(double delta)
    {
        if (_zoomFit)
        {
            _manualZoom = GetEffectiveDisplayScale();
            _zoomFit = false;
        }
        _manualZoom = Math.Clamp(_manualZoom + delta, 0.25, 2.50);
        ApplyCanvasDisplaySize();
    }

    private void ResetZoomFit()
    {
        _zoomFit = true;
        ApplyCanvasDisplaySize();
    }

    private void RenderActiveCanvas()
    {
        double sw = Math.Max(1.0, ActiveSlide.Width);
        double sh = Math.Max(1.0, ActiveSlide.Height);
        int targetW = 1280;
        int targetH = Math.Max(100, (int)Math.Round(targetW * sh / sw));
        if (targetH > 1280)
        {
            targetH = 1280;
            targetW = Math.Max(100, (int)Math.Round(targetH * sw / sh));
        }

        using var bmp = SlideRenderer.RenderSlideToBitmap(ActiveSlide, targetW, targetH);
        using (var canvas = new SKCanvas(bmp))
        {
            float sx = (float)(bmp.Width / sw);
            float sy = (float)(bmp.Height / sh);

            // Smart snap guide lines
            if (_snapGuidesX.Count > 0 || _snapGuidesY.Count > 0)
            {
                using var guidePaint = new SKPaint
                {
                    Color = new SKColor(0xEC, 0x48, 0x99),
                    StrokeWidth = 1.8f,
                    IsAntialias = true,
                    PathEffect = SKPathEffect.CreateDash(new[] { 8f, 6f }, 0f)
                };
                foreach (var gx in _snapGuidesX.Distinct())
                    canvas.DrawLine((float)gx * sx, 0, (float)gx * sx, bmp.Height, guidePaint);
                foreach (var gy in _snapGuidesY.Distinct())
                    canvas.DrawLine(0, (float)gy * sy, bmp.Width, (float)gy * sy, guidePaint);
            }

            // Selected element frame + 8 resize handles + top rotation stem
            if (_selectedElement is { } sel)
            {
                canvas.Save();
                float left = (float)sel.X * sx;
                float top = (float)sel.Y * sy;
                float right = (float)(sel.X + sel.Width) * sx;
                float bottom = (float)(sel.Y + sel.Height) * sy;
                float midX = (left + right) * 0.5f;
                float midY = (top + bottom) * 0.5f;

                if (Math.Abs(sel.Rotation) > 0.01)
                    canvas.RotateDegrees((float)sel.Rotation, midX, midY);

                var boxColor = sel.Locked ? new SKColor(0x64, 0x74, 0x8B) : new SKColor(0x25, 0x63, 0xEB);
                using var framePaint = new SKPaint { Color = boxColor, Style = SKPaintStyle.Stroke, StrokeWidth = 2.5f, IsAntialias = true };
                canvas.DrawRect(new SKRect(left, top, right, bottom), framePaint);

                if (!sel.Locked)
                {
                    const float hs = 5.5f;
                    const float rotStem = 28f;
                    canvas.DrawLine(midX, top, midX, top - rotStem, framePaint);

                    using var handleFill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
                    using var handleStroke = new SKPaint { Color = boxColor, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };

                    canvas.DrawCircle(midX, top - rotStem, hs + 1f, handleFill);
                    canvas.DrawCircle(midX, top - rotStem, hs + 1f, handleStroke);

                    SKPoint[] pts =
                    {
                        new(left, top), new(midX, top), new(right, top),
                        new(right, midY), new(right, bottom), new(midX, bottom),
                        new(left, bottom), new(left, midY)
                    };
                    foreach (var pt in pts)
                    {
                        var hr = new SKRect(pt.X - hs, pt.Y - hs, pt.X + hs, pt.Y + hs);
                        canvas.DrawRect(hr, handleFill);
                        canvas.DrawRect(hr, handleStroke);
                    }
                }
                canvas.Restore();
            }
        }

        var nextBmp = UiHelpers.ToAvaloniaBitmap(bmp);
        var prevBmp = _activeCanvasBitmap;
        _activeCanvasBitmap = nextBmp;
        _canvasImage.Source = nextBmp;
        prevBmp?.Dispose();
    }

    private void SyncInspector()
    {
        _syncingInspector = true;
        _notesBox.Text = ActiveSlide.SpeakerNotes;
        _bgAngleSlider.Value = Math.Clamp(ActiveSlide.Background.GradientAngle, 0, 360);
        _bgAngleLabel.Text = $"{Math.Round(_bgAngleSlider.Value)}°";

        if (_selectedElement is null)
        {
            _selectionLabel.Text = "Bir öğeyi düzenlemek için tuvalden tıklayın.";
            _coordsLabel.Text = $"Tuval: {Math.Round(ActiveSlide.Width)} × {Math.Round(ActiveSlide.Height)} px";
            _shapeSection.IsVisible = false;
            _tableSection.IsVisible = false;
            _propText.Text = string.Empty;
            SetInspectorEnabled(false);
        }
        else
        {
            var el = _selectedElement;
            _selectionLabel.Text = $"Seçili: {el.Name} ({el.Type})";
            _coordsLabel.Text = $"X: {Math.Round(el.X)}  Y: {Math.Round(el.Y)}  •  {Math.Round(el.Width)} × {Math.Round(el.Height)}  •  {Math.Round(el.Rotation)}°";
            SetInspectorEnabled(true);

            _propX.Value = (decimal)Math.Clamp(Math.Round(el.X), -2000, 4000);
            _propY.Value = (decimal)Math.Clamp(Math.Round(el.Y), -2000, 4000);
            _propW.Value = (decimal)Math.Clamp(Math.Round(el.Width), 20, 4000);
            _propH.Value = (decimal)Math.Clamp(Math.Round(el.Height), 8, 4000);
            _propRot.Value = (decimal)Math.Clamp(Math.Round(el.Rotation), -360, 360);
            _propOpacity.Value = (decimal)Math.Clamp(Math.Round(el.Opacity * 100.0), 5, 100);
            _propLocked.IsChecked = el.Locked;

            _propText.Text = el.Text;
            _propFontSize.Value = (decimal)Math.Clamp(el.FontSize, 8, 220);
            _propBold.IsChecked = el.Bold;
            _propItalic.IsChecked = el.Italic;
            _propUnderline.IsChecked = el.Underline;
            _propAlignCombo.SelectedIndex = el.TextAlignment switch
            {
                "Center" => 1,
                "Right" => 2,
                _ => 0
            };

            _shapeSection.IsVisible = el.Type == ElementType.Shape;
            if (el.Type == ElementType.Shape)
                _propShapeCombo.SelectedIndex = Math.Clamp((int)el.ShapeKind, 0, Enum.GetValues<ShapeKind>().Length - 1);

            _tableSection.IsVisible = el.Type == ElementType.Table;

            _propTextColor.Text = el.TextColor;
            _propFillColor.Text = el.FillColor;
            _propStrokeColor.Text = el.StrokeColor;
            _propStrokeW.Value = (decimal)Math.Clamp(el.StrokeWidth, 0, 24);
        }
        _syncingInspector = false;
    }

    private void SetInspectorEnabled(bool enabled)
    {
        _propX.IsEnabled = enabled;
        _propY.IsEnabled = enabled;
        _propW.IsEnabled = enabled;
        _propH.IsEnabled = enabled;
        _propRot.IsEnabled = enabled;
        _propOpacity.IsEnabled = enabled;
        _propLocked.IsEnabled = enabled;
        _propText.IsEnabled = enabled;
        _propFontSize.IsEnabled = enabled;
        _propBold.IsEnabled = enabled;
        _propItalic.IsEnabled = enabled;
        _propUnderline.IsEnabled = enabled;
        _propAlignCombo.IsEnabled = enabled;
        _propShapeCombo.IsEnabled = enabled;
        _propTextColor.IsEnabled = enabled;
        _propFillColor.IsEnabled = enabled;
        _propStrokeColor.IsEnabled = enabled;
        _propStrokeW.IsEnabled = enabled;
    }

    private void ApplyInspectorToSelected()
    {
        if (_syncingInspector || _selectedElement is null) return;

        var el = _selectedElement;
        el.X = (double)(_propX.Value ?? (decimal)el.X);
        el.Y = (double)(_propY.Value ?? (decimal)el.Y);
        el.Width = Math.Max(20, (double)(_propW.Value ?? (decimal)el.Width));
        el.Height = Math.Max(8, (double)(_propH.Value ?? (decimal)el.Height));
        el.Rotation = (double)(_propRot.Value ?? (decimal)el.Rotation);
        el.Opacity = Math.Clamp((double)(_propOpacity.Value ?? 100) / 100.0, 0.05, 1.0);
        el.Locked = _propLocked.IsChecked ?? false;

        el.Text = _propText.Text ?? string.Empty;
        el.FontSize = (double)(_propFontSize.Value ?? 42);
        el.Bold = _propBold.IsChecked ?? false;
        el.Italic = _propItalic.IsChecked ?? false;
        el.Underline = _propUnderline.IsChecked ?? false;
        el.TextAlignment = _propAlignCombo.SelectedIndex switch
        {
            1 => "Center",
            2 => "Right",
            _ => "Left"
        };
        if (el.Type == ElementType.Shape && _propShapeCombo.SelectedIndex >= 0)
            el.ShapeKind = (ShapeKind)_propShapeCombo.SelectedIndex;

        if (!string.IsNullOrWhiteSpace(_propTextColor.Text)) el.TextColor = _propTextColor.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_propFillColor.Text)) el.FillColor = _propFillColor.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_propStrokeColor.Text)) el.StrokeColor = _propStrokeColor.Text.Trim();
        el.StrokeWidth = Math.Clamp((double)(_propStrokeW.Value ?? 0), 0, 24);

        _coordsLabel.Text = $"X: {Math.Round(el.X)}  Y: {Math.Round(el.Y)}  •  {Math.Round(el.Width)} × {Math.Round(el.Height)}  •  {Math.Round(el.Rotation)}°";
        IsModified = true;
        RenderActiveCanvas();
    }

    private (double X, double Y) MapPointerToSlide(Point pt)
    {
        var b = _canvasImage.Bounds;
        double bw = Math.Max(1.0, b.Width);
        double bh = Math.Max(1.0, b.Height);
        double sw = Math.Max(1.0, ActiveSlide.Width);
        double sh = Math.Max(1.0, ActiveSlide.Height);
        double scale = Math.Min(bw / sw, bh / sh);
        double dispW = sw * scale;
        double dispH = sh * scale;
        double offX = (bw - dispW) / 2.0;
        double offY = (bh - dispH) / 2.0;
        return ((pt.X - offX) / scale, (pt.Y - offY) / scale);
    }

    private static (double X, double Y) RotatePoint(double px, double py, double cx, double cy, double deg)
    {
        if (Math.Abs(deg) < 0.001) return (px, py);
        double rad = deg * Math.PI / 180.0;
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        double dx = px - cx, dy = py - cy;
        return (cx + dx * cos - dy * sin, cy + dx * sin + dy * cos);
    }

    private DragMode HitTestSelectedHandles(CanvasElementData el, double sx, double sy)
    {
        if (el.Locked) return DragMode.None;
        double cx = el.X + el.Width * 0.5;
        double cy = el.Y + el.Height * 0.5;
        var (lx, ly) = RotatePoint(sx, sy, cx, cy, -el.Rotation);

        double tol = Math.Max(16.0, ActiveSlide.Width / 85.0);
        double rotStem = Math.Max(36.0, ActiveSlide.Height / 22.0);
        if (Math.Abs(lx - cx) <= tol && Math.Abs(ly - (el.Y - rotStem)) <= tol)
            return DragMode.Rotate;

        double right = el.X + el.Width;
        double bot = el.Y + el.Height;

        bool Hit(double hx, double hy) => Math.Abs(lx - hx) <= tol && Math.Abs(ly - hy) <= tol;

        if (Hit(el.X, el.Y)) return DragMode.HandleNW;
        if (Hit(right, el.Y)) return DragMode.HandleNE;
        if (Hit(right, bot)) return DragMode.HandleSE;
        if (Hit(el.X, bot)) return DragMode.HandleSW;
        if (Hit(cx, el.Y)) return DragMode.HandleN;
        if (Hit(right, cy)) return DragMode.HandleE;
        if (Hit(cx, bot)) return DragMode.HandleS;
        if (Hit(el.X, cy)) return DragMode.HandleW;

        return DragMode.None;
    }

    private void OnCanvasWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            StepZoom(e.Delta.Y > 0 ? 0.10 : -0.10);
            e.Handled = true;
        }
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        Focus();
        var props = e.GetCurrentPoint(_canvasImage).Properties;
        if (props.IsMiddleButtonPressed)
        {
            _panning = true;
            _panStartPtr = e.GetPosition(_canvasScroll);
            _panStartOffset = _canvasScroll.Offset;
            return;
        }

        if (!props.IsLeftButtonPressed) return;

        var (sx, sy) = MapPointerToSlide(e.GetPosition(_canvasImage));
        _snapGuidesX.Clear();
        _snapGuidesY.Clear();

        if (_selectedElement is not null)
        {
            var handleMode = HitTestSelectedHandles(_selectedElement, sx, sy);
            if (handleMode != DragMode.None)
            {
                PushUndo();
                _dragMode = handleMode;
                _dragStartSlide = new Point(sx, sy);
                _dragStartElX = _selectedElement.X;
                _dragStartElY = _selectedElement.Y;
                _dragStartElW = _selectedElement.Width;
                _dragStartElH = _selectedElement.Height;
                _dragStartRot = _selectedElement.Rotation;
                return;
            }
        }

        _selectedElement = ActiveSlide.Elements
            .OrderByDescending(el => el.ZIndex)
            .FirstOrDefault(el =>
            {
                double cx = el.X + el.Width * 0.5;
                double cy = el.Y + el.Height * 0.5;
                var (lx, ly) = RotatePoint(sx, sy, cx, cy, -el.Rotation);
                double pad = el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Line ? 12.0 : 0.0;
                return lx >= el.X && lx <= el.X + el.Width && ly >= el.Y - pad && ly <= el.Y + el.Height + pad;
            });

        if (_selectedElement is { Locked: false } hit)
        {
            PushUndo();
            _dragMode = DragMode.Move;
            _dragStartSlide = new Point(sx, sy);
            _dragStartElX = hit.X;
            _dragStartElY = hit.Y;
            _dragStartElW = hit.Width;
            _dragStartElH = hit.Height;
            _dragStartRot = hit.Rotation;
        }
        else
        {
            _dragMode = DragMode.None;
        }

        SyncInspector();
        RenderActiveCanvas();
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_panning)
        {
            var cur = e.GetPosition(_canvasScroll);
            var delta = cur - _panStartPtr;
            _canvasScroll.Offset = new Vector(
                Math.Max(0, _panStartOffset.X - delta.X),
                Math.Max(0, _panStartOffset.Y - delta.Y));
            return;
        }

        if (_dragMode == DragMode.None || _selectedElement is null || _selectedElement.Locked) return;

        var el = _selectedElement;
        var (sx, sy) = MapPointerToSlide(e.GetPosition(_canvasImage));
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        _snapGuidesX.Clear();
        _snapGuidesY.Clear();

        if (_dragMode == DragMode.Move)
        {
            double nx = _dragStartElX + (sx - _dragStartSlide.X);
            double ny = _dragStartElY + (sy - _dragStartSlide.Y);

            if (!e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                (nx, ny) = ApplySmartSnap(el, nx, ny);
            }

            el.X = nx;
            el.Y = ny;
        }
        else if (_dragMode == DragMode.Rotate)
        {
            double cx = _dragStartElX + _dragStartElW * 0.5;
            double cy = _dragStartElY + _dragStartElH * 0.5;
            double ang = Math.Atan2(sy - cy, sx - cx) * 180.0 / Math.PI + 90.0;
            if (shift) ang = Math.Round(ang / 15.0) * 15.0;
            while (ang > 180) ang -= 360;
            while (ang <= -180) ang += 360;
            el.Rotation = Math.Round(ang, 1);
        }
        else
        {
            ApplyResizeDrag(el, sx, sy, shift);
        }

        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private (double X, double Y) ApplySmartSnap(CanvasElementData active, double nx, double ny)
    {
        double sw = ActiveSlide.Width;
        double sh = ActiveSlide.Height;
        double thresh = Math.Max(8.0, sw / 160.0);

        var targetsX = new List<double> { 0, sw * 0.05, sw * 0.5, sw * 0.95, sw };
        var targetsY = new List<double> { 0, sh * 0.05, sh * 0.5, sh * 0.95, sh };
        foreach (var other in ActiveSlide.Elements)
        {
            if (ReferenceEquals(other, active)) continue;
            targetsX.Add(other.X);
            targetsX.Add(other.X + other.Width * 0.5);
            targetsX.Add(other.X + other.Width);
            targetsY.Add(other.Y);
            targetsY.Add(other.Y + other.Height * 0.5);
            targetsY.Add(other.Y + other.Height);
        }

        double bestDx = thresh + 1;
        double snapAdjX = 0;
        double? guideX = null;
        double[] elPtsX = { nx, nx + active.Width * 0.5, nx + active.Width };
        foreach (double ep in elPtsX)
        {
            foreach (double tx in targetsX)
            {
                double diff = tx - ep;
                if (Math.Abs(diff) < bestDx)
                {
                    bestDx = Math.Abs(diff);
                    snapAdjX = diff;
                    guideX = tx;
                }
            }
        }
        if (guideX is { } gx && bestDx <= thresh)
        {
            nx += snapAdjX;
            _snapGuidesX.Add(gx);
        }

        double bestDy = thresh + 1;
        double snapAdjY = 0;
        double? guideY = null;
        double[] elPtsY = { ny, ny + active.Height * 0.5, ny + active.Height };
        foreach (double ep in elPtsY)
        {
            foreach (double ty in targetsY)
            {
                double diff = ty - ep;
                if (Math.Abs(diff) < bestDy)
                {
                    bestDy = Math.Abs(diff);
                    snapAdjY = diff;
                    guideY = ty;
                }
            }
        }
        if (guideY is { } gy && bestDy <= thresh)
        {
            ny += snapAdjY;
            _snapGuidesY.Add(gy);
        }

        return (nx, ny);
    }

    private void ApplyResizeDrag(CanvasElementData el, double sx, double sy, bool keepAspect)
    {
        double worldDx = sx - _dragStartSlide.X;
        double worldDy = sy - _dragStartSlide.Y;
        var (ldx, ldy) = RotatePoint(worldDx, worldDy, 0, 0, -_dragStartRot);

        double l = 0, t = 0, r = _dragStartElW, b = _dragStartElH;
        const double minW = 30.0;
        double minH = el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Line ? 8.0 : 20.0;

        bool modL = _dragMode is DragMode.HandleNW or DragMode.HandleW or DragMode.HandleSW;
        bool modR = _dragMode is DragMode.HandleNE or DragMode.HandleE or DragMode.HandleSE;
        bool modT = _dragMode is DragMode.HandleNW or DragMode.HandleN or DragMode.HandleNE;
        bool modB = _dragMode is DragMode.HandleSW or DragMode.HandleS or DragMode.HandleSE;

        if (modL) l = Math.Min(r - minW, ldx);
        if (modR) r = Math.Max(l + minW, _dragStartElW + ldx);
        if (modT) t = Math.Min(b - minH, ldy);
        if (modB) b = Math.Max(t + minH, _dragStartElH + ldy);

        double nw = r - l;
        double nh = b - t;
        if (keepAspect && (modL || modR) && (modT || modB) && _dragStartElW > 1 && _dragStartElH > 1)
        {
            double aspect = _dragStartElW / _dragStartElH;
            double candH = Math.Max(minH, nw / aspect);
            if (modT) t = b - candH; else b = t + candH;
            nh = candH;
        }

        // Shift center in rotated world space so opposite edges remain anchored
        double dCenterLocalX = (l + r) * 0.5 - _dragStartElW * 0.5;
        double dCenterLocalY = (t + b) * 0.5 - _dragStartElH * 0.5;
        var (dCenterWorldX, dCenterWorldY) = RotatePoint(dCenterLocalX, dCenterLocalY, 0, 0, _dragStartRot);

        double newCx = (_dragStartElX + _dragStartElW * 0.5) + dCenterWorldX;
        double newCy = (_dragStartElY + _dragStartElH * 0.5) + dCenterWorldY;

        el.X = newCx - nw * 0.5;
        el.Y = newCy - nh * 0.5;
        el.Width = nw;
        el.Height = nh;
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _panning = false;
        if (_dragMode != DragMode.None)
        {
            _dragMode = DragMode.None;
            _snapGuidesX.Clear();
            _snapGuidesY.Clear();
            RenderActiveCanvas();
        }
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
            return;

        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Undo();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Y && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            Redo();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.D && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            DuplicateSelectedElement();
            e.Handled = true;
            return;
        }

        if (_selectedElement is null) return;
        if (e.Key == Key.Delete)
        {
            DeleteSelectedElement();
            e.Handled = true;
            return;
        }

        if (!_selectedElement.Locked && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 20.0 : 5.0;
            PushUndo();
            if (e.Key == Key.Left) _selectedElement.X -= step;
            else if (e.Key == Key.Right) _selectedElement.X += step;
            else if (e.Key == Key.Up) _selectedElement.Y -= step;
            else if (e.Key == Key.Down) _selectedElement.Y += step;
            IsModified = true;
            SyncInspector();
            RenderActiveCanvas();
            e.Handled = true;
        }
    }

    private void LoadMebTemplate(string templateId)
    {
        PushUndo();
        var profile = SchoolProfileStore.Load();
        var deck = SlideTemplateLibrary.BuildTemplate(templateId, CurrentPagePreset, profile);
        SetSlides(deck, markModified: true);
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
            Width = kind == ShapeKind.Line ? ActiveSlide.Width * 0.45 : 340,
            Height = kind == ShapeKind.Line ? 24 : 220,
            FillColor = kind == ShapeKind.Line ? "#00000000" : "#2563EB",
            StrokeColor = "#1D4ED8",
            StrokeWidth = kind == ShapeKind.Line ? 6 : 3,
            TextColor = "#FFFFFF",
            TextAlignment = "Center",
            ZIndex = NextZ()
        };
        ActiveSlide.Elements.Add(el);
        _selectedElement = el;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private void InsertTable()
    {
        PushUndo();
        var el = new CanvasElementData
        {
            Name = "Tablo",
            Type = ElementType.Table,
            X = ActiveSlide.Width * 0.10,
            Y = ActiveSlide.Height * 0.25,
            Width = ActiveSlide.Width * 0.80,
            Height = ActiveSlide.Height * 0.45,
            FillColor = "#1E3A8A",
            StrokeColor = "#CBD5E1",
            StrokeWidth = 2,
            FontSize = 24,
            ZIndex = NextZ(),
            TableCells = new List<List<string>>
            {
                new() { "Saat", "Program Bölümü", "Görevli" },
                new() { "09:30", "Açılış ve Saygı Duruşu", "Tören Komisyonu" },
                new() { "09:45", "Günün Anlam ve Önemi", "Okul Müdürü" }
            }
        };
        ActiveSlide.Elements.Add(el);
        _selectedElement = el;
        IsModified = true;
        SyncInspector();
        RenderActiveCanvas();
    }

    private async Task EditSelectedTableAsync()
    {
        if (_selectedElement is not { Type: ElementType.Table } el) return;
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var rawText = string.Join("\n", el.TableCells.Select(r => string.Join(" ; ", r)));
        var box = new TextBox
        {
            Text = rawText,
            AcceptsReturn = true,
            Height = 220,
            TextWrapping = TextWrapping.NoWrap
        };

        var dlg = new Window
        {
            Title = "Tablo Hücrelerini Düzenle",
            Width = 540,
            Height = 335,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        bool saved = false;
        var okBtn = UiHelpers.MakeButton("Tabloya Uygula", "primary", () => { saved = true; dlg.Close(); });
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Her satır bir tablo satırıdır; sütunları ';' veya Tab ile ayırın (İlk satır başlıktır):", FontSize = 12, Classes = { "muted" } },
                box,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { cancelBtn, okBtn }
                }
            }
        };

        await dlg.ShowDialog(owner);
        if (!saved || string.IsNullOrWhiteSpace(box.Text)) return;

        var rows = box.Text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split(l.Contains('\t') ? '\t' : ';').Select(c => c.Trim()).ToList())
            .ToList();
        if (rows.Count == 0) return;

        PushUndo();
        el.TableCells = rows;
        IsModified = true;
        RenderActiveCanvas();
    }

    private async Task InsertImageAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Görsel Seç", ("Görseller", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;
        InsertEditedPhoto(await File.ReadAllBytesAsync(path), Path.GetFileNameWithoutExtension(path));
    }

    private async Task InsertSchoolLogoAsync()
    {
        var profile = SchoolProfileStore.Load();
        if (string.IsNullOrWhiteSpace(profile.LogoBase64))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Okul Logosu Bulunamadı", "Henüz okul logosu yüklenmemiş. 'Okul Profili ve Yedek' ekranından logo ekleyebilirsiniz.");
            return;
        }

        try
        {
            var bytes = Convert.FromBase64String(profile.LogoBase64);
            PushUndo();
            double sz = Math.Min(280, Math.Min(ActiveSlide.Width, ActiveSlide.Height) * 0.25);
            var el = new CanvasElementData
            {
                Name = "Okul Logosu",
                Type = ElementType.Image,
                X = (ActiveSlide.Width - sz) * 0.5,
                Y = ActiveSlide.Height * 0.08,
                Width = sz,
                Height = sz,
                ZIndex = NextZ(),
                ImageBase64 = profile.LogoBase64
            };
            using var _ = SKBitmap.Decode(bytes);
            ActiveSlide.Elements.Add(el);
            _selectedElement = el;
            IsModified = true;
            SyncInspector();
            RenderActiveCanvas();
        }
        catch { }
    }

    private async Task InsertQrCodeAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var text = await UiHelpers.PromptTextAsync(owner, "QR Kod Ekle", "QR kod içeriği (URL, duyuru veya metin):", "https://www.meb.gov.tr");
        if (string.IsNullOrWhiteSpace(text)) return;
        var qr = QrCodeEncoder.EncodeText(text.Trim());
        if (!qr.IsValid) return;
        using var bmp = QrCodeEncoder.RenderToBitmap(qr, 480, 4);
        InsertEditedPhoto(ImageProcessor.EncodePng(bmp), "QR Kod");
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
            SecondaryColor = c2,
            GradientAngle = _bgAngleSlider.Value
        };
        if (allSlides)
            foreach (var s in _slides) s.Background = bg.Clone();
        else
            ActiveSlide.Background = bg;
        IsModified = true;
        RenderActiveCanvas();
    }

    private async Task PickBackgroundImageAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Arka Plan Görseli Seç", ("Görseller", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;
        var bytes = await File.ReadAllBytesAsync(path);
        PushUndo();
        ActiveSlide.Background.Mode = BackgroundFillMode.Image;
        ActiveSlide.Background.ImageBase64 = Convert.ToBase64String(bytes);
        IsModified = true;
        RenderActiveCanvas();
    }

    private void ClearBackgroundImage()
    {
        PushUndo();
        ActiveSlide.Background.Mode = BackgroundFillMode.Solid;
        ActiveSlide.Background.ImageBase64 = string.Empty;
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
            s.Elements.Add(new CanvasElementData { Name = "Sol Kutu", Type = ElementType.Shape, ShapeKind = ShapeKind.RoundedRect, X = w * 0.06, Y = h * 0.23, Width = w * 0.42, Height = h * 0.68, FillColor = "#F1F5F9", Text = "Birinci Bölüm", FontSize = 30, TextAlignment = "Center", ZIndex = 2 });
            s.Elements.Add(new CanvasElementData { Name = "Sağ Kutu", Type = ElementType.Shape, ShapeKind = ShapeKind.RoundedRect, X = w * 0.52, Y = h * 0.23, Width = w * 0.42, Height = h * 0.68, FillColor = "#F1F5F9", Text = "İkinci Bölüm", FontSize = 30, TextAlignment = "Center", ZIndex = 3 });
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
        ApplyCanvasDisplaySize();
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
        ApplyCanvasDisplaySize();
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
        ApplyCanvasDisplaySize();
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
        try
        {
            bool ok = SlideRenderer.ExportSlidesToPdf(_slides, path);
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, ok ? "Başarılı" : "Hata", ok ? "PDF belgesi oluşturuldu." : "PDF belgesi oluşturulamadı.");
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "PDF Hatası", "PDF dışa aktarılamadı: " + ex.Message);
        }
    }

    private async Task ExportPngAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Sayfayı PNG Olarak Kaydet", "Sayfa.png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            bool ok = SlideRenderer.ExportSlideToPng(ActiveSlide, path, (int)ActiveSlide.Width, (int)ActiveSlide.Height);
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, ok ? "Başarılı" : "Hata", ok ? "PNG görseli kaydedildi." : "PNG kaydedilemedi.");
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "PNG Hatası", "PNG kaydedilemedi: " + ex.Message);
        }
    }

    public void Dispose()
    {
        _activeCanvasBitmap?.Dispose();
        _activeCanvasBitmap = null;
    }
}

public class PresentationWindow : Window
{
    private readonly List<SlideData> _slides;
    private int _index;
    private int _blackoutMode; // 0=normal, 1=black, 2=white
    private bool _hudPinned;
    private Bitmap? _slideBmp;
    private readonly Image _img = new() { Stretch = Stretch.Uniform };
    private readonly Border _blackoutOverlay = new() { IsVisible = false };
    private readonly Border _hudBar;
    private readonly TextBlock _hud = new() { Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(12, 6) };
    private readonly Avalonia.Threading.DispatcherTimer _hudTimer;

    public PresentationWindow(List<SlideData> slides, int startIndex)
    {
        _slides = slides;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, slides.Count - 1));
        Title = "OkulTorenStudio — Canlı Sunum (ESC: Çıkış, ←/→: Gezin)";
        Background = Brushes.Black;
        WindowState = WindowState.FullScreen;

        var overlay = new Grid();
        overlay.Children.Add(_img);
        overlay.Children.Add(_blackoutOverlay);

        _hudBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(150, 15, 23, 42)),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16),
            Child = _hud
        };
        overlay.Children.Add(_hudBar);
        Content = overlay;

        _hudTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
        _hudTimer.Tick += (_, _) =>
        {
            _hudTimer.Stop();
            if (!_hudPinned) _hudBar.IsVisible = false;
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
            else if (e.Key == Key.B)
            {
                _blackoutMode = _blackoutMode == 1 ? 0 : 1;
                ApplyBlackout();
            }
            else if (e.Key == Key.W)
            {
                _blackoutMode = _blackoutMode == 2 ? 0 : 2;
                ApplyBlackout();
            }
            else if (e.Key == Key.H)
            {
                _hudPinned = !_hudPinned;
                _hudBar.IsVisible = _hudPinned || !_hudBar.IsVisible;
                if (_hudBar.IsVisible && !_hudPinned)
                {
                    _hudTimer.Stop();
                    _hudTimer.Start();
                }
            }
            else if (e.Key is Key.Right or Key.Space or Key.Enter or Key.PageDown)
            {
                if (_index + 1 < _slides.Count) { _index++; Render(); }
            }
            else if (e.Key is Key.Left or Key.Back or Key.PageUp)
            {
                if (_index > 0) { _index--; Render(); }
            }
        };

        PointerPressed += (_, e) =>
        {
            var props = e.GetCurrentPoint(this).Properties;
            if (props.IsRightButtonPressed)
            {
                if (_index > 0) { _index--; Render(); }
            }
            else if (props.IsLeftButtonPressed)
            {
                if (_index + 1 < _slides.Count) { _index++; Render(); }
            }
        };

        Closed += (_, _) =>
        {
            _hudTimer.Stop();
            _slideBmp?.Dispose();
            _slideBmp = null;
        };

        Render();
        _hudTimer.Start();
    }

    private void ApplyBlackout()
    {
        if (_blackoutMode == 0)
        {
            _blackoutOverlay.IsVisible = false;
        }
        else
        {
            _blackoutOverlay.Background = _blackoutMode == 1 ? Brushes.Black : Brushes.White;
            _blackoutOverlay.IsVisible = true;
        }
    }

    private void Render()
    {
        if (_slides.Count == 0) return;
        var s = _slides[_index];
        double sw = Math.Max(1.0, s.Width);
        double sh = Math.Max(1.0, s.Height);
        double scale = Math.Min(1920.0 / sw, 1080.0 / sh);
        int targetW = Math.Max(1, (int)Math.Round(sw * scale));
        int targetH = Math.Max(1, (int)Math.Round(sh * scale));

        using var bmp = SlideRenderer.RenderSlideToBitmap(s, targetW, targetH);
        var next = UiHelpers.ToAvaloniaBitmap(bmp);
        var prev = _slideBmp;
        _slideBmp = next;
        _img.Source = next;
        prev?.Dispose();
        _hud.Text = $"Slayt {_index + 1} / {_slides.Count}   •   ←/→ Gezin   •   B/W Karart   •   H Bilgi   •   ESC Çıkış";
    }
}
