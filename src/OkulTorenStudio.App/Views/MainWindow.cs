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

public class MainWindow : Window, IDisposable
{
    private readonly AudioEngine _audio = new();
    private readonly BellScheduleEngine _bell = new();
    private readonly TabControl _tabs = new();
    private readonly HomeView _homeView = new();
    private readonly Menu _menuBar = new();
    private readonly ContextMenu _newTabMenu = new();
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
    private bool _forceQuit;
    private bool _closingConfirmed;
    private int _autoSaveInFlight;
    private int _trayTickCounter;
    private int _designCounter, _photoCounter, _mediaCounter, _ttCounter, _petCounter, _examCounter, _dutyCounter, _qrCounter;

    public MainWindow()
    {
        Title = $"Okul Stüdyo v{AppUpdateService.CurrentVersion} (.NET 8)";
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

        // 2. SUB-HEADER: "+ Yeni Sekme ▾" & "⚙ Ayarlar"
        var headerBar = new DockPanel { LastChildFill = false, Margin = new Thickness(10, 4, 10, 2) };

        var btnNewTab = UiHelpers.MakeButton("+ Yeni Sekme ▾", "primary");
        RebuildNewTabMenu();
        btnNewTab.Click += (_, _) => _newTabMenu.Open(btnNewTab);
        DockPanel.SetDock(btnNewTab, Dock.Left);

        var btnSettingsHeader = UiHelpers.MakeButton("⚙ Ayarlar", "ghost", () => OpenSettingsTab(SettingsSection.General));
        btnSettingsHeader.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(btnSettingsHeader, Dock.Left);

        headerBar.Children.Add(btnNewTab);
        headerBar.Children.Add(btnSettingsHeader);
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
        _homeView.OpenSettingsRequested += () => OpenSettingsTab(SettingsSection.General);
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

    private void RebuildMenuBar()
    {
        var fileItems = new List<Control>();
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.CeremonyConsole))
            fileItems.Add(UiHelpers.MakeMenuItem("Tören ve Sahne Masası", () => OpenCeremonyConsoleTab()));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.Presentation))
            fileItems.Add(UiHelpers.MakeMenuItem("Yeni Sunum / Tasarım", () => OpenNewDesignTab(PagePreset.Presentation_16_9)));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.PosterA4))
            fileItems.Add(UiHelpers.MakeMenuItem("Yeni A4 Afiş / Belge", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş")));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.PhotoEditor))
            fileItems.Add(UiHelpers.MakeMenuItem("Fotoğraf Editörü", () => OpenNewPhotoEditorTab()));
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.MediaDownloader))
            fileItems.Add(UiHelpers.MakeMenuItem("Video ve Ses İndirici", () => OpenNewMediaDownloaderTab()));
        if (fileItems.Count > 0)
            fileItems.Add(new Separator());

        fileItems.Add(UiHelpers.MakeMenuItem("Dosya Aç (PPTX / Görsel / .toren / .torenpak)...", () => _ = OpenExternalFileDialogAsync()));
        fileItems.Add(UiHelpers.MakeMenuItem("Projeyi Kaydet (Ctrl+S)", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, false); }));
        fileItems.Add(UiHelpers.MakeMenuItem("Projeyi Farklı Kaydet (Ctrl+Shift+S)...", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, true); }));
        fileItems.Add(new Separator());
        fileItems.Add(UiHelpers.MakeMenuItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); }));

        var fileMenu = new MenuItem { Header = "_Dosya", ItemsSource = fileItems };

        var presItems = new List<Control>();
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.CeremonyConsole))
            presItems.Add(UiHelpers.MakeMenuItem("Tören ve Sahne Masasını Aç", () => OpenCeremonyConsoleTab()));
        presItems.Add(UiHelpers.MakeMenuItem("Sunumu Başlat (F5)", () => { if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex); }));
        var presMenu = new MenuItem { Header = "_Sunum", ItemsSource = presItems };

        var settingsItems = new List<Control>
        {
            UiHelpers.MakeMenuItem("⚙ Ayarlar Merkezi", () => OpenSettingsTab(SettingsSection.General)),
            UiHelpers.MakeMenuItem("🧩 Modülleri Yönet", () => OpenSettingsTab(SettingsSection.Modules)),
            UiHelpers.MakeMenuItem("🏫 Okul Profili ve Logo", () => OpenSettingsTab(SettingsSection.SchoolProfile)),
            UiHelpers.MakeMenuItem("💾 Depolama, USB Yedek & Araçlar", () => OpenSettingsTab(SettingsSection.StorageTools)),
            UiHelpers.MakeMenuItem("🔄 Güncellemeleri Denetle", () => OpenSettingsTab(SettingsSection.Updates)),
            new Separator(),
            UiHelpers.MakeMenuItem("🪄 İlk Kurulum Sihirbazı...", () => _ = RerunSetupWizardAsync())
        };
        if (AppModuleCatalog.IsEnabled(_settings, AppModuleId.BellSchedule))
        {
            settingsItems.Add(new Separator());
            settingsItems.Add(UiHelpers.MakeMenuItem("Ders ve Zil Planı", () => OpenNewBellScheduleTab()));
        }
        var settingsMenu = new MenuItem { Header = "_Ayarlar", ItemsSource = settingsItems };

        _menuBar.ItemsSource = new[] { fileMenu, presMenu, settingsMenu };
    }

    private void RebuildNewTabMenu()
    {
        var items = new List<Control>();

        void AddIfEnabled(AppModuleId id, string label, Action open)
        {
            if (AppModuleCatalog.IsEnabled(_settings, id))
                items.Add(UiHelpers.MakeMenuItem(label, open));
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

        items.Add(UiHelpers.MakeMenuItem("⚙ Ayarlar Merkezi", () => OpenSettingsTab(SettingsSection.General)));
        items.Add(UiHelpers.MakeMenuItem("🔄 Güncelleme Kontrolü", () => OpenSettingsTab(SettingsSection.Updates)));

        _newTabMenu.ItemsSource = items;
    }

    private void ApplyAppSettings(AppSettings updated, bool saveToDisk = true)
    {
        _settings = updated.Clone();
        if (saveToDisk)
            AppSettingsStore.Save(_settings);

        UiHelpers.DefaultExportDirectory = _settings.LastExportDirectory;

        int themeIdx = Math.Clamp(_settings.ThemeIndex, 0, ThemeManager.MaxThemeIndex);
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

    private void OpenOwnedTab<T>(string title, Func<T> create, Action<T, TabItem>? setup = null) where T : Control, IDisposable
    {
        T? content = create();
        TabItem? addedTab = null;
        try
        {
            addedTab = AddClosableTab(title, content);
            setup?.Invoke(content, addedTab);
            content = null;
        }
        finally
        {
            if (content is not null)
            {
                if (addedTab is not null) _tabs.Items.Remove(addedTab);
                content.Dispose();
            }
        }
    }

    public void OpenCeremonyConsoleTab(Action<CeremonyConsoleView>? configure = null)
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is CeremonyConsoleView existing)
            {
                _tabs.SelectedItem = item;
                configure?.Invoke(existing);
                return;
            }
        }

        OpenOwnedTab("Tören & Sahne Masası",
            () => new CeremonyConsoleView(() => ActiveDesignView()?.ExportSlides() ?? new List<SlideData>()),
            (v, _) => configure?.Invoke(v));
    }

    public void OpenNewDesignTab(PagePreset preset = PagePreset.Presentation_16_9, string? title = null, Action<SlideEditorView>? configure = null)
    {
        _designCounter++;
        var tabTitle = string.IsNullOrWhiteSpace(title) ? $"Tasarım {_designCounter}" : title;
        OpenOwnedTab(tabTitle, () => new SlideEditorView(preset) { BaseTabTitle = tabTitle }, (ed, tab) =>
        {
            ed.ModifiedChanged += _ => UpdateTabHeader(tab, ed);
            ed.SaveProjectRequested += () => _ = SaveDesignAsync(ed, false);
            ed.SaveProjectAsRequested += () => _ = SaveDesignAsync(ed, true);
            ed.StartPresentationRequested += idx => LaunchPresentation(ed, idx);
            ed.SendToCeremonyConsoleRequested += () =>
            {
                var deckTitle = ed.BaseTabTitle;
                var slides = ed.ExportSlides();
                OpenCeremonyConsoleTab(console => console.AddSlideDeckCue(deckTitle, slides));
                _statusText.Text = $"“{deckTitle}” Tören & Sahne Masası akışına eklendi.";
            };
            configure?.Invoke(ed);
        });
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
        });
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
        });
    }

    public void OpenNewBellScheduleTab(Action<BellScheduleView>? configure = null)
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is BellScheduleView existing)
            {
                _tabs.SelectedItem = item;
                configure?.Invoke(existing);
                return;
            }
        }
        OpenOwnedTab("Ders ve Zil Planı", () => new BellScheduleView(_audio, _bell), (v, _) => configure?.Invoke(v));
    }

    public void OpenSettingsTab(SettingsSection initialSection = SettingsSection.General)
    {
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is SettingsView existing)
            {
                existing.SelectSection(initialSection);
                if (_latestUpdateCheck is not null)
                    existing.SetUpdateCheckResult(_latestUpdateCheck);
                _tabs.SelectedItem = item;
                return;
            }
        }

        OpenOwnedTab("⚙ Ayarlar", () => new SettingsView(_settings, initialSection), (v, _tab) =>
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
        });
    }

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

    public void OpenNewTimetableTab(Action<TimetableView>? configure = null)
    {
        _ttCounter++;
        var title = _ttCounter == 1 ? "Sınıf Ders Programı" : $"Sınıf Ders Programı {_ttCounter}";
        OpenOwnedTab(title, () => new TimetableView(), (v, _) => configure?.Invoke(v));
    }

    public void OpenNewPetitionTab()
    {
        _petCounter++;
        var title = _petCounter == 1 ? "Dilekçe Taslağı" : $"Dilekçe Taslağı {_petCounter}";
        OpenOwnedTab(title, () => new PetitionView());
    }

    public void OpenNewExamSeatingTab(Action<ExamSeatingView>? configure = null)
    {
        _examCounter++;
        var title = _examCounter == 1 ? "Kelebek Sınav Planı" : $"Kelebek Sınav Planı {_examCounter}";
        OpenOwnedTab(title, () => new ExamSeatingView(), (v, _) => configure?.Invoke(v));
    }

    public void OpenNewDutyRosterTab(Action<DutyRosterView>? configure = null)
    {
        _dutyCounter++;
        var title = _dutyCounter == 1 ? "Nöbet Çizelgesi" : $"Nöbet Çizelgesi {_dutyCounter}";
        OpenOwnedTab(title, () => new DutyRosterView(), (v, _) => configure?.Invoke(v));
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
        });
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

    private async Task<bool> SaveDesignAsync(SlideEditorView ed, bool forceSaveAs)
    {
        var path = ed.ProjectFilePath;
        if (forceSaveAs || string.IsNullOrWhiteSpace(path))
        {
            path = await UiHelpers.PickSaveFileAsync(this,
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
                await UiHelpers.ShowInfoAsync(this, "Kaydetme Hatası", saveRes.Err);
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
        if (Interlocked.CompareExchange(ref _autoSaveInFlight, 1, 0) != 0)
            return;

        var snapshots = new List<(ProjectData Project, string Path)>();
        foreach (var item in _tabs.Items.OfType<TabItem>())
        {
            if (item.Content is SlideEditorView ed && ed.IsModified)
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
        _uiStatusTimer.Interval = TimeSpan.FromSeconds(30);
        Hide();
    }

    private void RestoreFromTray()
    {
        _uiStatusTimer.Interval = TimeSpan.FromSeconds(1);
        Show();
        WindowState = WindowState.Normal;
        Activate();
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
        await WaitAndSaveAsync("00_ana_menu.png", 600);

        OpenCeremonyConsoleTab();
        await WaitAndSaveAsync("01_toren_sahne.png", 550);

        ThemeManager.ApplyTheme(AppTheme.AuroraField);
        OpenNewDesignTab(PagePreset.Presentation_16_9, "29 Ekim Cumhuriyet Bayramı", ed =>
            ed.SetSlides(SlideTemplateLibrary.BuildTemplate("29_ekim", PagePreset.Presentation_16_9, _schoolProfile), markModified: false));
        await WaitAndSaveAsync("02_sunum_editoru.png", 550);

        ThemeManager.ApplyTheme(AppTheme.DarkStudio);
        OpenNewTimetableTab(v => v.SelectTab(2));
        await WaitAndSaveAsync("03_ders_programi.png", 650);

        OpenNewExamSeatingTab(v => v.SelectTab(2));
        await WaitAndSaveAsync("04_kelebek_sinav.png", 550);

        OpenNewDutyRosterTab(v => v.SelectTab(1));
        await WaitAndSaveAsync("05_nobet_cizelgesi.png", 550);

        OpenNewPetitionTab();
        await WaitAndSaveAsync("06_dilekce.png", 550);

        OpenNewBellScheduleTab();
        await WaitAndSaveAsync("07_zil_plani.png", 500);

        OpenSettingsTab(SettingsSection.Modules);
        await WaitAndSaveAsync("08_ayarlar.png", 450);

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
