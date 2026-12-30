using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    private bool _profileDirty;
    private bool _disposed;
    private SettingsSection _activeSection = SettingsSection.General;

    private readonly Dictionary<SettingsSection, (Border Row, Border Indicator, VectorIcon Icon, TextBlock Label)> _navItems = new();
    private readonly ScrollViewer _contentScroll = new();

    // ─── Section 1: General & Appearance ───
    private Dictionary<AppTheme, (Border Card, Border CheckBadge)> _themeCards = new();
    private readonly ComboBox _startupCombo = new() { MinWidth = 260 };
    private readonly ComboBox _autoSaveCombo = new() { MinWidth = 220 };
    private readonly CheckBox _chkRememberBounds = new() { Content = "Son pencere boyutunu hatırla" };
    private readonly CheckBox _chkMinimizeTray = new() { Content = "Zil aktifken pencere kapatılınca sistem tepsisine küçült" };
    private readonly CheckBox _chkAutostartGeneral = new() { Content = "Bilgisayar açılışında sistem tepsisinde otomatik başlat" };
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
    private readonly TextBlock _modeBadgeText = new() { FontWeight = FontWeight.SemiBold, FontSize = 11 };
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
        _settings.ThemeIndex = ThemeManager.NormalizeThemeIndex(_settings.ThemeIndex);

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

        _btnEnablePortable = UiHelpers.MakeIconButton(AppIconKey.HardDrive, "Taşınabilir (USB) Modu Etkinleştir", null,
            () => _ = EnablePortableModeAsync(), null, 14);
        _btnCheckUpdates = UiHelpers.MakeIconButton(AppIconKey.Refresh, "Güncellemeleri Denetle", "primary",
            () => _ = CheckForUpdatesAsync(), null, 14);
        _btnApplyUpdate = UiHelpers.MakeIconButton(AppIconKey.Download, "İndir, Güncelle ve Yeniden Başlat", "success",
            () => _ = DownloadAndInstallUpdateAsync(), null, 14);
        _btnApplyUpdate.IsVisible = false;

        _sectionPanels[(int)SettingsSection.General] = BuildGeneralSection();
        _sectionPanels[(int)SettingsSection.Modules] = BuildModulesSection();
        _sectionPanels[(int)SettingsSection.SchoolProfile] = BuildSchoolProfileSection();
        _sectionPanels[(int)SettingsSection.StorageTools] = BuildStorageToolsSection();
        _sectionPanels[(int)SettingsSection.Updates] = BuildUpdatesSection();

        // Left navigation rail
        var navStack = new StackPanel { Spacing = 3 };
        navStack.Children.Add(new TextBlock
        {
            Text = "Ayarlar",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Classes = { "muted" },
            Margin = new Thickness(10, 4, 8, 6)
        });
        navStack.Children.Add(MakeNavItem(SettingsSection.General, AppIconKey.Palette, "Genel & Görünüm"));
        navStack.Children.Add(MakeNavItem(SettingsSection.Modules, AppIconKey.Shapes, "Modüller"));
        navStack.Children.Add(MakeNavItem(SettingsSection.SchoolProfile, AppIconKey.School, "Okul Profili & Logo"));
        navStack.Children.Add(MakeNavItem(SettingsSection.StorageTools, AppIconKey.HardDrive, "Depolama & Araçlar"));
        navStack.Children.Add(MakeNavItem(SettingsSection.Updates, AppIconKey.Update, "Güncelleme & Bilgi"));

        var navCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(8),
            Child = new ScrollViewer { Content = navStack }
        };

        var root = new Grid
        {
            Margin = new Thickness(14, 12, 14, 14),
            ColumnDefinitions = new ColumnDefinitions("220,12,*")
        };
        Grid.SetColumn(navCard, 0);
        Grid.SetColumn(_contentScroll, 2);
        root.Children.Add(navCard);
        root.Children.Add(_contentScroll);
        Content = root;

        WireProfileDirtyHandlers();
        ReloadFromDisk(_settings);
        SelectSection(initialSection);
    }

    public void SelectSection(SettingsSection section)
    {
        _activeSection = section;
        _contentScroll.Content = _sectionPanels[(int)section];

        foreach (var kv in _navItems)
        {
            bool active = kv.Key == section;
            var (row, indicator, icon, label) = kv.Value;
            indicator.IsVisible = active;
            if (active)
            {
                row[!Border.BackgroundProperty] = row.GetResourceObservable("SelectedItemBgBrush").ToBinding();
                icon[!VectorIcon.IconBrushProperty] = icon.GetResourceObservable("AccentTextBrush").ToBinding();
                label[!TextBlock.ForegroundProperty] = label.GetResourceObservable("PrimaryTextBrush").ToBinding();
                label.FontWeight = FontWeight.SemiBold;
            }
            else
            {
                row.Background = Brushes.Transparent;
                icon[!VectorIcon.IconBrushProperty] = icon.GetResourceObservable("MutedTextBrush").ToBinding();
                label[!TextBlock.ForegroundProperty] = label.GetResourceObservable("MutedTextBrush").ToBinding();
                label.FontWeight = FontWeight.Medium;
            }
        }

        if (section == SettingsSection.StorageTools)
            RefreshMediaToolsStatus();
    }

    public void SyncSettings(AppSettings updated)
    {
        _settings = updated.Clone();
        _settings.ThemeIndex = ThemeManager.NormalizeThemeIndex(_settings.ThemeIndex);
        _syncing = true;
        UpdateThemeCardSelection(_themeCards, (AppTheme)_settings.ThemeIndex);
        _chkRememberBounds.IsChecked = _settings.RememberWindowBounds;
        _chkMinimizeTray.IsChecked = _settings.MinimizeToTrayWhenBellActive;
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
        SetProfileDirty(false);
        _syncing = false;
    }

    private Border MakeNavItem(SettingsSection sec, AppIconKey iconKey, string text)
    {
        var indicator = new Border
        {
            Width = 3,
            Height = 18,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        indicator[!Border.BackgroundProperty] = indicator.GetResourceObservable("AccentBrush").ToBinding();

        var icon = AppIcons.Create(iconKey, 15);
        var label = new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(6, 8, 10, 8),
            Cursor = new Cursor(StandardCursorType.Hand),
            Background = Brushes.Transparent,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { indicator, icon, label }
            }
        };
        row.PointerEntered += (_, _) =>
        {
            if (_activeSection != sec)
                row.Background = UiHelpers.GetBrush(row, "HoverItemBgBrush", "#101D4ED8");
        };
        row.PointerExited += (_, _) =>
        {
            if (_activeSection != sec)
                row.Background = Brushes.Transparent;
        };
        row.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                SelectSection(sec);
        };

        _navItems[sec] = (row, indicator, icon, label);
        return row;
    }

    // ─── Shared Visual Theme Picker (used by SettingsView & FirstRunSetupDialog) ───

    internal static Control BuildThemePicker(
        AppTheme selected,
        Action<AppTheme> onSelect,
        out Dictionary<AppTheme, (Border Card, Border CheckBadge)> cardMap,
        bool compact = false)
    {
        var map = new Dictionary<AppTheme, (Border Card, Border CheckBadge)>();
        var root = new StackPanel { Spacing = compact ? 10 : 14 };

        foreach (var category in new[] { ThemeCategory.Light, ThemeCategory.Dark, ThemeCategory.TexturedGradient })
        {
            var items = ThemeManager.AllThemes.Where(t => t.Category == category).ToList();
            if (items.Count == 0) continue;

            var section = new StackPanel { Spacing = 6 };
            section.Children.Add(new TextBlock
            {
                Text = ThemeManager.GetCategoryTitle(category),
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Classes = { "muted" }
            });

            int cols = category == ThemeCategory.TexturedGradient ? 3 : 2;
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", cols))),
                RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", (items.Count + cols - 1) / cols)))
            };

            for (int i = 0; i < items.Count; i++)
            {
                var desc = items[i];
                var (card, badge) = MakeThemePreviewCard(desc, compact, () =>
                {
                    UpdateThemeCardSelection(map, desc.Theme);
                    onSelect(desc.Theme);
                });

                int r = i / cols;
                int c = i % cols;
                card.Margin = new Thickness(c == 0 ? 0 : 4, r == 0 ? 0 : 4, c == cols - 1 ? 0 : 4, 0);
                Grid.SetRow(card, r);
                Grid.SetColumn(card, c);
                grid.Children.Add(card);
                map[desc.Theme] = (card, badge);
            }

            section.Children.Add(grid);
            root.Children.Add(section);
        }

        UpdateThemeCardSelection(map, selected);
        cardMap = map;
        return root;
    }

    internal static void UpdateThemeCardSelection(Dictionary<AppTheme, (Border Card, Border CheckBadge)> map, AppTheme selected)
    {
        foreach (var kv in map)
        {
            bool isSel = kv.Key == selected;
            var (card, badge) = kv.Value;
            badge.IsVisible = isSel;
            if (isSel)
            {
                card.BorderThickness = new Thickness(2);
                card[!Border.BorderBrushProperty] = card.GetResourceObservable("AccentBrush").ToBinding();
                card[!Border.BackgroundProperty] = card.GetResourceObservable("SelectedItemBgBrush").ToBinding();
            }
            else
            {
                card.BorderThickness = new Thickness(1);
                card[!Border.BorderBrushProperty] = card.GetResourceObservable("CardBorderBrush").ToBinding();
                card[!Border.BackgroundProperty] = card.GetResourceObservable("CardBgBrush").ToBinding();
            }
        }
    }

    private static (Border Card, Border CheckBadge) MakeThemePreviewCard(ThemeDescriptor desc, bool compact, Action onClick)
    {
        IBrush bgBrush;
        if (!string.IsNullOrWhiteSpace(desc.PreviewBgEndHex))
        {
            bgBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse(desc.PreviewBgHex), 0),
                    new GradientStop(Color.Parse(desc.PreviewBgEndHex), 1)
                }
            };
        }
        else
        {
            bgBrush = new SolidColorBrush(Color.Parse(desc.PreviewBgHex));
        }

        var miniCard = new Border
        {
            Width = compact ? 52 : 68,
            Height = compact ? 22 : 28,
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.Parse(desc.PreviewSurfaceHex)),
            BorderBrush = new SolidColorBrush(desc.IsDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, 6),
            Child = new Border
            {
                Width = compact ? 18 : 24,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.Parse(desc.PreviewAccentHex)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            }
        };

        var checkIcon = AppIcons.Create(AppIconKey.Check, 11, Brushes.White, 2.4);
        var checkBadge = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 6, 6, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            IsVisible = false,
            Child = checkIcon
        };
        checkBadge[!Border.BackgroundProperty] = checkBadge.GetResourceObservable("AccentBrush").ToBinding();

        var swatch = new Border
        {
            Height = compact ? 42 : 52,
            CornerRadius = new CornerRadius(6),
            Background = bgBrush,
            BorderBrush = new SolidColorBrush(desc.IsDark ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(48, 15, 23, 42)),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = new Grid { Children = { miniCard, checkBadge } }
        };

        var content = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                swatch,
                new TextBlock
                {
                    Text = desc.DisplayName,
                    FontSize = compact ? 12 : 12.5,
                    FontWeight = FontWeight.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            }
        };
        if (!compact)
        {
            content.Children.Add(new TextBlock
            {
                Text = desc.Subtitle,
                FontSize = 11,
                Classes = { "muted" },
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var card = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(compact ? 7 : 9),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = content
        };
        ToolTip.SetTip(card, $"{desc.DisplayName} — {desc.Subtitle}");
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                onClick();
        };
        return (card, checkBadge);
    }

    // ─── Section 1: General & Appearance ───

    private Control BuildGeneralSection()
    {
        var themePicker = BuildThemePicker(
            (AppTheme)ThemeManager.NormalizeThemeIndex(_settings.ThemeIndex),
            theme =>
            {
                if (_syncing) return;
                _settings.ThemeIndex = (int)theme;
                ThemeManager.ApplyTheme(theme);
                PersistAndNotifySettings();
            },
            out _themeCards,
            compact: false);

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
                new Border
                {
                    Classes = { "card" },
                    Padding = new Thickness(16),
                    Child = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            UiHelpers.SectionTitle("Uygulama Teması"),
                            new TextBlock
                            {
                                Text = "2 Aydınlık, 2 Gece ve 5 Dokulu Gradient tema arasından seçin. Değişiklik anında uygulanır.",
                                Classes = { "muted" },
                                TextWrapping = TextWrapping.Wrap
                            },
                            themePicker
                        }
                    }
                },
                new Border
                {
                    Classes = { "card" },
                    Padding = new Thickness(16),
                    Child = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            UiHelpers.SectionTitle("Başlangıç ve Görünüm"),
                            UiHelpers.MakeLabeled("Açılış Sayfası:", _startupCombo),
                            _chkShowRecentHome
                        }
                    }
                },
                new Border
                {
                    Classes = { "card" },
                    Padding = new Thickness(16),
                    Child = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            UiHelpers.SectionTitle("Pencere, Sistem Tepsisi ve Güvenlik"),
                            _chkRememberBounds,
                            _chkMinimizeTray,
                            _chkAutostartGeneral,
                            new Separator { Margin = new Thickness(0, 2) },
                            UiHelpers.MakeLabeled("Otomatik Çökme Kurtarma Aralığı (Tasarımlar):", _autoSaveCombo),
                            _chkConfirmClose
                        }
                    }
                }
            }
        };
    }

    // ─── Section 2: Modules ───

    private Control BuildModulesSection()
    {
        var presetRow = UiHelpers.MakeWrapRow(6, 4,
            UiHelpers.MakeButton("Tümünü Aç (11)", "primary compact", () => ApplyModulePreset("All")),
            UiHelpers.MakeButton("Okul İdaresi", "compact", () => ApplyModulePreset("Admin")),
            UiHelpers.MakeButton("Konferans & Tören", "compact", () => ApplyModulePreset("Auditorium")),
            UiHelpers.MakeButton("Hafif Paket", "compact", () => ApplyModulePreset("Essential")),
            UiHelpers.MakeIconButton(AppIconKey.Wizard, "Kurulum Sihirbazı", "compact", () => RerunSetupWizardRequested?.Invoke(), null, 13),
            _moduleCountLabel);

        var modStack = new StackPanel { Spacing = 10 };
        foreach (var groupKey in new[] { "Auditorium", "Admin" })
        {
            var groupTitle = groupKey == "Auditorium"
                ? "Konferans Salonu ve Medya"
                : "Okul Yönetimi ve Planlama";
            modStack.Children.Add(new TextBlock
            {
                Text = groupTitle,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Classes = { "muted" },
                Margin = new Thickness(2, 4, 0, 0)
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
                    RefreshStartupCombo(persistFallback: true);
                    UpdateModuleCountLabel();
                    PersistAndNotifySettings();
                };
                _moduleChecks[mod.Id] = chk;

                var accent = ThemeManager.GetAdaptiveModuleColor(mod.ColorHex);
                var iconTile = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromArgb(ThemeManager.IsCurrentThemeDark ? (byte)42 : (byte)28, accent.R, accent.G, accent.B)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = AppIcons.Create(AppIcons.ForModule(mod.Id), 16, new SolidColorBrush(accent))
                };

                var inner = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
                Grid.SetColumn(chk, 0);
                Grid.SetColumn(iconTile, 1);
                iconTile.Margin = new Thickness(6, 0, 10, 0);
                var txt = new StackPanel
                {
                    Spacing = 2,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = mod.Title, FontWeight = FontWeight.SemiBold, FontSize = 12.5 },
                        new TextBlock { Text = mod.ShortDescription, Classes = { "muted" }, FontSize = 11, TextWrapping = TextWrapping.Wrap }
                    }
                };
                Grid.SetColumn(txt, 2);
                inner.Children.Add(chk);
                inner.Children.Add(iconTile);
                inner.Children.Add(txt);

                int r = i / 2;
                int c = i % 2;
                var card = new Border
                {
                    Classes = { "cardInteractive" },
                    Margin = new Thickness(c == 0 ? 0 : 4, r == 0 ? 0 : 4, c == 1 ? 0 : 4, 0),
                    Padding = new Thickness(12, 10),
                    Child = inner
                };
                card.PointerPressed += (_, e) =>
                {
                    if (!UiHelpers.IsInsideVisual<CheckBox>(e.Source, card) && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                        chk.IsChecked = !(chk.IsChecked == true);
                };

                Grid.SetRow(card, r);
                Grid.SetColumn(card, c);
                grid.Children.Add(card);
            }
            modStack.Children.Add(grid);
        }

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                new Border
                {
                    Classes = { "card" },
                    Padding = new Thickness(16),
                    Child = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            UiHelpers.SectionTitle("Aktif Modüller"),
                            new TextBlock
                            {
                                Text = "Kullanmadığınız modülleri gizleyerek Ana Menü ve sekme listesini sadeleştirebilirsiniz. Açık sekmeler etkilenmez.",
                                Classes = { "muted" },
                                TextWrapping = TextWrapping.Wrap
                            },
                            presetRow
                        }
                    }
                },
                modStack
            }
        };
    }

    // ─── Section 3: School Profile & Logo ───

    private void WireProfileDirtyHandlers()
    {
        foreach (var tb in new[]
                 {
                     _schoolName, _province, _district, _institutionHeader,
                     _principalName, _principalTitle, _vicePrincipalName,
                     _academicYear, _phone, _email, _address, _website, _motto
                 })
        {
            tb.TextChanged += (_, _) =>
            {
                if (!_syncing) SetProfileDirty(true);
            };
        }
    }

    private void SetProfileDirty(bool dirty)
    {
        _profileDirty = dirty;
        if (dirty)
        {
            _profileSaveStatus.Text = "Kaydedilmemiş değişiklikler var";
            _profileSaveStatus[!TextBlock.ForegroundProperty] = _profileSaveStatus.GetResourceObservable("WarningBrush").ToBinding();
        }
        else if (string.IsNullOrEmpty(_profileSaveStatus.Text) || _profileSaveStatus.Text.StartsWith("Kaydedilmemiş", StringComparison.Ordinal))
        {
            _profileSaveStatus.Text = string.Empty;
        }
    }

    private Control BuildSchoolProfileSection()
    {
        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(UiHelpers.CreateResponsiveBar(
            UiHelpers.SectionTitle("Kurum ve Yönetim Bilgileri"),
            UiHelpers.MakeWrapRow(8, 0,
                _profileSaveStatus,
                UiHelpers.MakeIconButton(AppIconKey.Save, "Profili Kaydet", "primary", SaveProfile, null, 14))));
        form.Children.Add(UiHelpers.MakeLabeled("Okul / Kurum Adı", _schoolName));

        var locRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var pBox = UiHelpers.MakeLabeled("İl", _province);
        var dBox = UiHelpers.MakeLabeled("İlçe", _district);
        Grid.SetColumn(pBox, 0); Grid.SetColumn(dBox, 2);
        locRow.Children.Add(pBox); locRow.Children.Add(dBox);
        form.Children.Add(locRow);

        form.Children.Add(UiHelpers.MakeLabeled("Resmi Yazışma Başlığı (Dilekçe & Resmi Çıktılar)", _institutionHeader));

        var adminRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        var a1 = UiHelpers.MakeLabeled("Okul Müdürü", _principalName);
        var a2 = UiHelpers.MakeLabeled("Unvan", _principalTitle);
        var a3 = UiHelpers.MakeLabeled("Müdür Yardımcısı", _vicePrincipalName);
        Grid.SetColumn(a1, 0); Grid.SetColumn(a2, 2); Grid.SetColumn(a3, 4);
        adminRow.Children.AddRange(new Control[] { a1, a2, a3 });
        form.Children.Add(adminRow);

        var contactRow1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        var c1 = UiHelpers.MakeLabeled("Eğitim-Öğretim Yılı", _academicYear);
        var c2 = UiHelpers.MakeLabeled("Telefon", _phone);
        var c3 = UiHelpers.MakeLabeled("E-Posta", _email);
        Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 2); Grid.SetColumn(c3, 4);
        contactRow1.Children.AddRange(new Control[] { c1, c2, c3 });
        form.Children.Add(contactRow1);

        var contactRow2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
        var w1 = UiHelpers.MakeLabeled("Web Sitesi", _website);
        var w2 = UiHelpers.MakeLabeled("Adres", _address);
        Grid.SetColumn(w1, 0); Grid.SetColumn(w2, 2);
        contactRow2.Children.Add(w1); contactRow2.Children.Add(w2);
        form.Children.Add(contactRow2);

        form.Children.Add(UiHelpers.MakeLabeled("Tören / Karşılama Sloganı", _motto));

        var logoBox = new Border
        {
            Width = 124,
            Height = 124,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = new Grid { Children = { _logoEmptyLabel, _logoPreview } }
        };
        logoBox[!Border.BackgroundProperty] = logoBox.GetResourceObservable("SurfaceAltBrush").ToBinding();
        logoBox[!Border.BorderBrushProperty] = logoBox.GetResourceObservable("CardBorderBrush").ToBinding();

        var logoCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = UiHelpers.CreateResponsiveBar(
                new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        UiHelpers.SectionTitle("Okul Logosu / Amblemi"),
                        new TextBlock
                        {
                            Text = "Logo otomatik 512px PNG formatına optimize edilir ve Ana Menü, resmi çıktılar ile tören bekleme ekranında kullanılır.",
                            Classes = { "muted" },
                            TextWrapping = TextWrapping.Wrap
                        },
                        UiHelpers.MakeWrapRow(8, 4,
                            UiHelpers.MakeIconButton(AppIconKey.Image, "Logo Seç...", "primary", () => _ = PickLogoAsync(), null, 14),
                            UiHelpers.MakeIconButton(AppIconKey.Trash, "Kaldır", "ghost", RemoveLogo, null, 14))
                    }
                },
                logoBox)
        };

        return new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 8, 8),
            Children =
            {
                new Border { Classes = { "card" }, Padding = new Thickness(16), Child = form },
                logoCard
            }
        };
    }

    // ─── Section 4: Storage, Backup & Diagnostics Tools ───

    private Control BuildStorageToolsSection()
    {
        var exportCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    UiHelpers.SectionTitle("Varsayılan Dışa Aktarma Klasörü"),
                    _exportDirText,
                    UiHelpers.MakeWrapRow(8, 4,
                        UiHelpers.MakeIconButton(AppIconKey.FolderOpen, "Klasör Seç...", "primary", () => _ = PickExportDirectoryAsync(), null, 14),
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
            }
        };

        _modeBadge.Child = _modeBadgeText;
        var portableBackupCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    UiHelpers.SectionTitle("Taşınabilir Mod ve Yedekleme"),
                    _modeBadge,
                    _dataDirText,
                    UiHelpers.MakeWrapRow(8, 4,
                        _btnEnablePortable,
                        UiHelpers.MakeButton("Veri Klasörünü Aç", null, () => OpenFolder(AppStoragePaths.GetDataDirectory()))),
                    new Separator { Margin = new Thickness(0, 2) },
                    UiHelpers.MakeWrapRow(8, 4,
                        UiHelpers.MakeIconButton(AppIconKey.Export, "Ayarları Yedekle (.zip)", "primary", () => _ = ExportBackupAsync(), null, 14),
                        UiHelpers.MakeIconButton(AppIconKey.Upload, "Yedekten Geri Yükle (.zip)", null, () => _ = ImportBackupAsync(), null, 14))
                }
            }
        };

        var toolsCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    UiHelpers.SectionTitle("Medya ve Video Motoru"),
                    _toolsStatusText,
                    UiHelpers.MakeWrapRow(8, 4,
                        UiHelpers.MakeIconButton(AppIconKey.Refresh, "Durumu Yenile", null, RefreshMediaToolsStatus, null, 14),
                        UiHelpers.MakeIconButton(AppIconKey.Download, "yt-dlp & JS Kur/Güncelle", "primary", () => _toolInstaller.InstallOrUpdateYtDlpAndDeno(), null, 14),
                        UiHelpers.MakeButton("FFmpeg Kur", null, () => _toolInstaller.InstallFfmpeg()),
                        UiHelpers.MakeButton("Araçlar Klasörü", null, () => OpenFolder(MediaDownloadEngine.ToolsDirectory())))
                }
            }
        };

        var maintenanceCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    UiHelpers.SectionTitle("Tanılama ve Bakım"),
                    new TextBlock
                    {
                        Text = "Hata kayıtlarını inceleyebilir, eski kurtarma dosyalarını temizleyebilir veya uygulama ayarlarını sıfırlayabilirsiniz.",
                        Classes = { "muted" },
                        TextWrapping = TextWrapping.Wrap
                    },
                    UiHelpers.MakeWrapRow(8, 4,
                        UiHelpers.MakeIconButton(AppIconKey.FileText, "Hata Kaydını Görüntüle", null, () => _ = ViewCrashLogAsync(), "crash.log dosyasını incele", 14),
                        UiHelpers.MakeButton("Hata Kaydını Temizle", null, ClearCrashLog),
                        UiHelpers.MakeButton("Kurtarma Önbelleğini Temizle", null, () => _ = ClearAutosaveCacheAsync()),
                        UiHelpers.MakeIconButton(AppIconKey.Warning, "Ayarları Sıfırla", "danger", () => _ = ResetAllSettingsAsync(), null, 14))
                }
            }
        };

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
        _updateNotesText.Text = "GitHub'daki yeni sürümleri denetlemek için 'Güncellemeleri Denetle' butonuna tıklayın.";

        var actionRow = UiHelpers.MakeWrapRow(8, 4,
            _btnCheckUpdates,
            _btnApplyUpdate,
            UiHelpers.MakeIconButton(AppIconKey.ExternalLink, "GitHub Sürümleri", null, () => UiHelpers.OpenUrl(_latestCheck?.HtmlUrl ?? AppUpdateService.ReleasesPageUrl), null, 14));

        var updateCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    UiHelpers.SectionTitle("Güncelleme Yöneticisi"),
                    _updateSummaryText,
                    _updateAssetInfoText,
                    _chkUpdatesOnStartup,
                    actionRow,
                    _updateProgressBar,
                    _updateProgressLabel
                }
            }
        };

        var notesCard = new Border
        {
            Classes = { "card" },
            Padding = new Thickness(16),
            Child = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    UiHelpers.SectionTitle("Sürüm Notları ve Hakkında"),
                    new ScrollViewer { MaxHeight = 220, Content = _updateNotesText },
                    new Separator { Margin = new Thickness(0, 4) },
                    new TextBlock
                    {
                        Text = $"Okul Stüdyo v{AppUpdateService.CurrentVersion} (.NET 8 • Avalonia UI 11 • SkiaSharp • PdfPig)  •  Açık kaynaklı okul tören ve yönetim stüdyosu.",
                        Classes = { "muted" },
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            }
        };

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
            _updateSummaryText.Text = res.ErrorMessage;
            _updateSummaryText[!TextBlock.ForegroundProperty] = _updateSummaryText.GetResourceObservable("WarningBrush").ToBinding();
            _btnApplyUpdate.IsVisible = false;
            return;
        }

        if (!res.HasUpdate)
        {
            _updateSummaryText.Text = $"Güncelsiniz — En son sürüm (v{res.CurrentVersion}) kullanılıyor.";
            _updateSummaryText[!TextBlock.ForegroundProperty] = _updateSummaryText.GetResourceObservable("SuccessBrush").ToBinding();
            _updateAssetInfoText.Text = $"Kurulum türü: {AppUpdateService.GetInstallModeDisplayName(res.InstallMode)}";
            _updateNotesText.Text = string.IsNullOrWhiteSpace(res.ReleaseNotes) ? "Ek sürüm notu girilmemiş." : res.ReleaseNotes;
            _btnApplyUpdate.IsVisible = false;
            return;
        }

        _updateSummaryText.Text = $"Yeni sürüm mevcut: v{res.LatestVersion} (sizdeki: v{res.CurrentVersion})";
        _updateSummaryText[!TextBlock.ForegroundProperty] = _updateSummaryText.GetResourceObservable("AccentTextBrush").ToBinding();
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

            _btnApplyUpdate.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    AppIcons.Create(AppIconKey.Download, 14),
                    new TextBlock
                    {
                        Text = res.InstallMode == UpdateInstallMode.LinuxSystemDeb
                            ? ".deb Paketini İndir"
                            : "İndir, Güncelle ve Yeniden Başlat",
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };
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
                    $"Okul Stüdyo v{staged.Version} kurulumu hazırlandı.\nOkul ayarlarınız, verileriniz ve indirilen araçlar (tools/libvlc) korunacaktır.\n\nUygulama kapatılıp güncellenerek yeniden başlatılsın mı?",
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
        RefreshStartupCombo(persistFallback: true);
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

    private void RefreshStartupCombo(bool persistFallback = false)
    {
        _startupCombo.Items.Clear();
        _startupCombo.Items.Add(new ComboBoxItem { Content = "Ana Menü", Tag = "Home" });
        int selIdx = 0;
        int idx = 1;
        bool matched = string.Equals(_settings.StartupPage, "Home", StringComparison.OrdinalIgnoreCase);

        foreach (var mod in AppModuleCatalog.All)
        {
            if (!AppModuleCatalog.IsEnabled(_settings, mod.Id)) continue;
            _startupCombo.Items.Add(new ComboBoxItem { Content = mod.Title, Tag = mod.Key });
            if (string.Equals(mod.Key, _settings.StartupPage, StringComparison.OrdinalIgnoreCase))
            {
                selIdx = idx;
                matched = true;
            }
            idx++;
        }

        if (!matched && persistFallback)
        {
            _settings.StartupPage = "Home";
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
        var vlcStatus = LibVlcHost.IsAvailable ? "Hazır" : $"Kurulu değil ({LibVlcHost.UnavailableReason})";

        _toolsStatusText.Text =
            $"• yt-dlp: {(string.IsNullOrEmpty(yt) ? "Kurulu değil" : "Hazır (" + Path.GetFileName(yt) + ")")}\n" +
            $"• FFmpeg: {(string.IsNullOrEmpty(ff) ? "Kurulu değil" : "Hazır")}\n" +
            $"• JS Motoru (Deno/Node): {(string.IsNullOrEmpty(js) ? "Kurulu değil" : $"Hazır ({jsName})")}\n" +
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
        _modeBadge[!Border.BackgroundProperty] = _modeBadge.GetResourceObservable(portable ? "SuccessSoftBrush" : "AccentSoftBrush").ToBinding();
        _modeBadgeText[!TextBlock.ForegroundProperty] = _modeBadgeText.GetResourceObservable(portable ? "SuccessBrush" : "AccentTextBrush").ToBinding();
        _dataDirText.Text = "Veri Dizini: " + AppStoragePaths.GetDataDirectory();
        _btnEnablePortable.IsEnabled = !portable;
    }

    private async Task PickLogoAsync()
    {
        var path = await UiHelpers.PickOpenFileAsync(this, "Okul Logosu Seç",
            ("Görsel Dosyaları", UiHelpers.ImagePatterns));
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
            SKBitmap? resized = null;
            try
            {
                if (src.Width > maxSide || src.Height > maxSide)
                {
                    double scale = Math.Min((double)maxSide / src.Width, (double)maxSide / src.Height);
                    int nw = Math.Max(1, (int)Math.Round(src.Width * scale));
                    int nh = Math.Max(1, (int)Math.Round(src.Height * scale));
                    resized = new SKBitmap(nw, nh, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                    using var canvas = new SKCanvas(resized);
                    using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                    canvas.Clear(SKColors.Transparent);
                    canvas.DrawBitmap(src, new SKRect(0, 0, nw, nh), paint);
                    target = resized;
                }

                var png = ImageProcessor.EncodePng(target);
                _logoBase64 = Convert.ToBase64String(png);
                RefreshLogoPreview();
                SetProfileDirty(true);
            }
            finally
            {
                resized?.Dispose();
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
        SetProfileDirty(true);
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
        _profileDirty = false;
        _profileSaveStatus.Text = $"Kaydedildi ({DateTime.Now:HH:mm:ss})";
        _profileSaveStatus[!TextBlock.ForegroundProperty] = _profileSaveStatus.GetResourceObservable("SuccessBrush").ToBinding();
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
        var suggested = $"OkulStudyo_Yedek_{DateTime.Now:yyyyMMdd}.zip";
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

        var path = await UiHelpers.PickOpenFileAsync(this, "Yedek Paketi Seç (.zip)", ("ZIP Yedek", UiHelpers.ZipOnlyPatterns));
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
            await UiHelpers.ShowInfoAsync(owner, "Hata Kaydı Yok", "Şu ana kadar kaydedilmiş herhangi bir kritik hata (crash.log) bulunmuyor.");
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
        ThemeManager.ApplyTheme((AppTheme)ThemeManager.NormalizeThemeIndex(reset.ThemeIndex));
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

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Directory.CreateDirectory(path);
            UiHelpers.OpenInShell(path);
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
        GC.SuppressFinalize(this);
    }
}
