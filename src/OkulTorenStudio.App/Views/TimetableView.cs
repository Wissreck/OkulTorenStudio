using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Timetable;

namespace OkulTorenStudio.App.Views;

public class TimetableView : UserControl, IDisposable
{
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
    private static readonly string[] DayShorts = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    private static readonly string[] BlockPatternPresets = { "Otomatik", "2+2+2", "2+2+1", "2+2", "2+1", "2", "1+1", "1" };

    private static readonly char[] GuidanceExcludedDelimiters = { ',', ';', ' ', '-', '/' };
    private static readonly string[] TtProjPatterns = { "*.ttproj" };

    private TimetableDataset _dataset;
    private TimetableSolution _solution = new();
    private string _selectedClass = string.Empty;
    private string _selectedTeacherId = string.Empty;
    private string _teacherSearch = string.Empty;
    private (int Day, int Hour)? _pendingSwapSlot;
    private double _previewZoom = 1.0;
    private bool _suppressEvents;
    private bool _isSolving;
    private bool _previewDirty;
    private bool _disposed;
    private readonly TabControl _tabs = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly Action<AppTheme> _themeChangedHandler;

    // Shared Busy Overlay
    private readonly Border _busyOverlay;
    private readonly HarmonicDotLoader _solveLoader;

    // Compact Status Banner & KPI Metrics
    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;
    private readonly TextBlock _metricHours = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _metricScore = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _metricTeacherGaps = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _metricClassGaps = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _metricSameDay = new() { FontWeight = FontWeight.Bold };
    private readonly TextBlock _unplacedText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _warningsText = new() { FontSize = 11.5, TextWrapping = TextWrapping.Wrap, IsVisible = false };

