using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class SlideEditorView : UserControl, IDisposable
{
    private enum RailTab
    {
        Templates = 0,
        Elements = 1,
        Text = 2,
        Media = 3,
        Background = 4,
        Layers = 5
    }

    private enum DragMode
    {
        None = 0,
        Move = 1,
        ResizeNW = 2,
        ResizeN = 3,
        ResizeNE = 4,
        ResizeE = 5,
        ResizeSE = 6,
        ResizeS = 7,
        ResizeSW = 8,
        ResizeW = 9
    }

    private static readonly string[] FontOptions =
    {
        "Inter", "Liberation Sans", "DejaVu Sans", "Noto Sans", "Ubuntu", "Segoe UI", "Georgia"
    };

    private static readonly string[] PaletteSwatches =
    {
        "#0F172A", "#FFFFFF", "#DC2626", "#2563EB", "#16A34A", "#D97706", "#7C3AED",
        "#0EA5E9", "#F59E0B", "#991B1B", "#1E3A8A", "#64748B", "#E2E8F0", "#FEF3C7"
    };

    private List<SlideData> _slides = new();
    private int _currentSlideIdx;
    private string? _selectedId;
    private double _zoom = 0.52;
    private bool _autoFitZoom = true;
    private double _lastViewportW;
    private double _lastViewportH;
    private bool _isModified;
    private bool _disposed;
    private bool _drawerOpen = false;
    private RailTab _activeRailTab = RailTab.Elements;
    private bool _notesOpen;
    private bool _syncingControls;
    private readonly Action<AppTheme> _themeChangedHandler;

    private readonly List<List<SlideData>> _undoStack = new();
    private readonly List<List<SlideData>> _redoStack = new();

    // Drag / resize / inline text edit state
    private DragMode _dragMode = DragMode.None;
    private Point _dragStartCanvas;
    private double _origX, _origY, _origW, _origH;
    private bool _dragSnapshotPushed;
    private bool _snapCenterX;
    private bool _snapCenterY;
    private bool _dragCanvasDirty;
    private readonly DispatcherTimer _dragRedrawTimer;
    private TextBox? _inlineEditor;
    private string? _inlineEditElementId;

    // UI chrome
    private readonly ComboBox _presetCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _transitionCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _slideTitleBox = new() { Watermark = "Slayt başlığı...", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _slideStatusChip = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, FontWeight = FontWeight.Medium, Classes = { "muted" } };
    private readonly TextBlock _zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 42, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _undoBtn;
    private readonly Button _redoBtn;
    private readonly Button _notesToggleBtn;

    private readonly StackPanel _contextBarHost = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly Dictionary<RailTab, Button> _railButtons = new();
    private readonly Border _drawerBorder;
    private readonly TextBlock _drawerTitle = new() { FontSize = 13.5, FontWeight = FontWeight.Bold };
    private readonly StackPanel _drawerContent = new() { Spacing = 10 };

    private readonly Image _canvasImage = new() { Stretch = Stretch.Fill };
    private Bitmap? _canvasBitmap;
    private readonly Canvas _overlayCanvas = new() { Background = Brushes.Transparent };
    private readonly Border _canvasFrame;
    private readonly Grid _canvasStage = new();
    private readonly ScrollViewer _viewportScroll;

    private readonly StackPanel _filmstripPanel = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly Dictionary<string, Bitmap> _slideThumbCache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirtySlideThumbs = new(StringComparer.Ordinal);
    private readonly Dictionary<(string TemplateId, PagePreset Preset, string SchoolName), Bitmap> _templateThumbCache = new();
    private readonly List<Bitmap> _drawerBitmaps = new();
    private readonly Border _notesDrawer;
    private readonly TextBox _notesBox = new()
    {
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 52,
        MaxHeight = 86,
        Watermark = "Sunucu / Tören akışı konuşmacı notları..."
    };

    public string? ProjectFilePath { get; set; }
    public string BaseTabTitle { get; set; } = "Yeni Tasarım";
    public string RecoveryId { get; } = Guid.NewGuid().ToString("N")[..12];

    public bool IsModified
    {
        get => _isModified;
        set
        {
            if (_isModified == value) return;
            _isModified = value;
            ModifiedChanged?.Invoke(value);
        }
    }

    public int CurrentSlideIndex => _currentSlideIdx;
    public PagePreset CurrentPagePreset { get; private set; }

    public event Action<bool>? ModifiedChanged;
    public event Action? SaveProjectRequested;
    public event Action? SaveProjectAsRequested;
    public event Action<int>? StartPresentationRequested;
    public event Action? SendToCeremonyConsoleRequested;

    public SlideEditorView() : this(PagePreset.Presentation_16_9)
    {
    }

    public SlideEditorView(PagePreset initialPreset)
    {
        Focusable = true;
        CurrentPagePreset = initialPreset;
        var initial = SlideData.CreateBlank("Slayt 1", initialPreset);
        initial.Elements.Add(new CanvasElementData
        {
            Name = "Ana Başlık",
            Type = ElementType.Text,
            X = initial.Width * 0.12,
            Y = initial.Height * 0.28,
            Width = initial.Width * 0.76,
            Height = initial.Height * 0.18,
            Text = "Çift Tıklayarak Başlığı Düzenleyin",
            FontSize = 54,
            Bold = true,
            TextColor = "#0F172A",
            TextAlignment = "Center",
            ZIndex = 1
        });
        initial.Elements.Add(new CanvasElementData
        {
            Name = "Alt Başlık",
            Type = ElementType.Text,
            X = initial.Width * 0.16,
            Y = initial.Height * 0.50,
            Width = initial.Width * 0.68,
            Height = initial.Height * 0.12,
            Text = "Sol araç çubuğundan şablon, bileşen, metin veya görsel ekleyebilirsiniz.",
            FontSize = 26,
            TextColor = "#475569",
            TextAlignment = "Center",
            ZIndex = 2
        });
        _slides.Add(initial);

        // Top Main Toolbar (Pro-Minimal: File/Undo on Left, Slide Settings Flyout in Center, Present on Right)
        _undoBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Undo, "Geri Al (Ctrl+Z)", Undo, "ghost", 15, 30);
        _redoBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Redo, "İleri Al (Ctrl+Y)", Redo, "ghost", 15, 30);

        foreach (PagePreset p in Enum.GetValues<PagePreset>())
            _presetCombo.Items.Add(new ComboBoxItem { Content = PagePresetHelper.GetDisplayName(p), Tag = p });
        _presetCombo.SelectedIndex = (int)initialPreset;
        _presetCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingControls) return;
            if (_presetCombo.SelectedItem is ComboBoxItem ci && ci.Tag is PagePreset pp && pp != CurrentPagePreset)
            {
                ApplyPagePreset(pp);
                if (_autoFitZoom) FitZoomToViewport(keepAutoFit: true);
            }
        };

        foreach (SlideTransitionType tr in Enum.GetValues<SlideTransitionType>())
            _transitionCombo.Items.Add(new ComboBoxItem { Content = TransitionDisplayName(tr), Tag = tr });
        _transitionCombo.SelectedIndex = 0;
        _transitionCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingControls) return;
            if (_transitionCombo.SelectedItem is ComboBoxItem ci && ci.Tag is SlideTransitionType tr)
            {
                if (ActiveSlide.Transition != tr)
                {
                    ActiveSlide.Transition = tr;
                    IsModified = true;
                    RefreshFilmstrip();
                    UpdateSlideStatusChip();
                }
            }
        };

        _slideTitleBox.Text = ActiveSlide.Title;
        _slideTitleBox.TextChanged += (_, _) =>
        {
            if (_syncingControls || _slideTitleBox.Text is null) return;
            var txt = _slideTitleBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(txt) && ActiveSlide.Title != txt)
            {
                ActiveSlide.Title = txt;
                IsModified = true;
                RefreshFilmstrip();
            }
        };

        var applyTransAllBtn = UiHelpers.MakeIconButton(AppIconKey.Copy, "Geçişi Tüm Slaytlara Uygula", null, () =>
        {
            PushUndoSnapshot();
            var tr = ActiveSlide.Transition;
            foreach (var sl in _slides) sl.Transition = tr;
            IsModified = true;
            RefreshFilmstrip();
        });
        applyTransAllBtn.HorizontalAlignment = HorizontalAlignment.Stretch;

        var slideSettingsPanel = new StackPanel
        {
            Width = 256,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Slayt Başlığı", FontSize = 11.5, Classes = { "muted" } },
                _slideTitleBox,
                new TextBlock { Text = "Sayfa Boyutu / Oranı", FontSize = 11.5, Classes = { "muted" } },
                _presetCombo,
                new TextBlock { Text = "Slayt Geçiş Efekti", FontSize = 11.5, Classes = { "muted" } },
                _transitionCombo,
                applyTransAllBtn
            }
        };
        var slideSettingsBtn = UiHelpers.MakeDropdownButton(
            AppIconKey.Sliders,
            "Slayt Ayarları",
            new Flyout { Content = slideSettingsPanel },
            tooltip: "Slayt başlığı, boyutu ve geçiş efekti");

        var ioFlyout = new MenuFlyout();
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Farklı Kaydet (.toren)...", () => SaveProjectAsRequested?.Invoke(), AppIconKey.Save, "Ctrl+Shift+S"));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PPTX (PowerPoint) İçe Aktar...", () => _ = ImportPptxAsync(), AppIconKey.Upload));
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PPTX (PowerPoint) Dışa Aktar...", () => _ = ExportPptxAsync(), AppIconKey.Export));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PDF Kitapçık Olarak Kaydet...", () => _ = ExportPdfAsync(), AppIconKey.FileText));
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Aktif Slaydı PNG Kaydet...", () => _ = ExportPngAsync(), AppIconKey.Image));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Tören & Sahne Akışına Gönder", () => SendToCeremonyConsoleRequested?.Invoke(), AppIconKey.Stage));

        var ioBtn = UiHelpers.MakeDropdownButton(AppIconKey.FolderOpen, "Dosya", ioFlyout, tooltip: "Dosya ve dışa aktarma işlemleri");

        var mainBar = new Border
        {
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        mainBar[!Border.BackgroundProperty] = mainBar.GetResourceObservable("CardBgBrush").ToBinding();
        mainBar[!Border.BorderBrushProperty] = mainBar.GetResourceObservable("CardBorderBrush").ToBinding();

        var topDivider = new Border { Width = 1, Height = 20, Margin = new Thickness(2, 0) };
        topDivider[!Border.BackgroundProperty] = topDivider.GetResourceObservable("DividerBrush").ToBinding();

        var leftTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Save, "Kaydet", "primary", () => SaveProjectRequested?.Invoke(), "Projeyi Kaydet (Ctrl+S)"),
                ioBtn,
                topDivider,
                _undoBtn,
                _redoBtn
            }
        };

        var statusPill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _slideStatusChip
        };
        statusPill[!Border.BackgroundProperty] = statusPill.GetResourceObservable("SurfaceAltBrush").ToBinding();
        statusPill[!Border.BorderBrushProperty] = statusPill.GetResourceObservable("CardBorderBrush").ToBinding();

        var centerTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                slideSettingsBtn,
                statusPill
            }
        };

        var ceremonyShortcutBtn = UiHelpers.MakeIconButton(
            AppIconKey.Stage,
            "Törene Gönder",
            null,
            () => SendToCeremonyConsoleRequested?.Invoke(),
            "Sunumu Tören & Sahne Masası akışına gönder");
        var rightTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ceremonyShortcutBtn,
                UiHelpers.MakeIconButton(AppIconKey.Play, "Sunumu Başlat", "success", () => StartPresentationRequested?.Invoke(_currentSlideIdx), "Tam ekran sunum başlat")
            }
        };

        var mainRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(leftTop, 0);
        Grid.SetColumn(centerTop, 1);
        Grid.SetColumn(rightTop, 2);
        mainRow.Children.Add(leftTop);
        mainRow.Children.Add(centerTop);
        mainRow.Children.Add(rightTop);
        mainBar.Child = mainRow;

        // Contextual Canva Formatting Bar
        var contextBarBorder = new Border
        {
            Padding = new Thickness(10, 4),
            BorderThickness = new Thickness(0, 0, 0, 1),
            MinHeight = 40,
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contextBarHost
            }
        };
        contextBarBorder[!Border.BackgroundProperty] = contextBarBorder.GetResourceObservable("RailBgBrush").ToBinding();
        contextBarBorder[!Border.BorderBrushProperty] = contextBarBorder.GetResourceObservable("CardBorderBrush").ToBinding();

        // Left Scrollable Compact Rail + Collapsible Drawer (closed by default for calm canvas)
        var railPanel = new StackPanel { Spacing = 4, Margin = new Thickness(4, 6) };
        railPanel.Children.Add(MakeRailButton(RailTab.Templates, AppIconKey.Sparkles, "Şablonlar"));
        railPanel.Children.Add(MakeRailButton(RailTab.Elements, AppIconKey.Shapes, "Bileşenler"));
        railPanel.Children.Add(MakeRailButton(RailTab.Text, AppIconKey.Type, "Metin"));
        railPanel.Children.Add(MakeRailButton(RailTab.Media, AppIconKey.Image, "Medya"));
        railPanel.Children.Add(MakeRailButton(RailTab.Background, AppIconKey.Palette, "Arka Plan"));
        railPanel.Children.Add(MakeRailButton(RailTab.Layers, AppIconKey.Layers, "Katmanlar"));

        var railScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = railPanel
        };

        var railBorder = new Border
        {
            Width = 76,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = railScroll
        };
        railBorder[!Border.BackgroundProperty] = railBorder.GetResourceObservable("RailBgBrush").ToBinding();
        railBorder[!Border.BorderBrushProperty] = railBorder.GetResourceObservable("CardBorderBrush").ToBinding();

        var drawerHeader = new DockPanel { Margin = new Thickness(12, 10, 8, 6) };
        var closeDrawerBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Close, "Paneli Kapat", () => SetDrawerOpen(false), "ghost", 14, 26);
        DockPanel.SetDock(closeDrawerBtn, Dock.Right);
        drawerHeader.Children.Add(closeDrawerBtn);
        drawerHeader.Children.Add(_drawerTitle.Also(t => t.VerticalAlignment = VerticalAlignment.Center));

        var drawerGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        drawerGrid.Children.Add(drawerHeader);
        var drawerScroll = new ScrollViewer
        {
            Padding = new Thickness(12, 4, 12, 14),
            Content = _drawerContent
        };
        Grid.SetRow(drawerScroll, 1);
        drawerGrid.Children.Add(drawerScroll);

        _drawerBorder = new Border
        {
            Width = 268,
            IsVisible = _drawerOpen,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = drawerGrid
        };
        _drawerBorder[!Border.BackgroundProperty] = _drawerBorder.GetResourceObservable("CardBgBrush").ToBinding();
        _drawerBorder[!Border.BorderBrushProperty] = _drawerBorder.GetResourceObservable("CardBorderBrush").ToBinding();

        // Center Canvas Viewport
        _canvasStage.Children.Add(_canvasImage);
        _canvasStage.Children.Add(_overlayCanvas);

        _canvasFrame = new Border
        {
            Child = _canvasStage,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14),
            CornerRadius = new CornerRadius(2),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(48, 0, 0, 0)
            })
        };
        _canvasFrame[!Border.BorderBrushProperty] = _canvasFrame.GetResourceObservable("CardBorderBrush").ToBinding();

        _viewportScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _canvasFrame
        };
        _viewportScroll[!BackgroundProperty] = _viewportScroll.GetResourceObservable("SurfaceAltBrush").ToBinding();

        _viewportScroll.SizeChanged += (_, _) =>
        {
            if (!_autoFitZoom) return;
            double w = _viewportScroll.Bounds.Width;
            double h = _viewportScroll.Bounds.Height;
            if (w > 120 && h > 120 && (Math.Abs(w - _lastViewportW) > 6 || Math.Abs(h - _lastViewportH) > 6))
            {
                _lastViewportW = w;
                _lastViewportH = h;
                Dispatcher.UIThread.Post(() => FitZoomToViewport(keepAutoFit: true));
            }
        };

        _viewportScroll.PointerWheelChanged += (_, e) =>
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                _autoFitZoom = false;
                double delta = e.Delta.Y > 0 ? 0.06 : -0.06;
                SetZoom(_zoom + delta);
                e.Handled = true;
            }
        };

        _overlayCanvas.PointerPressed += OnCanvasPointerPressed;
        _overlayCanvas.PointerMoved += OnCanvasPointerMoved;
        _overlayCanvas.PointerReleased += OnCanvasPointerReleased;
        _overlayCanvas.DoubleTapped += OnCanvasDoubleTapped;

        // Speaker notes drawer + Bottom Filmstrip
        _notesBox.TextChanged += (_, _) =>
        {
            if (_syncingControls) return;
            if (ActiveSlide.SpeakerNotes != (_notesBox.Text ?? string.Empty))
            {
                ActiveSlide.SpeakerNotes = _notesBox.Text ?? string.Empty;
                IsModified = true;
            }
        };

        _notesDrawer = new Border
        {
            IsVisible = false,
            Padding = new Thickness(12, 8),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new DockPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 6,
                        Margin = new Thickness(0, 2, 10, 0),
                        VerticalAlignment = VerticalAlignment.Top,
                        Children =
                        {
                            AppIcons.Create(AppIconKey.StickyNote, 14),
                            new TextBlock { Text = "Konuşmacı Notları:", FontWeight = FontWeight.SemiBold, FontSize = 12 }
                        }
                    },
                    _notesBox
                }
            }
        };
        _notesDrawer[!Border.BackgroundProperty] = _notesDrawer.GetResourceObservable("CardBgBrush").ToBinding();
        _notesDrawer[!Border.BorderBrushProperty] = _notesDrawer.GetResourceObservable("CardBorderBrush").ToBinding();

        var btnDupSlide = UiHelpers.MakeIconOnlyButton(AppIconKey.Copy, "Aktif Slaydı Çoğalt", DuplicateCurrentSlide, "ghost", 14, 28);
        var btnPrevSlide = UiHelpers.MakeIconOnlyButton(AppIconKey.ChevronLeft, "Slaydı Sola Taşı", () => MoveCurrentSlide(-1), "ghost", 15, 28);
        var btnNextSlide = UiHelpers.MakeIconOnlyButton(AppIconKey.ChevronRight, "Slaydı Sağa Taşı", () => MoveCurrentSlide(1), "ghost", 15, 28);
        var btnDelSlide = UiHelpers.MakeIconOnlyButton(AppIconKey.Trash, "Aktif Slaydı Sil", DeleteCurrentSlide, "danger", 14, 28);

        var filmActionsLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Plus, "Slayt", "primary compact", AddBlankSlide, "Yeni boş slayt ekle", 14),
                btnDupSlide,
                btnPrevSlide,
                btnNextSlide,
                btnDelSlide
            }
        };

        _notesToggleBtn = UiHelpers.MakeIconButton(AppIconKey.StickyNote, "Notlar", "compact", () =>
        {
            _notesOpen = !_notesOpen;
            _notesDrawer.IsVisible = _notesOpen;
            _notesToggleBtn?.Classes.Set("primary", _notesOpen);
        }, "Konuşmacı notları panelini aç/kapat", 14);

        var filmDivider = new Border { Width = 1, Height = 22, Margin = new Thickness(3, 0) };
        filmDivider[!Border.BackgroundProperty] = filmDivider.GetResourceObservable("DividerBrush").ToBinding();

        var filmRightCluster = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Children =
            {
                _notesToggleBtn,
                filmDivider,
                UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomOut, "Uzaklaştır", () => { _autoFitZoom = false; SetZoom(_zoom - 0.08); }, "ghost", 15, 28),
                _zoomLabel,
                UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomIn, "Yakınlaştır", () => { _autoFitZoom = false; SetZoom(_zoom + 0.08); }, "ghost", 15, 28),
                UiHelpers.MakeIconButton(AppIconKey.FitScreen, "Sığdır", "compact", () => { _autoFitZoom = true; FitZoomToViewport(keepAutoFit: true); }, "Tuvali ekrana sığdır", 14)
            }
        };

        var filmDock = new DockPanel { Margin = new Thickness(10, 6) };
        DockPanel.SetDock(filmActionsLeft, Dock.Left);
        DockPanel.SetDock(filmRightCluster, Dock.Right);
        filmDock.Children.Add(filmActionsLeft);
        filmDock.Children.Add(filmRightCluster);
        filmDock.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _filmstripPanel
        });

        var filmstripBorder = new Border
        {
            Height = 88,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = filmDock
        };
        filmstripBorder[!Border.BackgroundProperty] = filmstripBorder.GetResourceObservable("RailBgBrush").ToBinding();
        filmstripBorder[!Border.BorderBrushProperty] = filmstripBorder.GetResourceObservable("CardBorderBrush").ToBinding();

        // Assemble Full Studio Grid
        var workspaceGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
        Grid.SetColumn(railBorder, 0);
        Grid.SetColumn(_drawerBorder, 1);
        Grid.SetColumn(_viewportScroll, 2);
        workspaceGrid.Children.Add(railBorder);
        workspaceGrid.Children.Add(_drawerBorder);
        workspaceGrid.Children.Add(_viewportScroll);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto") };
        Grid.SetRow(mainBar, 0);
        Grid.SetRow(contextBarBorder, 1);
        Grid.SetRow(workspaceGrid, 2);
        Grid.SetRow(_notesDrawer, 3);
        Grid.SetRow(filmstripBorder, 4);

        root.Children.Add(mainBar);
        root.Children.Add(contextBarBorder);
        root.Children.Add(workspaceGrid);
        root.Children.Add(_notesDrawer);
        root.Children.Add(filmstripBorder);
        Content = root;

        _dragRedrawTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _dragRedrawTimer.Tick += (_, _) =>
        {
            _dragRedrawTimer.Stop();
            if (_dragCanvasDirty && !_disposed)
            {
                _dragCanvasDirty = false;
                RefreshCanvas();
            }
        };

        _themeChangedHandler = _ =>
        {
            if (_disposed) return;
            RefreshFilmstrip();
            if (_drawerOpen) RebuildDrawer();
            RebuildContextualToolbar();
        };
        AttachedToVisualTree += (_, _) =>
        {
            ThemeManager.ThemeChanged -= _themeChangedHandler;
            ThemeManager.ThemeChanged += _themeChangedHandler;
        };
        DetachedFromVisualTree += (_, _) =>
        {
            ThemeManager.ThemeChanged -= _themeChangedHandler;
        };

        KeyDown += OnEditorKeyDown;

        UpdateZoomLabel();
        UpdateSlideStatusChip();
        UpdateRailStyles();
        RebuildDrawer();
        RebuildContextualToolbar();
        RefreshCanvas();
        RefreshFilmstrip();
        UpdateUndoRedoButtons();
    }

    private SlideData ActiveSlide
    {
        get
        {
            if (_slides.Count == 0) _slides.Add(SlideData.CreateBlank("Slayt 1", CurrentPagePreset));
            _currentSlideIdx = Math.Clamp(_currentSlideIdx, 0, _slides.Count - 1);
            return _slides[_currentSlideIdx];
        }
    }

    private CanvasElementData? SelectedElement =>
        string.IsNullOrEmpty(_selectedId)
            ? null
            : ActiveSlide.Elements.FirstOrDefault(e => e.Id == _selectedId);

    // ─── Public APIs preserved for MainWindow.cs ───

    public List<SlideData> ExportSlides() => _slides.Select(s => s.Clone()).ToList();

    public void SetSlides(List<SlideData> slides, bool markModified = true)
    {
        CommitInlineEdit();
        _undoStack.Clear();
        _redoStack.Clear();
        foreach (var bmp in _slideThumbCache.Values) bmp.Dispose();
        _slideThumbCache.Clear();
        _dirtySlideThumbs.Clear();
        _slides = slides is { Count: > 0 }
            ? slides.Select(s => s.Clone()).ToList()
            : new List<SlideData> { SlideData.CreateBlank("Slayt 1", CurrentPagePreset) };
        _currentSlideIdx = 0;
        _selectedId = null;
        DetectPresetFromSlide(ActiveSlide);
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        RebuildDrawer();
        UpdateUndoRedoButtons();
        IsModified = markModified;
    }

    public void InsertEditedPhoto(byte[] imageBytes, string name = "Görsel")
    {
        if (imageBytes.Length == 0) return;
        PushUndoSnapshot();
        var s = ActiveSlide;
        int nextZ = s.Elements.Count == 0 ? 1 : (int)Math.Round(s.Elements.Max(e => e.ZIndex)) + 1;
        double targetW = s.Width * 0.44;
        double targetH = s.Height * 0.44;

        try
        {
            using var skImg = SKImage.FromEncodedData(imageBytes);
            if (skImg is not null && skImg.Width > 0 && skImg.Height > 0)
            {
                double aspect = (double)skImg.Width / skImg.Height;
                targetW = Math.Clamp(s.Width * 0.45, 220, s.Width * 0.72);
                targetH = targetW / aspect;
                if (targetH > s.Height * 0.72)
                {
                    targetH = s.Height * 0.68;
                    targetW = targetH * aspect;
                }
            }
        }
        catch { }

        var el = new CanvasElementData
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Görsel" : name,
            Type = ElementType.Image,
            X = (s.Width - targetW) * 0.5,
            Y = (s.Height - targetH) * 0.5,
            Width = targetW,
            Height = targetH,
            CornerRadius = 10,
            ShadowEnabled = true,
            ShadowBlur = 14,
            ImageBase64 = Convert.ToBase64String(imageBytes),
            ZIndex = nextZ
        };
        s.Elements.Add(el);
        _selectedId = el.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    public void OpenDrawerTab(int railTabIndex)
    {
        if (railTabIndex < 0 || railTabIndex > (int)RailTab.Layers) return;
        _activeRailTab = (RailTab)railTabIndex;
        SetDrawerOpen(true);
        UpdateRailStyles();
        RebuildDrawer();
    }

    // ─── Rail & Drawer Construction ───

    private Button MakeRailButton(RailTab tab, AppIconKey iconKey, string label)
    {
        var btn = new Button
        {
            Width = 66,
            Height = 52,
            Padding = new Thickness(2, 5),
            CornerRadius = new CornerRadius(8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    AppIcons.Create(iconKey, 18),
                    new TextBlock
                    {
                        Text = label,
                        FontSize = 10.5,
                        FontWeight = FontWeight.Medium,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                }
            }
        };
        ToolTip.SetTip(btn, label);
        btn.Click += (_, _) =>
        {
            if (_drawerOpen && _activeRailTab == tab)
            {
                SetDrawerOpen(false);
            }
            else
            {
                _activeRailTab = tab;
                SetDrawerOpen(true);
                UpdateRailStyles();
                RebuildDrawer();
            }
        };
        _railButtons[tab] = btn;
        return btn;
    }

    private void SetDrawerOpen(bool open)
    {
        _drawerOpen = open;
        _drawerBorder.IsVisible = open;
        UpdateRailStyles();
        if (_autoFitZoom)
            Dispatcher.UIThread.Post(() => FitZoomToViewport(keepAutoFit: true));
    }

    private void UpdateRailStyles()
    {
        foreach (var (tab, btn) in _railButtons)
        {
            bool active = _drawerOpen && tab == _activeRailTab;
            btn.Classes.Set("primary", active);
            btn.Classes.Set("ghost", !active);
        }
    }

    private void RebuildDrawer()
    {
        _drawerContent.Children.Clear();
        foreach (var bmp in _drawerBitmaps) bmp.Dispose();
        _drawerBitmaps.Clear();

        switch (_activeRailTab)
        {
            case RailTab.Templates:
                _drawerTitle.Text = "Hazır Tören & Okul Şablonları";
                BuildTemplatesDrawer();
                break;
            case RailTab.Elements:
                _drawerTitle.Text = "Şekiller ve Tablo Bileşenleri";
                BuildElementsDrawer();
                break;
            case RailTab.Text:
                _drawerTitle.Text = "Metin Stilleri";
                BuildTextDrawer();
                break;
            case RailTab.Media:
                _drawerTitle.Text = "Görsel, Logo ve Medya";
                BuildMediaDrawer();
                break;
            case RailTab.Background:
                _drawerTitle.Text = "Slayt Arka Planı";
                BuildBackgroundDrawer();
                break;
            case RailTab.Layers:
                _drawerTitle.Text = "Katmanlar & Tablo Hücreleri";
                BuildLayersDrawer();
                break;
        }
    }

    private void BuildTemplatesDrawer()
    {
        _drawerContent.Children.Add(new TextBlock
        {
            Text = "Tek tıkla MEB tören veya okul duyuru taslağını uygula:",
            Classes = { "muted" },
            TextWrapping = TextWrapping.Wrap
        });

        var profile = SchoolProfileStore.Load();
        string schoolKey = profile.SchoolName ?? string.Empty;
        foreach (var tpl in SlideTemplateLibrary.GetAvailableTemplates())
        {
            var thumb = new Image { Width = 96, Height = 56, Stretch = Stretch.Uniform };
            var cacheKey = (tpl.Id, CurrentPagePreset, schoolKey);
            if (!_templateThumbCache.TryGetValue(cacheKey, out var cachedThumb))
            {
                var previewSlides = SlideTemplateLibrary.BuildTemplate(tpl.Id, CurrentPagePreset, profile);
                if (previewSlides.Count > 0)
                {
                    using var skThumb = SlideRenderer.RenderThumbnail(previewSlides[0], 140);
                    cachedThumb = UiHelpers.ToAvaloniaBitmap(skThumb);
                    _templateThumbCache[cacheKey] = cachedThumb;
                }
            }
            if (cachedThumb is not null)
                thumb.Source = cachedThumb;

            var applyBtn = UiHelpers.MakeButton("Uygula", "primary", () => _ = ApplyTemplateAsync(tpl.Id));
            applyBtn.Padding = new Thickness(10, 4);
            applyBtn.FontSize = 11.5;

            var card = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(8),
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new DockPanel
                        {
                            Children =
                            {
                                thumb,
                                new StackPanel
                                {
                                    Margin = new Thickness(8, 0, 0, 0),
                                    Spacing = 2,
                                    Children =
                                    {
                                        new TextBlock { Text = tpl.Name, FontWeight = FontWeight.Bold, FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
                                        new TextBlock { Text = tpl.Description, Classes = { "muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                                    }
                                }
                            }
                        },
                        applyBtn
                    }
                }
            };
            _drawerContent.Children.Add(card);
        }
    }

    private void BuildElementsDrawer()
    {
        _drawerContent.Children.Add(new TextBlock { Text = "Temel ve Tören Şekilleri", FontWeight = FontWeight.SemiBold, FontSize = 12.5 });
        var grid = new UniformGrid { Columns = 2 };
        (ShapeKind Kind, string Hex)[] shapes =
        {
            (ShapeKind.Rectangle, "#2563EB"),
            (ShapeKind.RoundedRect, "#1D4ED8"),
            (ShapeKind.Ellipse, "#0EA5E9"),
            (ShapeKind.Triangle, "#16A34A"),
            (ShapeKind.Diamond, "#7C3AED"),
            (ShapeKind.Star, "#F59E0B"),
            (ShapeKind.ArrowRight, "#059669"),
            (ShapeKind.Line, "#0F172A"),
            (ShapeKind.BannerRibbon, "#DC2626"),
            (ShapeKind.BadgeRosette, "#B45309")
        };

        foreach (var (kind, hex) in shapes)
        {
            var btn = new Button
            {
                Margin = new Thickness(3),
                Padding = new Thickness(6, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Spacing = 5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        MakeShapePreview(kind, hex),
                        new TextBlock { Text = PagePresetHelper.GetShapeDisplayName(kind), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };
            var kLocal = kind;
            var hLocal = hex;
            btn.Click += (_, _) => AddShapeElement(kLocal, hLocal);
            grid.Children.Add(btn);
        }
        _drawerContent.Children.Add(grid);

        _drawerContent.Children.Add(new TextBlock { Text = "Hazır Tablo Ekle", FontWeight = FontWeight.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) });
        var tblRow = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                MakeLeftDrawerButton(AppIconKey.Table, "2×2 Bilgi Tablosu", null, () => AddTableElement(2, 2)),
                MakeLeftDrawerButton(AppIconKey.Table, "3×4 Tören Akış Tablosu", null, () => AddTableElement(4, 3)),
                MakeLeftDrawerButton(AppIconKey.Table, "4×4 Çizelge Tablosu", null, () => AddTableElement(4, 4))
            }
        };
        _drawerContent.Children.Add(tblRow);
    }

    private static Control MakeShapePreview(ShapeKind kind, string hex)
    {
        var fillBrush = kind == ShapeKind.Line
            ? null
            : new SolidColorBrush(ThemeManager.GetAdaptiveModuleColor(hex));

        Control visual = kind switch
        {
            ShapeKind.Rectangle => new Rectangle { Width = 22, Height = 15, Fill = fillBrush },
            ShapeKind.RoundedRect => new Border { Width = 22, Height = 16, CornerRadius = new CornerRadius(4), Background = fillBrush },
            ShapeKind.Ellipse => new Ellipse { Width = 18, Height = 18, Fill = fillBrush },
            ShapeKind.Triangle => new Avalonia.Controls.Shapes.Path
            {
                Width = 20, Height = 18, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M10 1 L19 17 H1 Z"),
                Fill = fillBrush
            },
            ShapeKind.Diamond => new Avalonia.Controls.Shapes.Path
            {
                Width = 20, Height = 20, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M10 1 L19 10 L10 19 L1 10 Z"),
                Fill = fillBrush
            },
            ShapeKind.Star => new Avalonia.Controls.Shapes.Path
            {
                Width = 20, Height = 20, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M12 2 L14.9 8.6 L22 9.3 L16.6 14 L18.2 21 L12 17.3 L5.8 21 L7.4 14 L2 9.3 L9.1 8.6 Z"),
                Fill = fillBrush
            },
            ShapeKind.ArrowRight => new Avalonia.Controls.Shapes.Path
            {
                Width = 22, Height = 16, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M2 7 H14 V3 L22 10 L14 17 V13 H2 Z"),
                Fill = fillBrush
            },
            ShapeKind.Line => new Border
            {
                Width = 22, Height = 3, CornerRadius = new CornerRadius(1.5),
                VerticalAlignment = VerticalAlignment.Center
            }.Also(b => b[!Border.BackgroundProperty] = b.GetResourceObservable("PrimaryTextBrush").ToBinding()),
            ShapeKind.BannerRibbon => new Avalonia.Controls.Shapes.Path
            {
                Width = 22, Height = 15, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M1 3 H23 L19 10 L23 17 H1 L5 10 Z"),
                Fill = fillBrush
            },
            ShapeKind.BadgeRosette => new Avalonia.Controls.Shapes.Path
            {
                Width = 20, Height = 20, Stretch = Stretch.Uniform,
                Data = StreamGeometry.Parse("M12 2 A10 10 0 1 1 11.99 2 Z M12 6.5 A5.5 5.5 0 1 0 12.01 6.5 Z"),
                Fill = fillBrush
            },
            _ => new Rectangle { Width = 20, Height = 16, Fill = fillBrush }
        };

        return new Border
        {
            Width = 24,
            Height = 22,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = visual
        };
    }

    private static Button MakeLeftDrawerButton(AppIconKey icon, string label, string? styleClass, Action onClick)
    {
        var btn = UiHelpers.MakeIconButton(icon, label, styleClass, onClick, iconSize: 15);
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Left;
        return btn;
    }

    private void BuildTextDrawer()
    {
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Type, "Ana Başlık Ekle (56 pt)", "primary", () =>
            AddTextElement("ANA BAŞLIK", 56, true, false, "#0F172A", "#00000000", false)));

        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Type, "Alt Başlık Ekle (34 pt)", null, () =>
            AddTextElement("Alt Başlık Metni", 34, true, false, "#1E293B", "#00000000", false)));

        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.FileText, "Gövde Metni Ekle (24 pt)", null, () =>
            AddTextElement("Düzenlemek için metin kutusuna çift tıklayın...", 24, false, false, "#334155", "#00000000", false)));

        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Subtitles, "Vurgulu Alıntı Kartı Ekle", null, () =>
            AddTextElement("“Hayatta en hakiki mürşit ilimdir.”\n— Mustafa Kemal Atatürk", 28, false, true, "#0F172A", "#F8FAFC", true)));

        if (SelectedElement is { Type: ElementType.Text or ElementType.Shape } sel)
        {
            _drawerContent.Children.Add(new TextBlock { Text = "Seçili Metin İçeriği", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            var tb = new TextBox
            {
                Text = sel.Text,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 72
            };
            tb.TextChanged += (_, _) =>
            {
                if (SelectedElement is { } cur && cur.Id == sel.Id && cur.Text != (tb.Text ?? string.Empty))
                {
                    cur.Text = tb.Text ?? string.Empty;
                    IsModified = true;
                    RefreshCanvas();
                }
            };
            _drawerContent.Children.Add(tb);

            var lhLbl = new TextBlock { Text = $"Satır Aralığı: {sel.LineHeight:0.00}×", FontSize = 11.5 };
            var lhSlider = new Slider { Minimum = 0.85, Maximum = 2.4, Value = Math.Clamp(sel.LineHeight, 0.85, 2.4) };
            lhSlider.PropertyChanged += (_, e) =>
            {
                if (e.Property == RangeBase.ValueProperty && SelectedElement is { } cur && cur.Id == sel.Id)
                {
                    cur.LineHeight = Math.Round(lhSlider.Value, 2);
                    lhLbl.Text = $"Satır Aralığı: {cur.LineHeight:0.00}×";
                    IsModified = true;
                    RefreshCanvas();
                }
            };
            _drawerContent.Children.Add(lhLbl);
            _drawerContent.Children.Add(lhSlider);
        }
    }

    private void BuildMediaDrawer()
    {
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Image, "Bilgisayardan Görsel Ekle", "primary", () => _ = AddImageFromFileAsync()));
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.School, "Okul Profili Logosunu Ekle", null, AddSchoolLogoElement));
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.VideoDownload, "Video / Ses Medya Kutusu", null, () => _ = AddMediaBoxAsync()));
    }

    private void BuildBackgroundDrawer()
    {
        var bg = ActiveSlide.Background;
        _drawerContent.Children.Add(new TextBlock { Text = "Dolgu Modu", FontWeight = FontWeight.SemiBold, FontSize = 12.5 });
        var modeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        modeCombo.Items.Add(new ComboBoxItem { Content = "Düz Renk", Tag = BackgroundFillMode.Solid });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Doğrusal Degrade", Tag = BackgroundFillMode.LinearGradient });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Arka Plan Görseli", Tag = BackgroundFillMode.Image });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Dokulu Degrade (5-Stop)", Tag = BackgroundFillMode.TexturedGradient });
        modeCombo.SelectedItem = modeCombo.Items.OfType<ComboBoxItem>().FirstOrDefault(ci => ci.Tag is BackgroundFillMode m && m == bg.Mode)
            ?? modeCombo.Items.OfType<ComboBoxItem>().FirstOrDefault();
        modeCombo.SelectionChanged += (_, _) =>
        {
            if (modeCombo.SelectedItem is ComboBoxItem ci && ci.Tag is BackgroundFillMode m && m != bg.Mode)
            {
                PushUndoSnapshot();
                bg.Mode = m;
                if (m == BackgroundFillMode.TexturedGradient && bg.GradientPreset == TexturedGradientPreset.None)
                {
                    bg.GradientPreset = TexturedGradientPreset.IndigoHour;
                    var def = GradientThemePalettes.Get(bg.GradientPreset);
                    bg.PrimaryColor = def.Stops[0];
                    bg.SecondaryColor = def.Stops[4];
                    bg.GradientAngle = 180;
                }
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
            }
        };
        _drawerContent.Children.Add(modeCombo);

        _drawerContent.Children.Add(new TextBlock { Text = "Dokulu Tema Paletleri (5-Stop)", FontWeight = FontWeight.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) });
        var texGrid = new UniformGrid { Columns = 1 };
        foreach (var def in GradientThemePalettes.All)
        {
            var gradBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse(def.Stops[0]), 0.00),
                    new GradientStop(Color.Parse(def.Stops[1]), 0.25),
                    new GradientStop(Color.Parse(def.Stops[2]), 0.50),
                    new GradientStop(Color.Parse(def.Stops[3]), 0.75),
                    new GradientStop(Color.Parse(def.Stops[4]), 1.00)
                }
            };
            bool active = bg.Mode == BackgroundFillMode.TexturedGradient && bg.GradientPreset == def.Preset;
            var btn = new Button
            {
                Margin = new Thickness(2),
                Padding = new Thickness(8, 7),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = gradBrush,
                BorderBrush = active ? Brushes.White : new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(active ? 2 : 1),
                Foreground = def.IsDarkTheme ? Brushes.White : new SolidColorBrush(Color.Parse("#0F172A")),
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = def.DisplayName, FontSize = 11.5, FontWeight = FontWeight.Bold },
                        new TextBlock { Text = def.TextureDescription, FontSize = 9.5, Opacity = 0.88 }
                    }
                }
            };
            var captured = def;
            btn.Click += (_, _) =>
            {
                PushUndoSnapshot();
                ActiveSlide.Background.Mode = BackgroundFillMode.TexturedGradient;
                ActiveSlide.Background.GradientPreset = captured.Preset;
                ActiveSlide.Background.PrimaryColor = captured.Stops[0];
                ActiveSlide.Background.SecondaryColor = captured.Stops[4];
                ActiveSlide.Background.GradientAngle = 180;
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
                RebuildDrawer();
            };
            texGrid.Children.Add(btn);
        }
        _drawerContent.Children.Add(texGrid);

        _drawerContent.Children.Add(new TextBlock { Text = "Hazır Tören & Tema Paletleri", FontWeight = FontWeight.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0) });
        (string Name, BackgroundFillMode Mode, string C1, string C2, double Ang)[] presets =
        {
            ("Cumhuriyet Kırmızısı", BackgroundFillMode.LinearGradient, "#991B1B", "#DC2626", 135),
            ("10 Kasım Anma", BackgroundFillMode.LinearGradient, "#090D16", "#1F2937", 135),
            ("Gök Mavisi", BackgroundFillMode.LinearGradient, "#0284C7", "#1D4ED8", 135),
            ("Kurumsal Lacivert", BackgroundFillMode.LinearGradient, "#0F172A", "#1E3A8A", 145),
            ("Zümrüt Yeşili", BackgroundFillMode.LinearGradient, "#064E3B", "#059669", 135),
            ("Temiz Beyaz", BackgroundFillMode.Solid, "#FFFFFF", "#F1F5F9", 135),
            ("Sıcak Kağıt", BackgroundFillMode.Solid, "#FAF6EE", "#E6DEC8", 135),
            ("Açık Buz", BackgroundFillMode.LinearGradient, "#EFF6FF", "#DBEAFE", 160)
        };
        var pGrid = new UniformGrid { Columns = 2 };
        foreach (var pr in presets)
        {
            var cardBtn = new Button
            {
                Margin = new Thickness(3),
                Padding = new Thickness(6, 8),
                Background = new SolidColorBrush(Color.Parse(pr.C1)),
                Foreground = Color.Parse(pr.C1).R + Color.Parse(pr.C1).G > 360 ? Brushes.Black : Brushes.White,
                Content = new TextBlock { Text = pr.Name, FontSize = 11, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }
            };
            cardBtn.Click += (_, _) =>
            {
                PushUndoSnapshot();
                ActiveSlide.Background.Mode = pr.Mode;
                ActiveSlide.Background.GradientPreset = TexturedGradientPreset.None;
                ActiveSlide.Background.PrimaryColor = pr.C1;
                ActiveSlide.Background.SecondaryColor = pr.C2;
                ActiveSlide.Background.GradientAngle = pr.Ang;
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
                RebuildDrawer();
            };
            pGrid.Children.Add(cardBtn);
        }
        _drawerContent.Children.Add(pGrid);

        var c1Box = new TextBox { Text = bg.PrimaryColor, Watermark = "#FFFFFF" };
        var c2Box = new TextBox { Text = bg.SecondaryColor, Watermark = "#E2E8F0" };
        c1Box.LostFocus += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(c1Box.Text) && c1Box.Text != bg.PrimaryColor)
            {
                PushUndoSnapshot();
                bg.PrimaryColor = c1Box.Text.Trim();
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
            }
        };
        c2Box.LostFocus += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(c2Box.Text) && c2Box.Text != bg.SecondaryColor)
            {
                PushUndoSnapshot();
                bg.SecondaryColor = c2Box.Text.Trim();
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
            }
        };

        var angLbl = new TextBlock { Text = $"Degrade Açısı: {(int)bg.GradientAngle}°", FontSize = 11.5 };
        var angSlider = new Slider { Minimum = 0, Maximum = 360, Value = Math.Clamp(bg.GradientAngle, 0, 360) };
        angSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty)
            {
                bg.GradientAngle = Math.Round(angSlider.Value);
                angLbl.Text = $"Degrade Açısı: {(int)bg.GradientAngle}°";
                IsModified = true;
                RefreshCanvas();
            }
        };

        _drawerContent.Children.Add(new TextBlock { Text = "Birincil Renk (Hex)", FontSize = 11.5, Margin = new Thickness(0, 6, 0, 0) });
        _drawerContent.Children.Add(c1Box);
        _drawerContent.Children.Add(new TextBlock { Text = "İkincil Renk (Hex)", FontSize = 11.5 });
        _drawerContent.Children.Add(c2Box);
        _drawerContent.Children.Add(angLbl);
        _drawerContent.Children.Add(angSlider);
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Image, "Arka Plan Görseli Seç", null, () => _ = PickBackgroundImageAsync()));
        _drawerContent.Children.Add(MakeLeftDrawerButton(AppIconKey.Copy, "Tüm Slaytlara Uygula", null, () =>
        {
            PushUndoSnapshot();
            foreach (var s in _slides) s.Background = bg.Clone();
            IsModified = true;
            RefreshFilmstrip();
        }));
    }

    private void BuildLayersDrawer()
    {
        var ordered = ActiveSlide.Elements.OrderByDescending(e => e.ZIndex).ToList();
        if (ordered.Count == 0)
        {
            _drawerContent.Children.Add(new TextBlock { Text = "Bu slaytta henüz katman yok.", Classes = { "muted" } });
            return;
        }

        foreach (var el in ordered)
        {
            bool sel = el.Id == _selectedId;
            var elId = el.Id;
            var row = new DockPanel();

            var btns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    UiHelpers.MakeIconOnlyButton(el.Locked ? AppIconKey.Lock : AppIconKey.Unlock, el.Locked ? "Kilidi Aç" : "Kilitle", () =>
                    {
                        PushUndoSnapshot();
                        el.Locked = !el.Locked;
                        IsModified = true;
                        RefreshOverlay();
                        RebuildContextualToolbar();
                        RebuildDrawer();
                    }, el.Locked ? "secondary" : "ghost", 12, 24),
                    UiHelpers.MakeIconOnlyButton(AppIconKey.ArrowUp, "Öne Taşı", () => { SelectElement(elId); AdjustZOrder(1); RebuildDrawer(); }, "ghost", 12, 24),
                    UiHelpers.MakeIconOnlyButton(AppIconKey.ArrowDown, "Arkaya Taşı", () => { SelectElement(elId); AdjustZOrder(-1); RebuildDrawer(); }, "ghost", 12, 24),
                    UiHelpers.MakeIconOnlyButton(AppIconKey.Close, "Katmanı Sil", () => { SelectElement(elId); DeleteSelectedElement(); }, "ghost", 12, 24)
                }
            };
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);

            var selectBtn = new Button
            {
                Classes = { "ghost" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(6, 4),
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        AppIcons.Create(ElementIconKey(el), 13),
                        new TextBlock
                        {
                            Text = el.Name,
                            FontSize = 12,
                            FontWeight = sel ? FontWeight.SemiBold : FontWeight.Normal,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                }
            };
            selectBtn.Click += (_, _) =>
            {
                SelectElement(elId);
                RebuildDrawer();
            };
            row.Children.Add(selectBtn);

            var border = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 2),
                BorderThickness = new Thickness(1),
                Child = row
            };
            if (sel)
            {
                border[!Border.BackgroundProperty] = border.GetResourceObservable("SelectedItemBgBrush").ToBinding();
                border[!Border.BorderBrushProperty] = border.GetResourceObservable("SelectedItemBorderBrush").ToBinding();
            }
            else
            {
                border[!Border.BorderBrushProperty] = border.GetResourceObservable("CardBorderBrush").ToBinding();
            }
            _drawerContent.Children.Add(border);
        }

        if (SelectedElement is { Type: ElementType.Table } tblEl)
        {
            _drawerContent.Children.Add(new TextBlock { Text = "Tablo Hücre Düzenleyici", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 2) });
            var rows = tblEl.TableCells;
            var tableRowsStack = new StackPanel { Spacing = 4 };
            for (int r = 0; r < rows.Count; r++)
            {
                var rPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                int rIdx = r;
                for (int c = 0; c < rows[r].Count; c++)
                {
                    int cIdx = c;
                    var cellTb = new TextBox
                    {
                        Text = rows[r][c],
                        Width = 78,
                        Padding = new Thickness(5, 4),
                        FontSize = 11.5
                    };
                    cellTb.LostFocus += (_, _) =>
                    {
                        if (rows[rIdx][cIdx] != (cellTb.Text ?? string.Empty))
                        {
                            PushUndoSnapshot();
                            rows[rIdx][cIdx] = cellTb.Text ?? string.Empty;
                            IsModified = true;
                            RefreshCanvas();
                            RefreshFilmstrip();
                        }
                    };
                    rPanel.Children.Add(cellTb);
                }
                tableRowsStack.Children.Add(rPanel);
            }

            _drawerContent.Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 0, 6),
                Content = tableRowsStack
            });

            var tableOps = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
            var addRowBtn = UiHelpers.MakeIconButton(AppIconKey.Plus, "Satır", "compact", () =>
            {
                PushUndoSnapshot();
                int cols = rows.Count > 0 ? Math.Max(1, rows[0].Count) : 2;
                rows.Add(Enumerable.Repeat("Yeni Hücre", cols).ToList());
                IsModified = true;
                RefreshCanvas();
                RebuildDrawer();
            }, iconSize: 13);
            addRowBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            var addColBtn = UiHelpers.MakeIconButton(AppIconKey.Plus, "Sütun", "compact", () =>
            {
                PushUndoSnapshot();
                foreach (var rowList in rows) rowList.Add("Sütun");
                IsModified = true;
                RefreshCanvas();
                RebuildDrawer();
            }, iconSize: 13);
            addColBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(addRowBtn, 0);
            Grid.SetColumn(addColBtn, 2);
            tableOps.Children.Add(addRowBtn);
            tableOps.Children.Add(addColBtn);
            _drawerContent.Children.Add(tableOps);
        }
    }

    // ─── Dynamic Canva Contextual Formatting Bar ───

    private void RebuildContextualToolbar()
    {
        _contextBarHost.Children.Clear();
        var el = SelectedElement;
        if (el is null)
        {
            _contextBarHost.HorizontalAlignment = HorizontalAlignment.Center;
            _contextBarHost.Children.Add(UiHelpers.MakeIconButton(AppIconKey.Type, "Başlık", "compact", () => AddTextElement("BAŞLIK METNİ", 52, true, false, "#0F172A", "#00000000", false), iconSize: 13));
            _contextBarHost.Children.Add(UiHelpers.MakeIconButton(AppIconKey.FileText, "Metin", "compact", () => AddTextElement("Yeni metin kutusu...", 24, false, false, "#334155", "#00000000", false), iconSize: 13));
            _contextBarHost.Children.Add(UiHelpers.MakeIconButton(AppIconKey.Shapes, "Şekil", "compact", () => AddShapeElement(ShapeKind.RoundedRect, "#2563EB"), iconSize: 13));
            _contextBarHost.Children.Add(UiHelpers.MakeIconButton(AppIconKey.Image, "Görsel", "compact", () => _ = AddImageFromFileAsync(), iconSize: 13));
            _contextBarHost.Children.Add(UiHelpers.MakeIconButton(AppIconKey.Table, "Tablo", "compact", () => AddTableElement(3, 3), iconSize: 13));
            _contextBarHost.Children.Add(new TextBlock
            {
                Text = "Öğeye tıklayarak biçimlendirin, çift tıklayarak düzenleyin",
                Classes = { "muted" },
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            });
            return;
        }

        _contextBarHost.HorizontalAlignment = HorizontalAlignment.Left;

        // Typography controls for Text / Shape / Table
        if (el.Type is ElementType.Text or ElementType.Shape or ElementType.Table)
        {
            var fontBox = new ComboBox { Width = 128 };
            foreach (var f in FontOptions) fontBox.Items.Add(f);
            fontBox.SelectedItem = FontOptions.FirstOrDefault(f => f.Equals(el.FontFamily, StringComparison.OrdinalIgnoreCase)) ?? "Inter";
            fontBox.SelectionChanged += (_, _) =>
            {
                if (SelectedElement is { } cur && cur.Id == el.Id && fontBox.SelectedItem is string ff && cur.FontFamily != ff)
                {
                    PushUndoSnapshot();
                    cur.FontFamily = ff;
                    IsModified = true;
                    RefreshCanvas();
                }
            };
            _contextBarHost.Children.Add(fontBox);

            var sizeUpDown = new NumericUpDown
            {
                Minimum = 8,
                Maximum = 200,
                Increment = 2,
                Value = (decimal)Math.Clamp(el.FontSize, 8, 200),
                Width = 104,
                FormatString = "0"
            };
            sizeUpDown.ValueChanged += (_, _) =>
            {
                if (SelectedElement is { } cur && cur.Id == el.Id && sizeUpDown.Value.HasValue)
                {
                    double nv = (double)sizeUpDown.Value.Value;
                    if (Math.Abs(cur.FontSize - nv) > 0.1)
                    {
                        cur.FontSize = nv;
                        IsModified = true;
                        RefreshCanvas();
                    }
                }
            };
            _contextBarHost.Children.Add(sizeUpDown);

            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.Bold, "Kalın", () => { PushUndoSnapshot(); el.Bold = !el.Bold; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); }, el.Bold ? "primary" : string.Empty, 14, 30));
            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.Italic, "Eğik", () => { PushUndoSnapshot(); el.Italic = !el.Italic; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); }, el.Italic ? "primary" : string.Empty, 14, 30));
            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.Underline, "Altı Çizili", () => { PushUndoSnapshot(); el.Underline = !el.Underline; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); }, el.Underline ? "primary" : string.Empty, 14, 30));

            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.AlignLeft, "Sola Hizala", () => SetTextAlign(el, "Left"), el.TextAlignment == "Left" ? "primary" : string.Empty, 14, 30));
            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.AlignCenter, "Ortala", () => SetTextAlign(el, "Center"), el.TextAlignment == "Center" ? "primary" : string.Empty, 14, 30));
            _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.AlignRight, "Sağa Hizala", () => SetTextAlign(el, "Right"), el.TextAlignment == "Right" ? "primary" : string.Empty, 14, 30));

            _contextBarHost.Children.Add(MakeColorPickerButton("Metin", el.TextColor, hex =>
            {
                PushUndoSnapshot();
                el.TextColor = hex;
                IsModified = true;
                RefreshCanvas();
                RebuildContextualToolbar();
            }));
        }

        _contextBarHost.Children.Add(MakeColorPickerButton("Dolgu", el.FillColor, hex =>
        {
            PushUndoSnapshot();
            el.FillColor = hex;
            IsModified = true;
            RefreshCanvas();
            RebuildContextualToolbar();
        }));

        _contextBarHost.Children.Add(MakeColorPickerButton("Çerçeve", el.StrokeColor, hex =>
        {
            PushUndoSnapshot();
            el.StrokeColor = hex;
            if (el.StrokeWidth <= 0 && hex != "#00000000") el.StrokeWidth = 3;
            IsModified = true;
            RefreshCanvas();
            RebuildContextualToolbar();
        }));

        var shadowBtn = UiHelpers.MakeButton("Gölge", el.ShadowEnabled ? "primary compact" : "compact", () =>
        {
            PushUndoSnapshot();
            el.ShadowEnabled = !el.ShadowEnabled;
            IsModified = true;
            RefreshCanvas();
            RebuildContextualToolbar();
        });
        _contextBarHost.Children.Add(shadowBtn);

        // Arrange ("Düzen ▾") Flyout: Opacity slider, 6 alignment shortcuts, Z-order
        var opLbl = new TextBlock { Text = $"Opaklık: {(int)Math.Round(el.Opacity * 100)}%", FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        var opSlider = new Slider { Minimum = 0.1, Maximum = 1.0, Value = Math.Clamp(el.Opacity, 0.1, 1.0) };
        opSlider.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty && SelectedElement is { } cur && cur.Id == el.Id)
            {
                cur.Opacity = Math.Round(opSlider.Value, 2);
                opLbl.Text = $"Opaklık: {(int)Math.Round(cur.Opacity * 100)}%";
                IsModified = true;
                RefreshCanvas();
            }
        };

        var alignGrid = new UniformGrid { Columns = 3 };
        void AddAlignBtn(string txt, int h, int v)
        {
            var b = UiHelpers.MakeButton(txt, "compact", () => AlignElement(el, h, v));
            b.Margin = new Thickness(2);
            b.FontSize = 11;
            b.Padding = new Thickness(6, 4);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            alignGrid.Children.Add(b);
        }
        AddAlignBtn("Sola", 0, -1);
        AddAlignBtn("Y. Ortala", 1, -1);
        AddAlignBtn("Sağa", 2, -1);
        AddAlignBtn("Üste", -1, 0);
        AddAlignBtn("D. Ortala", -1, 1);
        AddAlignBtn("Alta", -1, 2);

        var zRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var btnFront = UiHelpers.MakeIconButton(AppIconKey.ArrowUp, "Öne Getir", "compact", () => AdjustZOrder(1), iconSize: 13);
        btnFront.HorizontalAlignment = HorizontalAlignment.Stretch;
        var btnBack = UiHelpers.MakeIconButton(AppIconKey.ArrowDown, "Arkaya Gönder", "compact", () => AdjustZOrder(-1), iconSize: 13);
        btnBack.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnFront, 0);
        Grid.SetColumn(btnBack, 2);
        zRow.Children.Add(btnFront);
        zRow.Children.Add(btnBack);

        var arrangePanel = new StackPanel
        {
            Width = 240,
            Spacing = 8,
            Children =
            {
                opLbl,
                opSlider,
                new TextBlock { Text = "Sayfaya Hizala", FontSize = 11.5, Classes = { "muted" } },
                alignGrid,
                new TextBlock { Text = "Katman Sırası", FontSize = 11.5, Classes = { "muted" } },
                zRow
            }
        };
        _contextBarHost.Children.Add(UiHelpers.MakeDropdownButton(AppIconKey.Layers, "Düzen", new Flyout { Content = arrangePanel }, "compact", "Opaklık, hizalama ve katman sırası", 13));

        var lockBtn = UiHelpers.MakeIconButton(el.Locked ? AppIconKey.Lock : AppIconKey.Unlock, el.Locked ? "Kilitli" : "Kilitle", el.Locked ? "primary compact" : "compact", () =>
        {
            PushUndoSnapshot();
            el.Locked = !el.Locked;
            IsModified = true;
            RefreshOverlay();
            RebuildContextualToolbar();
        }, iconSize: 13);
        _contextBarHost.Children.Add(lockBtn);

        _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.Copy, "Çoğalt (Ctrl+D)", DuplicateSelectedElement, "ghost", 14, 30));
        _contextBarHost.Children.Add(UiHelpers.MakeIconOnlyButton(AppIconKey.Trash, "Sil (Delete)", DeleteSelectedElement, "danger", 14, 30));
    }

    private static Button MakeColorPickerButton(string caption, string currentHex, Action<string> onApply)
    {
        Color previewClr;
        try { previewClr = Color.Parse(currentHex); }
        catch { previewClr = Colors.Transparent; }

        var swatch = new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(previewClr)
        };
        swatch[!Border.BorderBrushProperty] = swatch.GetResourceObservable("CardBorderBrush").ToBinding();

        var flyout = new Flyout();
        var panel = new StackPanel { Spacing = 8, Width = 212 };
        var grid = new UniformGrid { Columns = 7 };
        foreach (var hex in PaletteSwatches)
        {
            var sBtn = new Button
            {
                Width = 24,
                Height = 24,
                MinWidth = 24,
                MinHeight = 24,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(Color.Parse(hex))
            };
            sBtn[!Button.BorderBrushProperty] = sBtn.GetResourceObservable("CardBorderBrush").ToBinding();
            var hLocal = hex;
            ToolTip.SetTip(sBtn, hLocal);
            sBtn.Click += (_, _) =>
            {
                flyout.Hide();
                onApply(hLocal);
            };
            grid.Children.Add(sBtn);
        }

        var hexBox = new TextBox { Text = currentHex, Watermark = "#RRGGBB" };
        var btnRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var applyHexBtn = UiHelpers.MakeButton("Uygula", "primary compact", () =>
        {
            if (!string.IsNullOrWhiteSpace(hexBox.Text))
            {
                var value = hexBox.Text.Trim();
                flyout.Hide();
                onApply(value);
            }
        });
        applyHexBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        var clearBtn = UiHelpers.MakeButton("Şeffaf", "compact", () =>
        {
            flyout.Hide();
            onApply("#00000000");
        });
        clearBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(applyHexBtn, 0);
        Grid.SetColumn(clearBtn, 2);
        btnRow.Children.Add(applyHexBtn);
        btnRow.Children.Add(clearBtn);

        panel.Children.Add(grid);
        panel.Children.Add(hexBox);
        panel.Children.Add(btnRow);
        flyout.Content = panel;

        var trigger = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { swatch, new TextBlock { Text = caption, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center } }
            },
            Flyout = flyout
        };
        trigger.Classes.Add("compact");
        return trigger;
    }

    // ─── Interactive Canvas & Inline Editing ───

    private void RefreshCanvas(bool invalidateThumb = true)
    {
        var s = ActiveSlide;
        if (invalidateThumb)
            _dirtySlideThumbs.Add(s.Id);

        int w = Math.Max(160, (int)Math.Round(s.Width * _zoom));
        int h = Math.Max(120, (int)Math.Round(s.Height * _zoom));

        _canvasStage.Width = w;
        _canvasStage.Height = h;
        _canvasImage.Width = w;
        _canvasImage.Height = h;
        _overlayCanvas.Width = w;
        _overlayCanvas.Height = h;

        using var sk = SlideRenderer.RenderSlideToBitmap(s, w, h);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var oldBmp = _canvasBitmap;
        _canvasBitmap = nextBmp;
        _canvasImage.Source = nextBmp;
        oldBmp?.Dispose();

        RefreshOverlay();
    }

    private void RefreshOverlay()
    {
        _overlayCanvas.Children.Clear();

        if (_snapCenterX)
        {
            double cx = _overlayCanvas.Width * 0.5;
            _overlayCanvas.Children.Add(new Line
            {
                StartPoint = new Point(cx, 0),
                EndPoint = new Point(cx, _overlayCanvas.Height),
                Stroke = new SolidColorBrush(Color.Parse("#EC4899")),
                StrokeThickness = 1.2,
                StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 5, 4 }
            });
        }
        if (_snapCenterY)
        {
            double cy = _overlayCanvas.Height * 0.5;
            _overlayCanvas.Children.Add(new Line
            {
                StartPoint = new Point(0, cy),
                EndPoint = new Point(_overlayCanvas.Width, cy),
                Stroke = new SolidColorBrush(Color.Parse("#EC4899")),
                StrokeThickness = 1.2,
                StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 5, 4 }
            });
        }

        if (SelectedElement is { } sel)
        {
            double x = sel.X * _zoom;
            double y = sel.Y * _zoom;
            double w = sel.Width * _zoom;
            double h = sel.Height * _zoom;

            var selRect = new Rectangle
            {
                Width = Math.Max(4, w),
                Height = Math.Max(4, h),
                Stroke = new SolidColorBrush(Color.Parse(sel.Locked ? "#F59E0B" : "#2563EB")),
                StrokeThickness = 2,
                StrokeDashArray = sel.Locked ? new Avalonia.Collections.AvaloniaList<double> { 4, 3 } : null,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(selRect, x);
            Canvas.SetTop(selRect, y);
            _overlayCanvas.Children.Add(selRect);

            if (!sel.Locked)
            {
                foreach (var (hx, hy) in GetHandleCenters(x, y, w, h))
                {
                    var knob = new Border
                    {
                        Width = 10,
                        Height = 10,
                        CornerRadius = new CornerRadius(5),
                        Background = Brushes.White,
                        BorderBrush = new SolidColorBrush(Color.Parse("#2563EB")),
                        BorderThickness = new Thickness(2),
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(knob, hx - 5);
                    Canvas.SetTop(knob, hy - 5);
                    _overlayCanvas.Children.Add(knob);
                }
            }
        }

        if (_inlineEditor is not null)
        {
            _overlayCanvas.Children.Add(_inlineEditor);
        }
    }

    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_overlayCanvas).Properties.IsLeftButtonPressed) return;
        CommitInlineEdit();
        Focus();

        var p = e.GetPosition(_overlayCanvas);
        double cx = p.X / _zoom;
        double cy = p.Y / _zoom;

        if (SelectedElement is { Locked: false } curSel)
        {
            var hm = HitTestHandle(curSel, p.X, p.Y);
            if (hm != DragMode.None)
            {
                _dragMode = hm;
                _dragStartCanvas = new Point(cx, cy);
                _origX = curSel.X;
                _origY = curSel.Y;
                _origW = curSel.Width;
                _origH = curSel.Height;
                _dragSnapshotPushed = false;
                e.Pointer.Capture(_overlayCanvas);
                return;
            }
        }

        var hit = ActiveSlide.Elements
            .OrderByDescending(el => el.ZIndex)
            .FirstOrDefault(el => cx >= el.X && cx <= el.X + el.Width && cy >= el.Y && cy <= el.Y + el.Height);

        SelectElement(hit?.Id);
        if (hit is not null && !hit.Locked)
        {
            _dragMode = DragMode.Move;
            _dragStartCanvas = new Point(cx, cy);
            _origX = hit.X;
            _origY = hit.Y;
            _origW = hit.Width;
            _origH = hit.Height;
            _dragSnapshotPushed = false;
            e.Pointer.Capture(_overlayCanvas);
        }
        else
        {
            _dragMode = DragMode.None;
        }
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragMode == DragMode.None || SelectedElement is not { Locked: false } el) return;
        var p = e.GetPosition(_overlayCanvas);
        double dx = p.X / _zoom - _dragStartCanvas.X;
        double dy = p.Y / _zoom - _dragStartCanvas.Y;
        if (!_dragSnapshotPushed && (Math.Abs(dx) > 2 || Math.Abs(dy) > 2))
        {
            PushUndoSnapshot();
            _dragSnapshotPushed = true;
        }

        _snapCenterX = false;
        _snapCenterY = false;

        if (_dragMode == DragMode.Move)
        {
            double nx = _origX + dx;
            double ny = _origY + dy;
            double slideMidX = ActiveSlide.Width * 0.5;
            double slideMidY = ActiveSlide.Height * 0.5;
            if (Math.Abs(nx + el.Width * 0.5 - slideMidX) < 14)
            {
                nx = slideMidX - el.Width * 0.5;
                _snapCenterX = true;
            }
            if (Math.Abs(ny + el.Height * 0.5 - slideMidY) < 14)
            {
                ny = slideMidY - el.Height * 0.5;
                _snapCenterY = true;
            }
            el.X = nx;
            el.Y = ny;
        }
        else
        {
            double x = _origX, y = _origY, w = _origW, h = _origH;
            if (_dragMode is DragMode.ResizeNW or DragMode.ResizeW or DragMode.ResizeSW)
            {
                double nw = Math.Max(32, _origW - dx);
                x = _origX + (_origW - nw);
                w = nw;
            }
            if (_dragMode is DragMode.ResizeNE or DragMode.ResizeE or DragMode.ResizeSE)
            {
                w = Math.Max(32, _origW + dx);
            }
            if (_dragMode is DragMode.ResizeNW or DragMode.ResizeN or DragMode.ResizeNE)
            {
                double nh = Math.Max(20, _origH - dy);
                y = _origY + (_origH - nh);
                h = nh;
            }
            if (_dragMode is DragMode.ResizeSW or DragMode.ResizeS or DragMode.ResizeSE)
            {
                h = Math.Max(20, _origH + dy);
            }
            el.X = x;
            el.Y = y;
            el.Width = w;
            el.Height = h;
        }

        IsModified = true;
        RefreshOverlay();
        _dragCanvasDirty = true;
        if (!_dragRedrawTimer.IsEnabled)
            _dragRedrawTimer.Start();
    }

    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragMode != DragMode.None)
        {
            _dragRedrawTimer.Stop();
            _dragMode = DragMode.None;
            _snapCenterX = false;
            _snapCenterY = false;
            e.Pointer.Capture(null);
            if (_dragCanvasDirty)
            {
                _dragCanvasDirty = false;
                RefreshCanvas();
            }
            else
            {
                RefreshOverlay();
            }
            RefreshFilmstrip();
        }
    }

    private void OnCanvasDoubleTapped(object? sender, TappedEventArgs e)
    {
        var p = e.GetPosition(_overlayCanvas);
        double cx = p.X / _zoom;
        double cy = p.Y / _zoom;

        var hit = ActiveSlide.Elements
            .OrderByDescending(el => el.ZIndex)
            .FirstOrDefault(el => !el.Locked
                                  && el.Type is ElementType.Text or ElementType.Shape
                                  && cx >= el.X && cx <= el.X + el.Width
                                  && cy >= el.Y && cy <= el.Y + el.Height);

        if (hit is null) return;
        SelectElement(hit.Id);
        BeginInlineEdit(hit);
    }

    private void BeginInlineEdit(CanvasElementData el)
    {
        CommitInlineEdit();
        _inlineEditElementId = el.Id;
        double x = el.X * _zoom;
        double y = el.Y * _zoom;
        double w = Math.Max(80, el.Width * _zoom);
        double h = Math.Max(36, el.Height * _zoom);

        bool isLightText = false;
        if (Color.TryParse(el.TextColor, out var txtClr))
        {
            double lum = (0.299 * txtClr.R + 0.587 * txtClr.G + 0.114 * txtClr.B) / 255.0;
            isLightText = lum > 0.55;
        }

        var tb = new TextBox
        {
            Width = w,
            Height = h,
            Text = el.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontSize = Math.Clamp(el.FontSize * _zoom, 11, 64),
            FontWeight = el.Bold ? FontWeight.Bold : FontWeight.Normal,
            FontStyle = el.Italic ? FontStyle.Italic : FontStyle.Normal,
            Background = new SolidColorBrush(isLightText ? Color.FromArgb(235, 15, 23, 42) : Color.FromArgb(242, 255, 255, 255)),
            Foreground = new SolidColorBrush(isLightText ? Color.Parse("#F8FAFC") : Color.Parse("#0F172A")),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(6)
        };
        tb[!TextBox.BorderBrushProperty] = tb.GetResourceObservable("AccentBrush").ToBinding();
        Canvas.SetLeft(tb, x);
        Canvas.SetTop(tb, y);

        tb.KeyDown += (_, ke) =>
        {
            if (ke.Key == Key.Escape)
            {
                _inlineEditor = null;
                _inlineEditElementId = null;
                RefreshOverlay();
                ke.Handled = true;
            }
            else if (ke.Key == Key.Enter && ke.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                CommitInlineEdit();
                ke.Handled = true;
            }
        };
        tb.LostFocus += (_, _) => CommitInlineEdit();

        _inlineEditor = tb;
        RefreshOverlay();
        Dispatcher.UIThread.Post(() =>
        {
            tb.Focus();
            tb.SelectAll();
        });
    }

    private void CommitInlineEdit()
    {
        if (_inlineEditor is null) return;
        var tb = _inlineEditor;
        var targetId = _inlineEditElementId;
        _inlineEditor = null;
        _inlineEditElementId = null;

        if (!string.IsNullOrEmpty(targetId))
        {
            var el = ActiveSlide.Elements.FirstOrDefault(e => e.Id == targetId);
            var newText = tb.Text ?? string.Empty;
            if (el is not null && el.Text != newText)
            {
                PushUndoSnapshot();
                el.Text = newText;
                IsModified = true;
                RefreshCanvas();
                RefreshFilmstrip();
                if (_activeRailTab == RailTab.Text) RebuildDrawer();
            }
            else
            {
                RefreshOverlay();
            }
        }
        else
        {
            RefreshOverlay();
        }
    }

    private static (double X, double Y)[] GetHandleCenters(double x, double y, double w, double h) => new[]
    {
        (x, y),
        (x + w * 0.5, y),
        (x + w, y),
        (x + w, y + h * 0.5),
        (x + w, y + h),
        (x + w * 0.5, y + h),
        (x, y + h),
        (x, y + h * 0.5)
    };

    private DragMode HitTestHandle(CanvasElementData sel, double px, double py)
    {
        double x = sel.X * _zoom;
        double y = sel.Y * _zoom;
        double w = sel.Width * _zoom;
        double h = sel.Height * _zoom;
        var handles = GetHandleCenters(x, y, w, h);
        DragMode[] modes =
        {
            DragMode.ResizeNW, DragMode.ResizeN, DragMode.ResizeNE, DragMode.ResizeE,
            DragMode.ResizeSE, DragMode.ResizeS, DragMode.ResizeSW, DragMode.ResizeW
        };
        for (int i = 0; i < handles.Length; i++)
        {
            if (Math.Abs(px - handles[i].X) <= 9 && Math.Abs(py - handles[i].Y) <= 9)
                return modes[i];
        }
        return DragMode.None;
    }
    private void SelectElement(string? id)
    {
        _selectedId = id;
        RefreshOverlay();
        RebuildContextualToolbar();
        if (_activeRailTab is RailTab.Layers or RailTab.Text) RebuildDrawer();
    }

    // ─── Visual Slide Filmstrip ───

    private void RefreshFilmstrip()
    {
        _filmstripPanel.Children.Clear();

        var liveIds = new HashSet<string>(_slides.Count, StringComparer.Ordinal);
        foreach (var s in _slides) liveIds.Add(s.Id);
        foreach (var staleId in _slideThumbCache.Keys.Where(id => !liveIds.Contains(id)).ToList())
        {
            if (_slideThumbCache.Remove(staleId, out var staleBmp))
                staleBmp.Dispose();
        }

        for (int i = 0; i < _slides.Count; i++)
        {
            int idx = i;
            var s = _slides[i];
            bool active = i == _currentSlideIdx;

            bool wasDirty = _dirtySlideThumbs.Remove(s.Id);
            if (!_slideThumbCache.TryGetValue(s.Id, out var avBmp) || wasDirty)
            {
                avBmp?.Dispose();
                using var skThumb = SlideRenderer.RenderThumbnail(s, 136);
                avBmp = UiHelpers.ToAvaloniaBitmap(skThumb);
                _slideThumbCache[s.Id] = avBmp;
            }

            var img = new Image { Source = avBmp, Height = 42, Stretch = Stretch.Uniform };
            var numText = new TextBlock { Text = $"{i + 1}", FontSize = 9.5, FontWeight = FontWeight.Bold };
            numText[!TextBlock.ForegroundProperty] = numText.GetResourceObservable(active ? "TextOnAccentBrush" : "TableHeaderFgBrush").ToBinding();
            var numBadge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(3),
                Child = numText
            };
            numBadge[!Border.BackgroundProperty] = numBadge.GetResourceObservable(active ? "AccentBrush" : "TableHeaderBgBrush").ToBinding();

            var previewBox = new Grid
            {
                Height = 42,
                Children = { img, numBadge }
            };

            var captionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 3,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = s.Title,
                        FontSize = 10.5,
                        FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = s.Transition == SlideTransitionType.None ? 112 : 98
                    }
                }
            };
            if (s.Transition != SlideTransitionType.None)
            {
                var sparkle = AppIcons.Create(AppIconKey.Sparkles, 10);
                sparkle[!VectorIcon.IconBrushProperty] = sparkle.GetResourceObservable("AccentTextBrush").ToBinding();
                captionRow.Children.Add(sparkle);
            }

            var cardBtn = new Button
            {
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(active ? 2 : 1),
                Content = new StackPanel
                {
                    Spacing = 3,
                    Children = { previewBox, captionRow }
                }
            };
            cardBtn[!Button.BackgroundProperty] = cardBtn.GetResourceObservable(active ? "SelectedItemBgBrush" : "CardBgBrush").ToBinding();
            cardBtn[!Button.BorderBrushProperty] = cardBtn.GetResourceObservable(active ? "AccentBrush" : "CardBorderBrush").ToBinding();
            cardBtn.Click += (_, _) =>
            {
                CommitInlineEdit();
                _currentSlideIdx = idx;
                _selectedId = null;
                SyncSlideControls();
                RefreshCanvas(invalidateThumb: false);
                RefreshFilmstrip();
                RebuildContextualToolbar();
                if (_activeRailTab is RailTab.Background or RailTab.Layers) RebuildDrawer();
            };

            _filmstripPanel.Children.Add(cardBtn);
        }
    }

    // ─── Slide & Element Mutations ───

    private void AddBlankSlide()
    {
        CommitInlineEdit();
        PushUndoSnapshot();
        var s = SlideData.CreateBlank($"Slayt {_slides.Count + 1}", CurrentPagePreset);
        _slides.Insert(_currentSlideIdx + 1, s);
        _currentSlideIdx++;
        _selectedId = null;
        IsModified = true;
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
    }

    private void DuplicateCurrentSlide()
    {
        CommitInlineEdit();
        PushUndoSnapshot();
        var clone = ActiveSlide.Clone();
        clone.Id = Guid.NewGuid().ToString("N")[..12];
        clone.Title = ActiveSlide.Title + " (Kopya)";
        _slides.Insert(_currentSlideIdx + 1, clone);
        _currentSlideIdx++;
        _selectedId = null;
        IsModified = true;
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
    }

    private void MoveCurrentSlide(int delta)
    {
        int target = _currentSlideIdx + delta;
        if (target < 0 || target >= _slides.Count) return;
        CommitInlineEdit();
        PushUndoSnapshot();
        var s = _slides[_currentSlideIdx];
        _slides.RemoveAt(_currentSlideIdx);
        _slides.Insert(target, s);
        _currentSlideIdx = target;
        IsModified = true;
        UpdateSlideStatusChip();
        RefreshFilmstrip();
    }

    private void DeleteCurrentSlide()
    {
        if (_slides.Count <= 1) return;
        CommitInlineEdit();
        PushUndoSnapshot();
        _slides.RemoveAt(_currentSlideIdx);
        _currentSlideIdx = Math.Clamp(_currentSlideIdx, 0, _slides.Count - 1);
        _selectedId = null;
        IsModified = true;
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
    }

    private void AddTextElement(string text, double fontSize, bool bold, bool italic, string textColor, string fillColor, bool shadow)
    {
        PushUndoSnapshot();
        var s = ActiveSlide;
        int z = s.Elements.Count == 0 ? 1 : (int)Math.Round(s.Elements.Max(e => e.ZIndex)) + 1;
        var el = new CanvasElementData
        {
            Name = bold ? "Başlık" : "Metin",
            Type = ElementType.Text,
            X = s.Width * 0.15,
            Y = s.Height * 0.32,
            Width = s.Width * 0.70,
            Height = Math.Max(110, fontSize * 3.0),
            Text = text,
            FontSize = fontSize,
            Bold = bold,
            Italic = italic,
            TextColor = textColor,
            FillColor = fillColor,
            CornerRadius = fillColor != "#00000000" ? 16 : 0,
            ShadowEnabled = shadow,
            TextAlignment = "Center",
            ZIndex = z
        };
        s.Elements.Add(el);
        _selectedId = el.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    private void AddShapeElement(ShapeKind kind, string fillHex)
    {
        PushUndoSnapshot();
        var s = ActiveSlide;
        int z = s.Elements.Count == 0 ? 1 : (int)Math.Round(s.Elements.Max(e => e.ZIndex)) + 1;
        double sz = Math.Min(s.Width, s.Height) * 0.25;
        double w = kind is ShapeKind.BannerRibbon or ShapeKind.Line or ShapeKind.ArrowRight ? s.Width * 0.48 : sz;
        double h = kind == ShapeKind.Line ? 12 : (kind == ShapeKind.BannerRibbon ? s.Height * 0.12 : sz);
        var el = new CanvasElementData
        {
            Name = PagePresetHelper.GetShapeDisplayName(kind),
            Type = ElementType.Shape,
            ShapeKind = kind,
            X = (s.Width - w) * 0.5,
            Y = (s.Height - h) * 0.5,
            Width = w,
            Height = h,
            FillColor = kind == ShapeKind.Line ? "#00000000" : fillHex,
            StrokeColor = kind == ShapeKind.Line ? fillHex : "#FFFFFF",
            StrokeWidth = kind == ShapeKind.Line ? 6 : 2,
            CornerRadius = 16,
            ZIndex = z
        };
        s.Elements.Add(el);
        _selectedId = el.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    private void AddTableElement(int rows, int cols)
    {
        PushUndoSnapshot();
        var s = ActiveSlide;
        int z = s.Elements.Count == 0 ? 1 : (int)Math.Round(s.Elements.Max(e => e.ZIndex)) + 1;
        var cells = new List<List<string>>();
        for (int r = 0; r < rows; r++)
        {
            var row = new List<string>();
            for (int c = 0; c < cols; c++)
                row.Add(r == 0 ? $"Başlık {c + 1}" : $"Veri {r}.{c + 1}");
            cells.Add(row);
        }

        var el = new CanvasElementData
        {
            Name = $"{rows}×{cols} Tablo",
            Type = ElementType.Table,
            X = s.Width * 0.12,
            Y = s.Height * 0.22,
            Width = s.Width * 0.76,
            Height = s.Height * 0.56,
            FillColor = "#1E3A8A",
            StrokeColor = "#CBD5E1",
            StrokeWidth = 2,
            FontSize = 22,
            TableCells = cells,
            ZIndex = z
        };
        s.Elements.Add(el);
        _selectedId = el.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    private void AddSchoolLogoElement()
    {
        var profile = SchoolProfileStore.Load();
        if (string.IsNullOrWhiteSpace(profile.LogoBase64))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                _ = UiHelpers.ShowInfoAsync(w, "Okul Logosu Eksik", "Önce 'Okul Profili' sekmesinden okul logosu yükleyin.");
            return;
        }
        try
        {
            InsertEditedPhoto(Convert.FromBase64String(profile.LogoBase64), "Okul Logosu");
        }
        catch { }
    }

    private async Task AddImageFromFileAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Görsel Seç", ("Görseller", UiHelpers.ImagePatterns));
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            InsertEditedPhoto(bytes, System.IO.Path.GetFileNameWithoutExtension(path));
        }
        catch { }
    }

    private async Task AddMediaBoxAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Video / Ses Seç", ("Medya Dosyaları", VideoAndAudioBoxPatterns));
        if (string.IsNullOrEmpty(path)) return;
        PushUndoSnapshot();
        var s = ActiveSlide;
        int z = s.Elements.Count == 0 ? 1 : (int)Math.Round(s.Elements.Max(e => e.ZIndex)) + 1;
        var el = new CanvasElementData
        {
            Name = "Medya: " + System.IO.Path.GetFileName(path),
            Type = ElementType.Media,
            X = s.Width * 0.25,
            Y = s.Height * 0.25,
            Width = s.Width * 0.50,
            Height = s.Height * 0.50,
            MediaPath = path,
            Text = System.IO.Path.GetFileName(path),
            ZIndex = z
        };
        s.Elements.Add(el);
        _selectedId = el.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
    }

    private static readonly string[] VideoAndAudioBoxPatterns = { "*.mp4", "*.mkv", "*.mp3", "*.wav", "*.webm" };

    private async Task PickBackgroundImageAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Arka Plan Görseli Seç", ("Görseller", UiHelpers.BackgroundImagePatterns));
        if (string.IsNullOrEmpty(path)) return;
        PushUndoSnapshot();
        var bytes = await File.ReadAllBytesAsync(path);
        ActiveSlide.Background.Mode = BackgroundFillMode.Image;
        ActiveSlide.Background.ImageBase64 = Convert.ToBase64String(bytes);
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildDrawer();
    }

    private async Task ApplyTemplateAsync(string templateId)
    {
        var profile = SchoolProfileStore.Load();
        var tplSlides = SlideTemplateLibrary.BuildTemplate(templateId, CurrentPagePreset, profile);
        if (tplSlides.Count == 0) return;

        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var ans = await UiHelpers.ShowChoiceAsync(
                owner,
                "Şablon Uygulama",
                "Şablon sunuma nasıl uygulansın?",
                "Mevcut Desteye Ekle",
                "Sunumu Değiştir",
                "İptal");
            if (ans == "İptal") return;

            PushUndoSnapshot();
            if (ans == "Sunumu Değiştir")
            {
                _slides = tplSlides;
                _currentSlideIdx = 0;
            }
            else
            {
                _slides.AddRange(tplSlides);
                _currentSlideIdx = _slides.Count - tplSlides.Count;
            }
        }
        else
        {
            PushUndoSnapshot();
            _slides.AddRange(tplSlides);
        }

        _selectedId = null;
        IsModified = true;
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
    }

    private void ApplyPagePreset(PagePreset preset)
    {
        PushUndoSnapshot();
        CurrentPagePreset = preset;
        var (nw, nh) = PagePresetHelper.GetDimensions(preset);
        foreach (var s in _slides)
        {
            double rx = nw / Math.Max(1.0, s.Width);
            double ry = nh / Math.Max(1.0, s.Height);
            double rScale = Math.Min(rx, ry);
            foreach (var el in s.Elements)
            {
                el.X *= rx;
                el.Y *= ry;
                el.Width *= rx;
                el.Height *= ry;
                el.FontSize = Math.Clamp(Math.Round(el.FontSize * rScale), 8, 220);
            }
            s.Width = nw;
            s.Height = nh;
        }
        IsModified = true;
        UpdateSlideStatusChip();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
    }

    private void DetectPresetFromSlide(SlideData s)
    {
        if (Math.Abs(s.Width - 1600) < 20) CurrentPagePreset = PagePreset.Presentation_4_3;
        else if (Math.Abs(s.Width - 1240) < 20) CurrentPagePreset = PagePreset.Poster_A4_Portrait;
        else if (Math.Abs(s.Width - 1754) < 20) CurrentPagePreset = PagePreset.Poster_A4_Landscape;
        else if (Math.Abs(s.Width - 1080) < 20) CurrentPagePreset = PagePreset.Social_Square;
        else CurrentPagePreset = PagePreset.Presentation_16_9;

        _syncingControls = true;
        _presetCombo.SelectedIndex = (int)CurrentPagePreset;
        _syncingControls = false;
        UpdateSlideStatusChip();
    }

    private void SyncSlideControls()
    {
        _syncingControls = true;
        _slideTitleBox.Text = ActiveSlide.Title;
        _transitionCombo.SelectedIndex = (int)ActiveSlide.Transition;
        _notesBox.Text = ActiveSlide.SpeakerNotes;
        _syncingControls = false;
        UpdateSlideStatusChip();
    }

    private void UpdateSlideStatusChip()
    {
        string ratio = CurrentPagePreset switch
        {
            PagePreset.Presentation_16_9 => "16:9",
            PagePreset.Presentation_4_3 => "4:3",
            PagePreset.Poster_A4_Portrait => "A4 Dikey",
            PagePreset.Poster_A4_Landscape => "A4 Yatay",
            PagePreset.Social_Square => "1:1",
            _ => "16:9"
        };
        _slideStatusChip.Text = $"Slayt {_currentSlideIdx + 1}/{Math.Max(1, _slides.Count)} • {ratio}";
    }

    private void SetTextAlign(CanvasElementData el, string align)
    {
        PushUndoSnapshot();
        el.TextAlignment = align;
        IsModified = true;
        RefreshCanvas();
        RebuildContextualToolbar();
    }

    private void AlignElement(CanvasElementData el, int horiz, int vert)
    {
        PushUndoSnapshot();
        var s = ActiveSlide;
        if (horiz == 0) el.X = 0;
        else if (horiz == 1) el.X = (s.Width - el.Width) * 0.5;
        else if (horiz == 2) el.X = s.Width - el.Width;

        if (vert == 0) el.Y = 0;
        else if (vert == 1) el.Y = (s.Height - el.Height) * 0.5;
        else if (vert == 2) el.Y = s.Height - el.Height;

        IsModified = true;
        RefreshCanvas();
    }

    private void AdjustZOrder(int delta)
    {
        if (SelectedElement is not { } el) return;
        PushUndoSnapshot();
        var sorted = ActiveSlide.Elements.OrderBy(e => e.ZIndex).ToList();
        int idx = sorted.IndexOf(el);
        int target = Math.Clamp(idx + delta, 0, sorted.Count - 1);
        if (idx != target)
        {
            sorted.RemoveAt(idx);
            sorted.Insert(target, el);
            for (int i = 0; i < sorted.Count; i++) sorted[i].ZIndex = i + 1;
            IsModified = true;
            RefreshCanvas();
            RefreshFilmstrip();
        }
    }

    private void DuplicateSelectedElement()
    {
        if (SelectedElement is not { } el) return;
        PushUndoSnapshot();
        var clone = el.Clone();
        clone.Id = Guid.NewGuid().ToString("N")[..12];
        clone.Name = el.Name + " (Kopya)";
        clone.X += 36;
        clone.Y += 36;
        clone.Locked = false;
        clone.ZIndex = ActiveSlide.Elements.Max(e => e.ZIndex) + 1;
        ActiveSlide.Elements.Add(clone);
        _selectedId = clone.Id;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    private void DeleteSelectedElement()
    {
        if (SelectedElement is not { } el) return;
        PushUndoSnapshot();
        ActiveSlide.Elements.Remove(el);
        _selectedId = null;
        IsModified = true;
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        if (_activeRailTab == RailTab.Layers) RebuildDrawer();
    }

    // ─── Undo / Redo / Shortcuts ───

    private void PushUndoSnapshot()
    {
        _undoStack.Add(_slides.Select(s => s.Clone()).ToList());
        if (_undoStack.Count > 40) _undoStack.RemoveAt(0);
        _redoStack.Clear();
        UpdateUndoRedoButtons();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0) return;
        _redoStack.Add(_slides.Select(s => s.Clone()).ToList());
        _slides = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _currentSlideIdx = Math.Clamp(_currentSlideIdx, 0, Math.Max(0, _slides.Count - 1));
        _selectedId = null;
        foreach (var s in _slides) _dirtySlideThumbs.Add(s.Id);
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        RebuildDrawer();
        UpdateUndoRedoButtons();
        IsModified = true;
    }

    private void Redo()
    {
        if (_redoStack.Count == 0) return;
        _undoStack.Add(_slides.Select(s => s.Clone()).ToList());
        _slides = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _currentSlideIdx = Math.Clamp(_currentSlideIdx, 0, Math.Max(0, _slides.Count - 1));
        _selectedId = null;
        foreach (var s in _slides) _dirtySlideThumbs.Add(s.Id);
        SyncSlideControls();
        RefreshCanvas();
        RefreshFilmstrip();
        RebuildContextualToolbar();
        RebuildDrawer();
        UpdateUndoRedoButtons();
        IsModified = true;
    }

    private void UpdateUndoRedoButtons()
    {
        _undoBtn.IsEnabled = _undoStack.Count > 0;
        _redoBtn.IsEnabled = _redoStack.Count > 0;
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (_inlineEditor is not null) return;
        if (e.Source is TextBox || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return;

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && e.Key == Key.S) { SaveProjectRequested?.Invoke(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Z) { Undo(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Y) { Redo(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.D) { DuplicateSelectedElement(); e.Handled = true; return; }

        if (SelectedElement is { Locked: false } el)
        {
            double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 20 : 6;
            if (e.Key == Key.Delete) { DeleteSelectedElement(); e.Handled = true; }
            else if (e.Key == Key.Left) { el.X -= step; IsModified = true; RefreshCanvas(); e.Handled = true; }
            else if (e.Key == Key.Right) { el.X += step; IsModified = true; RefreshCanvas(); e.Handled = true; }
            else if (e.Key == Key.Up) { el.Y -= step; IsModified = true; RefreshCanvas(); e.Handled = true; }
            else if (e.Key == Key.Down) { el.Y += step; IsModified = true; RefreshCanvas(); e.Handled = true; }
        }
    }

    private void SetZoom(double next)
    {
        _zoom = Math.Clamp(next, 0.12, 1.80);
        UpdateZoomLabel();
        RefreshCanvas(invalidateThumb: false);
    }

    private void FitZoomToViewport(bool keepAutoFit = false)
    {
        if (_disposed) return;
        double bw = _viewportScroll.Bounds.Width;
        double bh = _viewportScroll.Bounds.Height;
        if (bw < 120 || bh < 120) return;

        double vw = Math.Max(220, bw - 32);
        double vh = Math.Max(110, bh - 32);
        double zx = vw / Math.Max(1.0, ActiveSlide.Width);
        double zy = vh / Math.Max(1.0, ActiveSlide.Height);
        double target = Math.Clamp(Math.Min(zx, zy), 0.12, 1.50);

        if (!keepAutoFit) _autoFitZoom = false;
        if (Math.Abs(target - _zoom) > 0.008)
        {
            SetZoom(target);
        }
    }

    private void UpdateZoomLabel() => _zoomLabel.Text = $"{(int)Math.Round(_zoom * 100)}%";

    // ─── File Export / Import ───

    private async Task ImportPptxAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "PowerPoint Dosyası Aç", ("PowerPoint Sunusu", UiHelpers.PptxOnlyPatterns));
        if (string.IsNullOrEmpty(path)) return;
        var res = await Task.Run(() => (Ok: PptxHandler.ImportPptx(path, out var slides, out var err), Slides: slides, Err: err));
        if (res.Ok)
        {
            SetSlides(res.Slides, markModified: true);
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "PPTX İçe Aktarma Hatası", res.Err);
        }
    }

    private async Task ExportPptxAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "PowerPoint Olarak Kaydet", BaseTabTitle + ".pptx", "pptx", "PowerPoint Sunusu", "*.pptx");
        if (string.IsNullOrEmpty(path)) return;
        var snapshot = ExportSlides();
        var res = await Task.Run(() => (Ok: PptxHandler.ExportPptx(snapshot, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Başarılı" : "Hata", res.Ok ? $"PowerPoint sunusu kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportPdfAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "PDF Olarak Kaydet", BaseTabTitle + ".pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var snapshot = ExportSlides();
        var res = await Task.Run(() => (Ok: SlideRenderer.ExportSlidesToPdf(snapshot, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Başarılı" : "Hata", res.Ok ? $"PDF dışa aktarıldı:\n{path}" : res.Err);
        }
    }

    private async Task ExportPngAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Aktif Slaydı PNG Kaydet", $"{BaseTabTitle}_Slayt{_currentSlideIdx + 1}.png", "png", "PNG Görsel", "*.png");
        if (string.IsNullOrEmpty(path)) return;
        var slideSnapshot = ActiveSlide.Clone();
        int wPx = (int)slideSnapshot.Width;
        int hPx = (int)slideSnapshot.Height;
        var res = await Task.Run(() => (Ok: SlideRenderer.ExportSlideToPng(slideSnapshot, path, wPx, hPx, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Başarılı" : "Hata", res.Ok ? $"PNG kaydedildi:\n{path}" : res.Err);
        }
    }

    // ─── Helpers ───

    private static string TransitionDisplayName(SlideTransitionType tr) => tr switch
    {
        SlideTransitionType.Fade => "Soluklaşma",
        SlideTransitionType.PushLeft => "Sola İtme",
        SlideTransitionType.PushUp => "Yukarı İtme",
        SlideTransitionType.WipeRight => "Sağa Silme",
        SlideTransitionType.ZoomIn => "Yakınlaşma",
        _ => "Geçiş Yok"
    };

    private static AppIconKey ElementIconKey(CanvasElementData el) => el.Type switch
    {
        ElementType.Text => AppIconKey.Type,
        ElementType.Shape => AppIconKey.Shapes,
        ElementType.Image => AppIconKey.Image,
        ElementType.Table => AppIconKey.Table,
        ElementType.Media => AppIconKey.Play,
        _ => AppIconKey.FileText
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ThemeManager.ThemeChanged -= _themeChangedHandler;
        _dragRedrawTimer.Stop();
        _canvasImage.Source = null;
        _canvasBitmap?.Dispose();
        _canvasBitmap = null;
        _filmstripPanel.Children.Clear();
        _drawerContent.Children.Clear();
        foreach (var bmp in _slideThumbCache.Values) bmp.Dispose();
        _slideThumbCache.Clear();
        foreach (var bmp in _templateThumbCache.Values) bmp.Dispose();
        _templateThumbCache.Clear();
        foreach (var bmp in _drawerBitmaps) bmp.Dispose();
        _drawerBitmaps.Clear();
        GC.SuppressFinalize(this);
    }
}

public class PresentationWindow : Window
{
    private readonly List<SlideData> _slides;
    private int _index;
    private bool _blackout;

    private readonly Image _prevImage = new() { Stretch = Stretch.Uniform };
    private readonly Image _currImage = new() { Stretch = Stretch.Uniform };
    private readonly TranslateTransform _currTranslate = new();
    private readonly ScaleTransform _currScale = new();
    private readonly TranslateTransform _prevTranslate = new();
    private readonly Border _blackoutOverlay = new() { Background = Brushes.Black, IsVisible = false };
    private readonly TextBlock _hudText = new() { Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeight.SemiBold };

    private Bitmap? _prevBitmap;
    private Bitmap? _currBitmap;
    private readonly DispatcherTimer _animTimer;
    private double _animProgress = 1.0;
    private SlideTransitionType _activeTransition = SlideTransitionType.None;

    public PresentationWindow(List<SlideData> slides, int startIndex = 0)
    {
        _slides = slides is { Count: > 0 } ? slides : new List<SlideData> { SlideData.CreateBlank() };
        _index = Math.Clamp(startIndex, 0, _slides.Count - 1);

        Title = "Sunum Gösterisi — Okul Stüdyo";
        Background = new SolidColorBrush(Color.Parse("#020617"));
        WindowState = WindowState.FullScreen;
        SystemDecorations = SystemDecorations.None;

        _currImage.RenderTransformOrigin = RelativePoint.Center;
        _currImage.RenderTransform = new TransformGroup { Children = { _currScale, _currTranslate } };
        _prevImage.RenderTransform = _prevTranslate;

        var hudBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(170, 15, 23, 42)),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 7),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(24),
            Child = _hudText
        };

        Content = new Grid
        {
            Children =
            {
                _prevImage,
                _currImage,
                _blackoutOverlay,
                hudBorder
            }
        };

        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _animTimer.Tick += OnAnimTick;

        KeyDown += OnPresKeyDown;
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) GoNext();
            else if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed) GoPrev();
        };
        Closed += (_, _) =>
        {
            _animTimer.Stop();
            _prevImage.Source = null;
            _currImage.Source = null;
            _prevBitmap?.Dispose();
            _currBitmap?.Dispose();
        };

        ShowCurrentSlide(animate: false);
    }

    private void GoNext()
    {
        if (_index < _slides.Count - 1)
        {
            _index++;
            ShowCurrentSlide(animate: true);
        }
    }

    private void GoPrev()
    {
        if (_index > 0)
        {
            _index--;
            ShowCurrentSlide(animate: true);
        }
    }

    private void ShowCurrentSlide(bool animate)
    {
        var slide = _slides[_index];
        double sw = Math.Max(1.0, slide.Width);
        double sh = Math.Max(1.0, slide.Height);
        double scale = Math.Min(1920.0 / sw, 1440.0 / sh);
        int w = Math.Max(1, (int)Math.Round(sw * scale));
        int h = Math.Max(1, (int)Math.Round(sh * scale));
        using var sk = SlideRenderer.RenderSlideToBitmap(slide, w, h);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);

        _prevImage.Source = null;
        _prevBitmap?.Dispose();
        _prevBitmap = _currBitmap;
        _prevImage.Source = _prevBitmap;

        _currBitmap = nextBmp;
        _currImage.Source = _currBitmap;

        _hudText.Text = $"Slayt {_index + 1} / {_slides.Count}  •  [→ / Boşluk] İleri   [←] Geri   [B] Karart   [Esc] Çık";

        _activeTransition = animate ? slide.Transition : SlideTransitionType.None;
        if (_activeTransition == SlideTransitionType.None || _prevBitmap is null)
        {
            _animProgress = 1.0;
            _animTimer.Stop();
            ApplyTransitionFrame(1.0);
        }
        else
        {
            _animProgress = 0.0;
            ApplyTransitionFrame(0.0);
            _animTimer.Start();
        }
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        _animProgress = Math.Min(1.0, _animProgress + 0.06);
        ApplyTransitionFrame(_animProgress);
        if (_animProgress >= 1.0)
        {
            _animTimer.Stop();
            _prevImage.IsVisible = false;
        }
    }

    private void ApplyTransitionFrame(double t)
    {
        double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
        double w = Bounds.Width > 100 ? Bounds.Width : 1920;
        double h = Bounds.Height > 100 ? Bounds.Height : 1080;

        _prevImage.IsVisible = t < 1.0 && _prevBitmap is not null;
        _prevImage.Opacity = 1.0;
        _currImage.Opacity = 1.0;
        _currScale.ScaleX = 1.0;
        _currScale.ScaleY = 1.0;
        _currTranslate.X = 0;
        _currTranslate.Y = 0;
        _prevTranslate.X = 0;
        _prevTranslate.Y = 0;
        _currImage.Clip = null;

        switch (_activeTransition)
        {
            case SlideTransitionType.Fade:
                _currImage.Opacity = ease;
                _prevImage.Opacity = 1.0 - ease;
                break;

            case SlideTransitionType.PushLeft:
                _currTranslate.X = (1.0 - ease) * w;
                _prevTranslate.X = -ease * w;
                break;

            case SlideTransitionType.PushUp:
                _currTranslate.Y = (1.0 - ease) * h;
                _prevTranslate.Y = -ease * h;
                break;

            case SlideTransitionType.WipeRight:
                _currImage.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(1, w * ease), h));
                break;

            case SlideTransitionType.ZoomIn:
                double sc = 0.84 + 0.16 * ease;
                _currScale.ScaleX = sc;
                _currScale.ScaleY = sc;
                _currImage.Opacity = ease;
                _prevImage.Opacity = 1.0 - ease * 0.85;
                break;
        }
    }

    private void OnPresKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Right or Key.Space or Key.Enter or Key.Down or Key.PageDown)
        {
            GoNext();
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Up or Key.PageUp)
        {
            GoPrev();
            e.Handled = true;
        }
        else if (e.Key == Key.B)
        {
            _blackout = !_blackout;
            _blackoutOverlay.IsVisible = _blackout;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
