using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Views;

public class MainWindow : Window
{
    private readonly AudioEngine _audio = new();
    private readonly BellScheduleEngine _bell = new();
    private readonly TabControl _tabs = new();
    private readonly HomeView _homeView = new();
    private readonly ComboBox _themeCombo = new() { MinWidth = 152 };
    private readonly TextBlock _statusText = new() { Text = "Hazır — Otomatik yedekleme etkin (.NET 8)", FontSize = 12, Classes = { "muted" } };
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly List<string> _recentFiles = new();

    private TrayIcon? _trayIcon;
    private bool _forceQuit;
    private bool _closingConfirmed;
    private int _designCounter, _photoCounter, _mediaCounter, _ttCounter, _petCounter, _examCounter, _dutyCounter, _qrCounter;

    public MainWindow()
    {
        Title = "OkulTorenStudio v2.5.0 (.NET 8)";
        Width = 1520;
        Height = 910;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        this[!BackgroundProperty] = this.GetResourceObservable("WindowBgBrush").ToBinding();

        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            Icon = new WindowIcon(s);
        }
        catch { }

        _bell.StartMonitoring();
        _bell.BellTriggered += (title, isEntry, audioPath) => Dispatcher.UIThread.Post(() =>
        {
            var kind = isEntry ? "Giriş Zili" : "Çıkış Zili";
            if (!string.IsNullOrEmpty(audioPath))
                _audio.PlayFile(audioPath, $"{title} — {kind}");
            else
                _statusText.Text = $"{title} ({kind}) saati geldi ancak zil ses dosyası seçilmemiş.";
        });
        _audio.StatusChanged += (msg, _) => Dispatcher.UIThread.Post(() => _statusText.Text = msg);

        var root = new DockPanel();

        // 1. TOP MENU BAR
        var menu = BuildMenuBar();
        DockPanel.SetDock(menu, Dock.Top);
        root.Children.Add(menu);

        // 2. SUB-HEADER: "+ Yeni Sekme ▾" & Theme Switcher
        var headerBar = new DockPanel { LastChildFill = false, Margin = new Thickness(10, 6, 10, 4) };

        var btnNewTab = UiHelpers.MakeButton("+ Yeni Sekme ▾", "primary");
        var newTabMenu = new ContextMenu();
        newTabMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Sunum / Tasarım Sekmesi", () => OpenNewDesignTab(PagePreset.Presentation_16_9)),
            MakeMenuItem("A4 Afiş / Belge Sekmesi", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş")),
            MakeMenuItem("Fotoğraf Editörü Sekmesi", () => OpenNewPhotoEditorTab()),
            MakeMenuItem("Video ve Ses İndirici Sekmesi", () => OpenNewMediaDownloaderTab()),
            new Separator(),
            MakeMenuItem("Ders ve Zil Planı Sekmesi", () => OpenNewBellScheduleTab()),
            MakeMenuItem("Sınıf Ders Programı Sekmesi", () => OpenNewTimetableTab()),
            MakeMenuItem("Dilekçe Taslağı Sekmesi", () => OpenNewPetitionTab()),
            MakeMenuItem("Kelebek Sınav Planı Sekmesi", () => OpenNewExamSeatingTab()),
            MakeMenuItem("Nöbet Çizelgesi Sekmesi", () => OpenNewDutyRosterTab()),
            MakeMenuItem("QR Kod Oluşturucu Sekmesi", () => OpenNewQrCodeTab())
        };
        btnNewTab.Click += (_, _) => newTabMenu.Open(btnNewTab);
        DockPanel.SetDock(btnNewTab, Dock.Left);

        for (int i = 0; i <= (int)AppTheme.WarmPaper; i++)
            _themeCombo.Items.Add(ThemeManager.GetDisplayName((AppTheme)i));
        _themeCombo.SelectedIndex = 0;
        _themeCombo.SelectionChanged += (_, _) =>
        {
            if (_themeCombo.SelectedIndex >= 0)
                ThemeManager.ApplyTheme((AppTheme)_themeCombo.SelectedIndex);
        };
        DockPanel.SetDock(_themeCombo, Dock.Right);

