using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class ExamSeatingView : UserControl
{
    private ExamSeatingDataset _dataset;
    private ExamSeatingResult _result = new();
    private bool _syncing;
    private (int Row, int Col)? _pendingSeatSwap;

    // Top bar
    private readonly TextBox _examTitleBox = new() { MinWidth = 200, Watermark = "Sınav adı..." };
    private readonly TextBox _examDateBox = new() { Width = 104, Watermark = "GG.AA.YYYY" };
    private readonly TextBox _sessionTimeBox = new() { Width = 72, Watermark = "10:00" };
    private readonly TextBox _subjectNameBox = new() { Width = 135, Watermark = "Ders (opsiyonel)" };

    // Left Tab 1: Halls
    private readonly TextBox _hallNameBox = new() { Watermark = "Örn: 101 Nolu Salon" };
    private readonly NumericUpDown _hallRowsSpin = new() { Minimum = 1, Maximum = 15, Value = 5, Width = 76 };
    private readonly NumericUpDown _hallColsSpin = new() { Minimum = 1, Maximum = 12, Value = 4, Width = 76 };
    private readonly ListBox _hallsList = new() { Height = 260 };
    private readonly Border _capacityBanner = new()
    {
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(10, 7),
        Background = new SolidColorBrush(Color.Parse("#EFF6FF")),
        BorderBrush = new SolidColorBrush(Color.Parse("#BFDBFE")),
        BorderThickness = new Thickness(1)
    };
    private readonly TextBlock _capacityLabel = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };

    // Left Tab 2: Students
    private readonly TextBox _stuClassBox = new() { Width = 74, Watermark = "9-A" };
    private readonly TextBox _stuNoBox = new() { Width = 80, Watermark = "No" };
    private readonly TextBox _stuNameBox = new() { Watermark = "Öğrenci Adı Soyadı" };
    private readonly TextBlock _studentBreakdownText = new() { FontSize = 11, Classes = { "muted" }, TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _studentsList = new() { Height = 285 };

    // Right: Status + Hall selector + Visual Seating + Door List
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
    private readonly ComboBox _hallViewCombo = new() { MinWidth = 220 };
    private readonly TextBlock _swapHintLabel = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } };
    private readonly Button _btnCancelSeatSwap;
    private readonly Grid _seatingGrid = new();
    private readonly StackPanel _doorListPanel = new() { Spacing = 4 };

    public ExamSeatingView()
    {
        _dataset = ExamSeatingDataset.CreateSample();

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // 1. TOP TOOLBAR
        var topDock = new DockPanel();
        var leftTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        leftTop.Children.Add(new TextBlock
        {
            Text = "Kelebek Sınav",
            FontSize = 16,
            FontWeight = FontWeight.ExtraBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        _examTitleBox.TextChanged += (_, _) => { if (!_syncing) _dataset.ExamTitle = _examTitleBox.Text ?? string.Empty; };
        _examDateBox.TextChanged += (_, _) => { if (!_syncing) _dataset.ExamDate = _examDateBox.Text ?? string.Empty; };
        _sessionTimeBox.TextChanged += (_, _) => { if (!_syncing) _dataset.SessionTime = _sessionTimeBox.Text ?? string.Empty; };
        _subjectNameBox.TextChanged += (_, _) => { if (!_syncing) _dataset.SubjectName = _subjectNameBox.Text ?? string.Empty; };
        leftTop.Children.AddRange(new Control[] { _examTitleBox, _examDateBox, _sessionTimeBox, _subjectNameBox });

        var rightTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        rightTop.Children.Add(UiHelpers.MakeButton("Aç (.sinavproj)", null, () => _ = OpenProjectAsync()));
        rightTop.Children.Add(UiHelpers.MakeButton("Kaydet", null, () => _ = SaveProjectAsync()));
        rightTop.Children.Add(UiHelpers.MakeButton("Örnek", null, ResetToSample));
        rightTop.Children.Add(UiHelpers.MakeButton("Kelebek Dağıt", "primary", RunDistribute));
        rightTop.Children.Add(UiHelpers.MakeButton("A4 PDF (Oturma + Kapı)", "success", () => _ = ExportPdfAsync()));
        rightTop.Children.Add(UiHelpers.MakeButton("Word (.docx)", null, () => _ = ExportDocxAsync()));

        DockPanel.SetDock(rightTop, Dock.Right);
        topDock.Children.Add(rightTop);
        topDock.Children.Add(leftTop);

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        // 2. MAIN WORKSPACE
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("420,*") };

        // 2A. LEFT CRUD TABS
        var leftTabs = new TabControl();

        // --- TAB 1: HALLS ---
        var hallsTab = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        hallsTab.Children.Add(UiHelpers.SectionTitle("SINAV SALONLARI"));

        var hallForm1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        _hallNameBox.Margin = new Thickness(0, 0, 6, 0);
        var nameCol = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 6, 0), Children = { new TextBlock { Text = "Salon Adı:", FontSize = 11, Classes = { "muted" } }, _hallNameBox } };
        var rowsCol = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 6, 0), Children = { new TextBlock { Text = "Sıra:", FontSize = 11, Classes = { "muted" } }, _hallRowsSpin } };
        var colsCol = new StackPanel { Spacing = 2, Children = { new TextBlock { Text = "Sütun:", FontSize = 11, Classes = { "muted" } }, _hallColsSpin } };
        Grid.SetColumn(nameCol, 0);
        Grid.SetColumn(rowsCol, 1);
        Grid.SetColumn(colsCol, 2);
        hallForm1.Children.AddRange(new Control[] { nameCol, rowsCol, colsCol });
        hallsTab.Children.Add(hallForm1);

        var hallBtnRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        hallBtnRow.Children.Add(UiHelpers.MakeButton("+ Salon Ekle", "primary", AddHallFromInput));
        hallBtnRow.Children.Add(UiHelpers.MakeButton("Seçiliyi Güncelle", null, UpdateSelectedHall));
        hallBtnRow.Children.Add(UiHelpers.MakeButton("Sil", "danger", DeleteSelectedHall));
        hallsTab.Children.Add(hallBtnRow);

        _hallsList.SelectionChanged += (_, _) =>
        {
            int idx = _hallsList.SelectedIndex;
            if (idx >= 0 && idx < _dataset.Halls.Count)
            {
                var h = _dataset.Halls[idx];
                _hallNameBox.Text = h.Name;
                _hallRowsSpin.Value = Math.Clamp(h.Rows, 1, 15);
                _hallColsSpin.Value = Math.Clamp(h.Cols, 1, 12);
            }
        };
        hallsTab.Children.Add(_hallsList);

        _capacityBanner.Child = _capacityLabel;
        hallsTab.Children.Add(_capacityBanner);
        leftTabs.Items.Add(new TabItem { Header = "Salonlar", Content = new ScrollViewer { Content = hallsTab } });

        // --- TAB 2: STUDENTS & E-OKUL / EXCEL IMPORT ---
        var studentsTab = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        studentsTab.Children.Add(UiHelpers.SectionTitle("ÖĞRENCİ LİSTESİ & E-OKUL AKTARIMI"));

        var importBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        importBtns.Children.Add(UiHelpers.MakeButton("Excel / CSV Aç", "primary", () => _ = ImportStudentsFileAsync()));
        importBtns.Children.Add(UiHelpers.MakeButton("e-Okul / Toplu Yapıştır", null, () => _ = ShowBulkPasteWizardAsync()));
        importBtns.Children.Add(UiHelpers.MakeButton("Temizle", "danger", () => _ = ClearStudentsWithConfirmAsync()));
        studentsTab.Children.Add(importBtns);

        var singleAddGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        _stuClassBox.Margin = new Thickness(0, 0, 4, 0);
        _stuNoBox.Margin = new Thickness(0, 0, 4, 0);
        _stuNameBox.Margin = new Thickness(0, 0, 6, 0);
        var btnAddStu = UiHelpers.MakeButton("+ Ekle", null, AddSingleStudent);
        Grid.SetColumn(_stuClassBox, 0);
        Grid.SetColumn(_stuNoBox, 1);
        Grid.SetColumn(_stuNameBox, 2);
        Grid.SetColumn(btnAddStu, 3);
        singleAddGrid.Children.AddRange(new Control[] { _stuClassBox, _stuNoBox, _stuNameBox, btnAddStu });
        studentsTab.Children.Add(singleAddGrid);

        studentsTab.Children.Add(_studentBreakdownText);
        studentsTab.Children.Add(_studentsList);
        studentsTab.Children.Add(UiHelpers.MakeButton("Seçili Öğrenciyi Sil", "danger", DeleteSelectedStudent));

        leftTabs.Items.Add(new TabItem { Header = "Öğrenciler", Content = new ScrollViewer { Content = studentsTab } });

        var leftCard = UiHelpers.CreateCard(leftTabs, 10);
        leftCard.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(leftCard, 0);
        mainGrid.Children.Add(leftCard);

        // 2B. RIGHT: STATUS + VISUAL SEATING & DOOR LIST
        var rightDock = new DockPanel();

        _statusBorder.Child = _statusText;
        DockPanel.SetDock(_statusBorder, Dock.Top);
        rightDock.Children.Add(_statusBorder);

        var hallBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var hallLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        hallLeft.Children.Add(new TextBlock { Text = "Salon:", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        _hallViewCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            _pendingSeatSwap = null;
            RebuildVisualHallAndDoorList();
        };
        hallLeft.Children.Add(_hallViewCombo);

        _btnCancelSeatSwap = UiHelpers.MakeButton("Seçimi İptal", null, () =>
        {
            _pendingSeatSwap = null;
            RebuildVisualHallAndDoorList();
        });
        _btnCancelSeatSwap.IsVisible = false;
        _btnCancelSeatSwap.Padding = new Thickness(8, 4);

        var hallRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        hallRight.Children.Add(_swapHintLabel);
        hallRight.Children.Add(_btnCancelSeatSwap);
        DockPanel.SetDock(hallRight, Dock.Right);

        hallBar.Children.Add(hallRight);
        hallBar.Children.Add(hallLeft);
        DockPanel.SetDock(hallBar, Dock.Top);
        rightDock.Children.Add(hallBar);

        var rightTabs = new TabControl();

        // Visual Seating Tab
        var seatingOuter = new DockPanel();
        var boardBanner = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#0F172A")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 7),
            Margin = new Thickness(0, 4, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Center,
            MinWidth = 340,
            Child = new TextBlock
            {
                Text = "TAHTA / ÖĞRETMEN / GÖZETMEN MASASI",
                Foreground = Brushes.White,
                FontWeight = FontWeight.Bold,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
        DockPanel.SetDock(boardBanner, Dock.Top);
        seatingOuter.Children.Add(boardBanner);
        seatingOuter.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _seatingGrid
        });

        rightTabs.Items.Add(new TabItem { Header = "Görsel Salon Oturma Planı", Content = seatingOuter });

        // Door List Tab
        var doorScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _doorListPanel,
            Margin = new Thickness(0, 6, 0, 0)
        };
        rightTabs.Items.Add(new TabItem { Header = "Salon Kapı & Yoklama Listesi", Content = doorScroll });

        rightDock.Children.Add(rightTabs);

        var rightCard = UiHelpers.CreateCard(rightDock, 14);
        Grid.SetColumn(rightCard, 1);
        mainGrid.Children.Add(rightCard);

        root.Children.Add(mainGrid);
        Content = root;

        SyncInputsFromDataset();
        RunDistribute();
    }

    private void SyncInputsFromDataset()
    {
        _syncing = true;
        _examTitleBox.Text = _dataset.ExamTitle;
        _examDateBox.Text = _dataset.ExamDate;
        _sessionTimeBox.Text = _dataset.SessionTime;
        _subjectNameBox.Text = _dataset.SubjectName;
        RefreshHallsUi();
        RefreshStudentsUi();
        _syncing = false;
    }

    private void RefreshHallsUi()
    {
        int prevLeft = _hallsList.SelectedIndex;
        int prevView = _hallViewCombo.SelectedIndex;

        _hallsList.ItemsSource = _dataset.Halls
            .Select(h => $"{h.Name}  •  {h.Rows} sıra × {h.Cols} sütun  ({h.Capacity} koltuk)")
            .ToList();
        if (_dataset.Halls.Count > 0)
            _hallsList.SelectedIndex = Math.Clamp(prevLeft < 0 ? 0 : prevLeft, 0, _dataset.Halls.Count - 1);

        _hallViewCombo.ItemsSource = _dataset.Halls
            .Select(h => $"{h.Name} ({h.Capacity} koltuk)")
            .ToList();
        if (_dataset.Halls.Count > 0)
            _hallViewCombo.SelectedIndex = Math.Clamp(prevView < 0 ? 0 : prevView, 0, _dataset.Halls.Count - 1);

        UpdateCapacityBanner();
    }

    private void RefreshStudentsUi()
    {
        _studentsList.ItemsSource = _dataset.Students
            .Select(s => $"{s.ClassName,-6}  |  No: {s.Number,-6}  |  {s.Name}")
            .ToList();

        var groups = _dataset.Students
            .GroupBy(s => s.ClassName)
            .OrderBy(g => g.Key)
            .Select(g => $"{g.Key} ({g.Count()})")
            .ToList();
        _studentBreakdownText.Text = _dataset.Students.Count == 0
            ? "Henüz öğrenci eklenmedi."
            : $"Toplam {_dataset.Students.Count} öğrenci: " + string.Join(", ", groups);

        UpdateCapacityBanner();
    }

    private void UpdateCapacityBanner()
    {
        int cap = _dataset.Halls.Sum(h => h.Capacity);
        int stu = _dataset.Students.Count;
        bool ok = cap >= stu;

        _capacityLabel.Text = ok
            ? $"Toplam Salon Kapasitesi: {cap} koltuk  •  Öğrenci Sayısı: {stu}  (Yeterli — +{cap - stu} boş koltuk)"
            : $"Kapasite Yetersiz! Toplam Kapasite: {cap}  •  Öğrenci Sayısı: {stu}  ({stu - cap} açık var!)";

        _capacityBanner.Background = new SolidColorBrush(Color.Parse(ok ? "#ECFDF5" : "#FEF2F2"));
        _capacityBanner.BorderBrush = new SolidColorBrush(Color.Parse(ok ? "#A7F3D0" : "#FECACA"));
        _capacityLabel.Foreground = new SolidColorBrush(Color.Parse(ok ? "#065F46" : "#B91C1C"));
    }

    private void RebuildVisualHallAndDoorList()
    {
        _seatingGrid.Children.Clear();
        _seatingGrid.RowDefinitions.Clear();
        _seatingGrid.ColumnDefinitions.Clear();
        _doorListPanel.Children.Clear();

        int hIdx = _hallViewCombo.SelectedIndex;
        if (hIdx < 0 || hIdx >= _dataset.Halls.Count)
        {
            _swapHintLabel.Text = "Önce sol taraftan sınav salonu tanımlayın.";
            _btnCancelSeatSwap.IsVisible = false;
            return;
        }

        var hall = _dataset.Halls[hIdx];

        if (_pendingSeatSwap is { } sel)
        {
            _swapHintLabel.Text = $"Seçili koltuk: Sıra {sel.Row + 1} - Koltuk {sel.Col + 1} — Yer değiştirmek için ikinci koltuğa tıklayın";
            _btnCancelSeatSwap.IsVisible = true;
        }
        else
        {
            _swapHintLabel.Text = "İpucu: İki koltuğu yer değiştirmek için sırayla tıklayın.";
            _btnCancelSeatSwap.IsVisible = false;
        }

        int rows = Math.Max(1, hall.Rows);
        int cols = Math.Max(1, hall.Cols);

        for (int c = 0; c < cols; c++)
            _seatingGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        for (int r = 0; r < rows; r++)
            _seatingGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        var seats = _result.Assignments.Where(a => a.HallName == hall.Name).ToList();
        var seatMap = seats.ToDictionary(a => (a.Row, a.Col), a => a);

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                int rowCopy = r;
                int colCopy = c;
                int order = r * cols + c + 1;
                seatMap.TryGetValue((r, c), out var assign);

                bool isSelected = _pendingSeatSwap == (rowCopy, colCopy);
                bool hasAdjConflict = false;
                if (assign is not null)
                {
                    if (seatMap.TryGetValue((r, c - 1), out var left) && left.Student.ClassName == assign.Student.ClassName) hasAdjConflict = true;
                    if (seatMap.TryGetValue((r, c + 1), out var right) && right.Student.ClassName == assign.Student.ClassName) hasAdjConflict = true;
                }

                string bgHex = isSelected ? "#DBEAFE" : hasAdjConflict ? "#FEF2F2" : "#F8FAFC";
                string bdHex = isSelected ? "#2563EB" : hasAdjConflict ? "#EF4444" : "#CBD5E1";

                var cardInner = new DockPanel { LastChildFill = true };
                var stripColor = assign is not null ? GradeColorHex(assign.Student.GradeLevel) : "#CBD5E1";
                var strip = new Border
                {
                    Width = 5,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Color.Parse(stripColor)),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                DockPanel.SetDock(strip, Dock.Left);
                cardInner.Children.Add(strip);

                var infoStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
                if (assign is null)
                {
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = $"#{order} (Boş)",
                        FontSize = 11.5,
                        Classes = { "muted" }
                    });
                }
                else
                {
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = $"#{order} • {assign.Student.ClassName}{(hasAdjConflict ? " ⚠" : "")}",
                        FontSize = 11,
                        FontWeight = FontWeight.Bold,
                        Foreground = new SolidColorBrush(Color.Parse(hasAdjConflict ? "#B91C1C" : "#1D4ED8"))
                    });
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = assign.Student.Name,
                        FontSize = 12.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = $"No: {assign.Student.Number}",
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.Parse("#475569"))
                    });
                }
                cardInner.Children.Add(infoStack);

                var seatBtn = new Button
                {
                    Content = cardInner,
                    Margin = new Thickness(4),
                    Padding = new Thickness(8, 8),
                    Height = 76,
                    MinWidth = 155,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.Parse(bgHex)),
                    BorderBrush = new SolidColorBrush(Color.Parse(bdHex)),
                    BorderThickness = new Thickness(isSelected ? 2 : 1),
                    CornerRadius = new CornerRadius(6)
                };
                seatBtn.Click += (_, _) => HandleSeatClick(hall.Name, rowCopy, colCopy);

                Grid.SetRow(seatBtn, r);
                Grid.SetColumn(seatBtn, c);
                _seatingGrid.Children.Add(seatBtn);
            }
        }

        // Door list tab
        var doorItems = _result.GetDoorList(hall);
        _doorListPanel.Children.Add(new TextBlock
        {
            Text = $"{hall.Name} — Kapı ve Yoklama Listesi ({doorItems.Count} öğrenci)",
            FontWeight = FontWeight.Bold,
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 6)
        });

        var hdrBorder = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
            CornerRadius = new CornerRadius(4, 4, 0, 0),
            Padding = new Thickness(10, 7),
            Child = MakeDoorRowGrid("Koltuk", "Konum", "Sınıf", "No", "Ad Soyad", "İmza", isHeader: true)
        };
        _doorListPanel.Children.Add(hdrBorder);

        if (doorItems.Count == 0)
        {
            _doorListPanel.Children.Add(new Border
            {
                Padding = new Thickness(12),
                BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
                BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = "Bu salonda atanmış öğrenci yok.", Classes = { "muted" } }
            });
            return;
        }

        for (int i = 0; i < doorItems.Count; i++)
        {
            var (order, label, st) = doorItems[i];
            var rowBg = i % 2 == 1 ? "#F8FAFC" : "#FFFFFF";
            _doorListPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse(rowBg)),
                BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
                BorderThickness = new Thickness(1, 0, 1, 1),
                Padding = new Thickness(10, 6),
                Child = MakeDoorRowGrid($"#{order}", label, st.ClassName, st.Number, st.Name, "________", isHeader: false)
            });
        }
    }

    private static Grid MakeDoorRowGrid(string c1, string c2, string c3, string c4, string c5, string c6, bool isHeader)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("56,145,75,80,*,90") };
        IBrush fg = isHeader ? Brushes.White : new SolidColorBrush(Color.Parse("#0F172A"));
        var fw = isHeader ? FontWeight.Bold : FontWeight.Normal;
        string[] texts = { c1, c2, c3, c4, c5, c6 };
        for (int i = 0; i < texts.Length; i++)
        {
            var tb = new TextBlock
            {
                Text = texts[i],
                Foreground = fg,
                FontWeight = i == 4 && !isHeader ? FontWeight.SemiBold : fw,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(tb, i);
            g.Children.Add(tb);
        }
        return g;
    }

    private void HandleSeatClick(string hallName, int row, int col)
    {
        if (_pendingSeatSwap is null)
        {
            _pendingSeatSwap = (row, col);
            RebuildVisualHallAndDoorList();
            return;
        }

        var (r1, c1) = _pendingSeatSwap.Value;
        _pendingSeatSwap = null;

        if (r1 == row && c1 == col)
        {
            RebuildVisualHallAndDoorList();
            return;
        }

        bool ok = ExamSeatingSolver.TrySwapSeats(_result, hallName, r1, c1, row, col, out var msg);
        SetStatusBanner(msg, ok && _result.AdjacentConflicts == 0);
        RebuildVisualHallAndDoorList();
    }

    private void SetStatusBanner(string text, bool positive)
    {
        _statusText.Text = text;
        _statusBorder.Background = new SolidColorBrush(Color.Parse(positive ? "#ECFDF5" : "#FEF3C7"));
        _statusBorder.BorderBrush = new SolidColorBrush(Color.Parse(positive ? "#A7F3D0" : "#FCD34D"));
        _statusText.Foreground = new SolidColorBrush(Color.Parse(positive ? "#065F46" : "#92400E"));
    }

    private static string GradeColorHex(int grade) => grade switch
    {
        9 => "#2563EB",
        10 => "#059669",
        11 => "#D97706",
        12 => "#7C3AED",
        _ => "#475569"
    };

    private void AddHallFromInput()
    {
        var name = string.IsNullOrWhiteSpace(_hallNameBox.Text)
            ? $"Salon {_dataset.Halls.Count + 1}"
            : _hallNameBox.Text.Trim();
        int rows = Math.Clamp((int)(_hallRowsSpin.Value ?? 5), 1, 15);
        int cols = Math.Clamp((int)(_hallColsSpin.Value ?? 4), 1, 12);

        if (_dataset.Halls.Any(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase)))
            name = $"{name} ({_dataset.Halls.Count + 1})";

        _dataset.Halls.Add(new ExamHall { Name = name, Rows = rows, Cols = cols });
        _hallNameBox.Text = string.Empty;
        RefreshHallsUi();
        _hallsList.SelectedIndex = _dataset.Halls.Count - 1;
        _hallViewCombo.SelectedIndex = _dataset.Halls.Count - 1;
    }

    private void UpdateSelectedHall()
    {
        int idx = _hallsList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Halls.Count) return;

        var hall = _dataset.Halls[idx];
        var oldName = hall.Name;
        var newName = string.IsNullOrWhiteSpace(_hallNameBox.Text) ? oldName : _hallNameBox.Text.Trim();
        hall.Name = newName;
        hall.Rows = Math.Clamp((int)(_hallRowsSpin.Value ?? hall.Rows), 1, 15);
        hall.Cols = Math.Clamp((int)(_hallColsSpin.Value ?? hall.Cols), 1, 12);

        if (oldName != newName)
        {
            for (int i = 0; i < _result.Assignments.Count; i++)
            {
                if (_result.Assignments[i].HallName == oldName)
                    _result.Assignments[i] = _result.Assignments[i] with { HallName = newName };
            }
        }

        RefreshHallsUi();
        RebuildVisualHallAndDoorList();
    }

    private void DeleteSelectedHall()
    {
        int idx = _hallsList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Halls.Count) return;

        var hall = _dataset.Halls[idx];
        _dataset.Halls.RemoveAt(idx);
        _result.Assignments.RemoveAll(a => a.HallName == hall.Name);
        _pendingSeatSwap = null;

        RefreshHallsUi();
        RebuildVisualHallAndDoorList();
    }

    private void AddSingleStudent()
    {
        var name = (_stuNameBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        var cls = string.IsNullOrWhiteSpace(_stuClassBox.Text) ? "Genel" : _stuClassBox.Text.Trim().ToUpperInvariant();
        var num = string.IsNullOrWhiteSpace(_stuNoBox.Text) ? (_dataset.Students.Count + 101).ToString() : _stuNoBox.Text.Trim();

        _dataset.Students.Add(new ExamStudent
        {
            ClassName = cls,
            Number = num,
            Name = name,
            GradeLevel = ExamSeatingSolver.ExtractGradeLevel(cls)
        });

        _stuNameBox.Text = string.Empty;
        _stuNoBox.Text = string.Empty;
        RefreshStudentsUi();
    }

    private void DeleteSelectedStudent()
    {
        int idx = _studentsList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Students.Count) return;

        _dataset.Students.RemoveAt(idx);
        RefreshStudentsUi();
    }

    private async Task ClearStudentsWithConfirmAsync()
    {
        if (_dataset.Students.Count == 0) return;
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Öğrenci Listesini Temizle",
                $"{_dataset.Students.Count} öğrenci silinecek. Devam edilsin mi?",
                "Tümünü Sil", "İptal");
            if (choice != "Tümünü Sil") return;
        }
        _dataset.Students.Clear();
        _result.Assignments.Clear();
        RefreshStudentsUi();
        RebuildVisualHallAndDoorList();
    }

    private async Task ImportStudentsFileAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "e-Okul / Excel Öğrenci Listesi Aç",
            ("Excel ve CSV Dosyaları", new[] { "*.xlsx", "*.csv", "*.tsv", "*.txt" }));
        if (string.IsNullOrEmpty(path)) return;

        if (!ExamSeatingSolver.ImportStudentsFromFile(path, out var imported, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", err);
            return;
        }

        if (_dataset.Students.Count > 0 && TopLevel.GetTopLevel(this) is Window owner)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Öğrenci Listesi Aktarımı",
                $"{imported.Count} öğrenci okundu. Mevcut listeye eklensin mi yoksa liste değiştirilsin mi?",
                "Mevcut Listeyi Değiştir", "Mevcut Listeye Ekle");
            if (choice == "Mevcut Listeyi Değiştir")
                _dataset.Students.Clear();
            else if (choice != "Mevcut Listeye Ekle")
                return;
        }

        _dataset.Students.AddRange(imported);
        RefreshStudentsUi();
        RunDistribute();
    }

    private async Task ShowBulkPasteWizardAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var box = new TextBox
        {
            AcceptsReturn = true,
            Height = 220,
            TextWrapping = TextWrapping.Wrap,
            Watermark = "e-Okul veya Excel'den kopyaladığınız satırları buraya yapıştırın.\nÖrnek formatlar:\n9-A\t1042\tZeynep Kaya\n1043\tMehmet Demir\t10-B\n9-C;1044;Ali Yılmaz"
        };
        var chkReplace = new CheckBox { Content = "Mevcut öğrenci listesinin üzerine yaz", IsChecked = true };
        var countPreview = new TextBlock { Text = "Algılanan: 0 öğrenci", FontSize = 12, Classes = { "muted" } };

        box.TextChanged += (_, _) =>
        {
            var parsed = ExamSeatingSolver.ParseStudentsFromBulkText(box.Text ?? string.Empty);
            countPreview.Text = $"Algılanan: {parsed.Count} öğrenci";
        };

        var dlg = new Window
        {
            Title = "e-Okul / Excel Toplu Öğrenci Yapıştırma Sihirbazı",
            Width = 560,
            Height = 385,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        bool accepted = false;
        var okBtn = UiHelpers.MakeButton("Listeye Aktar ve Dağıt", "primary", () => { accepted = true; dlg.Close(); });
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        var bottomDock = new DockPanel();
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancelBtn, okBtn } };
        DockPanel.SetDock(btns, Dock.Right);
        bottomDock.Children.Add(btns);
        bottomDock.Children.Add(countPreview);

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Sütun sırası otomatik tanınır (Sınıf / No / Ad Soyad — Tab, ; veya , ile ayrılmış).", FontSize = 12, Classes = { "muted" } },
                box,
                chkReplace,
                bottomDock
            }
        };

        await dlg.ShowDialog(owner);
        if (!accepted) return;

        var students = ExamSeatingSolver.ParseStudentsFromBulkText(box.Text ?? string.Empty);
        if (students.Count == 0)
        {
            await UiHelpers.ShowInfoAsync(owner, "Öğrenci Bulunamadı", "Yapıştırılan metinde geçerli öğrenci satırı algılanmadı.");
            return;
        }

        if (chkReplace.IsChecked == true)
            _dataset.Students.Clear();

        _dataset.Students.AddRange(students);
        RefreshStudentsUi();
        RunDistribute();
    }

    private void ResetToSample()
    {
        _dataset = ExamSeatingDataset.CreateSample();
        _pendingSeatSwap = null;
        SyncInputsFromDataset();
        RunDistribute();
    }

    private void RunDistribute()
    {
        _pendingSeatSwap = null;
        _result = ExamSeatingSolver.Solve(_dataset.Halls, _dataset.Students);
        SetStatusBanner(_result.Message, _result.Success && _result.AdjacentConflicts == 0);
        RebuildVisualHallAndDoorList();
    }

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Sınav Oturma Planı Projesi Aç",
            ("Sınav Projesi", new[] { "*.sinavproj", "*.json" }));
        if (string.IsNullOrEmpty(path)) return;

        if (!ExamSeatingDataset.LoadFromFile(path, out var loaded, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Proje Açılamadı", err);
            return;
        }

        _dataset = loaded;
        _pendingSeatSwap = null;
        SyncInputsFromDataset();
        RunDistribute();
    }

    private async Task SaveProjectAsync()
    {
        var suggested = string.IsNullOrWhiteSpace(_dataset.ExamTitle) ? "sinav_plani.sinavproj" : _dataset.ExamTitle.Replace(' ', '_') + ".sinavproj";
        var path = await UiHelpers.PickSaveFileAsync(this, "Sınav Projesini Kaydet", suggested, "sinavproj", "Sınav Projesi", "*.sinavproj", "*.json");
        if (string.IsNullOrEmpty(path)) return;

        if (ExamSeatingDataset.SaveToFile(_dataset, path, out var err))
            SetStatusBanner($"Proje kaydedildi: {Path.GetFileName(path)}", true);
        else if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Kaydetme Hatası", err);
    }

    private async Task ExportPdfAsync()
    {
        if (_result.Assignments.Count == 0 && _dataset.Students.Count > 0) RunDistribute();
        var path = await UiHelpers.PickSaveFileAsync(this, "Resmî Kelebek Oturma Planı & Kapı Föyü PDF Kaydet", "kelebek_oturma_plani.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        OfficialDocumentPdfRenderer.ExportExamSeatingPdf(profile, _dataset, _result, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Tüm salonların görsel oturma planları ve imzalı kapı listeleri A4 PDF olarak kaydedildi.");
    }

    private async Task ExportDocxAsync()
    {
        if (_result.Assignments.Count == 0 && _dataset.Students.Count > 0) RunDistribute();
        var path = await UiHelpers.PickSaveFileAsync(this, "Sınav Planını Word (.docx) Kaydet", "kelebek_sinav_plani.docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        var sections = new List<DocxTableSection>();
        foreach (var hall in _dataset.Halls)
        {
            var seats = _result.Assignments.Where(a => a.HallName == hall.Name).ToList();
            var gridHeaders = Enumerable.Range(1, hall.Cols).Select(c => $"{c}. Sütun").Prepend("Sıra").ToList();
            var gridRows = new List<IReadOnlyList<string>>();
            for (int r = 0; r < hall.Rows; r++)
            {
                var row = new List<string> { $"Sıra {r + 1}" };
                for (int c = 0; c < hall.Cols; c++)
                {
                    var s = seats.FirstOrDefault(x => x.Row == r && x.Col == c);
                    row.Add(s is null ? "(Boş)" : $"{s.Student.ClassName} ({s.Student.Number})\n{s.Student.Name}");
                }
                gridRows.Add(row);
            }
            sections.Add(new DocxTableSection(
                $"{_dataset.ExamTitle} — {hall.Name} Oturma Planı",
                $"{_dataset.ExamDate} {_dataset.SessionTime} • Doluluk: {seats.Count}/{hall.Capacity}",
                gridHeaders,
                gridRows));

            var doorHeaders = new[] { "Koltuk", "Konum", "Sınıf", "No", "Ad Soyad", "İmza" };
            var doorRows = _result.GetDoorList(hall)
                .Select(d => (IReadOnlyList<string>)new[]
                {
                    $"#{d.SeatOrder}",
                    d.SeatLabel,
                    d.Student.ClassName,
                    d.Student.Number,
                    d.Student.Name,
                    string.Empty
                }).ToList();

            sections.Add(new DocxTableSection(
                $"{hall.Name} — Salon Kapı ve Yoklama Listesi",
                $"{_dataset.ExamTitle} • {_dataset.ExamDate} {_dataset.SessionTime}",
                doorHeaders,
                doorRows));
        }

        var profile = SchoolProfileStore.Load();
        if (DocxExporter.ExportTabularDocumentDocx(profile, _dataset.ExamTitle, _dataset.ExamDate, sections, landscape: true, path, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Word (.docx) Hazır", "Oturma planı ve salon kapı listeleri Word (.docx) olarak kaydedildi.");
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Dışa Aktarma Hatası", err);
        }
    }
}
