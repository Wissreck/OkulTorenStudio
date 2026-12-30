using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using OkulTorenStudio.Core.Updates;

namespace OkulTorenStudio.App.Views;

public class MainWindow : Window, IDisposable
{
    private readonly AudioEngine _audio = new();
    private readonly BellScheduleEngine _bell = new();
    private readonly List<WorkspaceTabEntry> _entries = new();
    private readonly List<DetachedTabWindow> _hiddenForTray = new();
    private readonly Border _chromeBar;
    private readonly Border _tabClusterHost;
    private readonly Border _homeTabBorder;
    private readonly VectorIcon _homeTabIcon;
    private readonly TextBlock _homeTabLabel;
    private readonly ScrollViewer _tabStripScroll;
    private readonly StackPanel _tabStripPanel = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Button _tabScrollLeftBtn;
    private readonly Button _tabScrollRightBtn;
    private readonly Button _btnNewTab;
    private readonly Button _btnMainMenu;
    private readonly Button _btnSettings;
    private readonly ContentControl _activeContentHost = new();
    private readonly Border _dockDropBanner;
    private readonly HomeView _homeView = new();
    private readonly ContextMenu _mainMenu = new();
    private readonly ContextMenu _newTabMenu = new();
    private readonly TexturedGradientBackdrop _themeBackdrop = new() { IsVisible = false };
    private readonly HarmonicDotLoader _statusLoader = new()
    {
        Width = 18,
        Height = 18,
        PaletteMode = LoaderPaletteMode.ActiveTheme,
        IsActive = false,
        IsVisible = false,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _statusText = new() { Text = "Hazır", FontSize = 11.5, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _statusBellDot;
    private readonly VectorIcon _statusBellIcon;
    private readonly TextBlock _statusBellText = new() { Text = "Zil Kapalı", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _statusSchoolText = new() { Text = "Okul Profili", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _statusUpdateBtn;
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly DispatcherTimer _uiStatusTimer;
    private readonly List<string> _recentFiles = new();
    private readonly Action<AppTheme> _themeChangedHandler;

    private AppSettings _settings = new();
    private SchoolProfile _schoolProfile = new();
    private UpdateCheckResult? _latestUpdateCheck;
    private WorkspaceTabEntry? _activeEntry;
    private SlideEditorView? _lastActiveDesign;
    private WorkspaceTabEntry? _draggingEntry;
    private Point _dragStartLocal;
    private bool _dragMoved;
    private bool _isTearOffActive;
    private TabDragPreviewWindow? _dragPreviewWindow;
    private TrayIcon? _trayIcon;
    private bool _trayRegistered;
    private bool _forceQuit;
    private bool _closingConfirmed;
    private int _autoSaveInFlight;
    private int _trayTickCounter;
    private int _designCounter, _photoCounter, _mediaCounter, _ttCounter, _petCounter, _examCounter, _dutyCounter, _qrCounter;

    public MainWindow()
    {
        Title = $"Okul Stüdyo v{AppUpdateService.CurrentVersion}";
        Width = Program.WindowWidth ?? 1520;
        Height = Program.WindowHeight ?? 910;
        MinWidth = 960;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this[!BackgroundProperty] = this.GetResourceObservable("WindowBgBrush").ToBinding();

        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            Icon = new WindowIcon(s);
        }
        catch { }

        _settings = AppSettingsStore.Load();
        _schoolProfile = SchoolProfileStore.Load();
        UiHelpers.DefaultExportDirectory = _settings.LastExportDirectory;

        int savedThemeIdx = ThemeManager.NormalizeThemeIndex(_settings.ThemeIndex);
        if (savedThemeIdx != _settings.ThemeIndex)
        {
            _settings.ThemeIndex = savedThemeIdx;
            AppSettingsStore.Save(_settings);
        }
        ThemeManager.ApplyTheme((AppTheme)savedThemeIdx);
        SyncThemeBackdrop(ThemeManager.CurrentTheme);
        _themeChangedHandler = SyncThemeBackdrop;
        ThemeManager.ThemeChanged += _themeChangedHandler;

        if (!Program.IsDuplicateInstance)
        {
            _bell.BellEventTriggered += ev => Dispatcher.UIThread.Post(() =>
            {
                var kindLabel = ev.Kind switch
                {
                    BellKind.StudentEntry => "Öğrenci Giriş",
                    BellKind.TeacherEntry => "Öğretmen Giriş",
                    BellKind.Exit => "Çıkış / Teneffüs",
                    _ => "Özel Zil"
                };

                if (!string.IsNullOrWhiteSpace(ev.AudioPath))
                {
                    _audio.PlayFile(ev.AudioPath, $"{ev.Title} — {kindLabel}", _bell.Plan.VolumePercent, _bell.Plan.MaxBellDurationSeconds);
                }
                else
                {
                    _statusText.Text = $"{ev.Title} ({kindLabel}, {ev.ScheduledTime}) — zil ses dosyası seçilmemiş.";
                }
            });
            _audio.StatusChanged += (msg, _) => Dispatcher.UIThread.Post(() => _statusText.Text = msg);
        }

        var root = new DockPanel();

        // 1. SINGLE-ROW BROWSER-STYLE TAB CHROME (40px)
        _homeTabIcon = AppIcons.Create(AppIconKey.Home, 14);
        _homeTabLabel = new TextBlock
        {
            Text = "Ana Menü",
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _homeTabBorder = new Border
        {
            Classes = { "shellTab", "shellTabActive" },
            Margin = new Thickness(8, 6, 4, 0),
            Padding = new Thickness(11, 0, 12, 0),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _homeTabIcon, _homeTabLabel }
            }
        };
        ToolTip.SetTip(_homeTabBorder, "Ana Menü (Ctrl+1)");
        _homeTabBorder.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_homeTabBorder).Properties.IsLeftButtonPressed)
                SelectHomeTab();
        };

