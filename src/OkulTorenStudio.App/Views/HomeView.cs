using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Views;

public class HomeView : UserControl
{
    public event Action? OpenExternalFileRequested;
#pragma warning disable CS0067
    public event Action? OpenProjectRequested;
#pragma warning restore CS0067
    public event Action<string>? OpenRecentFileRequested;
    public event Action<string>? RemoveRecentFileRequested;
    public event Action? ClearRecentFilesRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenSchoolProfileRequested;
    public event Action? OpenModulesSettingsRequested;
    public event Action? OpenUpdatesRequested;
    public event Action<string>? DismissUpdateRequested;
    public event Action<string>? RoleFilterChanged;

    public event Action? NewCeremonyConsoleRequested;
    public event Action? NewPresentationRequested;
    public event Action? NewPosterA4Requested;
    public event Action? NewPhotoEditorRequested;
    public event Action? NewMediaDownloaderRequested;
    public event Action? NewBellScheduleRequested;
    public event Action? NewTimetableRequested;
    public event Action? NewPetitionRequested;
    public event Action? NewExamSeatingRequested;
    public event Action? NewDutyRosterRequested;
    public event Action? NewQrCodeRequested;

    private readonly StackPanel _recentRows = new() { Spacing = 2 };
    private readonly TextBlock _recentEmpty;
    private readonly Button _btnClearRecent;
    private readonly Control _recentCard;

    private readonly Image _schoolLogo = new() { Width = 36, Height = 36, Stretch = Stretch.Uniform };
    private readonly TextBlock _schoolTitleLbl = new() { FontWeight = FontWeight.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _schoolMetaLbl = new() { Classes = { "caption" }, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _modePill;
    private readonly TextBlock _modePillText = new() { FontWeight = FontWeight.SemiBold, FontSize = 10.5 };
    private string _cachedLogoBase64 = string.Empty;

    private readonly Border _updateBanner;
    private readonly TextBlock _updateBannerText = new() { FontWeight = FontWeight.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private string _pendingUpdateVersion = string.Empty;

    private readonly ToggleButton _btnRoleAll;
    private readonly ToggleButton _btnRoleAuditorium;
    private readonly ToggleButton _btnRoleAdmin;

    private readonly StackPanel _designSection;
    private readonly Grid _designCardsHost = new();
    private readonly StackPanel _schoolSection;
    private readonly Grid _schoolCardsHost = new();
    private readonly StackPanel _emptyHost = new() { Spacing = 0 };

    private AppSettings _currentSettings = new();
    private string _roleFilter = "All";
    private int _currentCols = 3;
    private bool _suppressFilterToggle;

    public HomeView()
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var rootCol = new StackPanel
        {
            MaxWidth = 1220,
            Margin = new Thickness(20, 10, 20, 14),
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // 0. Theme-safe Update Banner (hidden until a newer version is found)
        var btnGoUpdate = UiHelpers.MakeIconButton(AppIconKey.Download, "Güncelle", "primary compact",
            () => OpenUpdatesRequested?.Invoke(), null, 13);
        var btnDismissUpdate = UiHelpers.MakeIconOnlyButton(AppIconKey.Close, "Bu sürümü gizle", null, "ghost", 13, 26);

        var updIcon = AppIcons.Create(AppIconKey.Update, 15);
        updIcon[!VectorIcon.IconBrushProperty] = updIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        _updateBannerText[!TextBlock.ForegroundProperty] = _updateBannerText.GetResourceObservable("PrimaryTextBrush").ToBinding();

        _updateBanner = new Border
        {
            IsVisible = false,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8),
            BorderThickness = new Thickness(1),
            Child = UiHelpers.CreateResponsiveBar(
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { updIcon, _updateBannerText }
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { btnGoUpdate, btnDismissUpdate }
                })
        };
        _updateBanner[!Border.BackgroundProperty] = _updateBanner.GetResourceObservable("AccentSoftBrush").ToBinding();
        _updateBanner[!Border.BorderBrushProperty] = _updateBanner.GetResourceObservable("SelectedItemBorderBrush").ToBinding();
        btnDismissUpdate.Click += (_, _) =>
        {
            _updateBanner.IsVisible = false;
            if (!string.IsNullOrEmpty(_pendingUpdateVersion))
                DismissUpdateRequested?.Invoke(_pendingUpdateVersion);
        };
        rootCol.Children.Add(_updateBanner);

        // 1. Single Compact Top Header Strip (School Identity + Segmented Filter + Primary "Dosya Aç")
        LoadDefaultAppLogo();
        var logoFrame = new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _schoolLogo
        };
        logoFrame[!Border.BackgroundProperty] = logoFrame.GetResourceObservable("SurfaceAltBrush").ToBinding();
        logoFrame[!Border.BorderBrushProperty] = logoFrame.GetResourceObservable("CardBorderBrush").ToBinding();

        _modePillText.Text = "Standart";
        _modePill = new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Child = _modePillText
        };
        _modePill[!Border.BackgroundProperty] = _modePill.GetResourceObservable("SuccessSoftBrush").ToBinding();
        _modePillText[!TextBlock.ForegroundProperty] = _modePillText.GetResourceObservable("SuccessBrush").ToBinding();

