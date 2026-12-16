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
    private readonly TextBlock _slideStatusChip = new() { VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Classes = { "muted" } };
    private readonly TextBlock _zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 42, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _undoBtn;
    private readonly Button _redoBtn;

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
        _undoBtn = UiHelpers.MakeButton("↩", null, Undo);
        _undoBtn.SetValue(ToolTip.TipProperty, "Geri Al (Ctrl+Z)");
        _redoBtn = UiHelpers.MakeButton("↪", null, Redo);
        _redoBtn.SetValue(ToolTip.TipProperty, "İleri Al (Ctrl+Y)");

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

        var applyTransAllBtn = UiHelpers.MakeButton("Geçişi Tüm Slaytlara Uygula", null, () =>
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
            Width = 250,
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Slayt Başlığı:", FontSize = 11.5, Classes = { "muted" } },
                _slideTitleBox,
                new TextBlock { Text = "Sayfa Boyutu / Oranı:", FontSize = 11.5, Classes = { "muted" } },
                _presetCombo,
                new TextBlock { Text = "Slayt Geçiş Efekti:", FontSize = 11.5, Classes = { "muted" } },
                _transitionCombo,
                applyTransAllBtn
            }
        };
        var slideSettingsBtn = new Button
        {
            Content = "⚙ Slayt Ayarları ▾",
            Flyout = new Flyout { Content = slideSettingsPanel }
        };

        var ioFlyout = new MenuFlyout();
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Farklı Kaydet (.toren)...", () => SaveProjectAsRequested?.Invoke()));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PPTX (PowerPoint) İçe Aktar...", () => _ = ImportPptxAsync()));
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PPTX (PowerPoint) Dışa Aktar...", () => _ = ExportPptxAsync()));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("PDF Kitapçık Olarak Kaydet...", () => _ = ExportPdfAsync()));
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Aktif Slaydı PNG Kaydet...", () => _ = ExportPngAsync()));
        ioFlyout.Items.Add(new Separator());
        ioFlyout.Items.Add(UiHelpers.MakeMenuItem("Tören & Sahne Akışına Gönder", () => SendToCeremonyConsoleRequested?.Invoke()));

        var ioBtn = new Button { Content = "Dosya ▾", Flyout = ioFlyout };

        var mainBar = new Border
        {
            Padding = new Thickness(10, 4),
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        mainBar.Bind(Border.BackgroundProperty, this.GetResourceObservable("CardBgBrush"));
        mainBar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        var leftTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeButton("💾 Kaydet", "primary", () => SaveProjectRequested?.Invoke()),
                ioBtn,
                new Border { Width = 1, Height = 22, Margin = new Thickness(2, 0), Background = new SolidColorBrush(Color.Parse("#CBD5E1")) },
                _undoBtn,
                _redoBtn
            }
        };

        var centerTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                slideSettingsBtn,
                _slideStatusChip
            }
        };

        var ceremonyShortcutBtn = UiHelpers.MakeButton("Tören ↗", null, () => SendToCeremonyConsoleRequested?.Invoke());
        ceremonyShortcutBtn.SetValue(ToolTip.TipProperty, "Sunumu Tören & Sahne Masası akışına gönder");
        var rightTop = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ceremonyShortcutBtn,
                UiHelpers.MakeButton("▶ Sunumu Başlat", "success", () => StartPresentationRequested?.Invoke(_currentSlideIdx))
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
            Padding = new Thickness(10, 3),
            BorderThickness = new Thickness(0, 0, 0, 1),
            MinHeight = 34,
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contextBarHost
            }
        };
        contextBarBorder.Bind(Border.BackgroundProperty, this.GetResourceObservable("RailBgBrush"));
        contextBarBorder.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        // Left Scrollable Compact Rail + Collapsible Drawer (closed by default for calm canvas)
        var railPanel = new StackPanel { Spacing = 2, Margin = new Thickness(4, 3) };
        railPanel.Children.Add(MakeRailButton(RailTab.Templates, "🎨", "Şablonlar"));
        railPanel.Children.Add(MakeRailButton(RailTab.Elements, "◆", "Bileşenler"));
        railPanel.Children.Add(MakeRailButton(RailTab.Text, "T", "Metin"));
        railPanel.Children.Add(MakeRailButton(RailTab.Media, "🖼", "Medya"));
        railPanel.Children.Add(MakeRailButton(RailTab.Background, "◐", "Arka Plan"));
        railPanel.Children.Add(MakeRailButton(RailTab.Layers, "☰", "Katmanlar"));

        var railScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = railPanel
        };

        var railBorder = new Border
        {
            Width = 64,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = railScroll
        };
        railBorder.Bind(Border.BackgroundProperty, this.GetResourceObservable("RailBgBrush"));
        railBorder.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        var drawerHeader = new DockPanel { Margin = new Thickness(12, 8, 8, 6) };
        var closeDrawerBtn = UiHelpers.MakeButton("✕", "ghost", () => SetDrawerOpen(false));
        closeDrawerBtn.Padding = new Thickness(6, 2);
        DockPanel.SetDock(closeDrawerBtn, Dock.Right);
        drawerHeader.Children.Add(closeDrawerBtn);
        drawerHeader.Children.Add(_drawerTitle);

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
            Width = 252,
            IsVisible = _drawerOpen,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = drawerGrid
        };
        _drawerBorder.Bind(Border.BackgroundProperty, this.GetResourceObservable("CardBgBrush"));
        _drawerBorder.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        // Center Canvas Viewport
        _canvasStage.Children.Add(_canvasImage);
        _canvasStage.Children.Add(_overlayCanvas);

        _canvasFrame = new Border
        {
            Child = _canvasStage,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12),
            CornerRadius = new CornerRadius(2),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(44, 15, 23, 42)
            })
        };

        _viewportScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _canvasFrame
        };
        _viewportScroll.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));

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
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new DockPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = "Konuşmacı Notları:",
                        FontWeight = FontWeight.SemiBold,
                        Margin = new Thickness(0, 0, 10, 0),
                        VerticalAlignment = VerticalAlignment.Top
                    },
                    _notesBox
                }
            }
        };
        _notesDrawer.Bind(Border.BackgroundProperty, this.GetResourceObservable("CardBgBrush"));
        _notesDrawer.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        var btnDupSlide = UiHelpers.MakeButton("⧉", null, DuplicateCurrentSlide);
        btnDupSlide.SetValue(ToolTip.TipProperty, "Aktif Slaydı Çoğalt");
        var btnPrevSlide = UiHelpers.MakeButton("◀", null, () => MoveCurrentSlide(-1));
        btnPrevSlide.SetValue(ToolTip.TipProperty, "Slaydı Sola Taşı");
        var btnNextSlide = UiHelpers.MakeButton("▶", null, () => MoveCurrentSlide(1));
        btnNextSlide.SetValue(ToolTip.TipProperty, "Slaydı Sağa Taşı");
        var btnDelSlide = UiHelpers.MakeButton("🗑", "danger", DeleteCurrentSlide);
        btnDelSlide.SetValue(ToolTip.TipProperty, "Aktif Slaydı Sil");

        var filmActionsLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            Children =
            {
                UiHelpers.MakeButton("+ Slayt", "primary", AddBlankSlide),
                btnDupSlide,
                btnPrevSlide,
                btnNextSlide,
                btnDelSlide
            }
        };

        var notesToggleBtn = UiHelpers.MakeButton("📝 Notlar", null, () =>
        {
            _notesOpen = !_notesOpen;
            _notesDrawer.IsVisible = _notesOpen;
        });

        var filmRightCluster = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Children =
            {
                notesToggleBtn,
                new Border { Width = 1, Height = 22, Margin = new Thickness(3, 0), Background = new SolidColorBrush(Color.Parse("#CBD5E1")) },
                UiHelpers.MakeButton("−", null, () => { _autoFitZoom = false; SetZoom(_zoom - 0.08); }),
                _zoomLabel,
                UiHelpers.MakeButton("+", null, () => { _autoFitZoom = false; SetZoom(_zoom + 0.08); }),
                UiHelpers.MakeButton("Sığdır", null, () => { _autoFitZoom = true; FitZoomToViewport(keepAutoFit: true); })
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
            Height = 84,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = filmDock
        };
        filmstripBorder.Bind(Border.BackgroundProperty, this.GetResourceObservable("RailBgBrush"));
        filmstripBorder.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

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

    // ─── Rail & Drawer Construction ───

    private Button MakeRailButton(RailTab tab, string icon, string label)
    {
        var btn = new Button
        {
            Width = 56,
            Height = 35,
            Padding = new Thickness(2, 2),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new StackPanel
            {
                Spacing = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = icon, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = label, FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }
                }
            }
        };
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
        (ShapeKind Kind, string Icon, string Hex)[] shapes =
        {
            (ShapeKind.Rectangle, "▭", "#2563EB"),
            (ShapeKind.RoundedRect, "▢", "#1D4ED8"),
            (ShapeKind.Ellipse, "●", "#0EA5E9"),
            (ShapeKind.Triangle, "▲", "#16A34A"),
            (ShapeKind.Diamond, "◆", "#7C3AED"),
            (ShapeKind.Star, "★", "#F59E0B"),
            (ShapeKind.ArrowRight, "➡", "#059669"),
            (ShapeKind.Line, "━", "#0F172A"),
            (ShapeKind.BannerRibbon, "🎀", "#DC2626"),
            (ShapeKind.BadgeRosette, "🏵", "#B45309")
        };

        foreach (var (kind, icon, hex) in shapes)
        {
            var btn = new Button
            {
                Margin = new Thickness(3),
                Padding = new Thickness(6, 9),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Spacing = 2,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = icon, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, Foreground = new SolidColorBrush(Color.Parse(hex)) },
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
                UiHelpers.MakeButton("+ 2×2 Bilgi Tablosu", null, () => AddTableElement(2, 2)),
                UiHelpers.MakeButton("+ 3×4 Tören Akış Tablosu", null, () => AddTableElement(4, 3)),
                UiHelpers.MakeButton("+ 4×4 Çizelge Tablosu", null, () => AddTableElement(4, 4))
            }
        };
        _drawerContent.Children.Add(tblRow);
    }

    private void BuildTextDrawer()
    {
        _drawerContent.Children.Add(UiHelpers.MakeButton("T  Ana Başlık Ekle (56 pt)", "primary", () =>
            AddTextElement("ANA BAŞLIK", 56, true, false, "#0F172A", "#00000000", false)));

        _drawerContent.Children.Add(UiHelpers.MakeButton("T  Alt Başlık Ekle (34 pt)", null, () =>
            AddTextElement("Alt Başlık Metni", 34, true, false, "#1E293B", "#00000000", false)));

        _drawerContent.Children.Add(UiHelpers.MakeButton("¶  Gövde Metni Ekle (24 pt)", null, () =>
            AddTextElement("Düzenlemek için metin kutusuna çift tıklayın...", 24, false, false, "#334155", "#00000000", false)));

        _drawerContent.Children.Add(UiHelpers.MakeButton("❝  Vurgulu Alıntı Kartı Ekle", null, () =>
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
        _drawerContent.Children.Add(UiHelpers.MakeButton("🖼  Bilgisayardan Görsel Ekle", "primary", () => _ = AddImageFromFileAsync()));
        _drawerContent.Children.Add(UiHelpers.MakeButton("🏫  Okul Profili Logosunu Ekle", null, AddSchoolLogoElement));
        _drawerContent.Children.Add(UiHelpers.MakeButton("🎬  Video / Ses Medya Kutusu", null, () => _ = AddMediaBoxAsync()));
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
        _drawerContent.Children.Add(UiHelpers.MakeButton("🖼  Arka Plan Görseli Seç", null, () => _ = PickBackgroundImageAsync()));
        _drawerContent.Children.Add(UiHelpers.MakeButton("Tüm Slaytlara Uygula", null, () =>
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
                Children =
                {
                    MakeTinyLayerBtn(el.Locked ? "🔒" : "🔓", () =>
                    {
                        PushUndoSnapshot();
                        el.Locked = !el.Locked;
                        IsModified = true;
                        RefreshOverlay();
                        RebuildContextualToolbar();
                        RebuildDrawer();
                    }),
                    MakeTinyLayerBtn("↑", () => { SelectElement(elId); AdjustZOrder(1); RebuildDrawer(); }),
                    MakeTinyLayerBtn("↓", () => { SelectElement(elId); AdjustZOrder(-1); RebuildDrawer(); }),
                    MakeTinyLayerBtn("✕", () => { SelectElement(elId); DeleteSelectedElement(); })
                }
            };
            DockPanel.SetDock(btns, Dock.Right);
            row.Children.Add(btns);

            var selectBtn = new Button
            {
                Classes = { "ghost" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(4, 3),
                Content = new TextBlock
                {
                    Text = $"{ElementGlyph(el)} {el.Name}",
                    FontSize = 12,
                    FontWeight = sel ? FontWeight.Bold : FontWeight.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis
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
                border.Bind(Border.BackgroundProperty, this.GetResourceObservable("SelectedItemBgBrush"));
                border.Bind(Border.BorderBrushProperty, this.GetResourceObservable("SelectedItemBorderBrush"));
            }
            else
            {
                border.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));
            }
            _drawerContent.Children.Add(border);
        }

        if (SelectedElement is { Type: ElementType.Table } tblEl)
        {
            _drawerContent.Children.Add(new TextBlock { Text = "Tablo Hücre Düzenleyici", FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 2) });
            var rows = tblEl.TableCells;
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
                        Width = 72,
                        Padding = new Thickness(4, 3),
                        FontSize = 11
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
                _drawerContent.Children.Add(rPanel);
            }

            var tableOps = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    UiHelpers.MakeButton("+ Satır", null, () =>
                    {
                        PushUndoSnapshot();
                        int cols = rows.Count > 0 ? Math.Max(1, rows[0].Count) : 2;
                        rows.Add(Enumerable.Repeat("Yeni Hücre", cols).ToList());
                        IsModified = true;
                        RefreshCanvas();
                        RebuildDrawer();
                    }),
                    UiHelpers.MakeButton("+ Sütun", null, () =>
                    {
                        PushUndoSnapshot();
                        foreach (var rowList in rows) rowList.Add("Sütun");
                        IsModified = true;
                        RefreshCanvas();
                        RebuildDrawer();
                    })
                }
            };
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
            _contextBarHost.Children.Add(UiHelpers.MakeButton("+ Başlık", null, () => AddTextElement("BAŞLIK METNİ", 52, true, false, "#0F172A", "#00000000", false)));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("+ Metin", null, () => AddTextElement("Yeni metin kutusu...", 24, false, false, "#334155", "#00000000", false)));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("+ Şekil", null, () => AddShapeElement(ShapeKind.RoundedRect, "#2563EB")));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("+ Görsel", null, () => _ = AddImageFromFileAsync()));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("+ Tablo", null, () => AddTableElement(3, 3)));
            _contextBarHost.Children.Add(new TextBlock
            {
                Text = "• Öğeye tıklayarak biçimlendirin, çift tıklayarak düzenleyin",
                Classes = { "muted" },
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            return;
        }

        _contextBarHost.HorizontalAlignment = HorizontalAlignment.Left;

        // Typography controls for Text / Shape / Table
        if (el.Type is ElementType.Text or ElementType.Shape or ElementType.Table)
        {
            var fontBox = new ComboBox { Width = 122 };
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

            var bBtn = UiHelpers.MakeButton("K", el.Bold ? "primary" : null, () => { PushUndoSnapshot(); el.Bold = !el.Bold; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); });
            bBtn.FontWeight = FontWeight.ExtraBold;
            bBtn.SetValue(ToolTip.TipProperty, "Kalın");
            var iBtn = UiHelpers.MakeButton("E", el.Italic ? "primary" : null, () => { PushUndoSnapshot(); el.Italic = !el.Italic; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); });
            iBtn.FontStyle = FontStyle.Italic;
            iBtn.SetValue(ToolTip.TipProperty, "Eğik");
            var uBtn = UiHelpers.MakeButton("A", el.Underline ? "primary" : null, () => { PushUndoSnapshot(); el.Underline = !el.Underline; IsModified = true; RefreshCanvas(); RebuildContextualToolbar(); });
            uBtn.SetValue(ToolTip.TipProperty, "Altı Çizili");
            _contextBarHost.Children.Add(bBtn);
            _contextBarHost.Children.Add(iBtn);
            _contextBarHost.Children.Add(uBtn);

            _contextBarHost.Children.Add(UiHelpers.MakeButton("⫷", el.TextAlignment == "Left" ? "primary" : null, () => SetTextAlign(el, "Left")));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("⫸", el.TextAlignment == "Center" ? "primary" : null, () => SetTextAlign(el, "Center")));
            _contextBarHost.Children.Add(UiHelpers.MakeButton("⫸|", el.TextAlignment == "Right" ? "primary" : null, () => SetTextAlign(el, "Right")));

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

        var shadowBtn = UiHelpers.MakeButton("Gölge", el.ShadowEnabled ? "primary" : null, () =>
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
            var b = UiHelpers.MakeButton(txt, null, () => AlignElement(el, h, v));
            b.Margin = new Thickness(2);
            b.FontSize = 11;
            b.Padding = new Thickness(6, 4);
            alignGrid.Children.Add(b);
        }
        AddAlignBtn("Sola", 0, -1);
        AddAlignBtn("Y. Ortala", 1, -1);
        AddAlignBtn("Sağa", 2, -1);
        AddAlignBtn("Üste", -1, 0);
        AddAlignBtn("D. Ortala", -1, 1);
        AddAlignBtn("Alta", -1, 2);

        var zRow = new UniformGrid { Columns = 2 };
        var btnFront = UiHelpers.MakeButton("↑ Öne Getir", null, () => AdjustZOrder(1));
        btnFront.Margin = new Thickness(0, 0, 3, 0);
        btnFront.FontSize = 11.5;
        var btnBack = UiHelpers.MakeButton("↓ Arkaya Gönder", null, () => AdjustZOrder(-1));
        btnBack.Margin = new Thickness(3, 0, 0, 0);
        btnBack.FontSize = 11.5;
        zRow.Children.Add(btnFront);
        zRow.Children.Add(btnBack);

        var arrangePanel = new StackPanel
        {
            Width = 232,
            Spacing = 8,
            Children =
            {
                opLbl,
                opSlider,
                new TextBlock { Text = "Sayfaya Hizala:", FontSize = 11.5, Classes = { "muted" } },
                alignGrid,
                new TextBlock { Text = "Katman Sırası:", FontSize = 11.5, Classes = { "muted" } },
                zRow
            }
        };
        _contextBarHost.Children.Add(new Button { Content = "Düzen ▾", Flyout = new Flyout { Content = arrangePanel } });

        var lockBtn = UiHelpers.MakeButton(el.Locked ? "🔒 Kilitli" : "🔓 Kilitle", el.Locked ? "primary" : null, () =>
        {
            PushUndoSnapshot();
            el.Locked = !el.Locked;
            IsModified = true;
            RefreshOverlay();
            RebuildContextualToolbar();
        });
        _contextBarHost.Children.Add(lockBtn);

        var dupBtn = UiHelpers.MakeButton("⧉", null, DuplicateSelectedElement);
        dupBtn.SetValue(ToolTip.TipProperty, "Çoğalt (Ctrl+D)");
        _contextBarHost.Children.Add(dupBtn);

        var delBtn = UiHelpers.MakeButton("🗑", "danger", DeleteSelectedElement);
        delBtn.SetValue(ToolTip.TipProperty, "Sil (Delete)");
        _contextBarHost.Children.Add(delBtn);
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
            BorderBrush = new SolidColorBrush(Color.Parse("#64748B")),
            Background = new SolidColorBrush(previewClr)
        };

        var panel = new StackPanel { Spacing = 8, Width = 196 };
        var grid = new UniformGrid { Columns = 7 };
        foreach (var hex in PaletteSwatches)
        {
            var sBtn = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.Parse(hex))
            };
            var hLocal = hex;
            sBtn.Click += (_, _) => onApply(hLocal);
            grid.Children.Add(sBtn);
        }
        panel.Children.Add(grid);

        var hexBox = new TextBox { Text = currentHex, Watermark = "#RRGGBB" };
        var applyHexBtn = UiHelpers.MakeButton("Uygula", "primary", () =>
        {
            if (!string.IsNullOrWhiteSpace(hexBox.Text)) onApply(hexBox.Text.Trim());
        });
        var clearBtn = UiHelpers.MakeButton("Şeffaf", null, () => onApply("#00000000"));
        panel.Children.Add(new DockPanel
        {
            Children =
            {
                applyHexBtn,
                clearBtn
            }
        });
        panel.Children.Insert(1, hexBox);

        return new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children = { swatch, new TextBlock { Text = caption, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center } }
            },
            Flyout = new Flyout { Content = panel }
        };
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
            Background = new SolidColorBrush(Color.FromArgb(242, 255, 255, 255)),
            Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
            BorderBrush = new SolidColorBrush(Color.Parse("#2563EB")),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(6)
        };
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
            var numBadge = new Border
            {
                Background = new SolidColorBrush(Color.Parse(active ? "#2563EB" : "#334155")),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(3),
                Child = new TextBlock { Text = $"{i + 1}", Foreground = Brushes.White, FontSize = 9.5, FontWeight = FontWeight.Bold }
            };

            var previewBox = new Grid
            {
                Height = 42,
                Children = { img, numBadge }
            };

            var trText = s.Transition == SlideTransitionType.None ? string.Empty : " ✨";
            var caption = new TextBlock
            {
                Text = s.Title + trText,
                FontSize = 10,
                FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 112
            };

            var cardBtn = new Button
            {
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(active ? 2.5 : 1),
                BorderBrush = new SolidColorBrush(Color.Parse(active ? "#2563EB" : "#CBD5E1")),
                Content = new StackPanel
                {
                    Spacing = 3,
                    Children = { previewBox, caption }
                }
            };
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

    private static string ElementGlyph(CanvasElementData el) => el.Type switch
    {
        ElementType.Text => "T",
        ElementType.Shape => "◆",
        ElementType.Image => "🖼",
        ElementType.Table => "▦",
        ElementType.Media => "▶",
        _ => "□"
    };

    private static Button MakeTinyLayerBtn(string text, Action onClick)
    {
        var btn = UiHelpers.MakeButton(text, "ghost", onClick);
        btn.Padding = new Thickness(5, 2);
        btn.FontSize = 11;
        return btn;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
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
