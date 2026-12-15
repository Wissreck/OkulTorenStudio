using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using OkulTorenStudio.Core.Updates;

namespace OkulTorenStudio.App.Views;

public class MainWindow : Window
{
    private readonly AudioEngine _audio = new();
    private readonly BellScheduleEngine _bell = new();
    private readonly TabControl _tabs = new();
    private readonly HomeView _homeView = new();
    private readonly Menu _menuBar = new();
    private readonly ContextMenu _newTabMenu = new();
    private readonly ComboBox _themeCombo = new() { MinWidth = 178 };
    private readonly TexturedGradientBackdrop _themeBackdrop = new() { IsVisible = false };
    private readonly HarmonicDotLoader _statusLoader = new()
    {
        Width = 20,
        Height = 20,
        PaletteMode = LoaderPaletteMode.ActiveTheme,
        IsActive = false,
        IsVisible = false,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _statusText = new() { Text = "Hazır — Otomatik yedekleme etkin (.NET 8)", FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _statusUpdateBtn;
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly DispatcherTimer _uiStatusTimer;
    private readonly List<string> _recentFiles = new();
    private readonly Action<AppTheme> _themeChangedHandler;

    private AppSettings _settings = new();
    private SchoolProfile _schoolProfile = new();
    private UpdateCheckResult? _latestUpdateCheck;
    private TrayIcon? _trayIcon;
    private bool _trayRegistered;
    private bool _syncingSettings;
    private bool _forceQuit;
    private bool _closingConfirmed;
    private int _trayTickCounter;
    private int _designCounter, _photoCounter, _mediaCounter, _ttCounter, _petCounter, _examCounter, _dutyCounter, _qrCounter;

    public MainWindow()
    {
        Title = $"OkulTorenStudio v{AppUpdateService.CurrentVersion} (.NET 8)";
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

        int savedThemeIdx = Math.Clamp(_settings.ThemeIndex, 0, ThemeManager.MaxThemeIndex);
        ThemeManager.ApplyTheme((AppTheme)savedThemeIdx);
        SyncThemeBackdrop(ThemeManager.CurrentTheme);
        _themeChangedHandler = SyncThemeBackdrop;
        ThemeManager.ThemeChanged += _themeChangedHandler;

        if (!Program.IsDuplicateInstance)
        {
            BellSoundSynthesizer.EnsureBuiltInSounds();
            bool hadBellConfig = File.Exists(BellScheduleEngine.GetConfigPath());
            _bell.Plan.EnsureInitializedWithDefaults();
            if (!hadBellConfig)
            {
                _bell.SaveToDisk();
            }

            _audio.VolumePercent = _bell.Plan.VolumePercent;
            _bell.StartMonitoring();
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
                    _statusText.Text = $"{ev.Title} ({kindLabel}, {ev.ScheduledTime}) saati geldi ancak zil ses dosyası seçilmemiş.";
                }
            });
            _audio.StatusChanged += (msg, _) => Dispatcher.UIThread.Post(() => _statusText.Text = msg);
        }

        var root = new DockPanel();

        // 1. TOP MENU BAR (dynamically filtered by enabled modules)
        RebuildMenuBar();
        _menuBar[!BackgroundProperty] = _menuBar.GetResourceObservable("RailBgBrush").ToBinding();
        DockPanel.SetDock(_menuBar, Dock.Top);
        root.Children.Add(_menuBar);

        // 2. SUB-HEADER: "+ Yeni Sekme ▾", "⚙ Ayarlar" & Theme Switcher
        var headerBar = new DockPanel { LastChildFill = false, Margin = new Thickness(10, 4, 10, 2) };

        var btnNewTab = UiHelpers.MakeButton("+ Yeni Sekme ▾", "primary");
        RebuildNewTabMenu();
        btnNewTab.Click += (_, _) => _newTabMenu.Open(btnNewTab);
        DockPanel.SetDock(btnNewTab, Dock.Left);

        var btnSettingsHeader = UiHelpers.MakeButton("⚙ Ayarlar", "ghost", () => OpenSettingsTab(SettingsSection.General));
        btnSettingsHeader.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(btnSettingsHeader, Dock.Left);

