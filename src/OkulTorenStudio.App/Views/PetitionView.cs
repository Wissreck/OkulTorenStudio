using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using OkulTorenStudio.App.Styling;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Petition;

namespace OkulTorenStudio.App.Views;

public class PetitionView : UserControl, IDisposable
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly Dictionary<string, string> FriendlyFieldLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["OKUL_ADI"] = "Okul Adı",
        ["ILCE"] = "İlçe",
        ["IL"] = "İl",
        ["TARIH"] = "Tarih",
        ["EGITIM_YILI"] = "Eğitim-Öğretim Yılı",
        ["BRANS"] = "Branş",
        ["MAZERET_SEBEBI"] = "Mazeret Sebebi",
        ["BASLANGIC_TARIHI"] = "Başlangıç Tarihi",
        ["BITIS_TARIHI"] = "Bitiş Tarihi",
        ["GUN_SAYISI"] = "Gün Sayısı",
        ["AD_SOYAD"] = "Ad Soyad",
        ["TC_NO"] = "T.C. Kimlik No",
        ["TELEFON"] = "Telefon Numarası",
        ["ADRES"] = "Adres",
        ["WEB"] = "Web Adresi",
        ["EPOSTA"] = "E-posta Adresi",
        ["UNVAN"] = "Unvan / Görev",
        ["SINIF"] = "Sınıf / Şube",
        ["OGRENCI_NO"] = "Öğrenci No",
        ["OGRENCI_AD"] = "Öğrenci Adı Soyadı",
        ["ETKINLIK_TARIHI"] = "Etkinlik Tarihi",
        ["ETKINLIK_ADI"] = "Etkinlik Adı",
        ["VELI_AD_SOYAD"] = "Veli Adı Soyadı",
        ["VELI_TELEFON"] = "Veli Telefonu",
        ["MUDUR_ADI"] = "Okul Müdürü",
        ["MUDUR_UNVAN"] = "Müdür Unvanı",
        ["MUDUR_YARDIMCISI"] = "Müdür Yardımcısı",
        ["KURUM_BASLIGI"] = "Kurum Başlığı",
        ["OKUL_KODU"] = "Okul Kodu",
        ["SLOGAN"] = "Okul Sloganı",
        ["OLAY_TARIHI"] = "Olay Tarihi",
        ["OLAY_SAATI"] = "Olay Saati",
        ["OLAY_YERI"] = "Olay Yeri",
        ["OLAY_OZETI"] = "Olay Özeti",
        ["TANIK_1"] = "Tanık / Görevli Adı",
        ["KOMISYON_ADI"] = "Komisyon / Kurul Adı",
        ["KOMISYON_BASKANI"] = "Komisyon Başkanı",
        ["UYELER"] = "Komisyon Üyeleri",
        ["BELGE_NO"] = "Belge / Sayı No",
        ["TOREN_ADI"] = "Tören / Program Adı",
        ["TOREN_TARIHI"] = "Tören Tarihi",
        ["SAAT"] = "Saat",
        ["SALON"] = "Salon / Yer",
        ["KOORDINATOR"] = "Program Koordinatörü",
        ["CIHAZ_ADI"] = "Cihaz / Demirbaş Adı",
        ["TESLIM_TARIHI"] = "Teslim Tarihi",
        ["SERI_NO"] = "Seri / Demirbaş No",
        ["TESLIM_EDEN"] = "Teslim Eden",
        ["TESLIM_ALAN"] = "Teslim Alan",
        ["MEVCUT_TARIH"] = "Mevcut Nöbet Tarihi",
        ["NOBET_YERI"] = "Nöbet Bölgesi",
        ["DEGISEN_OGRETMEN"] = "Yerine Geçecek Öğretmen",
        ["YENI_TARIH"] = "Yeni Nöbet Tarihi",
        ["GEZI_YERI"] = "Gezi Güzergâhı / Yeri",
        ["KATILIMCI_SINIFLAR"] = "Katılımcı Sınıflar",
        ["GEZI_TARIHI"] = "Gezi Tarihi",
        ["KAFILE_BASKANI"] = "Kafile Başkanı",
        ["PLAKA"] = "Araç Plakası",
        ["DAVET_TARIHI"] = "Görüşme Tarihi",
        ["DAVET_SAATI"] = "Görüşme Saati",
        ["REHBER_OGRETMEN"] = "Rehber Öğretmen",
        ["KONU_OZETI"] = "Konu Özeti",
        ["ACIKLAMA"] = "Açıklama"
    };

    private static readonly HashSet<string> MultilineFieldKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "OLAY_OZETI", "ACIKLAMA", "UYELER", "ADRES"
    };

    private static readonly (string Label, string Token)[] QuickPlaceholderChips =
    {
        ("Okul Adı", "{{OKUL_ADI}}"),
        ("Tarih", "{{TARIH}}"),
        ("Ad Soyad", "{{AD_SOYAD}}"),
        ("Müdür", "{{MUDUR_ADI}}"),
        ("Sınıf", "{{SINIF}}"),
        ("Öğrenci", "{{OGRENCI_AD}}"),
        ("İlçe", "{{ILCE}}"),
        ("İl", "{{IL}}"),
        ("Telefon", "{{TELEFON}}"),
        ("Adres", "{{ADRES}}"),
        ("Eğitim Yılı", "{{EGITIM_YILI}}")
    };

    private List<PetitionTemplate> _templates = PetitionStore.LoadAll();
    private PetitionTemplate? _active;
    private SchoolProfile _cachedProfile = SchoolProfileStore.Load();
    private readonly Dictionary<string, TextBox> _fieldBoxes = new(StringComparer.OrdinalIgnoreCase);
    private string _searchQuery = string.Empty;
    private double _zoom = 0.78;
    private bool _suppressUiEvents;
    private bool _previewDirty;
    private bool _disposed;
    private readonly DispatcherTimer _previewDebounceTimer;
    private TextBox _lastFocusedStructBox;

    // Header & status banner
    private readonly TextBlock _activeTemplateBadge = new() { FontSize = 11.5, FontWeight = FontWeight.Medium, Classes = { "muted" }, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 280 };
    private readonly Border _statusBanner;
    private readonly VectorIcon _statusIcon;
    private readonly TextBlock _statusText;

    // Left column
    private readonly TextBox _searchBox = new() { Watermark = "Dilekçe veya yazı ara..." };
    private readonly ListBox _templateListBox = new() { MinHeight = 0, ClipToBounds = true };
    private bool _autoFitZoom = true;

    // Middle Tab 1: Form Fill
    private readonly CheckBox _showLogoCheck = new() { Content = "Makam üstünde okul logosu göster", IsChecked = true };
    private readonly StackPanel _formFieldsPanel = new() { Spacing = 8 };

    // Middle Tab 2: Template Structure
    private readonly TextBox _tplNameBox = new() { Watermark = "Şablon Adı" };
    private readonly TextBox _tplCatBox = new() { Watermark = "Kategori" };
    private readonly TextBox _tplHeaderBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56, Watermark = "Makam Başlığı (örn. {{OKUL_ADI}} MÜDÜRLÜĞÜNE)" };
    private readonly TextBox _tplSubjectBox = new() { Watermark = "Konu" };
    private readonly TextBox _tplDateBox = new() { Watermark = "{{TARIH}}" };
    private readonly TextBox _tplBodyBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 140, Watermark = "Dilekçe gövde metni ({{ALAN_ADI}} kullanabilirsiniz)" };
    private readonly TextBox _tplSignerNameBox = new() { Watermark = "{{AD_SOYAD}} veya {{MUDUR_ADI}}" };
    private readonly TextBox _tplSignerTitleBox = new() { Watermark = "Unvan (örn. Okul Müdürü / Öğretmen)" };
    private readonly TextBox _tplFooterLeftBox = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 58, Watermark = "Sol alt adres / T.C. / telefon / ekler..." };

    // Right column: A4 Live Paper Preview
    private readonly TextBlock _zoomLabel = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MinWidth = 44, TextAlignment = TextAlignment.Center };
    private readonly Image _a4PreviewImage = new() { Stretch = Stretch.Uniform };
    private Bitmap? _previewBitmap;

    public PetitionView()
    {
        if (_templates.Count > 0) _active = _templates[0];
        _lastFocusedStructBox = _tplBodyBox;

        _previewDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _previewDebounceTimer.Tick += (_, _) =>
        {
            _previewDebounceTimer.Stop();
            RefreshA4Preview();
        };
        EffectiveViewportChanged += (_, _) =>
        {
            if (_previewDirty && IsEffectivelyVisible)
                RefreshA4Preview();
        };
        AttachedToVisualTree += (_, _) =>
        {
            _cachedProfile = SchoolProfileStore.Load();
            RefreshA4Preview();
        };

        // ─── Single-row Header Bar ───
        var headerIcon = AppIcons.Create(AppIconKey.Petition, 18);
        headerIcon[!VectorIcon.IconBrushProperty] = headerIcon.GetResourceObservable("AccentTextBrush").ToBinding();
        var activePill = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(9, 3),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _activeTemplateBadge
        };
        activePill[!Border.BackgroundProperty] = activePill.GetResourceObservable("SurfaceAltBrush").ToBinding();
        activePill[!Border.BorderBrushProperty] = activePill.GetResourceObservable("CardBorderBrush").ToBinding();

        var headerLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                headerIcon,
                new TextBlock { Text = "Resmi Yazı & Dilekçe", Classes = { "h2" }, VerticalAlignment = VerticalAlignment.Center },
                activePill
            }
        };

        var headerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                UiHelpers.MakeIconButton(AppIconKey.Copy, "Metni Kopyala", null, () => _ = CopyTextAsync(), "Dilekçe metnini panoya kopyala"),
                UiHelpers.MakeIconButton(AppIconKey.Export, "PDF İndir", "primary", () => _ = ExportPdfAsync(), "A4 resmi PDF belgesi indir"),
                UiHelpers.MakeIconButton(AppIconKey.FileText, "Word (.docx)", "success", () => _ = ExportDocxAsync(), "Düzenlenebilir Word belgesi indir")
            }
        };
        var headerBar = UiHelpers.CreateModuleHeaderBar(headerLeft, null, headerRight);

        (_statusBanner, _statusIcon, _statusText) = UiHelpers.CreateStatusBanner();
        _statusBanner.Margin = new Thickness(0, 8, 0, 0);
        _statusBanner.IsVisible = false;

        // ─── Left Column: Templates ───
        _searchBox.TextChanged += (_, _) =>
        {
            _searchQuery = _searchBox.Text?.Trim() ?? string.Empty;
            RebuildTemplateList();
        };

        _templateListBox.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_templateListBox.SelectedItem is ListBoxItem li && li.Tag is string id)
            {
                _active = _templates.FirstOrDefault(t => t.Id == id);
                LoadActiveTemplateToUi();
            }
        };

        var leftHeader = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 6),
            Children =
            {
                new TextBlock { Text = "Hazır Şablonlar", Classes = { "sectionTitle" }, TextWrapping = TextWrapping.Wrap },
                _searchBox
            }
        };

        var crudRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,*,4,*") };
        var btnNew = UiHelpers.MakeIconButton(AppIconKey.Plus, "Yeni", "primary compact", AddNewTemplate, "Yeni boş şablon ekle", 13);
        btnNew.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnNew.Padding = new Thickness(6, 5);
        var btnDup = UiHelpers.MakeIconButton(AppIconKey.Copy, "Çoğalt", "compact", DuplicateTemplate, "Seçili şablonu çoğalt", 13);
        btnDup.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnDup.Padding = new Thickness(6, 5);
        var btnDel = UiHelpers.MakeIconButton(AppIconKey.Trash, "Sil", "danger compact", () => _ = DeleteTemplateAsync(), "Seçili şablonu sil", 13);
        btnDel.HorizontalAlignment = HorizontalAlignment.Stretch;
        btnDel.Padding = new Thickness(6, 5);
        Grid.SetColumn(btnNew, 0);
        Grid.SetColumn(btnDup, 2);
        Grid.SetColumn(btnDel, 4);
        crudRow.Children.Add(btnNew);
        crudRow.Children.Add(btnDup);
        crudRow.Children.Add(btnDel);

        var btnMerge = UiHelpers.MakeIconButton(AppIconKey.Refresh, "Hazır Şablonları Tamamla (10)", "compact", MergeBuiltIns, "Eksik MEB hazır şablonlarını geri yükle", 13);
        btnMerge.HorizontalAlignment = HorizontalAlignment.Stretch;

        var leftFooter = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { crudRow, btnMerge }
        };

        var leftLayout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), ClipToBounds = true };
        Grid.SetRow(leftHeader, 0);
        Grid.SetRow(_templateListBox, 1);
        Grid.SetRow(leftFooter, 2);
        leftLayout.Children.Add(leftHeader);
        leftLayout.Children.Add(_templateListBox);
        leftLayout.Children.Add(leftFooter);

        var leftCard = UiHelpers.CreateCard(leftLayout, 10);
        leftCard.Margin = new Thickness(0);
        leftCard.ClipToBounds = true;

        // ─── Middle Column: 2-Tab Form + Structure Editor ───
        _showLogoCheck.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _active is null) return;
            _active.ShowSchoolLogo = _showLogoCheck.IsChecked == true;
            RefreshA4Preview();
        };

        var fillSchoolBtn = UiHelpers.MakeIconButton(AppIconKey.School, "Okul Profili Bilgilerini Doldur", "primary", FillFromSchoolProfile, "Ayarlardaki okul profilinden alanları otomatik doldur");
        fillSchoolBtn.HorizontalAlignment = HorizontalAlignment.Stretch;

        var formTab = new DockPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                new StackPanel
                {
                    Spacing = 8,
                    Margin = new Thickness(0, 0, 0, 8),
                    Children =
                    {
                        fillSchoolBtn,
                        _showLogoCheck
                    }
                }.Also(s => DockPanel.SetDock(s, Dock.Top)),
                new ScrollViewer { Padding = new Thickness(0, 0, 4, 0), Content = _formFieldsPanel }
            }
        };

        foreach (var structBox in new[] { _tplHeaderBox, _tplSubjectBox, _tplDateBox, _tplBodyBox, _tplSignerNameBox, _tplSignerTitleBox, _tplFooterLeftBox })
        {
            structBox.GotFocus += (_, _) => _lastFocusedStructBox = structBox;
            structBox.TextChanged += (_, _) => { if (!_suppressUiEvents) SchedulePreviewRefresh(); };
        }

        var chipsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var (label, token) in QuickPlaceholderChips)
        {
            var chip = UiHelpers.MakeButton(label, "chip", () => InsertPlaceholderIntoFocused(token));
            chip.FontSize = 11;
            chip.Padding = new Thickness(8, 3);
            chip.MinHeight = 24;
            chip.Margin = new Thickness(0, 0, 5, 5);
            ToolTip.SetTip(chip, $"İmleç konumuna ekle: {token}");
            chipsWrap.Children.Add(chip);
        }

        var chipCard = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 6),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new TextBlock { Text = "Hızlı Alan Ekle (imlecin bulunduğu kutuya)", FontSize = 11, FontWeight = FontWeight.Medium, Classes = { "muted" } },
                    chipsWrap
                }
            }
        };
        chipCard[!Border.BackgroundProperty] = chipCard.GetResourceObservable("SurfaceAltBrush").ToBinding();
        chipCard[!Border.BorderBrushProperty] = chipCard.GetResourceObservable("CardBorderBrush").ToBinding();

        var structSaveBtn = UiHelpers.MakeIconButton(AppIconKey.Save, "Şablon Yapısını Kaydet", "primary", SaveStructureEdits, "Yapılan şablon değişikliklerini kaydet");
        structSaveBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        structSaveBtn.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(structSaveBtn, Dock.Bottom);

        var structTab = new DockPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                structSaveBtn,
                new ScrollViewer
                {
                    Padding = new Thickness(0, 0, 4, 0),
                    Content = new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            chipCard,
                            UiHelpers.MakeLabeled("Şablon Adı", _tplNameBox),
                            UiHelpers.MakeLabeled("Kategori", _tplCatBox),
                            UiHelpers.MakeLabeled("Makam Başlığı (Üst Orta - Kalın)", _tplHeaderBox),
                            UiHelpers.MakeLabeled("Konu (Üst Sol)", _tplSubjectBox),
                            UiHelpers.MakeLabeled("Tarih (Sağ Üst & İmza Üstü)", _tplDateBox),
                            UiHelpers.MakeLabeled("Dilekçe Ana Gövde Metni", _tplBodyBox),
                            UiHelpers.MakeLabeled("İmza Ad Soyad (Sağ Alt)", _tplSignerNameBox),
                            UiHelpers.MakeLabeled("İmza Unvanı (Sağ Alt)", _tplSignerTitleBox),
                            UiHelpers.MakeLabeled("Sol Alt İletişim / Adres / T.C. / Ekler", _tplFooterLeftBox)
                        }
                    }
                }
            }
        };

        var middleTabs = new TabControl();
        middleTabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Edit, "Formu Doldur"), Padding = new Thickness(9, 5), Content = formTab });
        middleTabs.Items.Add(new TabItem { Header = UiHelpers.MakeTabHeader(AppIconKey.Sliders, "Şablon Düzeni"), Padding = new Thickness(9, 5), Content = structTab });
        var middleCard = UiHelpers.CreateCard(middleTabs, 12);
        middleCard.Margin = new Thickness(0);

        // ─── Right Column: WYSIWYG Shadowed A4 Paper Desk ───
        var a4PaperCard = new Border
        {
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(16),
            Padding = new Thickness(2),
            CornerRadius = new CornerRadius(2),
            BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = 0,
                OffsetY = 8,
                Blur = 24,
                Color = Color.FromArgb(52, 0, 0, 0)
            }),
            Child = _a4PreviewImage
        };

        var a4DeskScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = a4PaperCard
        };
        a4DeskScroll[!BackgroundProperty] = a4DeskScroll.GetResourceObservable("SurfaceAltBrush").ToBinding();

        var a4DeskFrame = new Border
        {
            Margin = new Thickness(0, 8, 0, 0),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = a4DeskScroll
        };
        a4DeskFrame[!Border.BorderBrushProperty] = a4DeskFrame.GetResourceObservable("CardBorderBrush").ToBinding();

        void FitPreviewToWidth()
        {
            double avail = a4DeskScroll.Bounds.Width - 52;
            if (avail > 200)
            {
                double next = Math.Clamp(avail / 660.0, 0.48, 1.10);
                if (Math.Abs(next - _zoom) > 0.03)
                {
                    _zoom = next;
                    RefreshA4Preview();
                }
            }
        }
        a4DeskScroll.SizeChanged += (_, _) => { if (_autoFitZoom) FitPreviewToWidth(); };

        var previewToolbar = UiHelpers.CreateToolbar(
            UiHelpers.CreateResponsiveBar(
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        AppIcons.Create(AppIconKey.FileText, 15),
                        new TextBlock { Text = "A4 Canlı Önizleme", Classes = { "sectionTitle" }, VerticalAlignment = VerticalAlignment.Center }
                    }
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomOut, "Uzaklaştır", () => { _autoFitZoom = false; SetZoom(_zoom - 0.12); }, "ghost", 15, 28),
                        _zoomLabel,
                        UiHelpers.MakeIconOnlyButton(AppIconKey.ZoomIn, "Yakınlaştır", () => { _autoFitZoom = false; SetZoom(_zoom + 0.12); }, "ghost", 15, 28),
                        UiHelpers.MakeIconButton(AppIconKey.FitScreen, "Sığdır", "compact", () => { _autoFitZoom = true; FitPreviewToWidth(); }, "A4 sayfasını genişliğe sığdır", 14)
                    }
                }));

        var rightPane = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(previewToolbar, 0);
        Grid.SetRow(a4DeskFrame, 1);
        rightPane.Children.Add(previewToolbar);
        rightPane.Children.Add(a4DeskFrame);

        // Resizable 3-column studio grid
        var mainGrid = new Grid
        {
            Margin = new Thickness(0, 8, 0, 0),
            ColumnDefinitions = new ColumnDefinitions("240,6,332,6,*")
        };
        mainGrid.ColumnDefinitions[0].MinWidth = 200;
        mainGrid.ColumnDefinitions[0].MaxWidth = 340;
        mainGrid.ColumnDefinitions[2].MinWidth = 270;
        mainGrid.ColumnDefinitions[2].MaxWidth = 460;
        mainGrid.ColumnDefinitions[4].MinWidth = 340;

        var split1 = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        var split2 = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };

        Grid.SetColumn(leftCard, 0);
        Grid.SetColumn(split1, 1);
        Grid.SetColumn(middleCard, 2);
        Grid.SetColumn(split2, 3);
        Grid.SetColumn(rightPane, 4);

        mainGrid.Children.Add(leftCard);
        mainGrid.Children.Add(split1);
        mainGrid.Children.Add(middleCard);
        mainGrid.Children.Add(split2);
        mainGrid.Children.Add(rightPane);

        var root = new Grid
        {
            Margin = new Thickness(14, 10, 14, 14),
            RowDefinitions = new RowDefinitions("Auto,Auto,*")
        };
        Grid.SetRow(headerBar, 0);
        Grid.SetRow(_statusBanner, 1);
        Grid.SetRow(mainGrid, 2);
        root.Children.Add(headerBar);
        root.Children.Add(_statusBanner);
        root.Children.Add(mainGrid);

        Content = root;

        RebuildTemplateList();
        LoadActiveTemplateToUi();
    }

    private void ShowStatus(string message, StatusBannerKind kind)
    {
        _statusBanner.IsVisible = true;
        UiHelpers.ApplyStatusBanner(_statusBanner, _statusText, message, kind, _statusIcon);
    }

    private void InsertPlaceholderIntoFocused(string token)
    {
        var tb = _lastFocusedStructBox ?? _tplBodyBox;
        var text = tb.Text ?? string.Empty;
        int pos = Math.Clamp(tb.CaretIndex, 0, text.Length);
        tb.Text = text.Insert(pos, token);
        tb.CaretIndex = pos + token.Length;
        tb.Focus();
    }

    private void RebuildTemplateList()
    {
        _suppressUiEvents = true;
        _templateListBox.Items.Clear();

        foreach (var t in _templates)
        {
            if (!string.IsNullOrWhiteSpace(_searchQuery) &&
                !t.Name.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) &&
                !t.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new ListBoxItem
            {
                Tag = t.Id,
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold, FontSize = 12.5, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = t.Category, FontSize = 11, Classes = { "muted" } }
                    }
                }
            };
            _templateListBox.Items.Add(item);
            if (_active is not null && t.Id == _active.Id)
            {
                _templateListBox.SelectedItem = item;
            }
        }
        _suppressUiEvents = false;
    }

    private void LoadActiveTemplateToUi()
    {
        if (_active is null)
        {
            _activeTemplateBadge.Text = "Şablon seçili değil";
            _formFieldsPanel.Children.Clear();
            return;
        }

        _activeTemplateBadge.Text = _active.Name;
        _suppressUiEvents = true;
        _showLogoCheck.IsChecked = _active.ShowSchoolLogo;
        _tplNameBox.Text = _active.Name;
        _tplCatBox.Text = _active.Category;
        _tplHeaderBox.Text = _active.InstitutionHeader;
        _tplSubjectBox.Text = _active.SubjectTemplate;
        _tplDateBox.Text = _active.DateTemplate;
        _tplBodyBox.Text = _active.BodyTemplate;
        _tplSignerNameBox.Text = _active.SignerNameTemplate;
        _tplSignerTitleBox.Text = _active.SignerTitleTemplate;
        _tplFooterLeftBox.Text = _active.FooterLeftTemplate;
        _suppressUiEvents = false;

        RebuildFormInputs();
        RefreshA4Preview();
    }

    private void RebuildFormInputs()
    {
        _formFieldsPanel.Children.Clear();
        var oldValues = _fieldBoxes.ToDictionary(kv => kv.Key, kv => kv.Value.Text ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        _fieldBoxes.Clear();

        if (_active is null) return;
        var defaults = _cachedProfile.BuildDefaultPetitionValues();

        foreach (var key in _active.ExtractPlaceholders())
        {
            string val = defaults.TryGetValue(key, out var profVal) && !string.IsNullOrWhiteSpace(profVal)
                ? profVal
                : (oldValues.TryGetValue(key, out var prevVal) ? prevVal : string.Empty);

            string friendly = FormatKeyDisplay(key);
            bool isMulti = MultilineFieldKeys.Contains(key);
            var tb = new TextBox
            {
                Text = val,
                Watermark = friendly,
                AcceptsReturn = isMulti,
                TextWrapping = isMulti ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = isMulti ? 62 : 0
            };
            tb.TextChanged += (_, _) => { if (!_suppressUiEvents) SchedulePreviewRefresh(); };
            _fieldBoxes[key] = tb;

            var lbl = new TextBlock
            {
                Text = friendly,
                FontSize = 12,
                FontWeight = FontWeight.Medium,
                Classes = { "muted" }
            };
            ToolTip.SetTip(lbl, $"Şablon alanı: {{{{{key}}}}}");

            _formFieldsPanel.Children.Add(new StackPanel
            {
                Spacing = 4,
                Children = { lbl, tb }
            });
        }
    }

    private void SchedulePreviewRefresh()
    {
        if (_disposed) return;
        _previewDebounceTimer.Stop();
        _previewDebounceTimer.Start();
    }

    private void FillFromSchoolProfile()
    {
        _cachedProfile = SchoolProfileStore.Load();
        var defaults = _cachedProfile.BuildDefaultPetitionValues();
        int filled = 0;
        _suppressUiEvents = true;
        try
        {
            foreach (var (key, tb) in _fieldBoxes)
            {
                if (defaults.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v))
                {
                    tb.Text = v;
                    filled++;
                }
            }
        }
        finally
        {
            _suppressUiEvents = false;
        }
        RefreshA4Preview();
        ShowStatus(filled > 0
            ? $"Okul profilinden {filled} alan otomatik dolduruldu."
            : "Okul profilinde bu şablon için eşleşen kayıtlı bilgi bulunamadı.",
            filled > 0 ? StatusBannerKind.Success : StatusBannerKind.Info);
    }

    private Dictionary<string, string> CollectCurrentValues()
    {
        var dict = _cachedProfile.BuildDefaultPetitionValues();
        foreach (var (k, tb) in _fieldBoxes)
        {
            dict[k] = tb.Text ?? string.Empty;
        }
        return dict;
    }

    private RenderedPetitionDocument BuildCurrentDocument()
    {
        var tpl = _active ?? new PetitionTemplate { Name = "Resmi Dilekçe" };
        var temp = new PetitionTemplate
        {
            Id = tpl.Id,
            Name = string.IsNullOrWhiteSpace(_tplNameBox.Text) ? tpl.Name : _tplNameBox.Text.Trim(),
            Category = _tplCatBox.Text?.Trim() ?? tpl.Category,
            InstitutionHeader = _tplHeaderBox.Text ?? tpl.InstitutionHeader,
            SubjectTemplate = _tplSubjectBox.Text ?? tpl.SubjectTemplate,
            DateTemplate = _tplDateBox.Text ?? tpl.DateTemplate,
            BodyTemplate = _tplBodyBox.Text ?? tpl.BodyTemplate,
            SignerNameTemplate = _tplSignerNameBox.Text ?? tpl.SignerNameTemplate,
            SignerTitleTemplate = _tplSignerTitleBox.Text ?? tpl.SignerTitleTemplate,
            FooterLeftTemplate = _tplFooterLeftBox.Text ?? tpl.FooterLeftTemplate,
            ShowSchoolLogo = _showLogoCheck.IsChecked == true
        };
        return temp.RenderStructured(CollectCurrentValues());
    }

    private void RefreshA4Preview()
    {
        if (_disposed) return;
        _previewDebounceTimer.Stop();
        if (!IsEffectivelyVisible)
        {
            _previewDirty = true;
            return;
        }
        _previewDirty = false;

        var doc = BuildCurrentDocument();
        bool showLogo = _showLogoCheck.IsChecked == true;
        int renderW = (int)Math.Clamp(Math.Round(660 * _zoom), 380, 1400);
        _zoomLabel.Text = $"{(int)Math.Round(_zoom * 100)}%";

        using var sk = OfficialDocumentPdfRenderer.RenderPetitionA4PreviewBitmap(_cachedProfile, doc, showLogo, renderW);
        var nextBmp = UiHelpers.ToAvaloniaBitmap(sk);
        var old = _previewBitmap;
        _previewBitmap = nextBmp;
        _a4PreviewImage.Source = nextBmp;
        _a4PreviewImage.Width = renderW;
        old?.Dispose();
    }

    private void SetZoom(double next)
    {
        _zoom = Math.Clamp(next, 0.55, 1.85);
        RefreshA4Preview();
    }

    private void SaveStructureEdits()
    {
        if (_active is null) return;
        _active.Name = string.IsNullOrWhiteSpace(_tplNameBox.Text) ? _active.Name : _tplNameBox.Text.Trim();
        _active.Category = string.IsNullOrWhiteSpace(_tplCatBox.Text) ? "Özel Şablon" : _tplCatBox.Text.Trim();
        _active.InstitutionHeader = _tplHeaderBox.Text ?? string.Empty;
        _active.SubjectTemplate = _tplSubjectBox.Text ?? string.Empty;
        _active.DateTemplate = _tplDateBox.Text ?? "{{TARIH}}";
        _active.BodyTemplate = _tplBodyBox.Text ?? string.Empty;
        _active.SignerNameTemplate = _tplSignerNameBox.Text ?? string.Empty;
        _active.SignerTitleTemplate = _tplSignerTitleBox.Text ?? string.Empty;
        _active.FooterLeftTemplate = _tplFooterLeftBox.Text ?? string.Empty;
        _active.ShowSchoolLogo = _showLogoCheck.IsChecked == true;

        PetitionStore.SaveAll(_templates);
        _activeTemplateBadge.Text = _active.Name;
        RebuildTemplateList();
        RebuildFormInputs();
        RefreshA4Preview();
        ShowStatus($"“{_active.Name}” şablon yapısı kaydedildi.", StatusBannerKind.Success);
    }

    private void AddNewTemplate()
    {
        var t = new PetitionTemplate
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..6],
            Name = $"Yeni Resmi Yazı {_templates.Count + 1}",
            Category = "Özel Yazı",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE\n{{ILCE}} / {{IL}}",
            SubjectTemplate = "{{KONU_OZETI}}",
            DateTemplate = "{{TARIH}}",
            BodyTemplate = "İlgi yazınız doğrultusunda {{ACIKLAMA}} hususunda gereğini arz ederim.",
            SignerNameTemplate = "{{AD_SOYAD}}",
            SignerTitleTemplate = "{{UNVAN}}",
            FooterLeftTemplate = "Adres: {{ADRES}}\nTel: {{TELEFON}}"
        };
        _templates.Add(t);
        _active = t;
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
        ShowStatus($"“{t.Name}” şablonu oluşturuldu.", StatusBannerKind.Success);
    }

    private void DuplicateTemplate()
    {
        if (_active is null) return;
        var copy = new PetitionTemplate
        {
            Id = "custom_" + Guid.NewGuid().ToString("N")[..6],
            Name = _active.Name + " (Kopya)",
            Category = _active.Category,
            InstitutionHeader = _active.InstitutionHeader,
            SubjectTemplate = _active.SubjectTemplate,
            DateTemplate = _active.DateTemplate,
            BodyTemplate = _active.BodyTemplate,
            SignerNameTemplate = _active.SignerNameTemplate,
            SignerTitleTemplate = _active.SignerTitleTemplate,
            FooterLeftTemplate = _active.FooterLeftTemplate,
            ShowSchoolLogo = _active.ShowSchoolLogo
        };
        _templates.Add(copy);
        _active = copy;
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
        ShowStatus($"“{copy.Name}” kopyası oluşturuldu.", StatusBannerKind.Info);
    }

    private async Task DeleteTemplateAsync()
    {
        if (_active is null) return;
        if (_templates.Count <= 1)
        {
            ShowStatus("En az bir şablon kalmalıdır.", StatusBannerKind.Warning);
            return;
        }
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            var ans = await UiHelpers.ShowChoiceAsync(
                w,
                "Şablonu Sil",
                $"“{_active.Name}” şablonunu kalıcı olarak silmek istiyor musunuz?",
                "Sil",
                "Vazgeç");
            if (ans != "Sil") return;
        }

        string removedName = _active.Name;
        _templates.Remove(_active);
        _active = _templates[0];
        PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        LoadActiveTemplateToUi();
        ShowStatus($"“{removedName}” şablonu silindi.", StatusBannerKind.Info);
    }

    private void MergeBuiltIns()
    {
        int added = PetitionStore.MergeBuiltInTemplates(_templates);
        if (added > 0) PetitionStore.SaveAll(_templates);
        RebuildTemplateList();
        ShowStatus(
            added > 0 ? $"{added} eksik hazır MEB şablonu kütüphaneye eklendi." : "Tüm hazır şablonlar zaten mevcut.",
            added > 0 ? StatusBannerKind.Success : StatusBannerKind.Info);
    }

    private async Task CopyTextAsync()
    {
        var doc = BuildCurrentDocument();
        var full = $"{doc.InstitutionHeader}\n\nKonu: {doc.SubjectLine}   ({doc.DateLine})\n\n{doc.BodyText}\n\n{doc.SignerName}\n{doc.SignerTitle}\n\n{doc.FooterLeftText}";
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(full);
            ShowStatus("Dilekçe metni panoya kopyalandı.", StatusBannerKind.Success);
        }
        else
        {
            ShowStatus("Panoya erişilemedi.", StatusBannerKind.Warning);
        }
    }

    private async Task ExportPdfAsync()
    {
        var doc = BuildCurrentDocument();
        var path = await UiHelpers.PickSaveFileAsync(this, "Dilekçeyi PDF Olarak Kaydet", SanitizeFileName(doc.DocumentTitle) + ".pdf", "pdf", "PDF Belgesi", "*.pdf");
        if (string.IsNullOrEmpty(path)) return;
        _cachedProfile = SchoolProfileStore.Load();
        bool showLogo = _showLogoCheck.IsChecked == true;
        var res = await Task.Run(() => (Ok: OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(_cachedProfile, doc, path, showLogo, out var err), Err: err));
        ShowStatus(res.Ok ? $"PDF kaydedildi: {Path.GetFileName(path)}" : res.Err, res.Ok ? StatusBannerKind.Success : StatusBannerKind.Error);
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "PDF Oluşturuldu" : "Hata", res.Ok ? $"Resmi dilekçe PDF olarak kaydedildi:\n{path}" : res.Err);
        }
    }

    private async Task ExportDocxAsync()
    {
        var doc = BuildCurrentDocument();
        var path = await UiHelpers.PickSaveFileAsync(this, "Dilekçeyi Word (DOCX) Olarak Kaydet", SanitizeFileName(doc.DocumentTitle) + ".docx", "docx", "Word Belgesi", "*.docx");
        if (string.IsNullOrEmpty(path)) return;
        _cachedProfile = SchoolProfileStore.Load();
        var res = await Task.Run(() => (Ok: DocxExporter.ExportStructuredPetitionDocx(_cachedProfile, doc, path, out var err), Err: err));
        ShowStatus(res.Ok ? $"Word belgesi kaydedildi: {Path.GetFileName(path)}" : res.Err, res.Ok ? StatusBannerKind.Success : StatusBannerKind.Error);
        if (TopLevel.GetTopLevel(this) is Window w)
        {
            await UiHelpers.ShowInfoAsync(w, res.Ok ? "Word Oluşturuldu" : "Hata", res.Ok ? $"Word (DOCX) belgesi kaydedildi:\n{path}" : res.Err);
        }
    }

    private static string FormatKeyDisplay(string key)
    {
        if (FriendlyFieldLabels.TryGetValue(key, out var label))
            return label;
        var words = key.Replace('_', ' ').ToLower(TrCulture);
        return TrCulture.TextInfo.ToTitleCase(words);
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        return string.Join("_", (name ?? "Dilekce").Split(invalid, StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewDebounceTimer.Stop();
        _a4PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        GC.SuppressFinalize(this);
    }
}