        var identityStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Background = Brushes.Transparent,
            Children =
            {
                logoFrame,
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Spacing = 2,
                    Children =
                    {
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 8,
                            Children = { _schoolTitleLbl, _modePill }
                        },
                        _schoolMetaLbl
                    }
                }
            }
        };
        ToolTip.SetTip(identityStack, "Okul profili ve logosunu düzenlemek için tıklayın");
        identityStack.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(identityStack).Properties.IsLeftButtonPressed)
                (OpenSchoolProfileRequested ?? OpenSettingsRequested)?.Invoke();
        };

        _btnRoleAll = MakeSegment("Tümü", "All");
        _btnRoleAuditorium = MakeSegment("Konferans", "Auditorium");
        _btnRoleAdmin = MakeSegment("Okul İdaresi", "Admin");

        var segmentHost = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 2,
                Children = { _btnRoleAll, _btnRoleAuditorium, _btnRoleAdmin }
            }
        };
        segmentHost[!Border.BackgroundProperty] = segmentHost.GetResourceObservable("SurfaceAltBrush").ToBinding();
        segmentHost[!Border.BorderBrushProperty] = segmentHost.GetResourceObservable("DividerBrush").ToBinding();

        var btnOpen = UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Dosya Aç", "primary",
            () => OpenExternalFileRequested?.Invoke(),
            "Sunum (.pptx), proje (.toren), tören paketi (.torenpak) veya görsel aç (Ctrl+O)", 15);
        btnOpen.MinHeight = 34;

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { segmentHost, btnOpen }
        };

        var headerCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(14, 8),
            Child = UiHelpers.CreateResponsiveBar(identityStack, headerRight)
        };
        rootCol.Children.Add(headerCard);

        // 2. Clean Clickable Module Sections (3-col symmetric layout on 1366x768, zero orphan slots)
        _designSection = new StackPanel
        {
            Spacing = 4,
            Children = { MakeGroupHeading(AppIconKey.Stage, "Konferans Salonu ve Medya"), _designCardsHost }
        };
        rootCol.Children.Add(_designSection);

        _schoolSection = new StackPanel
        {
            Spacing = 4,
            Children = { MakeGroupHeading(AppIconKey.School, "Okul Yönetimi ve Planlama"), _schoolCardsHost }
        };
        rootCol.Children.Add(_schoolSection);

        rootCol.Children.Add(_emptyHost);

        // 3. Readable Recent Files Card
        _btnClearRecent = UiHelpers.MakeButton("Tümünü Temizle", "ghost compact", () => ClearRecentFilesRequested?.Invoke());
        _btnClearRecent.IsVisible = false;

        var recentHeader = new DockPanel();
        DockPanel.SetDock(_btnClearRecent, Dock.Right);
        recentHeader.Children.Add(_btnClearRecent);
        recentHeader.Children.Add(MakeGroupHeading(AppIconKey.Clock, "Son Açılan Dosyalar"));

        _recentEmpty = new TextBlock
        {
            Text = "Henüz açılmış dosya yok. Sağ üstteki \"Dosya Aç\" butonundan sunum, görsel veya proje açabilirsiniz.",
            Classes = { "muted" },
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 2, 0, 2)
        };

        _recentCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(14, 10),
            Child = new StackPanel
            {
                Spacing = 5,
                Children = { recentHeader, _recentEmpty, _recentRows }
            }
        };
        rootCol.Children.Add(_recentCard);

        scroll.Content = rootCol;
        Content = scroll;

        _schoolTitleLbl.Text = "Okul Stüdyo";
        _schoolMetaLbl.Text = "Okul bilgilerini ayarlamak için tıklayın";

        SizeChanged += (_, _) =>
        {
            int nextCols = Bounds.Width >= 880 ? 3 : 2;
            if (nextCols != _currentCols)
            {
                _currentCols = nextCols;
                RebuildModuleCards();
                UpdateSectionVisibility();
            }
        };

        ThemeManager.ThemeChanged += _ =>
        {
            RebuildModuleCards();
            UpdateSectionVisibility();
        };

        ApplySettings(new AppSettings());
    }

    private ToggleButton MakeSegment(string label, string roleKey)
    {
        var tb = new ToggleButton
        {
            Content = label,
            Classes = { "segment" },
            IsChecked = roleKey == "All"
        };
        tb.Click += (_, _) =>
        {
            if (_suppressFilterToggle) return;
            SetRoleFilter(roleKey, raiseEvent: true);
        };
        return tb;
    }

    private static StackPanel MakeGroupHeading(AppIconKey icon, string text)
    {
        var vi = AppIcons.Create(icon, 14);
        vi[!VectorIcon.IconBrushProperty] = vi.GetResourceObservable("MutedTextBrush").ToBinding();
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(2, 4, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                vi,
                new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Classes = { "muted" },
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
    }

    private void LoadDefaultAppLogo()
    {
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            _schoolLogo.Source = new Bitmap(s);
        }
        catch { }
    }

    public void ShowUpdateBanner(string latestVersion)
    {
        _pendingUpdateVersion = latestVersion;
        _updateBannerText.Text = $"Yeni sürüm hazır: v{latestVersion}";
        _updateBanner.IsVisible = true;
    }

    public void ApplySettings(AppSettings settings)
    {
        _currentSettings = settings;
        _recentCard.IsVisible = settings.ShowRecentFilesOnHome;

        RebuildModuleCards();
        UpdateSectionVisibility();
    }

    public void SetRoleFilter(string roleFilter, bool raiseEvent = false)
    {
        _roleFilter = roleFilter switch
        {
            "Auditorium" => "Auditorium",
            "Admin" => "Admin",
            _ => "All"
        };

        _suppressFilterToggle = true;
        _btnRoleAll.IsChecked = _roleFilter == "All";
        _btnRoleAuditorium.IsChecked = _roleFilter == "Auditorium";
        _btnRoleAdmin.IsChecked = _roleFilter == "Admin";
        _suppressFilterToggle = false;

        UpdateSectionVisibility();

        if (raiseEvent) RoleFilterChanged?.Invoke(_roleFilter);
    }

    private void RebuildModuleCards()
    {
        int cols = _currentCols;

        // Auditorium / Media section
        _designCardsHost.Children.Clear();
        _designCardsHost.RowDefinitions.Clear();
        _designCardsHost.ColumnDefinitions.Clear();

        var auditoriumMods = AppModuleCatalog.All
            .Where(m => m.Group == "Auditorium" && AppModuleCatalog.IsEnabled(_currentSettings, m.Id))
            .ToList();

        if (auditoriumMods.Count > 0)
        {
            PopulateSymmetricGrid(_designCardsHost, auditoriumMods, cols, featureFirstWide: cols == 3 && auditoriumMods.Count == 5 && auditoriumMods[0].Id == AppModuleId.CeremonyConsole);
        }

        // School / Admin section
        _schoolCardsHost.Children.Clear();
        _schoolCardsHost.RowDefinitions.Clear();
        _schoolCardsHost.ColumnDefinitions.Clear();

        var adminMods = AppModuleCatalog.All
            .Where(m => m.Group == "Admin" && AppModuleCatalog.IsEnabled(_currentSettings, m.Id))
            .ToList();

        if (adminMods.Count > 0)
        {
            PopulateSymmetricGrid(_schoolCardsHost, adminMods, cols, featureFirstWide: false);
        }
    }

    private void PopulateSymmetricGrid(Grid grid, List<AppModuleDescriptor> mods, int cols, bool featureFirstWide)
    {
        grid.ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", cols)));

        var placements = new List<(AppModuleDescriptor Mod, int Row, int Col, int Span)>();
        int r = 0, c = 0;
        for (int i = 0; i < mods.Count; i++)
        {
            int span = (featureFirstWide && i == 0) ? 2 : 1;
            if (c + span > cols)
            {
                r++;
                c = 0;
            }
            placements.Add((mods[i], r, c, span));
            c += span;
            if (c >= cols)
            {
                r++;
                c = 0;
            }
        }

        int totalRows = placements.Count == 0 ? 0 : placements.Max(p => p.Row) + 1;
        grid.RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", totalRows)));

        foreach (var (mod, row, col, span) in placements)
        {
            var card = MakeModuleCard(mod, isFeatured: span > 1);
            card.Margin = new Thickness(
                col == 0 ? 0 : 4,
                row == 0 ? 0 : 4,
                col + span >= cols ? 0 : 4,
                row == totalRows - 1 ? 0 : 4);
            Grid.SetRow(card, row);
            Grid.SetColumn(card, col);
            Grid.SetColumnSpan(card, span);
            grid.Children.Add(card);
        }
    }

    private void UpdateSectionVisibility()
    {
        bool hasDesign = _designCardsHost.Children.Count > 0;
        bool hasAdmin = _schoolCardsHost.Children.Count > 0;

        bool showDesign = hasDesign && _roleFilter is "All" or "Auditorium";
        bool showAdmin = hasAdmin && _roleFilter is "All" or "Admin";

        _designSection.IsVisible = showDesign;
        _schoolSection.IsVisible = showAdmin;

        _emptyHost.Children.Clear();
        if (!hasDesign && !hasAdmin)
        {
            _emptyHost.Children.Add(UiHelpers.MakeEmptyState(
                AppIconKey.Shapes,
                "Etkin modül bulunmuyor",
                "Ayarlar'dan kullanmak istediğiniz modülleri tek tıkla açabilirsiniz.",
                "Modülleri Seç",
                () => (OpenModulesSettingsRequested ?? OpenSettingsRequested)?.Invoke()));
        }
        else if (!showDesign && !showAdmin)
        {
            var filterName = _roleFilter == "Auditorium" ? "Konferans" : "Okul İdaresi";
            var empty = UiHelpers.MakeEmptyState(
                AppIconKey.Filter,
                $"{filterName} kategorisinde etkin modül yok",
                "Tüm modülleri görebilir veya Ayarlar'dan bu kategorideki araçları etkinleştirebilirsiniz.");

            if (empty.Child is StackPanel sp)
            {
                sp.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 6, 0, 0),
                    Children =
                    {
                        UiHelpers.MakeButton("Tümünü Göster", "primary", () => SetRoleFilter("All", raiseEvent: true)),
                        UiHelpers.MakeButton("Modülleri Yönet", null, () => (OpenModulesSettingsRequested ?? OpenSettingsRequested)?.Invoke())
                    }
                });
            }
            _emptyHost.Children.Add(empty);
        }
    }

    private void InvokeModule(AppModuleId id)
    {
        switch (id)
        {
            case AppModuleId.CeremonyConsole: NewCeremonyConsoleRequested?.Invoke(); break;
            case AppModuleId.Presentation: NewPresentationRequested?.Invoke(); break;
            case AppModuleId.PosterA4: NewPosterA4Requested?.Invoke(); break;
            case AppModuleId.PhotoEditor: NewPhotoEditorRequested?.Invoke(); break;
            case AppModuleId.MediaDownloader: NewMediaDownloaderRequested?.Invoke(); break;
            case AppModuleId.BellSchedule: NewBellScheduleRequested?.Invoke(); break;
            case AppModuleId.Timetable: NewTimetableRequested?.Invoke(); break;
            case AppModuleId.Petition: NewPetitionRequested?.Invoke(); break;
            case AppModuleId.ExamSeating: NewExamSeatingRequested?.Invoke(); break;
            case AppModuleId.DutyRoster: NewDutyRosterRequested?.Invoke(); break;
            case AppModuleId.QrCode: NewQrCodeRequested?.Invoke(); break;
        }
    }

    public void UpdateStatusStrip(SchoolProfile profile, bool isPortable, bool bellActive, NextBellInfo? nextBell)
    {
        if (profile.IsConfigured && !string.IsNullOrWhiteSpace(profile.SchoolName))
        {
            _schoolTitleLbl.Text = profile.SchoolName;
            var loc = string.Join(" / ", new[] { profile.District, profile.Province }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(loc)) parts.Add(loc);
            if (!string.IsNullOrWhiteSpace(profile.AcademicYear)) parts.Add(profile.AcademicYear);
            _schoolMetaLbl.Text = parts.Count > 0 ? string.Join(" • ", parts) : "Okul profili ve logosu için tıklayın";
        }
        else
        {
            _schoolTitleLbl.Text = "Okul Stüdyo";
            _schoolMetaLbl.Text = "Okul bilgilerini ayarlamak için tıklayın";
        }

        if (!string.Equals(_cachedLogoBase64, profile.LogoBase64 ?? string.Empty, StringComparison.Ordinal))
        {
            _cachedLogoBase64 = profile.LogoBase64 ?? string.Empty;
            var prev = _schoolLogo.Source as Bitmap;
            if (!string.IsNullOrWhiteSpace(_cachedLogoBase64))
            {
                try
                {
                    var bytes = Convert.FromBase64String(_cachedLogoBase64);
                    using var ms = new MemoryStream(bytes);
                    _schoolLogo.Source = new Bitmap(ms);
                    prev?.Dispose();
                }
                catch
                {
                    LoadDefaultAppLogo();
                }
            }
            else
            {
                LoadDefaultAppLogo();
            }
        }

        _modePill.IsVisible = isPortable;
        _modePillText.Text = "USB Mod";
    }

    public void SetRecentFiles(IReadOnlyList<string> paths)
    {
        _recentRows.Children.Clear();
        bool has = paths.Count > 0;
        _recentEmpty.IsVisible = !has;
        _btnClearRecent.IsVisible = has;

        foreach (var path in paths.Take(6))
        {
            var fileName = Path.GetFileName(path);
            var dirName = ShortenDir(Path.GetDirectoryName(path) ?? string.Empty);

            var icon = AppIcons.Create(AppIcons.ForFilePath(path), 15);
            icon[!VectorIcon.IconBrushProperty] = icon.GetResourceObservable("AccentTextBrush").ToBinding();

            var openArea = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                VerticalAlignment = VerticalAlignment.Center
            };
            var textStack = new StackPanel
            {
                Spacing = 1,
                Margin = new Thickness(10, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = fileName,
                        FontSize = 12.5,
                        FontWeight = FontWeight.Medium,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    },
                    new TextBlock
                    {
                        Text = dirName,
                        FontSize = 11,
                        Classes = { "muted" },
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                }
            };

            var removeBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.Close, "Listeden kaldır",
                () => RemoveRecentFileRequested?.Invoke(path), "ghost", 12, 24);

            Grid.SetColumn(icon, 0);
            Grid.SetColumn(textStack, 1);
            Grid.SetColumn(removeBtn, 2);
            openArea.Children.Add(icon);
            openArea.Children.Add(textStack);
            openArea.Children.Add(removeBtn);

            var row = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 6),
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = Brushes.Transparent,
                Child = openArea
            };
            ToolTip.SetTip(row, path);
            row.PointerEntered += (_, _) => row.Background = UiHelpers.GetBrush(row, "HoverItemBgBrush", "#101D4ED8");
            row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
            row.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed && !UiHelpers.IsInsideVisual<Button>(e.Source, row))
                    OpenRecentFileRequested?.Invoke(path);
            };
            _recentRows.Children.Add(row);
        }
    }

    private static string ShortenDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return string.Empty;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && dir.StartsWith(home, StringComparison.Ordinal))
            dir = "~" + dir[home.Length..];
        return dir;
    }

    private Border MakeModuleCard(AppModuleDescriptor mod, bool isFeatured)
    {
        var accent = ThemeManager.GetAdaptiveModuleColor(mod.ColorHex);
        var softBg = new SolidColorBrush(Color.FromArgb(ThemeManager.IsCurrentThemeDark ? (byte)42 : (byte)28, accent.R, accent.G, accent.B));
        var iconFg = new SolidColorBrush(accent);

        var iconTile = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = softBg,
            Child = AppIcons.Create(AppIcons.ForModule(mod.Id), 16, iconFg, 1.9)
        };

        var tag = new Border
        {
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = mod.Badge,
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Classes = { "muted" }
            }
        };
        tag[!Border.BackgroundProperty] = tag.GetResourceObservable("SurfaceAltBrush").ToBinding();

        var topRow = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(iconTile, Dock.Left);
        DockPanel.SetDock(tag, Dock.Right);
        topRow.Children.Add(iconTile);
        topRow.Children.Add(tag);

        var title = new TextBlock
        {
            Text = isFeatured ? $"{mod.Title} — Operatör Konsolu" : mod.Title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
            Margin = new Thickness(0, 6, 0, 2),
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var desc = new TextBlock
        {
            Text = mod.ShortDescription,
            Classes = { "muted" },
            FontSize = 11.5,
            LineHeight = 15,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Top
        };

        var arrowIcon = AppIcons.Create(AppIconKey.ArrowRight, 12);
        arrowIcon[!VectorIcon.IconBrushProperty] = arrowIcon.GetResourceObservable("AccentTextBrush").ToBinding();

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                new TextBlock
                {
                    Text = mod.ActionLabel,
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold
                }.Also(t => t[!TextBlock.ForegroundProperty] = t.GetResourceObservable("AccentTextBrush").ToBinding()),
                arrowIcon
            }
        };

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        Grid.SetRow(topRow, 0);
        Grid.SetRow(title, 1);
        Grid.SetRow(desc, 2);
        Grid.SetRow(footer, 3);
        layout.Children.Add(topRow);
        layout.Children.Add(title);
        layout.Children.Add(desc);
        layout.Children.Add(footer);

        var card = new Border
        {
            Classes = { "cardInteractive" },
            Padding = new Thickness(12, 9),
            Child = layout
        };
        ToolTip.SetTip(card, $"{mod.Title}: {mod.ShortDescription}");
        card.PointerPressed += (_, e) =>
        {
            if (!e.Handled && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                InvokeModule(mod.Id);
            }
        };
        return card;
    }
}
