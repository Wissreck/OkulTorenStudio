using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.App.Views;

public class DutyRosterView : UserControl, IDisposable
{
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
    private static readonly string[] DayShorts = { "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt", "Paz" };

    private DutyRosterDataset _dataset;
    private DutyRosterResult _result = new();
    private (int Day, string Loc)? _pendingCell;
    private string _teacherSearch = string.Empty;
    private double _previewZoom = 1.0;
    private bool _suppressUiEvents;
    private bool _isSolving;
    private bool _previewDirty;
    private bool _disposed;
    private readonly TabControl _tabs = new() { Margin = new Thickness(0, 8, 0, 0) };

    private readonly HarmonicDotLoader _solveLoader = new()
    {
        Width = 68,
        Height = 68,
        DotCount = 20,
        CycleDurationSeconds = 1.65,
        PaletteMode = LoaderPaletteMode.ActiveTheme,
        ShowDarkBackdrop = true,
        IsActive = false
    };
    private readonly Border _busyOverlay;

    // Status Banner
    private readonly Border _statusBanner = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8), BorderThickness = new Thickness(1) };
    private readonly TextBlock _statusText = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };

    // Tab 1: Teachers & Availability
    private readonly TextBox _teacherSearchBox = new() { Watermark = "Öğretmen veya branş ara...", Width = 200 };
    private readonly StackPanel _teachersHost = new() { Spacing = 8 };

    // Tab 2: Locations & Settings
    private readonly TextBox _titleBox = new() { MinWidth = 260 };
    private readonly TextBox _dateBox = new() { Width = 130 };
    private readonly NumericUpDown _daysUpDown = new() { Minimum = 1, Maximum = 7, Value = 5, Width = 108, FormatString = "0" };
    private readonly TextBox _newLocBox = new() { Watermark = "Nöbet bölgesi adı (ör. Kütüphane)", Width = 220 };
    private readonly StackPanel _locationsHost = new() { Spacing = 6 };

    // Tab 3: Weekly Matrix
    private readonly Grid _matrixGrid = new();

    // Tab 4: Live A4 Preview
    private readonly TextBlock _previewZoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44 };
    private readonly Image _previewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public DutyRosterView()
    {
        _dataset = DutyRosterDataset.CreateSample();

        _busyOverlay = new Border
        {
            IsVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(145, 6, 10, 20)),
            IsHitTestVisible = true,
            Child = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(242, 10, 10, 10)),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(28, 22),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        _solveLoader,
                        new TextBlock { Text = "Nöbet çizelgesi dağıtılıyor...", Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            }
        };

        var root = new Grid
        {
            Margin = new Thickness(14, 8, 14, 14),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };

        var fileFlyout = new MenuFlyout();
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Aç (.nobetproj)...", () => _ = OpenProjectAsync()));
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Proje Kaydet (.nobetproj)...", () => _ = SaveProjectAsync()));
        fileFlyout.Items.Add(new Separator());
        fileFlyout.Items.Add(UiHelpers.MakeMenuItem("Örnek Okul Nöbet Verisi Yükle", () =>
        {
            _dataset = DutyRosterDataset.CreateSample();
            SyncAllFromDataset();
            RunSolve();
        }));

        var topBar = new Border
        {
            Classes = { "toolbar" },
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    new TextBlock { Text = "Öğretmen Nöbet Dağıtımı", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center },
                    new Button { Content = "Dosya (.nobetproj) ▾", Flyout = fileFlyout }),
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeButton("⚖ Adaletli Nöbet Dağıt", "primary", () => _ = RunSolveAsync()),
                    UiHelpers.MakeButton("PDF İndir", null, () => _ = ExportPdfAsync()),
                    UiHelpers.MakeButton("Word (.docx)", null, () => _ = ExportDocxAsync())))
        };
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        _statusBanner.Margin = new Thickness(0, 6, 0, 0);
        _statusBanner.Child = _statusText;
        Grid.SetRow(_statusBanner, 1);
        root.Children.Add(_statusBanner);

        _tabs.Items.Add(new TabItem { Header = "👨‍🏫 Öğretmenler, Kapalı Günler & Yük", Content = BuildTeachersTab() });
        _tabs.Items.Add(new TabItem { Header = "📅 Haftalık Nöbet Matrisi", Content = BuildMatrixTab() });
        _tabs.Items.Add(new TabItem { Header = "🖨 Canlı A4 Önizleme", Content = BuildLivePreviewTab() });
        _tabs.Items.Add(new TabItem { Header = "📍 Nöbet Bölgeleri & Ayarlar", Content = BuildLocationsSettingsTab() });
        _tabs.SelectionChanged += (_, _) =>
        {
            if (_tabs.SelectedIndex == 2) RefreshLivePreviewBitmap();
        };
        EffectiveViewportChanged += (_, _) =>
        {
            if (_previewDirty && _tabs.SelectedIndex == 2 && IsEffectivelyVisible)
                RefreshLivePreviewBitmap();
        };
        Grid.SetRow(_tabs, 2);
        root.Children.Add(_tabs);

        Grid.SetRow(_busyOverlay, 0);
        Grid.SetRowSpan(_busyOverlay, 3);
        root.Children.Add(_busyOverlay);

        Content = root;

        SyncAllFromDataset();
        RunSolve();
    }

    public void SelectTab(int index)
    {
        if (index >= 0 && index < _tabs.ItemCount)
            _tabs.SelectedIndex = index;
    }

    // ─── Tab 1: Teachers, Search, Toggle All Days, Duty Progress Bars ───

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
            Child = UiHelpers.CreateResponsiveBar(
                UiHelpers.MakeWrapRow(8, 4,
                    _teacherSearchBox,
                    new TextBlock { Text = "Kırmızı = Nöbete Kapalı Gün", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center }),
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeButton("📄 PDF / Excel Al", null, () => _ = ImportTeachersFromFileAsync()),
                    UiHelpers.MakeButton("📋 Liste Yapıştır", null, () => _ = BulkPasteTeachersAsync()),
                    UiHelpers.MakeButton("Tüm Günleri Aç", null, OpenAllTeacherDays),
                    UiHelpers.MakeButton("+ Yeni Öğretmen", "primary", AddNewTeacher)))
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

    // ─── Tab 2: Weekly Interactive Matrix ───

    private Control BuildMatrixTab()
    {
        var bar = new Border
        {
            Classes = { "toolbar" },
            Child = new TextBlock
            {
                Text = "İki nöbet kutusuna sırayla tıklayarak öğretmenlerin gün/yer görevlerini değiştirebilirsiniz (Kapalı günler korunur).",
                Classes = { "muted" },
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var scroll = new ScrollViewer
        {
            Margin = new Thickness(0, 10, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _matrixGrid
        };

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
            Child = UiHelpers.CreateResponsiveBar(
                new TextBlock { Text = "Nöbet Çizelgesi A4 Önizleme", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center },
                UiHelpers.MakeWrapRow(6, 4,
                    UiHelpers.MakeButton("−", null, () => { _previewZoom = Math.Clamp(_previewZoom - 0.15, 0.55, 1.85); RefreshLivePreviewBitmap(); }),
                    _previewZoomLabel,
                    UiHelpers.MakeButton("+", null, () => { _previewZoom = Math.Clamp(_previewZoom + 0.15, 0.55, 1.85); RefreshLivePreviewBitmap(); }),
                    UiHelpers.MakeButton("PDF Kaydet", "primary", () => _ = ExportPdfAsync()),
                    UiHelpers.MakeButton("Word (.docx)", null, () => _ = ExportDocxAsync())))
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
            Margin = new Thickness(0, 10, 0, 0),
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

    // ─── Tab 4: Locations & Settings ───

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
            if (e.Key == Avalonia.Input.Key.Enter)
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
                                    UiHelpers.MakeButton("+ Bölge Ekle", "primary", AddNewLocation)
                                }
                            },
                            _locationsHost
                        }
                    })
                }
            }
        };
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
            int targetCount = Math.Max(1, t.WeeklyDuties);

            var nameTb = new TextBox { Text = t.Name, Width = 165, FontWeight = FontWeight.SemiBold };
            nameTb.TextChanged += (_, _) => { if (!string.IsNullOrWhiteSpace(nameTb.Text)) captured.Name = nameTb.Text.Trim(); };
            nameTb.LostFocus += (_, _) => { if (!string.IsNullOrWhiteSpace(nameTb.Text)) captured.Name = nameTb.Text.Trim(); };

            var branchTb = new TextBox { Text = t.Branch, Width = 122, Watermark = "Branş" };
            branchTb.TextChanged += (_, _) => captured.Branch = branchTb.Text?.Trim() ?? string.Empty;
            branchTb.LostFocus += (_, _) => captured.Branch = branchTb.Text?.Trim() ?? string.Empty;

            var maxUp = new NumericUpDown { Minimum = 1, Maximum = 6, Value = Math.Clamp(t.WeeklyDuties, 1, 6), Width = 104, FormatString = "0" };
            maxUp.ValueChanged += (_, _) =>
            {
                if (maxUp.Value.HasValue)
                {
                    captured.WeeklyDuties = (int)maxUp.Value.Value;
                    RebuildTeachersList();
                }
            };

            var dayButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                bool isClosed = captured.ClosedDays[dayIdx % 7];
                var dBtn = new Button
                {
                    Padding = new Thickness(8, 4),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.Parse(isClosed ? "#FEE2E2" : "#DCFCE7")),
                    BorderBrush = new SolidColorBrush(Color.Parse(isClosed ? "#FCA5A5" : "#86EFAC")),
                    Foreground = new SolidColorBrush(Color.Parse(isClosed ? "#991B1B" : "#166534")),
                    Content = new TextBlock { Text = isClosed ? $"{DayShorts[d]} ✕" : DayShorts[d], FontSize = 11.5, FontWeight = FontWeight.SemiBold }
                };
                ToolTip.SetTip(dBtn, isClosed ? "Nöbete Kapalı (Tıklayarak aç)" : "Nöbete Açık (Tıklayarak kapat)");
                dBtn.Click += (_, _) =>
                {
                    captured.ClosedDays[dayIdx % 7] = !captured.ClosedDays[dayIdx % 7];
                    RebuildTeachersList();
                };
                dayButtons.Children.Add(dBtn);
            }

            var toggleAllBtn = UiHelpers.MakeButton("Tüm Günleri Değiştir", null, () =>
            {
                bool anyOpen = Enumerable.Range(0, days).Any(d => !captured.ClosedDays[d % 7]);
                for (int d = 0; d < days; d++) captured.ClosedDays[d % 7] = anyOpen;
                RebuildTeachersList();
            });
            toggleAllBtn.FontSize = 11;
            toggleAllBtn.Padding = new Thickness(8, 4);

            // Visual fairness bar
            var bar = new ProgressBar
            {
                Minimum = 0,
                Maximum = targetCount,
                Value = assignedCount,
                Width = 82,
                Height = 10,
                Foreground = new SolidColorBrush(Color.Parse(assignedCount == targetCount ? "#16A34A" : (assignedCount == 0 ? "#94A3B8" : "#D97706")))
            };

            var fairnessStack = new StackPanel
            {
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = $"Atanan: {assignedCount} / {targetCount}", FontSize = 11, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
                    bar
                }
            };

            var row = UiHelpers.MakeWrapRow(8, 4,
                nameTb,
                branchTb,
                new TextBlock { Text = "Haftalık:", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center },
                maxUp,
                dayButtons,
                toggleAllBtn,
                fairnessStack,
                UiHelpers.MakeButton("Sil", "danger", () =>
                {
                    _dataset.Teachers.Remove(captured);
                    RebuildTeachersList();
                }));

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
            var card = new Border
            {
                Classes = { "card" },
                Padding = new Thickness(10, 6),
                Child = new DockPanel
                {
                    Children =
                    {
                        UiHelpers.MakeButton("Sil", "danger", () =>
                        {
                            _dataset.Locations.Remove(lName);
                            RebuildLocationsList();
                            RebuildMatrixGrid();
                        }).Also(b => DockPanel.SetDock(b, Dock.Right)),
                        new TextBlock { Text = "📍 " + lName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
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
            _matrixGrid.ColumnDefinitions.Add(new ColumnDefinition(180, GridUnitType.Pixel));

        _matrixGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int r = 0; r < _dataset.Locations.Count; r++)
            _matrixGrid.RowDefinitions.Add(new RowDefinition(72, GridUnitType.Pixel));

        var corner = new Border
        {
            Padding = new Thickness(8),
            Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
            CornerRadius = new CornerRadius(6, 0, 0, 0),
            Child = new TextBlock { Text = "Nöbet Bölgesi", Foreground = Brushes.White, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
        };
        _matrixGrid.Children.Add(corner);

        for (int d = 0; d < days; d++)
        {
            var hdr = new Border
            {
                Padding = new Thickness(8),
                Background = new SolidColorBrush(Color.Parse("#1E3A8A")),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0.5, 0, 0, 0),
                Child = new TextBlock { Text = DayNames[d % DayNames.Length], Foreground = Brushes.White, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center }
            };
            Grid.SetColumn(hdr, d + 1);
            _matrixGrid.Children.Add(hdr);
        }

        for (int r = 0; r < _dataset.Locations.Count; r++)
        {
            var loc = _dataset.Locations[r];
            var lCard = new Border
            {
                Padding = new Thickness(8),
                Margin = new Thickness(0, 3, 2, 0),
                BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = loc, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }
            };
            lCard.Bind(Border.BackgroundProperty, this.GetResourceObservable("SurfaceAltBrush"));
            lCard.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));
            Grid.SetRow(lCard, r + 1);
            _matrixGrid.Children.Add(lCard);

            for (int d = 0; d < days; d++)
            {
                int dayIdx = d;
                var assign = _result.Assignments.FirstOrDefault(a => a.Day == dayIdx && a.Location == loc);
                bool isSel = _pendingCell is { } pc && pc.Day == dayIdx && pc.Loc == loc;

                IBrush bg;
                IBrush border;
                Control inner;
                if (assign is not null)
                {
                    string br = branchMap.GetValueOrDefault(assign.TeacherId, string.Empty);
                    bg = new SolidColorBrush(Color.Parse("#EFF6FF"));
                    border = new SolidColorBrush(Color.Parse(isSel ? "#2563EB" : "#93C5FD"));
                    inner = new StackPanel
                    {
                        Spacing = 2,
                        VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock
                            {
                                Text = assign.TeacherName,
                                FontWeight = FontWeight.Bold,
                                FontSize = 12.5,
                                Foreground = new SolidColorBrush(Color.Parse("#0F172A")),
                                TextTrimming = TextTrimming.CharacterEllipsis
                            },
                            new TextBlock
                            {
                                Text = string.IsNullOrWhiteSpace(br) ? "Görevli Öğretmen" : br,
                                FontSize = 11,
                                Foreground = new SolidColorBrush(Color.Parse("#475569")),
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        }
                    };
                }
                else
                {
                    bg = new SolidColorBrush(Color.Parse("#FEF2F2"));
                    border = new SolidColorBrush(Color.Parse(isSel ? "#2563EB" : "#FCA5A5"));
                    inner = new TextBlock
                    {
                        Text = "(Atanmadı)",
                        FontSize = 11.5,
                        Foreground = new SolidColorBrush(Color.Parse("#991B1B")),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }

                var cellBtn = new Button
                {
                    Margin = new Thickness(3, 3, 0, 0),
                    Padding = new Thickness(8, 5),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    CornerRadius = new CornerRadius(8),
                    Background = bg,
                    BorderBrush = border,
                    BorderThickness = new Thickness(isSel ? 2.5 : 1),
                    Content = inner
                };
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
            RebuildMatrixGrid();
            return;
        }
        var (d1, l1) = _pendingCell.Value;
        _pendingCell = null;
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
        if (_tabs.SelectedIndex != 2 || !IsEffectivelyVisible)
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
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, msg, ok ? StatusBannerKind.Success : StatusBannerKind.Error);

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

    private static readonly string[] NobetProjPatterns = { "*.nobetproj" };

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