        headerBar.Children.Add(btnNewTab);
        headerBar.Children.Add(_themeCombo);
        DockPanel.SetDock(headerBar, Dock.Top);
        root.Children.Add(headerBar);

        // 3. STATUS BAR
        var statusBar = new Border
        {
            Padding = new Thickness(14, 5),
            Child = _statusText
        };
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);

        // 4. PERMANENT TAB 0: ANA MENÜ
        _tabs.Items.Add(new TabItem { Header = "Ana Menü", Content = _homeView });
        root.Children.Add(_tabs);
        Content = root;

        // Wire HomeView events
        _homeView.OpenExternalFileRequested += () => _ = OpenExternalFileDialogAsync();
        _homeView.OpenProjectRequested += () => _ = OpenProjectDialogAsync();
        _homeView.OpenRecentFileRequested += p => _ = OpenFileByPathAsync(p);
        _homeView.ClearRecentFilesRequested += ClearRecentFiles;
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

        // 60s Auto-Save Crash Recovery Timer
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _autoSaveTimer.Tick += (_, _) => PerformAutoSaveBackup();
        _autoSaveTimer.Start();

        SetupTrayIcon();
        LoadRecentFiles();

        Opened += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(Program.ScreenshotOutDir))
            {
                await CaptureScreenshotsAsync(Program.ScreenshotOutDir);
            }
            else
            {
                await CheckAutoSaveRecoveryAsync();
            }
        };

        Closing += OnWindowClosing;
    }

    private Menu BuildMenuBar()
    {
        var fileMenu = new MenuItem { Header = "_Dosya" };
        fileMenu.ItemsSource = new Control[]
        {
            MakeMenuItem("Yeni Sunum / Tasarım", () => OpenNewDesignTab(PagePreset.Presentation_16_9)),
            MakeMenuItem("Yeni A4 Afiş / Belge", () => OpenNewDesignTab(PagePreset.Poster_A4_Portrait, "A4 Afiş")),
            MakeMenuItem("Fotoğraf Editörü", () => OpenNewPhotoEditorTab()),
            MakeMenuItem("Video ve Ses İndirici", () => OpenNewMediaDownloaderTab()),
            new Separator(),
            MakeMenuItem("Dosya Aç (PPTX / Görsel / .toren)...", () => _ = OpenExternalFileDialogAsync()),
            MakeMenuItem("Projeyi Kaydet (Ctrl+S)", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, false); }),
            MakeMenuItem("Projeyi Farklı Kaydet (Ctrl+Shift+S)...", () => { if (ActiveDesignView() is { } ed) _ = SaveDesignAsync(ed, true); }),
            new Separator(),
            MakeMenuItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); })
        };

        var themeMenu = new MenuItem { Header = "_Tema" };
        themeMenu.ItemsSource = Enum.GetValues<AppTheme>().Select(t => MakeMenuItem(ThemeManager.GetDisplayName(t), () =>
        {
            _themeCombo.SelectedIndex = (int)t;
            ThemeManager.ApplyTheme(t);
        })).ToList();

        var presMenu = new MenuItem { Header = "_Sunum" };
        presMenu.ItemsSource = new[]
        {
            MakeMenuItem("Sunumu Başlat (F5)", () => { if (ActiveDesignView() is { } ed) LaunchPresentation(ed, ed.CurrentSlideIndex); })
        };

        return new Menu { ItemsSource = new[] { fileMenu, themeMenu, presMenu } };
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
        closeBtn.Click += async (_, _) => await CloseTabAsync(tab);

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
        _tabs.Items.Remove(tab);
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
        AddClosableTab(_mediaCounter == 1 ? "Video / Ses İndirici" : $"Video / Ses İndirici {_mediaCounter}", v);
        return v;
    }

    public BellScheduleView OpenNewBellScheduleTab()
    {
        foreach (TabItem item in _tabs.Items)
            if (item.Content is BellScheduleView existing) { _tabs.SelectedItem = item; return existing; }
        var v = new BellScheduleView(_audio, _bell);
        AddClosableTab("Ders ve Zil Planı", v);
        return v;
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
        foreach (TabItem item in _tabs.Items)
            if (item.Content is SlideEditorView first) return first;
        return null;
    }

    private void SelectTabFor(Control content)
    {
        foreach (TabItem item in _tabs.Items)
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
        var path = await UiHelpers.PickOpenFileAsync(this, "Dosya Aç (PPTX / Görsel / Proje)",
            ("Tüm Desteklenenler", new[] { "*.toren", "*.pptx", "*.png", "*.jpg", "*.jpeg", "*.bmp" }));
        if (!string.IsNullOrEmpty(path)) await OpenFileByPathAsync(path);
    }

    private async Task OpenProjectDialogAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Proje Aç (.toren)", ("OkulToren Projesi", new[] { "*.toren" }));
        if (!string.IsNullOrEmpty(path)) await OpenFileByPathAsync(path);
    }

    private async Task OpenFileByPathAsync(string path)
    {
        if (!File.Exists(path))
        {
            await UiHelpers.ShowInfoAsync(this, "Dosya Bulunamadı", path);
            return;
        }
        var ext = Path.GetExtension(path).ToLowerInvariant();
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

    private async Task<bool> ConfirmCloseDesignAsync(SlideEditorView ed)
    {
        if (!ed.IsModified) return true;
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
        foreach (TabItem item in _tabs.Items)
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
        var files = Directory.GetFiles(dir, "*.toren");
        if (files.Length == 0) return;

        var choice = await UiHelpers.ShowChoiceAsync(this, "Otomatik Yedek Kurtarma",
            $"Önceki oturumdan kurtarılabilecek {files.Length} adet otomatik yedek proje bulundu.\nKurtarmak ister misiniz?",
            "Kurtar", "Sil");

        foreach (var f in files)
        {
            if (choice == "Kurtar" && ProjectSerializer.LoadProject(f, out var proj, out _))
            {
                var ed = OpenNewDesignTab(proj.PagePreset, proj.ProjectTitle + " (Kurtarılan)");
                ed.SetSlides(proj.Slides, markModified: true);
            }
            try { File.Delete(f); } catch { }
        }
    }

    private void SetupTrayIcon()
    {
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            _trayIcon = new TrayIcon
            {
                Icon = new WindowIcon(s),
                ToolTipText = "OkulTorenStudio — Zil ve Okul Stüdyosu",
                Menu = new NativeMenu
                {
                    Items =
                    {
                        CreateNativeItem("Uygulamayı Göster", () => { Show(); WindowState = WindowState.Normal; Activate(); }),
                        CreateNativeItem("Sesi Durdur", () => _audio.StopAll()),
                        CreateNativeItem("Tamamen Çıkış", () => { _forceQuit = true; Close(); })
                    }
                }
            };
            _trayIcon.Clicked += (_, _) => { Show(); WindowState = WindowState.Normal; Activate(); };
        }
        catch { }
    }

    private static NativeMenuItem CreateNativeItem(string header, Action act)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => act();
        return item;
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_forceQuit && _bell.Plan.Active && _trayIcon is not null)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (_closingConfirmed) return;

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

        _autoSaveTimer.Stop();
        _bell.Dispose();
        _audio.Dispose();
        _trayIcon?.Dispose();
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
        try { File.WriteAllText(RecentFilesPath, JsonSerializer.Serialize(_recentFiles)); } catch { }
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
        await Task.Delay(500);
        SaveWindowPng(Path.Combine(outDir, "00_ana_menu.png"));

        OpenNewDesignTab(PagePreset.Presentation_16_9, "Okul Sunumu");
        await Task.Delay(350);
        SaveWindowPng(Path.Combine(outDir, "01_tasarim_studyosu.png"));

        OpenNewMediaDownloaderTab();
        await Task.Delay(350);
        SaveWindowPng(Path.Combine(outDir, "02_video_indirici.png"));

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
