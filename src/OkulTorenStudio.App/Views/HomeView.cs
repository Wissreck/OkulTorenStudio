using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace OkulTorenStudio.App.Views;

public class HomeView : UserControl
{
    public event Action? OpenExternalFileRequested;
    public event Action? OpenProjectRequested;
    public event Action<string>? OpenRecentFileRequested;
    public event Action? ClearRecentFilesRequested;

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

    public HomeView()
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };

        var rootCol = new StackPanel
        {
            MaxWidth = 1120,
            MinWidth = 860,
            Margin = new Thickness(28, 20, 28, 28),
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        // 1. Hero Card
        var heroGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto")
        };

        var logo = new Image { Width = 60, Height = 60 };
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
                    Text = "Sunum, afiş, fotoğraf editörü, video indirici, zil planı, sınıf programı, kelebek sınav ve nöbet stüdyosu (.NET 8)",
                    Classes = { "muted" },
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };

        var btnOpen = UiHelpers.MakeButton("Dosya Aç...", "primary", () => OpenExternalFileRequested?.Invoke());
        btnOpen.MinWidth = 130;
        btnOpen.Height = 38;
        var btnProj = UiHelpers.MakeButton("Proje Aç (.toren)", null, () => OpenProjectRequested?.Invoke());
        btnProj.MinWidth = 142;
        btnProj.Height = 38;

        Grid.SetColumn(logo, 0);
        Grid.SetColumn(heroText, 1);
        Grid.SetColumn(btnOpen, 2);
        Grid.SetColumn(btnProj, 3);
        heroGrid.Children.AddRange(new Control[] { logo, heroText, btnOpen, btnProj });
        rootCol.Children.Add(UiHelpers.CreateCard(heroGrid, 20));

        // 2. TASARIM VE MEDYA (2x2 Grid)
        rootCol.Children.Add(UiHelpers.SectionTitle("TASARIM VE MEDYA"));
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
        rootCol.Children.Add(designGrid);

        // 3. OKUL YÖNETİMİ VE PLANLAMA (2x3 Grid)
        rootCol.Children.Add(UiHelpers.SectionTitle("OKUL YÖNETİMİ VE PLANLAMA"));
        var schoolGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto")
        };
        AddCard(schoolGrid, 0, 0, MakeActionCard("ZİL", "#D97706", "Ders ve Zil Planı",
            "7, 8, 10+ derslik zil saatleri, arka planda sistem tepsisi desteği ve ses oynatıcı.",
            "Planla", () => NewBellScheduleRequested?.Invoke()));
        AddCard(schoolGrid, 0, 1, MakeActionCard("PROG", "#059669", "Sınıf Ders Programı",
            "Öğretmen kısıtları ve blok derslerle çakışmasız otomatik ders dağıtım algoritması.",
            "Hazırla", () => NewTimetableRequested?.Invoke()));
        AddCard(schoolGrid, 0, 2, MakeActionCard("DİL", "#DC2626", "Dilekçe Taslağı",
            "İsimli dilekçe taslakları kaydedin, alanları doldurup resmi A4 PDF alın.",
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
        rootCol.Children.Add(schoolGrid);

        // 4. SON AÇILAN DOSYALAR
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
        return card;
    }
}
