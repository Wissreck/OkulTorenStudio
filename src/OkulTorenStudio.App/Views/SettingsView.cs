using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Photo;
using OkulTorenStudio.Core.Tools;
using OkulTorenStudio.Core.Updates;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public enum SettingsSection
{
    General = 0,
    Modules = 1,
    SchoolProfile = 2,
    StorageTools = 3,
    Updates = 4
}

public class SettingsView : UserControl, IDisposable
{
    public event Action<AppSettings>? SettingsChanged;
    public event Action<SchoolProfile>? ProfileSaved;
    public event Action? BackupRestored;
    public event Action? PortableModeChanged;
    public event Action? RerunSetupWizardRequested;
    public event Action? RestartForUpdateRequested;

    private AppSettings _settings;
    private SchoolProfile _profile = new();
    private string _logoBase64 = string.Empty;
    private bool _syncing;
    private bool _disposed;
    private SettingsSection _activeSection = SettingsSection.General;

    private readonly Dictionary<SettingsSection, Button> _navButtons = new();
    private readonly ScrollViewer _contentScroll = new();

    // ─── Section 1: General & Appearance ───
    private readonly ComboBox _themeCombo = new() { MinWidth = 260 };
    private readonly ComboBox _startupCombo = new() { MinWidth = 260 };
    private readonly ComboBox _autoSaveCombo = new() { MinWidth = 220 };
    private readonly CheckBox _chkRememberBounds = new() { Content = "Son pencere boyutunu hatırla" };
    private readonly CheckBox _chkMinimizeTray = new() { Content = "Zil aktifken pencere kapatılınca sistem tepsisine küçült" };
    private readonly CheckBox _chkAutostartGeneral = new() { Content = "Bilgisayar açılışında sistem tepsisinde otomatik başlat" };
    private readonly CheckBox _chkShowThemesHome = new() { Content = "Ana Menü'de 'Dokulu Tema Paletleri' vitrinini göster" };
    private readonly CheckBox _chkShowRecentHome = new() { Content = "Ana Menü'de 'Son Açılan Dosyalar' listesini göster" };
    private readonly CheckBox _chkConfirmClose = new() { Content = "Kaydedilmemiş tasarımları kapatırken onay sor" };