        _tabStripScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Bottom,
            Content = _tabStripPanel
        };
        _tabStripScroll.PointerWheelChanged += (_, e) =>
        {
            if (_tabStripScroll.Extent.Width > _tabStripScroll.Viewport.Width + 1)
            {
                double delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
                double next = Math.Clamp(_tabStripScroll.Offset.X - delta * 42, 0, Math.Max(0, _tabStripScroll.Extent.Width - _tabStripScroll.Viewport.Width));
                _tabStripScroll.Offset = new Vector(next, 0);
                UpdateTabScrollButtons();
                e.Handled = true;
            }
        };
        _tabStripScroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty || e.Property == ScrollViewer.OffsetProperty)
                UpdateTabScrollButtons();
        };

        _tabScrollLeftBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.ChevronLeft, "Sekmeleri sola kaydır", () =>
        {
            _tabStripScroll.Offset = new Vector(Math.Max(0, _tabStripScroll.Offset.X - 180), 0);
            UpdateTabScrollButtons();
        }, "ghost", 13, 26);
        _tabScrollLeftBtn.IsVisible = false;
        _tabScrollLeftBtn.VerticalAlignment = VerticalAlignment.Center;
        _tabScrollLeftBtn.Margin = new Thickness(0, 4, 2, 0);

        _tabScrollRightBtn = UiHelpers.MakeIconOnlyButton(AppIconKey.ChevronRight, "Sekmeleri sağa kaydır", () =>
        {
            double max = Math.Max(0, _tabStripScroll.Extent.Width - _tabStripScroll.Viewport.Width);
            _tabStripScroll.Offset = new Vector(Math.Min(max, _tabStripScroll.Offset.X + 180), 0);
            UpdateTabScrollButtons();
        }, "ghost", 13, 26);
        _tabScrollRightBtn.IsVisible = false;
        _tabScrollRightBtn.VerticalAlignment = VerticalAlignment.Center;
        _tabScrollRightBtn.Margin = new Thickness(2, 4, 2, 0);

        RebuildNewTabMenu();
        _btnNewTab = UiHelpers.MakeIconOnlyButton(AppIconKey.Plus, "Yeni Sekme (Ctrl+T)", null, "ghost", 15, 28);
        _btnNewTab.Margin = new Thickness(2, 4, 4, 0);
        _btnNewTab.VerticalAlignment = VerticalAlignment.Center;
        _btnNewTab.Click += (_, _) => _newTabMenu.Open(_btnNewTab);

        // Keep "+" right next to the tabs when few tabs exist, and clamp ScrollViewer cleanly when overflowing
        _tabClusterHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ClipToBounds = true
        };
        _tabStripScroll.ClipToBounds = true;
        var tabCluster = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            Children = { _tabScrollLeftBtn, _tabStripScroll, _tabScrollRightBtn, _btnNewTab }
        };
        _tabClusterHost.Child = tabCluster;
        _tabClusterHost.SizeChanged += (_, _) => UpdateTabScrollButtons();

        RebuildMenuBar();
        _btnMainMenu = UiHelpers.MakeIconOnlyButton(AppIconKey.Menu, "Menü — Dosya, Sunum ve Tüm Modüller", null, "ghost", 16, 30);
        _btnMainMenu.VerticalAlignment = VerticalAlignment.Center;
        _btnMainMenu.Click += (_, _) =>
        {
            RebuildMenuBar();
            _mainMenu.Open(_btnMainMenu);
        };

        _btnSettings = UiHelpers.MakeIconOnlyButton(AppIconKey.Settings, "Ayarlar (Ctrl+,)", () => OpenSettingsTab(SettingsSection.General), "ghost", 16, 30);
        _btnSettings.VerticalAlignment = VerticalAlignment.Center;

        var rightDivider = new Border
        {
            Width = 1,
            Height = 16,
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        rightDivider[!Border.BackgroundProperty] = rightDivider.GetResourceObservable("DividerBrush").ToBinding();

        var rightTools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(6, 4, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { rightDivider, _btnMainMenu, _btnSettings }
        };

        var chromeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(_homeTabBorder, 0);
        Grid.SetColumn(_tabClusterHost, 1);
        Grid.SetColumn(rightTools, 2);
        chromeGrid.Children.Add(_homeTabBorder);
        chromeGrid.Children.Add(_tabClusterHost);
        chromeGrid.Children.Add(rightTools);

        _chromeBar = new Border
        {
            Height = 40,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = chromeGrid
        };
        _chromeBar[!Border.BackgroundProperty] = _chromeBar.GetResourceObservable("ChromeBgBrush").ToBinding();
        _chromeBar[!Border.BorderBrushProperty] = _chromeBar.GetResourceObservable("DividerBrush").ToBinding();
        DockPanel.SetDock(_chromeBar, Dock.Top);
        root.Children.Add(_chromeBar);

        // 2. ENRICHED 28px BOTTOM STATUS BAR (Loader/Message | Live Bell Pill | School | Update)
        _statusBellDot = new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(4),
            VerticalAlignment = VerticalAlignment.Center
        };
        _statusBellDot[!Border.BackgroundProperty] = _statusBellDot.GetResourceObservable("MutedTextBrush").ToBinding();
        _statusBellIcon = AppIcons.Create(AppIconKey.BellOff, 13);

        var statusBellBtn = new Button
        {
            Classes = { "ghost", "compact" },
            Padding = new Thickness(8, 2),
            MinHeight = 22,
            Height = 22,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _statusBellDot, _statusBellIcon, _statusBellText }
            }
        };
        ToolTip.SetTip(statusBellBtn, "Ders ve Zil Planı'nı aç");
        statusBellBtn.Click += (_, _) => OpenNewBellScheduleTab();

        var schoolIcon = AppIcons.Create(AppIconKey.School, 13);
        var statusSchoolBtn = new Button
        {
            Classes = { "ghost", "compact" },
            Padding = new Thickness(8, 2),
            MinHeight = 22,
            Height = 22,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { schoolIcon, _statusSchoolText }
            }
        };
        ToolTip.SetTip(statusSchoolBtn, "Okul Profili ve Logo ayarlarını aç");
        statusSchoolBtn.Click += (_, _) => OpenSettingsTab(SettingsSection.SchoolProfile);

        var statusSep = new Border
        {
            Width = 1,
            Height = 13,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0)
        };
        statusSep[!Border.BackgroundProperty] = statusSep.GetResourceObservable("DividerBrush").ToBinding();

        _statusUpdateBtn = UiHelpers.MakeIconButton(AppIconKey.Update, "Güncelleme", "secondary compact",
            () => OpenSettingsTab(SettingsSection.Updates), "Yeni sürüm detaylarını görüntüle", 12);
        _statusUpdateBtn.Padding = new Thickness(8, 2);
        _statusUpdateBtn.MinHeight = 22;
        _statusUpdateBtn.Height = 22;
        _statusUpdateBtn.FontSize = 11;
        _statusUpdateBtn.IsVisible = false;

        var statusRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { statusBellBtn, statusSep, statusSchoolBtn, _statusUpdateBtn }
        };

        var statusBarInner = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(statusRight, Dock.Right);
        statusBarInner.Children.Add(statusRight);
        statusBarInner.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { _statusLoader, _statusText }
        });

        var statusBar = new Border
        {
            Height = 28,
            Padding = new Thickness(12, 0, 8, 0),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = statusBarInner
        };
        statusBar[!Border.BackgroundProperty] = statusBar.GetResourceObservable("ChromeBgBrush").ToBinding();
        statusBar[!Border.BorderBrushProperty] = statusBar.GetResourceObservable("DividerBrush").ToBinding();
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);

        // 3. DOCK DROP HIGHLIGHT BANNER + ACTIVE CONTENT HOST
        var dockIcon = AppIcons.Create(AppIconKey.DockIn, 14);
        dockIcon[!VectorIcon.IconBrushProperty] = dockIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        var dockLabel = new TextBlock
        {
            Text = "Sekmeyi ana pencereye eklemek için buraya bırakın",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        dockLabel[!TextBlock.ForegroundProperty] = dockLabel.GetResourceObservable("AccentTextBrush").ToBinding();
        _dockDropBanner = new Border
        {
            Margin = new Thickness(10, 4, 10, 0),
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.5),
            IsVisible = false,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { dockIcon, dockLabel }
            }
        };
        _dockDropBanner[!Border.BackgroundProperty] = _dockDropBanner.GetResourceObservable("AccentSoftBrush").ToBinding();
        _dockDropBanner[!Border.BorderBrushProperty] = _dockDropBanner.GetResourceObservable("AccentBrush").ToBinding();
        DockPanel.SetDock(_dockDropBanner, Dock.Top);
        root.Children.Add(_dockDropBanner);

        _activeContentHost.Content = _homeView;
        UpdateTabSelectionVisuals();
        root.Children.Add(_activeContentHost);

        var hostGrid = new Grid();
        hostGrid.Children.Add(_themeBackdrop);
        hostGrid.Children.Add(root);
        Content = hostGrid;

        // Wire HomeView events & apply dynamic settings
        _homeView.SetRoleFilter(_settings.RoleFilter, raiseEvent: false);
        _homeView.ApplySettings(_settings);
        _homeView.RoleFilterChanged += role =>
        {
            _settings.RoleFilter = role;
            AppSettingsStore.Save(_settings);
        };
        _homeView.OpenSettingsRequested += () => OpenSettingsTab(SettingsSection.General);
        _homeView.OpenSchoolProfileRequested += () => OpenSettingsTab(SettingsSection.SchoolProfile);
        _homeView.OpenModulesSettingsRequested += () => OpenSettingsTab(SettingsSection.Modules);
        _homeView.OpenUpdatesRequested += () => OpenSettingsTab(SettingsSection.Updates);
        _homeView.DismissUpdateRequested += ver =>
        {
            _settings.SkippedUpdateVersion = ver;
            _statusUpdateBtn.IsVisible = false;
            AppSettingsStore.Save(_settings);
        };
        _homeView.OpenExternalFileRequested += () => _ = OpenExternalFileDialogAsync();
        _homeView.OpenProjectRequested += () => _ = OpenProjectDialogAsync();
        _homeView.OpenRecentFileRequested += p => _ = OpenFileByPathAsync(p);
        _homeView.RemoveRecentFileRequested += RemoveRecentFile;
        _homeView.ClearRecentFilesRequested += ClearRecentFiles;
        _homeView.NewCeremonyConsoleRequested += () => OpenCeremonyConsoleTab();
        _homeView.NewPresentationRequested += () => OpenNewDesignTab(PagePreset.Presentation_16_9);
        _homeView.NewPosterA4Requested += () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş");
        _homeView.NewPhotoEditorRequested += () => OpenNewPhotoEditorTab();
        _homeView.NewMediaDownloaderRequested += () => OpenNewMediaDownloaderTab();
        _homeView.NewBellScheduleRequested += () => OpenNewBellScheduleTab();
        _homeView.NewTimetableRequested += () => OpenNewTimetableTab();
        _homeView.NewPetitionRequested += () => OpenNewPetitionTab();
        _homeView.NewExamSeatingRequested += () => OpenNewExamSeatingTab();
        _homeView.NewDutyRosterRequested += () => OpenNewDutyRosterTab();
        _homeView.NewQrCodeRequested += () => OpenNewQrCodeTab();

        // Keyboard shortcuts (Pro power-user ergonomics)
        KeyDown += OnShellKeyDown;

        // Auto-Save Crash Recovery Timer (configurable via Settings)
        int autoSaveSecs = _settings.AutoSaveIntervalSeconds;
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(autoSaveSecs > 0 ? autoSaveSecs : 60) };
        _autoSaveTimer.Tick += (_, _) => PerformAutoSaveBackup();
        if (autoSaveSecs > 0) _autoSaveTimer.Start();

        // 1s Live Status Strip + Tray Tooltip Timer
        _uiStatusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _uiStatusTimer.Tick += (_, _) => RefreshLiveStatus();
        _uiStatusTimer.Start();

        SetupTrayIcon();
        LoadRecentFiles();
        RefreshLiveStatus();

        Opened += async (_, _) =>
        {
            try
            {
                if (Program.WindowWidth is null && Program.WindowHeight is null)
                {
                    if (_settings.RememberWindowBounds && _settings.SavedWindowWidth >= 640 && _settings.SavedWindowHeight >= 480)
                    {
                        Width = _settings.SavedWindowWidth;
                        Height = _settings.SavedWindowHeight;
                    }

                    UiHelpers.ClampToWorkingArea(this, 640, 480, 24);
                }

                if (Program.IsDuplicateInstance)
                {
                    await UiHelpers.ShowInfoAsync(this, "Uygulama Zaten Açık",
                        "Okul Stüdyo zaten çalışıyor (sistem tepsisini veya açık pencereyi kontrol edin).\nİkinci zil motorunu önlemek için bu pencere kapatılacaktır.");
                    _forceQuit = true;
                    _closingConfirmed = true;
                    Close();
                    return;
                }

                await Task.Run(() => BellSoundSynthesizer.EnsureBuiltInSounds());
                bool hadBellConfig = File.Exists(BellScheduleEngine.GetConfigPath());
                _bell.Plan.EnsureInitializedWithDefaults();
                if (!hadBellConfig)
                {
                    await Task.Run(() => _bell.SaveToDisk());
                }
                _audio.VolumePercent = _bell.Plan.VolumePercent;
                _bell.StartMonitoring();
                RefreshLiveStatus();

                if (!string.IsNullOrEmpty(Program.ScreenshotOutDir))
                {
                    await CaptureScreenshotsAsync(Program.ScreenshotOutDir);
                    return;
                }

                if (!_settings.FirstRunCompleted)
                {
                    await FirstRunSetupDialog.ShowAsync(this, _settings, _schoolProfile);
                    _schoolProfile = SchoolProfileStore.Load();
                    ApplyAppSettings(_settings, saveToDisk: false);
                    RefreshLiveStatus();
                }

                await CheckAutoSaveRecoveryAsync();

                if (!string.IsNullOrEmpty(Program.StartupFilePath))
                {
                    await OpenFileByPathAsync(Program.StartupFilePath);
                }
                else if (AppModuleCatalog.TryParseId(_settings.StartupPage, out var startMod)
                         && AppModuleCatalog.IsEnabled(_settings, startMod))
                {
                    OpenModuleById(startMod);
                }

                if (Program.StartMinimizedToTray && _trayRegistered && _bell.Plan.Active)
                {
                    HideToTray();
                }

                if (_settings.CheckUpdatesOnStartup)
                {
                    _ = RunStartupUpdateCheckAsync();
                }
            }
            catch (Exception ex)
            {
                _statusText.Text = "Başlatma uyarısı: " + ex.Message;
            }
        };

        Closing += OnWindowClosing;
    }

    private void SyncThemeBackdrop(AppTheme theme)
    {
        var preset = ThemeManager.GetGradientPreset(theme);
        _themeBackdrop.Preset = preset;
        _themeBackdrop.IsVisible = preset != TexturedGradientPreset.None;
    }

    private void OnShellKeyDown(object? sender, KeyEventArgs e)
    {
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrl && e.Key is Key.T or Key.N)
        {
            _newTabMenu.Open(_btnNewTab);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.W && _activeEntry is not null)
        {
            _ = CloseEntryAsync(_activeEntry);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.O)
        {
            _ = OpenExternalFileDialogAsync();
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.OemComma)
        {
            OpenSettingsTab(SettingsSection.General);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.Tab)
        {
            CycleTabs(forward: !shift);
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key >= Key.D1 && e.Key <= Key.D9)
        {
            int idx = e.Key - Key.D1;
            if (idx == 0)
            {
                SelectHomeTab();
            }
            else
            {
                var docked = GetDockedEntriesInVisualOrder();
                if (idx - 1 < docked.Count)
                    SelectEntry(docked[idx - 1]);
            }
            e.Handled = true;
            return;
        }
        if (ctrl && e.Key == Key.S)
        {
            if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, shift);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F5)
        {
            if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex);
            e.Handled = true;
        }
    }

    private void CycleTabs(bool forward)
    {
        var docked = GetDockedEntriesInVisualOrder();
        int total = docked.Count + 1;
        if (total <= 1) return;

        int cur = _activeEntry is null ? 0 : docked.IndexOf(_activeEntry) + 1;
        if (cur < 0) cur = 0;
        int next = forward ? (cur + 1) % total : (cur - 1 + total) % total;

        if (next == 0) SelectHomeTab();
        else SelectEntry(docked[next - 1]);
    }

    private List<WorkspaceTabEntry> GetDockedEntriesInVisualOrder()
    {
        var list = new List<WorkspaceTabEntry>();
        foreach (var child in _tabStripPanel.Children)
        {
            if (child is Border b && b.Tag is WorkspaceTabEntry entry && !entry.IsDetached)
                list.Add(entry);
        }
        return list;
    }

    private bool _updatingTabScroll;

    private void UpdateTabScrollButtons()
    {
        if (_updatingTabScroll) return;
        _updatingTabScroll = true;
        try
        {
            double hostW = _tabClusterHost.Bounds.Width;
            if (hostW <= 0) return;

            double desiredW = _tabStripPanel.DesiredSize.Width;
            double plusReserve = 42;
            bool overflowing = desiredW > hostW - plusReserve + 1;

            _tabScrollLeftBtn.IsVisible = overflowing;
            _tabScrollRightBtn.IsVisible = overflowing;

            double reserve = overflowing ? 104 : plusReserve;
            double newMaxW = Math.Max(60, hostW - reserve);
            if (Math.Abs(_tabStripScroll.MaxWidth - newMaxW) > 0.5)
                _tabStripScroll.MaxWidth = newMaxW;

            if (overflowing)
            {
                double maxOff = Math.Max(0, _tabStripScroll.Extent.Width - _tabStripScroll.Viewport.Width);
                _tabScrollLeftBtn.IsEnabled = _tabStripScroll.Offset.X > 1;
                _tabScrollRightBtn.IsEnabled = _tabStripScroll.Offset.X < maxOff - 1;
            }
        }
        finally
        {
            _updatingTabScroll = false;
        }
    }

    private void UpdateTabSelectionVisuals()
    {
        bool homeActive = _activeEntry is null;
        SetShellTabActive(_homeTabBorder, homeActive);
        _homeTabIcon.IconBrush = UiHelpers.GetBrush(_homeTabIcon, homeActive ? "AccentTextBrush" : "MutedTextBrush", homeActive ? "#1D4ED8" : "#52627A");
        _homeTabLabel.Foreground = UiHelpers.GetBrush(_homeTabLabel, homeActive ? "PrimaryTextBrush" : "MutedTextBrush", homeActive ? "#0F172A" : "#52627A");

        foreach (var child in _tabStripPanel.Children)
        {
            if (child is not Border tabBorder || tabBorder.Tag is not WorkspaceTabEntry entry) continue;
            bool isActive = ReferenceEquals(entry, _activeEntry);
            SetShellTabActive(tabBorder, isActive);
            if (entry.DockedTitleBlock is { } tb)
            {
                tb.Foreground = UiHelpers.GetBrush(tb, isActive ? "PrimaryTextBrush" : "MutedTextBrush", isActive ? "#0F172A" : "#52627A");
                tb.FontWeight = isActive ? FontWeight.SemiBold : FontWeight.Medium;
            }
            if (tabBorder.Child is StackPanel row && row.Children.Count > 0 && row.Children[0] is VectorIcon vi)
            {
                vi.IconBrush = UiHelpers.GetBrush(vi, isActive ? "AccentTextBrush" : "MutedTextBrush", isActive ? "#1D4ED8" : "#52627A");
            }
        }
    }

    private static void SetShellTabActive(Border tabBorder, bool active)
    {
        if (active)
        {
            if (!tabBorder.Classes.Contains("shellTabActive"))
                tabBorder.Classes.Add("shellTabActive");
        }
        else
        {
            tabBorder.Classes.Remove("shellTabActive");
        }
    }

    private void SelectHomeTab()
    {
        _activeEntry = null;
        _activeContentHost.Content = _homeView;
        UpdateTabSelectionVisuals();
    }

    private void SelectEntry(WorkspaceTabEntry entry)
    {
        if (entry.IsDetached && entry.DetachedWindow is { } win)
        {
            if (!win.IsVisible) win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Activate();
            return;
        }

        _activeEntry = entry;
        _activeContentHost.Content = entry.Content;
        if (entry.Content is SlideEditorView ed)
            _lastActiveDesign = ed;
        UpdateTabSelectionVisuals();
        entry.DockedTabElement?.BringIntoView();
        Dispatcher.UIThread.Post(UpdateTabScrollButtons, DispatcherPriority.Render);
    }

    private void RebuildMenuBar()
    {
        var items = new List<Control>
        {
            UiHelpers.MakeMenuItem("Dosya Aç...", () => _ = OpenExternalFileDialogAsync(), AppIconKey.FolderOpen, "Ctrl+O"),
            UiHelpers.MakeMenuItem("Kaydet", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, false); }, AppIconKey.Save, "Ctrl+S"),
            UiHelpers.MakeMenuItem("Farklı Kaydet...", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, true); }, AppIconKey.Save, "Ctrl+Shift+S"),
            new Separator(),
            UiHelpers.MakeMenuItem("Sunumu Başlat", () => { if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex); }, AppIconKey.Play, "F5"),
            new Separator()
        };

        var auditoriumMods = AppModuleCatalog.All.Where(m => m.Group == "Auditorium" && AppModuleCatalog.IsEnabled(_settings, m.Id)).ToList();
        if (auditoriumMods.Count > 0)
        {
            var sub = new List<Control>();
            foreach (var m in auditoriumMods)
                sub.Add(UiHelpers.MakeMenuItem(m.Title, () => OpenModuleById(m.Id), AppIcons.ForModule(m.Id)));
            items.Add(new MenuItem { Header = "Konferans & Medya", Icon = AppIcons.Create(AppIconKey.Stage, 14), ItemsSource = sub });
        }

        var adminMods = AppModuleCatalog.All.Where(m => m.Group == "Admin" && AppModuleCatalog.IsEnabled(_settings, m.Id)).ToList();
        if (adminMods.Count > 0)
        {
            var sub = new List<Control>();
            foreach (var m in adminMods)
                sub.Add(UiHelpers.MakeMenuItem(m.Title, () => OpenModuleById(m.Id), AppIcons.ForModule(m.Id)));
            items.Add(new MenuItem { Header = "Okul İdaresi", Icon = AppIcons.Create(AppIconKey.School, 14), ItemsSource = sub });
        }

        items.Add(new Separator());
        items.Add(UiHelpers.MakeMenuItem("Ayarlar", () => OpenSettingsTab(SettingsSection.General), AppIconKey.Settings, "Ctrl+,"));
        items.Add(UiHelpers.MakeMenuItem("Okul Profili ve Logo", () => OpenSettingsTab(SettingsSection.SchoolProfile), AppIconKey.School));
        items.Add(UiHelpers.MakeMenuItem("Modülleri Yönet", () => OpenSettingsTab(SettingsSection.Modules), AppIconKey.Shapes));
        items.Add(UiHelpers.MakeMenuItem("Depolama ve Yedekleme", () => OpenSettingsTab(SettingsSection.StorageTools), AppIconKey.HardDrive));
        items.Add(UiHelpers.MakeMenuItem("Güncellemeleri Denetle", () => OpenSettingsTab(SettingsSection.Updates), AppIconKey.Update));
        items.Add(UiHelpers.MakeMenuItem("İlk Kurulum Sihirbazı...", () => _ = RerunSetupWizardAsync(), AppIconKey.Wizard));
        items.Add(new Separator());
        items.Add(UiHelpers.MakeMenuItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); }, AppIconKey.Close));

        _mainMenu.ItemsSource = items;
    }

    private void RebuildNewTabMenu()
    {
        var items = new List<Control>();

        void AddIfEnabled(AppModuleId id, string label, Action open)
        {
            if (AppModuleCatalog.IsEnabled(_settings, id))
                items.Add(UiHelpers.MakeMenuItem(label, open, AppIcons.ForModule(id)));
        }

        AddIfEnabled(AppModuleId.CeremonyConsole, "Tören ve Sahne Masası", () => OpenCeremonyConsoleTab());
        AddIfEnabled(AppModuleId.Presentation, "Yeni Sunum / Tasarım", () => OpenNewDesignTab(PagePreset.Presentation_16_9));
        AddIfEnabled(AppModuleId.PosterA4, "A4 Afiş / Belge", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş"));
        AddIfEnabled(AppModuleId.PhotoEditor, "Fotoğraf Editörü", () => OpenNewPhotoEditorTab());
        AddIfEnabled(AppModuleId.MediaDownloader, "Video / Ses İndirici", () => OpenNewMediaDownloaderTab());

        int firstGroupCount = items.Count;
        int secondGroupStart = items.Count;
        AddIfEnabled(AppModuleId.BellSchedule, "Ders ve Zil Planı", () => OpenNewBellScheduleTab());
        AddIfEnabled(AppModuleId.Timetable, "Sınıf Ders Programı", () => OpenNewTimetableTab());
        AddIfEnabled(AppModuleId.Petition, "Dilekçe Taslağı", () => OpenNewPetitionTab());
        AddIfEnabled(AppModuleId.ExamSeating, "Kelebek Sınav Planı", () => OpenNewExamSeatingTab());
        AddIfEnabled(AppModuleId.DutyRoster, "Nöbet Çizelgesi", () => OpenNewDutyRosterTab());
        AddIfEnabled(AppModuleId.QrCode, "QR Kod Oluşturucu", () => OpenNewQrCodeTab());

        if (firstGroupCount > 0 && items.Count > secondGroupStart)
            items.Insert(firstGroupCount, new Separator());

        if (items.Count > 0)
            items.Add(new Separator());

        items.Add(UiHelpers.MakeMenuItem("Dosya Aç...", () => _ = OpenExternalFileDialogAsync(), AppIconKey.FolderOpen, "Ctrl+O"));
        items.Add(UiHelpers.MakeMenuItem("Ayarlar", () => OpenSettingsTab(SettingsSection.General), AppIconKey.Settings, "Ctrl+,"));

        _newTabMenu.ItemsSource = items;
    }

    private void ApplyAppSettings(AppSettings updated, bool saveToDisk = true)
    {
        _settings = updated.Clone();
        _settings.ThemeIndex = ThemeManager.NormalizeThemeIndex(_settings.ThemeIndex);
        if (saveToDisk)
            AppSettingsStore.Save(_settings);

        UiHelpers.DefaultExportDirectory = _settings.LastExportDirectory;

        ThemeManager.ApplyTheme((AppTheme)_settings.ThemeIndex);
        UpdateTabSelectionVisuals();

        _homeView.SetRoleFilter(_settings.RoleFilter, raiseEvent: false);
        _homeView.ApplySettings(_settings);
        RebuildNewTabMenu();
        RebuildMenuBar();

        if (_settings.AutoSaveIntervalSeconds <= 0)
        {
            _autoSaveTimer.Stop();
        }
        else
        {
            _autoSaveTimer.Interval = TimeSpan.FromSeconds(_settings.AutoSaveIntervalSeconds);
            _autoSaveTimer.Start();
        }

        SyncOpenSettingsViews();
    }

    private void SyncOpenSettingsViews()
    {
        foreach (var entry in _entries)
        {
            if (entry.Content is SettingsView sv)
                sv.SyncSettings(_settings);
        }
    }

    private async Task RunStartupUpdateCheckAsync()
    {
        try
        {
            var res = await AppUpdateService.CheckForUpdateAsync();
            if (!res.Success || !res.HasUpdate) return;
            _latestUpdateCheck = res;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                foreach (var entry in _entries)
                {
                    if (entry.Content is SettingsView sv)
                        sv.SetUpdateCheckResult(res);
                }

                if (!string.Equals(_settings.SkippedUpdateVersion, res.LatestVersion, StringComparison.OrdinalIgnoreCase))
                {
                    _homeView.ShowUpdateBanner(res.LatestVersion);
                    _statusUpdateBtn.Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 4,
                        Children =
                        {
                            AppIcons.Create(AppIconKey.Update, 12),
                            new TextBlock { Text = $"v{res.LatestVersion}", FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
                        }
                    };
                    _statusUpdateBtn.IsVisible = true;
                }
            });
        }
        catch { }
    }

    private async Task RerunSetupWizardAsync()
    {
        try
        {
            if (await FirstRunSetupDialog.ShowAsync(this, _settings, _schoolProfile))
            {
                _schoolProfile = SchoolProfileStore.Load();
                ApplyAppSettings(_settings, saveToDisk: false);
                RefreshLiveStatus();
                foreach (var entry in _entries)
                {
                    if (entry.Content is SettingsView sv)
                        sv.ReloadFromDisk(_settings);
                }
                _statusText.Text = "Kurulum sihirbazı ayarları uygulandı.";
            }
        }
        catch (Exception ex)
        {
            _statusText.Text = "Kurulum sihirbazı hatası: " + ex.Message;
        }
    }

    private void OpenModuleById(AppModuleId id)
    {
        switch (id)
        {
            case AppModuleId.CeremonyConsole: OpenCeremonyConsoleTab(); break;
            case AppModuleId.Presentation: OpenNewDesignTab(PagePreset.Presentation_16_9); break;
            case AppModuleId.PosterA4: OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş"); break;
            case AppModuleId.PhotoEditor: OpenNewPhotoEditorTab(); break;
            case AppModuleId.MediaDownloader: OpenNewMediaDownloaderTab(); break;
            case AppModuleId.BellSchedule: OpenNewBellScheduleTab(); break;
            case AppModuleId.Timetable: OpenNewTimetableTab(); break;
            case AppModuleId.Petition: OpenNewPetitionTab(); break;
            case AppModuleId.ExamSeating: OpenNewExamSeatingTab(); break;
            case AppModuleId.DutyRoster: OpenNewDutyRosterTab(); break;
            case AppModuleId.QrCode: OpenNewQrCodeTab(); break;
        }
    }

    private Border CreateDockedTabElement(WorkspaceTabEntry entry)
    {
        var icon = AppIcons.Create(entry.IconKey, 14);
        var titleBlock = new TextBlock
        {
            Text = entry.DisplayTitle,
            FontSize = 12,
            MaxWidth = 126,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(titleBlock, entry.DisplayTitle);

        var headerRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerRow.Children.Add(icon);
        headerRow.Children.Add(titleBlock);

        if (entry.CanDetach)
        {
            var popOutBtn = new Button
            {
                Content = AppIcons.Create(AppIconKey.PopOut, 11),
                Classes = { "tabIconBtn" },
                Margin = new Thickness(2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            ToolTip.SetTip(popOutBtn, "Ayrı pencerede aç");
            popOutBtn.Click += (_, _) => DetachEntry(entry, null);
            headerRow.Children.Add(popOutBtn);
        }

        var closeBtn = new Button
        {
            Content = AppIcons.Create(AppIconKey.Close, 11),
            Classes = { "tabIconBtn" },
            Margin = new Thickness(entry.CanDetach ? 0 : 2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(closeBtn, "Sekmeyi kapat (Ctrl+W)");
        closeBtn.Click += async (_, _) =>
        {
            try { await CloseEntryAsync(entry); }
            catch (Exception ex) { _statusText.Text = "Sekme kapatma hatası: " + ex.Message; }
        };
        headerRow.Children.Add(closeBtn);

        var tabBorder = new Border
        {
            Classes = { "shellTab" },
            MinWidth = 104,
            MaxWidth = 224,
            Tag = entry,
            Child = headerRow
        };

        var menuItems = new List<Control>();
        if (entry.CanDetach)
            menuItems.Add(UiHelpers.MakeMenuItem("Yeni Pencerede Aç", () => DetachEntry(entry, null), AppIconKey.PopOut));
        menuItems.Add(UiHelpers.MakeMenuItem("Sekmeyi Kapat", () => _ = CloseEntryAsync(entry), AppIconKey.Close, "Ctrl+W"));
        menuItems.Add(UiHelpers.MakeMenuItem("Diğer Sekmeleri Kapat", () => _ = CloseOtherEntriesAsync(entry), AppIconKey.Trash));
        tabBorder.ContextMenu = new ContextMenu { ItemsSource = menuItems };

        tabBorder.PointerPressed += (_, e) => OnTabHeaderPointerPressed(entry, tabBorder, e);
        tabBorder.PointerMoved += (_, e) => OnTabHeaderPointerMoved(entry, tabBorder, e);
        tabBorder.PointerReleased += (_, e) => OnTabHeaderPointerReleased(entry, tabBorder, e);
        tabBorder.PointerCaptureLost += (_, _) => CancelTabDrag();

        entry.DockedTabElement = tabBorder;
        entry.DockedTitleBlock = titleBlock;
        return tabBorder;
    }

    private async Task CloseOtherEntriesAsync(WorkspaceTabEntry keep)
    {
        var others = GetDockedEntriesInVisualOrder().Where(e => !ReferenceEquals(e, keep)).ToList();
        foreach (var other in others)
            await CloseEntryAsync(other);
        SelectEntry(keep);
    }

    private void OnTabHeaderPointerPressed(WorkspaceTabEntry entry, Border headerHost, PointerPressedEventArgs e)
    {
        if (entry.DockedTabElement is null)
            return;

        var point = e.GetCurrentPoint(headerHost);
        if (point.Properties.IsMiddleButtonPressed)
        {
            e.Handled = true;
            _ = CloseEntryAsync(entry);
            return;
        }
        if (!point.Properties.IsLeftButtonPressed || UiHelpers.IsInsideVisual<Button>(e.Source, headerHost))
            return;

        SelectEntry(entry);
        _draggingEntry = entry;
        _dragStartLocal = e.GetPosition(this);
        _dragMoved = false;
        _isTearOffActive = false;
        e.Pointer.Capture(headerHost);
    }

    private void OnTabHeaderPointerMoved(WorkspaceTabEntry entry, Border headerHost, PointerEventArgs e)
    {
        if (!ReferenceEquals(_draggingEntry, entry) || entry.DockedTabElement is null)
            return;

        var posInWindow = e.GetPosition(this);
        double dx = posInWindow.X - _dragStartLocal.X;
        double dy = posInWindow.Y - _dragStartLocal.Y;
        if (!_dragMoved && Math.Sqrt(dx * dx + dy * dy) < 8.0)
            return;

        _dragMoved = true;
        var screenPt = headerHost.PointToScreen(e.GetPosition(headerHost));
        bool isOutsideWindow = posInWindow.X < 0
                               || posInWindow.Y < 0
                               || posInWindow.X > Bounds.Width
                               || posInWindow.Y > Bounds.Height;

        bool shouldTearOff = entry.CanDetach
                             && TabDragGeometry.ShouldTearOff(_dragStartLocal.Y, posInWindow.Y, 48.0, isOutsideWindow);

        if (shouldTearOff)
        {
            _isTearOffActive = true;
            if (_dragPreviewWindow is null)
            {
                _dragPreviewWindow = new TabDragPreviewWindow(entry.DisplayTitle, entry.IconKey);
                _dragPreviewWindow.Show();
            }
            else
            {
                _dragPreviewWindow.UpdateTitle(entry.DisplayTitle);
            }
            _dragPreviewWindow.MoveNear(screenPt);
            e.Handled = true;
            return;
        }

        if (_isTearOffActive)
        {
            _isTearOffActive = false;
            CloseDragPreview();
        }

        var tabElements = new List<Border>(_tabStripPanel.Children.Count + 1) { _homeTabBorder };
        foreach (var child in _tabStripPanel.Children)
        {
            if (child is Border b)
                tabElements.Add(b);
        }

        int currentIndex = tabElements.IndexOf(entry.DockedTabElement);
        if (currentIndex < 1)
            return;

        var spans = new List<TabSpan>(tabElements.Count);
        foreach (var el in tabElements)
        {
            var pt = el.TranslatePoint(new Point(0, 0), _chromeBar) ?? new Point(0, 0);
            spans.Add(new TabSpan(pt.X, Math.Max(1, el.Bounds.Width)));
        }

        int targetIndex = TabDragGeometry.ComputeReorderTargetIndex(
            e.GetPosition(_chromeBar).X,
            spans,
            currentIndex,
            pinnedPrefixCount: 1);

        if (targetIndex != currentIndex)
        {
            var el = entry.DockedTabElement;
            _tabStripPanel.Children.RemoveAt(currentIndex - 1);
            _tabStripPanel.Children.Insert(targetIndex - 1, el);
            SelectEntry(entry);
        }
        e.Handled = true;
    }

    private void OnTabHeaderPointerReleased(WorkspaceTabEntry entry, Border headerHost, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(_draggingEntry, entry))
            return;

        bool doTearOff = _isTearOffActive && entry.CanDetach;
        var screenPt = headerHost.PointToScreen(e.GetPosition(headerHost));
        e.Pointer.Capture(null);
        CancelTabDrag();

        if (doTearOff)
        {
            DetachEntry(entry, screenPt);
            e.Handled = true;
        }
    }

    private void CloseDragPreview()
    {
        if (_dragPreviewWindow is null)
            return;
        try { _dragPreviewWindow.Close(); } catch { }
        _dragPreviewWindow = null;
    }

    private void CancelTabDrag()
    {
        _draggingEntry = null;
        _dragMoved = false;
        _isTearOffActive = false;
        CloseDragPreview();
    }

    private WorkspaceTabEntry AddClosableTab(string title, Control content, bool canDetach = true, AppIconKey iconKey = AppIconKey.FileText)
    {
        var entry = new WorkspaceTabEntry(content, title, canDetach, iconKey);
        _entries.Add(entry);
        var tab = CreateDockedTabElement(entry);
        _tabStripPanel.Children.Add(tab);
        SelectEntry(entry);
        Dispatcher.UIThread.Post(UpdateTabScrollButtons, DispatcherPriority.Background);
        return entry;
    }

    private async Task CloseEntryAsync(WorkspaceTabEntry entry)
    {
        if (entry.IsDetached)
        {
            entry.DetachedWindow?.Close();
            return;
        }

        if (entry.Content is SlideEditorView ed)
        {
            if (!await ConfirmCloseDesignAsync(ed)) return;
            RemoveRecoveryFile(ed);
            if (ReferenceEquals(_lastActiveDesign, ed))
                _lastActiveDesign = null;
        }

        bool wasActive = ReferenceEquals(_activeEntry, entry);
        int prevStripIdx = entry.DockedTabElement is { } el ? _tabStripPanel.Children.IndexOf(el) : -1;

        if (entry.DockedTabElement is { } tab)
        {
            _tabStripPanel.Children.Remove(tab);
            entry.DockedTabElement = null;
            entry.DockedTitleBlock = null;
        }

        _entries.Remove(entry);

        if (wasActive)
        {
            var remaining = GetDockedEntriesInVisualOrder();
            if (remaining.Count == 0)
                SelectHomeTab();
            else
                SelectEntry(remaining[Math.Clamp(prevStripIdx - 1, 0, remaining.Count - 1)]);
        }

        if (entry.Content is IDisposable disp)
        {
            disp.Dispose();
        }
        Dispatcher.UIThread.Post(UpdateTabScrollButtons, DispatcherPriority.Background);
    }

    internal void DetachEntry(WorkspaceTabEntry entry, PixelPoint? dropScreenPoint)
    {
        if (!entry.CanDetach || entry.IsDetached)
            return;

        bool wasActive = ReferenceEquals(_activeEntry, entry);
        int prevStripIdx = entry.DockedTabElement is { } el ? _tabStripPanel.Children.IndexOf(el) : -1;

        if (entry.DockedTabElement is { } oldTab)
        {
            _tabStripPanel.Children.Remove(oldTab);
            entry.DockedTabElement = null;
            entry.DockedTitleBlock = null;
        }

        if (wasActive)
        {
            var remaining = GetDockedEntriesInVisualOrder();
            if (remaining.Count == 0)
                SelectHomeTab();
            else
                SelectEntry(remaining[Math.Clamp(prevStripIdx - 1, 0, remaining.Count - 1)]);
        }

        var win = new DetachedTabWindow(entry, this);
        entry.DetachedWindow = win;

        var targetScreen = dropScreenPoint is { } pt
            ? (Screens.ScreenFromPoint(pt) ?? Screens.ScreenFromWindow(this) ?? Screens.Primary)
            : (Screens.ScreenFromWindow(this) ?? Screens.Primary);

        if (targetScreen is not null)
        {
            double scale = targetScreen.Scaling > 0 ? targetScreen.Scaling : 1.0;
            var wa = targetScreen.WorkingArea;
            double maxDipW = Math.Max(win.MinWidth, wa.Width / scale - 24);
            double maxDipH = Math.Max(win.MinHeight, wa.Height / scale - 24);
            win.Width = Math.Min(win.Width, maxDipW);
            win.Height = Math.Min(win.Height, maxDipH);

            int winPxW = (int)Math.Round(win.Width * scale);
            int winPxH = (int)Math.Round(win.Height * scale);
            int desiredX = dropScreenPoint is { } dpt
                ? dpt.X - (int)(winPxW * 0.25)
                : Position.X + 36;
            int desiredY = dropScreenPoint is { } dpt2
                ? dpt2.Y - 20
                : Position.Y + 36;

            var (cx, cy) = TabDragGeometry.ClampWindowPosition(
                desiredX, desiredY, winPxW, winPxH,
                wa.X, wa.Y, wa.Width, wa.Height);
            win.Position = new PixelPoint(cx, cy);
        }
        else
        {
            win.Position = new PixelPoint(Position.X + 36, Position.Y + 36);
        }

        if (entry.Content is SlideEditorView ed)
            _lastActiveDesign = ed;

        win.Show();
        win.Activate();
        UiHelpers.ClampToWorkingArea(win, 760, 480, 24);
        _statusText.Text = $"“{entry.BaseTitle}” ayrı pencerede açıldı.";
        Dispatcher.UIThread.Post(UpdateTabScrollButtons, DispatcherPriority.Background);
    }

    internal void RedockEntry(WorkspaceTabEntry entry, int? insertIndex = null)
    {
        if (!entry.IsDetached || entry.DetachedWindow is null)
            return;

        var win = entry.DetachedWindow;
        entry.DetachedWindow = null;
        _hiddenForTray.Remove(win);
        win.DetachContentForRedock();

        var tab = CreateDockedTabElement(entry);
        int stripCount = _tabStripPanel.Children.Count;
        int targetStripIdx = insertIndex is { } idx
            ? Math.Clamp(idx - 1, 0, stripCount)
            : stripCount;
        _tabStripPanel.Children.Insert(targetStripIdx, tab);
        SelectEntry(entry);

        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        _statusText.Text = $"“{entry.BaseTitle}” ana pencereye geri alındı.";
        Dispatcher.UIThread.Post(UpdateTabScrollButtons, DispatcherPriority.Background);
    }

    internal void UnregisterClosedDetachedEntry(WorkspaceTabEntry entry)
    {
        if (entry.DetachedWindow is { } w)
            _hiddenForTray.Remove(w);
        entry.DetachedWindow = null;
        _entries.Remove(entry);

        if (entry.Content is SlideEditorView ed && ReferenceEquals(_lastActiveDesign, ed))
            _lastActiveDesign = null;
    }

    internal void NotifyDetachedWindowActivated(WorkspaceTabEntry entry)
    {
        if (entry.Content is SlideEditorView ed)
            _lastActiveDesign = ed;
    }

    internal bool ShouldConfirmUnsavedOnClose => _settings.ConfirmUnsavedOnClose;

    internal Task<bool> SaveDesignFromWindowAsync(SlideEditorView ed, bool forceSaveAs, Window owner) =>
        SaveDesignAsync(ed, forceSaveAs, owner);

    internal Task<bool> ConfirmCloseDesignFromWindowAsync(SlideEditorView ed, Window owner) =>
        ConfirmCloseDesignAsync(ed, owner);

    internal static void LaunchPresentationFromWindow(SlideEditorView ed, int startIndex) =>
        LaunchPresentation(ed, startIndex);

    internal static void RemoveRecoveryFileFor(SlideEditorView ed) =>
        RemoveRecoveryFile(ed);

    private bool IsScreenPointInDockZone(PixelPoint screenPoint)
    {
        if (!IsVisible || WindowState == WindowState.Minimized || _chromeBar.Bounds.Width <= 0)
            return false;

        double scale = RenderScaling > 0 ? RenderScaling : 1.0;
        var tabOrigin = _chromeBar.PointToScreen(new Point(0, 0));
        int left = tabOrigin.X;
        int top = tabOrigin.Y - (int)Math.Round(24 * scale);
        int width = (int)Math.Round(_chromeBar.Bounds.Width * scale);
        int height = (int)Math.Round(96 * scale);
        return TabDragGeometry.IsInDockZone(screenPoint.X, screenPoint.Y, left, top, width, height);
    }

    internal bool UpdateDockPreviewFromScreenPoint(PixelPoint screenPoint)
    {
        bool hit = IsScreenPointInDockZone(screenPoint);
        _dockDropBanner.IsVisible = hit;
        return hit;
    }

    internal void CompleteDockDropIfOver(PixelPoint screenPoint, WorkspaceTabEntry entry)
    {
        bool hit = IsScreenPointInDockZone(screenPoint);
        _dockDropBanner.IsVisible = false;
        if (!hit)
            return;

        double scale = RenderScaling > 0 ? RenderScaling : 1.0;
        var tabOrigin = _chromeBar.PointToScreen(new Point(0, 0));
        double localX = (screenPoint.X - tabOrigin.X) / scale;

        var tabElements = new List<Border>(_tabStripPanel.Children.Count + 1) { _homeTabBorder };
        foreach (var child in _tabStripPanel.Children)
        {
            if (child is Border b)
                tabElements.Add(b);
        }

        int insertIndex = tabElements.Count;
        if (tabElements.Count > 1)
        {
            var last = tabElements[^1];
            var lastPt = last.TranslatePoint(new Point(0, 0), _chromeBar) ?? new Point(0, 0);
            double lastRight = lastPt.X + last.Bounds.Width;
            if (localX <= lastRight)
            {
                var spans = new List<TabSpan>(tabElements.Count);
                foreach (var el in tabElements)
                {
                    var pt = el.TranslatePoint(new Point(0, 0), _chromeBar) ?? new Point(0, 0);
                    spans.Add(new TabSpan(pt.X, Math.Max(1, el.Bounds.Width)));
                }
                insertIndex = TabDragGeometry.ComputeReorderTargetIndex(localX, spans, tabElements.Count, pinnedPrefixCount: 1);
            }
        }

        RedockEntry(entry, insertIndex);
    }

    internal void HideDockPreview()
    {
        _dockDropBanner.IsVisible = false;
    }

    private void FocusEntry(WorkspaceTabEntry entry)
    {
        if (entry.IsDetached && entry.DetachedWindow is { } win)
        {
            if (!win.IsVisible) win.Show();
            if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
            win.Activate();
            return;
        }

        if (entry.DockedTabElement is not null)
        {
            SelectEntry(entry);
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }
    }

    private void OpenOwnedTab<T>(string title, Func<T> create, Action<T, WorkspaceTabEntry>? setup = null, bool canDetach = true, AppIconKey iconKey = AppIconKey.FileText) where T : Control, IDisposable
    {
        T? content = create();
        WorkspaceTabEntry? addedEntry = null;
        try
        {
            addedEntry = AddClosableTab(title, content, canDetach, iconKey);
            setup?.Invoke(content, addedEntry);
            content = null;
        }
        finally
        {
            if (content is not null)
            {
                if (addedEntry is not null)
                {
                    if (addedEntry.DockedTabElement is { } t)
                    {
                        _tabStripPanel.Children.Remove(t);
                    }
                    _entries.Remove(addedEntry);
                    SelectHomeTab();
                }
                content.Dispose();
            }
        }
    }

    public void OpenCeremonyConsoleTab(Action<CeremonyConsoleView>? configure = null)
    {
        foreach (var entry in _entries)
        {
            if (entry.Content is CeremonyConsoleView existing)
            {
                FocusEntry(entry);
                configure?.Invoke(existing);
                return;
            }
        }

        OpenOwnedTab("Tören & Sahne Masası",
            () => new CeremonyConsoleView(() => ActiveDesignView()?.ExportSlides() ?? new List<SlideData>()),
            (v, _) => configure?.Invoke(v),
            iconKey: AppIconKey.Stage);
    }

    public void OpenNewDesignTab(PagePreset preset = PagePreset.Presentation_16_9, string? title = null, Action<SlideEditorView>? configure = null)
    {
        _designCounter++;
        var tabTitle = string.IsNullOrWhiteSpace(title) ? $"Tasarım {_designCounter}" : title;
        var iconKey = preset == PagePreset.Poster_A4_Portrait ? AppIconKey.PosterA4 : AppIconKey.Presentation;
        OpenOwnedTab(tabTitle, () => new SlideEditorView(preset) { BaseTabTitle = tabTitle }, (ed, entry) =>
        {
            _lastActiveDesign = ed;
            ed.ModifiedChanged += _ =>
            {
                entry.BaseTitle = ed.BaseTabTitle;
                entry.RefreshHeaderTitle();
            };
            ed.SaveProjectRequested += () => _ = SaveDesignAsync(ed, false, TopLevel.GetTopLevel(ed) as Window);
            ed.SaveProjectAsRequested += () => _ = SaveDesignAsync(ed, true, TopLevel.GetTopLevel(ed) as Window);
            ed.StartPresentationRequested += idx => LaunchPresentation(ed, idx);
            ed.SendToCeremonyConsoleRequested += () =>
            {
                var deckTitle = ed.BaseTabTitle;
                var slides = ed.ExportSlides();
                OpenCeremonyConsoleTab(console => console.AddSlideDeckCue(deckTitle, slides));
                _statusText.Text = $"“{deckTitle}” Tören & Sahne Masası akışına eklendi.";
            };
            configure?.Invoke(ed);
            entry.BaseTitle = ed.BaseTabTitle;
            entry.RefreshHeaderTitle();
        }, iconKey: iconKey);
    }

    public void OpenNewPhotoEditorTab()
    {
        _photoCounter++;
        var title = _photoCounter == 1 ? "Fotoğraf Editörü" : $"Fotoğraf Editörü {_photoCounter}";
        OpenOwnedTab(title, () => new PhotoEditorView(), (v, _) =>
        {
            v.SendPhotoToActiveDesign += (png, name) =>
            {
                var target = ActiveDesignView();
                if (target is not null)
                {
                    target.InsertEditedPhoto(png, name);
                    SelectTabFor(target);
                }
                else
                {
                    OpenNewDesignTab(configure: ed => ed.InsertEditedPhoto(png, name));
                }
            };
        }, iconKey: AppIconKey.Photo);
    }

    public void OpenNewMediaDownloaderTab()
    {
        _mediaCounter++;
        var title = _mediaCounter == 1 ? "Video / Ses İndirici" : $"Video / Ses İndirici {_mediaCounter}";
        OpenOwnedTab(title, () => new MediaDownloaderView(), (v, _) =>
        {
            v.SendDownloadedMediaToCeremony += (path, isVideo) =>
            {
                OpenCeremonyConsoleTab(console => console.AddMediaCue(path, isVideo));
                _statusText.Text = $"“{Path.GetFileName(path)}” Tören & Sahne Masası akışına eklendi.";
            };
            v.SendDownloadedAudioToBell += (path, slotKind) =>
            {
                OpenNewBellScheduleTab(bellView => bellView.AssignAudioFromExternal(path, slotKind));
                _statusText.Text = $"“{Path.GetFileName(path)}” Ders ve Zil Planı sekmesine aktarıldı.";
            };
        }, iconKey: AppIconKey.VideoDownload);
    }

    public void OpenNewBellScheduleTab(Action<BellScheduleView>? configure = null)
    {
        foreach (var entry in _entries)
        {
            if (entry.Content is BellScheduleView existing)
            {
                FocusEntry(entry);
                configure?.Invoke(existing);
                return;
            }
        }
        OpenOwnedTab("Ders ve Zil Planı", () => new BellScheduleView(_audio, _bell), (v, _) => configure?.Invoke(v), iconKey: AppIconKey.BellSchedule);
    }

    public void OpenSettingsTab(SettingsSection initialSection = SettingsSection.General)
    {
        foreach (var entry in _entries)
        {
            if (entry.Content is SettingsView existing)
            {
                existing.SelectSection(initialSection);
                if (_latestUpdateCheck is not null)
                    existing.SetUpdateCheckResult(_latestUpdateCheck);
                FocusEntry(entry);
                return;
            }
        }

        OpenOwnedTab("Ayarlar", () => new SettingsView(_settings, initialSection), (v, _entry) =>
        {
            if (_latestUpdateCheck is not null)
                v.SetUpdateCheckResult(_latestUpdateCheck);

            v.SettingsChanged += updated => ApplyAppSettings(updated, saveToDisk: false);
            v.ProfileSaved += profile =>
            {
                _schoolProfile = profile;
                RefreshLiveStatus();
                _statusText.Text = $"Okul profili güncellendi: {profile.SchoolName}";
            };
            v.PortableModeChanged += () =>
            {
                RefreshLiveStatus();
                _statusText.Text = "Taşınabilir (USB) veri modu etkinleştirildi.";
            };
            v.BackupRestored += OnBackupRestored;
            v.RerunSetupWizardRequested += () => _ = RerunSetupWizardAsync();
            v.RestartForUpdateRequested += () =>
            {
                _forceQuit = true;
                _closingConfirmed = true;
                Close();
            };
        }, canDetach: false, iconKey: AppIconKey.Settings);
    }

    private void OnBackupRestored()
    {
        _schoolProfile = SchoolProfileStore.Load();
        _settings = AppSettingsStore.Load();
        _bell.LoadFromDisk();
        _bell.Plan.EnsureInitializedWithDefaults();
        _audio.VolumePercent = _bell.Plan.VolumePercent;

        ApplyAppSettings(_settings, saveToDisk: false);

        foreach (var entry in _entries)
        {
            if (entry.Content is BellScheduleView bv) bv.ReloadFromEngine();
            else if (entry.Content is SettingsView sv) sv.ReloadFromDisk(_settings);
        }

        LoadRecentFiles();
        RefreshLiveStatus();
        _statusText.Text = "Yedek paketi başarıyla geri yüklendi.";
    }

    public void OpenNewTimetableTab(Action<TimetableView>? configure = null)
    {
        _ttCounter++;
        var title = _ttCounter == 1 ? "Sınıf Ders Programı" : $"Sınıf Ders Programı {_ttCounter}";
        OpenOwnedTab(title, () => new TimetableView(), (v, _) => configure?.Invoke(v), iconKey: AppIconKey.Timetable);
    }

    public void OpenNewPetitionTab()
    {
        _petCounter++;
        var title = _petCounter == 1 ? "Dilekçe Taslağı" : $"Dilekçe Taslağı {_petCounter}";
        OpenOwnedTab(title, () => new PetitionView(), iconKey: AppIconKey.Petition);
    }

    public void OpenNewExamSeatingTab(Action<ExamSeatingView>? configure = null)
    {
        _examCounter++;
        var title = _examCounter == 1 ? "Kelebek Sınav Planı" : $"Kelebek Sınav Planı {_examCounter}";
        OpenOwnedTab(title, () => new ExamSeatingView(), (v, _) => configure?.Invoke(v), iconKey: AppIconKey.ExamSeating);
    }

    public void OpenNewDutyRosterTab(Action<DutyRosterView>? configure = null)
    {
        _dutyCounter++;
        var title = _dutyCounter == 1 ? "Nöbet Çizelgesi" : $"Nöbet Çizelgesi {_dutyCounter}";
        OpenOwnedTab(title, () => new DutyRosterView(), (v, _) => configure?.Invoke(v), iconKey: AppIconKey.DutyRoster);
    }

    public void OpenNewQrCodeTab()
    {
        _qrCounter++;
        var title = _qrCounter == 1 ? "QR Kod Oluşturucu" : $"QR Kod Oluşturucu {_qrCounter}";
        OpenOwnedTab(title, () => new QrCodeView(), (v, _) =>
        {
            v.SendQrToActiveDesign += (png, name) =>
            {
                var target = ActiveDesignView();
                if (target is not null)
                {
                    target.InsertEditedPhoto(png, name);
                    SelectTabFor(target);
                }
                else
                {
                    OpenNewDesignTab(configure: ed => ed.InsertEditedPhoto(png, name));
                }
            };
        }, iconKey: AppIconKey.QrCode);
    }

    private SlideEditorView? ActiveDesignView()
    {
        if (_activeEntry?.Content is SlideEditorView ed) return ed;
        if (_lastActiveDesign is not null && _entries.Any(e => ReferenceEquals(e.Content, _lastActiveDesign)))
            return _lastActiveDesign;
        return _entries.Select(e => e.Content as SlideEditorView).FirstOrDefault(e => e is not null);
    }

    private void SelectTabFor(Control content)
    {
        var entry = _entries.FirstOrDefault(e => ReferenceEquals(e.Content, content));
        if (entry is not null)
            FocusEntry(entry);
    }

    private static void LaunchPresentation(SlideEditorView ed, int startIndex)
    {
        var win = new PresentationWindow(ed.ExportSlides(), startIndex);
        win.Show();
    }

    private async Task OpenExternalFileDialogAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Dosya Aç (PPTX / Görsel / Proje / Tören Paketi)",
            ("Tüm Desteklenenler", UiHelpers.AllSupportedProjectPatterns));
        if (!string.IsNullOrEmpty(path)) await OpenFileByPathAsync(path);
    }

    private async Task OpenProjectDialogAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Proje Aç (.toren)", ("Okul Stüdyo Projesi", UiHelpers.TorenOnlyPatterns));
        if (!string.IsNullOrEmpty(path)) await OpenFileByPathAsync(path);
    }

    private void SetStatusBusy(bool busy)
    {
        _statusLoader.IsVisible = busy;
        _statusLoader.IsActive = busy;
    }

    private async Task OpenFileByPathAsync(string path)
    {
        if (!File.Exists(path))
        {
            await UiHelpers.ShowInfoAsync(this, "Dosya Bulunamadı", path);
            return;
        }
        SetStatusBusy(true);
        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".torenpak")
            {
                var pkgRes = await Task.Run(() => (Ok: CeremonyPackageSerializer.LoadPackage(path, out var r, out _, out var err), Rundown: r, Err: err));
                if (pkgRes.Ok)
                {
                    OpenCeremonyConsoleTab(console => console.LoadRundown(pkgRes.Rundown, path));
                    RecordRecentFile(path);
                    _statusText.Text = $"Tören paketi açıldı: {Path.GetFileName(path)}";
                }
                else await UiHelpers.ShowInfoAsync(this, "Tören Paketi Hatası", pkgRes.Err);
                return;
            }
            if (ext == ".toren")
            {
                var projRes = await Task.Run(() => (Ok: ProjectSerializer.LoadProject(path, out var p, out var err), Proj: p, Err: err));
                if (projRes.Ok)
                {
                    OpenNewDesignTab(projRes.Proj.PagePreset, projRes.Proj.ProjectTitle, ed =>
                    {
                        ed.SetSlides(projRes.Proj.Slides, markModified: false);
                        ed.ProjectFilePath = path;
                    });
                    RecordRecentFile(path);
                    _statusText.Text = $"Proje açıldı: {Path.GetFileName(path)}";
                }
                else await UiHelpers.ShowInfoAsync(this, "Hata", projRes.Err);
                return;
            }
            if (ext == ".pptx")
            {
                var pptxRes = await Task.Run(() => (Ok: PptxHandler.ImportPptx(path, out var s, out var err), Slides: s, Err: err));
                if (pptxRes.Ok)
                {
                    OpenNewDesignTab(PagePreset.Presentation_16_9, Path.GetFileNameWithoutExtension(path),
                        ed => ed.SetSlides(pptxRes.Slides, markModified: false));
                    RecordRecentFile(path);
                }
                else await UiHelpers.ShowInfoAsync(this, "PPTX Hatası", pptxRes.Err);
                return;
            }

            var photoBytes = await File.ReadAllBytesAsync(path);
            var imgTitle = Path.GetFileNameWithoutExtension(path);
            OpenNewDesignTab(PagePreset.Presentation_16_9, imgTitle, imgEd =>
            {
                imgEd.InsertEditedPhoto(photoBytes, imgTitle);
                imgEd.IsModified = false;
            });
            RecordRecentFile(path);
        }
        finally
        {
            SetStatusBusy(false);
        }
    }

    private async Task<bool> SaveDesignAsync(SlideEditorView ed, bool forceSaveAs, Window? dialogOwner = null)
    {
        var owner = dialogOwner ?? this;
        var path = ed.ProjectFilePath;
        if (forceSaveAs || string.IsNullOrWhiteSpace(path))
        {
            path = await UiHelpers.PickSaveFileAsync(owner,
                forceSaveAs ? "Projeyi Farklı Kaydet" : "Projeyi Kaydet",
                ed.BaseTabTitle + ".toren", "toren", "Okul Stüdyo Projesi", "*.toren");
            if (string.IsNullOrWhiteSpace(path)) return false;
        }

        SetStatusBusy(true);
        try
        {
            var proj = new ProjectData
            {
                ProjectTitle = Path.GetFileNameWithoutExtension(path),
                PagePreset = ed.CurrentPagePreset,
                Slides = ed.ExportSlides()
            };

            var saveRes = await Task.Run(() => (Ok: ProjectSerializer.SaveProject(proj, path, out var err), Err: err));
            if (!saveRes.Ok)
            {
                await UiHelpers.ShowInfoAsync(owner, "Kaydetme Hatası", saveRes.Err);
                return false;
            }

            ed.ProjectFilePath = path;
            ed.BaseTabTitle = proj.ProjectTitle;
            ed.IsModified = false;
            if (_entries.FirstOrDefault(e => ReferenceEquals(e.Content, ed)) is { } entry)
            {
                entry.BaseTitle = ed.BaseTabTitle;
                entry.RefreshHeaderTitle();
            }
            RemoveRecoveryFile(ed);
            RecordRecentFile(path);
            _statusText.Text = $"Proje kaydedildi: {Path.GetFileName(path)} ({DateTime.Now:HH:mm:ss})";
            return true;
        }
        finally
        {
            SetStatusBusy(false);
        }
    }

    private async Task<bool> ConfirmCloseDesignAsync(SlideEditorView ed, Window? dialogOwner = null)
    {
        if (!ed.IsModified || !_settings.ConfirmUnsavedOnClose) return true;
        var owner = dialogOwner ?? this;
        if (dialogOwner is null)
            SelectTabFor(ed);
        else
            owner.Activate();

        var choice = await UiHelpers.ShowChoiceAsync(owner, "Kaydedilmemiş Değişiklikler",
            $"“{ed.BaseTabTitle}” projesinde kaydedilmemiş değişiklikler var.\nKapatmadan önce kaydetmek ister misiniz?",
            "Kaydet", "Kaydetmeden Kapat", "İptal");
        if (choice == "İptal") return false;
        if (choice == "Kaydet") return await SaveDesignAsync(ed, false, owner);
        return true;
    }

    private static string RecoveryPathFor(SlideEditorView ed) =>
        Path.Combine(ProjectSerializer.GetAutoSaveDirectory(), ed.RecoveryId + ".toren");

    private static void RemoveRecoveryFile(SlideEditorView ed)
    {
        try
        {
            var p = RecoveryPathFor(ed);
            if (File.Exists(p)) File.Delete(p);
        }
        catch { }
    }

    private void PerformAutoSaveBackup()
    {
        if (Interlocked.CompareExchange(ref _autoSaveInFlight, 1, 0) != 0)
            return;

        var snapshots = new List<(ProjectData Project, string Path)>();
        foreach (var entry in _entries)
        {
            if (entry.Content is SlideEditorView ed && ed.IsModified)
            {
                snapshots.Add((new ProjectData
                {
                    ProjectTitle = ed.BaseTabTitle,
                    PagePreset = ed.CurrentPagePreset,
                    Slides = ed.ExportSlides()
                }, RecoveryPathFor(ed)));
            }
        }

        if (snapshots.Count == 0)
        {
            Interlocked.Exchange(ref _autoSaveInFlight, 0);
            return;
        }

        _ = Task.Run(() =>
        {
            int count = 0;
            try
            {
                foreach (var (proj, recPath) in snapshots)
                {
                    if (ProjectSerializer.SaveProject(proj, recPath, out _)) count++;
                }
            }
            finally
            {
                Interlocked.Exchange(ref _autoSaveInFlight, 0);
            }

            if (count > 0 && !_cleanedUp)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_cleanedUp)
                        _statusText.Text = $"Otomatik kurtarma yedeği alındı ({count} proje — {DateTime.Now:HH:mm:ss})";
                });
            }
        });
    }

    private async Task CheckAutoSaveRecoveryAsync()
    {
        var dir = ProjectSerializer.GetAutoSaveDirectory();
        var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.toren") : Array.Empty<string>();
        if (files.Length == 0) return;

        var choice = await UiHelpers.ShowChoiceAsync(this, "Otomatik Kurtarma",
            $"Önceki oturumdan kaydedilmemiş {files.Length} adet çalışma bulundu.\nKurtarmak ister misiniz?",
            "Kurtar", "Eskileri Sil");

        foreach (var f in files)
        {
            if (choice == "Kurtar")
            {
                var res = await Task.Run(() => (Ok: ProjectSerializer.LoadProject(f, out var p, out _), Proj: p));
                if (res.Ok)
                {
                    OpenNewDesignTab(res.Proj.PagePreset, res.Proj.ProjectTitle + " (Kurtarıldı)",
                        ed => ed.SetSlides(res.Proj.Slides, markModified: true));
                }
            }
            try { File.Delete(f); } catch { }
        }
    }

    private void RefreshLiveStatus()
    {
        var now = DateTime.Now;
        var next = _bell.GetNextBell(now);
        _homeView.UpdateStatusStrip(_schoolProfile, AppStoragePaths.IsPortableMode, _bell.Plan.Active, next);

        _statusSchoolText.Text = _schoolProfile.IsConfigured && !string.IsNullOrWhiteSpace(_schoolProfile.SchoolName)
            ? _schoolProfile.SchoolName
            : "Okul Profili Ayarla";

        if (!_bell.Plan.Active)
        {
            _statusBellDot[!Border.BackgroundProperty] = _statusBellDot.GetResourceObservable("MutedTextBrush").ToBinding();
            _statusBellIcon.IconKey = AppIconKey.BellOff;
            _statusBellText.Text = "Zil Kapalı";
            _statusBellText[!TextBlock.ForegroundProperty] = _statusBellText.GetResourceObservable("MutedTextBrush").ToBinding();
        }
        else if (next is not null)
        {
            int hours = (int)Math.Floor(next.Remaining.TotalHours);
            var rem = hours > 0
                ? $"{hours:D2}:{next.Remaining.Minutes:D2}:{next.Remaining.Seconds:D2}"
                : $"{next.Remaining.Minutes:D2}:{next.Remaining.Seconds:D2}";
            _statusBellDot[!Border.BackgroundProperty] = _statusBellDot.GetResourceObservable("SuccessBrush").ToBinding();
            _statusBellIcon.IconKey = AppIconKey.Bell;
            _statusBellText.Text = $"{next.Title} ({next.TriggerAt:HH:mm}) • {rem}";
            _statusBellText[!TextBlock.ForegroundProperty] = _statusBellText.GetResourceObservable("PrimaryTextBrush").ToBinding();
        }
        else
        {
            _statusBellDot[!Border.BackgroundProperty] = _statusBellDot.GetResourceObservable("SuccessBrush").ToBinding();
            _statusBellIcon.IconKey = AppIconKey.Bell;
            _statusBellText.Text = "Zil Etkin";
            _statusBellText[!TextBlock.ForegroundProperty] = _statusBellText.GetResourceObservable("PrimaryTextBrush").ToBinding();
        }

        _trayTickCounter++;
        if (_trayIcon is not null && _trayRegistered && (!IsVisible || _trayTickCounter % 15 == 1))
        {
            if (!_bell.Plan.Active)
                _trayIcon.ToolTipText = "Okul Stüdyo — Zil Devre Dışı";
            else if (next is not null)
                _trayIcon.ToolTipText = $"Okul Stüdyo — Sıradaki: {next.Title} ({next.TriggerAt:HH:mm})";
            else
                _trayIcon.ToolTipText = "Okul Stüdyo — Zil Etkin";
        }
    }

    private void SetupTrayIcon()
    {
        if (Program.IsDuplicateInstance || Application.Current is null) return;
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(s),
                ToolTipText = "Okul Stüdyo — Zil ve Okul Stüdyosu",
                IsVisible = true,
                Menu = new NativeMenu
                {
                    Items =
                    {
                        CreateNativeItem("Uygulamayı Göster", RestoreFromTray),
                        CreateNativeItem("Ders ve Zil Planı", () => { RestoreFromTray(); OpenNewBellScheduleTab(); }),
                        CreateNativeItem("Sesi Durdur", () => _audio.StopAll()),
                        CreateNativeItem("Ayarlar", () => { RestoreFromTray(); OpenSettingsTab(SettingsSection.General); }),
                        new NativeMenuItemSeparator(),
                        CreateNativeItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); })
                    }
                }
            };
            _trayIcon.Clicked += (_, _) => RestoreFromTray();

            TrayIcon.SetIcons(Application.Current, new TrayIcons { _trayIcon });
            _trayRegistered = true;
        }
        catch
        {
            _trayRegistered = false;
        }
    }

    private void HideToTray()
    {
        _hiddenForTray.Clear();
        foreach (var entry in _entries)
        {
            if (entry.DetachedWindow is { IsVisible: true } win)
            {
                _hiddenForTray.Add(win);
                win.Hide();
            }
        }
        _uiStatusTimer.Interval = TimeSpan.FromSeconds(30);
        Hide();
    }

    private void RestoreFromTray()
    {
        _uiStatusTimer.Interval = TimeSpan.FromSeconds(1);
        Show();
        WindowState = WindowState.Normal;
        Activate();
        foreach (var win in _hiddenForTray.ToList())
        {
            try
            {
                win.Show();
                if (win.WindowState == WindowState.Minimized)
                    win.WindowState = WindowState.Normal;
            }
            catch { }
        }
        _hiddenForTray.Clear();
        RefreshLiveStatus();
    }

    private static NativeMenuItem CreateNativeItem(string header, Action act)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => act();
        return item;
    }

    private bool _cleanedUp;

    private void CleanupBeforeExit()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;

        try
        {
            if (string.IsNullOrEmpty(Program.ScreenshotOutDir)
                && _settings.RememberWindowBounds
                && WindowState == WindowState.Normal
                && Bounds.Width >= 640
                && Bounds.Height >= 480)
            {
                _settings.SavedWindowWidth = (int)Math.Round(Bounds.Width);
                _settings.SavedWindowHeight = (int)Math.Round(Bounds.Height);
                AppSettingsStore.Save(_settings);
            }
        }
        catch { }

        CancelTabDrag();
        ThemeManager.ThemeChanged -= _themeChangedHandler;
        _autoSaveTimer.Stop();
        _uiStatusTimer.Stop();

        var snapshot = _entries.ToList();
        foreach (var entry in snapshot)
        {
            if (entry.DetachedWindow is { } win)
            {
                try { win.ForceCloseWithoutPrompt(); } catch { }
            }
            else if (entry.Content is IDisposable disp)
            {
                try { disp.Dispose(); } catch { }
            }
        }
        _entries.Clear();
        _hiddenForTray.Clear();

        try { _bell.Dispose(); } catch { }
        try { _audio.Dispose(); } catch { }
        if (Application.Current is not null && _trayRegistered)
        {
            try { TrayIcon.SetIcons(Application.Current, new TrayIcons()); } catch { }
        }
        try { _trayIcon?.Dispose(); } catch { }
        try { LibVlcHost.Shutdown(); } catch { }
    }

    public void Dispose()
    {
        CleanupBeforeExit();
        GC.SuppressFinalize(this);
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        try
        {
            if (!_forceQuit && _bell.Plan.Active && _trayRegistered && _settings.MinimizeToTrayWhenBellActive)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (_closingConfirmed)
            {
                CleanupBeforeExit();
                return;
            }

            if (_settings.ConfirmUnsavedOnClose)
            {
                var dirtyEntries = _entries
                    .Where(en => en.Content is SlideEditorView { IsModified: true })
                    .ToList();

                if (dirtyEntries.Count > 0)
                {
                    e.Cancel = true;
                    foreach (var entry in dirtyEntries)
                    {
                        var ed = (SlideEditorView)entry.Content;
                        var owner = entry.DetachedWindow;
                        if (!await ConfirmCloseDesignAsync(ed, owner)) { _forceQuit = false; return; }
                        RemoveRecoveryFile(ed);
                    }
                    _closingConfirmed = true;
                    Close();
                    return;
                }
            }

            CleanupBeforeExit();
        }
        catch
        {
            CleanupBeforeExit();
        }
    }

    private static string RecentFilesPath => Path.Combine(ProjectSerializer.GetAppDataDirectory(), "recent_files.json");

    private void LoadRecentFiles()
    {
        try
        {
            if (File.Exists(RecentFilesPath))
            {
                var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentFilesPath));
                if (list is not null)
                {
                    _recentFiles.Clear();
                    _recentFiles.AddRange(list.Where(File.Exists).Take(10));
                }
            }
        }
        catch { }
        _homeView.SetRecentFiles(_recentFiles);
    }

    private void RecordRecentFile(string path)
    {
        _recentFiles.Remove(path);
        _recentFiles.Insert(0, path);
        while (_recentFiles.Count > 10) _recentFiles.RemoveAt(_recentFiles.Count - 1);
        try { AppStoragePaths.WriteJsonAtomic(RecentFilesPath, _recentFiles); } catch { }
        _homeView.SetRecentFiles(_recentFiles);
    }

    private void RemoveRecentFile(string path)
    {
        _recentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.Ordinal));
        try { AppStoragePaths.WriteJsonAtomic(RecentFilesPath, _recentFiles); } catch { }
        _homeView.SetRecentFiles(_recentFiles);
    }

    private void ClearRecentFiles()
    {
        _recentFiles.Clear();
        try { if (File.Exists(RecentFilesPath)) File.Delete(RecentFilesPath); } catch { }
        _homeView.SetRecentFiles(_recentFiles);
    }

    private async Task CaptureScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);

        _schoolProfile = new SchoolProfile
        {
            SchoolName = "Atatürk Anadolu Lisesi",
            Province = "Ankara",
            District = "Çankaya",
            InstitutionHeader = "T.C.\nÇANKAYA KAYMAKAMLIĞI\nAtatürk Anadolu Lisesi Müdürlüğü",
            PrincipalName = "Ahmet Yılmaz",
            PrincipalTitle = "Okul Müdürü",
            AcademicYear = "2026-2027",
            Motto = "Bilim, Kültür ve Değerlerle Geleceğe"
        };
        SchoolProfileStore.Save(_schoolProfile);
        _bell.Plan.EnsureInitializedWithDefaults();
        _bell.Plan.Active = true;
        RefreshLiveStatus();

        async Task WaitAndSaveAsync(string fileName, int delayMs = 500)
        {
            await Task.Delay(delayMs);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            SaveWindowPng(Path.Combine(outDir, fileName));
        }

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        UpdateTabSelectionVisuals();
        await WaitAndSaveAsync("00_ana_menu.png", 600);

        ThemeManager.ApplyTheme(AppTheme.IndigoHour);
        UpdateTabSelectionVisuals();
        await WaitAndSaveAsync("10_ana_menu_indigo.png", 450);

        ThemeManager.ApplyTheme(AppTheme.CleanLight);
        UpdateTabSelectionVisuals();
        await WaitAndSaveAsync("11_ana_menu_aydinlik.png", 450);

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        UpdateTabSelectionVisuals();
        OpenCeremonyConsoleTab();
        await WaitAndSaveAsync("01_toren_sahne.png", 550);

        ThemeManager.ApplyTheme(AppTheme.AuroraField);
        UpdateTabSelectionVisuals();
        OpenNewDesignTab(PagePreset.Presentation_16_9, "29 Ekim Cumhuriyet Bayramı", ed =>
            ed.SetSlides(SlideTemplateLibrary.BuildTemplate("29_ekim", PagePreset.Presentation_16_9, _schoolProfile), markModified: false));
        await WaitAndSaveAsync("02_sunum_editoru.png", 550);

        ThemeManager.ApplyTheme(AppTheme.CleanLight);
        UpdateTabSelectionVisuals();
        if (_activeEntry?.Content is SlideEditorView slideEd)
            slideEd.OpenDrawerTab(1);
        await WaitAndSaveAsync("13_sunum_editoru_panel.png", 500);

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        UpdateTabSelectionVisuals();
        OpenNewTimetableTab(v => v.SelectTab(2));
        await WaitAndSaveAsync("03_ders_programi.png", 650);

        ThemeManager.ApplyTheme(AppTheme.CleanLight);
        UpdateTabSelectionVisuals();
        await WaitAndSaveAsync("12_ders_programi_aydinlik.png", 450);

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        UpdateTabSelectionVisuals();
        OpenNewExamSeatingTab(v => v.SelectTab(2));
        await WaitAndSaveAsync("04_kelebek_sinav.png", 550);

        OpenNewDutyRosterTab(v => v.SelectTab(2));
        await WaitAndSaveAsync("05_nobet_cizelgesi.png", 550);

        OpenNewPetitionTab();
        await WaitAndSaveAsync("06_dilekce.png", 550);

        OpenNewBellScheduleTab();
        await WaitAndSaveAsync("07_zil_plani.png", 500);

        OpenNewPhotoEditorTab();
        await WaitAndSaveAsync("14_foto_editoru.png", 450);

        OpenNewMediaDownloaderTab();
        await WaitAndSaveAsync("15_medya_indirici.png", 450);

        ThemeManager.ApplyTheme(AppTheme.CleanLight);
        UpdateTabSelectionVisuals();
        OpenNewQrCodeTab();
        await WaitAndSaveAsync("16_qr_kod.png", 500);

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        UpdateTabSelectionVisuals();
        OpenSettingsTab(SettingsSection.Modules);
        await WaitAndSaveAsync("08_ayarlar.png", 450);

        ThemeManager.ApplyTheme(AppTheme.CleanLight);
        UpdateTabSelectionVisuals();
        OpenSettingsTab(SettingsSection.General);
        await WaitAndSaveAsync("09_ayarlar_temalar.png", 450);

        _forceQuit = true;
        _closingConfirmed = true;
        Close();
    }

    private void SaveWindowPng(string filePath)
    {
        var pixelSize = new PixelSize((int)Math.Max(1, Bounds.Width), (int)Math.Max(1, Bounds.Height));
        using var rtb = new RenderTargetBitmap(pixelSize, new Vector(96, 96));
        rtb.Render(this);
        rtb.Save(filePath);
    }
}
