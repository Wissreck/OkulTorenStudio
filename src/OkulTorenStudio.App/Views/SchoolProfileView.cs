using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Photo;
using SkiaSharp;

namespace OkulTorenStudio.App.Views;

public class SchoolProfileView : UserControl
{
    public event Action<SchoolProfile>? ProfileSaved;
    public event Action? BackupRestored;
    public event Action? PortableModeChanged;

    private SchoolProfile _profile = new();
    private string _logoBase64 = string.Empty;
    private bool _syncing;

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
    private readonly TextBox _motto = new() { Watermark = "Tören bekleme ekranında gösterilecek slogan veya hoş geldiniz mesajı" };

    private readonly Image _logoPreview = new() { Width = 128, Height = 128, Stretch = Stretch.Uniform, IsVisible = false };
    private readonly TextBlock _logoEmptyLabel = new() { Text = "Logo yüklenmedi", Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _saveStatusLabel = new() { Classes = { "muted" }, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };

    private readonly TextBlock _modeBadgeText = new() { Foreground = Brushes.White, FontWeight = FontWeight.Bold, FontSize = 11 };
    private readonly Border _modeBadge = new() { CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _dataDirText = new() { Classes = { "muted" }, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly Button _btnEnablePortable;
    private readonly CheckBox _chkAutostart = new() { Content = "Bilgisayar açılışında sistem tepsisinde otomatik başlat" };

    public SchoolProfileView()
    {
        var root = new DockPanel { Margin = new Thickness(14, 10, 14, 14) };

        // Top Bar
        var topDock = new DockPanel();
        var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        rightBtns.Children.Add(_saveStatusLabel);
        rightBtns.Children.Add(UiHelpers.MakeButton("Profili Kaydet", "primary", SaveProfile));
        DockPanel.SetDock(rightBtns, Dock.Right);

        topDock.Children.Add(rightBtns);
        topDock.Children.Add(new TextBlock
        {
            Text = "Okul Profili, Logo ve USB Taşınabilir Yedekleme",
            FontSize = 16,
            FontWeight = FontWeight.ExtraBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var topBar = UiHelpers.CreateToolbar(topDock);
        topBar.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(topBar, Dock.Top);
        root.Children.Add(topBar);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*") };

        // Left Card: Institutional Details
        var form = new StackPanel { Spacing = 8 };
        form.Children.Add(UiHelpers.SectionTitle("KURUM VE YÖNETİM BİLGİLERİ"));
        form.Children.Add(MakeLabeled("Okul / Kurum Adı:", _schoolName));

        var locRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var pBox = MakeLabeled("İl:", _province); pBox.Margin = new Thickness(0, 0, 6, 0);
        var dBox = MakeLabeled("İlçe:", _district); dBox.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(pBox, 0); Grid.SetColumn(dBox, 1);
        locRow.Children.Add(pBox); locRow.Children.Add(dBox);
        form.Children.Add(locRow);

        form.Children.Add(MakeLabeled("Resmi Yazışma Başlığı (Dilekçe & Resmi Çıktılar):", _institutionHeader));

        var adminRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        var a1 = MakeLabeled("Okul Müdürü:", _principalName); a1.Margin = new Thickness(0, 0, 6, 0);
        var a2 = MakeLabeled("Unvan:", _principalTitle); a2.Margin = new Thickness(3, 0, 3, 0);
        var a3 = MakeLabeled("Müdür Yardımcısı:", _vicePrincipalName); a3.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(a1, 0); Grid.SetColumn(a2, 1); Grid.SetColumn(a3, 2);
        adminRow.Children.AddRange(new Control[] { a1, a2, a3 });
        form.Children.Add(adminRow);

        var contactRow1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        var c1 = MakeLabeled("Eğitim-Öğretim Yılı:", _academicYear); c1.Margin = new Thickness(0, 0, 6, 0);
        var c2 = MakeLabeled("Telefon:", _phone); c2.Margin = new Thickness(3, 0, 3, 0);
        var c3 = MakeLabeled("E-Posta:", _email); c3.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 1); Grid.SetColumn(c3, 2);
        contactRow1.Children.AddRange(new Control[] { c1, c2, c3 });
        form.Children.Add(contactRow1);

        var contactRow2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var w1 = MakeLabeled("Web Sitesi:", _website); w1.Margin = new Thickness(0, 0, 6, 0);
        var w2 = MakeLabeled("Adres:", _address); w2.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(w1, 0); Grid.SetColumn(w2, 1);
        contactRow2.Children.Add(w1); contactRow2.Children.Add(w2);
        form.Children.Add(contactRow2);

        form.Children.Add(MakeLabeled("Tören / Karşılama Sloganı:", _motto));

        var leftCard = UiHelpers.CreateCard(new ScrollViewer { Content = form }, 16);
        Grid.SetColumn(leftCard, 0);
        grid.Children.Add(leftCard);

        // Right Column: Logo + Portable & Backup + Autostart
        var rightStack = new StackPanel { Spacing = 8 };

        // Card 1: School Logo
        var logoBox = new Border
        {
            Width = 144,
            Height = 144,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = new Grid { Children = { _logoEmptyLabel, _logoPreview } }
        };
        logoBox[!Border.BorderBrushProperty] = this.GetResourceObservable("CardBorderBrush").ToBinding();

        var logoBtnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                UiHelpers.MakeButton("Logo Seç...", "primary", () => _ = PickLogoAsync()),
                UiHelpers.MakeButton("Logoyu Kaldır", "danger", RemoveLogo)
            }
        };

        var logoCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                UiHelpers.SectionTitle("OKUL LOGOSU / AMBLEMİ"),
                logoBox,
                logoBtnRow,
                new TextBlock
                {
                    Text = "Logo otomatik olarak 512px PNG formatına optimize edilir ve tüm resmi çıktılar ile tören bekleme ekranında kullanılır.",
                    Classes = { "muted" },
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center
                }
            }
        }, 14);
        rightStack.Children.Add(logoCard);

