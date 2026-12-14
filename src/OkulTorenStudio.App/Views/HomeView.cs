using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using OkulTorenStudio.App.Controls;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.App.Views;

public class HomeView : UserControl
{
    public event Action? OpenExternalFileRequested;
    public event Action? OpenProjectRequested;
    public event Action<string>? OpenRecentFileRequested;
    public event Action? ClearRecentFilesRequested;
    public event Action? OpenSchoolProfileRequested;
    public event Action<string>? RoleFilterChanged;
    public event Action<AppTheme>? ThemeSelectedRequested;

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

    private readonly ListBox _recentList;
    private readonly TextBlock _recentEmpty;

    private readonly TextBlock _schoolTitleLbl = new() { FontWeight = FontWeight.Bold, FontSize = 13 };
    private readonly TextBlock _bellStatusLbl = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Border _modePill;
    private readonly TextBlock _modePillText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11 };

    private readonly Button _btnRoleAll;
    private readonly Button _btnRoleAuditorium;
    private readonly Button _btnRoleAdmin;

    private readonly List<(AppTheme Theme, Border CardBorder)> _themeSwatches = new();
    private readonly HarmonicDotLoader _previewLoader = new()
    {
        Width = 68,
        Height = 68,
        DotCount = 20,
        CycleDurationSeconds = 1.65,
        PaletteMode = LoaderPaletteMode.WarmEmber,
        ShowDarkBackdrop = true,
        BackdropCornerRadius = 14
    };
    private readonly TextBlock _loaderModeLabel = new() { FontSize = 11, Classes = { "muted" }, Text = "Orijinal Sıcak Palet (#0A0A0A)" };
    private bool _loaderFollowsTheme;
    private Action<AppTheme>? _themeSyncHandler;

    private readonly StackPanel _designSection;
    private readonly StackPanel _schoolSection;
    private string _roleFilter = "All";

    public HomeView()
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        var rootCol = new StackPanel
        {
            MaxWidth = 1140,
            MinWidth = 820,
            Margin = new Thickness(28, 18, 28, 28),
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        // 1. Hero Card
        var heroGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto")
        };

        var logo = new Image { Width = 58, Height = 58, Margin = new Thickness(0, 0, 14, 0) };
        try
        {
            using var s = AssetLoader.Open(new Uri("avares://OkulTorenStudio/Assets/app_icon.png"));
            logo.Source = new Bitmap(s);
        }
        catch { }

        var heroText = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Children =
            {
                new TextBlock { Text = "OkulTorenStudio", FontSize = 22, FontWeight = FontWeight.ExtraBold },
                new TextBlock
                {
                    Text = "Konferans salonu sunum/medya masası ve okul idaresi zil, program, kelebek sınav, nöbet ve dilekçe stüdyosu",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };

        var btnOpen = UiHelpers.MakeButton("Dosya Aç...", "primary", () => OpenExternalFileRequested?.Invoke());
        btnOpen.MinWidth = 128;
        btnOpen.Height = 38;
        btnOpen.Margin = new Thickness(8, 0, 6, 0);

        var btnProj = UiHelpers.MakeButton("Proje Aç (.toren)", null, () => OpenProjectRequested?.Invoke());
        btnProj.MinWidth = 140;
        btnProj.Height = 38;

        Grid.SetColumn(logo, 0);
        Grid.SetColumn(heroText, 1);
        Grid.SetColumn(btnOpen, 2);
        Grid.SetColumn(btnProj, 3);
        heroGrid.Children.AddRange(new Control[] { logo, heroText, btnOpen, btnProj });
        rootCol.Children.Add(UiHelpers.CreateCard(heroGrid, 18));

        // 2. Live Status Strip (School Profile + Bell Countdown + Portable Mode + Role Filter)
        _modePillText.Text = "Standart Mod";
        _modePill = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#2563EB")),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _modePillText
        };

        var statusLeft = new StackPanel
        {
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { _schoolTitleLbl, _modePill }
                },
                _bellStatusLbl
            }
        };

        _btnRoleAll = UiHelpers.MakeButton("Tümü", "primary", () => SetRoleFilter("All", raiseEvent: true));
        _btnRoleAuditorium = UiHelpers.MakeButton("Konferans Salonu", null, () => SetRoleFilter("Auditorium", raiseEvent: true));
        _btnRoleAdmin = UiHelpers.MakeButton("Okul İdaresi", null, () => SetRoleFilter("Admin", raiseEvent: true));
        var btnProfileShortcut = UiHelpers.MakeButton("Okul Profili & Yedek", null, () => OpenSchoolProfileRequested?.Invoke());

        var statusRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _btnRoleAll, _btnRoleAuditorium, _btnRoleAdmin, btnProfileShortcut }
        };

        var statusDock = new DockPanel();
        DockPanel.SetDock(statusRight, Dock.Right);
        statusDock.Children.Add(statusRight);
        statusDock.Children.Add(statusLeft);
        rootCol.Children.Add(UiHelpers.CreateCard(statusDock, 14));

        // 2b. Textured Gradient Themes & Harmonic Loader Showcase
        rootCol.Children.Add(BuildTexturedThemeAndLoaderCard());

        // 3. TASARIM VE MEDYA (KONFERANS SALONU)
        var ceremonyHeroCard = MakeActionCard("SAHNE", "#0F766E", "Tören ve Sahne Masası (Çift Ekran Operatör Konsolu)",
            "Projeksiyon + operatör ekranı, sıralı tören akışı (slayt, gömülü video, Saygı Duruşu & İstiklal Marşı), alt yazı (KJ), prompter ve çift kanallı ses mikseri.",
            "Masayı Aç", () => NewCeremonyConsoleRequested?.Invoke());

        var designGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto")
        };
        AddCard(designGrid, 0, 0, MakeActionCard("16:9", "#2563EB", "Yeni Sunum / Tasarım",
            "PowerPoint (PPTX), görsel ve şekil destekli slaytlar oluşturun ve tam ekranda sunun.",
            "Oluştur", () => NewPresentationRequested?.Invoke()));
        AddCard(designGrid, 0, 1, MakeActionCard("A4", "#7C3AED", "A4 Afiş / Belge",
            "Duyuru, pano ve baskıya hazır yüksek çözünürlüklü A4 afişler tasarlayın.",
            "Oluştur", () => NewPosterA4Requested?.Invoke()));
        AddCard(designGrid, 1, 0, MakeActionCard("FOTO", "#0284C7", "Fotoğraf Editörü",
            "Işık, kontrast, filtre ayarı, döndürme ve tek tıkla şeffaf arka plan silme.",
            "Aç", () => NewPhotoEditorRequested?.Invoke()));
        AddCard(designGrid, 1, 1, MakeActionCard("MP4", "#E11D48", "Video / Ses İndirici",
            "Video bağlantısını yapıştırın; 1080p'ye kadar MP4 veya MP3/M4A/WAV indirin.",
            "İndir", () => NewMediaDownloaderRequested?.Invoke()));

        _designSection = new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("TASARIM VE MEDYA (KONFERANS SALONU)"), ceremonyHeroCard, designGrid }
        };
        rootCol.Children.Add(_designSection);

        // 4. OKUL YÖNETİMİ VE PLANLAMA (OKUL İDARESİ)
        var schoolGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto")
        };
        AddCard(schoolGrid, 0, 0, MakeActionCard("ZİL", "#D97706", "Ders ve Zil Planı",
            "Çoklu profil, öğretmen zili, özel marş saatleri ve sistem tepsisi desteği.",
            "Planla", () => NewBellScheduleRequested?.Invoke()));
        AddCard(schoolGrid, 0, 1, MakeActionCard("PROG", "#059669", "Sınıf Ders Programı",
            "Öğretmen kısıtları ve blok derslerle çakışmasız otomatik ders dağıtım algoritması.",
            "Hazırla", () => NewTimetableRequested?.Invoke()));
        AddCard(schoolGrid, 0, 2, MakeActionCard("DİL", "#DC2626", "Dilekçe Taslağı",
            "Kurum bilgileriyle otomatik dolan dilekçe taslakları ve resmi A4 PDF.",
            "Hazırla", () => NewPetitionRequested?.Invoke()));
        AddCard(schoolGrid, 1, 0, MakeActionCard("SNV", "#0284C7", "Kelebek Sınav Planı",
            "Ortak sınavlarda aynı sınıfları yan yana getirmeden salon oturma planı ve PDF.",
            "Dağıt", () => NewExamSeatingRequested?.Invoke()));
        AddCard(schoolGrid, 1, 1, MakeActionCard("NBT", "#4F46E5", "Nöbet Çizelgesi",
            "Kat/bahçe nöbet yerleri ve kapalı gün kısıtlarıyla adaletli haftalık nöbet dağıtımı.",
            "Dağıt", () => NewDutyRosterRequested?.Invoke()));
        AddCard(schoolGrid, 1, 2, MakeActionCard("QR", "#0D9488", "QR Kod Oluşturucu",
            "Web bağlantısı, okul Wi-Fi veya duyurular için çevrimdışı PNG/SVG QR kod üretin.",
            "Oluştur", () => NewQrCodeRequested?.Invoke()));
        AddCard(schoolGrid, 2, 0, MakeActionCard("OKL", "#334155", "Okul Profili & USB Yedek",
            "Okul adı, logo, müdür bilgileri, taşınabilir USB modu, ZIP yedek ve otomatik başlatma.",
            "Ayarla", () => OpenSchoolProfileRequested?.Invoke()));

        _schoolSection = new StackPanel
        {
            Spacing = 6,
            Children = { UiHelpers.SectionTitle("OKUL YÖNETİMİ VE PLANLAMA (OKUL İDARESİ)"), schoolGrid }
        };
        rootCol.Children.Add(_schoolSection);

        // 5. SON AÇILAN DOSYALAR
        var recentHeader = new DockPanel();
        var btnClear = UiHelpers.MakeButton("Listeyi Temizle", null, () => ClearRecentFilesRequested?.Invoke());
        DockPanel.SetDock(btnClear, Dock.Right);
        recentHeader.Children.Add(btnClear);
        recentHeader.Children.Add(UiHelpers.SectionTitle("SON AÇILAN DOSYALAR"));

        _recentEmpty = new TextBlock
        {
            Text = "Henüz açılmış dosya yok. Yukarıdaki 'Dosya Aç...' butonundan PPTX, görsel veya .toren projesi açabilirsiniz.",
            Classes = { "muted" }
        };
        _recentList = new ListBox { MaxHeight = 140, IsVisible = false };
        _recentList.DoubleTapped += (_, _) =>
        {
            if (_recentList.SelectedItem is string path) OpenRecentFileRequested?.Invoke(path);
        };

        var recentStack = new StackPanel
        {
            Spacing = 8,
            Children = { recentHeader, _recentEmpty, _recentList }
        };
        rootCol.Children.Add(UiHelpers.CreateCard(recentStack, 16));

        scroll.Content = rootCol;
        Content = scroll;

        _schoolTitleLbl.Text = "Okul Profili Ayarlanmadı";
        _bellStatusLbl.Text = "Zil Takibi: Hazırlanıyor...";
    }

    public void SetRoleFilter(string roleFilter, bool raiseEvent = false)
    {
        _roleFilter = roleFilter switch
        {
            "Auditorium" => "Auditorium",
            "Admin" => "Admin",
            _ => "All"
        };

        _designSection.IsVisible = _roleFilter is "All" or "Auditorium";
        _schoolSection.IsVisible = _roleFilter is "All" or "Admin";

        void Mark(Button btn, bool active)
        {
            btn.Classes.Clear();
            if (active) btn.Classes.Add("primary");
        }
        Mark(_btnRoleAll, _roleFilter == "All");
        Mark(_btnRoleAuditorium, _roleFilter == "Auditorium");
        Mark(_btnRoleAdmin, _roleFilter == "Admin");

        if (raiseEvent) RoleFilterChanged?.Invoke(_roleFilter);
    }

    public void UpdateStatusStrip(SchoolProfile profile, bool isPortable, bool bellActive, NextBellInfo? nextBell)
    {
        if (profile.IsConfigured)
        {
            var meta = string.IsNullOrWhiteSpace(profile.District) && string.IsNullOrWhiteSpace(profile.Province)
                ? string.Empty
                : $" — {profile.District}/{profile.Province}".Trim('/');
            _schoolTitleLbl.Text = $"{profile.SchoolName}{meta}";
        }
        else
        {
            _schoolTitleLbl.Text = "Okul Profili Henüz Ayarlanmadı";
        }

        _modePillText.Text = isPortable ? "USB Taşınabilir Mod" : "Standart Mod";
        _modePill.Background = new SolidColorBrush(Color.Parse(isPortable ? "#059669" : "#2563EB"));

        if (!bellActive)
        {
            _bellStatusLbl.Text = "Zil Sistemi: Devre Dışı  •  Otomatik zil çalması için 'Ders ve Zil Planı'ndan etkinleştirin.";
        }
        else if (nextBell is null)
        {
            _bellStatusLbl.Text = "Zil Sistemi: Etkin  •  Önümüzdeki 7 gün için planlı zil bulunamadı.";
        }
        else
        {
            int hours = (int)Math.Floor(nextBell.Remaining.TotalHours);
            _bellStatusLbl.Text =
                $"Zil Sistemi: Etkin  •  Sıradaki: {nextBell.Title} ({nextBell.KindLabel}, {nextBell.TriggerAt:HH:mm}) — Kalan: {hours:D2}:{nextBell.Remaining.Minutes:D2}:{nextBell.Remaining.Seconds:D2}";
        }
    }

    public void SetRecentFiles(IReadOnlyList<string> paths)
    {
        _recentList.ItemsSource = paths.ToList();
        bool has = paths.Count > 0;
        _recentList.IsVisible = has;
        _recentEmpty.IsVisible = !has;
    }

    private static void AddCard(Grid grid, int row, int col, Control card)
    {
        Grid.SetRow(card, row);
        Grid.SetColumn(card, col);
        grid.Children.Add(card);
    }

    private static Border MakeActionCard(string badge, string badgeHex, string title, string desc, string btnText, Action onClick)
    {
        var pill = new Border
        {
            Background = new SolidColorBrush(Color.Parse(badgeHex)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3),
            Child = new TextBlock { Text = badge, Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11 }
        };

        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                pill,
                new TextBlock { Text = title, FontWeight = FontWeight.Bold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center }
            }
        };

        var descTxt = new TextBlock
        {
            Text = desc,
            Classes = { "muted" },
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 34
        };

        var btn = UiHelpers.MakeButton(btnText, "primary", onClick);
        btn.HorizontalAlignment = HorizontalAlignment.Right;
        btn.MinWidth = 78;

        var card = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children = { header, descTxt, btn }
        }, 14);
        card.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        card.PointerPressed += (_, e) =>
        {
            if (!e.Handled && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                onClick();
            }
        };
        return card;
    }

    private Control BuildTexturedThemeAndLoaderCard()
    {
        var swatchGrid = new Avalonia.Controls.Primitives.UniformGrid { Columns = 5 };
        _themeSwatches.Clear();

        foreach (var def in GradientThemePalettes.All)
        {
            var appTheme = def.Preset switch
            {
                TexturedGradientPreset.IndigoHour => AppTheme.IndigoHour,
                TexturedGradientPreset.KyotoDusk => AppTheme.KyotoDusk,
                TexturedGradientPreset.AuroraField => AppTheme.AuroraField,
                TexturedGradientPreset.FujiMorning => AppTheme.FujiMorning,
                TexturedGradientPreset.ShrineGate => AppTheme.ShrineGate,
                _ => AppTheme.IndigoHour
            };

            var backdrop = new TexturedGradientBackdrop
            {
                Preset = def.Preset,
                TextureOpacity = 1.0,
                CornerRadius = 9
            };

            IBrush fg = def.IsDarkTheme ? Brushes.White : new SolidColorBrush(Color.Parse("#0F172A"));
            var labelBg = def.IsDarkTheme
                ? new SolidColorBrush(Color.FromArgb(148, 10, 14, 28))
                : new SolidColorBrush(Color.FromArgb(172, 252, 248, 245));

            var infoStrip = new Border
            {
                Background = labelBg,
                CornerRadius = new CornerRadius(0, 0, 9, 9),
                Padding = new Thickness(8, 5),
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = def.DisplayName, FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = fg },
                        new TextBlock { Text = def.TextureDescription, FontSize = 9.5, Opacity = 0.88, Foreground = fg, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };

            var innerGrid = new Grid { Height = 74 };
            innerGrid.Children.Add(backdrop);
            innerGrid.Children.Add(infoStrip);

            var swatchCard = new Border
            {
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                Child = innerGrid
            };
            ToolTip.SetTip(swatchCard, $"{def.DisplayName} ({def.CssVariableName})\nDoku: {def.TextureDescription}");

            var capturedTheme = appTheme;
            swatchCard.PointerPressed += (_, e) =>
            {
                if (!e.Handled && e.GetCurrentPoint(swatchCard).Properties.IsLeftButtonPressed)
                {
                    e.Handled = true;
                    ThemeSelectedRequested?.Invoke(capturedTheme);
                }
            };

            _themeSwatches.Add((appTheme, swatchCard));
            swatchGrid.Children.Add(swatchCard);
        }

        var btnToggleLoaderPalette = UiHelpers.MakeButton("Orijinal / Aktif Tema", null, () =>
        {
            _loaderFollowsTheme = !_loaderFollowsTheme;
            _previewLoader.PaletteMode = _loaderFollowsTheme ? LoaderPaletteMode.ActiveTheme : LoaderPaletteMode.WarmEmber;
            _loaderModeLabel.Text = _loaderFollowsTheme
                ? $"Aktif Tema ({ThemeManager.GetDisplayName(ThemeManager.CurrentTheme)})"
                : "Orijinal Sıcak Palet (#0A0A0A)";
        });
        btnToggleLoaderPalette.Padding = new Thickness(9, 4);
        btnToggleLoaderPalette.FontSize = 11;

        var loaderBox = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            Children =
            {
                _previewLoader,
                new StackPanel
                {
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "Harmonic Dot Loader", FontWeight = FontWeight.Bold, FontSize = 12 },
                        _loaderModeLabel,
                        btnToggleLoaderPalette
                    }
                }
            }
        };

        var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(swatchGrid, 0);
        Grid.SetColumn(loaderBox, 1);
        rowGrid.Children.Add(swatchGrid);
        rowGrid.Children.Add(loaderBox);

        var section = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("DOKULU TEMA PALETLERİ (5-STOP) & YÜKLEME ANİMASYONU"),
                rowGrid
            }
        };

        UpdateThemeSwatchSelection(ThemeManager.CurrentTheme);
        return UiHelpers.CreateCard(section, 14);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_themeSyncHandler is null)
        {
            _themeSyncHandler = UpdateThemeSwatchSelection;
            ThemeManager.ThemeChanged += _themeSyncHandler;
        }
        UpdateThemeSwatchSelection(ThemeManager.CurrentTheme);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_themeSyncHandler is not null)
        {
            ThemeManager.ThemeChanged -= _themeSyncHandler;
            _themeSyncHandler = null;
        }
    }

    private void UpdateThemeSwatchSelection(AppTheme active)
    {
        foreach (var (theme, card) in _themeSwatches)
        {
            bool isSelected = theme == active;
            card.BorderBrush = isSelected
                ? (Application.Current?.TryFindResource("AccentBrush", out var br) == true && br is IBrush b ? b : Brushes.White)
                : new SolidColorBrush(Color.FromArgb(80, 148, 163, 184));
        }

        if (_loaderFollowsTheme)
        {
            _loaderModeLabel.Text = $"Aktif Tema ({ThemeManager.GetDisplayName(active)})";
        }
    }
}
