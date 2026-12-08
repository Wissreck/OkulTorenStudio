using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Timetable;

namespace OkulTorenStudio.App.Views;

public class TimetableView : UserControl
{
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
    private static readonly string[] ShortDays = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };

    private TimetableDataset _dataset;
    private TimetableSolution _solution = new();
    private bool _syncing;
    private (int Day, int Hour)? _pendingSwapSlot;

    // Top bar
    private readonly TextBox _titleBox = new() { MinWidth = 210, Watermark = "Ders programı başlığı..." };
    private readonly ComboBox _daysCombo = new() { Width = 148 };
    private readonly NumericUpDown _hoursSpin = new() { Minimum = 4, Maximum = 12, Width = 78, Increment = 1 };

    // Left Tab 1: Classes & Rooms
    private readonly TextBox _newClassBox = new() { Watermark = "Örn: 9-A, 10-B" };
    private readonly ListBox _classesList = new() { Height = 165 };
    private readonly TextBox _newRoomBox = new() { Watermark = "Örn: Fizik Lab, Bilgisayar Atölyesi" };
    private readonly ListBox _roomsList = new() { Height = 155 };

    // Left Tab 2: Teachers & Closed Matrix
    private readonly TextBox _newTeacherNameBox = new() { Watermark = "Ad Soyad" };
    private readonly TextBox _newTeacherBranchBox = new() { Watermark = "Branş (ör. Matematik)" };
    private readonly NumericUpDown _newTeacherMaxSpin = new() { Minimum = 1, Maximum = 12, Value = 6, Width = 76 };
    private readonly ListBox _teachersList = new() { Height = 155 };
    private readonly TextBlock _selectedTeacherTitle = new() { FontWeight = FontWeight.Bold, FontSize = 12, Text = "Bir öğretmen seçin" };
    private readonly TextBox _editTeacherBranchBox = new() { Watermark = "Branş" };
    private readonly NumericUpDown _editTeacherMaxSpin = new() { Minimum = 1, Maximum = 12, Value = 6, Width = 78 };
    private readonly Grid _closedMatrixGrid = new();

    // Left Tab 3: Courses
    private readonly ComboBox _courseClassCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _courseSubjectBox = new() { Watermark = "Ders adı (ör. Matematik)" };
    private readonly ComboBox _courseTeacherCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _courseRoomCombo = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _courseHoursSpin = new() { Minimum = 1, Maximum = 24, Value = 4, Width = 78 };
    private readonly NumericUpDown _courseBlockSpin = new() { Minimum = 1, Maximum = 4, Value = 2, Width = 74 };
    private readonly ComboBox _courseFilterCombo = new() { MinWidth = 140 };
    private readonly ListBox _coursesList = new() { Height = 260 };

    // Right: Status + Mode + Visual Weekly Grid
    private readonly Border _statusBorder = new()
    {
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 8),
        Margin = new Thickness(0, 0, 0, 8),
        Background = new SolidColorBrush(Color.Parse("#EFF6FF")),
        BorderBrush = new SolidColorBrush(Color.Parse("#BFDBFE")),
        BorderThickness = new Thickness(1)
    };
    private readonly TextBlock _statusText = new()
    {
        FontSize = 12,
        FontWeight = FontWeight.SemiBold,
        TextWrapping = TextWrapping.Wrap,
        Foreground = new SolidColorBrush(Color.Parse("#1E3A8A"))
    };
    private readonly TextBlock _swapHintText = new()
    {
        FontSize = 11.5,
        Foreground = new SolidColorBrush(Color.Parse("#475569")),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button _btnCancelSwap;

    private readonly ComboBox _viewModeCombo = new() { Width = 175 };
    private readonly ComboBox _entityCombo = new() { MinWidth = 220 };
    private readonly Grid _timetableGrid = new();

    public TimetableView()
    {
        _dataset = TimetableDataset.CreateSample();

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // 1. TOP TOOLBAR
        var topDock = new DockPanel();
        var leftBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        leftBar.Children.Add(new TextBlock
        {
            Text = "Ders Programı",
            FontSize = 16,
            FontWeight = FontWeight.ExtraBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        _titleBox.Text = _dataset.Title;
        _titleBox.TextChanged += (_, _) =>
        {
            if (!_syncing) _dataset.Title = string.IsNullOrWhiteSpace(_titleBox.Text) ? "Haftalık Ders Programı" : _titleBox.Text.Trim();
        };
        leftBar.Children.Add(_titleBox);

        _daysCombo.ItemsSource = new[] { "5 Gün (Pzt–Cum)", "6 Gün (Pzt–Cmt)" };
        _daysCombo.SelectedIndex = 0;
        _daysCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            _dataset.NumDays = _daysCombo.SelectedIndex == 1 ? 6 : 5;
            _pendingSwapSlot = null;
            RebuildClosedMatrix();
            RebuildVisualGrid();
        };
        leftBar.Children.Add(_daysCombo);

        leftBar.Children.Add(new TextBlock { Text = "Saat:", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
        _hoursSpin.Value = _dataset.HoursPerDay;
        _hoursSpin.ValueChanged += (_, _) =>
        {
            if (_syncing) return;
            _dataset.HoursPerDay = Math.Clamp((int)(_hoursSpin.Value ?? 7), 4, 12);
            _pendingSwapSlot = null;
            RebuildClosedMatrix();
            RebuildVisualGrid();
        };
        leftBar.Children.Add(_hoursSpin);

        var rightBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        rightBar.Children.Add(UiHelpers.MakeButton("Aç (.ttproj)", null, () => _ = OpenProjectAsync()));
        rightBar.Children.Add(UiHelpers.MakeButton("Kaydet", null, () => _ = SaveProjectAsync()));
        rightBar.Children.Add(UiHelpers.MakeButton("Örnek Veri", null, ResetToSample));
        rightBar.Children.Add(UiHelpers.MakeButton("Otomatik Dağıt", "primary", RunSolve));

        var btnPdf = UiHelpers.MakeButton("A4 PDF ▾", "success");
        var pdfMenu = new ContextMenu();
        pdfMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Sınıf Programları (A4 PDF)", () => _ = ExportPdfAsync("Classes")),
            MakeMenuItem("Öğretmen Programları (A4 PDF)", () => _ = ExportPdfAsync("Teachers")),
            MakeMenuItem("Tümü — Sınıflar + Öğretmenler (A4 PDF)", () => _ = ExportPdfAsync("All"))
        };
        btnPdf.Click += (_, _) => pdfMenu.Open(btnPdf);
        rightBar.Children.Add(btnPdf);
        rightBar.Children.Add(UiHelpers.MakeButton("Word (.docx)", null, () => _ = ExportDocxAsync()));

        DockPanel.SetDock(rightBar, Dock.Right);
        topDock.Children.Add(rightBar);
        topDock.Children.Add(leftBar);

        var topToolbar = UiHelpers.CreateToolbar(topDock);
        topToolbar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topToolbar, Dock.Top);
        root.Children.Add(topToolbar);

        // 2. MAIN WORKSPACE: LEFT CRUD TABS + RIGHT VISUAL GRID
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("420,*") };

        // 2A. LEFT TABS
        var tabs = new TabControl();

        // --- TAB 1: CLASSES & ROOMS ---
        var tab1Panel = new StackPanel { Spacing = 10, Margin = new Thickness(4) };
        tab1Panel.Children.Add(UiHelpers.SectionTitle("SINIFLAR / ŞUBELER"));
        var clsAddRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_newClassBox, 0);
        var btnAddCls = UiHelpers.MakeButton("+ Ekle", "primary", AddClassesFromInput);
        btnAddCls.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(btnAddCls, 1);
        clsAddRow.Children.AddRange(new Control[] { _newClassBox, btnAddCls });
        tab1Panel.Children.Add(clsAddRow);
        tab1Panel.Children.Add(new TextBlock { Text = "Virgülle birden fazla sınıf girebilirsiniz (ör. 9-A, 9-B, 10-A).", FontSize = 11, Classes = { "muted" } });
        tab1Panel.Children.Add(_classesList);
        tab1Panel.Children.Add(UiHelpers.MakeButton("Seçili Sınıfı Sil", "danger", DeleteSelectedClass));

        tab1Panel.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        tab1Panel.Children.Add(UiHelpers.SectionTitle("DERSLİKLER / LABORATUVARLAR (OPSİYONEL)"));
        var roomAddRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_newRoomBox, 0);
        var btnAddRoom = UiHelpers.MakeButton("+ Ekle", null, AddRoomFromInput);
        btnAddRoom.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(btnAddRoom, 1);
        roomAddRow.Children.AddRange(new Control[] { _newRoomBox, btnAddRoom });
        tab1Panel.Children.Add(roomAddRow);
        tab1Panel.Children.Add(_roomsList);
        tab1Panel.Children.Add(UiHelpers.MakeButton("Seçili Dersliği Sil", "danger", DeleteSelectedRoom));

        tabs.Items.Add(new TabItem { Header = "Sınıflar & Derslik", Content = new ScrollViewer { Content = tab1Panel } });

        // --- TAB 2: TEACHERS & CLOSED SLOTS ---
        var tab2Panel = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        tab2Panel.Children.Add(UiHelpers.SectionTitle("ÖĞRETMEN EKLE / İÇE AKTAR"));

        var tAddGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _newTeacherNameBox.Margin = new Thickness(0, 0, 4, 0);
        _newTeacherBranchBox.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_newTeacherNameBox, 0);
        Grid.SetColumn(_newTeacherBranchBox, 1);
        tAddGrid.Children.AddRange(new Control[] { _newTeacherNameBox, _newTeacherBranchBox });
        tab2Panel.Children.Add(tAddGrid);

        var tAddRow2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        tAddRow2.Children.Add(new TextBlock { Text = "Günlük Maks:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
        tAddRow2.Children.Add(_newTeacherMaxSpin);
        tAddRow2.Children.Add(UiHelpers.MakeButton("+ Öğretmen Ekle", "primary", AddTeacherFromInput));
        tab2Panel.Children.Add(tAddRow2);

        var tImportRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        tImportRow.Children.Add(UiHelpers.MakeButton("Excel / CSV İçe Aktar", null, () => _ = ImportTeachersFileAsync()));
        tImportRow.Children.Add(UiHelpers.MakeButton("Toplu Yapıştır", null, () => _ = PasteTeachersBulkAsync()));
        tImportRow.Children.Add(UiHelpers.MakeButton("Sil", "danger", DeleteSelectedTeacher));
        tab2Panel.Children.Add(tImportRow);

        _teachersList.SelectionChanged += (_, _) => LoadSelectedTeacherDetails();
        tab2Panel.Children.Add(_teachersList);

        tab2Panel.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        tab2Panel.Children.Add(_selectedTeacherTitle);

        var tEditRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
        _editTeacherBranchBox.Margin = new Thickness(0, 0, 6, 0);
        var maxLbl = new TextBlock { Text = "Maks:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), Classes = { "muted" } };
        var btnSaveT = UiHelpers.MakeButton("Güncelle", null, UpdateSelectedTeacherDetails);
        btnSaveT.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_editTeacherBranchBox, 0);
        Grid.SetColumn(maxLbl, 1);
        Grid.SetColumn(_editTeacherMaxSpin, 2);
        Grid.SetColumn(btnSaveT, 3);
        tEditRow.Children.AddRange(new Control[] { _editTeacherBranchBox, maxLbl, _editTeacherMaxSpin, btnSaveT });
        tab2Panel.Children.Add(tEditRow);

        tab2Panel.Children.Add(new TextBlock
        {
            Text = "Kapalı Gün/Saat Matrisi (kırmızı kutu = öğretmenin kapalı saati):",
            FontSize = 11,
            Classes = { "muted" }
        });
        tab2Panel.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 230,
            Content = _closedMatrixGrid
        });

        tabs.Items.Add(new TabItem { Header = "Öğretmenler", Content = new ScrollViewer { Content = tab2Panel } });

        // --- TAB 3: COURSES ---
        var tab3Panel = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        tab3Panel.Children.Add(UiHelpers.SectionTitle("HAFTALIK DERS YÜKÜ TANIMLA"));

        var cRow1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var cClsBox = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 0, 4, 0),
            Children = { new TextBlock { Text = "Sınıf:", FontSize = 11, Classes = { "muted" } }, _courseClassCombo }
        };
        var cSubBox = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(4, 0, 0, 0),
            Children = { new TextBlock { Text = "Ders Adı:", FontSize = 11, Classes = { "muted" } }, _courseSubjectBox }
        };
        Grid.SetColumn(cClsBox, 0); Grid.SetColumn(cSubBox, 1);
        cRow1.Children.AddRange(new Control[] { cClsBox, cSubBox });
        tab3Panel.Children.Add(cRow1);

        var cRow2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var cTchBox = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(0, 0, 4, 0),
            Children = { new TextBlock { Text = "Öğretmen:", FontSize = 11, Classes = { "muted" } }, _courseTeacherCombo }
        };
        var cRmBox = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(4, 0, 0, 0),
            Children = { new TextBlock { Text = "Derslik / Atölye:", FontSize = 11, Classes = { "muted" } }, _courseRoomCombo }
        };
        Grid.SetColumn(cTchBox, 0); Grid.SetColumn(cRmBox, 1);
        cRow2.Children.AddRange(new Control[] { cTchBox, cRmBox });
        tab3Panel.Children.Add(cRow2);

        var cRow3 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        cRow3.Children.Add(new TextBlock { Text = "Haftalık Saat:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
        cRow3.Children.Add(_courseHoursSpin);
        cRow3.Children.Add(new TextBlock { Text = "Blok:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
        cRow3.Children.Add(_courseBlockSpin);
        cRow3.Children.Add(UiHelpers.MakeButton("+ Ders Ekle", "primary", AddCourseFromInput));
        tab3Panel.Children.Add(cRow3);

        tab3Panel.Children.Add(new Separator { Margin = new Thickness(0, 2) });

        var cListHeader = new DockPanel();
        _courseFilterCombo.SelectionChanged += (_, _) => { if (!_syncing) RefreshCoursesList(); };
        var cDelBtn = UiHelpers.MakeButton("Seçili Dersi Sil", "danger", DeleteSelectedCourse);
        cDelBtn.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(cDelBtn, Dock.Right);
        DockPanel.SetDock(_courseFilterCombo, Dock.Right);
        cListHeader.Children.Add(cDelBtn);
        cListHeader.Children.Add(_courseFilterCombo);
        cListHeader.Children.Add(UiHelpers.SectionTitle("TANIMLI DERSLER"));
        tab3Panel.Children.Add(cListHeader);
        tab3Panel.Children.Add(_coursesList);

        tabs.Items.Add(new TabItem { Header = "Ders Yükü", Content = new ScrollViewer { Content = tab3Panel } });

        var leftCard = UiHelpers.CreateCard(tabs, 10);
        leftCard.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(leftCard, 0);
        mainGrid.Children.Add(leftCard);

        // 2B. RIGHT: STATUS + VISUAL WEEKLY TABLE + CLICK-TO-SWAP
        var rightDock = new DockPanel();

        _statusBorder.Child = _statusText;
        DockPanel.SetDock(_statusBorder, Dock.Top);
        rightDock.Children.Add(_statusBorder);

        var filterBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var filterLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _viewModeCombo.ItemsSource = new[] { "Sınıf Görünümü", "Öğretmen Görünümü", "Derslik Görünümü" };
        _viewModeCombo.SelectedIndex = 0;
        _viewModeCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            _pendingSwapSlot = null;
            RefreshEntitySelector();
            RebuildVisualGrid();
        };
        _entityCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            _pendingSwapSlot = null;
            RebuildVisualGrid();
        };
        filterLeft.Children.Add(new TextBlock { Text = "Görünüm:", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        filterLeft.Children.Add(_viewModeCombo);
        filterLeft.Children.Add(_entityCombo);

        _btnCancelSwap = UiHelpers.MakeButton("Seçimi İptal", null, () =>
        {
            _pendingSwapSlot = null;
            RebuildVisualGrid();
        });
        _btnCancelSwap.IsVisible = false;
        _btnCancelSwap.Padding = new Thickness(8, 4);

        var filterRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        filterRight.Children.Add(_swapHintText);
        filterRight.Children.Add(_btnCancelSwap);
        DockPanel.SetDock(filterRight, Dock.Right);

        filterBar.Children.Add(filterRight);
        filterBar.Children.Add(filterLeft);
        DockPanel.SetDock(filterBar, Dock.Top);
        rightDock.Children.Add(filterBar);

        var gridScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _timetableGrid
        };
        rightDock.Children.Add(gridScroll);

        var rightCard = UiHelpers.CreateCard(rightDock, 14);
        Grid.SetColumn(rightCard, 1);
        mainGrid.Children.Add(rightCard);

        root.Children.Add(mainGrid);
        Content = root;

        SyncAllInputsFromDataset();
        RunSolve();
    }

    private static MenuItem MakeMenuItem(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    private void SyncAllInputsFromDataset()
    {
        _syncing = true;
        _titleBox.Text = _dataset.Title;
        _daysCombo.SelectedIndex = _dataset.NumDays >= 6 ? 1 : 0;
        _hoursSpin.Value = Math.Clamp(_dataset.HoursPerDay, 4, 12);

        RefreshClassesAndRoomsLists();
        RefreshTeachersList();
        RefreshCourseDropdowns();
        RefreshCoursesList();
        RefreshEntitySelector();
        _syncing = false;

        LoadSelectedTeacherDetails();
        RebuildVisualGrid();
    }

    private void RefreshClassesAndRoomsLists()
    {
        _classesList.ItemsSource = _dataset.Classes.ToList();
        _roomsList.ItemsSource = _dataset.Rooms.ToList();
    }

    private void RefreshTeachersList()
    {
        int prev = _teachersList.SelectedIndex;
        _teachersList.ItemsSource = _dataset.Teachers
            .Select(t => $"{t.Name}{(string.IsNullOrWhiteSpace(t.Branch) ? "" : $" ({t.Branch})")}  •  Maks {t.MaxDailyHours}s  •  {t.ClosedSlots.Count} kapalı")
            .ToList();
        if (_dataset.Teachers.Count > 0)
            _teachersList.SelectedIndex = Math.Clamp(prev < 0 ? 0 : prev, 0, _dataset.Teachers.Count - 1);
    }

    private void RefreshCourseDropdowns()
    {
        var classOpts = new List<string>();
        if (_dataset.Classes.Count > 1) classOpts.Add("Tüm Sınıflar");
        classOpts.AddRange(_dataset.Classes);
        _courseClassCombo.ItemsSource = classOpts;
        if (classOpts.Count > 0 && _courseClassCombo.SelectedIndex < 0)
            _courseClassCombo.SelectedIndex = _dataset.Classes.Count > 1 ? 1 : 0;

        _courseTeacherCombo.ItemsSource = _dataset.Teachers
            .Select(t => string.IsNullOrWhiteSpace(t.Branch) ? t.Name : $"{t.Name} ({t.Branch})")
            .ToList();
        if (_dataset.Teachers.Count > 0 && _courseTeacherCombo.SelectedIndex < 0)
            _courseTeacherCombo.SelectedIndex = 0;

        var roomOpts = new List<string> { "(Normal Sınıf)" };
        roomOpts.AddRange(_dataset.Rooms);
        _courseRoomCombo.ItemsSource = roomOpts;
        _courseRoomCombo.SelectedIndex = 0;

        var filterOpts = new List<string> { "Tüm Sınıflar" };
        filterOpts.AddRange(_dataset.Classes);
        _courseFilterCombo.ItemsSource = filterOpts;
        if (_courseFilterCombo.SelectedIndex < 0) _courseFilterCombo.SelectedIndex = 0;
    }

    private List<TimetableCourse> GetFilteredCourses()
    {
        var selFilter = _courseFilterCombo.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(selFilter) || selFilter == "Tüm Sınıflar")
            return _dataset.Courses.ToList();
        return _dataset.Courses.Where(c => c.ClassName == selFilter).ToList();
    }

    private void RefreshCoursesList()
    {
        var tMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);
        var items = GetFilteredCourses();
        _coursesList.ItemsSource = items.Select(c =>
        {
            var tName = tMap.TryGetValue(c.TeacherId, out var n) ? n : c.TeacherId;
            var rm = string.IsNullOrWhiteSpace(c.RoomName) ? string.Empty : $"  [{c.RoomName}]";
            return $"{c.ClassName}  •  {c.SubjectName}  —  {tName}  ({c.WeeklyHours}s / Blok {c.BlockSize}){rm}";
        }).ToList();
    }

    private void RefreshEntitySelector()
    {
        int mode = _viewModeCombo.SelectedIndex;
        List<string> opts;
        if (mode == 0)
        {
            opts = _dataset.Classes.ToList();
        }
        else if (mode == 1)
        {
            opts = _dataset.Teachers.Select(t => string.IsNullOrWhiteSpace(t.Branch) ? t.Name : $"{t.Name} ({t.Branch})").ToList();
        }
        else
        {
            opts = _dataset.Rooms.ToList();
            if (opts.Count == 0) opts.Add("(Tanımlı derslik yok)");
        }

        _entityCombo.ItemsSource = opts;
        if (opts.Count > 0)
            _entityCombo.SelectedIndex = 0;
    }

    private void LoadSelectedTeacherDetails()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count)
        {
            _selectedTeacherTitle.Text = "Kapalı saatler için soldan öğretmen seçin";
            _closedMatrixGrid.Children.Clear();
            return;
        }

        var t = _dataset.Teachers[idx];
        _selectedTeacherTitle.Text = $"Seçili Öğretmen: {t.Name}";
        _editTeacherBranchBox.Text = t.Branch;
        _editTeacherMaxSpin.Value = Math.Clamp(t.MaxDailyHours, 1, 12);
        RebuildClosedMatrix();
    }

    private void RebuildClosedMatrix()
    {
        _closedMatrixGrid.Children.Clear();
        _closedMatrixGrid.RowDefinitions.Clear();
        _closedMatrixGrid.ColumnDefinitions.Clear();

        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count) return;

        var teacher = _dataset.Teachers[idx];
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        _closedMatrixGrid.ColumnDefinitions.Add(new ColumnDefinition(44, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _closedMatrixGrid.ColumnDefinitions.Add(new ColumnDefinition(52, GridUnitType.Pixel));

        _closedMatrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int h = 0; h < hours; h++)
            _closedMatrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int d = 0; d < days; d++)
        {
            var dh = new TextBlock
            {
                Text = ShortDays[d % 7],
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(2)
            };
            Grid.SetRow(dh, 0);
            Grid.SetColumn(dh, d + 1);
            _closedMatrixGrid.Children.Add(dh);
        }

        for (int h = 0; h < hours; h++)
        {
            var hl = new TextBlock
            {
                Text = $"{h + 1}.D",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Classes = { "muted" },
                Margin = new Thickness(2)
            };
            Grid.SetRow(hl, h + 1);
            Grid.SetColumn(hl, 0);
            _closedMatrixGrid.Children.Add(hl);

            for (int d = 0; d < days; d++)
            {
                int dayCopy = d;
                int hourCopy = h;
                bool closed = teacher.ClosedSlots.Contains((dayCopy, hourCopy));
                var btn = new Button
                {
                    Content = closed ? "Kapalı" : "Açık",
                    FontSize = 10,
                    Padding = new Thickness(2),
                    Height = 24,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(1),
                    Background = new SolidColorBrush(Color.Parse(closed ? "#FEE2E2" : "#F8FAFC")),
                    Foreground = new SolidColorBrush(Color.Parse(closed ? "#B91C1C" : "#475569")),
                    BorderBrush = new SolidColorBrush(Color.Parse(closed ? "#FCA5A5" : "#CBD5E1")),
                    BorderThickness = new Thickness(1)
                };
                btn.Click += (_, _) =>
                {
                    if (teacher.ClosedSlots.Contains((dayCopy, hourCopy)))
                        teacher.ClosedSlots.Remove((dayCopy, hourCopy));
                    else
                        teacher.ClosedSlots.Add((dayCopy, hourCopy));

                    RefreshTeachersList();
                    RebuildClosedMatrix();
                    if (_viewModeCombo.SelectedIndex == 1) RebuildVisualGrid();
                };
                Grid.SetRow(btn, h + 1);
                Grid.SetColumn(btn, d + 1);
                _closedMatrixGrid.Children.Add(btn);
            }
        }
    }

    private void RebuildVisualGrid()
    {
        _timetableGrid.Children.Clear();
        _timetableGrid.RowDefinitions.Clear();
        _timetableGrid.ColumnDefinitions.Clear();

        int mode = _viewModeCombo.SelectedIndex; // 0=Class, 1=Teacher, 2=Room
        int entityIdx = _entityCombo.SelectedIndex;
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        if (mode == 0 && _pendingSwapSlot is { } sel)
        {
            _swapHintText.Text = $"Seçili: {ShortDays[sel.Day % 7]} {sel.Hour + 1}. Ders — Değiştirmek için hedef saate tıklayın";
            _btnCancelSwap.IsVisible = true;
        }
        else if (mode == 0)
        {
            _swapHintText.Text = "İpucu: Elle yer değiştirmek için iki hücreye sırayla tıklayın.";
            _btnCancelSwap.IsVisible = false;
        }
        else
        {
            _swapHintText.Text = "Sürükle/yer değiştirme Sınıf Görünümü'nde aktiftir.";
            _btnCancelSwap.IsVisible = false;
        }

        string? selectedClass = mode == 0 && entityIdx >= 0 && entityIdx < _dataset.Classes.Count
            ? _dataset.Classes[entityIdx]
            : null;
        TimetableTeacher? selectedTeacher = mode == 1 && entityIdx >= 0 && entityIdx < _dataset.Teachers.Count
            ? _dataset.Teachers[entityIdx]
            : null;
        string? selectedRoom = mode == 2 && entityIdx >= 0 && entityIdx < _dataset.Rooms.Count
            ? _dataset.Rooms[entityIdx]
            : null;

        _timetableGrid.ColumnDefinitions.Add(new ColumnDefinition(74, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _timetableGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        _timetableGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int h = 0; h < hours; h++)
            _timetableGrid.RowDefinitions.Add(new RowDefinition(68, GridUnitType.Pixel));

        // Top-left header cell
        var corner = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
            Padding = new Thickness(8, 8),
            Margin = new Thickness(1),
            CornerRadius = new CornerRadius(4, 0, 0, 0),
            Child = new TextBlock { Text = "Saat", Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center }
        };
        Grid.SetRow(corner, 0); Grid.SetColumn(corner, 0);
        _timetableGrid.Children.Add(corner);

        for (int d = 0; d < days; d++)
        {
            var hdr = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
                Padding = new Thickness(8, 8),
                Margin = new Thickness(1),
                CornerRadius = d == days - 1 ? new CornerRadius(0, 4, 0, 0) : new CornerRadius(0),
                Child = new TextBlock { Text = DayNames[d % 7], Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center }
            };
            Grid.SetRow(hdr, 0); Grid.SetColumn(hdr, d + 1);
            _timetableGrid.Children.Add(hdr);
        }

        var teacherMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);

        for (int h = 0; h < hours; h++)
        {
            var hourHdr = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#F1F5F9")),
                BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1),
                Child = new TextBlock
                {
                    Text = $"{h + 1}. Ders",
                    FontWeight = FontWeight.Bold,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse("#334155"))
                }
            };
            Grid.SetRow(hourHdr, h + 1); Grid.SetColumn(hourHdr, 0);
            _timetableGrid.Children.Add(hourHdr);

            for (int d = 0; d < days; d++)
            {
                int dayCopy = d;
                int hourCopy = h;

                TimetablePlacement? p = null;
                if (selectedClass is not null)
                    p = _solution.Placements.FirstOrDefault(x => x.ClassName == selectedClass && x.Day == d && x.Hour == h);
                else if (selectedTeacher is not null)
                    p = _solution.Placements.FirstOrDefault(x => x.TeacherId == selectedTeacher.Id && x.Day == d && x.Hour == h);
                else if (selectedRoom is not null)
                    p = _solution.Placements.FirstOrDefault(x => string.Equals(x.RoomName, selectedRoom, StringComparison.OrdinalIgnoreCase) && x.Day == d && x.Hour == h);

                bool isSelectedForSwap = mode == 0 && _pendingSwapSlot == (dayCopy, hourCopy);
                bool isTeacherClosed = selectedTeacher is not null && selectedTeacher.ClosedSlots.Contains((dayCopy, hourCopy));

                string bgHex = isSelectedForSwap ? "#DBEAFE"
                    : p is not null ? "#F8FAFC"
                    : isTeacherClosed ? "#FEF2F2"
                    : "#FFFFFF";
                string borderHex = isSelectedForSwap ? "#2563EB"
                    : p is not null ? "#CBD5E1"
                    : isTeacherClosed ? "#FECACA"
                    : "#E2E8F0";

                var cellContent = new StackPanel
                {
                    Spacing = 2,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };

                if (p is not null)
                {
                    var tName = teacherMap.TryGetValue(p.TeacherId, out var tn) ? tn : p.TeacherId;
                    string primary = mode == 0 ? p.SubjectName : $"{p.ClassName} • {p.SubjectName}";
                    string secondary = mode == 1
                        ? (string.IsNullOrWhiteSpace(p.RoomName) ? string.Empty : p.RoomName)
                        : (string.IsNullOrWhiteSpace(p.RoomName) ? tName : $"{tName} [{p.RoomName}]");

                    cellContent.Children.Add(new TextBlock
                    {
                        Text = primary,
                        FontWeight = FontWeight.Bold,
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    if (!string.IsNullOrWhiteSpace(secondary))
                    {
                        cellContent.Children.Add(new TextBlock
                        {
                            Text = secondary,
                            FontSize = 10.5,
                            Foreground = new SolidColorBrush(Color.Parse("#475569")),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    }
                }
                else
                {
                    cellContent.Children.Add(new TextBlock
                    {
                        Text = isTeacherClosed ? "KAPALI" : "— Boş —",
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = new SolidColorBrush(Color.Parse(isTeacherClosed ? "#B91C1C" : "#94A3B8")),
                        FontWeight = isTeacherClosed ? FontWeight.Bold : FontWeight.Normal
                    });
                }

                var cellBtn = new Button
                {
                    Content = cellContent,
                    Margin = new Thickness(1),
                    Padding = new Thickness(6, 4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.Parse(bgHex)),
                    BorderBrush = new SolidColorBrush(Color.Parse(borderHex)),
                    BorderThickness = new Thickness(isSelectedForSwap ? 2 : 1),
                    CornerRadius = new CornerRadius(4)
                };

                if (selectedClass is not null)
                {
                    cellBtn.Click += (_, _) => HandleClassCellClick(selectedClass, dayCopy, hourCopy);
                }

                Grid.SetRow(cellBtn, h + 1);
                Grid.SetColumn(cellBtn, d + 1);
                _timetableGrid.Children.Add(cellBtn);
            }
        }
    }

    private void HandleClassCellClick(string className, int day, int hour)
    {
        if (_pendingSwapSlot is null)
        {
            _pendingSwapSlot = (day, hour);
            RebuildVisualGrid();
            return;
        }

        var (d1, h1) = _pendingSwapSlot.Value;
        _pendingSwapSlot = null;

        if (d1 == day && h1 == hour)
        {
            RebuildVisualGrid();
            return;
        }

        bool ok = TimetableSolver.TrySwapOrMoveSlot(_dataset, _solution, className, d1, h1, day, hour, out var msg);
        SetStatusBanner(msg, ok);
        RebuildVisualGrid();
    }

    private void SetStatusBanner(string text, bool positive)
    {
        _statusText.Text = text;
        _statusBorder.Background = new SolidColorBrush(Color.Parse(positive ? "#ECFDF5" : "#FEF3C7"));
        _statusBorder.BorderBrush = new SolidColorBrush(Color.Parse(positive ? "#A7F3D0" : "#FCD34D"));
        _statusText.Foreground = new SolidColorBrush(Color.Parse(positive ? "#065F46" : "#92400E"));
    }

    private void AddClassesFromInput()
    {
        var raw = (_newClassBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;

        int added = 0;
        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!_dataset.Classes.Contains(part, StringComparer.OrdinalIgnoreCase))
            {
                _dataset.Classes.Add(part);
                added++;
            }
        }

        if (added > 0)
        {
            _newClassBox.Text = string.Empty;
            RefreshClassesAndRoomsLists();
            RefreshCourseDropdowns();
            RefreshEntitySelector();
            RebuildVisualGrid();
        }
    }

    private void DeleteSelectedClass()
    {
        int idx = _classesList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Classes.Count) return;

        var cls = _dataset.Classes[idx];
        _dataset.Classes.RemoveAt(idx);
        _dataset.Courses.RemoveAll(c => c.ClassName == cls);
        _solution.Placements.RemoveAll(p => p.ClassName == cls);
        _pendingSwapSlot = null;

        RefreshClassesAndRoomsLists();
        RefreshCourseDropdowns();
        RefreshCoursesList();
        RefreshEntitySelector();
        RebuildVisualGrid();
    }

    private void AddRoomFromInput()
    {
        var raw = (_newRoomBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!_dataset.Rooms.Contains(part, StringComparer.OrdinalIgnoreCase))
                _dataset.Rooms.Add(part);
        }

        _newRoomBox.Text = string.Empty;
        RefreshClassesAndRoomsLists();
        RefreshCourseDropdowns();
        RefreshEntitySelector();
    }

    private void DeleteSelectedRoom()
    {
        int idx = _roomsList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Rooms.Count) return;

        var room = _dataset.Rooms[idx];
        _roomsList.SelectedIndex = -1;
        _dataset.Rooms.RemoveAt(idx);
        for (int i = 0; i < _dataset.Courses.Count; i++)
        {
            if (string.Equals(_dataset.Courses[i].RoomName, room, StringComparison.OrdinalIgnoreCase))
                _dataset.Courses[i].RoomName = string.Empty;
        }

        RefreshClassesAndRoomsLists();
        RefreshCourseDropdowns();
        RefreshCoursesList();
        RefreshEntitySelector();
    }

    private void AddTeacherFromInput()
    {
        var name = (_newTeacherNameBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        _dataset.Teachers.Add(new TimetableTeacher
        {
            Id = "t_" + Guid.NewGuid().ToString("N")[..6],
            Name = name,
            Branch = (_newTeacherBranchBox.Text ?? string.Empty).Trim(),
            MaxDailyHours = Math.Clamp((int)(_newTeacherMaxSpin.Value ?? 6), 1, 12)
        });

        _newTeacherNameBox.Text = string.Empty;
        _newTeacherBranchBox.Text = string.Empty;
        RefreshTeachersList();
        _teachersList.SelectedIndex = _dataset.Teachers.Count - 1;
        RefreshCourseDropdowns();
        RefreshEntitySelector();
    }

    private void UpdateSelectedTeacherDetails()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count) return;

        var t = _dataset.Teachers[idx];
        t.Branch = (_editTeacherBranchBox.Text ?? string.Empty).Trim();
        t.MaxDailyHours = Math.Clamp((int)(_editTeacherMaxSpin.Value ?? 6), 1, 12);
        RefreshTeachersList();
        RefreshCourseDropdowns();
    }

    private void DeleteSelectedTeacher()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count) return;

        var t = _dataset.Teachers[idx];
        _dataset.Teachers.RemoveAt(idx);
        _dataset.Courses.RemoveAll(c => c.TeacherId == t.Id);
        _solution.Placements.RemoveAll(p => p.TeacherId == t.Id);

        RefreshTeachersList();
        LoadSelectedTeacherDetails();
        RefreshCourseDropdowns();
        RefreshCoursesList();
        RefreshEntitySelector();
        RebuildVisualGrid();
    }

    private async Task ImportTeachersFileAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Öğretmen Listesi İçe Aktar",
            ("Excel ve CSV Dosyaları", new[] { "*.xlsx", "*.csv", "*.tsv", "*.txt" }));
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            var rows = TabularImportHelper.ReadRowsFromFile(path);
            var imported = TimetableDataset.ParseTeachersFromRows(rows);
            MergeImportedTeachers(imported);
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task PasteTeachersBulkAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var box = new TextBox
        {
            AcceptsReturn = true,
            Height = 200,
            TextWrapping = TextWrapping.Wrap,
            Watermark = "Excel'den kopyalayıp yapıştırın (Her satır: Ad Soyad ; Branş ; Günlük Maks)\nÖrnek:\nAhmet Yılmaz\tMatematik\t6\nAyşe Demir\tTürkçe\t5"
        };

        var dlg = new Window
        {
            Title = "Toplu Öğretmen Listesi Yapıştır",
            Width = 520,
            Height = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        bool confirmed = false;
        var okBtn = UiHelpers.MakeButton("Listeye Ekle", "primary", () => { confirmed = true; dlg.Close(); });
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Satır formatı: Ad Soyad [Tab / ;] Branş [Tab / ;] Günlük Maks", Classes = { "muted" }, FontSize = 12 },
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
        if (!confirmed || string.IsNullOrWhiteSpace(box.Text)) return;

        var rows = TabularImportHelper.ParseDelimitedText(box.Text);
        var imported = TimetableDataset.ParseTeachersFromRows(rows);
        MergeImportedTeachers(imported);
    }

    private void MergeImportedTeachers(List<TimetableTeacher> imported)
    {
        int added = 0;
        foreach (var t in imported)
        {
            if (!_dataset.Teachers.Any(x => string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase)))
            {
                _dataset.Teachers.Add(t);
                added++;
            }
        }

        if (added > 0)
        {
            RefreshTeachersList();
            RefreshCourseDropdowns();
            RefreshEntitySelector();
        }
        SetStatusBanner($"{added} yeni öğretmen içe aktarıldı.", added > 0);
    }

    private void AddCourseFromInput()
    {
        var subj = (_courseSubjectBox.Text ?? string.Empty).Trim();
        int tIdx = _courseTeacherCombo.SelectedIndex;
        if (string.IsNullOrWhiteSpace(subj) || tIdx < 0 || tIdx >= _dataset.Teachers.Count)
            return;

        var selectedCls = _courseClassCombo.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(selectedCls)) return;

        var teacher = _dataset.Teachers[tIdx];
        var selectedRoom = _courseRoomCombo.SelectedIndex > 0 && _courseRoomCombo.SelectedItem is string rm ? rm : string.Empty;
        int hours = Math.Clamp((int)(_courseHoursSpin.Value ?? 2), 1, 24);
        int block = Math.Clamp((int)(_courseBlockSpin.Value ?? 2), 1, 4);

        var targetClasses = selectedCls == "Tüm Sınıflar" ? _dataset.Classes : new List<string> { selectedCls };
        foreach (var cls in targetClasses)
        {
            _dataset.Courses.Add(new TimetableCourse
            {
                ClassName = cls,
                SubjectName = subj,
                TeacherId = teacher.Id,
                RoomName = selectedRoom,
                WeeklyHours = hours,
                BlockSize = block
            });
        }

        _courseSubjectBox.Text = string.Empty;
        RefreshCoursesList();
    }

    private void DeleteSelectedCourse()
    {
        int idx = _coursesList.SelectedIndex;
        var filtered = GetFilteredCourses();
        if (idx < 0 || idx >= filtered.Count) return;

        _dataset.Courses.Remove(filtered[idx]);
        RefreshCoursesList();
    }

    private void ResetToSample()
    {
        _dataset = TimetableDataset.CreateSample();
        _pendingSwapSlot = null;
        SyncAllInputsFromDataset();
        RunSolve();
    }

    private void RunSolve()
    {
        _pendingSwapSlot = null;
        _solution = TimetableSolver.Solve(_dataset);
        SetStatusBanner(_solution.Message, _solution.Success);
        RebuildVisualGrid();
    }

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Ders Programı Projesi Aç",
            ("Ders Programı Projesi", new[] { "*.ttproj", "*.json" }));
        if (string.IsNullOrEmpty(path)) return;

        if (!TimetableDataset.LoadFromFile(path, out var loaded, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Proje Açılamadı", err);
            return;
        }

        _dataset = loaded;
        _pendingSwapSlot = null;
        SyncAllInputsFromDataset();
        RunSolve();
    }

    private async Task SaveProjectAsync()
    {
        var suggested = string.IsNullOrWhiteSpace(_dataset.Title) ? "ders_programi.ttproj" : _dataset.Title.Replace(' ', '_') + ".ttproj";
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programı Projesini Kaydet", suggested, "ttproj", "Ders Programı Projesi", "*.ttproj", "*.json");
        if (string.IsNullOrEmpty(path)) return;

        if (TimetableDataset.SaveToFile(_dataset, path, out var err))
            SetStatusBanner($"Proje kaydedildi: {Path.GetFileName(path)}", true);
        else if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Kaydetme Hatası", err);
    }

    private async Task ExportPdfAsync(string scopeMode)
    {
        if (_solution.Placements.Count == 0) RunSolve();
        var path = await UiHelpers.PickSaveFileAsync(this, "Resmî Ders Programı A4 PDF Kaydet", "ders_programi.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        OfficialDocumentPdfRenderer.ExportTimetablePdf(profile, _dataset, _solution, scopeMode, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Okul başlıklı ve müdür onay bloklu A4 ders programı PDF olarak kaydedildi.");
    }

    private async Task ExportDocxAsync()
    {
        if (_solution.Placements.Count == 0) RunSolve();
        var path = await UiHelpers.PickSaveFileAsync(this, "Ders Programını Word (.docx) Kaydet", "ders_programi.docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        var teacherMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Name);
        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int hours = Math.Clamp(_dataset.HoursPerDay, 1, 12);

        var headers = new List<string> { "Ders" };
        for (int d = 0; d < days; d++) headers.Add(DayNames[d % 7]);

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
                    if (p is null)
                    {
                        row.Add("-");
                    }
                    else
                    {
                        var tn = teacherMap.TryGetValue(p.TeacherId, out var name) ? name : p.TeacherId;
                        var rm = string.IsNullOrWhiteSpace(p.RoomName) ? string.Empty : $" [{p.RoomName}]";
                        row.Add($"{p.SubjectName}\n({tn}){rm}");
                    }
                }
                rows.Add(row);
            }
            sections.Add(new DocxTableSection($"Sınıf Ders Programı: {cls}", _dataset.Title, headers, rows));
        }

        if (DocxExporter.ExportTabularDocumentDocx(profile, _dataset.Title, "Sınıf Haftalık Ders Programları", sections, landscape: true, path, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Word (.docx) Hazır", "Düzenlenebilir Word belgesi kaydedildi.");
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Dışa Aktarma Hatası", err);
        }
    }
}