    // ─── Section 2: Modules ───
    private readonly Dictionary<AppModuleId, CheckBox> _moduleChecks = new();
    private readonly TextBlock _moduleCountLabel = new() { FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    // ─── Section 3: School Profile & Logo ───
    private readonly TextBox _schoolName = new() { Watermark = "Örn: Atatürk Anadolu Lisesi" };
    private readonly TextBox _province = new() { Watermark = "Örn: Ankara" };
    private readonly TextBox _district = new() { Watermark = "Örn: Çankaya" };
    private readonly TextBox _institutionHeader = new() { AcceptsReturn = true, Height = 58, Watermark = "T.C.\nÇANKAYA KAYMAKAMLIĞI\nAtatürk Anadolu Lisesi Müdürlüğü" };
    private readonly TextBox _principalName = new() { Watermark = "Örn: Ahmet Yılmaz" };
    private readonly TextBox _principalTitle = new() { Watermark = "Okul Müdürü" };
    private readonly TextBox _vicePrincipalName = new() { Watermark = "Örn: Ayşe Demir" };
    private readonly TextBox _academicYear = new() { Watermark = "2026-2027" };
    private readonly TextBox _phone = new() { Watermark = "0 (312) 000 00 00" };
    private readonly TextBox _email = new() { Watermark = "kurum@meb.k12.tr" };
    private readonly TextBox _address = new() { Watermark = "Okul adresi..." };
    private readonly TextBox _website = new() { Watermark = "https://okul.meb.k12.tr" };
    private readonly TextBox _motto = new() { Watermark = "Tören bekleme ekranında gösterilecek slogan" };
    private readonly Image _logoPreview = new() { Width = 112, Height = 112, Stretch = Stretch.Uniform, IsVisible = false };
    private readonly TextBlock _logoEmptyLabel = new() { Text = "Logo yüklenmedi", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _profileSaveStatus = new() { Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    // ─── Section 4: Storage, Backup & Tools ───
    private readonly TextBlock _exportDirText = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _modeBadgeText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11 };
    private readonly Border _modeBadge = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _dataDirText = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _btnEnablePortable;
    private readonly TextBlock _toolsStatusText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly MediaDownloadEngine _toolInstaller = new();

    // ─── Section 5: Updates & About ───
    private readonly CheckBox _chkUpdatesOnStartup = new() { Content = "Uygulama açılışında güncellemeleri arka planda sessizce denetle" };
    private readonly TextBlock _updateSummaryText = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _updateNotesText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap, Classes = { "muted" } };
    private readonly TextBlock _updateAssetInfoText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar _updateProgressBar = new() { Minimum = 0, Maximum = 100, Height = 8, IsVisible = false };
    private readonly TextBlock _updateProgressLabel = new() { FontSize = 11.5, Classes = { "muted" }, IsVisible = false };
    private readonly Button _btnCheckUpdates;
    private readonly Button _btnApplyUpdate;
    private UpdateCheckResult? _latestCheck;
    private StagedUpdateResult? _stagedUpdate;
    private bool _updateBusy;

    private readonly Control[] _sectionPanels = new Control[5];

    public SettingsView(AppSettings currentSettings, SettingsSection initialSection = SettingsSection.General)
    {
        _settings = currentSettings.Clone();

        _toolInstaller.LogLine += msg => Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed && !string.IsNullOrWhiteSpace(msg))
                _toolsStatusText.Text = msg;
        });
        _toolInstaller.ToolInstallFinished += (ok, tool, msg) => Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            RefreshMediaToolsStatus();
            if (TopLevel.GetTopLevel(this) is Window owner)
                _ = UiHelpers.ShowInfoAsync(owner, ok ? $"{tool} Hazır" : $"{tool} Uyarısı", msg);
        });

        _btnEnablePortable = UiHelpers.MakeButton("Taşınabilir (USB) Modu Etkinleştir", null, () => _ = EnablePortableModeAsync());
        _btnCheckUpdates = UiHelpers.MakeButton("🔍 Güncellemeleri Şimdi Denetle", "primary", () => _ = CheckForUpdatesAsync());
        _btnApplyUpdate = UiHelpers.MakeButton("⬇ İndir, Güncelle ve Yeniden Başlat", "success", () => _ = DownloadAndInstallUpdateAsync());
        _btnApplyUpdate.IsVisible = false;

        _sectionPanels[(int)SettingsSection.General] = BuildGeneralSection();
        _sectionPanels[(int)SettingsSection.Modules] = BuildModulesSection();
        _sectionPanels[(int)SettingsSection.SchoolProfile] = BuildSchoolProfileSection();
        _sectionPanels[(int)SettingsSection.StorageTools] = BuildStorageToolsSection();
        _sectionPanels[(int)SettingsSection.Updates] = BuildUpdatesSection();

        // Left navigation rail
        var navStack = new StackPanel { Spacing = 4 };
        navStack.Children.Add(new TextBlock
        {
            Text = "AYARLAR MERKEZİ",
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Classes = { "muted" },
            Margin = new Thickness(6, 2, 6, 6)
        });
        navStack.Children.Add(MakeNavButton(SettingsSection.General, "🎨 Genel & Görünüm"));
        navStack.Children.Add(MakeNavButton(SettingsSection.Modules, "🧩 Modüller & Özelleştir"));
        navStack.Children.Add(MakeNavButton(SettingsSection.SchoolProfile, "🏫 Okul Profili & Logo"));
        navStack.Children.Add(MakeNavButton(SettingsSection.StorageTools, "💾 Depolama & Araçlar"));
        navStack.Children.Add(MakeNavButton(SettingsSection.Updates, "🔄 Güncelleme & Bilgi"));

        var navCard = UiHelpers.CreateCard(new ScrollViewer { Content = navStack }, 10);
        navCard.Margin = new Thickness(0);

        var root = new Grid
        {
            Margin = new Thickness(12, 8, 12, 12),
            ColumnDefinitions = new ColumnDefinitions("232,10,*")
        };
        Grid.SetColumn(navCard, 0);
        Grid.SetColumn(_contentScroll, 2);
        root.Children.Add(navCard);
        root.Children.Add(_contentScroll);
        Content = root;

        ReloadFromDisk(_settings);
        SelectSection(initialSection);
    }

    public void SelectSection(SettingsSection section)
    {
        _activeSection = section;
        _contentScroll.Content = _sectionPanels[(int)section];

        foreach (var kv in _navButtons)
        {
            bool active = kv.Key == section;
            kv.Value.Classes.Clear();
            if (active) kv.Value.Classes.Add("primary");
            else kv.Value.Classes.Add("ghost");
        }

        if (section == SettingsSection.StorageTools)
            RefreshMediaToolsStatus();
    }

    public void SyncSettings(AppSettings updated)
    {
        _settings = updated.Clone();
        _syncing = true;
        _themeCombo.SelectedIndex = Math.Clamp(_settings.ThemeIndex, 0, ThemeManager.MaxThemeIndex);
        _chkRememberBounds.IsChecked = _settings.RememberWindowBounds;
        _chkMinimizeTray.IsChecked = _settings.MinimizeToTrayWhenBellActive;
        _chkShowThemesHome.IsChecked = _settings.ShowThemeShowcaseOnHome;
        _chkShowRecentHome.IsChecked = _settings.ShowRecentFilesOnHome;
        _chkConfirmClose.IsChecked = _settings.ConfirmUnsavedOnClose;
        _chkUpdatesOnStartup.IsChecked = _settings.CheckUpdatesOnStartup;
        _chkAutostartGeneral.IsChecked = AutostartManager.IsEnabled();

        SelectComboByTag(_autoSaveCombo, _settings.AutoSaveIntervalSeconds.ToString(), defaultIndex: 2);
        RefreshStartupCombo();
        RefreshModuleCheckboxes();
        RefreshExportDirLabel();
        _syncing = false;
    }

    public void SetUpdateCheckResult(UpdateCheckResult result)
    {
        _latestCheck = result;
        _stagedUpdate = null;
        UpdateUiFromCheckResult(result);
    }

    public void ReloadFromDisk(AppSettings? explicitSettings = null)
    {
        var loadedSettings = explicitSettings ?? AppSettingsStore.Load();
        SyncSettings(loadedSettings);

        _syncing = true;
        _profile = SchoolProfileStore.Load();
        _schoolName.Text = _profile.SchoolName;
        _province.Text = _profile.Province;
        _district.Text = _profile.District;
        _institutionHeader.Text = _profile.InstitutionHeader;
        _principalName.Text = _profile.PrincipalName;
        _principalTitle.Text = string.IsNullOrWhiteSpace(_profile.PrincipalTitle) ? "Okul Müdürü" : _profile.PrincipalTitle;
        _vicePrincipalName.Text = _profile.VicePrincipalName;
        _academicYear.Text = string.IsNullOrWhiteSpace(_profile.AcademicYear) ? SchoolProfile.GetDefaultAcademicYear() : _profile.AcademicYear;
        _phone.Text = _profile.Phone;
        _email.Text = _profile.Email;
        _address.Text = _profile.Address;
        _website.Text = _profile.Website;
        _motto.Text = _profile.Motto;
        _logoBase64 = _profile.LogoBase64;
        RefreshLogoPreview();
        RefreshPortableStatus();
        RefreshMediaToolsStatus();
        _syncing = false;
    }

    private Button MakeNavButton(SettingsSection sec, string label)
    {
        var btn = UiHelpers.MakeButton(label, "ghost", () => SelectSection(sec));
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        btn.HorizontalContentAlignment = HorizontalAlignment.Left;
        btn.Padding = new Thickness(10, 8);
        btn.FontSize = 12.5;
        _navButtons[sec] = btn;
        return btn;
    }

    // ─── Section 1: General & Appearance ───

    private Control BuildGeneralSection()
    {
        for (int i = 0; i <= ThemeManager.MaxThemeIndex; i++)
            _themeCombo.Items.Add(ThemeManager.GetDisplayName((AppTheme)i));

        _themeCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing || _themeCombo.SelectedIndex < 0) return;
            _settings.ThemeIndex = _themeCombo.SelectedIndex;
            ThemeManager.ApplyTheme((AppTheme)_settings.ThemeIndex);
            PersistAndNotifySettings();
        };

        _startupCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing || _startupCombo.SelectedItem is not ComboBoxItem ci || ci.Tag is not string tag) return;
            _settings.StartupPage = tag;
            PersistAndNotifySettings();
        };

        _autoSaveCombo.Items.Add(new ComboBoxItem { Content = "Kapalı (Otomatik yedek yok)", Tag = "0" });
        _autoSaveCombo.Items.Add(new ComboBoxItem { Content = "30 Saniyede Bir", Tag = "30" });
        _autoSaveCombo.Items.Add(new ComboBoxItem { Content = "60 Saniyede Bir (Önerilen)", Tag = "60" });
        _autoSaveCombo.Items.Add(new ComboBoxItem { Content = "2 Dakikada Bir", Tag = "120" });
        _autoSaveCombo.Items.Add(new ComboBoxItem { Content = "5 Dakikada Bir", Tag = "300" });
        _autoSaveCombo.SelectionChanged += (_, _) =>
        {
            if (_syncing || _autoSaveCombo.SelectedItem is not ComboBoxItem ci || ci.Tag is not string s) return;
            if (int.TryParse(s, out int secs))
            {
                _settings.AutoSaveIntervalSeconds = secs;
                PersistAndNotifySettings();
            }
        };

        _chkRememberBounds.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.RememberWindowBounds = _chkRememberBounds.IsChecked == true;
            PersistAndNotifySettings();
        };
        _chkMinimizeTray.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.MinimizeToTrayWhenBellActive = _chkMinimizeTray.IsChecked == true;
            PersistAndNotifySettings();
        };
        _chkShowThemesHome.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.ShowThemeShowcaseOnHome = _chkShowThemesHome.IsChecked == true;
            PersistAndNotifySettings();
        };
        _chkShowRecentHome.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.ShowRecentFilesOnHome = _chkShowRecentHome.IsChecked == true;
            PersistAndNotifySettings();
        };
        _chkConfirmClose.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.ConfirmUnsavedOnClose = _chkConfirmClose.IsChecked == true;
            PersistAndNotifySettings();
        };
        _chkAutostartGeneral.IsCheckedChanged += (_, _) => OnAutostartToggled();

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                UiHelpers.CreateCard(new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        UiHelpers.SectionTitle("GÖRÜNÜM VE BAŞLANGIÇ"),
                        UiHelpers.MakeWrapRow(16, 8,
                            MakeLabeled("Uygulama Teması:", _themeCombo),
                            MakeLabeled("Açılış Sayfası / Modülü:", _startupCombo)),
                        _chkShowThemesHome,
                        _chkShowRecentHome
                    }
                }, 14),
                UiHelpers.CreateCard(new StackPanel
                {
                    Spacing = 10,
                    Children =
                    {
                        UiHelpers.SectionTitle("PENCERE, SİSTEM TEPSİSİ VE GÜVENLİK"),
                        _chkRememberBounds,
                        _chkMinimizeTray,
                        _chkAutostartGeneral,
                        new Separator { Margin = new Thickness(0, 2) },
                        MakeLabeled("Otomatik Çökme Kurtarma Aralığı (Tasarımlar):", _autoSaveCombo),
                        _chkConfirmClose
                    }
                }, 14)
            }
        };
    }

    // ─── Section 2: Modules ───

    private Control BuildModulesSection()
    {
        var presetRow = UiHelpers.MakeWrapRow(6, 4,
            UiHelpers.MakeButton("Tümünü Aç (11)", "primary", () => ApplyModulePreset("All")),
            UiHelpers.MakeButton("Sadece Okul İdaresi", null, () => ApplyModulePreset("Admin")),
            UiHelpers.MakeButton("Konferans & Tören", null, () => ApplyModulePreset("Auditorium")),
            UiHelpers.MakeButton("Hafif Paket", null, () => ApplyModulePreset("Essential")),
            UiHelpers.MakeButton("🪄 Kurulum Sihirbazını Başlat", null, () => RerunSetupWizardRequested?.Invoke()),
            _moduleCountLabel);

        var modStack = new StackPanel { Spacing = 8 };
        foreach (var groupKey in new[] { "Auditorium", "Admin" })
        {
            var groupTitle = groupKey == "Auditorium"
                ? "TASARIM, SUNUM VE KONFERANS SALONU"
                : "OKUL YÖNETİMİ VE PLANLAMA";
            modStack.Children.Add(new TextBlock
            {
                Text = groupTitle,
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                Classes = { "muted" },
                Margin = new Thickness(4, 6, 0, 2)
            });

            var groupMods = AppModuleCatalog.All.Where(m => m.Group == groupKey).ToList();
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", (groupMods.Count + 1) / 2)))
            };

            for (int i = 0; i < groupMods.Count; i++)
            {
                var mod = groupMods[i];
                var chk = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
                chk.IsCheckedChanged += (_, _) =>
                {
                    if (_syncing) return;
                    AppModuleCatalog.SetEnabled(_settings, mod.Id, chk.IsChecked == true);
                    RefreshStartupCombo();
                    UpdateModuleCountLabel();
                    PersistAndNotifySettings();
                };
                _moduleChecks[mod.Id] = chk;

                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.Parse(mod.ColorHex)),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = mod.Badge, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeight.Bold }
                };

                var inner = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
                Grid.SetColumn(chk, 0);
                var txt = new StackPanel
                {
                    Spacing = 2,
                    Margin = new Thickness(6, 0, 6, 0),
                    Children =
                    {
                        new TextBlock { Text = mod.Title, FontWeight = FontWeight.SemiBold, FontSize = 12.5 },
                        new TextBlock { Text = mod.ShortDescription, Classes = { "muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                    }
                };
                Grid.SetColumn(txt, 1);
                Grid.SetColumn(badge, 2);
                inner.Children.Add(chk);
                inner.Children.Add(txt);
                inner.Children.Add(badge);

                var card = new Border
                {
                    Classes = { "card" },
                    Margin = new Thickness(4),
                    Padding = new Thickness(10, 8),
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                    Child = inner
                };
                card.PointerPressed += (_, e) =>
                {
                    if (e.Source is not CheckBox)
                        chk.IsChecked = !(chk.IsChecked == true);
                };

                Grid.SetRow(card, i / 2);
                Grid.SetColumn(card, i % 2);
                grid.Children.Add(card);
            }
            modStack.Children.Add(grid);
        }

        return new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                UiHelpers.CreateCard(new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        UiHelpers.SectionTitle("AKTİF MODÜLLERİ YÖNET"),
                        new TextBlock
                        {
                            Text = "Devre dışı bıraktığınız modüller Ana Menü kartlarından, '+ Yeni Sekme ▾' ve üst menülerden gizlenir. Açık kalan sekmeler kesintiye uğramaz.",
                            Classes = { "muted" },
                            FontSize = 12,
                            TextWrapping = TextWrapping.Wrap
                        },
                        presetRow
                    }
                }, 14),
                modStack
            }
        };
    }

    // ─── Section 3: School Profile & Logo ───

    private Control BuildSchoolProfileSection()
    {
        var form = new StackPanel { Spacing = 8 };
        form.Children.Add(UiHelpers.CreateResponsiveBar(
            UiHelpers.SectionTitle("KURUM VE YÖNETİM BİLGİLERİ"),
            UiHelpers.MakeWrapRow(8, 0, _profileSaveStatus, UiHelpers.MakeButton("💾 Profili Kaydet", "primary", SaveProfile))));
        form.Children.Add(MakeLabeled("Okul / Kurum Adı:", _schoolName));

        var locRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var pBox = MakeLabeled("İl:", _province);
        var dBox = MakeLabeled("İlçe:", _district);
        Grid.SetColumn(pBox, 0); Grid.SetColumn(dBox, 2);
        locRow.Children.Add(pBox); locRow.Children.Add(dBox);
        form.Children.Add(locRow);

        form.Children.Add(MakeLabeled("Resmi Yazışma Başlığı (Dilekçe & Resmi Çıktılar):", _institutionHeader));

        var adminRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        var a1 = MakeLabeled("Okul Müdürü:", _principalName);
        var a2 = MakeLabeled("Unvan:", _principalTitle);
        var a3 = MakeLabeled("Müdür Yardımcısı:", _vicePrincipalName);
        Grid.SetColumn(a1, 0); Grid.SetColumn(a2, 2); Grid.SetColumn(a3, 4);
        adminRow.Children.AddRange(new Control[] { a1, a2, a3 });
        form.Children.Add(adminRow);

        var contactRow1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        var c1 = MakeLabeled("Eğitim-Öğretim Yılı:", _academicYear);
        var c2 = MakeLabeled("Telefon:", _phone);
        var c3 = MakeLabeled("E-Posta:", _email);
        Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 2); Grid.SetColumn(c3, 4);
        contactRow1.Children.AddRange(new Control[] { c1, c2, c3 });
        form.Children.Add(contactRow1);

        var contactRow2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var w1 = MakeLabeled("Web Sitesi:", _website);
        var w2 = MakeLabeled("Adres:", _address);
        Grid.SetColumn(w1, 0); Grid.SetColumn(w2, 2);
        contactRow2.Children.Add(w1); contactRow2.Children.Add(w2);
        form.Children.Add(contactRow2);

        form.Children.Add(MakeLabeled("Tören / Karşılama Sloganı:", _motto));

        var logoBox = new Border
        {
            Width = 128,
            Height = 128,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = new Grid { Children = { _logoEmptyLabel, _logoPreview } }
        };
        logoBox.Bind(Border.BorderBrushProperty, this.GetResourceObservable("CardBorderBrush"));

        var logoCard = UiHelpers.CreateCard(UiHelpers.CreateResponsiveBar(
            new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    UiHelpers.SectionTitle("OKUL LOGOSU / AMBLEMİ"),
                    new TextBlock
                    {
                        Text = "Logo otomatik olarak 512px PNG formatına optimize edilir ve tüm resmi çıktılar ile tören bekleme ekranında kullanılır.",
                        Classes = { "muted" },
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap
                    },
                    UiHelpers.MakeWrapRow(8, 4,
                        UiHelpers.MakeButton("Logo Seç...", "primary", () => _ = PickLogoAsync()),
                        UiHelpers.MakeButton("Logoyu Kaldır", "danger", RemoveLogo))
                }
            },
            logoBox), 14);

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                UiHelpers.CreateCard(form, 14),
                logoCard
            }
        };
    }

    // ─── Section 4: Storage, Backup & Diagnostics Tools ───

    private Control BuildStorageToolsSection()
    {
        var exportCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("VARSAYILAN DIŞA AKTARMA KLASÖRÜ"),
                _exportDirText,
                UiHelpers.MakeWrapRow(8, 4,
                    UiHelpers.MakeButton("📁 Klasör Seç...", "primary", () => _ = PickExportDirectoryAsync()),
                    UiHelpers.MakeButton("Temizle (Varsayılan)", null, () =>
                    {
                        _settings.LastExportDirectory = string.Empty;
                        RefreshExportDirLabel();
                        PersistAndNotifySettings();
                    }),
                    UiHelpers.MakeButton("Klasörü Aç", null, () =>
                    {
                        var dir = string.IsNullOrWhiteSpace(_settings.LastExportDirectory)
                            ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                            : _settings.LastExportDirectory;
                        OpenFolder(dir);
                    }))
            }
        }, 14);

        _modeBadge.Child = _modeBadgeText;
        var portableBackupCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("TAŞINABİLİR MOD VE USB YEDEKLEME"),
                _modeBadge,
                _dataDirText,
                UiHelpers.MakeWrapRow(8, 4,
                    _btnEnablePortable,
                    UiHelpers.MakeButton("Veri Klasörünü Aç", null, () => OpenFolder(AppStoragePaths.GetDataDirectory()))),
                new Separator { Margin = new Thickness(0, 2) },
                UiHelpers.MakeWrapRow(8, 4,
                    UiHelpers.MakeButton("Tüm Okul Ayarlarını Yedekle (.zip)", "primary", () => _ = ExportBackupAsync()),
                    UiHelpers.MakeButton("Yedekten Geri Yükle (.zip)", null, () => _ = ImportBackupAsync()))
            }
        }, 14);

        var toolsCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("MEDYA & VİDEO MOTORU DURUMU"),
                _toolsStatusText,
                UiHelpers.MakeWrapRow(8, 4,
                    UiHelpers.MakeButton("Durumu Yenile", null, RefreshMediaToolsStatus),
                    UiHelpers.MakeButton("yt-dlp & JS Kur/Güncelle", "primary", () => _toolInstaller.InstallOrUpdateYtDlpAndDeno()),
                    UiHelpers.MakeButton("FFmpeg Kur", null, () => _toolInstaller.InstallFfmpeg()),
                    UiHelpers.MakeButton("Araçlar Klasörü", null, () => OpenFolder(MediaDownloadEngine.ToolsDirectory())))
            }
        }, 14);

        var maintenanceCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("TANILAMA VE BAKIM ARAÇLARI"),
                new TextBlock
                {
                    Text = "Hata kayıtlarını inceleyebilir, eski geçici kurtarma dosyalarını temizleyebilir veya uygulama ayarlarını sıfırlayabilirsiniz.",
                    Classes = { "muted" },
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap
                },
                UiHelpers.MakeWrapRow(8, 4,
                    UiHelpers.MakeButton("📋 Hata Kaydını Görüntüle (crash.log)", null, () => _ = ViewCrashLogAsync()),
                    UiHelpers.MakeButton("Hata Kaydını Temizle", null, ClearCrashLog),
                    UiHelpers.MakeButton("Otomatik Kurtarma Önbelleğini Temizle", null, () => _ = ClearAutosaveCacheAsync()),
                    UiHelpers.MakeButton("⚠ Ayarları Varsayılana Sıfırla", "danger", () => _ = ResetAllSettingsAsync()))
            }
        }, 14);

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children = { exportCard, portableBackupCard, toolsCard, maintenanceCard }
        };
    }

    // ─── Section 5: Updates & About ───

    private Control BuildUpdatesSection()
    {
        _chkUpdatesOnStartup.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            _settings.CheckUpdatesOnStartup = _chkUpdatesOnStartup.IsChecked == true;
            PersistAndNotifySettings();
        };

        var mode = AppUpdateService.DetectInstallMode();
        _updateSummaryText.Text = $"Mevcut sürüm: v{AppUpdateService.CurrentVersion}";
        _updateAssetInfoText.Text = $"Kurulum türü: {AppUpdateService.GetInstallModeDisplayName(mode)}";
        _updateNotesText.Text = "GitHub'daki yeni sürümleri denetlemek için 'Güncellemeleri Şimdi Denetle' butonuna tıklayın.";

        var actionRow = UiHelpers.MakeWrapRow(8, 4,
            _btnCheckUpdates,
            _btnApplyUpdate,
            UiHelpers.MakeButton("GitHub Releases Sayfasını Aç", null, () => OpenUrl(_latestCheck?.HtmlUrl ?? AppUpdateService.ReleasesPageUrl)));

        var updateCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                UiHelpers.SectionTitle("UYGULAMA GÜNCELLEME YÖNETİCİSİ"),
                _updateSummaryText,
                _updateAssetInfoText,
                _chkUpdatesOnStartup,
                actionRow,
                _updateProgressBar,
                _updateProgressLabel
            }
        }, 14);

        var notesCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                UiHelpers.SectionTitle("SÜRÜM NOTLARI VE HAKKINDA"),
                new ScrollViewer { MaxHeight = 220, Content = _updateNotesText },
                new Separator { Margin = new Thickness(0, 4) },
                new TextBlock
                {
                    Text = $"OkulTorenStudio v{AppUpdateService.CurrentVersion} (.NET 8 • Avalonia UI 11 • SkiaSharp • PdfPig)  •  Açık kaynaklı okul tören ve yönetim stüdyosu.",
                    Classes = { "muted" },
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap
                }
            }
        }, 14);

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children = { updateCard, notesCard }
        };
    }

    // ─── Update Logic ───

    private async Task CheckForUpdatesAsync()
    {
        if (_updateBusy || _disposed) return;
        _updateBusy = true;
        _btnCheckUpdates.IsEnabled = false;
        _btnApplyUpdate.IsEnabled = false;
        _updateSummaryText.Text = "GitHub Releases kontrol ediliyor...";

        try
        {
            var res = await AppUpdateService.CheckForUpdateAsync();
            if (_disposed) return;
            SetUpdateCheckResult(res);
        }
        finally
        {
            _updateBusy = false;
            _btnCheckUpdates.IsEnabled = true;
            _btnApplyUpdate.IsEnabled = true;
        }
    }

    private void UpdateUiFromCheckResult(UpdateCheckResult res)
    {
        if (!res.Success)
        {
            _updateSummaryText.Text = "⚠ " + res.ErrorMessage;
            _updateSummaryText.Foreground = new SolidColorBrush(Color.Parse("#D97706"));
            _btnApplyUpdate.IsVisible = false;
            return;
        }

        if (!res.HasUpdate)
        {
            _updateSummaryText.Text = $"✓ Güncelsiniz! En son sürüm (v{res.CurrentVersion}) kullanılıyor.";
            _updateSummaryText.Foreground = new SolidColorBrush(Color.Parse("#16A34A"));
            _updateAssetInfoText.Text = $"Kurulum türü: {AppUpdateService.GetInstallModeDisplayName(res.InstallMode)}";
            _updateNotesText.Text = string.IsNullOrWhiteSpace(res.ReleaseNotes) ? "Ek sürüm notu girilmemiş." : res.ReleaseNotes;
            _btnApplyUpdate.IsVisible = false;
            return;
        }

        _updateSummaryText.Text = $"✨ Yeni sürüm mevcut: v{res.LatestVersion} (sizdeki: v{res.CurrentVersion})";
        _updateSummaryText.Foreground = new SolidColorBrush(Color.Parse("#2563EB"));
        _updateNotesText.Text = string.IsNullOrWhiteSpace(res.ReleaseNotes) ? $"Sürüm: {res.ReleaseName}" : res.ReleaseNotes;

        if (res.InstallMode == UpdateInstallMode.DevelopmentSourceBuild)
        {
            _updateAssetInfoText.Text = "Geliştirici/kaynak kod çalışma modundasınız: yerel değişikliklerin ezilmemesi için 'git pull' veya GitHub Releases sayfasını kullanın.";
            _btnApplyUpdate.IsVisible = false;
            return;
        }

        if (res.SelectedAsset is { } asset)
        {
            double mb = asset.SizeBytes > 0 ? asset.SizeBytes / (1024.0 * 1024.0) : 0;
            bool isLite = asset.Name.Contains("AppUpdate", StringComparison.OrdinalIgnoreCase);
            string kindTag = isLite ? "Hafif Güncelleme Paketi (tools & libvlc korunur)" : "Tam Kurulum Paketi";
            _updateAssetInfoText.Text = $"Hazır paket: {asset.Name} ({mb:0.1} MB) — {kindTag}";

            _btnApplyUpdate.Content = res.InstallMode == UpdateInstallMode.LinuxSystemDeb
                ? "⬇ .deb Paketini İndir"
                : "⬇ İndir, Güncelle ve Yeniden Başlat";
            _btnApplyUpdate.IsVisible = true;
        }
        else
        {
            _updateAssetInfoText.Text = "Bu platform için otomatik indirme paketi bulunamadı; GitHub Releases sayfasından manuel indirebilirsiniz.";
            _btnApplyUpdate.IsVisible = false;
        }
    }

    private async Task DownloadAndInstallUpdateAsync()
    {
        if (_updateBusy || _disposed || _latestCheck is not { Success: true, HasUpdate: true } check) return;

        var owner = TopLevel.GetTopLevel(this) as Window;
        _updateBusy = true;
        _btnCheckUpdates.IsEnabled = false;
        _btnApplyUpdate.IsEnabled = false;
        _updateProgressBar.IsVisible = true;
        _updateProgressLabel.IsVisible = true;
        _updateProgressBar.Value = 0;

        try
        {
            var progress = new Progress<(double Percent, string Status)>(p =>
            {
                if (_disposed) return;
                _updateProgressBar.Value = p.Percent;
                _updateProgressLabel.Text = p.Status;
            });

            var staged = await AppUpdateService.DownloadAndStageUpdateAsync(check, progress);
            if (_disposed) return;

            if (!staged.Success)
            {
                _updateProgressLabel.Text = staged.ErrorMessage;
                if (owner is not null)
                    await UiHelpers.ShowInfoAsync(owner, "Güncelleme Hatası", staged.ErrorMessage);
                return;
            }

            _stagedUpdate = staged;

            if (staged.InstallMode == UpdateInstallMode.LinuxSystemDeb)
            {
                if (owner is not null)
                {
                    await UiHelpers.ShowInfoAsync(owner, ".deb Paketi İndirildi",
                        $"Paket indirildi:\n{staged.DownloadedFilePath}\n\nYüklemek için uçbirimde şu komutu çalıştırın:\nsudo apt install \"{staged.DownloadedFilePath}\"");
                }
                return;
            }

            if (owner is not null)
            {
                var confirm = await UiHelpers.ShowChoiceAsync(owner, "Güncellemeyi Uygula ve Yeniden Başlat",
                    $"OkulTorenStudio v{staged.Version} kurulumu hazırlandı.\nOkul ayarlarınız, verileriniz ve indirilen araçlar (tools/libvlc) korunacaktır.\n\nUygulama kapatılıp güncellenerek yeniden başlatılsın mı?",
                    "Şimdi Yeniden Başlat", "Daha Sonra");
                if (confirm != "Şimdi Yeniden Başlat") return;
            }

            if (AppUpdateService.LaunchStagedUpdateAndPrepareExit(staged, out var err))
            {
                RestartForUpdateRequested?.Invoke();
            }
            else if (owner is not null)
            {
                await UiHelpers.ShowInfoAsync(owner, "Güncelleme Başlatılamadı", err);
            }
        }
        finally
        {
            _updateBusy = false;
            _btnCheckUpdates.IsEnabled = true;
            _btnApplyUpdate.IsEnabled = true;
        }
    }

    // ─── Helpers ───

    private void ApplyModulePreset(string presetKey)
    {
        AppModuleCatalog.ApplyPreset(_settings, presetKey);
        _syncing = true;
        RefreshModuleCheckboxes();
        RefreshStartupCombo();
        _syncing = false;
        PersistAndNotifySettings();
    }

    private void RefreshModuleCheckboxes()
    {
        foreach (var kv in _moduleChecks)
            kv.Value.IsChecked = AppModuleCatalog.IsEnabled(_settings, kv.Key);
        UpdateModuleCountLabel();
    }

    private void UpdateModuleCountLabel()
    {
        int cnt = AppModuleCatalog.GetEnabledModuleKeys(_settings).Count;
        _moduleCountLabel.Text = $"{cnt} / {AppModuleCatalog.All.Count} modül etkin";
    }

    private void RefreshStartupCombo()
    {
        _startupCombo.Items.Clear();
        _startupCombo.Items.Add(new ComboBoxItem { Content = "🏠 Ana Menü", Tag = "Home" });
        int selIdx = 0;
        int idx = 1;
        foreach (var mod in AppModuleCatalog.All)
        {
            if (!AppModuleCatalog.IsEnabled(_settings, mod.Id)) continue;
            _startupCombo.Items.Add(new ComboBoxItem { Content = mod.Title, Tag = mod.Key });
            if (string.Equals(mod.Key, _settings.StartupPage, StringComparison.OrdinalIgnoreCase))
                selIdx = idx;
            idx++;
        }
        _startupCombo.SelectedIndex = selIdx;
    }

    private void RefreshExportDirLabel()
    {
        UiHelpers.DefaultExportDirectory = _settings.LastExportDirectory;
        _exportDirText.Text = string.IsNullOrWhiteSpace(_settings.LastExportDirectory)
            ? "Varsayılan sistem klasörü kullanılıyor (seçilmedi)."
            : "Seçili klasör: " + _settings.LastExportDirectory;
    }

    private void RefreshMediaToolsStatus()
    {
        var yt = MediaDownloadEngine.LocateYtDlp();
        var ff = MediaDownloadEngine.LocateFfmpeg();
        var js = MediaDownloadEngine.LocateJsRuntime(out var jsName);
        LibVlcHost.EnsureInitialized();
        var vlcStatus = LibVlcHost.IsAvailable ? "✓ Hazır" : $"✕ Yok ({LibVlcHost.UnavailableReason})";

        _toolsStatusText.Text =
            $"• yt-dlp: {(string.IsNullOrEmpty(yt) ? "✕ Kurulu değil" : "✓ Hazır (" + Path.GetFileName(yt) + ")")}\n" +
            $"• FFmpeg: {(string.IsNullOrEmpty(ff) ? "✕ Kurulu değil" : "✓ Hazır")}\n" +
            $"• JS Motoru (Deno/Node): {(string.IsNullOrEmpty(js) ? "✕ Kurulu değil" : $"✓ Hazır ({jsName})")}\n" +
            $"• LibVLC Video/Ses: {vlcStatus}";
    }

    private async Task PickExportDirectoryAsync()
    {
        var folder = await UiHelpers.PickFolderAsync(this, "Varsayılan Dışa Aktarma Klasörünü Seçin");
        if (string.IsNullOrWhiteSpace(folder)) return;
        _settings.LastExportDirectory = folder;
        RefreshExportDirLabel();
        PersistAndNotifySettings();
    }

    private void PersistAndNotifySettings()
    {
        AppSettingsStore.Save(_settings);
        SettingsChanged?.Invoke(_settings.Clone());
    }

    private void RefreshLogoPreview()
    {
        var prevBmp = _logoPreview.Source as Bitmap;
        if (string.IsNullOrWhiteSpace(_logoBase64))
        {
            _logoPreview.Source = null;
            prevBmp?.Dispose();
            _logoPreview.IsVisible = false;
            _logoEmptyLabel.IsVisible = true;
            return;
        }

        try
        {
            var bytes = Convert.FromBase64String(_logoBase64);
            using var ms = new MemoryStream(bytes);
            _logoPreview.Source = new Bitmap(ms);
            prevBmp?.Dispose();
            _logoPreview.IsVisible = true;
            _logoEmptyLabel.IsVisible = false;
        }
        catch
        {
            _logoPreview.Source = null;
            prevBmp?.Dispose();
            _logoPreview.IsVisible = false;
            _logoEmptyLabel.IsVisible = true;
        }
    }

    private void RefreshPortableStatus()
    {
        bool portable = AppStoragePaths.IsPortableMode;
        _modeBadgeText.Text = portable ? "USB Taşınabilir Mod Etkin" : "Standart Mod (Sistem Klasörü)";
        _modeBadge.Background = new SolidColorBrush(Color.Parse(portable ? "#059669" : "#2563EB"));
        _dataDirText.Text = "Veri Dizini: " + AppStoragePaths.GetDataDirectory();
        _btnEnablePortable.IsEnabled = !portable;
    }

    private async Task PickLogoAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Okul Logosu Seç",
            ("Görsel Dosyaları", new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" }));
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            using var src = SKBitmap.Decode(path);
            if (src is null)
            {
                if (TopLevel.GetTopLevel(this) is Window w)
                    await UiHelpers.ShowInfoAsync(w, "Hata", "Görsel dosyası okunamadı.");
                return;
            }

            const int maxSide = 512;
            SKBitmap target = src;
            bool ownsTarget = false;
            if (src.Width > maxSide || src.Height > maxSide)
            {
                double scale = Math.Min((double)maxSide / src.Width, (double)maxSide / src.Height);
                int nw = Math.Max(1, (int)Math.Round(src.Width * scale));
                int nh = Math.Max(1, (int)Math.Round(src.Height * scale));
                target = new SKBitmap(nw, nh, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                ownsTarget = true;
                using var canvas = new SKCanvas(target);
                using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(src, new SKRect(0, 0, nw, nh), paint);
            }

            try
            {
                var png = ImageProcessor.EncodePng(target);
                _logoBase64 = Convert.ToBase64String(png);
                RefreshLogoPreview();
            }
            finally
            {
                if (ownsTarget) target.Dispose();
            }
        }
        catch (Exception ex)
        {
            if (TopLevel.GetTopLevel(this) is Window w)
                await UiHelpers.ShowInfoAsync(w, "Logo Hatası", ex.Message);
        }
    }

    private void RemoveLogo()
    {
        _logoBase64 = string.Empty;
        RefreshLogoPreview();
    }

    private void SaveProfile()
    {
        _profile = new SchoolProfile
        {
            SchoolName = (_schoolName.Text ?? string.Empty).Trim(),
            Province = (_province.Text ?? string.Empty).Trim(),
            District = (_district.Text ?? string.Empty).Trim(),
            InstitutionHeader = (_institutionHeader.Text ?? string.Empty).Trim(),
            PrincipalName = (_principalName.Text ?? string.Empty).Trim(),
            PrincipalTitle = string.IsNullOrWhiteSpace(_principalTitle.Text) ? "Okul Müdürü" : _principalTitle.Text.Trim(),
            VicePrincipalName = (_vicePrincipalName.Text ?? string.Empty).Trim(),
            AcademicYear = string.IsNullOrWhiteSpace(_academicYear.Text) ? SchoolProfile.GetDefaultAcademicYear() : _academicYear.Text.Trim(),
            Phone = (_phone.Text ?? string.Empty).Trim(),
            Email = (_email.Text ?? string.Empty).Trim(),
            Address = (_address.Text ?? string.Empty).Trim(),
            Website = (_website.Text ?? string.Empty).Trim(),
            Motto = (_motto.Text ?? string.Empty).Trim(),
            LogoBase64 = _logoBase64
        };

        SchoolProfileStore.Save(_profile);
        _profileSaveStatus.Text = $"✓ Kaydedildi ({DateTime.Now:HH:mm:ss})";
        _profileSaveStatus.Foreground = new SolidColorBrush(Color.Parse("#16A34A"));
        ProfileSaved?.Invoke(_profile);
    }

    private async Task EnablePortableModeAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var choice = await UiHelpers.ShowChoiceAsync(owner, "Taşınabilir (USB) Modu Etkinleştir",
            "Tüm okul ayarları, zil saatleri, dahili zil sesleri ve dilekçe şablonları uygulama klasörünün yanındaki 'data' klasörüne kopyalanacaktır.\n" +
            "Böylece uygulamayı USB bellek ile başka bilgisayara taşıdığınızda tüm ayarlarınız korunur.\n\nDevam edilsin mi?",
            "Etkinleştir", "İptal");
        if (choice != "Etkinleştir") return;

        if (AppStoragePaths.EnablePortableMode(out var targetDir, out var err))
        {
            RefreshPortableStatus();
            PortableModeChanged?.Invoke();
            await UiHelpers.ShowInfoAsync(owner, "Taşınabilir Mod Etkin", $"Veriler artık şu klasörde saklanıyor:\n{targetDir}");
        }
        else
        {
            await UiHelpers.ShowInfoAsync(owner, "Hata", err);
        }
    }

    private async Task ExportBackupAsync()
    {
        var suggested = $"OkulToren_Yedek_{DateTime.Now:yyyyMMdd}.zip";
        var path = await UiHelpers.PickSaveFileAsync(this, "Okul Ayarlarını Yedekle", suggested, "zip", "ZIP Yedek Paketi", "*.zip");
        if (string.IsNullOrEmpty(path)) return;

        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        if (SchoolProfileStore.ExportBackupZip(path, out var err))
            await UiHelpers.ShowInfoAsync(owner, "Yedekleme Tamamlandı", "Okul profili, zil planı, dilekçeler ve sesler yedeklendi:\n" + path);
        else
            await UiHelpers.ShowInfoAsync(owner, "Yedekleme Hatası", err);
    }

    private async Task ImportBackupAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var confirm = await UiHelpers.ShowChoiceAsync(owner, "Yedekten Geri Yükle",
            "Seçeceğiniz yedek paketi mevcut okul profili, zil planı ve dilekçe ayarlarının üzerine yazacaktır.\nDevam etmek istiyor musunuz?",
            "Dosya Seç ve Geri Yükle", "İptal");
        if (confirm != "Dosya Seç ve Geri Yükle") return;

        var path = await UiHelpers.PickOpenFileAsync(this, "Yedek Paketi Seç (.zip)", ("ZIP Yedek", new[] { "*.zip" }));
        if (string.IsNullOrEmpty(path)) return;

        if (SchoolProfileStore.ImportBackupZip(path, out var err))
        {
            ReloadFromDisk();
            BackupRestored?.Invoke();
            await UiHelpers.ShowInfoAsync(owner, "Geri Yükleme Başarılı", "Tüm okul ayarları ve zil sesleri başarıyla geri yüklendi.");
        }
        else
        {
            await UiHelpers.ShowInfoAsync(owner, "Geri Yükleme Hatası", err);
        }
    }

    private async Task ViewCrashLogAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var logPath = Path.Combine(AppStoragePaths.GetDataDirectory(), "crash.log");
        if (!File.Exists(logPath))
        {
            await UiHelpers.ShowInfoAsync(owner, "Hata Kaydı Yok", "Harika! Şu ana kadar kaydedilmiş herhangi bir kritik hata (crash.log) bulunmuyor.");
            return;
        }
        try
        {
            var txt = await File.ReadAllTextAsync(logPath);
            if (txt.Length > 12000) txt = "... (son kayıtlar)\n" + txt[^12000..];
            await UiHelpers.ShowInfoAsync(owner, "Tanılama Günlüğü (crash.log)", txt);
        }
        catch (Exception ex)
        {
            await UiHelpers.ShowInfoAsync(owner, "Okuma Hatası", ex.Message);
        }
    }

    private void ClearCrashLog()
    {
        try
        {
            var logPath = Path.Combine(AppStoragePaths.GetDataDirectory(), "crash.log");
            if (File.Exists(logPath)) File.Delete(logPath);
            if (TopLevel.GetTopLevel(this) is Window owner)
                _ = UiHelpers.ShowInfoAsync(owner, "Temizlendi", "Hata kaydı (crash.log) temizlendi.");
        }
        catch { }
    }

    private async Task ClearAutosaveCacheAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        try
        {
            var dir = AppStoragePaths.GetAutoSaveDirectory();
            int deleted = 0;
            if (Directory.Exists(dir))
            {
                foreach (var f in Directory.GetFiles(dir, "*.toren"))
                {
                    File.Delete(f);
                    deleted++;
                }
            }
            await UiHelpers.ShowInfoAsync(owner, "Önbellek Temizlendi", $"{deleted} adet otomatik kurtarma dosyası temizlendi.");
        }
        catch (Exception ex)
        {
            await UiHelpers.ShowInfoAsync(owner, "Hata", ex.Message);
        }
    }

    private async Task ResetAllSettingsAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        var choice = await UiHelpers.ShowChoiceAsync(owner, "Ayarları Varsayılana Sıfırla",
            "Tema, modül seçimleri, başlangıç ve otomatik kaydetme ayarları varsayılan haline dönecektir (Okul profili, zil saatleri ve dilekçeler silinmez).\n\nDevam edilsin mi?",
            "Sıfırla", "İptal");
        if (choice != "Sıfırla") return;

        var reset = AppSettingsStore.ResetToDefaults(keepFirstRunCompleted: true);
        SyncSettings(reset);
        ThemeManager.ApplyTheme((AppTheme)reset.ThemeIndex);
        SettingsChanged?.Invoke(reset.Clone());
        await UiHelpers.ShowInfoAsync(owner, "Sıfırlandı", "Uygulama ayarları varsayılana döndürüldü.");
    }

    private async void OnAutostartToggled()
    {
        if (_syncing) return;
        try
        {
            bool target = _chkAutostartGeneral.IsChecked == true;
            if (!AutostartManager.SetEnabled(target, out var err))
            {
                _syncing = true;
                _chkAutostartGeneral.IsChecked = !target;
                _syncing = false;
                if (TopLevel.GetTopLevel(this) is Window owner)
                    await UiHelpers.ShowInfoAsync(owner, "Otomatik Başlatma Hatası", err);
            }
        }
        catch { }
    }

    private static void SelectComboByTag(ComboBox cb, string tag, int defaultIndex = 0)
    {
        for (int i = 0; i < cb.Items.Count; i++)
        {
            if (cb.Items[i] is ComboBoxItem ci && ci.Tag is string t && string.Equals(t, tag, StringComparison.OrdinalIgnoreCase))
            {
                cb.SelectedIndex = i;
                return;
            }
        }
        if (cb.Items.Count > 0)
            cb.SelectedIndex = Math.Clamp(defaultIndex, 0, cb.Items.Count - 1);
    }

    private static StackPanel MakeLabeled(string label, Control input) => new()
    {
        Spacing = 4,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold },
            input
        }
    };

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Directory.CreateDirectory(path);
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var psi = new ProcessStartInfo("open") { UseShellExecute = false };
                psi.ArgumentList.Add(path);
                Process.Start(psi);
            }
            else
            {
                var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                psi.ArgumentList.Add(path);
                Process.Start(psi);
            }
        }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                var psi = new ProcessStartInfo("open") { UseShellExecute = false };
                psi.ArgumentList.Add(url);
                Process.Start(psi);
            }
            else
            {
                var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                psi.ArgumentList.Add(url);
                Process.Start(psi);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _toolInstaller.Dispose();
        var prevBmp = _logoPreview.Source as Bitmap;
        _logoPreview.Source = null;
        prevBmp?.Dispose();
    }
}
