using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class DutyRosterView : UserControl
{
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
    private static readonly string[] ShortDays = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };

    private DutyRosterDataset _dataset;
    private DutyRosterResult _result = new();
    private bool _syncing;
    private (int Day, string Location)? _pendingSwapCell;

    // Top bar
    private readonly TextBox _titleBox = new() { MinWidth = 215, Watermark = "Çizelge başlığı..." };
    private readonly TextBox _dateBox = new() { Width = 104, Watermark = "GG.AA.YYYY" };
    private readonly ComboBox _daysCombo = new() { Width = 148 };

    // Left Tab 1: Locations
    private readonly TextBox _newLocationBox = new() { Watermark = "Örn: Bahçe, Zemin Kat, Yemekhane" };
    private readonly ListBox _locationsList = new() { Height = 290 };

    // Left Tab 2: Teachers & Closed Days
    private readonly TextBox _newTeacherNameBox = new() { Watermark = "Ad Soyad" };
    private readonly TextBox _newTeacherBranchBox = new() { Watermark = "Branş (opsiyonel)" };
    private readonly NumericUpDown _newTeacherWeeklySpin = new() { Minimum = 1, Maximum = 6, Value = 2, Width = 74 };
    private readonly ListBox _teachersList = new() { Height = 195 };
    private readonly TextBlock _selectedTeacherTitle = new() { FontWeight = FontWeight.Bold, FontSize = 12, Text = "Düzenlemek için öğretmen seçin" };
    private readonly TextBox _editTeacherBranchBox = new() { Watermark = "Branş" };
    private readonly NumericUpDown _editTeacherWeeklySpin = new() { Minimum = 1, Maximum = 6, Value = 2, Width = 76 };
    private readonly CheckBox[] _closedDayChecks = new CheckBox[6];

    // Right: Status + Matrix + Summary Strip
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
    private readonly TextBlock _swapHintText = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } };
    private readonly Button _btnCancelSwap;
    private readonly Grid _rosterGrid = new();
    private readonly WrapPanel _summaryPanel = new() { Orientation = Orientation.Horizontal };

    public DutyRosterView()
    {
        _dataset = DutyRosterDataset.CreateSample();

        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // 1. TOP TOOLBAR
        var topDock = new DockPanel();
        var leftBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        leftBar.Children.Add(new TextBlock
        {
            Text = "Öğretmen Nöbet",
            FontSize = 16,
            FontWeight = FontWeight.ExtraBold,
            VerticalAlignment = VerticalAlignment.Center
        });
        _titleBox.TextChanged += (_, _) =>
        {
            if (!_syncing) _dataset.Title = string.IsNullOrWhiteSpace(_titleBox.Text) ? "Haftalık Öğretmen Nöbet Çizelgesi" : _titleBox.Text.Trim();
        };
        _dateBox.TextChanged += (_, _) =>
        {
            if (!_syncing) _dataset.EffectiveDate = _dateBox.Text ?? string.Empty;
        };
        leftBar.Children.Add(_titleBox);
        leftBar.Children.Add(_dateBox);

        _daysCombo.ItemsSource = new[] { "5 Gün (Pzt–Cum)", "6 Gün (Pzt–Cmt)" };
        _daysCombo.SelectedIndex = 0;
        _daysCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing) return;
            _dataset.NumDays = _daysCombo.SelectedIndex == 1 ? 6 : 5;
            _pendingSwapCell = null;
            RebuildVisualMatrix();
        };
        leftBar.Children.Add(_daysCombo);

        var rightBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        rightBar.Children.Add(UiHelpers.MakeButton("Aç (.nobetproj)", null, () => _ = OpenProjectAsync()));
        rightBar.Children.Add(UiHelpers.MakeButton("Kaydet", null, () => _ = SaveProjectAsync()));
        rightBar.Children.Add(UiHelpers.MakeButton("Örnek", null, ResetToSample));
        rightBar.Children.Add(UiHelpers.MakeButton("Adaletli Dağıt", "primary", RunDistribute));
        rightBar.Children.Add(UiHelpers.MakeButton("A4 PDF İndir", "success", () => _ = ExportPdfAsync()));
        rightBar.Children.Add(UiHelpers.MakeButton("Word (.docx)", null, () => _ = ExportDocxAsync()));

        DockPanel.SetDock(rightBar, Dock.Right);
        topDock.Children.Add(rightBar);
        topDock.Children.Add(leftBar);

        var topToolbar = UiHelpers.CreateToolbar(topDock);
        topToolbar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topToolbar, Dock.Top);
        root.Children.Add(topToolbar);

        // 2. MAIN WORKSPACE
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("420,*") };

        // 2A. LEFT TABS
        var leftTabs = new TabControl();

        // --- TAB 1: LOCATIONS ---
        var locTab = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        locTab.Children.Add(UiHelpers.SectionTitle("NÖBET YERLERİ / BÖLGELER"));
        var locAddRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_newLocationBox, 0);
        var btnAddLoc = UiHelpers.MakeButton("+ Ekle", "primary", AddLocationFromInput);
        btnAddLoc.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(btnAddLoc, 1);
        locAddRow.Children.AddRange(new Control[] { _newLocationBox, btnAddLoc });
        locTab.Children.Add(locAddRow);
        locTab.Children.Add(new TextBlock { Text = "Virgülle birden fazla nöbet yeri girebilirsiniz.", FontSize = 11, Classes = { "muted" } });
        locTab.Children.Add(_locationsList);

        var locBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        locBtns.Children.Add(UiHelpers.MakeButton("Yukarı ↑", null, () => MoveLocation(-1)));
        locBtns.Children.Add(UiHelpers.MakeButton("Aşağı ↓", null, () => MoveLocation(+1)));
        locBtns.Children.Add(UiHelpers.MakeButton("Seçili Yeri Sil", "danger", DeleteSelectedLocation));
        locTab.Children.Add(locBtns);
        leftTabs.Items.Add(new TabItem { Header = "Nöbet Yerleri", Content = new ScrollViewer { Content = locTab } });

        // --- TAB 2: TEACHERS & CLOSED DAYS ---
        var tchTab = new StackPanel { Spacing = 8, Margin = new Thickness(4) };
        tchTab.Children.Add(UiHelpers.SectionTitle("ÖĞRETMENLER VE KAPALI GÜNLER"));

        var tAdd1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _newTeacherNameBox.Margin = new Thickness(0, 0, 4, 0);
        _newTeacherBranchBox.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetColumn(_newTeacherNameBox, 0);
        Grid.SetColumn(_newTeacherBranchBox, 1);
        tAdd1.Children.AddRange(new Control[] { _newTeacherNameBox, _newTeacherBranchBox });
        tchTab.Children.Add(tAdd1);

        var tAdd2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        tAdd2.Children.Add(new TextBlock { Text = "Haftalık Nöbet:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Classes = { "muted" } });
        tAdd2.Children.Add(_newTeacherWeeklySpin);
        tAdd2.Children.Add(UiHelpers.MakeButton("+ Öğretmen Ekle", "primary", AddTeacherFromInput));
        tchTab.Children.Add(tAdd2);

        var tImportRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        tImportRow.Children.Add(UiHelpers.MakeButton("Excel / CSV Aç", null, () => _ = ImportTeachersFileAsync()));
        tImportRow.Children.Add(UiHelpers.MakeButton("Toplu Yapıştır", null, () => _ = PasteTeachersBulkAsync()));
        tImportRow.Children.Add(UiHelpers.MakeButton("Sil", "danger", DeleteSelectedTeacher));
        tchTab.Children.Add(tImportRow);

        _teachersList.SelectionChanged += (_, _) => LoadSelectedTeacherDetails();
        tchTab.Children.Add(_teachersList);

        tchTab.Children.Add(new Separator { Margin = new Thickness(0, 2) });
        tchTab.Children.Add(_selectedTeacherTitle);

        var tEditRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };
        _editTeacherBranchBox.Margin = new Thickness(0, 0, 6, 0);
        var wLbl = new TextBlock { Text = "Nöbet:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), Classes = { "muted" } };
        var btnSaveT = UiHelpers.MakeButton("Güncelle", null, UpdateSelectedTeacherDetails);
        btnSaveT.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_editTeacherBranchBox, 0);
        Grid.SetColumn(wLbl, 1);
        Grid.SetColumn(_editTeacherWeeklySpin, 2);
        Grid.SetColumn(btnSaveT, 3);
        tEditRow.Children.AddRange(new Control[] { _editTeacherBranchBox, wLbl, _editTeacherWeeklySpin, btnSaveT });
        tchTab.Children.Add(tEditRow);

        tchTab.Children.Add(new TextBlock { Text = "Nöbet Yazılmayacak (Kapalı) Günler:", FontSize = 11, Classes = { "muted" } });
        var daysWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < 6; i++)
        {
            int dayCopy = i;
            var chk = new CheckBox
            {
                Content = ShortDays[i],
                Margin = new Thickness(0, 0, 10, 4),
                FontSize = 12
            };
            chk.IsCheckedChanged += (_, _) =>
            {
                if (_syncing) return;
                int tIdx = _teachersList.SelectedIndex;
                if (tIdx >= 0 && tIdx < _dataset.Teachers.Count)
                {
                    _dataset.Teachers[tIdx].ClosedDays[dayCopy] = chk.IsChecked ?? false;
                    RefreshTeachersList();
                }
            };
            _closedDayChecks[i] = chk;
            daysWrap.Children.Add(chk);
        }
        tchTab.Children.Add(daysWrap);

        leftTabs.Items.Add(new TabItem { Header = "Öğretmenler", Content = new ScrollViewer { Content = tchTab } });

        var leftCard = UiHelpers.CreateCard(leftTabs, 10);
        leftCard.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(leftCard, 0);
        mainGrid.Children.Add(leftCard);

        // 2B. RIGHT: STATUS + VISUAL MATRIX + SUMMARY STRIP
        var rightDock = new DockPanel();

        _statusBorder.Child = _statusText;
        DockPanel.SetDock(_statusBorder, Dock.Top);
        rightDock.Children.Add(_statusBorder);

        var hintBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        _btnCancelSwap = UiHelpers.MakeButton("Seçimi İptal", null, () =>
        {
            _pendingSwapCell = null;
            RebuildVisualMatrix();
        });
        _btnCancelSwap.IsVisible = false;
        _btnCancelSwap.Padding = new Thickness(8, 4);
        DockPanel.SetDock(_btnCancelSwap, Dock.Right);
        hintBar.Children.Add(_btnCancelSwap);
        hintBar.Children.Add(_swapHintText);
        DockPanel.SetDock(hintBar, Dock.Top);
        rightDock.Children.Add(hintBar);

        var summaryBox = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F8FAFC")),
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(0, 10, 0, 0),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "ÖĞRETMEN HAFTALIK NÖBET DAĞILIMI", FontSize = 11, FontWeight = FontWeight.Bold, Classes = { "muted" } },
                    _summaryPanel
                }
            }
        };
        DockPanel.SetDock(summaryBox, Dock.Bottom);
        rightDock.Children.Add(summaryBox);

        rightDock.Children.Add(new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _rosterGrid
        });

        var rightCard = UiHelpers.CreateCard(rightDock, 14);
        Grid.SetColumn(rightCard, 1);
        mainGrid.Children.Add(rightCard);

        root.Children.Add(mainGrid);
        Content = root;

        SyncAllFromDataset();
        RunDistribute();
    }

    private void SyncAllFromDataset()
    {
        _syncing = true;
        _titleBox.Text = _dataset.Title;
        _dateBox.Text = _dataset.EffectiveDate;
        _daysCombo.SelectedIndex = _dataset.NumDays >= 6 ? 1 : 0;
        RefreshLocationsList();
        RefreshTeachersList();
        _syncing = false;
        LoadSelectedTeacherDetails();
    }

    private void RefreshLocationsList()
    {
        int prev = _locationsList.SelectedIndex;
        _locationsList.ItemsSource = _dataset.Locations.ToList();
        if (_dataset.Locations.Count > 0)
            _locationsList.SelectedIndex = Math.Clamp(prev < 0 ? 0 : prev, 0, _dataset.Locations.Count - 1);
    }

    private void RefreshTeachersList()
    {
        int prev = _teachersList.SelectedIndex;
        _syncing = true;
        _teachersList.ItemsSource = _dataset.Teachers.Select(t =>
        {
            var closed = Enumerable.Range(0, 6).Where(i => t.ClosedDays[i]).Select(i => ShortDays[i]).ToList();
            var cText = closed.Count == 0 ? "Tüm günler açık" : "Kapalı: " + string.Join(",", closed);
            var br = string.IsNullOrWhiteSpace(t.Branch) ? "" : $" ({t.Branch})";
            return $"{t.Name}{br}  •  {t.WeeklyDuties} nöbet  •  {cText}";
        }).ToList();
        if (_dataset.Teachers.Count > 0)
            _teachersList.SelectedIndex = Math.Clamp(prev < 0 ? 0 : prev, 0, _dataset.Teachers.Count - 1);
        _syncing = false;
    }

    private void LoadSelectedTeacherDetails()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count)
        {
            _selectedTeacherTitle.Text = "Düzenlemek için öğretmen seçin";
            return;
        }

        _syncing = true;
        var t = _dataset.Teachers[idx];
        _selectedTeacherTitle.Text = $"Seçili Öğretmen: {t.Name}";
        _editTeacherBranchBox.Text = t.Branch;
        _editTeacherWeeklySpin.Value = Math.Clamp(t.WeeklyDuties, 1, 6);
        for (int i = 0; i < 6; i++)
            _closedDayChecks[i].IsChecked = t.ClosedDays[i];
        _syncing = false;
    }

    private void RebuildVisualMatrix()
    {
        _rosterGrid.Children.Clear();
        _rosterGrid.RowDefinitions.Clear();
        _rosterGrid.ColumnDefinitions.Clear();

        if (_pendingSwapCell is { } sel)
        {
            _swapHintText.Text = $"Seçili: {sel.Location} / {DayNames[sel.Day % 7]} — Yer değiştirmek istediğiniz hedef hücreye tıklayın.";
            _btnCancelSwap.IsVisible = true;
        }
        else
        {
            _swapHintText.Text = "İpucu: Elle yer değiştirmek için iki nöbet hücresine sırayla tıklayın (kapalı gün ve aynı gün çakışması otomatik kontrol edilir).";
            _btnCancelSwap.IsVisible = false;
        }

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        int locs = _dataset.Locations.Count;

        _rosterGrid.ColumnDefinitions.Add(new ColumnDefinition(145, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _rosterGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        _rosterGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int r = 0; r < locs; r++)
            _rosterGrid.RowDefinitions.Add(new RowDefinition(66, GridUnitType.Pixel));

        var corner = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
            Padding = new Thickness(10, 8),
            Margin = new Thickness(1),
            CornerRadius = new CornerRadius(4, 0, 0, 0),
            Child = new TextBlock { Text = "Nöbet Yeri", Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 12 }
        };
        Grid.SetRow(corner, 0); Grid.SetColumn(corner, 0);
        _rosterGrid.Children.Add(corner);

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
            _rosterGrid.Children.Add(hdr);
        }

        var branchMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Branch);

        for (int r = 0; r < locs; r++)
        {
            var loc = _dataset.Locations[r];
            var locHdr = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#F1F5F9")),
                BorderBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4),
                Margin = new Thickness(1),
                Child = new TextBlock
                {
                    Text = loc,
                    FontWeight = FontWeight.Bold,
                    FontSize = 12.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            Grid.SetRow(locHdr, r + 1); Grid.SetColumn(locHdr, 0);
            _rosterGrid.Children.Add(locHdr);

            for (int d = 0; d < days; d++)
            {
                int dayCopy = d;
                string locCopy = loc;
                var assign = _result.Assignments.FirstOrDefault(a => a.Day == dayCopy && a.Location == locCopy);
                bool isSelected = _pendingSwapCell == (dayCopy, locCopy);

                var cellContent = new StackPanel
                {
                    Spacing = 2,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (assign is null)
                {
                    cellContent.Children.Add(new TextBlock
                    {
                        Text = "(Atanmadı)",
                        FontSize = 11.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Foreground = new SolidColorBrush(Color.Parse("#B91C1C"))
                    });
                }
                else
                {
                    cellContent.Children.Add(new TextBlock
                    {
                        Text = assign.TeacherName,
                        FontWeight = FontWeight.Bold,
                        FontSize = 12.5,
                        Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    if (branchMap.TryGetValue(assign.TeacherId, out var br) && !string.IsNullOrWhiteSpace(br))
                    {
                        cellContent.Children.Add(new TextBlock
                        {
                            Text = br,
                            FontSize = 10.5,
                            Foreground = new SolidColorBrush(Color.Parse("#475569")),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    }
                }

                var btn = new Button
                {
                    Content = cellContent,
                    Margin = new Thickness(1),
                    Padding = new Thickness(8, 4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.Parse(isSelected ? "#DBEAFE" : assign is null ? "#FEF2F2" : "#F8FAFC")),
                    BorderBrush = new SolidColorBrush(Color.Parse(isSelected ? "#2563EB" : assign is null ? "#FECACA" : "#CBD5E1")),
                    BorderThickness = new Thickness(isSelected ? 2 : 1),
                    CornerRadius = new CornerRadius(4)
                };
                btn.Click += (_, _) => HandleCellClick(dayCopy, locCopy);

                Grid.SetRow(btn, r + 1);
                Grid.SetColumn(btn, d + 1);
                _rosterGrid.Children.Add(btn);
            }
        }

        RebuildSummaryStrip();
    }

    private void RebuildSummaryStrip()
    {
        _summaryPanel.Children.Clear();
        var counts = _result.Assignments
            .GroupBy(a => a.TeacherId)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (var t in _dataset.Teachers)
        {
            int c = counts.TryGetValue(t.Id, out var n) ? n : 0;
            bool full = c >= t.WeeklyDuties;
            var pill = new Border
            {
                Background = new SolidColorBrush(Color.Parse(full ? "#DCFCE7" : "#FEF3C7")),
                BorderBrush = new SolidColorBrush(Color.Parse(full ? "#86EFAC" : "#FCD34D")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 2, 6, 2),
                Child = new TextBlock
                {
                    Text = $"{t.Name}: {c}/{t.WeeklyDuties}",
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse(full ? "#166534" : "#92400E"))
                }
            };
            _summaryPanel.Children.Add(pill);
        }
    }

    private void HandleCellClick(int day, string loc)
    {
        if (_pendingSwapCell is null)
        {
            _pendingSwapCell = (day, loc);
            RebuildVisualMatrix();
            return;
        }

        var (d1, l1) = _pendingSwapCell.Value;
        _pendingSwapCell = null;

        if (d1 == day && l1 == loc)
        {
            RebuildVisualMatrix();
            return;
        }

        bool ok = DutyRosterSolver.TrySwapOrMove(_dataset, _result, d1, l1, day, loc, out var msg);
        SetStatusBanner(msg, ok);
        RebuildVisualMatrix();
    }

    private void SetStatusBanner(string text, bool positive)
    {
        _statusText.Text = text;
        _statusBorder.Background = new SolidColorBrush(Color.Parse(positive ? "#ECFDF5" : "#FEF3C7"));
        _statusBorder.BorderBrush = new SolidColorBrush(Color.Parse(positive ? "#A7F3D0" : "#FCD34D"));
        _statusText.Foreground = new SolidColorBrush(Color.Parse(positive ? "#065F46" : "#92400E"));
    }

    private void AddLocationFromInput()
    {
        var raw = (_newLocationBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(raw)) return;

        foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!_dataset.Locations.Contains(part, StringComparer.OrdinalIgnoreCase))
                _dataset.Locations.Add(part);
        }

        _newLocationBox.Text = string.Empty;
        RefreshLocationsList();
        RebuildVisualMatrix();
    }

    private void MoveLocation(int delta)
    {
        int idx = _locationsList.SelectedIndex;
        int target = idx + delta;
        if (idx < 0 || idx >= _dataset.Locations.Count || target < 0 || target >= _dataset.Locations.Count) return;

        var item = _dataset.Locations[idx];
        _dataset.Locations.RemoveAt(idx);
        _dataset.Locations.Insert(target, item);
        RefreshLocationsList();
        _locationsList.SelectedIndex = target;
        RebuildVisualMatrix();
    }

    private void DeleteSelectedLocation()
    {
        int idx = _locationsList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Locations.Count) return;

        var loc = _dataset.Locations[idx];
        _dataset.Locations.RemoveAt(idx);
        _result.Assignments.RemoveAll(a => a.Location == loc);
        _pendingSwapCell = null;
        RefreshLocationsList();
        RebuildVisualMatrix();
    }

    private void AddTeacherFromInput()
    {
        var name = (_newTeacherNameBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        _dataset.Teachers.Add(new DutyTeacherSpec
        {
            Id = "d_" + Guid.NewGuid().ToString("N")[..6],
            Name = name,
            Branch = (_newTeacherBranchBox.Text ?? string.Empty).Trim(),
            WeeklyDuties = Math.Clamp((int)(_newTeacherWeeklySpin.Value ?? 2), 1, 6)
        });

        _newTeacherNameBox.Text = string.Empty;
        _newTeacherBranchBox.Text = string.Empty;
        RefreshTeachersList();
        _teachersList.SelectedIndex = _dataset.Teachers.Count - 1;
        RebuildSummaryStrip();
    }

    private void UpdateSelectedTeacherDetails()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count) return;

        var t = _dataset.Teachers[idx];
        t.Branch = (_editTeacherBranchBox.Text ?? string.Empty).Trim();
        t.WeeklyDuties = Math.Clamp((int)(_editTeacherWeeklySpin.Value ?? 2), 1, 6);
        RefreshTeachersList();
        RebuildVisualMatrix();
    }

    private void DeleteSelectedTeacher()
    {
        int idx = _teachersList.SelectedIndex;
        if (idx < 0 || idx >= _dataset.Teachers.Count) return;

        var t = _dataset.Teachers[idx];
        _dataset.Teachers.RemoveAt(idx);
        _result.Assignments.RemoveAll(a => a.TeacherId == t.Id);

        RefreshTeachersList();
        LoadSelectedTeacherDetails();
        RebuildVisualMatrix();
    }

    private async Task ImportTeachersFileAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Nöbet Öğretmen Listesi İçe Aktar",
            ("Excel ve CSV Dosyaları", new[] { "*.xlsx", "*.csv", "*.tsv", "*.txt" }));
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            var rows = TabularImportHelper.ReadRowsFromFile(path);
            var imported = DutyRosterDataset.ParseTeachersFromRows(rows);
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
            Watermark = "Excel'den yapıştırın (Her satır: Ad Soyad ; Branş ; Haftalık Nöbet)\nÖrnek:\nAhmet Yılmaz\tMatematik\t2\nAyşe Demir\tTürkçe\t2"
        };
        var dlg = new Window
        {
            Title = "Toplu Nöbetçi Öğretmen Listesi Yapıştır",
            Width = 520,
            Height = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false
        };

        bool ok = false;
        var okBtn = UiHelpers.MakeButton("Listeye Ekle", "primary", () => { ok = true; dlg.Close(); });
        var cancelBtn = UiHelpers.MakeButton("İptal", null, () => dlg.Close());

        dlg.Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Satır formatı: Ad Soyad [Tab / ;] Branş [Tab / ;] Haftalık Nöbet", Classes = { "muted" }, FontSize = 12 },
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
        if (!ok || string.IsNullOrWhiteSpace(box.Text)) return;

        var rows = TabularImportHelper.ParseDelimitedText(box.Text);
        var imported = DutyRosterDataset.ParseTeachersFromRows(rows);
        MergeImportedTeachers(imported);
    }

    private void MergeImportedTeachers(List<DutyTeacherSpec> imported)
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
        RefreshTeachersList();
        RebuildSummaryStrip();
        SetStatusBanner($"{added} yeni öğretmen listeye eklendi.", added > 0);
    }

    private void ResetToSample()
    {
        _dataset = DutyRosterDataset.CreateSample();
        _pendingSwapCell = null;
        SyncAllFromDataset();
        RunDistribute();
    }

    private void RunDistribute()
    {
        _pendingSwapCell = null;
        _result = DutyRosterSolver.Solve(_dataset);
        SetStatusBanner(_result.Message, _result.Success);
        RebuildVisualMatrix();
    }

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Nöbet Çizelgesi Projesi Aç",
            ("Nöbet Projesi", new[] { "*.nobetproj", "*.json" }));
        if (string.IsNullOrEmpty(path)) return;

        if (!DutyRosterDataset.LoadFromFile(path, out var loaded, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Proje Açılamadı", err);
            return;
        }

        _dataset = loaded;
        _pendingSwapCell = null;
        SyncAllFromDataset();
        RunDistribute();
    }

    private async Task SaveProjectAsync()
    {
        var suggested = string.IsNullOrWhiteSpace(_dataset.Title) ? "nobet_cizelgesi.nobetproj" : _dataset.Title.Replace(' ', '_') + ".nobetproj";
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesini Kaydet", suggested, "nobetproj", "Nöbet Projesi", "*.nobetproj", "*.json");
        if (string.IsNullOrEmpty(path)) return;

        if (DutyRosterDataset.SaveToFile(_dataset, path, out var err))
            SetStatusBanner($"Proje kaydedildi: {Path.GetFileName(path)}", true);
        else if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "Kaydetme Hatası", err);
    }

    private async Task ExportPdfAsync()
    {
        if (_result.Assignments.Count == 0 && _dataset.Locations.Count > 0) RunDistribute();
        var path = await UiHelpers.PickSaveFileAsync(this, "Resmî Nöbet Çizelgesi A4 PDF Kaydet", "nobet_cizelgesi.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;

        var profile = SchoolProfileStore.Load();
        OfficialDocumentPdfRenderer.ExportDutyRosterPdf(profile, _dataset, _result, path);
        if (TopLevel.GetTopLevel(this) is Window w)
            await UiHelpers.ShowInfoAsync(w, "PDF Hazır", "Okul başlıklı ve müdür onay bloklu A4 nöbet çizelgesi PDF olarak kaydedildi.");
    }

    private async Task ExportDocxAsync()
    {
        if (_result.Assignments.Count == 0 && _dataset.Locations.Count > 0) RunDistribute();
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesini Word (.docx) Kaydet", "nobet_cizelgesi.docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        var headers = new List<string> { "Nöbet Yeri" };
        for (int d = 0; d < days; d++) headers.Add(DayNames[d % 7]);

        var rows = new List<IReadOnlyList<string>>();
        foreach (var loc in _dataset.Locations)
        {
            var row = new List<string> { loc };
            for (int d = 0; d < days; d++)
            {
                var a = _result.Assignments.FirstOrDefault(x => x.Day == d && x.Location == loc);
                row.Add(a is null ? "-" : a.TeacherName);
            }
            rows.Add(row);
        }

        var profile = SchoolProfileStore.Load();
        var section = new DocxTableSection(_dataset.Title, $"Yürürlük Tarihi: {_dataset.EffectiveDate}", headers, rows);
        if (DocxExporter.ExportTabularDocumentDocx(profile, _dataset.Title, _dataset.EffectiveDate, new[] { section }, landscape: true, path, out var err))
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Word (.docx) Hazır", "Nöbet çizelgesi düzenlenebilir Word (.docx) olarak kaydedildi.");
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Dışa Aktarma Hatası", err);
        }
    }
}