        _syncingSettings = true;
        for (int i = 0; i <= ThemeManager.MaxThemeIndex; i++)
            _themeCombo.Items.Add(ThemeManager.GetDisplayName((AppTheme)i));
        _themeCombo.SelectedIndex = savedThemeIdx;
        _syncingSettings = false;

        _themeCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingSettings || _themeCombo.SelectedIndex < 0) return;
            ThemeManager.ApplyTheme((AppTheme)_themeCombo.SelectedIndex);
            _settings.ThemeIndex = _themeCombo.SelectedIndex;
            AppSettingsStore.Save(_settings);
            SyncOpenSettingsViews();
        };
        DockPanel.SetDock(_themeCombo, Dock.Right);

        headerBar.Children.Add(btnNewTab);
        headerBar.Children.Add(btnSettingsHeader);
        headerBar.Children.Add(_themeCombo);
        DockPanel.SetDock(headerBar, Dock.Top);
        root.Children.Add(headerBar);

        // 3. STATUS BAR (includes optional unobtrusive update notification pill)
        _statusUpdateBtn = UiHelpers.MakeButton("🔔 Güncelleme Var", "primary", () => OpenSettingsTab(SettingsSection.Updates));
        _statusUpdateBtn.Padding = new Thickness(9, 2);
        _statusUpdateBtn.FontSize = 11;
        _statusUpdateBtn.IsVisible = false;

        var statusBarInner = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(_statusUpdateBtn, Dock.Right);
        statusBarInner.Children.Add(_statusUpdateBtn);
        statusBarInner.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _statusLoader, _statusText }
        });

        var statusBar = new Border
        {
            Padding = new Thickness(14, 5),
            Child = statusBarInner
        };
        statusBar[!BackgroundProperty] = statusBar.GetResourceObservable("RailBgBrush").ToBinding();
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);

        // 4. PERMANENT TAB 0: ANA MENÜ
        _tabs.Items.Add(new TabItem { Header = "Ana Menü", Content = _homeView });
        root.Children.Add(_tabs);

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
        _homeView.ThemeSelectedRequested += theme =>
        {
            int idx = (int)theme;
            if (idx >= 0 && idx < _themeCombo.Items.Count)
                _themeCombo.SelectedIndex = idx;
        };
        _homeView.OpenSettingsRequested += () => OpenSettingsTab(SettingsSection.General);
        _homeView.OpenUpdatesRequested += () => OpenSettingsTab(SettingsSection.Updates);
        _homeView.DismissUpdateRequested += ver =>
        {
            _settings.SkippedUpdateVersion = ver;
            _statusUpdateBtn.IsVisible = false;
            AppSettingsStore.Save(_settings);
        };
        _homeView.OpenSchoolProfileRequested += () => OpenSettingsTab(SettingsSection.SchoolProfile);
        _homeView.OpenExternalFileRequested += () => _ = OpenExternalFileDialogAsync();
        _homeView.OpenProjectRequested += () => _ = OpenProjectDialogAsync();
        _homeView.OpenRecentFileRequested += p => _ = OpenFileByPathAsync(p);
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

        // Keyboard shortcuts
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                bool saveAs = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
                if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, saveAs);
                e.Handled = true;
            }
            else if (e.Key == Key.F5)
            {
                if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex);
                e.Handled = true;
            }
        };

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

                    var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                    if (screen is not null && screen.WorkingArea.Width > 0 && screen.WorkingArea.Height > 0)
                    {
                        double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                        double maxW = Math.Max(640, screen.WorkingArea.Width / scale - 24);
                        double maxH = Math.Max(480, screen.WorkingArea.Height / scale - 24);
                        if (MinWidth > maxW) MinWidth = maxW;
                        if (MinHeight > maxH) MinHeight = maxH;
                        if (Width > maxW) Width = maxW;
                        if (Height > maxH) Height = maxH;
                    }
                }

                if (Program.IsDuplicateInstance)
                {
                    await UiHelpers.ShowInfoAsync(this, "Uygulama Zaten Açık",
                        "OkulTorenStudio zaten çalışıyor (sistem tepsisini veya açık pencereyi kontrol edin).\nİkinci zil motorunu önlemek için bu pencere kapatılacaktır.");
                    _forceQuit = true;
                    _closingConfirmed = true;
                    Close();
                    return;
                }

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
                    Hide();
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

    private void RebuildMenuBar()
    {
        var fileItems = new List<Control>();
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.CeremonyConsole))
            fileItems.Add(MakeMenuItem("Tören ve Sahne Masası", () => OpenCeremonyConsoleTab()));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.Presentation))
            fileItems.Add(MakeMenuItem("Yeni Sunum / Tasarım", () => OpenNewDesignTab(PagePreset.Presentation_16_9)));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.PosterA4))
            fileItems.Add(MakeMenuItem("Yeni A4 Afiş / Belge", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş")));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.PhotoEditor))
            fileItems.Add(MakeMenuItem("Fotoğraf Editörü", () => OpenNewPhotoEditorTab()));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.MediaDownloader))
            fileItems.Add(MakeMenuItem("Video ve Ses İndirici", () => OpenNewMediaDownloaderTab()));
        if (fileItems.Count > 0)
            fileItems.Add(new Separator());

        fileItems.Add(MakeMenuItem("Dosya Aç (PPTX / Görsel / .toren / .torenpak)...", () => _ = OpenExternalFileDialogAsync()));
        fileItems.Add(MakeMenuItem("Projeyi Kaydet (Ctrl+S)", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, false); }));
        fileItems.Add(MakeMenuItem("Projeyi Farklı Kaydet (Ctrl+Shift+S)...", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, true); }));
        fileItems.Add(new Separator());
        fileItems.Add(MakeMenuItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); }));

        var fileMenu = new MenuItem { Header = "_Dosya", ItemsSource = fileItems };

        var themeMenu = new MenuItem { Header = "_Tema" };
        themeMenu.ItemsSource = Enum.GetValues<AppTheme>().Select(t => MakeMenuItem(ThemeManager.GetDisplayName(t), () =>
        {
            _themeCombo.SelectedIndex = (int)t;
        })).ToList();

        var presItems = new List<Control>();
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.CeremonyConsole))
            presItems.Add(MakeMenuItem("Tören ve Sahne Masasını Aç", () => OpenCeremonyConsoleTab()));
        presItems.Add(MakeMenuItem("Sunumu Başlat (F5)", () => { if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex); }));
        var presMenu = new MenuItem { Header = "_Sunum", ItemsSource = presItems };

        var settingsItems = new List<Control>
        {
            MakeMenuItem("⚙ Ayarlar Merkezi", () => OpenSettingsTab(SettingsSection.General)),
            MakeMenuItem("🧩 Modülleri Yönet", () => OpenSettingsTab(SettingsSection.Modules)),
            MakeMenuItem("🏫 Okul Profili ve Logo", () => OpenSettingsTab(SettingsSection.SchoolProfile)),
            MakeMenuItem("💾 Depolama, USB Yedek & Araçlar", () => OpenSettingsTab(SettingsSection.StorageTools)),
            MakeMenuItem("🔄 Güncellemeleri Denetle", () => OpenSettingsTab(SettingsSection.Updates)),
            new Separator(),
            MakeMenuItem("🪄 İlk Kurulum Sihirbazı...", () => _ = RerunSetupWizardAsync())
        };
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.BellSchedule))
        {
            settingsItems.Add(new Separator());
            settingsItems.Add(MakeMenuItem("Ders ve Zil Planı", () => OpenNewBellScheduleTab()));
        }
        var settingsMenu = new MenuItem { Header = "_Ayarlar", ItemsSource = settingsItems };

        _menuBar.ItemsSource = new[] { fileMenu, themeMenu, presMenu, settingsMenu };
    }

    private void RebuildNewTabMenu()
    {
        var items = new List<Control>();

        void AddIfEnabled(AppModuleId id, string label, Action open)
        {
            if (AppModuleCatalog.IsEnabled(_settings, id))
                items.Add(MakeMenuItem(label, open));
        }

        AddIfEnabled(AppModuleId.CeremonyConsole, "Tören ve Sahne Masası (Operatör Konsolu)", () => OpenCeremonyConsoleTab());
        AddIfEnabled(AppModuleId.Presentation, "Sunum / Tasarım Sekmesi", () => OpenNewDesignTab(PagePreset.Presentation_16_9));
        AddIfEnabled(AppModuleId.PosterA4, "A4 Afiş / Belge Sekmesi", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş"));
        AddIfEnabled(AppModuleId.PhotoEditor, "Fotoğraf Editörü Sekmesi", () => OpenNewPhotoEditorTab());
        AddIfEnabled(AppModuleId.MediaDownloader, "Video ve Ses İndirici Sekmesi", () => OpenNewMediaDownloaderTab());

        int firstGroupCount = items.Count;
        int secondGroupStart = items.Count;
        AddIfEnabled(AppModuleId.BellSchedule, "Ders ve Zil Planı Sekmesi", () => OpenNewBellScheduleTab());
        AddIfEnabled(AppModuleId.Timetable, "Sınıf Ders Programı Sekmesi", () => OpenNewTimetableTab());
        AddIfEnabled(AppModuleId.Petition, "Dilekçe Taslağı Sekmesi", () => OpenNewPetitionTab());
        AddIfEnabled(AppModuleId.ExamSeating, "Kelebek Sınav Planı Sekmesi", () => OpenNewExamSeatingTab());
        AddIfEnabled(AppModuleId.DutyRoster, "Nöbet Çizelgesi Sekmesi", () => OpenNewDutyRosterTab());
        AddIfEnabled(AppModuleId.QrCode, "QR Kod Oluşturucu Sekmesi", () => OpenNewQrCodeTab());

        if (firstGroupCount > 0 && items.Count > secondGroupStart)
            items.Insert(firstGroupCount, new Separator());

        if (items.Count > 0)
            items.Add(new Separator());

        items.Add(MakeMenuItem("⚙ Ayarlar Merkezi", () => OpenSettingsTab(SettingsSection.General)));
        items.Add(MakeMenuItem("🔄 Güncelleme Kontrolü", () => OpenSettingsTab(SettingsSection.Updates)));

        _newTabMenu.ItemsSource = items;
    }

    private void ApplyAppSettings(AppSettings updated, bool saveToDisk = true)
    {
        _settings = updated.Clone();
        if (saveToDisk)
            AppSettingsStore.Save(_settings);

        UiHelpers.DefaultExportDirectory = _settings.LastExportDirectory;

        int themeIdx = Math.Clamp(_settings.ThemeIndex, 0, ThemeManager.MaxThemeIndex);
        _syncingSettings = true;
        if (_themeCombo.SelectedIndex != themeIdx)
            _themeCombo.SelectedIndex = themeIdx;
        _syncingSettings = false;
        ThemeManager.ApplyTheme((AppTheme)themeIdx);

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
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is SettingsView sv)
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
                foreach (var item in _tabs.Items.OfType<TabItem>())
                {
                    if (item.Content is SettingsView sv)
                        sv.SetUpdateCheckResult(res);
                }

                if (!string.Equals(_settings.SkippedUpdateVersion, res.LatestVersion, StringComparison.OrdinalIgnoreCase))
                {
                    _homeView.ShowUpdateBanner(res.LatestVersion);
                    _statusUpdateBtn.Content = $"🔔 v{res.LatestVersion} Mevcut";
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
                foreach (var item in _tabs.Items.OfType<TabItem>())
                {
                    if (item.Content is SettingsView sv)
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

    private static MenuItem MakeMenuItem(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    private TabItem AddClosableTab(string title, Control content)
    {
        var titleBlock = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
        var closeBtn = new Button
        {
            Content = "×",
            Padding = new Thickness(5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = Brushes.Transparent,
            FontWeight = FontWeight.Bold
        };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Children = { titleBlock, closeBtn } };
        var tab = new TabItem { Header = header, Content = content, Tag = titleBlock };
        closeBtn.Click += async (_, _) =>
        {
            try { await CloseTabAsync(tab); }
            catch (Exception ex) { _statusText.Text = "Sekme kapatma hatası: " + ex.Message; }
        };

        _tabs.Items.Add(tab);
        _tabs.SelectedItem = tab;
        return tab;
    }

    private async Task CloseTabAsync(TabItem tab)
    {
        if (tab.Content is SlideEditorView ed)
        {
            if (!await ConfirmCloseDesignAsync(ed)) return;
            RemoveRecoveryFile(ed);
        }
        if (tab.Content is IDisposable disp)
        {
            disp.Dispose();
        }
        _tabs.Items.Remove(tab);
    }

    public CeremonyConsoleView OpenCeremonyConsoleTab()
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
            if (item.Content is CeremonyConsoleView existing) { _tabs.SelectedItem = item; return existing; }

        var v = new CeremonyConsoleView(() => ActiveDesignView()?.ExportSlides() ?? new List<SlideData>());
        AddClosableTab("Tören & Sahne Masası", v);
        return v;
    }

    public SlideEditorView OpenNewDesignTab(PagePreset preset = PagePreset.Presentation_16_9, string? title = null)
    {
        _designCounter++;
        var ed = new SlideEditorView(preset)
        {
            BaseTabTitle = string.IsNullOrWhiteSpace(title) ? $"Tasarım {_designCounter}" : title
        };
        var tab = AddClosableTab(ed.BaseTabTitle, ed);
        ed.ModifiedChanged += _ => UpdateTabHeader(tab, ed);
        ed.SaveProjectRequested += () => _ = SaveDesignAsync(ed, false);
        ed.SaveProjectAsRequested += () => _ = SaveDesignAsync(ed, true);
        ed.StartPresentationRequested += idx => LaunchPresentation(ed, idx);
        ed.SendToCeremonyConsoleRequested += () =>
        {
            var console = OpenCeremonyConsoleTab();
            console.AddSlideDeckCue(ed.BaseTabTitle, ed.ExportSlides());
            _statusText.Text = $"“{ed.BaseTabTitle}” Tören & Sahne Masası akışına eklendi.";
        };
        return ed;
    }

    public PhotoEditorView OpenNewPhotoEditorTab()
    {
        _photoCounter++;
        var v = new PhotoEditorView();
        v.SendPhotoToActiveDesign += (png, name) =>
        {
            var target = ActiveDesignView() ?? OpenNewDesignTab();
            target.InsertEditedPhoto(png, name);
            SelectTabFor(target);
        };
        AddClosableTab(_photoCounter == 1 ? "Fotoğraf Editörü" : $"Fotoğraf Editörü {_photoCounter}", v);
        return v;
    }

    public MediaDownloaderView OpenNewMediaDownloaderTab()
    {
        _mediaCounter++;
        var v = new MediaDownloaderView();
        v.SendDownloadedMediaToCeremony += (path, isVideo) =>
        {
            var console = OpenCeremonyConsoleTab();
            console.AddMediaCue(path, isVideo);
            _statusText.Text = $"“{Path.GetFileName(path)}” Tören & Sahne Masası akışına eklendi.";
        };
        v.SendDownloadedAudioToBell += (path, slotKind) =>
        {
            var bellView = OpenNewBellScheduleTab();
            bellView.AssignAudioFromExternal(path, slotKind);
            _statusText.Text = $"“{Path.GetFileName(path)}” Ders ve Zil Planı sekmesine aktarıldı.";
        };
        AddClosableTab(_mediaCounter == 1 ? "Video / Ses İndirici" : $"Video / Ses İndirici {_mediaCounter}", v);
        return v;
    }

    public BellScheduleView OpenNewBellScheduleTab()
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
            if (item.Content is BellScheduleView existing) { _tabs.SelectedItem = item; return existing; }
        var v = new BellScheduleView(_audio, _bell);
        AddClosableTab("Ders ve Zil Planı", v);
        return v;
    }

    public SettingsView OpenSettingsTab(SettingsSection initialSection = SettingsSection.General)
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is SettingsView existing)
            {
                existing.SelectSection(initialSection);
                if (_latestUpdateCheck is not null)
                    existing.SetUpdateCheckResult(_latestUpdateCheck);
                _tabs.SelectedItem = item;
                return existing;
            }
        }

        var v = new SettingsView(_settings, initialSection);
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

        AddClosableTab("⚙ Ayarlar", v);
        return v;
    }

    public SettingsView OpenSchoolProfileTab() => OpenSettingsTab(SettingsSection.SchoolProfile);

    private void OnBackupRestored()
    {
        _schoolProfile = SchoolProfileStore.Load();
        _settings = AppSettingsStore.Load();
        _bell.LoadFromDisk();
        _bell.Plan.EnsureInitializedWithDefaults();
        _audio.VolumePercent = _bell.Plan.VolumePercent;

        ApplyAppSettings(_settings, saveToDisk: false);

        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is BellScheduleView bv) bv.ReloadFromEngine();
            else if (item.Content is SettingsView sv) sv.ReloadFromDisk(_settings);
        }

        LoadRecentFiles();
        RefreshLiveStatus();
        _statusText.Text = "Yedek paketi başarıyla geri yüklendi.";
    }

    public TimetableView OpenNewTimetableTab()
    {
        _ttCounter++;
        var v = new TimetableView();
        AddClosableTab(_ttCounter == 1 ? "Sınıf Ders Programı" : $"Sınıf Ders Programı {_ttCounter}", v);
        return v;
    }

    public PetitionView OpenNewPetitionTab()
    {
        _petCounter++;
        var v = new PetitionView();
        AddClosableTab(_petCounter == 1 ? "Dilekçe Taslağı" : $"Dilekçe Taslağı {_petCounter}", v);
        return v;
    }

    public ExamSeatingView OpenNewExamSeatingTab()
    {
        _examCounter++;
        var v = new ExamSeatingView();
        AddClosableTab(_examCounter == 1 ? "Kelebek Sınav Planı" : $"Kelebek Sınav Planı {_examCounter}", v);
        return v;
    }

    public DutyRosterView OpenNewDutyRosterTab()
    {
        _dutyCounter++;
        var v = new DutyRosterView();
        AddClosableTab(_dutyCounter == 1 ? "Nöbet Çizelgesi" : $"Nöbet Çizelgesi {_dutyCounter}", v);
        return v;
    }

    public QrCodeView OpenNewQrCodeTab()
    {
        _qrCounter++;
        var v = new QrCodeView();
        v.SendQrToActiveDesign += (png, name) =>
        {
            var target = ActiveDesignView() ?? OpenNewDesignTab();
            target.InsertEditedPhoto(png, name);
            SelectTabFor(target);
        };
        AddClosableTab(_qrCounter == 1 ? "QR Kod Oluşturucu" : $"QR Kod Oluşturucu {_qrCounter}", v);
        return v;
    }

    private SlideEditorView? ActiveDesignView()
    {
        if (_tabs.SelectedItem is TabItem cur && cur.Content is SlideEditorView ed) return ed;
        foreach (var item in _tabs.Items.OfType<TabItem>())
            if (item.Content is SlideEditorView first) return first;
        return null;
    }

    private void SelectTabFor(Control content)
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
            if (item.Content == content) { _tabs.SelectedItem = item; break; }
    }

    private static void UpdateTabHeader(TabItem tab, SlideEditorView ed)
    {
        if (tab.Tag is TextBlock tb)
            tb.Text = ed.IsModified ? ed.BaseTabTitle + " *" : ed.BaseTabTitle;
    }

    private void LaunchPresentation(SlideEditorView ed, int startIndex)
    {
        var win = new PresentationWindow(ed.ExportSlides(), startIndex);
        win.Show();
    }

    private async Task OpenExternalFileDialogAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Dosya Aç (PPTX / Görsel / Proje / Tören Paketi)",
            ("Tüm Desteklenenler", new[] { "*.toren", "*.torenpak", "*.pptx", "*.png", "*.jpg", "*.jpeg", "*.bmp" }));
        if (!string.IsNullOrEmpty(path)) await OpenFileByPathAsync(path);
    }

    private async Task OpenProjectDialogAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Proje Aç (.toren)", ("OkulToren Projesi", new[] { "*.toren" }));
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
                if (CeremonyPackageSerializer.LoadPackage(path, out var rundown, out _, out var err))
                {
                    OpenCeremonyConsoleTab().LoadRundown(rundown, path);
                    RecordRecentFile(path);
                    _statusText.Text = $"Tören paketi açıldı: {Path.GetFileName(path)}";
                }
                else await UiHelpers.ShowInfoAsync(this, "Tören Paketi Hatası", err);
                return;
            }
            if (ext == ".toren")
            {
                if (ProjectSerializer.LoadProject(path, out var proj, out var err))
                {
                    var ed = OpenNewDesignTab(proj.PagePreset, proj.ProjectTitle);
                    ed.SetSlides(proj.Slides, markModified: false);
                    ed.ProjectFilePath = path;
                    RecordRecentFile(path);
                    _statusText.Text = $"Proje açıldı: {Path.GetFileName(path)}";
                }
                else await UiHelpers.ShowInfoAsync(this, "Hata", err);
                return;
            }
            if (ext == ".pptx")
            {
                if (PptxHandler.ImportPptx(path, out var slides, out var err))
                {
                    var ed = OpenNewDesignTab(PagePreset.Presentation_16_9, Path.GetFileNameWithoutExtension(path));
                    ed.SetSlides(slides, markModified: false);
                    RecordRecentFile(path);
                }
                else await UiHelpers.ShowInfoAsync(this, "PPTX Hatası", err);
                return;
            }

            var imgEd = OpenNewDesignTab(PagePreset.Presentation_16_9, Path.GetFileNameWithoutExtension(path));
            imgEd.InsertEditedPhoto(await File.ReadAllBytesAsync(path), Path.GetFileNameWithoutExtension(path));
            imgEd.IsModified = false;
            RecordRecentFile(path);
        }
        finally
        {
            SetStatusBusy(false);
        }
    }

    private async Task<bool> SaveDesignAsync(SlideEditorView ed, bool forceSaveAs)
    {
        var path = ed.ProjectFilePath;
        if (forceSaveAs || string.IsNullOrWhiteSpace(path))
        {
            path = await UiHelpers.PickSaveFileAsync(this,
                forceSaveAs ? "Projeyi Farklı Kaydet" : "Projeyi Kaydet",
                ed.BaseTabTitle + ".toren", "toren", "OkulToren Projesi", "*.toren");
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

            if (!ProjectSerializer.SaveProject(proj, path, out var err))
            {
                await UiHelpers.ShowInfoAsync(this, "Kaydetme Hatası", err);
                return false;
            }

            ed.ProjectFilePath = path;
            ed.BaseTabTitle = proj.ProjectTitle;
            ed.IsModified = false;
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

    private async Task<bool> ConfirmCloseDesignAsync(SlideEditorView ed)
    {
        if (!ed.IsModified || !_settings.ConfirmUnsavedOnClose) return true;
        SelectTabFor(ed);
        var choice = await UiHelpers.ShowChoiceAsync(this, "Kaydedilmemiş Değişiklikler",
            $"“{ed.BaseTabTitle}” projesinde kaydedilmemiş değişiklikler var.\nKapatmadan önce kaydetmek ister misiniz?",
            "Kaydet", "Kaydetmeden Kapat", "İptal");
        if (choice == "İptal") return false;
        if (choice == "Kaydet") return await SaveDesignAsync(ed, false);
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
        int count = 0;
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is SlideEditorView ed && ed.IsModified)
            {
                var proj = new ProjectData
                {
                    ProjectTitle = ed.BaseTabTitle,
                    PagePreset = ed.CurrentPagePreset,
                    Slides = ed.ExportSlides()
                };
                if (ProjectSerializer.SaveProject(proj, RecoveryPathFor(ed), out _)) count++;
            }
        }
        if (count > 0)
            _statusText.Text = $"Otomatik kurtarma yedeği alındı ({count} proje — {DateTime.Now:HH:mm:ss})";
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
            if (choice == "Kurtar" && ProjectSerializer.LoadProject(f, out var proj, out _))
            {
                var ed = OpenNewDesignTab(proj.PagePreset, proj.ProjectTitle + " (Kurtarıldı)");
                ed.SetSlides(proj.Slides, markModified: true);
            }
            try { File.Delete(f); } catch { }
        }
    }

    private void RefreshLiveStatus()
    {
        var now = DateTime.Now;
        var next = _bell.GetNextBell(now);
        _homeView.UpdateStatusStrip(_schoolProfile, AppStoragePaths.IsPortableMode, _bell.Plan.Active, next);

        _trayTickCounter++;
        if (_trayIcon is not null && _trayRegistered && _trayTickCounter % 15 == 1)
        {
            if (!_bell.Plan.Active)
                _trayIcon.ToolTipText = "OkulTorenStudio — Zil Devre Dışı";
            else if (next is not null)
                _trayIcon.ToolTipText = $"OkulTorenStudio — Sıradaki: {next.Title} ({next.TriggerAt:HH:mm})";
            else
                _trayIcon.ToolTipText = "OkulTorenStudio — Zil Etkin";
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
                ToolTipText = "OkulTorenStudio — Zil ve Okul Stüdyosu",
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

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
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

        ThemeManager.ThemeChanged -= _themeChangedHandler;
        _autoSaveTimer.Stop();
        _uiStatusTimer.Stop();

        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is IDisposable disp)
            {
                try { disp.Dispose(); } catch { }
            }
        }

        try { _bell.Dispose(); } catch { }
        try { _audio.Dispose(); } catch { }
        if (Application.Current is not null && _trayRegistered)
        {
            try { TrayIcon.SetIcons(Application.Current, new TrayIcons()); } catch { }
        }
        try { _trayIcon?.Dispose(); } catch { }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        try
        {
            if (!_forceQuit && _bell.Plan.Active && _trayRegistered && _settings.MinimizeToTrayWhenBellActive)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_closingConfirmed)
            {
                CleanupBeforeExit();
                return;
            }

            if (_settings.ConfirmUnsavedOnClose)
            {
                var dirtyTabs = _tabs.Items.OfType<TabItem>()
                    .Select(t => t.Content as SlideEditorView)
                    .Where(ed => ed is not null && ed.IsModified)
                    .Cast<SlideEditorView>()
                    .ToList();

                if (dirtyTabs.Count > 0)
                {
                    e.Cancel = true;
                    foreach (var ed in dirtyTabs)
                    {
                        if (!await ConfirmCloseDesignAsync(ed)) { _forceQuit = false; return; }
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

    private void ClearRecentFiles()
    {
        _recentFiles.Clear();
        try { if (File.Exists(RecentFilesPath)) File.Delete(RecentFilesPath); } catch { }
        _homeView.SetRecentFiles(_recentFiles);
    }

    private async Task CaptureScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        _themeCombo.SelectedIndex = (int)AppTheme.DarkStudio;
        await Task.Delay(500);
        SaveWindowPng(Path.Combine(outDir, "00_ana_menu.png"));

        var ed = OpenNewDesignTab(PagePreset.Presentation_16_9, "Tasarım 2");
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "01_sunum_sade.png"));

        OpenNewTimetableTab();
        await Task.Delay(550);
        SaveWindowPng(Path.Combine(outDir, "03_ders_programi.png"));

        OpenNewPetitionTab();
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "04_dilekce.png"));

        OpenNewExamSeatingTab();
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "05_kelebek.png"));

        OpenNewDutyRosterTab();
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "06_nobet.png"));

        OpenNewBellScheduleTab();
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "07_zil.png"));

        var settingsTab = OpenSettingsTab(SettingsSection.Modules);
        await Task.Delay(400);
        SaveWindowPng(Path.Combine(outDir, "08_ayarlar.png"));

        settingsTab.SelectSection(SettingsSection.Updates);
        await Task.Delay(350);
        SaveWindowPng(Path.Combine(outDir, "09_ayarlar_guncelleme.png"));

        _themeCombo.SelectedIndex = (int)AppTheme.AuroraField;
        SelectTabFor(ed);
        await Task.Delay(450);
        SaveWindowPng(Path.Combine(outDir, "02_sunum_aurora.png"));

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
