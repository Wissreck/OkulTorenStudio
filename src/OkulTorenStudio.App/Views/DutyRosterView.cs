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
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class DutyRosterView : UserControl, IDisposable
{
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
    private static readonly string[] DayShorts = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };
    private static readonly string[] NobetProjPatterns = { "*.nobetproj" };

    private DutyRosterDataset _dataset;
    private DutyRosterResult _result = new();
    private (int Day, string Loc)? _pendingCell;
    private string _teacherSearch = string.Empty;
    private double _previewZoom = 1.0;
    private bool _suppressUiEvents;
    private bool _isSolving;
    private bool _previewDirty;
    private bool _disposed;
    private readonly TabControl _tabs = new() { Margin = new Thickness(0, 4, 0, 0) };

    private readonly Border _busyOverlay;
    private readonly HarmonicDotLoader _solveLoader;

    // Status Banner
    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;

    // Tab 0: Teachers & Availability
    private readonly TextBox _teacherSearchBox = new() { Watermark = "Öğretmen veya branş ara...", Width = 210 };
    private readonly StackPanel _teachersHost = new() { Spacing = 8 };

    // Tab 1: Locations & Settings
    private readonly TextBox _titleBox = new() { MinWidth = 260 };
    private readonly TextBox _dateBox = new() { Width = 130 };
    private readonly NumericUpDown _daysUpDown = new() { Minimum = 1, Maximum = 7, Value = 5, Width = 104, FormatString = "0" };
    private readonly TextBox _newLocBox = new() { Watermark = "Nöbet bölgesi adı (ör. Kütüphane)", Width = 220 };
    private readonly StackPanel _locationsHost = new() { Spacing = 6 };

    // Tab 2: Weekly Matrix
    private readonly TextBlock _matrixHintText = new()
    {
        Text = "İki nöbet kutusuna sırayla tıklayarak öğretmenlerin gün/yer görevlerini değiştirebilirsiniz (Kapalı günler korunur).",
        Classes = { "muted" },
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Border _swapCancelBar;
    private readonly TextBlock _swapCancelText = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid _matrixGrid = new();

    // Tab 3: Live A4 Preview
    private readonly TextBlock _previewZoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44, TextAlignment = TextAlignment.Center };
    private readonly Image _previewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public DutyRosterView()
    {
        _dataset = DutyRosterDataset.CreateSample();
        (_busyOverlay, _solveLoader, _) = UiHelpers.CreateBusyOverlay("Nöbet çizelgesi dağıtılıyor...");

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
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Aç (.nobetproj)...", () => _ = OpenProjectAsync(), AppIconKey.FolderOpen));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Kaydet (.nobetproj)...", () => _ = SaveProjectAsync(), AppIconKey.Save));
        fileFlyout.Items.Add(new Separator());
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Örnek Okul Nöbet Verisi Yükle", () =>
        {
            _dataset = DutyRosterDataset.CreateSample();
            SyncAllFromDataset();
            RunSolve();
        }, AppIconKey.School));

        var exportFlyout = new MenuFlyout();
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("PDF Belgesi İndir...", () => _ = ExportPdfAsync(), AppIconKey.FileText));
        exportFlyout.Items.Add(UiHelpers.MakeMenuItem("Word Belgesi (.docx) İndir...", () => _ = ExportDocxAsync(), AppIconKey.Download));

        var headerIcon = AppIcons.Create(AppIconKey.DutyRoster, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Nöbet Çizelgesi", Classes = { "h2" }, FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                UiHelpers.MakeDropdownButton(AppIconKey.FolderOpen, "Dosya", fileFlyout, tooltip: "Nöbet projesi aç/kaydet veya örnek veri yükle")
            }
        };

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Play, "Adaletli Nöbet Dağıt", "primary", () => _ = RunSolveAsync(), "Kapalı gün kısıtlarına göre adaletli dağıtım yap", 14),
                UiHelpers.MakeDropdownButton(AppIconKey.Export, "Dışa Aktar", exportFlyout, tooltip: "PDF veya Word olarak dışa aktar")
            }
        };

        var topBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        (_statusBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner();
        _statusBanner.Margin = new Thickness(0, 6, 0, 0);
        Grid.SetRow(_statusBanner, 1);
        root.Children.Add(_statusBanner);

        // Standardized 4-Step Tabs
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Users, "1. Öğretmenler"), Content = BuildTeachersTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.MapPin, "2. Bölgeler & Ayarlar"), Content = BuildLocationsSettingsTab() });
        _tabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Calendar, "3. Nöbet Matrisi"), Content = BuildMatrixTab() });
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
            if (e.Key == Key.Escape && _pendingCell is not null)
            {
                CancelPendingSwap();
                e.Handled = true;
            }
        };

        SyncAllFromDataset();
        RunSolve();
    }

    public void SelectTab(int index)
    {
        if (index >= 0 && index < _tabs.ItemCount)
            _tabs.SelectedIndex = index;
    }

    private void CancelPendingSwap()
    {
        _pendingCell = null;
        UpdateSwapCancelBar();
        RebuildMatrixGrid();
    }

    private void UpdateSwapCancelBar()
    {
        bool active = _pendingCell is not null;
        _swapCancelBar.IsVisible = active;
        _matrixHintText.IsVisible = !active;
        if (_pendingCell is { } pc)
            _swapCancelText.Text = $"Seçili: {DayShorts[pc.Day % DayShorts.Length]} • {pc.Loc} — Hedef kutuya tıklayın";
    }

    // ─── Tab 0: Teachers, Search, In-Place Day Toggles & Load Bars ───

    private Control BuildTeachersTab()
    {
        _teacherSearchBox.TextChanged += (_, _) =>
        {
            _teacherSearch = _teacherSearchBox.Text?.Trim() ?? string.Empty;
            RebuildTeachersList();
        };

        var toolbar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    _teacherSearchBox,
                    new TextBlock { Text = "Kırmızı = Nöbete Kapalı Gün", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }),
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeIconButton(AppIconKey.Upload, "PDF / Excel Al", "compact", () => _ = ImportTeachersFromFileAsync(), iconSize: 13),
                    UiHelpers.MakeIconButton(AppIconKey.Copy, "Liste Yapıştır", "compact", () => _ = BulkPasteTeachersAsync(), iconSize: 13),
                    UiHelpers.MakeButton("Tüm Günleri Aç", "compact", OpenAllTeacherDays),
                    UiHelpers.MakeIconButton(AppIconKey.Plus, "Yeni Öğretmen", "primary compact", AddNewTeacher, iconSize: 13)))
        };

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            Content = _teachersHost
        };

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(toolbar, 0);
        Grid.SetRow(scroll, 1);
        grid.Children.Add(toolbar);
        grid.Children.Add(scroll);
        return grid;
    }

    // ─── Tab 1: Locations & Settings ───

    private Control BuildLocationsSettingsTab()
    {
        _titleBox.TextChanged += (_, _) => { if (!_suppressUiEvents && _titleBox.Text is not null) _dataset.Title = _titleBox.Text.Trim(); };
        _titleBox.LostFocus += (_, _) => _dataset.Title = _titleBox.Text?.Trim() ?? _dataset.Title;
        _dateBox.LostFocus += (_, _) => _dataset.EffectiveDate = _dateBox.Text?.Trim() ?? _dataset.EffectiveDate;
        _daysUpDown.ValueChanged += (_, _) =>
        {
            if (_suppressUiEvents || !_daysUpDown.Value.HasValue) return;
            _dataset.NumDays = (int)_daysUpDown.Value.Value;
            RebuildTeachersList();
            RebuildMatrixGrid();
        };
        _newLocBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                AddNewLocation();
                e.Handled = true;
            }
        };

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Nöbet Çizelgesi Ayarları", Classes = { "sectionTitle" } },
                            new WrapPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Children =
                                {
                                    MakeLabeled("Çizelge Başlığı:", _titleBox),
                                    MakeLabeled("Yürürlük Tarihi:", _dateBox),
                                    MakeLabeled("Haftalık Gün Sayısı:", _daysUpDown)
                                }
                            }
                        }
                    }),
                    UiHelpers.CreateCard(new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Okul Nöbet Bölgeleri / Katları", Classes = { "sectionTitle" } },
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Children =
                                {
                                    _newLocBox,
                                    UiHelpers.MakeIconButton(AppIconKey.Plus, "Bölge Ekle", "primary", AddNewLocation, iconSize: 13)
                                }
                            },
                            _locationsHost
                        }
                    })
                }
            }
        };
    }

    // ─── Tab 2: Weekly Interactive Matrix ───

    private Control BuildMatrixTab()
    {
        var bar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = new Grid
            {
                Children = { _matrixHintText, _swapCancelBar }
            }
        };

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _matrixGrid
        };
        UiHelpers.BindViewportMinWidth(scroll, _matrixGrid);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(bar, 0);
        Grid.SetRow(scroll, 1);
        grid.Children.Add(bar);
        grid.Children.Add(scroll);
        return grid;
    }

    // ─── Tab 3: Live A4 Preview ───

    private Control BuildLivePreviewTab()
    {
        var topBar = new Border
        {
            Classes = { "toolbar" },
            Padding = new Thickness(10, 6),
            Child = UiHelpers.CreateResponsiveBar(
                new TextBlock { Text = "Nöbet Çizelgesi A4 Önizleme", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center },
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

    // ─── Sync & Refresh ───

    private void SyncAllFromDataset()
    {
        _suppressUiEvents = true;
        _titleBox.Text = _dataset.Title;
        _dateBox.Text = _dataset.EffectiveDate;
        _daysUpDown.Value = Math.Clamp(_dataset.NumDays, 1, 7);
        _suppressUiEvents = false;

        RebuildTeachersList();
        RebuildLocationsList();
        RebuildMatrixGrid();
    }

    private void ApplyDayButtonState(Button btn, VectorIcon icon, bool isClosed)
    {
        icon.IconKey = isClosed ? AppIconKey.Close : AppIconKey.Check;
        btn[!BackgroundProperty] = this.GetResourceObservable(isClosed ? "CellClosedBgBrush" : "CellOpenBgBrush").ToBinding();
        btn[!BorderBrushProperty] = this.GetResourceObservable(isClosed ? "DangerBrush" : "SuccessBrush").ToBinding();
        btn[!ForegroundProperty] = this.GetResourceObservable(isClosed ? "CellClosedFgBrush" : "CellOpenFgBrush").ToBinding();
        ToolTip.SetTip(btn, isClosed ? "Nöbete Kapalı (Tıklayarak aç)" : "Nöbete Açık (Tıklayarak kapat)");
    }

    private void ApplyFairnessState(ProgressBar bar, TextBlock label, int assignedCount, int targetCount)
    {
        int safeTarget = Math.Max(1, targetCount);
        bar.Maximum = safeTarget;
        bar.Value = assignedCount;
        string fgKey = assignedCount == safeTarget
            ? "SuccessBrush"
            : (assignedCount == 0 ? "MutedTextBrush" : "WarningBrush");
        bar[!ProgressBar.ForegroundProperty] = this.GetResourceObservable(fgKey).ToBinding();
        label.Text = $"Atanan: {assignedCount} / {safeTarget}";
    }

    private void RebuildTeachersList()
    {
        _teachersHost.Children.Clear();
        int days = Math.Clamp(_dataset.NumDays, 1, 7);

        foreach (var t in _dataset.Teachers)
        {
            if (!string.IsNullOrWhiteSpace(_teacherSearch) &&
                !t.Name.Contains(_teacherSearch, StringComparison.OrdinalIgnoreCase) &&
                !t.Branch.Contains(_teacherSearch, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var captured = t;
            int assignedCount = _result.Assignments.Count(a => a.TeacherId == t.Id);

            var nameTb = new TextBox { Text = t.Name, Width = 170, FontWeight = FontWeight.SemiBold };
            nameTb.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(nameTb.Text)) captured.Name = nameTb.Text.Trim(); };
            nameTb.LostFocus += (_, _) => { if (!string.IsNullOrWhiteSpace(nameTb.Text)) captured.Name = nameTb.Text.Trim(); };

            var branchTb = new TextBox { Text = t.Branch, Width = 128, Watermark = "Branş" };
            branchTb.TextChanged += (_, _) => captured.Branch = branchTb.Text?.Trim() ?? string.Empty;
            branchTb.LostFocus += (_, _) => captured.Branch = branchTb.Text?.Trim() ?? string.Empty;

            var bar = new ProgressBar { Minimum = 0, Width = 86, Height = 10 };
            var fairnessLabel = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            ApplyFairnessState(bar, fairnessLabel, assignedCount, Math.Max(1, captured.WeeklyDuties));

            var fairnessStack = new StackPanel
            {
                Spacing = 3,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { fairnessLabel, bar }
            };

            var maxUp = new NumericUpDown { Minimum = 1, Maximum = 6, Value = Math.Clamp(t.WeeklyDuties, 1, 6), Width = 100, FormatString = "0" };
            maxUp.ValueChanged += (_, _) =>
            {
                if (!maxUp.Value.HasValue) return;
                captured.WeeklyDuties = (int)maxUp.Value.Value;
                int currentAssigned = _result.Assignments.Count(a => a.TeacherId == captured.Id);
                ApplyFairnessState(bar, fairnessLabel, currentAssigned, Math.Max(1, captured.WeeklyDuties));
            };

            var dayControls = new List<(Button Btn, VectorIcon Icon, int DayIdx)>(days);
            var dayButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                var icon = AppIcons.Create(AppIconKey.Check, 11);
                var dBtn = new Button
                {
                    Padding = new Thickness(7, 4),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            icon,
                            new TextBlock { Text = DayShorts[d], FontSize = 11.5, FontWeight = FontWeight.SemiBold }
                        }
                    }
                };
                ApplyDayButtonState(dBtn, icon, captured.ClosedDays[dayIdx % 7]);
                dBtn.Click += (_, _) =>
                {
                    bool nextClosed = !captured.ClosedDays[dayIdx % 7];
                    captured.ClosedDays[dayIdx % 7] = nextClosed;
                    ApplyDayButtonState(dBtn, icon, nextClosed);
                };
                dayControls.Add((dBtn, icon, dayIdx));
                dayButtons.Children.Add(dBtn);
            }

            var toggleAllBtn = UiHelpers.MakeButton("Tümünü Değiştir", "compact", () =>
            {
                bool anyOpen = Enumerable.Range(0, days).Any(d => !captured.ClosedDays[d % 7]);
                for (int d = 0; d < days; d++)
                    captured.ClosedDays[d % 7] = anyOpen;
                foreach (var (btn, icon, dayIdx) in dayControls)
                    ApplyDayButtonState(btn, icon, anyOpen);
            });

            var row = UiHelpers.MakeWrapRow(8, 4,
                nameTb,
                branchTb,
                new TextBlock { Text = "Haftalık:", Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                maxUp,
                dayButtons,
                toggleAllBtn,
                fairnessStack,
                UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () =>
                {
                    _dataset.Teachers.Remove(captured);
                    RebuildTeachersList();
                }, iconSize: 12));

            _teachersHost.Children.Add(new Border
            {
                Classes = { "card" },
                Padding = new Thickness(10, 8),
                Child = row
            });
        }
    }

    private void RebuildLocationsList()
    {
        _locationsHost.Children.Clear();
        foreach (var loc in _dataset.Locations.ToList())
        {
            var lName = loc;
            var icon = AppIcons.Create(AppIconKey.MapPin, 15);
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
                            _dataset.Locations.Remove(lName);
                            RebuildLocationsList();
                            RebuildMatrixGrid();
                        }, iconSize: 12).Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            VerticalAlignment = VerticalAlignment.Center,
                            Children =
                            {
                                icon,
                                new TextBlock { Text = lName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
                            }
                        }
                    }
                }
            };
            _locationsHost.Children.Add(card);
        }
    }

    private void RebuildMatrixGrid()
    {
        _matrixGrid.Children.Clear();
        _matrixGrid.ColumnDefinitions.Clear();
        _matrixGrid.RowDefinitions.Clear();

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        var branchMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Branch);

        _matrixGrid.ColumnDefinitions.Add(new ColumnDefinition(158, GridUnitType.Pixel));
        for (int d = 0; d < days; d++)
            _matrixGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star) { MinWidth = 165 });

        _matrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int r = 0; r < _dataset.Locations.Count; r++)
            _matrixGrid.RowDefinitions.Add(new RowDefinition(72, GridUnitType.Pixel));

        var corner = new Border
        {
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(7, 0, 0, 0),
            BorderThickness = new Thickness(0, 0, 1, 1),
            Child = new TextBlock { Text = "Nöbet Bölgesi", FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
                .Also(tb => tb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding())
        };
        corner[!Border.BackgroundProperty] = this.GetResourceObservable("TableHeaderBgBrush").ToBinding();
        corner[!Border.BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();
        _matrixGrid.Children.Add(corner);

        for (int d = 0; d < days; d++)
        {
            var hdr = new Border
            {
                Padding = new Thickness(8),
                CornerRadius = d == days - 1 ? new CornerRadius(0, 7, 0, 0) : new CornerRadius(0),
                BorderThickness = new Thickness(0, 0, d == days - 1 ? 0 : 1, 1),
                Child = new TextBlock { Text = DayNames[d % DayNames.Length], FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
                    .Also(tb => tb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("TableHeaderFgBrush").ToBinding())
            };
            hdr[!Border.BackgroundProperty] = this.GetResourceObservable("TableHeaderBgBrush").ToBinding();
            hdr[!Border.BorderBrushProperty] = this.GetResourceObservable("CellBorderBrush").ToBinding();
            Grid.SetColumn(hdr, d + 1);
            _matrixGrid.Children.Add(hdr);
        }

        for (int r = 0; r < _dataset.Locations.Count; r++)
        {
            var loc = _dataset.Locations[r];
            var lCard = new Border
            {
                Padding = new Thickness(10, 8),
                Margin = new Thickness(0, 3, 3, 0),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = loc, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }
            };
            lCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));
            lCard.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CellBorderBrush"));
            Grid.SetRow(lCard, r + 1);
            _matrixGrid.Children.Add(lCard);

            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                var assign = _result.Assignments.FirstOrDefault(a => a.Day == dayIdx && a.Location == loc);
                bool isSel = _pendingCell is { } pc && pc.Day == dayIdx && pc.Loc == loc;

                var cellBtn = new Button
                {
                    Margin = new Thickness(3, 3, 0, 0),
                    Padding = new Thickness(10, 6),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(isSel ? 2.5 : 1)
                };

                Control inner;
                if (assign is not null)
                {
                    string br = branchMap.GetValueOrDefault(assign.TeacherId, string.Empty);
                    cellBtn[!BackgroundProperty] = this.GetResourceObservable(isSel ? "CellHighlightBgBrush" : "CellBgBrush").ToBinding();
                    cellBtn[!BorderBrushProperty] = this.GetResourceObservable(isSel ? "AccentBrush" : "SelectedItemBorderBrush").ToBinding();

                    var nameTb = new TextBlock
                    {
                        Text = assign.TeacherName,
                        FontWeight = FontWeight.Bold,
                        FontSize = 12.5,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    nameTb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("PrimaryTextBrush").ToBinding();

                    var brTb = new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(br) ? "Görevli Öğretmen" : br,
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    brTb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("MutedTextBrush").ToBinding();

                    inner = new StackPanel
                    {
                        Spacing = 2,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { nameTb, brTb }
                    };
                }
                else
                {
                    cellBtn[!BackgroundProperty] = this.GetResourceObservable("CellClosedBgBrush").ToBinding();
                    cellBtn[!BorderBrushProperty] = this.GetResourceObservable(isSel ? "AccentBrush" : "DangerBrush").ToBinding();

                    var emptyTb = new TextBlock
                    {
                        Text = "(Atanmadı)",
                        FontSize = 11.5,
                        FontWeight = FontWeight.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    emptyTb[!TextBlock.ForegroundProperty] = this.GetResourceObservable("CellClosedFgBrush").ToBinding();
                    inner = emptyTb;
                }

                cellBtn.Content = inner;
                cellBtn.Click += (_, _) => HandleMatrixCellClick(dayIdx, loc);
                Grid.SetRow(cellBtn, r + 1);
                Grid.SetColumn(cellBtn, d + 1);
                _matrixGrid.Children.Add(cellBtn);
            }
        }
    }

    private void HandleMatrixCellClick(int day, string loc)
    {
        if (_pendingCell is null)
        {
            _pendingCell = (day, loc);
            UpdateSwapCancelBar();
            RebuildMatrixGrid();
            return;
        }
        var (d1, l1) = _pendingCell.Value;
        _pendingCell = null;
        UpdateSwapCancelBar();
        if (d1 == day && l1 == loc)
        {
            RebuildMatrixGrid();
            return;
        }

        bool ok = DutyRosterSolver.TrySwapOrMove(_dataset, _result, d1, l1, day, loc, out var msg);
        SetStatusBanner(msg, ok);
        RebuildMatrixGrid();
        RebuildTeachersList();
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
        int renderW = (int)Math.Clamp(Math.Round(960 * _previewZoom), 480, 1600);
        _previewZoomLabel.Text = $"{(int)Math.Round(_previewZoom * 100)}%";

        using var sk = OfficialDocumentPdfRenderer.RenderDutyRosterPreviewBitmap(profile, _dataset, _result, renderW);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var old = _previewBitmap;
        _previewBitmap = nextBmp;
        _previewImage.Source = nextBmp;
        _previewImage.Width = renderW;
        old?.Dispose();
    }

    private async Task RunSolveAsync()
    {
        if (_isSolving || _disposed) return;
        _isSolving = true;
        _busyOverlay.IsVisible = true;
        _solveLoader.IsActive = true;
        try
        {
            _pendingCell = null;
            UpdateSwapCancelBar();
            var ds = _dataset;
            int seed = Environment.TickCount;

            var minDelay = Task.Delay(240);
            var solveTask = Task.Run(() => DutyRosterSolver.Solve(ds, seed));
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
        _pendingCell = null;
        UpdateSwapCancelBar();
        _result = DutyRosterSolver.Solve(_dataset, Environment.TickCount);
        ApplyResultUi();
    }

    private void ApplyResultUi()
    {
        SetStatusBanner(_result.Message, _result.Success);
        RebuildTeachersList();
        RebuildMatrixGrid();
        RefreshLivePreviewBitmap();
    }

    private void SetStatusBanner(string msg, bool ok) =>
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, msg, ok ? StatusBannerKind.Success : StatusBannerKind.Error, _statusIcon);

    private void AddNewTeacher()
    {
        _dataset.Teachers.Add(new DutyTeacherSpec
        {
            Id = "d_" + Guid.NewGuid().ToString("N")[..6],
            Name = $"Yeni Öğretmen {_dataset.Teachers.Count + 1}",
            Branch = "Genel",
            WeeklyDuties = 1
        });
        RebuildTeachersList();
    }

    private void OpenAllTeacherDays()
    {
        foreach (var t in _dataset.Teachers) Array.Clear(t.ClosedDays);
        RebuildTeachersList();
    }

    private void AddNewLocation()
    {
        var loc = _newLocBox.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(loc) || _dataset.Locations.Contains(loc, StringComparer.OrdinalIgnoreCase)) return;
        _dataset.Locations.Add(loc);
        _newLocBox.Text = string.Empty;
        RebuildLocationsList();
        RebuildMatrixGrid();
    }

    private async Task ImportTeachersFromFileAsync()
    {
        var paths = await UiHelpers.PickOpenFilesAsync(this, "Nöbet Öğretmeni İçe Aktar (PDF / Excel / CSV)",
            ("PDF / Excel / CSV / TXT", UiHelpers.TabularImportPatterns));
        if (paths.Count == 0) return;

        try
        {
            SetStatusBanner("Öğretmen listesi okunuyor...", true);
            var pathList = paths.ToList();
            var (imported, warnings) = await Task.Run(() =>
            {
                var list = new List<DutyTeacherSpec>();
                var warn = new List<string>();
                foreach (var path in pathList)
                {
                    var rows = TabularImportHelper.ReadRowsFromFile(path, out var err);
                    if (!string.IsNullOrWhiteSpace(err)) warn.Add($"{Path.GetFileName(path)}: {err}");
                    list.AddRange(DutyRosterDataset.ParseTeachersFromRows(rows));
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
                "Her satıra: Ad Soyad - Branş  veya  Ad Soyad ; Branş ; Haftalık Nöbet biçiminde yapıştırın:",
                "", multiline: true);
            if (string.IsNullOrWhiteSpace(raw) || _disposed) return;
            var rows = TabularImportHelper.ParseDelimitedText(raw);
            var imported = DutyRosterDataset.ParseTeachersFromRows(rows);
            await ConfirmAndApplyImportedTeachersAsync(imported, new List<string>());
        }
        catch (Exception ex)
        {
            if (!_disposed && TopLevel.GetTopLevel(this) is Window w2)
                await UiHelpers.ShowInfoAsync(w2, "İçe Aktarma Hatası", ex.Message);
        }
    }

    private async Task ConfirmAndApplyImportedTeachersAsync(List<DutyTeacherSpec> parsed, List<string> warnings)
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

        var trIgnore = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true);
        var uniqueParsed = parsed
            .GroupBy(t => t.Name.Trim(), trIgnore)
            .Select(g => g.First())
            .ToList();

        var previewLines = uniqueParsed
            .Select(t => $"{t.Name} — {(string.IsNullOrWhiteSpace(t.Branch) ? "Branş yok" : t.Branch)} ({t.WeeklyDuties} nöbet)")
            .ToList();

        ImportPreviewAction action = ImportPreviewAction.Append;
        if (owner is not null)
        {
            var res = await ImportPreviewDialog.ShowAsync(
                owner,
                "Nöbet Öğretmeni İçe Aktarma Önizleme",
                $"{uniqueParsed.Count} öğretmen algılandı.",
                previewLines);
            action = res.Action;
        }
        if (action == ImportPreviewAction.Cancel) return;

        if (action == ImportPreviewAction.Replace)
        {
            _dataset.Teachers.Clear();
            _dataset.Teachers.AddRange(uniqueParsed);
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

        RebuildTeachersList();
        SetStatusBanner($"{uniqueParsed.Count} öğretmen nöbet listesine aktarıldı.", true);
    }

    private async Task OpenProjectAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Nöbet Çizelgesi Aç", ("Nöbet Çizelgesi Projesi", NobetProjPatterns));
        if (string.IsNullOrEmpty(path)) return;
        var res = await Task.Run(() => (Ok: DutyRosterDataset.LoadFromFile(path, out var loaded, out var err), Loaded: loaded, Err: err));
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
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesi Kaydet", "NobetCizelgesi.nobetproj", "nobetproj", "Nöbet Projesi", "*.nobetproj");
        if (string.IsNullOrEmpty(path)) return;
        var ds = _dataset;
        var res = await Task.Run(() => (Ok: DutyRosterDataset.SaveToFile(ds, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Kaydedildi" : "Hata", res.Ok ? $"Proje kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportPdfAsync()
    {
        if (_result.Assignments.Count == 0) await RunSolveAsync();
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesi PDF İndir", "NobetCizelgesi.pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        var profile = SchoolProfileStore.Load();
        var ds = _dataset;
        var resObj = _result;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportDutyRosterPdf(profile, ds, resObj, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Nöbet çizelgesi PDF olarak kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportDocxAsync()
    {
        if (_result.Assignments.Count == 0) await RunSolveAsync();
        var path = await UiHelpers.PickSaveFileAsync(this, "Nöbet Çizelgesi Word İndir", "NobetCizelgesi.docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;

        int days = Math.Clamp(_dataset.NumDays, 1, 7);
        var bMap = _dataset.Teachers.ToDictionary(t => t.Id, t => t.Branch);
        var headers = new List<string>(days + 1) { "Nöbet Bölgesi" };
        for (int d = 0; d < days; d++)
            headers.Add(DayNames[d % DayNames.Length]);
        var rows = new List<IReadOnlyList<string>>();

        foreach (var loc in _dataset.Locations)
        {
            var r = new List<string> { loc };
            for (int d = 0; d < days; d++)
            {
                var a = _result.Assignments.FirstOrDefault(x => x.Day == d && x.Location == loc);
                if (a is null) r.Add("-");
                else
                {
                    string br = bMap.GetValueOrDefault(a.TeacherId, string.Empty);
                    r.Add(string.IsNullOrWhiteSpace(br) ? a.TeacherName : $"{a.TeacherName}\n({br})");
                }
            }
            rows.Add(r);
        }

        var profile = SchoolProfileStore.Load();
        var title = _dataset.Title;
        var effDate = _dataset.EffectiveDate;
        var sections = new List<DocxTableSection>(1) { new(title, $"Yürürlük: {effDate}", headers, rows) };
        var res = await Task.Run(() => (Ok: DocxExporter.ExportTabularDocumentDocx(profile, title, effDate, sections, landscape: true, path, out var err), Err: err));
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Word Oluşturuldu" : "Hata", res.Ok ? $"Word belgesi kaydedildi:\n{path}" : res.Err);
        }
    }

    private static StackPanel MakeLabeled(string label, Control ctrl) =>
        UiHelpers.MakeLabeled(label, ctrl).Also(p => p.Margin = new Thickness(0, 0, 12, 6));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