    // Tab 0: Classes & Courses
    private readonly ListBox _classListBox = new() { MinHeight = 0, ClipToBounds = true };
    private readonly TextBox _newClassBox = new() { Watermark = "Yeni Şube (örn. 9-B)", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _selectedClassHeader = new() { Classes = { "sectionTitle" }, TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _classHomeroomCombo = new() { MinWidth = 170 };
    private readonly TextBox _addSubjBox = new() { Watermark = "Ders Adı", Width = 148 };
    private readonly ComboBox _addCourseTeacherCombo = new() { MinWidth = 152 };
    private readonly ComboBox _addCourseRoomCombo = new() { MinWidth = 128 };
    private readonly NumericUpDown _addCourseHoursUpDown = new() { Minimum = 1, Maximum = 16, Value = 2, Width = 104, FormatString = "0" };
    private readonly ComboBox _addCoursePatternCombo = new() { MinWidth = 104 };
    private readonly StackPanel _coursesHost = new() { Spacing = 6 };

    // Tab 1: Teachers & Rules (segmented switch)
    private readonly TextBlock _rulesSummaryLbl = new() { FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _teacherSearchBox = new() { Watermark = "Öğretmen veya branş ara..." };
    private readonly ListBox _teacherListBox = new() { MinHeight = 0, ClipToBounds = true };
    private readonly TextBox _tNameBox = new() { Watermark = "Öğretmen Adı Soyadı" };
    private readonly TextBox _tBranchBox = new() { Watermark = "Branş" };
    private readonly NumericUpDown _tMaxDailyUpDown = new() { Minimum = 1, Maximum = 12, Value = 6, Width = 104, FormatString = "0" };
    private readonly NumericUpDown _tMinEmptyDaysUpDown = new() { Minimum = 0, Maximum = 6, Value = 0, Width = 104, FormatString = "0" };
    private readonly WrapPanel _teacherEmptyDaysPanel = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _teacherMatrixGrid = new();

    private readonly TextBox _titleBox = new() { MinWidth = 260 };
    private readonly NumericUpDown _daysUpDown = new() { Minimum = 1, Maximum = 7, Value = 5, Width = 104, FormatString = "0" };
    private readonly NumericUpDown _hoursUpDown = new() { Minimum = 1, Maximum = 12, Value = 8, Width = 104, FormatString = "0" };
    private readonly CheckBox _guidanceEnabledCheck = new() { Content = "Zorunlu Rehberlik Saati Kuralı Aktif", IsChecked = true };
    private readonly TextBox _guidanceKeywordBox = new() { Width = 140, Watermark = "Rehberlik" };
    private readonly ComboBox _guidanceDayCombo = new() { MinWidth = 130 };
    private readonly NumericUpDown _guidanceHourUpDown = new() { Minimum = 1, Maximum = 12, Value = 6, Width = 100, FormatString = "0" };
    private readonly TextBox _guidanceExcludedBox = new() { Width = 140, Watermark = "örn. 11 veya 11, 12" };
    private readonly TextBox _newRoomBox = new() { Watermark = "Derslik / Laboratuvar adı", Width = 200 };
    private readonly StackPanel _roomsHost = new() { Spacing = 6 };

    // Tab 2: Interactive Timetable Grid
    private readonly ComboBox _gridViewModeCombo = new() { MinWidth = 150 };
    private readonly ComboBox _gridEntityCombo = new() { MinWidth = 185 };
    private readonly TextBlock _gridHintText = new() { Text = "İki hücreye tıklayarak yer değiştirin • Kilitli dersler korunur.", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Border _swapCancelBar;
    private readonly TextBlock _swapCancelText = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _scheduleGrid = new();

    // Tab 3: Live A4 Print Preview
    private readonly ComboBox _previewTargetCombo = new() { MinWidth = 200 };
    private readonly ComboBox _previewPageCombo = new() { MinWidth = 155 };
    private readonly TextBlock _previewZoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44, TextAlignment = TextAlignment.Center };
    private readonly Image _previewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public TimetableView()
    {
        _dataset = TimetableDataset.CreateSample();
        (_busyOverlay, _solveLoader, _) = UiHelpers.CreateBusyOverlay("Ders programı dağıtılıyor...");
        _warningsText[!TextBlock.ForegroundProperty] = _warningsText.GetResourceObservable("WarningBrush").ToBinding();
        _unplacedText[!TextBlock.ForegroundProperty] = _unplacedText.GetResourceObservable("DangerBrush").ToBinding();

        _swapCancelBar = new Border
        {
            IsVisible = false,
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 4),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    _swapCancelText,
                    UiHelpers.MakeButton("İptal (Esc)", "compact", CancelPendingSwap)
                }
            }
        };
        _swapCancelBar[!Border.BackgroundProperty] = this.GetResourceObservable("AccentSoftBrush").ToBinding();
        _swapCancelBar[!Border.BorderBrushProperty] = this.GetResourceObservable("AccentBrush").ToBinding();
        _swapCancelText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("AccentTextBrush").ToBinding();

        var root = new Grid
        {
            Margin = new Thickness(12, 8, 12, 10),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };

        // Single-row Module Header Bar
        var fileFlyout = new MenuFlyout();
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Aç (.ttproj)...", () => _ = OpenProjectAsync(), AppIconKey.FolderOpen));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Kaydet (.ttproj)...", () => _ = SaveProjectAsync(), AppIconKey.Save));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("PDF / Excel Program İçe Aktar...", () => _ = ImportFullTimetableFromFileAsync(), AppIconKey.Upload));
        fileFlyout.Items.Add(new Separator());
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("MEB Ortaokul (5-8. Sınıflar • 40 Saat)", () => LoadPreset(TimetableDataset.CreateMebMiddleSchoolSample()), AppIconKey.School));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("MEB Anadolu Lisesi (9-12. Sınıflar • 40 Saat)", () => LoadPreset(TimetableDataset.CreateMebHighSchoolSample()), AppIconKey.School));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Boş 8 Derslik Taslak", () => LoadPreset(new TimetableDataset
        {
            Title = "Yeni Haftalık Ders Programı",
            NumDays = 5,
            HoursPerDay = 8,
            Classes = new List<string> { "9-A" }
        }), AppIconKey.FileText));

        var exportFlyout = new MenuFlyout();
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("PDF Belgesi İndir...", () => _ = ExportPdfAsync(), AppIconKey.FileText));
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("Word Belgesi (.docx) İndir...", () => _ = ExportDocxAsync(), AppIconKey.Download));

        var headerIcon = AppIcons.Create(AppIconKey.Timetable, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Haftalık Ders Programı", Classes = { "h2" }, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                UiHelpers.MakeDropdownButton(AppIconKey.FolderOpen, "Dosya", fileFlyout, tooltip: "Proje aç/kaydet, içe aktar veya MEB şablonu yükle")
            }
        };

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Play, "Otomatik Dağıt", "primary", () => _ = RunSolveAsync(preserveLocks: true), "Kilitli dersleri koruyarak tüm programı otomatik dağıt", 14),
                UiHelpers.MakeDropdownButton(AppIconKey.Export, "Dışa Aktar", exportFlyout, tooltip: "PDF veya Word olarak dışa aktar")
            }
        };

        var topToolbar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);
        Grid.SetRow(topToolbar, 0);
        root.Children.Add(topToolbar);

        // Compact 1-Row Status & KPI Banner
        var metricsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                MakeKpiBadge("Yerleştirme:", _metricHours),
                MakeKpiBadge("Kalite:", _metricScore),
                MakeKpiBadge("Öğrt. Boş:", _metricTeacherGaps),
                MakeKpiBadge("Sınıf Boş:", _metricClassGaps),
                MakeKpiBadge("Aynı Gün:", _metricSameDay)
            }
        };

        Border coreBanner;
        (coreBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner(metricsRow);
        coreBanner.BorderThickness = new Thickness(0);
        coreBanner.Padding = new Thickness(0);
        coreBanner.Background = Brushes.Transparent;

        _statusBanner = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 6),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 6, 0, 0),
            Child = new StackPanel
            {
                Spacing = 3,
                Children = { coreBanner, _warningsText, _unplacedText }
            }
        };
        Grid.SetRow(_statusBanner, 1);
        root.Children.Add(_statusBanner);

        // Standardized 4-Step Tabs
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.School, "1. Sınıflar & Dersler"), Content = BuildClassesCoursesTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Users, "2. Öğretmen & Kurallar"), Content = BuildTeachersAndRulesTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Calendar, "3. Haftalık Program"), Content = BuildInteractiveGridTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Printer, "4. Önizle & Yazdır"), Content = BuildLivePreviewTab() });
        _tabs.SelectionChanged += (_, _) =>
        {
            if (_tabs.SelectedIndex == 3) RefreshLivePreviewBitmap();
        };
        EffectiveViewportChanged += (_, _) =>
        {
            if (_previewDirty && _tabs.SelectedIndex == 3 && IsEffectivelyVisible)
                RefreshLivePreviewBitmap();
        };
        Grid.SetRow(_tabs, 2);
        root.Children.Add(_tabs);

        Grid.SetRow(_busyOverlay, 0);
        Grid.SetRowSpan(_busyOverlay, 3);
        root.Children.Add(_busyOverlay);

        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _pendingSwapSlot is not null)
            {
                CancelPendingSwap();
                e.Handled = true;
            }
        };

        _themeChangedHandler = _ =>
        {
            if (_disposed) return;
            RebuildCoursesForSelectedClass();
            RebuildTeacherList();
            RebuildTeacherMatrix();
            RebuildInteractiveGrid();
        };
        ThemeManager.ThemeChanged += _themeChangedHandler;

        SyncAllFromDataset();
        RunSolve(preserveLocks: false);
    }

    public void SelectTab(int index)
    {
        if (index >= 0 && index < _tabs.ItemCount)
            _tabs.SelectedIndex = index;
    }

    private void CancelPendingSwap()
    {
        _pendingSwapSlot = null;
        UpdateSwapCancelBar();
        RebuildInteractiveGrid();
    }

    private void UpdateSwapCancelBar()
    {
        bool active = _pendingSwapSlot is not null;
        _swapCancelBar.IsVisible = active;
        _gridHintText.IsVisible = !active;
        if (_pendingSwapSlot is { } slot)
            _swapCancelText.Text = $"Seçili: {DayShorts[slot.Day % DayShorts.Length]} {slot.Hour + 1}. Ders — Hedef hücreye tıklayın";
    }

    // ─── Tab 0: Classes & Courses ───

    private Control BuildClassesCoursesTab()
    {
        _classListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_classListBox.SelectedItem is ListBoxItem li && li.Tag is string cls)
            {
                _selectedClass = cls;
                RebuildCoursesForSelectedClass();
            }
        };

        _newClassBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                AddNewClass();
                e.Handled = true;
            }
        };

        _addSubjBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                AddCourseToSelectedClass();
                e.Handled = true;
            }
        };

        var addRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var addClassBtn = UiHelpers.MakeIconButton(AppIconKey.Plus, "Ekle", "primary compact", AddNewClass, iconSize: 13);
        addClassBtn.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_newClassBox, 0);
        Grid.SetColumn(addClassBtn, 1);
        addRow.Children.Add(_newClassBox);
        addRow.Children.Add(addClassBtn);

        var bulkRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var btnImportClasses = UiHelpers.MakeIconButton(AppIconKey.Upload, "PDF / Liste", "compact", () => _ = ImportClassesFromFileAsync(), "PDF/Excel/CSV dosyasından şube al", 13);
        var btnBulkClasses = UiHelpers.MakeIconButton(AppIconKey.Wizard, "Toplu Şube", "compact", () => _ = OpenBulkClassGeneratorAsync(), "Hızlı toplu şube oluştur", 13);
        btnImportClasses.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnBulkClasses.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnImportClasses, 0);
        Grid.SetColumn(btnBulkClasses, 2);
        bulkRow.Children.Add(btnImportClasses);
        bulkRow.Children.Add(btnBulkClasses);

        var manageRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var btnRename = UiHelpers.MakeIconButton(AppIconKey.Edit, "Ad Değiştir", "compact", () => _ = RenameSelectedClassAsync(), "Seçili şubeyi yeniden adlandır", 13);
        var btnDeleteCls = UiHelpers.MakeIconButton(AppIconKey.Trash, "Şubeyi Sil", "danger compact", () => _ = DeleteSelectedClassAsync(), "Seçili şubeyi sil", 13);
        btnRename.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnDeleteCls.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnRename, 0);
        Grid.SetColumn(btnDeleteCls, 2);
        manageRow.Children.Add(btnRename);
        manageRow.Children.Add(btnDeleteCls);

        var leftLayout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            ClipToBounds = true
        };
        var leftTitle = new TextBlock { Text = "Şubeler (Ders Yükü)", Classes = { "sectionTitle" }, Margin = new Thickness(0, 0, 0, 4) };
        Grid.SetRow(leftTitle, 0);
        _classListBox.Margin = new Thickness(0, 2, 0, 4);
        Grid.SetRow(_classListBox, 1);
        var leftFooter = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { addRow, bulkRow, manageRow }
        };
        Grid.SetRow(leftFooter, 2);
        leftLayout.Children.Add(leftTitle);
        leftLayout.Children.Add(_classListBox);
        leftLayout.Children.Add(leftFooter);

        var leftCard = UiHelpers.CreateCard(leftLayout, 10);
        leftCard.Margin = new Thickness(0, 0, 2, 0);
        leftCard.ClipToBounds = true;

        foreach (var pat in BlockPatternPresets) _addCoursePatternCombo.Items.Add(pat);
        _addCoursePatternCombo.SelectedIndex = 0;

        _classHomeroomCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents || string.IsNullOrWhiteSpace(_selectedClass)) return;
            var selectedName = (_classHomeroomCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
            _dataset.SetHomeroomTeacher(_selectedClass, selectedName);
            RebuildClassList();
            UpdateSelectedClassHeader();
        };

        _selectedClassHeader.VerticalAlignment = VerticalAlignment.Center;
        var homeroomRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "Sınıf Öğretmeni:", Classes = { "muted" }, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center },
                _classHomeroomCombo
            }
        };

        var addCourseBar = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(12, 10),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    UiHelpers.MakeWrapRow(10, 4, _selectedClassHeader, homeroomRow),
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            MakeLabeled("Ders Adı:", _addSubjBox),
                            MakeLabeled("Öğretmen:", _addCourseTeacherCombo),
                            MakeLabeled("Derslik / Lab:", _addCourseRoomCombo),
                            MakeLabeled("Saat:", _addCourseHoursUpDown),
                            MakeLabeled("Blok Dağılımı:", _addCoursePatternCombo),
                            UiHelpers.MakeIconButton(AppIconKey.Plus, "Dersi Ekle", "primary", AddCourseToSelectedClass, iconSize: 13).Also(b => b.Margin = new Thickness(0, 18, 0, 0))
                        }
                    }
                }
            }
        };

        var rightGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(2, 0, 0, 0) };
        Grid.SetRow(addCourseBar, 0);
        var courseScroll = new ScrollViewer { Margin = new Thickness(0, 8, 0, 0), Content = _coursesHost };
        Grid.SetRow(courseScroll, 1);
        rightGrid.Children.Add(addCourseBar);
        rightGrid.Children.Add(courseScroll);

        var split = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions
            {
                new ColumnDefinition(256, GridUnitType.Pixel) { MinWidth = 215, MaxWidth = 360 },
                new ColumnDefinition(6, GridUnitType.Pixel),
                new ColumnDefinition(1, GridUnitType.Star)
            }
        };
        var splitter = new GridSplitter { Width = 6, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(rightGrid, 2);
        split.Children.Add(leftCard);
        split.Children.Add(splitter);
        split.Children.Add(rightGrid);
        return split;
    }

    // ─── Tab 1: Teachers & Rules (Segmented Sub-view) ───

    private Control BuildTeachersAndRulesTab()
    {
        var teachersView = BuildTeachersTab();
        var rulesView = BuildRoomsSettingsTab();
        rulesView.IsVisible = false;

        var segTeachers = new ToggleButton
        {
            Classes = { "segment" },
            IsChecked = true,
            Content = UiHelpers.MakeTabHeader(AppIconKey.Users, "Öğretmenler & Müsaitlik")
        };
        var segRules = new ToggleButton
        {
            Classes = { "segment" },
            IsChecked = false,
            Content = UiHelpers.MakeTabHeader(AppIconKey.Sliders, "Derslikler & Kurallar")
        };

        bool switching = false;
        void SelectSub(bool showTeachers)
        {
            if (switching) return;
            switching = true;
            segTeachers.IsChecked = showTeachers;
            segRules.IsChecked = !showTeachers;
            teachersView.IsVisible = showTeachers;
            rulesView.IsVisible = !showTeachers;
            switching = false;
        }

        segTeachers.Click += (_, _) => SelectSub(true);
        segRules.Click += (_, _) => SelectSub(false);

        var segmentHost = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                Children = { segTeachers, segRules }
            }
        };
        segmentHost[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
        segmentHost[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        var topBar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Margin = new Thickness(0, 0, 0, 8),
            Child = UiHelpers.CreateResponsiveBar(segmentHost, _rulesSummaryLbl)
        };

        var contentHost = new Grid();
        contentHost.Children.Add(teachersView);
        contentHost.Children.Add(rulesView);

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(contentHost, 1);
        root.Children.Add(topBar);
        root.Children.Add(contentHost);
        return root;
    }

    private void UpdateRulesSummary()
    {
        var g = _dataset.GuidanceRule;
        string rehText = (g is { Enabled: true })
            ? $"Rehberlik: {DayShorts[Math.Clamp(g.Day, 0, 6)]} {g.Hour + 1}. ders"
            : "Rehberlik kuralı kapalı";
        _rulesSummaryLbl.Text = $"{_dataset.NumDays} gün × {_dataset.HoursPerDay} saat • {_dataset.Rooms.Count} özel derslik • {rehText}";
    }

    // ─── Tab 1A: Teachers & Availability Matrix ───

    private Control BuildTeachersTab()
    {
        _teacherSearchBox.TextChanged += (_, _) =>
        {
            _teacherSearch = _teacherSearchBox.Text?.Trim() ?? string.Empty;
            RebuildTeacherList();
        };

        _teacherListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_teacherListBox.SelectedItem is ListBoxItem li && li.Tag is string id)
            {
                _selectedTeacherId = id;
                LoadSelectedTeacherEditor();
            }
        };

        var importRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*") };
        var btnImpFile = UiHelpers.MakeIconButton(AppIconKey.Upload, "PDF / Excel Al", "compact", () => _ = ImportTeachersFromFileAsync(), iconSize: 13);
        var btnPasteTeachers = UiHelpers.MakeIconButton(AppIconKey.Copy, "Liste Yapıştır", "compact", () => _ = BulkPasteTeachersAsync(), iconSize: 13);
        btnImpFile.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnPasteTeachers.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnImpFile, 0);
        Grid.SetColumn(btnPasteTeachers, 2);
        importRow.Children.Add(btnImpFile);
        importRow.Children.Add(btnPasteTeachers);

        var leftHeader = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new TextBlock { Text = "Öğretmen Kadrosu", Classes = { "sectionTitle" } },
                importRow,
                _teacherSearchBox
            }
        };

        var leftFooter = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,Auto"), Margin = new Thickness(0, 6, 0, 0) };
        var btnNewT = UiHelpers.MakeIconButton(AppIconKey.Plus, "Yeni Öğretmen", "primary compact", AddNewTeacher, iconSize: 13);
        var btnDelT = UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", DeleteSelectedTeacher, iconSize: 13);
        btnNewT.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(btnNewT, 0);
        Grid.SetColumn(btnDelT, 2);
        leftFooter.Children.Add(btnNewT);
        leftFooter.Children.Add(btnDelT);

        var leftLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), ClipToBounds = true };
        Grid.SetRow(leftHeader, 0);
        Grid.SetRow(_teacherListBox, 1);
        Grid.SetRow(leftFooter, 2);
        leftLayout.Children.Add(leftHeader);
        leftLayout.Children.Add(_teacherListBox);
        leftLayout.Children.Add(leftFooter);

        var leftCard = UiHelpers.CreateCard(leftLayout, 10);
        leftCard.Margin = new Thickness(0, 0, 2, 0);
        leftCard.ClipToBounds = true;

        _tNameBox.TextChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (SelectedTeacher is { } t && !string.IsNullOrWhiteSpace(_tNameBox.Text))
            {
                var nextName = _tNameBox.Text.Trim();
                var prevName = t.Name;
                if (!string.Equals(prevName, nextName, StringComparison.Ordinal))
                {
                    t.Name = nextName;
                    RenameHomeroomTeacherReferences(prevName, nextName);
                }
            }
        };
        _tNameBox.LostFocus += (_, _) =>
        {
            if (SelectedTeacher is { } t && !string.IsNullOrWhiteSpace(_tNameBox.Text))
            {
                var nextName = _tNameBox.Text.Trim();
                RenameHomeroomTeacherReferences(t.Name, nextName);
                t.Name = nextName;
                RebuildTeacherList();
                RefreshTeacherRoomCombos();
                RebuildClassList();
                UpdateSelectedClassHeader();
            }
        };
        _tNameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && SelectedTeacher is { } t && !string.IsNullOrWhiteSpace(_tNameBox.Text))
            {
                var nextName = _tNameBox.Text.Trim();
                RenameHomeroomTeacherReferences(t.Name, nextName);
                t.Name = nextName;
                RebuildTeacherList();
                RefreshTeacherRoomCombos();
                RebuildClassList();
                UpdateSelectedClassHeader();
                e.Handled = true;
            }
        };
        _tBranchBox.TextChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (SelectedTeacher is { } t)
                t.Branch = _tBranchBox.Text?.Trim() ?? string.Empty;
        };
        _tBranchBox.LostFocus += (_, _) =>
        {
            if (SelectedTeacher is { } t)
            {
                t.Branch = _tBranchBox.Text?.Trim() ?? string.Empty;
                RebuildTeacherList();
                RefreshTeacherRoomCombos();
            }
        };
        _tBranchBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && SelectedTeacher is { } t)
            {
                t.Branch = _tBranchBox.Text?.Trim() ?? string.Empty;
                RebuildTeacherList();
                RefreshTeacherRoomCombos();
                e.Handled = true;
            }
        };
        _tMaxDailyUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressEvents || SelectedTeacher is not { } t || !_tMaxDailyUpDown.Value.HasValue) return;
            t.MaxDailyHours = (int)_tMaxDailyUpDown.Value.Value;
        };
        _tMinEmptyDaysUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressEvents || SelectedTeacher is not { } t || !_tMinEmptyDaysUpDown.Value.HasValue) return;
            t.MinEmptyDays = (int)_tMinEmptyDaysUpDown.Value.Value;
            RebuildTeacherList();
        };

        var emptyDaySection = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = "Sabit Boş Günler (Tek tıkla tüm günü boş bırakın):", Classes = { "muted" }, FontSize = 11.5 },
                _teacherEmptyDaysPanel
            }
        };

        var teacherEditorCard = UiHelpers.CreateCard(new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            Children =
            {
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 0, 0, 10),
                    Children =
                    {
                        MakeLabeled("Ad Soyad:", _tNameBox.Also(tb => tb.Width = 185)),
                        MakeLabeled("Branş:", _tBranchBox.Also(tb => tb.Width = 148)),
                        MakeLabeled("Günlük Maks Ders:", _tMaxDailyUpDown),
                        MakeLabeled("En Az Boş Gün:", _tMinEmptyDaysUpDown),
                        UiHelpers.MakeButton("Tüm Günleri Aç", "compact", () => SetTeacherAllClosed(false)).Also(b => b.Margin = new Thickness(0, 18, 6, 0)),
                        UiHelpers.MakeButton("Tümünü Kapat", "compact", () => SetTeacherAllClosed(true)).Also(b => b.Margin = new Thickness(0, 18, 0, 0))
                    }
                },
                emptyDaySection.Also(c => { c.Margin = new Thickness(0, 0, 0, 10); Grid.SetRow(c, 1); }),
                new TextBlock { Text = "Müsaitlik Matrisi (Saat bazlı veya gün başlığına tıklayarak kapatıp açabilirsiniz):", Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }.Also(c => Grid.SetRow(c, 2)),
                new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = _teacherMatrixGrid
                }.Also(c => Grid.SetRow(c, 3))
            }
        });
        teacherEditorCard.Margin = new Thickness(2, 0, 0, 0);

        var split = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions
            {
                new ColumnDefinition(278, GridUnitType.Pixel) { MinWidth = 230, MaxWidth = 380 },
                new ColumnDefinition(6, GridUnitType.Pixel),
                new ColumnDefinition(1, GridUnitType.Star)
            }
        };
        var splitter = new GridSplitter { Width = 6, ResizeDirection = GridResizeDirection.Columns };
        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(teacherEditorCard, 2);
        split.Children.Add(leftCard);
        split.Children.Add(splitter);
        split.Children.Add(teacherEditorCard);
        return split;
    }

    // ─── Tab 2: Interactive Timetable Grid + Block Locking ───

    private Control BuildInteractiveGridTab()
    {
        _gridViewModeCombo.Items.Add(new ComboBoxItem { Content = "Sınıf Görünümü", Tag = "class" });
        _gridViewModeCombo.Items.Add(new ComboBoxItem { Content = "Öğretmen Görünümü", Tag = "teacher" });
        _gridViewModeCombo.Items.Add(new ComboBoxItem { Content = "Derslik Görünümü", Tag = "room" });
        _gridViewModeCombo.SelectedIndex = 0;
        _gridViewModeCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _pendingSwapSlot = null;
            UpdateSwapCancelBar();
            RefreshGridEntities();
            RebuildInteractiveGrid();
        };

        _gridEntityCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _pendingSwapSlot = null;
            UpdateSwapCancelBar();
            RebuildInteractiveGrid();
        };

        var rightBarHost = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _gridHintText, _swapCancelBar }
        };

        var bar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Görünüm:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    _gridViewModeCombo,
                    _gridEntityCombo,
                    UiHelpers.MakeIconButton(AppIconKey.Unlock, "Tüm Kilitleri Aç", "compact", UnlockAllPlacements, "Sabitlenen tüm derslerin kilidini aç", 13)),
                rightBarHost)
        };

        var gridHost = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _scheduleGrid
        };
        UiHelpers.BindViewportMinWidth(gridHost, _scheduleGrid);

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(bar, 0);
        Grid.SetRow(gridHost, 1);
        layout.Children.Add(bar);
        layout.Children.Add(gridHost);
        return layout;
    }

    // ─── Tab 3: Live A4 Print Preview ───

    private Control BuildLivePreviewTab()
    {
        _previewTargetCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            RefreshPreviewPageChoices();
            RefreshLivePreviewBitmap();
        };
        _previewPageCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            RefreshLivePreviewBitmap();
        };

        var topBar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Kapsam:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    _previewTargetCombo,
                    new TextBlock { Text = "Sayfa:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    _previewPageCombo),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomOut, "Uzaklaştır", () => { _previewZoom = Math.Clamp(_previewZoom - 0.15, 0.55, 1.8); RefreshLivePreviewBitmap(); }, styleClass: "ghost", iconSize: 15, buttonSize: 30),
                        _previewZoomLabel,
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomIn, "Yakınlaştır", () => { _previewZoom = Math.Clamp(_previewZoom + 0.15, 0.55, 1.8); RefreshLivePreviewBitmap(); }, styleClass: "ghost", iconSize: 15, buttonSize: 30)
                    }
                })
        };

        var paperFrame = new Border
        {
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(24),
            Padding = new Thickness(4),
            CornerRadius = new CornerRadius(3),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(46, 15, 23, 42)
            }),
            Child = _previewImage
        };

        var deskScroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = paperFrame
        };
        deskScroll.Bind(BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(topBar, 0);
        Grid.SetRow(deskScroll, 1);
        root.Children.Add(topBar);
        root.Children.Add(deskScroll);
        return root;
    }

    // ─── Tab 5 (index 4): Rooms & General Settings ───

    private Control BuildRoomsSettingsTab()
    {
        _titleBox.TextChanged += (_, _) =>
        {
            if (!_suppressEvents && _titleBox.Text is not null)
                _dataset.Title = _titleBox.Text.Trim();
        };
        _titleBox.LostFocus += (_, _) => _dataset.Title = _titleBox.Text?.Trim() ?? _dataset.Title;
        _daysUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressEvents || !_daysUpDown.Value.HasValue) return;
            _dataset.NumDays = (int)_daysUpDown.Value.Value;
            RebuildTeacherMatrix();
            RebuildInteractiveGrid();
            UpdateRulesSummary();
        };
        _hoursUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressEvents || !_hoursUpDown.Value.HasValue) return;
            _dataset.HoursPerDay = (int)_hoursUpDown.Value.Value;
            RebuildTeacherMatrix();
            RebuildInteractiveGrid();
            UpdateRulesSummary();
        };

        for (int d = 0; d < DayNames.Length; d++)
            _guidanceDayCombo.Items.Add(new ComboBoxItem { Content = DayNames[d], Tag = d });

        void SyncGuidanceRuleFromUi()
        {
            if (_suppressEvents) return;
            _dataset.GuidanceRule ??= new TimetableGuidanceRule();
            _dataset.GuidanceRule.Enabled = _guidanceEnabledCheck.IsChecked == true;
            _dataset.GuidanceRule.SubjectKeyword = string.IsNullOrWhiteSpace(_guidanceKeywordBox.Text) ? "Rehberlik" : _guidanceKeywordBox.Text.Trim();
            _dataset.GuidanceRule.Day = (_guidanceDayCombo.SelectedItem as ComboBoxItem)?.Tag is int d ? d : 1;
            _dataset.GuidanceRule.Hour = Math.Max(0, (int)(_guidanceHourUpDown.Value ?? 6) - 1);
            var excl = new List<int>();
            foreach (var tok in (_guidanceExcludedBox.Text ?? string.Empty).Split(GuidanceExcludedDelimiters, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(tok.Trim(), out int g) && g is >= 1 and <= 12 && !excl.Contains(g))
                    excl.Add(g);
            }
            _dataset.GuidanceRule.ExcludedGrades = excl;
            UpdateRulesSummary();
        }

        _guidanceEnabledCheck.IsCheckedChanged += (_, _) => SyncGuidanceRuleFromUi();
        _guidanceKeywordBox.LostFocus += (_, _) => SyncGuidanceRuleFromUi();
        _guidanceDayCombo.SelectionChanged += (_, _) => SyncGuidanceRuleFromUi();
        _guidanceHourUpDown.ValueChanged += (_, _) => SyncGuidanceRuleFromUi();
        _guidanceExcludedBox.LostFocus += (_, _) => SyncGuidanceRuleFromUi();

        _newRoomBox.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                AddNewRoom();
                e.Handled = true;
            }
        };

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Genel Çizelge Parametreleri", Classes = { "sectionTitle" } },
                            new WrapPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Children =
                                {
                                    MakeLabeled("Program Başlığı:", _titleBox),
                                    MakeLabeled("Haftalık Gün:", _daysUpDown),
                                    MakeLabeled("Günlük Ders Saati:", _hoursUpDown)
                                }
                            }
                        }
                    }),
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Sabit / Zorunlu Rehberlik Dersi Kuralı", Classes = { "sectionTitle" } },
                            new TextBlock
                            {
                                Text = "Varsayılan olarak tüm şubelerde Rehberlik dersi Salı 6. saate sabitlenir; hariç tutulan sınıf düzeyleri (örn. 11. sınıflar) serbest bırakılır.",
                                Classes = { "muted" },
                                TextWrapping = TextWrapping.Wrap
                            },
                            _guidanceEnabledCheck,
                            new WrapPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Children =
                                {
                                    MakeLabeled("Ders Adı / Anahtar:", _guidanceKeywordBox),
                                    MakeLabeled("Gün:", _guidanceDayCombo),
                                    MakeLabeled("Ders Saati:", _guidanceHourUpDown),
                                    MakeLabeled("Hariç Sınıf Düzeyleri:", _guidanceExcludedBox)
                                }
                            }
                        }
                    }),
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Özel Derslikler, Laboratuvarlar ve Atölyeler", Classes = { "sectionTitle" } },
                            new TextBlock { Text = "Ortak kullanılan fizik/kimya laboratuvarı, BT sınıfı veya spor salonunu tanımlayın; algoritmamız aynı odada çakışma olmasını engeller.", Classes = { "muted" }, TextWrapping = TextWrapping.Wrap },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Children =
                                {
                                    _newRoomBox,
                                    UiHelpers.MakeIconButton(AppIconKey.Plus, "Derslik Ekle", "primary", AddNewRoom, iconSize: 13)
                                }
                            },
                            _roomsHost
                        }
                    })
                }
            }
        };
    }

    // ─── Synchronize & Refresh UI ───

    private TimetableTeacher? SelectedTeacher =>
        _dataset.Teachers.FirstOrDefault(t => t.Id == _selectedTeacherId) ?? _dataset.Teachers.FirstOrDefault();

    private void SyncAllFromDataset()
    {
        _suppressEvents = true;
        _titleBox.Text = _dataset.Title;
        _daysUpDown.Value = Math.Clamp(_dataset.NumDays, 1, 7);
        _hoursUpDown.Value = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        _dataset.GuidanceRule ??= new TimetableGuidanceRule();
        _guidanceEnabledCheck.IsChecked = _dataset.GuidanceRule.Enabled;
        _guidanceKeywordBox.Text = _dataset.GuidanceRule.SubjectKeyword;
        _guidanceDayCombo.SelectedIndex = Math.Clamp(_dataset.GuidanceRule.Day, 0, Math.Max(0, _guidanceDayCombo.Items.Count - 1));
        _guidanceHourUpDown.Value = Math.Clamp(_dataset.GuidanceRule.Hour + 1, 1, 12);
        _guidanceExcludedBox.Text = string.Join(", ", _dataset.GuidanceRule.ExcludedGrades ?? new List<int>());

        if (string.IsNullOrWhiteSpace(_selectedClass) || !_dataset.Classes.Contains(_selectedClass))
            _selectedClass = _dataset.Classes.FirstOrDefault() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_selectedTeacherId) || _dataset.Teachers.All(t => t.Id != _selectedTeacherId))
            _selectedTeacherId = _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;
        _suppressEvents = false;

        RebuildClassList();
        RefreshTeacherRoomCombos();
        RebuildCoursesForSelectedClass();
        RebuildTeacherList();
        LoadSelectedTeacherEditor();
        RebuildRoomsList();
        RefreshGridEntities();
        RefreshPreviewScopeTargets();
        UpdateRulesSummary();
    }

    private void RebuildClassList()
    {
        _suppressEvents = true;
        _classListBox.Items.Clear();
        int targetHours = Math.Clamp(_dataset.NumDays, 1, 7) * Math.Clamp(_dataset.HoursPerDay, 1, 12);

        foreach (var cls in _dataset.Classes)
        {
            int assigned = _dataset.Courses.Where(c => c.ClassName == cls).Sum(c => c.WeeklyHours);
            string badgeKey = assigned == targetHours ? "SuccessBrush" : (assigned > targetHours ? "DangerBrush" : "WarningBrush");

            var badge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"{assigned}/{targetHours}s",
                    Foreground = Brushes.White,
                    FontSize = 11,
                    FontWeight = FontWeight.Bold
                }
            };
            badge[!Border.BackgroundProperty] = this.GetResourceObservable(badgeKey).ToBinding();

            var homeroom = _dataset.GetHomeroomTeacher(cls);
            Control labelCtrl = string.IsNullOrWhiteSpace(homeroom)
                ? new TextBlock { Text = cls, FontWeight = FontWeight.Bold, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center }
                : new StackPanel
                {
                    Spacing = 1,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = cls, FontWeight = FontWeight.Bold, FontSize = 13.5 },
                        new TextBlock { Text = "Sınıf Öğrt: " + homeroom, FontSize = 10.5, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                };

            var row = new DockPanel
            {
                Children =
                {
                    badge.Also(b => DockPanel.SetDock(b, Dock.Right)),
                    labelCtrl
                }
            };

            var item = new ListBoxItem { Tag = cls, Content = row };
            _classListBox.Items.Add(item);
            if (cls == _selectedClass) _classListBox.SelectedItem = item;
        }
        _suppressEvents = false;
    }

    private void RefreshTeacherRoomCombos()
    {
        _addCourseTeacherCombo.Items.Clear();
        foreach (var t in _dataset.Teachers)
            _addCourseTeacherCombo.Items.Add(new ComboBoxItem { Content = $"{t.Name} ({t.Branch})", Tag = t.Id });
        if (_addCourseTeacherCombo.Items.Count > 0) _addCourseTeacherCombo.SelectedIndex = 0;

        _addCourseRoomCombo.Items.Clear();
        _addCourseRoomCombo.Items.Add(new ComboBoxItem { Content = "(Sınıf Dersliği)", Tag = string.Empty });
        foreach (var r in _dataset.Rooms)
            _addCourseRoomCombo.Items.Add(new ComboBoxItem { Content = r, Tag = r });
        _addCourseRoomCombo.SelectedIndex = 0;

        RefreshClassHomeroomCombo();
    }

    private void RefreshClassHomeroomCombo()
    {
        _suppressEvents = true;
        _classHomeroomCombo.Items.Clear();
        _classHomeroomCombo.Items.Add(new ComboBoxItem { Content = "(Belirtilmemiş)", Tag = string.Empty });

        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        var currentHomeroom = _dataset.GetHomeroomTeacher(_selectedClass);
        int selIdx = 0;

        foreach (var t in _dataset.Teachers)
        {
            _classHomeroomCombo.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Name });
            if (!string.IsNullOrWhiteSpace(currentHomeroom) && trIgnore.Equals(t.Name.Trim(), currentHomeroom.Trim()))
                selIdx = _classHomeroomCombo.Items.Count - 1;
        }

        if (!string.IsNullOrWhiteSpace(currentHomeroom) && selIdx == 0)
        {
            _classHomeroomCombo.Items.Add(new ComboBoxItem { Content = currentHomeroom, Tag = currentHomeroom });
            selIdx = _classHomeroomCombo.Items.Count - 1;
        }

        _classHomeroomCombo.IsEnabled = !string.IsNullOrWhiteSpace(_selectedClass);
        _classHomeroomCombo.SelectedIndex = selIdx;
        _suppressEvents = false;
    }

    private void UpdateSelectedClassHeader()
    {
        if (string.IsNullOrWhiteSpace(_selectedClass))
        {
            _selectedClassHeader.Text = "Soldan bir sınıf seçin veya yeni sınıf ekleyin";
            return;
        }

        int targetHours = Math.Clamp(_dataset.NumDays, 1, 7) * Math.Clamp(_dataset.HoursPerDay, 1, 12);
        int sum = _dataset.Courses.Where(c => c.ClassName == _selectedClass).Sum(c => c.WeeklyHours);
        var homeroom = _dataset.GetHomeroomTeacher(_selectedClass);
        _selectedClassHeader.Text = string.IsNullOrWhiteSpace(homeroom)
            ? $"{_selectedClass} Şubesi Ders Dağılımı  •  Toplam: {sum} / {targetHours} Saat"
            : $"{_selectedClass} Şubesi Ders Dağılımı  •  Toplam: {sum} / {targetHours} Saat  •  Sınıf Öğrt: {homeroom}";
    }

    private void RebuildCoursesForSelectedClass()
    {
        _coursesHost.Children.Clear();
        RefreshClassHomeroomCombo();
        UpdateSelectedClassHeader();

        if (string.IsNullOrWhiteSpace(_selectedClass))
            return;

        var courses = _dataset.Courses.Where(c => c.ClassName == _selectedClass).ToList();
        if (courses.Count == 0)
        {
            _coursesHost.Children.Add(new TextBlock { Text = "Bu sınıfa henüz ders atanmamış.", Classes = { "muted" } });
            return;
        }

        foreach (var course in courses)
        {
            var (bgHex, accHex) = TimetableCourse.ResolveSubjectColors(course.SubjectName, null);
            var tCombo = new ComboBox { Width = 155 };
            int tSel = 0;
            bool hasAssignedTeacher = !string.IsNullOrWhiteSpace(course.TeacherId) &&
                                      _dataset.Teachers.Any(t => t.Id == course.TeacherId);
            if (!hasAssignedTeacher)
                tCombo.Items.Add(new ComboBoxItem { Content = "(Öğretmen Seçin)", Tag = string.Empty });

            for (int ti = 0; ti < _dataset.Teachers.Count; ti++)
            {
                var t = _dataset.Teachers[ti];
                tCombo.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
                if (hasAssignedTeacher && t.Id == course.TeacherId)
                    tSel = tCombo.Items.Count - 1;
            }
            if (tCombo.Items.Count > 0) tCombo.SelectedIndex = tSel;
            tCombo.SelectionChanged += (_, _) =>
            {
                if (tCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string tid)
                {
                    course.TeacherId = tid;
                    RebuildTeacherList();
                }
            };

            var rCombo = new ComboBox { Width = 116 };
            rCombo.Items.Add(new ComboBoxItem { Content = "(Genel)", Tag = string.Empty });
            int rSel = 0;
            for (int ri = 0; ri < _dataset.Rooms.Count; ri++)
            {
                rCombo.Items.Add(new ComboBoxItem { Content = _dataset.Rooms[ri], Tag = _dataset.Rooms[ri] });
                if (string.Equals(_dataset.Rooms[ri], course.RoomName, StringComparison.OrdinalIgnoreCase)) rSel = ri + 1;
            }
            rCombo.SelectedIndex = rSel;
            rCombo.SelectionChanged += (_, _) =>
            {
                if (rCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string rn) course.RoomName = rn;
            };

            var hrsUpDown = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 16,
                Value = Math.Clamp(course.WeeklyHours, 1, 16),
                Width = 104,
                FormatString = "0"
            };
            hrsUpDown.ValueChanged += (_, _) =>
            {
                if (hrsUpDown.Value.HasValue)
                {
                    course.WeeklyHours = (int)hrsUpDown.Value.Value;
                    RebuildClassList();
                    UpdateSelectedClassHeader();
                }
            };

            var patternBox = new TextBox
            {
                Text = course.BlockPattern,
                Watermark = "2+2+1",
                Width = 78,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            patternBox.TextChanged += (_, _) => course.BlockPattern = patternBox.Text?.Trim() ?? string.Empty;
            patternBox.LostFocus += (_, _) => course.BlockPattern = patternBox.Text?.Trim() ?? string.Empty;

            var subjTb = new TextBox
            {
                Text = course.SubjectName,
                Width = 148,
                FontWeight = FontWeight.SemiBold
            };
            if (!string.IsNullOrWhiteSpace(course.CourseCode))
                ToolTip.SetTip(subjTb, $"Ders Kodu: {course.CourseCode}");
            subjTb.TextChanged += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(subjTb.Text)) course.SubjectName = subjTb.Text.Trim();
            };
            subjTb.LostFocus += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(subjTb.Text)) course.SubjectName = subjTb.Text.Trim();
            };

            var rowItems = new List<Control>();
            if (!string.IsNullOrWhiteSpace(course.CourseCode))
            {
                var codePill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = course.CourseCode,
                        FontSize = 10.5,
                        FontWeight = FontWeight.SemiBold,
                        Classes = { "muted" }
                    }
                };
                codePill.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));
                codePill.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));
                ToolTip.SetTip(codePill, "Ders Kodu");
                rowItems.Add(codePill);
            }

            rowItems.Add(subjTb);
            rowItems.Add(tCombo);
            rowItems.Add(rCombo);
            rowItems.Add(new TextBlock { Text = "Saat:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });
            rowItems.Add(hrsUpDown);
            rowItems.Add(new TextBlock { Text = "Blok:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center });
            rowItems.Add(patternBox);

            string pinLabel = course.PinnedSlots.Count > 0
                ? string.Join(", ", course.PinnedSlots.OrderBy(s => s.Day).ThenBy(s => s.Hour).Take(2).Select(s => $"{DayShorts[s.Day % DayShorts.Length]} {s.Hour + 1}.")) + (course.PinnedSlots.Count > 2 ? "…" : "")
                : "Saat Seç";
            var pinBtn = UiHelpers.MakeIconButton(AppIconKey.Pin, pinLabel, course.PinnedSlots.Count > 0 ? "primary compact" : "compact", () => _ = OpenCoursePinDialogAsync(course), "Bu dersi belirli gün ve saatlere sabitle (dağıtımda yerinden kıpırdamaz)", 12);
            rowItems.Add(pinBtn);

            rowItems.Add(UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () =>
            {
                _dataset.Courses.Remove(course);
                RebuildClassList();
                RebuildCoursesForSelectedClass();
                RebuildTeacherList();
            }, iconSize: 12));

            var wrapControls = UiHelpers.MakeWrapRow(6, 4, rowItems.ToArray());

            var adaptedCourse = ThemeManager.AdaptSubjectColors(bgHex, accHex);
            var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("8,8,*") };
            var colorBar = new Border
            {
                Width = 8,
                MinHeight = 30,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(adaptedCourse.Accent)
            };
            Grid.SetColumn(colorBar, 0);
            Grid.SetColumn(wrapControls, 2);
            rowGrid.Children.Add(colorBar);
            rowGrid.Children.Add(wrapControls);

            _coursesHost.Children.Add(new Border
            {
                Classes = { "card" },
                Padding = new Thickness(10, 7),
                Child = rowGrid
            });
        }
    }

    private void RebuildTeacherList()
    {
        _suppressEvents = true;
        _teacherListBox.Items.Clear();
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        foreach (var t in _dataset.Teachers)
        {
            if (!string.IsNullOrWhiteSpace(_teacherSearch) &&
                !t.Name.Contains(_teacherSearch, StringComparison.OrdinalIgnoreCase) &&
                !t.Branch.Contains(_teacherSearch, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int totalLoad = _dataset.Courses.Where(c => c.TeacherId == t.Id).Sum(c => c.WeeklyHours);
            bool overloaded = totalLoad > 30;
            var loadBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2),
                Child = new TextBlock
                {
                    Text = $"{totalLoad}s",
                    FontSize = 11,
                    FontWeight = FontWeight.Bold
                }.Also(tb => tb[!TextBlock.ForegroundProperty] = this.GetResourceObservable(overloaded ? "WarningBrush" : "AccentTextBrush").ToBinding())
            };
            loadBadge[!Border.BackgroundProperty] = this.GetResourceObservable(overloaded ? "WarningSoftBrush" : "AccentSoftBrush").ToBinding();

            var closedDays = Enumerable.Range(0, days).Where(d => t.IsDayClosed(d, hours)).Select(d => DayShorts[d % DayShorts.Length]).ToList();
            var subtitleParts = new List<string> { string.IsNullOrWhiteSpace(t.Branch) ? "Branş yok" : t.Branch };
            if (closedDays.Count > 0) subtitleParts.Add("Boş: " + string.Join(",", closedDays));
            if (t.MinEmptyDays > 0) subtitleParts.Add($"Oto ≥{t.MinEmptyDays}g");

            var item = new ListBoxItem
            {
                Tag = t.Id,
                Content = new DockPanel
                {
                    Children =
                    {
                        loadBadge.Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new StackPanel
                        {
                            Spacing = 1,
                            Children =
                            {
                                new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold },
                                new TextBlock { Text = string.Join(" • ", subtitleParts), FontSize = 11, Classes = { "muted" } }
                            }
                        }
                    }
                }
            };
            _teacherListBox.Items.Add(item);
            if (t.Id == _selectedTeacherId) _teacherListBox.SelectedItem = item;
        }
        _suppressEvents = false;
    }

    private void LoadSelectedTeacherEditor()
    {
        var t = SelectedTeacher;
        _suppressEvents = true;
        if (t is null)
        {
            _tNameBox.Text = string.Empty;
            _tBranchBox.Text = string.Empty;
            _tMaxDailyUpDown.Value = 6;
            _tMinEmptyDaysUpDown.Value = 0;
        }
        else
        {
            _tNameBox.Text = t.Name;
            _tBranchBox.Text = t.Branch;
            _tMaxDailyUpDown.Value = Math.Clamp(t.MaxDailyHours, 1, 12);
            _tMinEmptyDaysUpDown.Maximum = Math.Max(0, _dataset.NumDays - 1);
            _tMinEmptyDaysUpDown.Value = Math.Clamp(t.MinEmptyDays, 0, Math.Max(0, _dataset.NumDays - 1));
        }
        _suppressEvents = false;
        RebuildTeacherMatrix();
    }

    private void RebuildTeacherMatrix()
    {
        _teacherEmptyDaysPanel.Children.Clear();
        _teacherMatrixGrid.Children.Clear();
        _teacherMatrixGrid.ColumnDefinitions.Clear();
        _teacherMatrixGrid.RowDefinitions.Clear();

        var t = SelectedTeacher;
        if (t is null) return;

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        for (int d = 0; d < days; d++)
        {
            int dayIdx = d;
            bool isClosed = t.IsDayClosed(dayIdx, hours);
            var chip = new Button
            {
                Margin = new Thickness(0, 0, 6, 4),
                Padding = new Thickness(10, 4),
                Classes = { isClosed ? "danger" : "ghost" },
                BorderThickness = new Thickness(1),
                Content = isClosed
                    ? new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 5,
                        Children = { AppIcons.Create(AppIconKey.Close, 12), new TextBlock { Text = $"{DayNames[d]} (Boş Gün)", FontSize = 11.5, FontWeight = FontWeight.Bold } }
                    }
                    : new TextBlock { Text = DayNames[d], FontSize = 11.5, FontWeight = FontWeight.Medium }
            };
            chip[!BorderBrushProperty] = this.GetResourceObservable(isClosed ? "DangerBrush" : "CardBorderBrush").ToBinding();
            chip.Click += (_, _) =>
            {
                t.SetDayClosed(dayIdx, hours, !t.IsDayClosed(dayIdx, hours));
                RebuildTeacherMatrix();
                RebuildTeacherList();
            };
            _teacherEmptyDaysPanel.Children.Add(chip);
        }

        _teacherMatrixGrid.ColumnDefinitions.Add(new ColumnDefinition(86, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _teacherMatrixGrid.ColumnDefinitions.Add(new ColumnDefinition(116, GridUnitType.Pixel));

        _teacherMatrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int h = 0; h < hours; h++)
            _teacherMatrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var corner = new TextBlock { Text = "Ders / Gün", FontWeight = FontWeight.Bold, Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Center };
        _teacherMatrixGrid.Children.Add(corner);

        for (int d = 0; d < days; d++)
        {
            int dayIdx = d;
            bool allClosed = Enumerable.Range(0, hours).All(h => t.ClosedSlots.Contains((dayIdx, h)));
            var dayBtn = new Button
            {
                Margin = new Thickness(3, 2),
                Padding = new Thickness(8, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Classes = { allClosed ? "danger" : "primary" },
                Content = new TextBlock
                {
                    Text = allClosed ? $"{DayShorts[d]} (Kapalı)" : DayNames[d],
                    FontSize = 11.5,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            ToolTip.SetTip(dayBtn, "Tıklayarak tüm günü kapatın veya açın");
            dayBtn.Click += (_, _) =>
            {
                bool targetClose = !Enumerable.Range(0, hours).All(h => t.ClosedSlots.Contains((dayIdx, h)));
                for (int h = 0; h < hours; h++)
                {
                    if (targetClose) t.ClosedSlots.Add((dayIdx, h));
                    else t.ClosedSlots.Remove((dayIdx, h));
                }
                RebuildTeacherMatrix();
            };
            Grid.SetColumn(dayBtn, d + 1);
            _teacherMatrixGrid.Children.Add(dayBtn);
        }

        for (int h = 0; h < hours; h++)
        {
            int hr = h;
            var hLbl = new TextBlock
            {
                Text = $"{h + 1}. Ders",
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(4)
            };
            Grid.SetRow(hLbl, h + 1);
            _teacherMatrixGrid.Children.Add(hLbl);

            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                bool closed = t.ClosedSlots.Contains((dayIdx, hr));
                var slotBtn = new Button
                {
                    Margin = new Thickness(3),
                    Padding = new Thickness(6, 7),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    BorderThickness = new Thickness(1),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            AppIcons.Create(closed ? AppIconKey.Close : AppIconKey.Check, 12),
                            new TextBlock
                            {
                                Text = closed ? "Kapalı" : "Açık",
                                FontSize = 11.5,
                                FontWeight = FontWeight.SemiBold
                            }
                        }
                    }
                };
                slotBtn[!BackgroundProperty] = this.GetResourceObservable(closed ? "CellClosedBgBrush" : "CellOpenBgBrush").ToBinding();
                slotBtn[!BorderBrushProperty] = this.GetResourceObservable(closed ? "DangerBrush" : "SuccessBrush").ToBinding();
                slotBtn[!ForegroundProperty] = this.GetResourceObservable(closed ? "CellClosedFgBrush" : "CellOpenFgBrush").ToBinding();
                slotBtn.Click += (_, _) =>
                {
                    if (t.ClosedSlots.Contains((dayIdx, hr))) t.ClosedSlots.Remove((dayIdx, hr));
                    else t.ClosedSlots.Add((dayIdx, hr));
                    RebuildTeacherMatrix();
                };
                Grid.SetRow(slotBtn, h + 1);
                Grid.SetColumn(slotBtn, d + 1);
                _teacherMatrixGrid.Children.Add(slotBtn);
            }
        }
    }

    private void RebuildRoomsList()
    {
        _roomsHost.Children.Clear();
        foreach (var room in _dataset.Rooms.ToList())
        {
            var rName = room;
            var icon = AppIcons.Create(AppIconKey.School, 15);
            icon[!VectorIcon.IconBrushProperty] = this.GetResourceObservable("AccentTextBrush").ToBinding();

            var card = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(10, 6),
                Child = new DockPanel
                {
                    Children =
                    {
                        UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () =>
                        {
                            _dataset.Rooms.Remove(rName);
                            RefreshTeacherRoomCombos();
                            RebuildRoomsList();
                            UpdateRulesSummary();
                        }, iconSize: 12).Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                icon,
                                new TextBlock { Text = rName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
                            }
                        }
                    }
                }
            };
            _roomsHost.Children.Add(card);
        }
    }

    private void RefreshGridEntities()
    {
        _suppressEvents = true;
        _gridEntityCombo.Items.Clear();
        string mode = (_gridViewModeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "class";

        if (mode == "teacher")
        {
            foreach (var t in _dataset.Teachers)
                _gridEntityCombo.Items.Add(new ComboBoxItem { Content = $"{t.Name} ({t.Branch})", Tag = t.Id });
        }
        else if (mode == "room")
        {
            foreach (var r in _dataset.Rooms)
                _gridEntityCombo.Items.Add(new ComboBoxItem { Content = r, Tag = r });
        }
        else
        {
            foreach (var cls in _dataset.Classes)
                _gridEntityCombo.Items.Add(new ComboBoxItem { Content = cls, Tag = cls });
        }

        if (_gridEntityCombo.Items.Count > 0) _gridEntityCombo.SelectedIndex = 0;
        _suppressEvents = false;
    }

    private void RebuildInteractiveGrid()
    {
        _scheduleGrid.Children.Clear();
        _scheduleGrid.ColumnDefinitions.Clear();
        _scheduleGrid.RowDefinitions.Clear();

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);
        string mode = (_gridViewModeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "class";
        string entityKey = (_gridEntityCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
        var teacherMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);

        _scheduleGrid.ColumnDefinitions.Add(new ColumnDefinition(86, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _scheduleGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 156 });

        _scheduleGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int h = 0; h < hours; h++)
            _scheduleGrid.RowDefinitions.Add(new RowDefinition(68, GridUnitType.Pixel));

        var corner = new Border
        {
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(7, 0, 0, 0),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = new TextBlock { Text = "Saat", FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
                .Also(t => t[!TextBlock.ForegroundProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding())
        };
        corner[!Border.BackgroundProperty] = this.GetResourceObservable("TableHeaderBgBrush").ToBinding();
        corner[!Border.BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();
        _scheduleGrid.Children.Add(corner);

        for (int d = 0; d < days; d++)
        {
            var hdr = new Border
            {
                Padding = new Thickness(8),
                CornerRadius = d == days - 1 ? new CornerRadius(0, 7, 0, 0) : new CornerRadius(0),
                BorderThickness = new Thickness(0, 0, d == days - 1 ? 0 : 1, 1),
                Child = new TextBlock { Text = DayNames[d % DayNames.Length], FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
                    .Also(t => t[!TextBlock.ForegroundProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding())
            };
            hdr[!Border.BackgroundProperty] = this.GetResourceObservable("TableHeaderBgBrush").ToBinding();
            hdr[!Border.BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();
            Grid.SetColumn(hdr, d + 1);
            _scheduleGrid.Children.Add(hdr);
        }

        for (int h = 0; h < hours; h++)
        {
            int hr = h;
            var hCard = new Border
            {
                Padding = new Thickness(6),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 3, 3, 0),
                Child = new TextBlock { Text = $"{h + 1}. Ders", FontWeight = FontWeight.SemiBold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            hCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));
            hCard.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CellBorderBrush"));
            Grid.SetRow(hCard, h + 1);
            _scheduleGrid.Children.Add(hCard);

            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                TimetablePlacement? p = mode switch
                {
                    "teacher" => _solution.Placements.FirstOrDefault(x => x.TeacherId == entityKey && x.Day == dayIdx && x.Hour == hr),
                    "room" => _solution.Placements.FirstOrDefault(x => string.Equals(x.RoomName, entityKey, StringComparison.OrdinalIgnoreCase) && x.Day == dayIdx && x.Hour == hr),
                    _ => _solution.Placements.FirstOrDefault(x => x.ClassName == entityKey && x.Day == dayIdx && x.Hour == hr)
                };

                bool isSelectedSwap = mode == "class" && _pendingSwapSlot == (dayIdx, hr);
                Control cellInner;

                var cellBtn = new Button
                {
                    Margin = new Thickness(3, 3, 0, 0),
                    Padding = new Thickness(6, 4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch,
                    BorderThickness = new Thickness(isSelectedSwap || (p?.Locked ?? false) ? 2 : 1),
                    CornerRadius = new CornerRadius(8)
                };

                if (p is not null)
                {
                    var (bgHex, accHex) = TimetableCourse.ResolveSubjectColors(p.SubjectName, null);
                    var adapted = ThemeManager.AdaptSubjectColors(bgHex, accHex);
                    cellBtn.Background = new SolidColorBrush(adapted.Background);
                    if (isSelectedSwap)
                        cellBtn[!BorderBrushProperty] = this.GetResourceObservable("AccentBrush").ToBinding();
                    else if (p.Locked)
                        cellBtn[!BorderBrushProperty] = this.GetResourceObservable("WarningBrush").ToBinding();
                    else
                        cellBtn.BorderBrush = new SolidColorBrush(adapted.Border);

                    string subLine = mode == "class"
                        ? teacherMap.GetValueOrDefault(p.TeacherId, p.TeacherId)
                        : p.ClassName;
                    if (!string.IsNullOrWhiteSpace(p.RoomName)) subLine += $" • {p.RoomName}";

                    var lockIcon = AppIcons.Create(p.Locked ? AppIconKey.Lock : AppIconKey.Unlock, 13);
                    if (p.Locked)
                        lockIcon[!VectorIcon.IconBrushProperty] = this.GetResourceObservable("WarningBrush").ToBinding();
                    else
                        lockIcon.IconBrush = new SolidColorBrush(adapted.SubtitleForeground);

                    var lockBtn = new Button
                    {
                        Classes = { "ghost" },
                        Padding = new Thickness(3),
                        Width = 24,
                        Height = 24,
                        MinWidth = 24,
                        MinHeight = 24,
                        Content = lockIcon
                    };
                    ToolTip.SetTip(lockBtn, p.Locked ? "Kilidi Aç" : "Sabitle (Yeniden dağıtımda yerinden kıpırdamaz)");
                    var captured = p;
                    lockBtn.Click += (_, e) =>
                    {
                        int idx = _solution.Placements.IndexOf(captured);
                        if (idx >= 0)
                        {
                            bool nextLocked = !captured.Locked;
                            _solution.Placements[idx] = captured with { Locked = nextLocked };
                            if (!nextLocked)
                            {
                                foreach (var c in _dataset.Courses.Where(c =>
                                    string.Equals(c.ClassName, captured.ClassName, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(c.SubjectName, captured.SubjectName, StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(c.TeacherId, captured.TeacherId, StringComparison.OrdinalIgnoreCase)))
                                {
                                    c.PinnedSlots.Remove((captured.Day, captured.Hour));
                                }
                                RebuildCoursesForSelectedClass();
                            }
                            SyncPinnedPlacementsToDataset();
                            RebuildInteractiveGrid();
                        }
                        e.Handled = true;
                    };

                    var topRow = new DockPanel();
                    DockPanel.SetDock(lockBtn, Dock.Right);
                    topRow.Children.Add(lockBtn);
                    topRow.Children.Add(new TextBlock
                    {
                        Text = p.SubjectName,
                        FontWeight = FontWeight.Bold,
                        FontSize = 12,
                        Foreground = new SolidColorBrush(adapted.TitleForeground),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    });

                    cellInner = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("4,8,*"),
                        Children =
                        {
                            new Border
                            {
                                Background = new SolidColorBrush(adapted.Accent),
                                CornerRadius = new CornerRadius(2),
                                Margin = new Thickness(0, 2)
                            },
                            new StackPanel
                            {
                                Spacing = 3,
                                VerticalAlignment = VerticalAlignment.Center,
                                Children =
                                {
                                    topRow,
                                    new TextBlock
                                    {
                                        Text = subLine,
                                        FontSize = 10.5,
                                        Foreground = new SolidColorBrush(adapted.SubtitleForeground),
                                        TextTrimming = TextTrimming.CharacterEllipsis
                                    }
                                }
                            }.Also(sp => Grid.SetColumn(sp, 2))
                        }
                    };
                }
                else
                {
                    cellBtn[!BackgroundProperty] = this.GetResourceObservable("CellAltBgBrush").ToBinding();
                    cellBtn[!BorderBrushProperty] = this.GetResourceObservable(isSelectedSwap ? "AccentBrush" : "CellBorderBrush").ToBinding();
                    cellInner = new TextBlock
                    {
                        Text = mode is "class" or "teacher" ? "+ Ders Sabitle" : "(Boş)",
                        FontSize = 11,
                        Classes = { "muted" },
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }

                cellBtn.Content = cellInner;

                if (mode == "class")
                {
                    var hasPlacement = p is not null;
                    cellBtn.Click += (_, _) => HandleClassGridCellClick(entityKey, dayIdx, hr, hasPlacement);
                }
                else if (mode == "teacher" && p is null)
                {
                    cellBtn.Click += (_, _) => _ = OpenQuickAssignCourseDialogAsync("teacher", entityKey, dayIdx, hr);
                }

                Grid.SetRow(cellBtn, h + 1);
                Grid.SetColumn(cellBtn, d + 1);
                _scheduleGrid.Children.Add(cellBtn);
            }
        }
    }

    private void HandleClassGridCellClick(string className, int day, int hour, bool hasPlacement)
    {
        if (string.IsNullOrWhiteSpace(className)) return;
        if (_pendingSwapSlot is null)
        {
            if (!hasPlacement)
            {
                _ = OpenQuickAssignCourseDialogAsync("class", className, day, hour);
                return;
            }
            _pendingSwapSlot = (day, hour);
            UpdateSwapCancelBar();
            RebuildInteractiveGrid();
            return;
        }

        var (d1, h1) = _pendingSwapSlot.Value;
        _pendingSwapSlot = null;
        UpdateSwapCancelBar();
        if (d1 == day && h1 == hour)
        {
            RebuildInteractiveGrid();
            return;
        }

        bool ok = TimetableSolver.TrySwapOrMoveSlot(_dataset, _solution, className, d1, h1, day, hour, out var msg);
        SetStatusBanner(msg, ok);
        SyncPinnedPlacementsToDataset();
        RebuildInteractiveGrid();
    }

    private void SyncPinnedPlacementsToDataset()
    {
        _dataset.PinnedPlacements = _solution.Placements
            .Where(p => p.Locked && !string.Equals(p.BlockId, "rule_guidance", StringComparison.Ordinal))
            .ToList();
    }

    private async Task OpenCoursePinDialogAsync(TimetableCourse course)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);
        var tempPins = new HashSet<(int Day, int Hour)>(course.PinnedSlots);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(74, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(88, GridUnitType.Pixel));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int h = 0; h < hours; h++)
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var infoLbl = new TextBlock
        {
            FontSize = 12,
            Classes = { "muted" },
            TextWrapping = TextWrapping.Wrap
        };

        void RefreshGrid()
        {
            grid.Children.Clear();
            infoLbl.Text = $"Seçilen sabit saat: {tempPins.Count} / {course.WeeklyHours} saat. İstediğiniz gün ve ders saatlerine tıklayın.";

            grid.Children.Add(new TextBlock { Text = "Saat", FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4) });
            for (int d = 0; d < days; d++)
            {
                var dh = new TextBlock { Text = DayShorts[d % DayShorts.Length], FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(4) };
                Grid.SetColumn(dh, d + 1);
                grid.Children.Add(dh);
            }

            for (int h = 0; h < hours; h++)
            {
                int hr = h;
                var hl = new TextBlock { Text = $"{h + 1}. Ders", FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) };
                Grid.SetRow(hl, h + 1);
                grid.Children.Add(hl);

                for (int d = 0; d < days; d++)
                {
                    int dayIdx = d;
                    bool isPinned = tempPins.Contains((dayIdx, hr));
                    var btn = new Button
                    {
                        Margin = new Thickness(2),
                        Padding = new Thickness(4, 6),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        BorderThickness = new Thickness(isPinned ? 2 : 1),
                        Content = isPinned
                            ? new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 4,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                Children = { AppIcons.Create(AppIconKey.Pin, 12), new TextBlock { Text = "Sabit", FontSize = 11, FontWeight = FontWeight.Bold } }
                            }
                            : new TextBlock { Text = "—", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center }
                    };
                    btn[!BackgroundProperty] = this.GetResourceObservable(isPinned ? "CellHighlightBgBrush" : "CellAltBgBrush").ToBinding();
                    btn[!BorderBrushProperty] = this.GetResourceObservable(isPinned ? "AccentBrush" : "CellBorderBrush").ToBinding();
                    btn[!ForegroundProperty] = this.GetResourceObservable(isPinned ? "AccentTextBrush" : "MutedTextBrush").ToBinding();
                    btn.Click += (_, _) =>
                    {
                        if (tempPins.Contains((dayIdx, hr))) tempPins.Remove((dayIdx, hr));
                        else if (tempPins.Count < course.WeeklyHours) tempPins.Add((dayIdx, hr));
                        RefreshGrid();
                    };
                    Grid.SetRow(btn, h + 1);
                    Grid.SetColumn(btn, d + 1);
                    grid.Children.Add(btn);
                }
            }
        }

        RefreshGrid();

        bool confirmed = false;
        var dlg = new Window
        {
            Title = $"Sabit Ders Saati — {course.ClassName} • {course.SubjectName}",
            Width = Math.Max(540, 114 + days * 92),
            Height = Math.Min(600, 210 + hours * 38),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 400, 280, 28);
        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dlg.Close();
            }
        };

        var okBtn = UiHelpers.MakeButton("Kaydet", "primary", () => { confirmed = true; dlg.Close(); });
        var clearBtn = UiHelpers.MakeButton("Sabitlemeleri Temizle", "danger", () => { tempPins.Clear(); RefreshGrid(); });
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        dlg.Content = new Grid
        {
            Margin = new Thickness(16),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Children =
            {
                infoLbl,
                new ScrollViewer { Margin = new Thickness(0, 10, 0, 10), Content = grid }.Also(s => Grid.SetRow(s, 1)),
                new DockPanel
                {
                    Children =
                    {
                        clearBtn.Also(b => DockPanel.SetDock(b, Dock.Left)),
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Children = { cancelBtn, okBtn }
                        }.Also(sp => DockPanel.SetDock(sp, Dock.Right))
                    }
                }.Also(dp => Grid.SetRow(dp, 2))
            }
        };

        await dlg.ShowDialog(owner);
        if (!confirmed) return;

        course.PinnedSlots = tempPins;
        RebuildCoursesForSelectedClass();
        SetStatusBanner($"{course.ClassName} • {course.SubjectName} için {course.PinnedSlots.Count} sabit saat kaydedildi. Yeniden dağıtım yapabilirsiniz.", true);
    }

    private async Task OpenQuickAssignCourseDialogAsync(string mode, string entityKey, int day, int hour)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var candidates = mode == "teacher"
            ? _dataset.Courses.Where(c => string.Equals(c.TeacherId, entityKey, StringComparison.OrdinalIgnoreCase)).ToList()
            : _dataset.Courses.Where(c => string.Equals(c.ClassName, entityKey, StringComparison.OrdinalIgnoreCase)).ToList();

        if (candidates.Count == 0)
        {
            SetStatusBanner("Bu seçim için tanımlı ders bulunamadı.", false);
            return;
        }

        var teacherMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var c in candidates)
        {
            var tName = teacherMap.GetValueOrDefault(c.TeacherId, c.TeacherId);
            combo.Items.Add(new ComboBoxItem { Content = $"{c.ClassName} • {c.SubjectName} ({tName})", Tag = c });
        }
        combo.SelectedIndex = 0;

        bool confirmed = false;
        var dlg = new Window
        {
            Title = $"Ders Yerleştir & Sabitle ({DayNames[day % DayNames.Length]} {hour + 1}. Ders)",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        dlg[!Window.BackgroundProperty] = dlg.GetResourceObservable("WindowBgBrush").ToBinding();
        dlg.Opened += (_, _) => UiHelpers.ClampToWorkingArea(dlg, 320, 160, 28);
        dlg.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                dlg.Close();
            }
        };

        var okBtn = UiHelpers.MakeIconButton(AppIconKey.Pin, "Yerleştir ve Sabitle", "primary", () => { confirmed = true; dlg.Close(); }, iconSize: 13);
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(18),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = $"{DayNames[day % DayNames.Length]} {hour + 1}. ders saatine sabitlemek istediğiniz dersi seçin:", TextWrapping = TextWrapping.Wrap },
                combo,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancelBtn, okBtn }
                }
            }
        };

        await dlg.ShowDialog(owner);
        if (!confirmed || (combo.SelectedItem as ComboBoxItem)?.Tag is not TimetableCourse chosen) return;

        bool ok = TimetableSolver.TryAssignAndLockSlot(_dataset, _solution, chosen, day, hour, out var msg);
        SetStatusBanner(msg, ok);
        if (ok)
        {
            SyncPinnedPlacementsToDataset();
            RebuildCoursesForSelectedClass();
            RebuildInteractiveGrid();
            RefreshLivePreviewBitmap();
        }
    }

    // ─── Live A4 Preview Logic ───

    private void RefreshPreviewScopeTargets()
    {
        _suppressEvents = true;
        _previewTargetCombo.Items.Clear();
        _previewTargetCombo.Items.Add(new ComboBoxItem { Content = "Tüm Sınıflar (Her Sınıfa Ayrı A4)", Tag = "All" });
        foreach (var cls in _dataset.Classes)
            _previewTargetCombo.Items.Add(new ComboBoxItem { Content = $"Sınıf: {cls}", Tag = cls });
        foreach (var t in _dataset.Teachers)
            _previewTargetCombo.Items.Add(new ComboBoxItem { Content = $"Öğretmen: {t.Name}", Tag = "Teacher:" + t.Id });
        _previewTargetCombo.SelectedIndex = 0;
        _suppressEvents = false;
        RefreshPreviewPageChoices();
    }

    private void RefreshPreviewPageChoices()
    {
        _suppressEvents = true;
        _previewPageCombo.Items.Clear();
        string scope = (_previewTargetCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var targets = OfficialDocumentPdfRenderer.GetTimetablePageTargets(_dataset, _solution, scope);
        for (int i = 0; i < targets.Count; i++)
        {
            _previewPageCombo.Items.Add(new ComboBoxItem { Content = $"Sayfa {i + 1}/{targets.Count} ({targets[i]})", Tag = i });
        }
        if (_previewPageCombo.Items.Count > 0) _previewPageCombo.SelectedIndex = 0;
        _suppressEvents = false;
    }

    private void RefreshLivePreviewBitmap()
    {
        if (_disposed) return;
        if (_tabs.SelectedIndex != 3 || !IsEffectivelyVisible)
        {
            _previewDirty = true;
            return;
        }
        _previewDirty = false;

        var profile = SchoolProfileStore.Load();
        string scope = (_previewTargetCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        int pageIdx = (_previewPageCombo.SelectedItem as ComboBoxItem)?.Tag is int p ? p : 0;
        int renderW = (int)Math.Clamp(Math.Round(960 * _previewZoom), 480, 1650);
        _previewZoomLabel.Text = $"{(int)Math.Round(_previewZoom * 100)}%";

        using var sk = OfficialDocumentPdfRenderer.RenderTimetablePreviewBitmap(profile, _dataset, _solution, scope, pageIdx, renderW);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var old = _previewBitmap;
        _previewBitmap = nextBmp;
        _previewImage.Source = nextBmp;
        _previewImage.Width = renderW;
        old?.Dispose();
    }

    // ─── Solve & Mutations ───

    private async Task RunSolveAsync(bool preserveLocks)
    {
        if (_isSolving || _disposed) return;
        _isSolving = true;
        _busyOverlay.IsVisible = true;
        _solveLoader.IsActive = true;
        try
        {
            var ds = _dataset;
            var locks = preserveLocks ? _solution.Placements.Where(p => p.Locked).ToList() : null;
            int seed = Environment.TickCount;
            _pendingSwapSlot = null;
            UpdateSwapCancelBar();

            var minDelay = Task.Delay(260);
            var solveTask = Task.Run(() => TimetableSolver.Solve(ds, seed, locks));
            await Task.WhenAll(solveTask, minDelay);
            if (_disposed) return;

            _solution = solveTask.Result;
            ApplySolutionUi();
        }
        finally
        {
            _isSolving = false;
            _solveLoader.IsActive = false;
            _busyOverlay.IsVisible = false;
        }
    }

    private void RunSolve(bool preserveLocks)
    {
        var locks = preserveLocks ? _solution.Placements.Where(p => p.Locked).ToList() : null;
        _pendingSwapSlot = null;
        UpdateSwapCancelBar();
        _solution = TimetableSolver.Solve(_dataset, Environment.TickCount, locks);
        ApplySolutionUi();
    }

    private void ApplySolutionUi()
    {
        string shortStatus = _solution.Success
            ? $"Tüm dersler çakışmasız yerleştirildi ({_solution.PlacedHours}/{_solution.TotalRequestedHours} saat)."
            : _solution.Message;
        SetStatusBanner(shortStatus, _solution.Success);
        ToolTip.SetTip(_statusBanner, _solution.Message);

        _metricHours.Text = $"{_solution.PlacedHours}/{_solution.TotalRequestedHours}";
        _metricScore.Text = $"%{_solution.SoftScore}";
        _metricTeacherGaps.Text = $"{_solution.TeacherGapCount}";
        _metricClassGaps.Text = $"{_solution.ClassGapCount}";
        _metricSameDay.Text = $"{_solution.SameDayViolations}";

        if (_solution.Warnings.Count > 0)
        {
            _warningsText.Text = "Uyarılar: " + string.Join(" • ", _solution.Warnings);
            _warningsText.IsVisible = true;
        }
        else
        {
            _warningsText.IsVisible = false;
        }

        if (_solution.UnplacedCourses.Count > 0)
        {
            _unplacedText.Text = "Yerleşemeyen Dersler: " + string.Join(" | ", _solution.UnplacedCourses);
            _unplacedText.IsVisible = true;
        }
        else
        {
            _unplacedText.IsVisible = false;
        }

        SyncPinnedPlacementsToDataset();
        RebuildInteractiveGrid();
        RefreshLivePreviewBitmap();
    }

    private void SetStatusBanner(string msg, bool ok) =>
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, msg, ok ? StatusBannerKind.Success : StatusBannerKind.Error, _statusIcon);

    private void LoadPreset(TimetableDataset ds)
    {
        _dataset = ds;
        _solution = new TimetableSolution();
        _pendingSwapSlot = null;
        UpdateSwapCancelBar();
        SyncAllFromDataset();
        RunSolve(preserveLocks: false);
    }

    private void AddNewClass()
    {
        var name = _newClassBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            SetStatusBanner("Lütfen eklenecek şube adını yazın (ör. 9-B).", false);
            _newClassBox.Focus();
            return;
        }
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        if (_dataset.Classes.Contains(name, trIgnore))
        {
            SetStatusBanner($"'{name}' şubesi zaten listede mevcut.", false);
            _selectedClass = _dataset.Classes.First(c => trIgnore.Equals(c, name));
            RebuildClassList();
            RebuildCoursesForSelectedClass();
            return;
        }
        _dataset.Classes.Add(name);
        _selectedClass = name;
        _newClassBox.Text = string.Empty;
        SyncAllFromDataset();
        SetStatusBanner($"'{name}' şubesi eklendi.", true);
    }

    private async Task RenameSelectedClassAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedClass) || TopLevel.GetTopLevel(this) is not Window w) return;
        var next = await UiHelpers.PromptTextAsync(w, "Şube Yeniden Adlandır", "Yeni Şube Adı:", _selectedClass);
        if (string.IsNullOrWhiteSpace(next)) return;
        var old = _selectedClass;
        var trimmed = next.Trim();
        int idx = _dataset.Classes.IndexOf(old);
        if (idx >= 0) _dataset.Classes[idx] = trimmed;
        var oldHomeroom = _dataset.GetHomeroomTeacher(old);
        _dataset.SetHomeroomTeacher(old, null);
        if (!string.IsNullOrWhiteSpace(oldHomeroom))
            _dataset.SetHomeroomTeacher(trimmed, oldHomeroom);
        foreach (var c in _dataset.Courses.Where(c => c.ClassName == old)) c.ClassName = trimmed;
        _solution.Placements.RemoveAll(p => p.ClassName == old);
        _selectedClass = trimmed;
        SyncAllFromDataset();
    }

    private async Task DeleteSelectedClassAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedClass)) return;
        var cls = _selectedClass;
        int courseCount = _dataset.Courses.Count(c => c.ClassName == cls);
        if (courseCount > 0 && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choice = await UiHelpers.ShowChoiceAsync(
                owner,
                "Şubeyi Sil",
                $"'{cls}' şubesinde {courseCount} tanımlı ders bulunuyor. Şubeyi ve bağlı dersleri silmek istiyor musunuz?",
                "Sil", "İptal");
            if (choice != "Sil") return;
        }

        _dataset.Classes.Remove(cls);
        _dataset.SetHomeroomTeacher(cls, null);
        _dataset.Courses.RemoveAll(c => c.ClassName == cls);
        _solution.Placements.RemoveAll(p => p.ClassName == cls);
        _selectedClass = _dataset.Classes.FirstOrDefault() ?? string.Empty;
        SyncAllFromDataset();
    }

    private void RenameHomeroomTeacherReferences(string? oldName, string? newName)
    {
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        if (trIgnore.Equals(oldName.Trim(), newName.Trim())) return;

        foreach (var cls in _dataset.ClassHomeroomTeachers.Keys.ToList())
        {
            if (trIgnore.Equals(_dataset.ClassHomeroomTeachers[cls]?.Trim(), oldName.Trim()))
                _dataset.ClassHomeroomTeachers[cls] = newName.Trim();
        }
    }

    private void AddCourseToSelectedClass()
    {
        if (string.IsNullOrWhiteSpace(_selectedClass))
        {
            SetStatusBanner("Önce soldaki listeden bir şube seçin veya yeni şube ekleyin.", false);
            return;
        }
        var subj = _addSubjBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(subj))
        {
            SetStatusBanner("Lütfen eklenecek dersin adını yazın (ör. Matematik).", false);
            _addSubjBox.Focus();
            return;
        }
        string tid = (_addCourseTeacherCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;
        if (string.IsNullOrWhiteSpace(tid))
        {
            SetStatusBanner("Ders atamak için önce 'Öğretmenler & Müsaitlik' sekmesinden en az bir öğretmen ekleyin.", false);
            return;
        }

        string room = (_addCourseRoomCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
        int hrs = (int)(_addCourseHoursUpDown.Value ?? 2);
        string patRaw = _addCoursePatternCombo.SelectedItem as string ?? "Otomatik";
        string pat = patRaw == "Otomatik" ? string.Empty : patRaw;

        _dataset.Courses.Add(new TimetableCourse
        {
            ClassName = _selectedClass,
            SubjectName = subj,
            TeacherId = tid,
            RoomName = room,
            WeeklyHours = hrs,
            BlockSize = hrs >= 2 ? 2 : 1,
            BlockPattern = pat
        });
        _addSubjBox.Text = string.Empty;
        RebuildClassList();
        RebuildCoursesForSelectedClass();
        RebuildTeacherList();
        SetStatusBanner($"'{_selectedClass}' şubesine '{subj}' ({hrs} saat) dersi eklendi.", true);
    }

    private void AddNewTeacher()
    {
        var nt = new TimetableTeacher
        {
            Id = "t_" + Guid.NewGuid().ToString("N")[..6],
            Name = $"Yeni Öğretmen {_dataset.Teachers.Count + 1}",
            Branch = "Genel",
            MaxDailyHours = 6
        };
        _dataset.Teachers.Add(nt);
        _selectedTeacherId = nt.Id;
        SyncAllFromDataset();
        _tNameBox.Focus();
        _tNameBox.SelectAll();
    }

    private void DeleteSelectedTeacher()
    {
        if (SelectedTeacher is not { } t) return;
        _dataset.Teachers.Remove(t);
        _dataset.Courses.RemoveAll(c => c.TeacherId == t.Id);
        _solution.Placements.RemoveAll(p => p.TeacherId == t.Id);
        _selectedTeacherId = _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;
        SyncAllFromDataset();
    }

    private void SetTeacherAllClosed(bool closed)
    {
        if (SelectedTeacher is not { } t) return;
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);
        t.ClosedSlots.Clear();
        if (closed)
        {
            for (int d = 0; d < days; d++)
                for (int h = 0; h < hours; h++)
                    t.ClosedSlots.Add((d, h));
        }
        RebuildTeacherMatrix();
    }

    private void AddNewRoom()
    {
        var r = _newRoomBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(r) || _dataset.Rooms.Contains(r, StringComparer.OrdinalIgnoreCase)) return;
        _dataset.Rooms.Add(r);
        _newRoomBox.Text = string.Empty;
        RefreshTeacherRoomCombos();
        RebuildRoomsList();
        RefreshGridEntities();
        UpdateRulesSummary();
    }

    private void UnlockAllPlacements()
    {
        for (int i = 0; i < _solution.Placements.Count; i++)
        {
            if (_solution.Placements[i].Locked)
                _solution.Placements[i] = _solution.Placements[i] with { Locked = false };
        }
        _dataset.PinnedPlacements.Clear();
        foreach (var c in _dataset.Courses)
            c.PinnedSlots.Clear();
        RebuildCoursesForSelectedClass();
        RebuildInteractiveGrid();
    }

    private async Task ImportTeachersFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Öğretmen Listesi İçe Aktar",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;
        try
        {
            SetStatusBanner("Öğretmen listesi okunuyor...", true);
            var pathList = paths.ToList();
            var (imported, warnings) = await Task.Run(() =>
            {
                var list = new List<TimetableTeacher>();
                var warn = new List<string>();
                foreach (var path in pathList)
                {
                    var rows = TabularImportHelper.ReadRowsFromFile(path, out var err);
                    if (!string.IsNullOrWhiteSpace(err)) warn.Add($"{Path.GetFileName(path)}: {err}");
                    list.AddRange(TimetableDataset.ParseTeachersFromRows(rows));
                }
                return (list, warn);
            });
            if (_disposed) return;

            await ConfirmAndApplyImportedTeachersAsync(imported, warnings);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task BulkPasteTeachersAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        try
        {
            var raw = await UiHelpers.PromptTextAsync(w, "Toplu Öğretmen Listesi Yapıştır",
                "Her satıra: Ad Soyad - Branş  veya  Ad Soyad ; Branş ; Günlük Maks biçiminde yapıştırın:",
                "", multiline: true);
            if (string.IsNullOrWhiteSpace(raw) || _disposed) return;
            var rows = TabularImportHelper.ParseDelimitedText(raw);
            var imported = TimetableDataset.ParseTeachersFromRows(rows);
            await ConfirmAndApplyImportedTeachersAsync(imported, new List<string>());
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w2)
                await UiHelpers.ShowInfoAsync(w2, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task ConfirmAndApplyImportedTeachersAsync(List<TimetableTeacher> parsed, List<string> warnings)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (parsed.Count == 0)
        {
            if (owner is not null)
            {
                string msg = warnings.Count > 0
                    ? string.Join("\n", warnings)
                    : "Dosyadan veya metinden geçerli öğretmen satırı algılanamadı.";
                await UiHelpers.ShowInfoAsync(owner, "Öğretmen Algılanamadı", msg);
            }
            return;
        }

        // Deduplicate parsed list by Turkish name
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        var uniqueParsed = parsed
            .GroupBy(t => t.Name.Trim(), trIgnore)
            .Select(g => g.First())
            .ToList();

        var previewLines = uniqueParsed
            .Select(t => $"{t.Name} — {(string.IsNullOrWhiteSpace(t.Branch) ? "Branş yok" : t.Branch)} (Maks {t.MaxDailyHours}s)")
            .ToList();

        ImportPreviewAction action = ImportPreviewAction.Append;
        if (owner is not null)
        {
            var res = await ImportPreviewDialog.ShowAsync(
                owner,
                "Öğretmen İçe Aktarma Önizleme",
                $"{uniqueParsed.Count} öğretmen algılandı.",
                previewLines);
            action = res.Action;
        }
        if (action == ImportPreviewAction.Cancel) return;

        if (action == ImportPreviewAction.Replace)
        {
            _dataset.Teachers.Clear();
            _dataset.Teachers.AddRange(uniqueParsed);
            var validIds = _dataset.Teachers.Select(t => t.Id).ToHashSet();
            _dataset.Courses.RemoveAll(c => !validIds.Contains(c.TeacherId));
            _solution.Placements.RemoveAll(p => !validIds.Contains(p.TeacherId));
        }
        else
        {
            var existingNames = _dataset.Teachers.Select(t => t.Name.Trim()).ToHashSet(trIgnore);
            foreach (var t in uniqueParsed)
            {
                if (existingNames.Add(t.Name.Trim()))
                    _dataset.Teachers.Add(t);
            }
        }

        _selectedTeacherId = _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;
        SyncAllFromDataset();
        SetStatusBanner($"{uniqueParsed.Count} öğretmen içe aktarıldı.", true);
    }

    private async Task ImportFullTimetableFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Ders Programı Özeti İçe Aktar (PDF / Excel / CSV)",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;

        try
        {
            SetStatusBanner("Ders programı özeti okunuyor...", true);
            var pathList = paths.ToList();
            var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);

            var (result, warnings, fallbackClassCount, fallbackTeacherCount) = await Task.Run(() =>
            {
                var res = TimetableImportParser.MergeFiles(pathList, out var warn);
                int fbClasses = 0;
                int fbTeachers = 0;
                if (!res.HasTimetableData)
                {
                    var clsSet = new HashSet<string>(trIgnore);
                    var tSet = new HashSet<string>(trIgnore);
                    foreach (var p in pathList)
                    {
                        var rows = TabularImportHelper.ReadRowsFromFile(p, out _);
                        foreach (var c in SchoolListImportParser.ParseClasses(rows, p)) clsSet.Add(c);
                        foreach (var t in TimetableDataset.ParseTeachersFromRows(rows)) tSet.Add(t.Name);
                    }
                    fbClasses = clsSet.Count;
                    fbTeachers = tSet.Count;
                }
                return (res, warn, fbClasses, fbTeachers);
            });
            if (_disposed) return;

            if (!result.HasTimetableData)
            {
                if (TopLevel.GetTopLevel(this) is Window w)
                {
                    string msg;
                    if (warnings.Count > 0)
                    {
                        msg = string.Join("\n", warnings);
                    }
                    else if (fallbackClassCount > 0 || fallbackTeacherCount > 0)
                    {
                        msg = $"Seçilen dosyada ders-saat-öğretmen dağılımı tablosu bulunamadı (yalnızca {fallbackClassCount} şube / {fallbackTeacherCount} öğretmen algılandı).\n\nSadece şube veya öğretmen eklemek için ilgili sekmedeki içe aktarma düğmelerini kullanabilirsiniz.";
                    }
                    else
                    {
                        msg = "Seçilen dosyadan ders programı özeti (sınıf, ders, saat ve öğretmen) algılanamadı.";
                    }
                    await UiHelpers.ShowInfoAsync(w, "Ders Programı Algılanamadı", msg);
                }
                SetStatusBanner("Ders programı özetinden tablo algılanamadı.", false);
                return;
            }

            await ConfirmAndApplyImportedTimetableAsync(result, warnings);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task ConfirmAndApplyImportedTimetableAsync(TimetableImportResult result, List<string> warnings)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);

        var summary = $"{result.Classes.Count} şube • {result.Teachers.Count} öğretmen • {result.Courses.Count} ders ({result.TotalHours} saat)";
        if (result.ClassHomeroomTeachers.Count > 0)
            summary += $" • {result.ClassHomeroomTeachers.Count} sınıf öğretmeni";
        if (result.UnassignedTeacherCourseCount > 0)
            summary += $"\nUyarı: {result.UnassignedTeacherCourseCount} derste öğretmen belirtilmemiş.";
        if (warnings.Count > 0)
            summary += $"\nNot: {warnings[0]}";

        var previewLines = new List<string>();
        foreach (var cls in result.Classes)
        {
            var clsCourses = result.Courses.Where(c => trIgnore.Equals(c.ClassName, cls)).ToList();
            int hrs = clsCourses.Sum(c => c.WeeklyHours);
            var hr = result.ClassHomeroomTeachers.TryGetValue(cls, out var hName) ? hName : string.Empty;
            var sample = string.Join(", ", clsCourses.Take(4).Select(c => $"{c.SubjectName}({c.WeeklyHours}s)"));
            if (clsCourses.Count > 4) sample += $" +{clsCourses.Count - 4} ders";
            var hrText = string.IsNullOrWhiteSpace(hr) ? string.Empty : $", Sınıf Öğrt: {hr}";
            previewLines.Add($"[Şube] {cls} ({hrs}s, {clsCourses.Count} ders{hrText}): {sample}");
        }

        if (result.Teachers.Count > 0)
        {
            previewLines.Add(string.Empty);
            previewLines.Add($"─── Algılanan Öğretmenler ({result.Teachers.Count}) ───");
            foreach (var t in result.Teachers)
            {
                var br = string.IsNullOrWhiteSpace(t.InferredBranch) ? "Branş yok" : t.InferredBranch;
                previewLines.Add($"[Öğretmen] {t.Name} — {br} ({t.TotalWeeklyHours}s, Maks {t.SuggestedMaxDailyHours}s/gün)");
            }
        }

        var action = ImportPreviewAction.Replace;
        if (owner is not null)
        {
            var res = await ImportPreviewDialog.ShowAsync(
                owner,
                "Ders Programı Özeti İçe Aktarma Önizleme",
                summary,
                previewLines);
            action = res.Action;
        }
        if (action == ImportPreviewAction.Cancel) return;

        ApplyImportedTimetable(result, action);
    }

    private void ApplyImportedTimetable(TimetableImportResult result, ImportPreviewAction action)
    {
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);

        if (action == ImportPreviewAction.Replace)
        {
            _dataset = result.ToDataset(_dataset.Title);
            _solution = new TimetableSolution();
            _pendingSwapSlot = null;
            _selectedClass = _dataset.Classes.FirstOrDefault() ?? string.Empty;
            _selectedTeacherId = _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;
            SyncAllFromDataset();
            SetStatusBanner($"{result.Classes.Count} şube, {result.Teachers.Count} öğretmen ve {result.Courses.Count} ders ({result.TotalHours} saat) içe aktarıldı. Program dağıtılıyor...", true);
            _ = RunSolveAsync(preserveLocks: false);
            return;
        }

        // Append into existing dataset
        _dataset.HoursPerDay = Math.Clamp(Math.Max(_dataset.HoursPerDay, result.SuggestedHoursPerDay), 1, 12);
        foreach (var cls in result.Classes)
        {
            if (!_dataset.Classes.Contains(cls, trIgnore))
                _dataset.Classes.Add(cls);
        }

        foreach (var kv in result.ClassHomeroomTeachers)
        {
            if (string.IsNullOrWhiteSpace(_dataset.GetHomeroomTeacher(kv.Key)) && !string.IsNullOrWhiteSpace(kv.Value))
                _dataset.SetHomeroomTeacher(kv.Key, kv.Value);
        }

        foreach (var room in result.Rooms)
        {
            if (!_dataset.Rooms.Contains(room, trIgnore))
                _dataset.Rooms.Add(room);
        }

        var teacherIdByName = new Dictionary<string, string>(trIgnore);
        foreach (var t in _dataset.Teachers)
            teacherIdByName.TryAdd(t.Name.Trim(), t.Id);

        foreach (var impT in result.Teachers)
        {
            var tName = impT.Name.Trim();
            if (!teacherIdByName.ContainsKey(tName))
            {
                var nt = new TimetableTeacher
                {
                    Id = "t_" + Guid.NewGuid().ToString("N")[..6],
                    Name = tName,
                    Branch = impT.InferredBranch.Trim(),
                    MaxDailyHours = Math.Clamp(impT.SuggestedMaxDailyHours, 1, Math.Max(6, _dataset.HoursPerDay))
                };
                _dataset.Teachers.Add(nt);
                teacherIdByName[tName] = nt.Id;
            }
        }

        int addedCourses = 0;
        foreach (var c in result.Courses)
        {
            string tid = string.Empty;
            if (!string.IsNullOrWhiteSpace(c.TeacherName))
                teacherIdByName.TryGetValue(c.TeacherName.Trim(), out tid!);
            tid ??= string.Empty;

            bool exists = _dataset.Courses.Any(existing =>
                trIgnore.Equals(existing.ClassName, c.ClassName) &&
                trIgnore.Equals(existing.CourseCode, c.CourseCode) &&
                trIgnore.Equals(existing.SubjectName, c.SubjectName) &&
                string.Equals(existing.TeacherId, tid, StringComparison.OrdinalIgnoreCase));
            if (!exists)
            {
                _dataset.Courses.Add(new TimetableCourse
                {
                    ClassName = c.ClassName.Trim(),
                    CourseCode = c.CourseCode.Trim(),
                    SubjectName = c.SubjectName.Trim(),
                    TeacherId = tid,
                    RoomName = c.RoomName.Trim(),
                    WeeklyHours = Math.Clamp(c.WeeklyHours, 1, 20),
                    BlockSize = c.WeeklyHours >= 2 ? 2 : 1,
                    BlockPattern = string.Empty
                });
                addedCourses++;
            }
        }

        if (string.IsNullOrWhiteSpace(_selectedClass))
            _selectedClass = _dataset.Classes.FirstOrDefault() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(_selectedTeacherId))
            _selectedTeacherId = _dataset.Teachers.FirstOrDefault()?.Id ?? string.Empty;

        SyncAllFromDataset();
        SetStatusBanner($"Mevcut programa {addedCourses} yeni ders ve {result.Classes.Count} şube işlendi. Yeniden dağıtılıyor...", true);
        _ = RunSolveAsync(preserveLocks: true);
    }

    private async Task ImportClassesFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Sınıf / Şube Listesi İçe Aktar (PDF / Excel / CSV)",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;

        try
        {
            SetStatusBanner("Şube listesi okunuyor...", true);
            var pathList = paths.ToList();
            var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
            var (fullResult, sorted, warnings) = await Task.Run(() =>
            {
                var ttResult = TimetableImportParser.MergeFiles(pathList, out var warn);
                if (ttResult.HasTimetableData)
                {
                    return (ttResult, ttResult.Classes, warn);
                }

                var discovered = new HashSet<string>(trIgnore);
                foreach (var path in pathList)
                {
                    var rows = TabularImportHelper.ReadRowsFromFile(path, out var err);
                    if (!string.IsNullOrWhiteSpace(err)) warn.Add($"{Path.GetFileName(path)}: {err}");
                    foreach (var cls in SchoolListImportParser.ParseClasses(rows, path))
                        discovered.Add(cls);
                }

                var ordered = discovered
                    .OrderBy(c => OkulTorenStudio.Core.School.ExamSeatingSolver.ExtractGradeLevel(c))
                    .ThenBy(c => c, trIgnore)
                    .ToList();
                return (ttResult, ordered, warn);
            });
            if (_disposed) return;

            if (fullResult.HasTimetableData)
            {
                await ConfirmAndApplyImportedTimetableAsync(fullResult, warnings);
                return;
            }

            var owner = TopLevel.GetTopLevel(this) as Window;
            if (sorted.Count == 0)
            {
                if (owner is not null)
                {
                    string msg = warnings.Count > 0
                        ? string.Join("\n", warnings)
                        : "Seçilen dosyalardan şube bilgisi algılanamadı (örn. 9-A, 10-B).";
                    await UiHelpers.ShowInfoAsync(owner, "Şube Algılanamadı", msg);
                }
                return;
            }

            ImportPreviewAction action = ImportPreviewAction.Append;
            if (owner is not null)
            {
                var res = await ImportPreviewDialog.ShowAsync(
                    owner,
                    "Şube Listesi İçe Aktarma Önizleme",
                    $"{sorted.Count} benzersiz şube algılandı.",
                    sorted);
                action = res.Action;
            }
            if (action == ImportPreviewAction.Cancel) return;

            ApplyImportedClasses(sorted, action);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task OpenBulkClassGeneratorAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        try
        {
            var res = await ImportPreviewDialog.ShowBulkClassGeneratorAsync(owner);
            if (_disposed || res.Action == ImportPreviewAction.Cancel || res.Classes.Count == 0) return;
            ApplyImportedClasses(res.Classes, res.Action);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Şube Oluşturma Hatası", ex.Message);
        }
    }

    private void ApplyImportedClasses(IReadOnlyList<string> classes, ImportPreviewAction action)
    {
        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        if (action == ImportPreviewAction.Replace)
        {
            _dataset.Classes.Clear();
            _dataset.Classes.AddRange(classes.Distinct(trIgnore));
            var valid = _dataset.Classes.ToHashSet(trIgnore);
            _dataset.Courses.RemoveAll(c => !valid.Contains(c.ClassName));
            _solution.Placements.RemoveAll(p => !valid.Contains(p.ClassName));
        }
        else
        {
            foreach (var c in classes)
            {
                if (!_dataset.Classes.Contains(c, trIgnore))
                    _dataset.Classes.Add(c);
            }
        }

        _selectedClass = _dataset.Classes.FirstOrDefault() ?? string.Empty;
        SyncAllFromDataset();
        SetStatusBanner($"{classes.Count} şube listeye işlendi.", true);
    }

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Ders Programı Aç", ("Ders Programı Projesi", TtProjPatterns));
        if (string.IsNullOrEmpty(path)) return;
        var res = await Task.Run(() => (Ok: TimetableDataset.LoadFromFile(path, out var loaded, out var err), Loaded: loaded, Err: err));
        if (res.Ok)
        {
            LoadPreset(res.Loaded);
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Açma Hatası", res.Err);
        }
    }

    private async Task SaveProjectAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programı Kaydet", "DersProgrami.ttproj", "ttproj", "Ders Programı Projesi", "*.ttproj");
        if (string.IsNullOrEmpty(path)) return;
        var ds = _dataset;
        var res = await Task.Run(() => (Ok: TimetableDataset.SaveToFile(ds, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Kaydedildi" : "Hata", res.Ok ? $"Proje kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportPdfAsync()
    {
        if (_solution.Placements.Count == 0) await RunSolveAsync(preserveLocks: true);
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programı PDF İndir", "HaftalikDersProgrami.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        string scope = (_previewTargetCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var profile = SchoolProfileStore.Load();
        var ds = _dataset;
        var sol = _solution;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportTimetablePdf(profile, ds, sol, scope, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Ders programı PDF kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportDocxAsync()
    {
        if (_solution.Placements.Count == 0) await RunSolveAsync(preserveLocks: true);
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programı Word İndir", "HaftalikDersProgrami.docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);
        var tMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);
        var headers = new List<string>(days + 1) { "Ders" };
        for (int d = 0; d < days; d++)
            headers.Add(DayNames[d % DayNames.Length]);
        var sections = new List<DocxTableSection>();

        foreach (var cls in _dataset.Classes)
        {
            var rows = new List<IReadOnlyList<string>>();
            for (int h = 0; h < hours; h++)
            {
                var row = new List<string> { $"{h + 1}. Ders" };
                for (int d = 0; d < days; d++)
                {
                    var p = _solution.Placements.FirstOrDefault(x => x.ClassName == cls && x.Day == d && x.Hour == h);
                    if (p is null) row.Add("-");
                    else
                    {
                        var tn = tMap.GetValueOrDefault(p.TeacherId, "");
                        var rm = string.IsNullOrWhiteSpace(p.RoomName) ? "" : $" [{p.RoomName}]";
                        row.Add($"{p.SubjectName}\n{tn}{rm}");
                    }
                }
                rows.Add(row);
            }
            sections.Add(new DocxTableSection($"{cls} Şubesi Haftalık Ders Programı", _dataset.Title, headers, rows));
        }

        var profile = SchoolProfileStore.Load();
        var title = _dataset.Title;
        var res = await Task.Run(() => (Ok: DocxExporter.ExportTabularDocumentDocx(profile, title, "Sınıf Haftalık Ders Programları", sections, landscape: true, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Word Oluşturuldu" : "Hata", res.Ok ? $"Word belgesi kaydedildi:\n{path}" : res.Err);
        }
    }

    private static StackPanel MakeLabeled(string label, Control ctrl) =>
        UiHelpers.MakeLabeled(label, ctrl, 4).Also(p => p.Margin = new Thickness(0, 0, 12, 6));

    private Border MakeKpiBadge(string title, TextBlock valueTb)
    {
        var label = new TextBlock { Text = title, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        label[!TextBlock.ForegroundProperty] = this.GetResourceObservable("MutedTextBrush").ToBinding();
        valueTb.FontSize = 11.5;
        valueTb.VerticalAlignment = VerticalAlignment.Center;
        valueTb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("PrimaryTextBrush").ToBinding();

        var badge = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { label, valueTb }
            }
        };
        badge[!Border.BackgroundProperty] = this.GetResourceObservable("CardBgBrush").ToBinding();
        badge[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();
        return badge;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ThemeManager.ThemeChanged -= _themeChangedHandler;
        _previewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
