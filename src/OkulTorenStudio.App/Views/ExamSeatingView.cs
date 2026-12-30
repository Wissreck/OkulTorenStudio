using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;

namespace OkulTorenStudio.App.Views;

public class ExamSeatingView : UserControl, IDisposable
{
    private ExamSeatingDataset _dataset;
    private ExamSeatingResult _result = new();
    private int _selectedHallIdx;
    private string _selectedPreviewClass = string.Empty;
    private (int Col, int Row, int SeatIdx)? _pendingSeat;
    private bool _editDisabledSeatsMode;
    private string _studentFilterClass = "ALL";
    private string _studentSearch = string.Empty;
    private double _previewZoom = 1.0;
    private bool _previewClassRoutingMode;
    private bool _suppressUiEvents;
    private bool _isSolving;
    private bool _previewDirty;
    private bool _disposed;
    private readonly TabControl _tabs = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly Action<AppTheme> _themeChangedHandler;

    private readonly Border _busyOverlay;
    private readonly HarmonicDotLoader _solveLoader;

    // Status Banner
    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;
    private readonly TextBlock _capacityBadge = new() { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    // Tab 0: Meta & Teacher Classrooms
    private readonly TextBox _titleBox = new() { MinWidth = 220 };
    private readonly TextBox _dateBox = new() { Width = 120 };
    private readonly TextBox _timeBox = new() { Width = 90 };
    private readonly TextBox _subjectBox = new() { Width = 160, Watermark = "Ders (isteğe bağlı)" };
    private readonly TextBox _bulkPrefixBox = new() { Text = "Derslik", Width = 110 };
    private readonly NumericUpDown _bulkCountUp = new() { Minimum = 1, Maximum = 30, Value = 3, Width = 100, FormatString = "0" };
    private readonly TextBox _bulkPatternBox = new() { Text = "5-4-5", Width = 110, Watermark = "örn. 5-4-5" };
    private readonly ComboBox _bulkSeatTypeCombo = new() { MinWidth = 115 };
    private readonly StackPanel _hallsHost = new() { Spacing = 6 };

    // Tab 1: Students Filter & List
    private readonly ComboBox _studentClassCombo = new() { MinWidth = 145 };
    private readonly TextBox _studentSearchBox = new() { Watermark = "Ad, numara veya sınıf ara...", Width = 210 };
    private readonly TextBox _addNoBox = new() { Watermark = "Okul No", Width = 88 };
    private readonly TextBox _addNameBox = new() { Watermark = "Adı Soyadı", Width = 190 };
    private readonly TextBox _addClsBox = new() { Watermark = "Şube (9-A)", Width = 96 };
    private readonly ListBox _studentsListBox = new() { MinHeight = 0, ClipToBounds = true };
    private readonly TextBlock _studentListCountLbl = new() { FontSize = 12 };

    // Tab 2: Interactive Irregular Classroom Map
    private readonly ComboBox _hallCombo = new() { MinWidth = 240 };
    private readonly ToggleButton _disabledModeToggle;
    private readonly TextBlock _mapModeHint = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 380, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _swapCancelBar;
    private readonly TextBlock _swapCancelText = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _frontBoardText = new() { FontWeight = FontWeight.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _seatColumnsHost = new() { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center };

    // Tab 3: Live A4 Preview
    private readonly ComboBox _previewModeCombo = new() { MinWidth = 250 };
    private readonly TextBlock _previewTargetLbl = new() { Text = "Derslik:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly ComboBox _previewHallCombo = new() { MinWidth = 210 };
    private readonly ComboBox _previewClassCombo = new() { MinWidth = 170, IsVisible = false };
    private readonly TextBlock _previewZoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44, TextAlignment = TextAlignment.Center };
    private readonly Image _previewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public ExamSeatingView()
    {
        _dataset = ExamSeatingDataset.CreateSample();
        (_busyOverlay, _solveLoader, _) = UiHelpers.CreateBusyOverlay("Kelebek sınav yerleşimi hazırlanıyor...");

        _disabledModeToggle = new ToggleButton
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    AppIcons.Create(AppIconKey.Ban, 14),
                    new TextBlock { Text = "Pasif Sıra İşaretle", VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };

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
                    UiHelpers.MakeButton("İptal (Esc)", "compact", CancelPendingSeatSwap)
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
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Aç (.sinavproj)...", () => _ = OpenProjectAsync(), AppIconKey.FolderOpen));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Kaydet (.sinavproj)...", () => _ = SaveProjectAsync(), AppIconKey.Save));
        fileFlyout.Items.Add(new Separator());
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Örnek Öğretmen Derslikli Veri Yükle", () =>
        {
            _dataset = ExamSeatingDataset.CreateSample();
            SyncAllFromDataset();
            RunSolve();
        }, AppIconKey.School));

        var exportFlyout = new MenuFlyout();
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("Öğretmen Sınıf Düzenleri (PDF)...", () => _ = ExportTeacherPlansPdfAsync(), AppIconKey.FileText));
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("Şube Yönlendirme Listeleri (PDF)...", () => _ = ExportClassRoutingPdfAsync(), AppIconKey.Users));

        var headerIcon = AppIcons.Create(AppIconKey.ExamSeating, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Kelebek Sınav Planı", Classes = { "h2" }, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                UiHelpers.MakeDropdownButton(AppIconKey.FolderOpen, "Dosya", fileFlyout, tooltip: "Sınav projesi aç/kaydet veya örnek veri yükle")
            }
        };

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Play, "Kelebek Dağıtımı Yap", "primary", () => _ = RunSolveAsync(), "Yan yana ve ön arka çakışmasız dağıtım yap", 14),
                UiHelpers.MakeDropdownButton(AppIconKey.Export, "Dışa Aktar", exportFlyout, tooltip: "Sınıf düzenleri veya şube yönlendirme listelerini PDF olarak indir")
            }
        };

        var topBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // Status Banner
        (_statusBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner(_capacityBadge);
        _statusBanner.Margin = new Thickness(0, 6, 0, 0);
        Grid.SetRow(_statusBanner, 1);
        root.Children.Add(_statusBanner);

        // Standardized 4-Step Tabs
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.School, "1. Derslikler & Bilgiler"), Content = BuildHallsMetaTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Users, "2. Öğrenci Listesi"), Content = BuildStudentsTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.ExamSeating, "3. Oturma Krokisi"), Content = BuildInteractiveMapTab() });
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
            if (e.Key == Key.Escape && _pendingSeat is not null)
            {
                CancelPendingSeatSwap();
                e.Handled = true;
            }
        };

        _themeChangedHandler = _ =>
        {
            if (_disposed) return;
            RebuildStudentList();
            RebuildSeatGrid();
            UpdateCapacityBadge();
        };
        ThemeManager.ThemeChanged += _themeChangedHandler;

        SyncAllFromDataset();
        RunSolve();
    }

    public void SelectTab(int index)
    {
        if (index >= 0 && index < _tabs.ItemCount)
            _tabs.SelectedIndex = index;
    }

    private void CancelPendingSeatSwap()
    {
        _pendingSeat = null;
        UpdateMapModeHint();
        RebuildSeatGrid();
    }

    // ─── Tab 0: Exam Meta + Teacher Classrooms & Layout Import ───

    private Control BuildHallsMetaTab()
    {
        _titleBox.TextChanged += (_, _) => { if (!_suppressUiEvents && _titleBox.Text is not null) _dataset.ExamTitle = _titleBox.Text.Trim(); };
        _titleBox.LostFocus += (_, _) => _dataset.ExamTitle = _titleBox.Text?.Trim() ?? _dataset.ExamTitle;
        _dateBox.LostFocus += (_, _) => _dataset.ExamDate = _dateBox.Text?.Trim() ?? _dataset.ExamDate;
        _timeBox.LostFocus += (_, _) => _dataset.SessionTime = _timeBox.Text?.Trim() ?? _dataset.SessionTime;
        _subjectBox.LostFocus += (_, _) => _dataset.SubjectName = _subjectBox.Text?.Trim() ?? string.Empty;

        _bulkSeatTypeCombo.Items.Add(new ComboBoxItem { Content = "Tekli Sıra (1)", Tag = 1 });
        _bulkSeatTypeCombo.Items.Add(new ComboBoxItem { Content = "Çiftli Sıra (2)", Tag = 2 });
        _bulkSeatTypeCombo.SelectedIndex = 1;

        var metaCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Sınav Oturum Bilgileri", Classes = { "sectionTitle" } },
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        MakeLabeled("Sınav Başlığı:", _titleBox),
                        MakeLabeled("Tarih:", _dateBox),
                        MakeLabeled("Oturum Saati:", _timeBox),
                        MakeLabeled("Ders / Not:", _subjectBox)
                    }
                }
            }
        });

        var importLayoutCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Sınıf Düzen Listesi İçe Aktar / Hızlı Oluştur", Classes = { "sectionTitle" } },
                new TextBlock
                {
                    Text = "Öğretmen dersliklerini ve farklı sıra düzenlerini (örn. \"101 Matematik ; Mehmet Demir ; 5-4-5 ; Çiftli\") Excel/CSV/PDF dosyasından alın, yapıştırın veya aşağıdan toplu oluşturun.",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                },
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeIconButton(AppIconKey.Upload, "Sınıf Düzen Listesi Al (PDF/Excel/CSV)", "primary compact", () => _ = ImportHallsFromFileAsync(), iconSize: 13),
                    UiHelpers.MakeIconButton(AppIconKey.Copy, "Düzen Listesi Yapıştır", "compact", () => _ = BulkPasteHallsAsync(), iconSize: 13)),
                new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        MakeLabeled("Derslik Ön Adı:", _bulkPrefixBox),
                        MakeLabeled("Adet:", _bulkCountUp),
                        MakeLabeled("Sütun Düzeni (örn. 5-4-5):", _bulkPatternBox),
                        MakeLabeled("Sıra Tipi:", _bulkSeatTypeCombo),
                        UiHelpers.MakeIconButton(AppIconKey.Wizard, "Derslikleri Ekle", "primary", GenerateBulkHalls, iconSize: 13).Also(b => b.Margin = new Thickness(0, 18, 6, 0)),
                        UiHelpers.MakeIconButton(AppIconKey.Plus, "Tek Derslik", null, AddSingleHall, iconSize: 13).Also(b => b.Margin = new Thickness(0, 18, 6, 0)),
                        UiHelpers.MakeIconButton(AppIconKey.Trash, "Tümünü Sil", "danger", () => _ = ClearAllHallsAsync(), iconSize: 13).Also(b => b.Margin = new Thickness(0, 18, 0, 0))
                    }
                }
            }
        });

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    metaCard,
                    importLayoutCard,
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            new TextBlock { Text = "Tanımlı Öğretmen Derslikleri ve Sıra Düzenleri", Classes = { "sectionTitle" } },
                            new TextBlock { Text = "Sütun düzenine sütunlardaki sıra sayılarını tire ile yazın (örn. 5-4-5 = 1. sütun 5 sıra, 2. sütun 4 sıra, 3. sütun 5 sıra). Olmayan/pasif sıraları \"3. Oturma Krokisi\" sekmesinden kapatabilirsiniz.", Classes = { "muted" }, FontSize = 11.5, TextWrapping = TextWrapping.Wrap },
                            _hallsHost
                        }
                    })
                }
            }
        };
    }

    // ─── Tab 1: Student List + Class Filter & Search ───

    private Control BuildStudentsTab()
    {
        _studentClassCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _studentFilterClass = (_studentClassCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "ALL";
            RebuildStudentList();
        };

        _studentSearchBox.TextChanged += (_, _) =>
        {
            _studentSearch = _studentSearchBox.Text?.Trim() ?? string.Empty;
            RebuildStudentList();
        };

        void OnAddKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                AddSingleStudent();
                e.Handled = true;
            }
        }
        _addNoBox.KeyDown += OnAddKeyDown;
        _addNameBox.KeyDown += OnAddKeyDown;
        _addClsBox.KeyDown += OnAddKeyDown;

        var importBar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Şube:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    _studentClassCombo,
                    _studentSearchBox,
                    _studentListCountLbl.Also(tb => { tb.Classes.Add("muted"); tb.VerticalAlignment = VerticalAlignment.Center; })),
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeIconButton(AppIconKey.Upload, "Sınıf Listesi Al", "primary compact", () => _ = ImportStudentsFromFileAsync(), "PDF/Excel/CSV/TXT dosyasından öğrenci al", 13),
                    UiHelpers.MakeIconButton(AppIconKey.Copy, "Liste Yapıştır", "compact", () => _ = BulkPasteStudentsAsync(), iconSize: 13),
                    UiHelpers.MakeIconButton(AppIconKey.Trash, "Listeyi Temizle", "danger compact", () => _ = ClearStudentsAsync(), iconSize: 13)))
        };

        var manualBar = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(12, 8),
            Margin = new Thickness(0, 8, 0, 0),
            Child = UiHelpers.MakeWrapRow(8, 4,
                new TextBlock { Text = "Hızlı Öğrenci Ekle:", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                _addNoBox,
                _addNameBox,
                _addClsBox,
                UiHelpers.MakeIconButton(AppIconKey.Plus, "Ekle", "primary compact", AddSingleStudent, iconSize: 13))
        };

        _studentsListBox.Margin = new Thickness(0, 8, 0, 0);
        _studentsListBox.ItemTemplate = new FuncDataTemplate<ExamStudent>((st, _) =>
        {
            if (st is null) return new Border();
            var (bgHex, accHex) = TimetableCourse.ResolveSubjectColors(st.ClassName, null);
            var adapted = ThemeManager.AdaptSubjectColors(bgHex, accHex);

            var clsBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 2),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(adapted.Background),
                BorderBrush = new SolidColorBrush(adapted.Border),
                Child = new TextBlock
                {
                    Text = st.ClassName,
                    FontSize = 11.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = new SolidColorBrush(adapted.Accent)
                }
            };

            var delBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Trash, "Öğrenciyi sil", () =>
            {
                _dataset.Students.Remove(st);
                RebuildStudentClassFilter();
                RebuildStudentList();
                UpdateCapacityBadge();
            }, styleClass: "ghost", iconSize: 14, buttonSize: 28);
            delBtn[!ForegroundProperty] = this.GetResourceObservable("DangerBrush").ToBinding();
            DockPanel.SetDock(delBtn, Dock.Right);

            var row = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 5),
                Child = new DockPanel
                {
                    Children =
                    {
                        delBtn,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 12,
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                new TextBlock { Text = string.IsNullOrWhiteSpace(st.Number) ? "-" : st.Number, Width = 62, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                                clsBadge,
                                new TextBlock { Text = st.Name, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center }
                            }
                        }
                    }
                }
            };
            row[!Border.BorderBrushProperty] = this.GetResourceObservable("DividerBrush").ToBinding();
            return row;
        });

        var listCard = UiHelpers.CreateCard(_studentsListBox, 6);
        listCard.Margin = new Thickness(0, 8, 0, 0);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        Grid.SetRow(importBar, 0);
        Grid.SetRow(manualBar, 1);
        Grid.SetRow(listCard, 2);
        grid.Children.Add(importBar);
        grid.Children.Add(manualBar);
        grid.Children.Add(listCard);
        return grid;
    }

    // ─── Tab 2: Interactive Irregular Classroom Map ───

    private Control BuildInteractiveMapTab()
    {
        _hallCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _selectedHallIdx = Math.Max(0, _hallCombo.SelectedIndex);
            _pendingSeat = null;
            UpdateMapModeHint();
            RebuildSeatGrid();
        };

        _disabledModeToggle.IsCheckedChanged += (_, _) =>
        {
            _editDisabledSeatsMode = _disabledModeToggle.IsChecked == true;
            _pendingSeat = null;
            UpdateMapModeHint();
            RebuildSeatGrid();
        };
        UpdateMapModeHint();

        var rightBarHost = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _mapModeHint, _swapCancelBar }
        };

        var bar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Derslik:", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                    _hallCombo,
                    _disabledModeToggle),
                rightBarHost)
        };

        var boardIcon = AppIcons.Create(AppIconKey.School, 15);
        boardIcon[!VectorIcon.IconBrushProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding();
        _frontBoardText[!TextBlock.ForegroundProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding();

        var frontBoard = new Border
        {
            Margin = new Thickness(0, 10, 0, 12),
            Padding = new Thickness(18, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { boardIcon, _frontBoardText }
            }
        };
        frontBoard[!Border.BackgroundProperty] = this.GetResourceObservable("TableHeaderBgBrush").ToBinding();
        frontBoard[!Border.BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();

        var gridScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 16),
                Children = { frontBoard, _seatColumnsHost }
            }
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(bar, 0);
        Grid.SetRow(gridScroll, 1);
        root.Children.Add(bar);
        root.Children.Add(gridScroll);
        return root;
    }

    private void UpdateMapModeHint()
    {
        bool swapping = _pendingSeat is not null && !_editDisabledSeatsMode;
        _swapCancelBar.IsVisible = swapping;
        _mapModeHint.IsVisible = !swapping;
        if (_pendingSeat is { } seat && swapping)
        {
            _swapCancelText.Text = $"Seçili: {seat.Col + 1}. Sütun, Sıra {seat.Row + 1} — Hedef koltuğa tıklayın";
            return;
        }
        _mapModeHint.Text = _editDisabledSeatsMode
            ? "Pasif sıra düzenleme modu: Herhangi bir koltuğa tıklayarak pasif/aktif yapın, ardından yeniden dağıtım yapın."
            : "İki koltuğa tıklayarak öğrencilerin yerlerini değiştirebilirsiniz.";
    }

    // ─── Tab 3: Live A4 Print Preview ───

    private Control BuildLivePreviewTab()
    {
        _previewModeCombo.Items.Add(new ComboBoxItem { Content = "1. Öğretmen Sınıf Düzeni (Yatay A4)", Tag = false });
        _previewModeCombo.Items.Add(new ComboBoxItem { Content = "2. Şube Yönlendirme Listesi (Dikey A4)", Tag = true });
        _previewModeCombo.SelectedIndex = 0;
        _previewModeCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _previewClassRoutingMode = (_previewModeCombo.SelectedItem as ComboBoxItem)?.Tag is bool b && b;
            _previewTargetLbl.Text = _previewClassRoutingMode ? "Şube:" : "Derslik:";
            _previewHallCombo.IsVisible = !_previewClassRoutingMode;
            _previewClassCombo.IsVisible = _previewClassRoutingMode;
            RefreshLivePreviewBitmap();
        };

        _previewHallCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _selectedHallIdx = Math.Max(0, _previewHallCombo.SelectedIndex);
            RefreshLivePreviewBitmap();
        };

        _previewClassCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _selectedPreviewClass = (_previewClassCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
            RefreshLivePreviewBitmap();
        };

        var topBar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    _previewModeCombo,
                    _previewTargetLbl,
                    _previewHallCombo,
                    _previewClassCombo),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomOut, "Uzaklaştır", () => { _previewZoom = Math.Clamp(_previewZoom - 0.15, 0.55, 1.85); RefreshLivePreviewBitmap(); }, styleClass: "ghost", iconSize: 15, buttonSize: 30),
                        _previewZoomLabel,
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomIn, "Yakınlaştır", () => { _previewZoom = Math.Clamp(_previewZoom + 0.15, 0.55, 1.85); RefreshLivePreviewBitmap(); }, styleClass: "ghost", iconSize: 15, buttonSize: 30)
                    }
                })
        };

        var paperFrame = new Border
        {
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(24),
            Padding = new Thickness(3),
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

    // ─── Sync & Rebuild ───

    private void SyncAllFromDataset()
    {
        _suppressUiEvents = true;
        _titleBox.Text = _dataset.ExamTitle;
        _dateBox.Text = _dataset.ExamDate;
        _timeBox.Text = _dataset.SessionTime;
        _subjectBox.Text = _dataset.SubjectName;
        _suppressUiEvents = false;

        RebuildHallsList();
        RebuildStudentClassFilter();
        RebuildStudentList();
        RefreshHallAndClassDropdowns();
        UpdateCapacityBadge();
    }

    private void RebuildHallsList()
    {
        _hallsHost.Children.Clear();
        for (int i = 0; i < _dataset.Halls.Count; i++)
        {
            var hall = _dataset.Halls[i];
            int idx = i;

            var nameTb = new TextBox { Text = hall.Name, Watermark = "Derslik Adı", Width = 170 };
            nameTb.LostFocus += (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(nameTb.Text))
                {
                    hall.Name = nameTb.Text.Trim();
                    RefreshHallAndClassDropdowns();
                }
            };

            var teacherTb = new TextBox { Text = hall.TeacherName, Watermark = "Öğretmen Adı", Width = 155 };
            teacherTb.LostFocus += (_, _) =>
            {
                hall.TeacherName = teacherTb.Text?.Trim() ?? string.Empty;
                RefreshHallAndClassDropdowns();
                RebuildSeatGrid();
            };

            var patternTb = new TextBox { Text = hall.ColumnPatternText, Watermark = "5-4-5", Width = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
            var seatTypeCombo = new ComboBox { Width = 104 };
            seatTypeCombo.Items.Add(new ComboBoxItem { Content = "Tekli (1)", Tag = 1 });
            seatTypeCombo.Items.Add(new ComboBoxItem { Content = "Çiftli (2)", Tag = 2 });
            seatTypeCombo.SelectedIndex = hall.EffectiveSeatsPerDesk == 2 ? 1 : 0;

            var capChip = new TextBlock { FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, Text = $"{hall.ActiveCapacity} koltuk" };

            void RefreshHallMeta()
            {
                capChip.Text = hall.DisabledSeats.Count > 0
                    ? $"{hall.ActiveCapacity} koltuk ({hall.DisabledSeats.Count} pasif)"
                    : $"{hall.ActiveCapacity} koltuk";
                UpdateCapacityBadge();
                RefreshHallAndClassDropdowns();
                RebuildSeatGrid();
            }

            patternTb.LostFocus += (_, _) =>
            {
                var parsed = ExamHall.ParseColumnPattern(patternTb.Text);
                if (parsed.Count > 0)
                {
                    hall.ApplyColumnPattern(patternTb.Text);
                    patternTb.Text = hall.ColumnPatternText;
                    RefreshHallMeta();
                }
                else
                {
                    patternTb.Text = hall.ColumnPatternText;
                }
            };

            seatTypeCombo.SelectionChanged += (_, _) =>
            {
                if (seatTypeCombo.SelectedItem is ComboBoxItem ci && ci.Tag is int spd)
                {
                    hall.SeatsPerDesk = spd;
                    RefreshHallMeta();
                }
            };

            var card = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(12, 8),
                Child = UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = $"{i + 1}.", FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center },
                    nameTb,
                    new TextBlock { Text = "Öğretmen:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    teacherTb,
                    new TextBlock { Text = "Sütun Düzeni:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                    patternTb,
                    seatTypeCombo,
                    capChip,
                    UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () =>
                    {
                        _dataset.Halls.RemoveAt(idx);
                        SyncAllFromDataset();
                    }, iconSize: 12))
            };
            _hallsHost.Children.Add(card);
        }
    }

    private void RebuildStudentClassFilter()
    {
        _suppressUiEvents = true;
        _studentClassCombo.Items.Clear();
        _studentClassCombo.Items.Add(new ComboBoxItem { Content = $"Tüm Şubeler ({_dataset.Students.Count})", Tag = "ALL" });

        var groups = _dataset.Students
            .GroupBy(s => s.ClassName)
            .OrderBy(g => ExamSeatingSolver.ExtractGradeLevel(g.Key))
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
        int sel = 0, idx = 1;
        foreach (var g in groups)
        {
            _studentClassCombo.Items.Add(new ComboBoxItem { Content = $"{g.Key} ({g.Count()})", Tag = g.Key });
            if (string.Equals(g.Key, _studentFilterClass, StringComparison.OrdinalIgnoreCase)) sel = idx;
            idx++;
        }
        _studentClassCombo.SelectedIndex = sel;
        if (sel == 0) _studentFilterClass = "ALL";
        _suppressUiEvents = false;
    }

    private void RebuildStudentList()
    {
        var filtered = _dataset.Students.Where(st =>
        {
            if (_studentFilterClass != "ALL" && !string.Equals(st.ClassName, _studentFilterClass, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrWhiteSpace(_studentSearch) &&
                !st.Name.Contains(_studentSearch, StringComparison.OrdinalIgnoreCase) &&
                !st.Number.Contains(_studentSearch, StringComparison.OrdinalIgnoreCase) &&
                !st.ClassName.Contains(_studentSearch, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }).ToList();

        _studentListCountLbl.Text = $"{filtered.Count} / {_dataset.Students.Count} öğrenci gösteriliyor";
        _studentsListBox.ItemsSource = filtered;
    }

    private void RefreshHallAndClassDropdowns()
    {
        _suppressUiEvents = true;
        _hallCombo.Items.Clear();
        _previewHallCombo.Items.Clear();

        for (int i = 0; i < _dataset.Halls.Count; i++)
        {
            var h = _dataset.Halls[i];
            int filled = _result.Assignments.Count(a => string.Equals(a.HallName, h.Name, StringComparison.OrdinalIgnoreCase));
            _hallCombo.Items.Add($"{h.DisplayTitle} ({filled}/{h.ActiveCapacity})");
            _previewHallCombo.Items.Add($"{h.DisplayTitle} [{h.ColumnPatternText}]");
        }
        if (_dataset.Halls.Count > 0)
        {
            _selectedHallIdx = Math.Clamp(_selectedHallIdx, 0, _dataset.Halls.Count - 1);
            _hallCombo.SelectedIndex = _selectedHallIdx;
            _previewHallCombo.SelectedIndex = _selectedHallIdx;
        }

        _previewClassCombo.Items.Clear();
        var classes = _result.GetDistinctClasses();
        if (classes.Count == 0)
        {
            classes = _dataset.Students
                .Select(s => s.ClassName)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(ExamSeatingSolver.ExtractGradeLevel)
                .ThenBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        int clsSel = 0;
        for (int i = 0; i < classes.Count; i++)
        {
            var cls = classes[i];
            int cnt = _result.Assignments.Count(a => string.Equals(a.Student.ClassName, cls, StringComparison.OrdinalIgnoreCase));
            _previewClassCombo.Items.Add(new ComboBoxItem { Content = $"{cls} ({cnt} öğrenci)", Tag = cls });
            if (string.Equals(cls, _selectedPreviewClass, StringComparison.OrdinalIgnoreCase)) clsSel = i;
        }
        if (classes.Count > 0)
        {
            _previewClassCombo.SelectedIndex = clsSel;
            _selectedPreviewClass = classes[clsSel];
        }
        else
        {
            _selectedPreviewClass = string.Empty;
        }

        _suppressUiEvents = false;
    }

    private void RebuildSeatGrid()
    {
        _seatColumnsHost.Children.Clear();

        if (_dataset.Halls.Count == 0)
        {
            _frontBoardText.Text = "DERSLİK TANIMLI DEĞİL";
            return;
        }
        var hall = _dataset.Halls[Math.Clamp(_selectedHallIdx, 0, _dataset.Halls.Count - 1)];
        _frontBoardText.Text = string.IsNullOrWhiteSpace(hall.TeacherName)
            ? $"{hall.Name.ToUpper(CultureInfo.GetCultureInfo("tr-TR"))} — TAHTA VE ÖĞRETMEN MASASI (ÖN TARAF)"
            : $"{hall.Name.ToUpper(CultureInfo.GetCultureInfo("tr-TR"))} • {hall.TeacherName.ToUpper(CultureInfo.GetCultureInfo("tr-TR"))} (ÖN TARAF)";

        var colRows = hall.EffectiveColumnRows;
        int spd = hall.EffectiveSeatsPerDesk;

        var map = new Dictionary<(int Col, int Row, int SeatIdx), ExamSeatAssignment>();
        foreach (var a in _result.Assignments.Where(a => string.Equals(a.HallName, hall.Name, StringComparison.OrdinalIgnoreCase)))
            map.TryAdd((a.Col, a.Row, a.SeatIndex), a);

        for (int c = 0; c < colRows.Count; c++)
        {
            int colIdx = c;
            var colStack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top };

            var colHeader = new Border
            {
                Padding = new Thickness(10, 5),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = $"{c + 1}. Sütun ({colRows[c]} sıra)",
                    FontWeight = FontWeight.Bold,
                    FontSize = 11.5,
                    HorizontalAlignment = HorizontalAlignment.Center
                }.Also(tb => tb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("PrimaryTextBrush").ToBinding())
            };
            colHeader[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceElevatedBrush").ToBinding();
            colHeader[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();
            colStack.Children.Add(colHeader);

            for (int r = 0; r < colRows[c]; r++)
            {
                int rowIdx = r;
                var deskRowPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };

                for (int s = 0; s < spd; s++)
                {
                    int seatIdx = s;
                    bool isDisabled = hall.IsSeatDisabled(colIdx, rowIdx, seatIdx);
                    bool isSel = _pendingSeat == (colIdx, rowIdx, seatIdx);

                    var seatBtn = new Button
                    {
                        Width = spd == 2 ? 148 : 178,
                        Height = 78,
                        Padding = new Thickness(8, 5),
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        CornerRadius = new CornerRadius(8),
                        BorderThickness = new Thickness(isSel ? 2.5 : 1)
                    };

                    Control content;
                    if (isDisabled)
                    {
                        seatBtn[!BackgroundProperty] = this.GetResourceObservable("CellClosedBgBrush").ToBinding();
                        seatBtn[!BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();
                        var banIcon = AppIcons.Create(AppIconKey.Ban, 13);
                        banIcon[!VectorIcon.IconBrushProperty] = this.GetResourceObservable("CellClosedFgBrush").ToBinding();
                        content = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 5,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                banIcon,
                                new TextBlock
                                {
                                    Text = "Pasif Sıra",
                                    FontSize = 11,
                                    FontWeight = FontWeight.SemiBold
                                }.Also(tb => tb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("CellClosedFgBrush").ToBinding())
                            }
                        };
                    }
                    else if (map.TryGetValue((colIdx, rowIdx, seatIdx), out var assign))
                    {
                        var (bgHex, accHex) = TimetableCourse.ResolveSubjectColors(assign.Student.ClassName, null);
                        var adapted = ThemeManager.AdaptSubjectColors(bgHex, accHex);
                        seatBtn.Background = new SolidColorBrush(adapted.Background);
                        if (isSel)
                            seatBtn[!BorderBrushProperty] = this.GetResourceObservable("AccentBrush").ToBinding();
                        else
                            seatBtn.BorderBrush = new SolidColorBrush(adapted.Border);

                        string rowMeta = spd == 2
                            ? $"Sıra {rowIdx + 1} • {(seatIdx == 0 ? "Sol" : "Sağ")}"
                            : $"Sıra {rowIdx + 1}";

                        content = new StackPanel
                        {
                            Spacing = 2,
                            Children =
                            {
                                new DockPanel
                                {
                                    Children =
                                    {
                                        new TextBlock { Text = $"No: {assign.Student.Number}", FontSize = 10, Foreground = new SolidColorBrush(adapted.SubtitleForeground) }.Also(t => DockPanel.SetDock(t, Dock.Right)),
                                        new TextBlock { Text = $"#{assign.SeatNumber} • {assign.Student.ClassName}", FontWeight = FontWeight.Bold, FontSize = 11, Foreground = new SolidColorBrush(adapted.Accent) }
                                    }
                                },
                                new TextBlock
                                {
                                    Text = assign.Student.Name,
                                    FontWeight = FontWeight.Bold,
                                    FontSize = 12,
                                    Foreground = new SolidColorBrush(adapted.TitleForeground),
                                    TextTrimming = TextTrimming.CharacterEllipsis
                                },
                                new TextBlock
                                {
                                    Text = rowMeta,
                                    FontSize = 10,
                                    Foreground = new SolidColorBrush(adapted.SubtitleForeground)
                                }
                            }
                        };
                    }
                    else
                    {
                        seatBtn[!BackgroundProperty] = this.GetResourceObservable("CellAltBgBrush").ToBinding();
                        seatBtn[!BorderBrushProperty] = this.GetResourceObservable(isSel ? "AccentBrush" : "CellBorderBrush").ToBinding();
                        string emptyTxt = spd == 2 ? (seatIdx == 0 ? $"Sıra {rowIdx + 1} (Sol - Boş)" : $"Sıra {rowIdx + 1} (Sağ - Boş)") : $"Sıra {rowIdx + 1} (Boş)";
                        content = new TextBlock
                        {
                            Text = emptyTxt,
                            FontSize = 10.5,
                            Classes = { "muted" },
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                    }

                    seatBtn.Content = content;
                    seatBtn.Click += (_, _) => HandleSeatClick(hall, colIdx, rowIdx, seatIdx);
                    deskRowPanel.Children.Add(seatBtn);
                }

                if (spd == 2)
                {
                    var deskContainer = new Border
                    {
                        Padding = new Thickness(4),
                        CornerRadius = new CornerRadius(10),
                        BorderThickness = new Thickness(1),
                        Child = deskRowPanel
                    };
                    deskContainer[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();
                    deskContainer[!Border.BackgroundProperty] = this.GetResourceObservable("SurfaceAltBrush").ToBinding();
                    colStack.Children.Add(deskContainer);
                }
                else
                {
                    colStack.Children.Add(deskRowPanel);
                }
            }

            _seatColumnsHost.Children.Add(colStack);
        }
    }

    private void HandleSeatClick(ExamHall hall, int col, int row, int seatIdx)
    {
        if (_editDisabledSeatsMode)
        {
            bool nowDisabled = hall.ToggleSeatDisabled(col, row, seatIdx);
            if (nowDisabled)
            {
                _result.Assignments.RemoveAll(a =>
                    string.Equals(a.HallName, hall.Name, StringComparison.OrdinalIgnoreCase) &&
                    a.Col == col && a.Row == row && a.SeatIndex == seatIdx);
            }
            UpdateCapacityBadge();
            RebuildHallsList();
            RefreshHallAndClassDropdowns();
            RebuildSeatGrid();
            RefreshLivePreviewBitmap();
            SetStatusBanner($"{hall.DisplayTitle} • {hall.FormatDeskLabel(col, row, seatIdx)} {(nowDisabled ? "pasif yapıldı" : "aktif yapıldı")}. Yeni dağıtım için \"Kelebek Dağıtımı Yap\" butonuna basın.", true);
            return;
        }

        if (hall.IsSeatDisabled(col, row, seatIdx))
        {
            SetStatusBanner("Pasif koltuğa öğrenci yerleştirilemez.", false);
            return;
        }

        if (_pendingSeat is null)
        {
            _pendingSeat = (col, row, seatIdx);
            UpdateMapModeHint();
            RebuildSeatGrid();
            return;
        }
        var (c1, r1, s1) = _pendingSeat.Value;
        _pendingSeat = null;
        UpdateMapModeHint();
        if (c1 == col && r1 == row && s1 == seatIdx)
        {
            RebuildSeatGrid();
            return;
        }

        bool ok = ExamSeatingSolver.TrySwapSeats(_result, hall.Name, r1, c1, s1, row, col, seatIdx, hall, out var msg);
        SetStatusBanner(msg, ok);
        RebuildSeatGrid();
        RefreshLivePreviewBitmap();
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
        int baseW = _previewClassRoutingMode ? 680 : 960;
        int renderW = (int)Math.Clamp(Math.Round(baseW * _previewZoom), 400, 1600);
        _previewZoomLabel.Text = $"{(int)Math.Round(_previewZoom * 100)}%";

        using var sk = _previewClassRoutingMode
            ? OfficialDocumentPdfRenderer.RenderExamClassRoutingPreviewBitmap(profile, _dataset, _result, _selectedPreviewClass, renderW)
            : OfficialDocumentPdfRenderer.RenderExamHallPreviewBitmap(profile, _dataset, _result, _selectedHallIdx, false, renderW);

        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var old = _previewBitmap;
        _previewBitmap = nextBmp;
        _previewImage.Source = nextBmp;
        _previewImage.Width = renderW;
        old?.Dispose();
    }

    private void UpdateCapacityBadge()
    {
        int totalCap = _dataset.Halls.Sum(h => h.ActiveCapacity);
        int stCount = _dataset.Students.Count;
        _capacityBadge.Text = $"Öğrenci: {stCount}  /  Kapasite: {totalCap} ({_dataset.Halls.Count} derslik)";
        _capacityBadge[!TextBlock.ForegroundProperty] = this.GetResourceObservable(stCount > totalCap ? "DangerBrush" : "SuccessBrush").ToBinding();
    }

    private async Task RunSolveAsync()
    {
        if (_isSolving || _disposed) return;
        _isSolving = true;
        _busyOverlay.IsVisible = true;
        _solveLoader.IsActive = true;
        try
        {
            _pendingSeat = null;
            UpdateMapModeHint();
            var halls = _dataset.Halls.ToList();
            var students = _dataset.Students.ToList();
            int seed = Environment.TickCount;

            var minDelay = Task.Delay(240);
            var solveTask = Task.Run(() => ExamSeatingSolver.Solve(halls, students, seed));
            await Task.WhenAll(solveTask, minDelay);
            if (_disposed) return;

            _result = solveTask.Result;
            ApplyResultUi();
        }
        finally
        {
            _isSolving = false;
            _solveLoader.IsActive = false;
            _busyOverlay.IsVisible = false;
        }
    }

    private void RunSolve()
    {
        _pendingSeat = null;
        UpdateMapModeHint();
        _result = ExamSeatingSolver.Solve(_dataset.Halls, _dataset.Students, Environment.TickCount);
        ApplyResultUi();
    }

    private void ApplyResultUi()
    {
        SetStatusBanner(_result.Message, _result.Success && _result.AdjacentConflicts == 0);
        RefreshHallAndClassDropdowns();
        RebuildSeatGrid();
        RefreshLivePreviewBitmap();
    }

    private void SetStatusBanner(string msg, bool ok) =>
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, msg, ok ? StatusBannerKind.Success : StatusBannerKind.Error, _statusIcon);

    // ─── Bulk / CRUD Helpers ───

    private void GenerateBulkHalls()
    {
        string prefix = string.IsNullOrWhiteSpace(_bulkPrefixBox.Text) ? "Derslik" : _bulkPrefixBox.Text.Trim();
        int count = (int)(_bulkCountUp.Value ?? 3);
        var pattern = ExamHall.ParseColumnPattern(_bulkPatternBox.Text);
        if (pattern.Count == 0) pattern = new List<int> { 5, 4, 5 };
        int spd = (_bulkSeatTypeCombo.SelectedItem as ComboBoxItem)?.Tag is int s ? s : 2;

        int startNum = _dataset.Halls.Count + 1;
        for (int i = 0; i < count; i++)
        {
            _dataset.Halls.Add(new ExamHall
            {
                Name = $"{prefix} {startNum + i}",
                ColumnRowCounts = new List<int>(pattern),
                Cols = pattern.Count,
                Rows = pattern.Max(),
                SeatsPerDesk = spd
            });
        }
        SyncAllFromDataset();
    }

    private void AddSingleHall()
    {
        var pattern = ExamHall.ParseColumnPattern(_bulkPatternBox.Text);
        if (pattern.Count == 0) pattern = new List<int> { 5, 4, 5 };
        int spd = (_bulkSeatTypeCombo.SelectedItem as ComboBoxItem)?.Tag is int s ? s : 2;
        _dataset.Halls.Add(new ExamHall
        {
            Name = $"Derslik {_dataset.Halls.Count + 1}",
            ColumnRowCounts = new List<int>(pattern),
            Cols = pattern.Count,
            Rows = pattern.Max(),
            SeatsPerDesk = spd
        });
        SyncAllFromDataset();
    }

    private async Task ClearAllHallsAsync()
    {
        if (_dataset.Halls.Count == 0) return;
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Derslikleri Temizle",
                $"Tanımlı {_dataset.Halls.Count} dersliğin tamamını silmek istiyor musunuz?",
                "Tümünü Sil", "İptal");
            if (choice != "Tümünü Sil") return;
        }
        _dataset.Halls.Clear();
        SyncAllFromDataset();
    }

    private async Task ClearStudentsAsync()
    {
        if (_dataset.Students.Count == 0) return;
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            var choice = await UiHelpers.ShowChoiceAsync(owner, "Öğrenci Listesini Temizle",
                $"Listede {_dataset.Students.Count} öğrenci bulunuyor. Tamamını silmek istiyor musunuz?",
                "Listeyi Temizle", "İptal");
            if (choice != "Listeyi Temizle") return;
        }
        _dataset.Students.Clear();
        SyncAllFromDataset();
    }

    private async Task ImportHallsFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Sınıf Düzen Listesi İçe Aktar (PDF / Excel / CSV / TXT)",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;

        try
        {
            SetStatusBanner("Sınıf düzen listesi okunuyor...", true);
            var pathList = paths.ToList();
            var (imported, warnings) = await Task.Run(() =>
            {
                var list = new List<ExamHall>();
                var warn = new List<string>();
                foreach (var path in pathList)
                {
                    if (ExamSeatingSolver.ImportHallsFromFile(path, out var parsed, out var err))
                        list.AddRange(parsed);
                    else if (!string.IsNullOrWhiteSpace(err))
                        warn.Add($"{Path.GetFileName(path)}: {err}");
                }
                return (list, warn);
            });
            if (_disposed) return;

            await ConfirmAndApplyImportedHallsAsync(imported, warnings);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task BulkPasteHallsAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        try
        {
            var raw = await UiHelpers.PromptTextAsync(
                w,
                "Sınıf Düzen Listesi Yapıştır",
                "Her satırda: Derslik Adı ; Öğretmen Adı ; Sütun Düzeni (5-4-5) ; Tekli/Çiftli biçiminde yapıştırın:",
                "101 Matematik ; Mehmet Demir ; 5-4-5 ; Çiftli\n102 Fizik ; Burak Kaya ; 4-4-4 ; Tekli",
                multiline: true);
            if (string.IsNullOrWhiteSpace(raw) || _disposed) return;
            var parsed = ExamSeatingSolver.ParseHallsFromBulkText(raw);
            await ConfirmAndApplyImportedHallsAsync(parsed, new List<string>());
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w2)
                await UiHelpers.ShowInfoAsync(w2, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task ConfirmAndApplyImportedHallsAsync(List<ExamHall> parsed, List<string> warnings)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (parsed.Count == 0)
        {
            if (owner is not null)
            {
                string msg = warnings.Count > 0
                    ? string.Join("\n", warnings)
                    : "Dosyadan veya metinden geçerli sınıf düzeni satırı algılanamadı.";
                await UiHelpers.ShowInfoAsync(owner, "Derslik Algılanamadı", msg);
            }
            return;
        }

        int totalCap = parsed.Sum(h => h.ActiveCapacity);
        var previewLines = parsed.Select(h => $"{h.DisplayTitle} • {h.LayoutSummary}").ToList();
        string summary = $"{parsed.Count} öğretmen dersliği algılandı (Toplam {totalCap} koltuk).";

        ImportPreviewAction action = ImportPreviewAction.Replace;
        if (owner is not null)
        {
            var res = await ImportPreviewDialog.ShowAsync(
                owner,
                "Sınıf Düzen Listesi İçe Aktarma Önizleme",
                summary,
                previewLines);
            action = res.Action;
        }
        if (action == ImportPreviewAction.Cancel) return;

        if (action == ImportPreviewAction.Replace)
        {
            _dataset.Halls.Clear();
            _dataset.Halls.AddRange(parsed);
        }
        else
        {
            _dataset.Halls.AddRange(parsed);
        }

        SyncAllFromDataset();
        SetStatusBanner($"{parsed.Count} öğretmen dersliği ({totalCap} koltuk) içe aktarıldı.", true);
    }

    private void AddSingleStudent()
    {
        var name = _addNameBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            SetStatusBanner("Lütfen eklenecek öğrencinin adını soyadını yazın.", false);
            _addNameBox.Focus();
            return;
        }
        var cls = string.IsNullOrWhiteSpace(_addClsBox.Text) ? "9-A" : _addClsBox.Text.Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR"));
        _dataset.Students.Add(new ExamStudent
        {
            Number = _addNoBox.Text?.Trim() ?? string.Empty,
            Name = name,
            ClassName = cls,
            GradeLevel = ExamSeatingSolver.ExtractGradeLevel(cls)
        });
        _addNoBox.Text = string.Empty;
        _addNameBox.Text = string.Empty;
        SyncAllFromDataset();
    }

    private async Task ImportStudentsFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Sınıf / Öğrenci Listesi İçe Aktar (PDF / Excel / CSV / TXT)",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;

        try
        {
            SetStatusBanner("Dosyalar okunuyor...", true);
            var pathList = paths.ToList();
            var (imported, warnings) = await Task.Run(() =>
            {
                var list = new List<ExamStudent>();
                var warn = new List<string>();
                foreach (var path in pathList)
                {
                    var rows = TabularImportHelper.ReadRowsFromFile(path, out var err);
                    if (!string.IsNullOrWhiteSpace(err)) warn.Add($"{Path.GetFileName(path)}: {err}");
                    SchoolListImportParser.TryExtractClassFromFileName(path, out var fnClass);
                    var parsed = SchoolListImportParser.ParseStudents(rows, string.IsNullOrWhiteSpace(fnClass) ? null : fnClass);
                    list.AddRange(parsed);
                }
                return (list, warn);
            });
            if (_disposed) return;

            await ConfirmAndApplyImportedStudentsAsync(imported, warnings);
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task BulkPasteStudentsAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window w) return;
        try
        {
            var raw = await UiHelpers.PromptTextAsync(w, "Toplu Öğrenci Yapıştır",
                "Her satırda: Şube ; No ; Ad Soyad  (veya e-Okul metni) biçiminde yapıştırın:", "", multiline: true);
            if (string.IsNullOrWhiteSpace(raw) || _disposed) return;
            var parsed = ExamSeatingSolver.ParseStudentsFromBulkText(raw);
            await ConfirmAndApplyImportedStudentsAsync(parsed, new List<string>());
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w2)
                await UiHelpers.ShowInfoAsync(w2, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task ConfirmAndApplyImportedStudentsAsync(List<ExamStudent> parsed, List<string> warnings)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (parsed.Count == 0)
        {
            if (owner is not null)
            {
                string msg = warnings.Count > 0
                    ? string.Join("\n", warnings)
                    : "Dosyadan veya metinden geçerli öğrenci satırı algılanamadı.";
                await UiHelpers.ShowInfoAsync(owner, "Öğrenci Algılanamadı", msg);
            }
            return;
        }

        var trIgnore = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), true);
        var classSummary = parsed
            .GroupBy(s => s.ClassName, trIgnore)
            .OrderBy(g => g.Key, trIgnore)
            .Select(g => $"{g.Key} ({g.Count()})")
            .ToList();
        bool hasGenericClass = parsed.Any(s => trIgnore.Equals(s.ClassName, "Genel"));

        var previewLines = parsed
            .Select(s => $"{s.ClassName} • No: {s.Number} • {s.Name}")
            .ToList();

        var summary = $"{parsed.Count} öğrenci algılandı ({classSummary.Count} şube: {string.Join(", ", classSummary.Take(10))}{(classSummary.Count > 10 ? "..." : "")}).";

        ImportPreviewAction action = ImportPreviewAction.Append;
        string? defaultClsOverride = null;
        if (owner is not null)
        {
            var res = await ImportPreviewDialog.ShowAsync(
                owner,
                "Öğrenci Listesi İçe Aktarma Önizleme",
                summary,
                previewLines,
                showDefaultClassInput: hasGenericClass,
                defaultClassInitial: "9-A");
            action = res.Action;
            defaultClsOverride = res.DefaultClassOverride;
        }
        if (action == ImportPreviewAction.Cancel) return;

        if (!string.IsNullOrWhiteSpace(defaultClsOverride))
        {
            var norm = SchoolListImportParser.TryNormalizeClassToken(defaultClsOverride, out var nc)
                ? nc
                : defaultClsOverride.Trim().ToUpper(CultureInfo.GetCultureInfo("tr-TR"));
            foreach (var st in parsed)
            {
                if (trIgnore.Equals(st.ClassName, "Genel"))
                {
                    st.ClassName = norm;
                    st.GradeLevel = ExamSeatingSolver.ExtractGradeLevel(norm);
                }
            }
        }

        if (action == ImportPreviewAction.Replace)
        {
            _dataset.Students.Clear();
            _dataset.Students.AddRange(parsed);
        }
        else
        {
            var existing = _dataset.Students
                .Select(s => $"{s.ClassName}|{s.Number}|{s.Name}")
                .ToHashSet(trIgnore);
            foreach (var st in parsed)
            {
                if (existing.Add($"{st.ClassName}|{st.Number}|{st.Name}"))
                    _dataset.Students.Add(st);
            }
        }

        SyncAllFromDataset();
        SetStatusBanner($"{parsed.Count} öğrenci içe aktarıldı. Kelebek dağıtımını başlatabilirsiniz.", true);
    }

    private static readonly string[] SinavProjPatterns = { "*.sinavproj" };

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Sınav Projesi Aç", ("Kelebek Sınav Projesi", SinavProjPatterns));
        if (string.IsNullOrEmpty(path)) return;
        var res = await Task.Run(() => (Ok: ExamSeatingDataset.LoadFromFile(path, out var loaded, out var err), Loaded: loaded, Err: err));
        if (res.Ok)
        {
            _dataset = res.Loaded;
            SyncAllFromDataset();
            await RunSolveAsync();
        }
        else if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, "Açma Hatası", res.Err);
        }
    }

    private async Task SaveProjectAsync()
    {
        var path = await UiHelpers.PickSaveFileAsync(this, "Sınav Projesi Kaydet", "KelebekSinav.sinavproj", "sinavproj", "Kelebek Sınav Projesi", "*.sinavproj");
        if (string.IsNullOrEmpty(path)) return;
        var ds = _dataset;
        var res = await Task.Run(() => (Ok: ExamSeatingDataset.SaveToFile(ds, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Kaydedildi" : "Hata", res.Ok ? $"Proje kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportTeacherPlansPdfAsync()
    {
        if (_result.Assignments.Count == 0) await RunSolveAsync();
        var path = await UiHelpers.PickSaveFileAsync(this, "Öğretmen Sınıf Düzenleri PDF İndir", "OgretmenSinifDuzenleri.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var profile = SchoolProfileStore.Load();
        var ds = _dataset;
        var resObj = _result;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportTeacherClassroomPlansPdf(profile, ds, resObj, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Öğretmenlere verilecek sınıf düzenleri PDF kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportClassRoutingPdfAsync()
    {
        if (_result.Assignments.Count == 0) await RunSolveAsync();
        var path = await UiHelpers.PickSaveFileAsync(this, "Şube Yönlendirme Listeleri PDF İndir", "SubeOgrenciYonlendirmeListeleri.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var profile = SchoolProfileStore.Load();
        var ds = _dataset;
        var resObj = _result;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportClassRoutingListsPdf(profile, ds, resObj, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Şubelere verilecek öğrenci yönlendirme listeleri PDF kaydedildi:\n{path}" : res.Err);
        }
    }

    private static StackPanel MakeLabeled(string label, Control ctrl) =>
        UiHelpers.MakeLabeled(label, ctrl).Also(p => p.Margin = new Thickness(0, 0, 12, 6));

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