        // Card 2: Portable Mode & USB Backup
        _modeBadge.Child = _modeBadgeText;
        _btnEnablePortable = UiHelpers.MakeButton("Taşınabilir (USB) Modu Etkinleştir", null, () => _ = EnablePortableModeAsync());
        var btnOpenData = UiHelpers.MakeButton("Veri Klasörünü Aç", null, () => OpenFolder(AppStoragePaths.GetDataDirectory()));

        var portableBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { _btnEnablePortable, btnOpenData }
        };

        var backupBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                UiHelpers.MakeButton("Tüm Okul Ayarlarını Yedekle (.zip)", "primary", () => _ = ExportBackupAsync()),
                UiHelpers.MakeButton("Yedekten Geri Yükle (.zip)", null, () => _ = ImportBackupAsync())
            }
        };

        var portableCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                UiHelpers.SectionTitle("TAŞINABİLİR MOD VE USB YEDEKLEME"),
                _modeBadge,
                _dataDirText,
                portableBtns,
                new Separator { Margin = new Thickness(0, 4) },
                backupBtns
            }
        }, 14);
        rightStack.Children.Add(portableCard);

        // Card 3: System Autostart
        _chkAutostart.IsCheckedChanged += (_, _) => OnAutostartToggled();
        var autostartCard = UiHelpers.CreateCard(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                UiHelpers.SectionTitle("SİSTEM BAŞLANGICI (OTOMATİK ZİL)"),
                _chkAutostart,
                new TextBlock
                {
                    Text = "Etkinleştirildiğinde Windows / Pardus oturumu açıldığında uygulama sistem tepsisinde arka planda başlar.",
                    Classes = { "muted" },
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            }
        }, 14);
        rightStack.Children.Add(autostartCard);

        Grid.SetColumn(rightStack, 1);
        var rightScroll = new ScrollViewer { Content = rightStack };
        Grid.SetColumn(rightScroll, 1);
        grid.Children.Add(rightScroll);

        root.Children.Add(grid);
        Content = root;

        ReloadFromDisk();
    }

    public void ReloadFromDisk()
    {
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
        _chkAutostart.IsChecked = AutostartManager.IsEnabled();
        _syncing = false;
    }

    private static StackPanel MakeLabeled(string label, Control input) => new()
    {
        Spacing = 3,
        Children =
        {
            new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold },
            input
        }
    };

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
        _saveStatusLabel.Text = $"✓ Profil kaydedildi ({DateTime.Now:HH:mm:ss})";
        _saveStatusLabel.Foreground = new SolidColorBrush(Color.Parse("#16A34A"));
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
            await UiHelpers.ShowInfoAsync(owner, "Taşınabilir Mod Etkin",
                $"Veriler artık şu klasörde saklanıyor:\n{targetDir}");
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

    private async void OnAutostartToggled()
    {
        if (_syncing) return;
        try
        {
            bool target = _chkAutostart.IsChecked ?? false;
            if (!AutostartManager.SetEnabled(target, out var err))
            {
                _syncing = true;
                _chkAutostart.IsChecked = !target;
                _syncing = false;
                if (TopLevel.GetTopLevel(this) is Window owner)
                    await UiHelpers.ShowInfoAsync(owner, "Otomatik Başlatma Hatası", err);
            }
        }
        catch { }
    }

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
}
