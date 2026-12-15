namespace OkulTorenStudio.Core.Config;

public enum AppModuleId
{
    CeremonyConsole,
    Presentation,
    PosterA4,
    PhotoEditor,
    MediaDownloader,
    BellSchedule,
    Timetable,
    Petition,
    ExamSeating,
    DutyRoster,
    QrCode
}

public sealed record AppModuleDescriptor(
    AppModuleId Id,
    string Key,
    string Badge,
    string ColorHex,
    string Title,
    string ShortDescription,
    string Group,
    string ActionLabel);

public static class AppModuleCatalog
{
    public static IReadOnlyList<AppModuleDescriptor> All { get; } = new AppModuleDescriptor[]
    {
        new(AppModuleId.CeremonyConsole, "CeremonyConsole", "SAHNE", "#0F766E",
            "Tören ve Sahne Masası",
            "Çift ekran operatör konsolu, tören akışı, Saygı Duruşu & İstiklal Marşı, alt yazı ve ses mikseri.",
            "Auditorium", "Masayı Aç"),
        new(AppModuleId.Presentation, "Presentation", "16:9", "#2563EB",
            "Yeni Sunum / Tasarım",
            "PowerPoint (PPTX), görsel ve şekil destekli slaytlar oluşturun ve tam ekranda sunun.",
            "Auditorium", "Oluştur"),
        new(AppModuleId.PosterA4, "PosterA4", "A4", "#7C3AED",
            "A4 Afiş / Belge",
            "Duyuru, pano ve baskıya hazır yüksek çözünürlüklü A4 afişler tasarlayın.",
            "Auditorium", "Oluştur"),
        new(AppModuleId.PhotoEditor, "PhotoEditor", "FOTO", "#0284C7",
            "Fotoğraf Editörü",
            "Işık, kontrast, filtre ayarı, döndürme ve tek tıkla şeffaf arka plan silme.",
            "Auditorium", "Aç"),
        new(AppModuleId.MediaDownloader, "MediaDownloader", "MP4", "#E11D48",
            "Video / Ses İndirici",
            "Video bağlantısını yapıştırın; 1080p'ye kadar MP4 veya MP3/M4A/WAV indirin.",
            "Auditorium", "İndir"),

        new(AppModuleId.BellSchedule, "BellSchedule", "ZİL", "#D97706",
            "Ders ve Zil Planı",
            "Çoklu profil, öğretmen zili, özel marş saatleri ve sistem tepsisi desteği.",
            "Admin", "Planla"),
        new(AppModuleId.Timetable, "Timetable", "PROG", "#059669",
            "Sınıf Ders Programı",
            "PDF/Excel içe aktarma, öğretmen kısıtları ve blok derslerle otomatik ders dağıtımı.",
            "Admin", "Hazırla"),
        new(AppModuleId.Petition, "Petition", "DİL", "#DC2626",
            "Dilekçe Taslağı",
            "Kurum bilgileriyle otomatik dolan dilekçe taslakları ve resmi A4 PDF/Word çıktısı.",
            "Admin", "Hazırla"),
        new(AppModuleId.ExamSeating, "ExamSeating", "SNV", "#0284C7",
            "Kelebek Sınav Planı",
            "e-Okul PDF/Excel'den öğrenci alma ve yan yana çakışmasız kelebek salon dağıtımı.",
            "Admin", "Dağıt"),
        new(AppModuleId.DutyRoster, "DutyRoster", "NBT", "#4F46E5",
            "Nöbet Çizelgesi",
            "Kat/bahçe nöbet yerleri ve kapalı gün kısıtlarıyla adaletli haftalık nöbet dağıtımı.",
            "Admin", "Dağıt"),
        new(AppModuleId.QrCode, "QrCode", "QR", "#0D9488",
            "QR Kod Oluşturucu",
            "Web bağlantısı, okul Wi-Fi veya duyurular için çevrimdışı PNG/SVG QR kod üretin.",
            "Admin", "Oluştur")
    };

    public static AppModuleDescriptor? FindById(AppModuleId id) =>
        All.FirstOrDefault(m => m.Id == id);

    public static AppModuleDescriptor? FindByKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return All.FirstOrDefault(m => string.Equals(m.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static bool TryParseId(string? key, out AppModuleId id)
    {
        var desc = FindByKey(key);
        if (desc is not null)
        {
            id = desc.Id;
            return true;
        }
        id = AppModuleId.CeremonyConsole;
        return false;
    }

    public static bool IsEnabled(AppSettings? settings, AppModuleId id)
    {
        if (settings?.EnabledModules is null) return true;
        var key = FindById(id)?.Key;
        if (key is null) return true;
        return settings.EnabledModules.Any(x => string.Equals(x?.Trim(), key, StringComparison.OrdinalIgnoreCase));
    }

    public static List<string> GetEnabledModuleKeys(AppSettings? settings)
    {
        if (settings?.EnabledModules is null)
            return All.Select(m => m.Key).ToList();

        var set = settings.EnabledModules
            .Select(x => x?.Trim())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return All.Where(m => set.Contains(m.Key)).Select(m => m.Key).ToList();
    }

    public static void SetEnabled(AppSettings settings, AppModuleId id, bool enabled)
    {
        var target = FindById(id);
        if (target is null) return;

        var list = settings.EnabledModules is null
            ? All.Select(m => m.Key).ToList()
            : GetEnabledModuleKeys(settings);

        list.RemoveAll(x => string.Equals(x, target.Key, StringComparison.OrdinalIgnoreCase));
        if (enabled)
            list.Add(target.Key);

        // Preserve canonical catalog ordering
        var set = list.ToHashSet(StringComparer.OrdinalIgnoreCase);
        settings.EnabledModules = All.Where(m => set.Contains(m.Key)).Select(m => m.Key).ToList();
    }

    public static void ApplyPreset(AppSettings settings, string presetKey)
    {
        switch ((presetKey ?? string.Empty).Trim())
        {
            case "Admin":
                settings.EnabledModules = All
                    .Where(m => m.Group == "Admin")
                    .Select(m => m.Key)
                    .ToList();
                settings.RoleFilter = "All";
                break;

            case "Auditorium":
                settings.EnabledModules = All
                    .Where(m => m.Group == "Auditorium")
                    .Select(m => m.Key)
                    .ToList();
                settings.RoleFilter = "All";
                break;

            case "Essential":
                var ess = new HashSet<AppModuleId>
                {
                    AppModuleId.Presentation,
                    AppModuleId.BellSchedule,
                    AppModuleId.Timetable,
                    AppModuleId.ExamSeating,
                    AppModuleId.Petition
                };
                settings.EnabledModules = All
                    .Where(m => ess.Contains(m.Id))
                    .Select(m => m.Key)
                    .ToList();
                settings.RoleFilter = "All";
                break;

            default: // "All"
                settings.EnabledModules = All.Select(m => m.Key).ToList();
                settings.RoleFilter = "All";
                break;
        }
    }
}
