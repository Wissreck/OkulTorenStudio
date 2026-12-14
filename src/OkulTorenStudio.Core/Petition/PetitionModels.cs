using System.Globalization;
using System.Text.RegularExpressions;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.Core.Petition;

public record RenderedPetitionDocument(
    string DocumentTitle,
    string InstitutionHeader,
    string SubjectLine,
    string DateLine,
    string BodyText,
    string SignerName,
    string SignerTitle,
    string FooterLeftText);

public class PetitionTemplate
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Resmi Yazı";
    public string InstitutionHeader { get; set; } = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE";
    public string SubjectTemplate { get; set; } = string.Empty;
    public string DateTemplate { get; set; } = "{{TARIH}}";
    public string BodyTemplate { get; set; } = string.Empty;
    public string SignerNameTemplate { get; set; } = "{{AD_SOYAD}}";
    public string SignerTitleTemplate { get; set; } = string.Empty;
    public string FooterLeftTemplate { get; set; } = string.Empty;
    public bool ShowSchoolLogo { get; set; } = true;

    public List<string> ExtractPlaceholders()
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string[] sources =
        {
            InstitutionHeader,
            SubjectTemplate,
            DateTemplate,
            BodyTemplate,
            SignerNameTemplate,
            SignerTitleTemplate,
            FooterLeftTemplate
        };

        foreach (var src in sources)
        {
            if (string.IsNullOrEmpty(src)) continue;
            foreach (Match m in Regex.Matches(src, @"\{\{([A-Z0-9_ÇĞİÖŞÜ]+)\}\}"))
            {
                var key = m.Groups[1].Value;
                if (seen.Add(key)) list.Add(key);
            }
        }
        return list;
    }

    public RenderedPetitionDocument RenderStructured(Dictionary<string, string> values)
    {
        var lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in values)
            lookup[kv.Key] = kv.Value ?? string.Empty;

        string ReplaceKeys(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            return Regex.Replace(input, @"\{\{([A-Z0-9_ÇĞİÖŞÜ]+)\}\}", m =>
            {
                var key = m.Groups[1].Value;
                if (lookup.TryGetValue(key, out var val))
                {
                    if (string.Equals(key, "TARIH", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(val))
                        return DateTime.Now.ToString("dd.MM.yyyy");
                    return val;
                }
                if (string.Equals(key, "TARIH", StringComparison.OrdinalIgnoreCase))
                    return DateTime.Now.ToString("dd.MM.yyyy");
                return m.Value;
            });
        }

        return new RenderedPetitionDocument(
            DocumentTitle: Name,
            InstitutionHeader: ReplaceKeys(InstitutionHeader).Trim(),
            SubjectLine: ReplaceKeys(SubjectTemplate).Trim(),
            DateLine: ReplaceKeys(DateTemplate).Trim(),
            BodyText: ReplaceKeys(BodyTemplate).Trim(),
            SignerName: ReplaceKeys(SignerNameTemplate).Trim(),
            SignerTitle: ReplaceKeys(SignerTitleTemplate).Trim(),
            FooterLeftText: ReplaceKeys(FooterLeftTemplate).Trim());
    }

    public (string Header, string Body) RenderParts(Dictionary<string, string> values)
    {
        var doc = RenderStructured(values);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(doc.SubjectLine))
            parts.Add(doc.SubjectLine);
        if (!string.IsNullOrWhiteSpace(doc.BodyText))
            parts.Add(doc.BodyText);

        var sigBlock = new List<string>();
        if (!string.IsNullOrWhiteSpace(doc.DateLine)) sigBlock.Add(doc.DateLine);
        if (!string.IsNullOrWhiteSpace(doc.SignerName)) sigBlock.Add(doc.SignerName);
        if (!string.IsNullOrWhiteSpace(doc.SignerTitle)) sigBlock.Add(doc.SignerTitle);
        if (sigBlock.Count > 0) parts.Add(string.Join("\n", sigBlock));

        if (!string.IsNullOrWhiteSpace(doc.FooterLeftText))
            parts.Add(doc.FooterLeftText);

        return (doc.InstitutionHeader, string.Join("\n\n", parts));
    }

    public string Render(Dictionary<string, string> values)
    {
        var (hdr, body) = RenderParts(values);
        return string.IsNullOrWhiteSpace(hdr) ? body : $"{hdr}\n\n{body}";
    }
}

public static class PetitionStore
{
    public static string GetStorePath(string? dataDir = null)
    {
        var dir = string.IsNullOrWhiteSpace(dataDir) ? AppStoragePaths.GetDataDirectory() : Path.GetFullPath(dataDir);
        return Path.Combine(dir, "petitions.json");
    }

    public static List<PetitionTemplate> CreateBuiltInTemplates() => new()
    {
        new PetitionTemplate
        {
            Id = "mazeret-izni",
            Name = "Personel Mazeret İzni Dilekçesi",
            Category = "Personel / İzin",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE\n{{ILCE}} / {{IL}}",
            SubjectTemplate = "Mazeret İzni Talebi",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Kurumunuzda {{BRANS}} öğretmeni / personeli olarak görev yapmaktayım.\n\n" +
                "{{MAZERET_SEBEBI}} sebebiyle {{BASLANGIC_TARIHI}} - {{BITIS_TARIHI}} tarihleri arasında {{GUN_SAYISI}} gün süreyle mazeret izni kullanmak istiyorum.\n\n" +
                "Gereğini bilgilerinize arz ederim.",
            SignerNameTemplate = "{{AD_SOYAD}}",
            SignerTitleTemplate = "{{BRANS}} Öğretmeni",
            FooterLeftTemplate = "T.C. Kimlik No: {{TC_NO}}\nTelefon: {{TELEFON}}\nAdres: {{ADRES}}"
        },
        new PetitionTemplate
        {
            Id = "veli-izin",
            Name = "Veli Etkinlik / Gezi Muvafakatnamesi",
            Category = "Veli / Öğrenci",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE\n{{ILCE}} / {{IL}}",
            SubjectTemplate = "Veli Etkinlik ve Gezi İzin Muvafakatnamesi",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Okulunuz {{SINIF}} sınıfı {{OGRENCI_NO}} numaralı öğrencisi {{OGRENCI_AD}}'nin, " +
                "{{ETKINLIK_TARIHI}} tarihinde düzenlenecek \"{{ETKINLIK_ADI}}\" etkinliğine " +
                "katılmasına velisi olarak izin ve onay veriyorum.\n\n" +
                "Etkinlik süresince okul kurallarına uyacağını ve acil durumlarda aşağıdaki iletişim numaramdan ulaşabileceğinizi beyan ederim.",
            SignerNameTemplate = "{{VELI_AD_SOYAD}}",
            SignerTitleTemplate = "Öğrenci Velisi",
            FooterLeftTemplate = "Acil İletişim Tel: {{VELI_TELEFON}}\nÖğrenci: {{OGRENCI_AD}} ({{SINIF}})"
        },
        new PetitionTemplate
        {
            Id = "ogrenci-belgesi",
            Name = "Resmi Öğrenci Durum Belgesi",
            Category = "Öğrenci İşleri",
            InstitutionHeader = "T.C.\n{{IL}} VALİLİĞİ\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            SubjectTemplate = "Öğrenci Belgesi ({{EGITIM_YILI}} Eğitim-Öğretim Yılı)",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Aşağıda kimlik ve okul bilgileri yazılı öğrencinin, {{EGITIM_YILI}} eğitim-öğretim yılında " +
                "{{OKUL_ADI}} bünyesinde öğrenimine aktif olarak devam ettiği tespit edilmiştir.\n\n" +
                "Öğrenci Adı Soyadı : {{OGRENCI_AD}}\n" +
                "T.C. Kimlik No     : {{TC_NO}}\n" +
                "Sınıfı / Okul No   : {{SINIF}} / {{OGRENCI_NO}}\n\n" +
                "İşbu belge ilgilinin talebi üzerine resmi makamlara ibraz edilmek üzere düzenlenmiştir.",
            SignerNameTemplate = "{{MUDUR_ADI}}",
            SignerTitleTemplate = "Okul Müdürü",
            FooterLeftTemplate = "Düzenleyen: {{MUDUR_YARDIMCISI}} (Md. Yrd.)\nTel: {{TELEFON}} • {{WEB}}"
        },
        new PetitionTemplate
        {
            Id = "disiplin-tutanak",
            Name = "Olay Tespit ve Görüşme Tutanağı",
            Category = "Tutanak / İdare",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ\nOLAY TESPİT TUTANAĞI",
            SubjectTemplate = "{{OLAY_TARIHI}} Tarihli Durum Tespit Tutanağı",
            DateTemplate = "{{OLAY_TARIHI}}",
            BodyTemplate =
                "{{OLAY_TARIHI}} tarihinde saat {{OLAY_SAATI}} sıralarında {{OLAY_YERI}} bölgesinde " +
                "aşağıdaki hususlar tespit edilmiştir:\n\n" +
                "{{OLAY_OZETI}}\n\n" +
                "İşbu tutanak tarafımızdan okunarak doğruluğu imza altına alınmıştır.",
            SignerNameTemplate = "{{TANIK_1}}",
            SignerTitleTemplate = "Nöbetçi Öğretmen / Görevli",
            FooterLeftTemplate = "Diğer İmza / Onay: {{MUDUR_YARDIMCISI}}\nTarih / Saat: {{OLAY_TARIHI}} - {{OLAY_SAATI}}"
        },
        new PetitionTemplate
        {
            Id = "komisyon-onayi",
            Name = "Komisyon / Kurul Görevlendirme Oluru",
            Category = "Resmi Yazı / Olur",
            InstitutionHeader = "T.C.\n{{ILCE}} KAYMAKAMLIĞI\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            SubjectTemplate = "{{KOMISYON_ADI}} Görevlendirme Oluru",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "{{EGITIM_YILI}} eğitim-öğretim yılında okulumuzda yürütülecek \"{{KOMISYON_ADI}}\" çalışmalarını planlamak ve " +
                "icra etmek üzere aşağıda isimleri belirtilen öğretmenlerin görevlendirilmesi hususunu olurlarınıza arz ederim.\n\n" +
                "Komisyon Başkanı : {{KOMISYON_BASKANI}}\n" +
                "Komisyon Üyeleri : {{UYELER}}\n\n" +
                "OLUR",
            SignerNameTemplate = "{{MUDUR_ADI}}",
            SignerTitleTemplate = "Okul Müdürü",
            FooterLeftTemplate = "Sayı: E-{{EGITIM_YILI}}/{{BELGE_NO}}\nEk: Görev Dağılım Çizelgesi"
        },
        new PetitionTemplate
        {
            Id = "toren-program-ust-yazi",
            Name = "Tören / Kutlama Programı Üst Yazısı",
            Category = "Tören / Protokol",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            SubjectTemplate = "{{TOREN_ADI}} Kutlama / Anma Programı",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "{{TOREN_TARIHI}} tarihinde saat {{SAAT}} itibarıyla {{SALON}} içerisinde gerçekleştirilecek " +
                "\"{{TOREN_ADI}}\" programına ait tören akış çizelgesi, konuşma sırası ve teknik ses-sahne görevlendirmeleri " +
                "ekte sunulmuştur.\n\n" +
                "Tüm öğretmen ve öğrencilerimize önemle duyurulur.",
            SignerNameTemplate = "{{MUDUR_ADI}}",
            SignerTitleTemplate = "Okul Müdürü",
            FooterLeftTemplate = "Yer: {{SALON}}\nSaat: {{SAAT}}\nKoordinatör: {{KOORDINATOR}}"
        },
        new PetitionTemplate
        {
            Id = "zimmet-teslim",
            Name = "Demirbaş / Cihaz Teslim Tutanağı",
            Category = "Demirbaş / Tutanak",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜ\nDEMİRBAŞ TESLİM TUTANAĞI",
            SubjectTemplate = "{{CIHAZ_ADI}} Teslim / Zimmet Tutanağı",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Aşağıda seri numarası ve teknik özellikleri belirtilen kurum demirbaşı, {{TESLIM_TARIHI}} tarihinde " +
                "eksiksiz, temiz ve çalışır durumda teslim edilmiştir.\n\n" +
                "Ürün / Cihaz Adı : {{CIHAZ_ADI}}\n" +
                "Seri / Demirbaş  : {{SERI_NO}}\n" +
                "Teslim Eden      : {{TESLIM_EDEN}}\n\n" +
                "İşbu teslim tutanağı iki nüsha olarak düzenlenip imza altına alınmıştır.",
            SignerNameTemplate = "{{TESLIM_ALAN}}",
            SignerTitleTemplate = "Teslim Alan Personel",
            FooterLeftTemplate = "Teslim Eden: {{TESLIM_EDEN}}\nTarih: {{TESLIM_TARIHI}}"
        },
        new PetitionTemplate
        {
            Id = "nobet-degisiklik",
            Name = "Öğretmen Nöbet Değişiklik Dilekçesi",
            Category = "Personel / Nöbet",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            SubjectTemplate = "Nöbet Görevi Değişikliği Talebi",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Okulunuz {{BRANS}} öğretmeni olarak görev yapmaktayım. {{MEVCUT_TARIH}} tarihinde {{NOBET_YERI}} bölgesinde " +
                "bulunan nöbet görevimin, {{MAZERET_SEBEBI}} sebebiyle karşılıklı anlaşma çerçevesinde {{DEGISEN_OGRETMEN}} ile " +
                "{{YENI_TARIH}} tarihine değiştirilmesini talep etmekteyiz.\n\n" +
                "Gereğini bilgilerinize arz ederiz.",
            SignerNameTemplate = "{{AD_SOYAD}}",
            SignerTitleTemplate = "{{BRANS}} Öğretmeni",
            FooterLeftTemplate = "Karşılıklı Onay: {{DEGISEN_OGRETMEN}}\nTelefon: {{TELEFON}}"
        },
        new PetitionTemplate
        {
            Id = "gezi-onayi",
            Name = "Okul Gezisi Araç ve İdare Onay Yazısı",
            Category = "Etkinlik / Onay",
            InstitutionHeader = "T.C.\n{{ILCE}} KAYMAKAMLIĞI\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            SubjectTemplate = "{{GEZI_YERI}} Eğitim ve Kültür Gezisi Onayı",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Okulumuz {{KATILIMCI_SINIFLAR}} sınıfı öğrencilerinin sosyal ve kültürel gelişimlerini desteklemek amacıyla " +
                "{{GEZI_TARIHI}} tarihinde {{GEZI_YERI}} istikametine düzenlenecek geziye " +
                "kafile başkanı {{KAFILE_BASKANI}} rehberliğinde {{PLAKA}} plakalı araç ile gidilmesi uygun görülmüştür.\n\n" +
                "Bilgilerinizi ve onayınızı arz ederim.",
            SignerNameTemplate = "{{MUDUR_ADI}}",
            SignerTitleTemplate = "Okul Müdürü",
            FooterLeftTemplate = "Kafile Başkanı: {{KAFILE_BASKANI}}\nAraç Plakası: {{PLAKA}}"
        },
        new PetitionTemplate
        {
            Id = "veli-cagri",
            Name = "Resmi Veli Görüşme Davetiyesi",
            Category = "Veli / Rehberlik",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ\nREHBERLİK VE İDARE SERVİSİ",
            SubjectTemplate = "Veli Görüşme Daveti ({{OGRENCI_AD}})",
            DateTemplate = "{{TARIH}}",
            BodyTemplate =
                "Sayın {{VELI_AD_SOYAD}},\n\n" +
                "Okulumuz {{SINIF}} sınıfı öğrencisi {{OGRENCI_AD}}'nin eğitim-öğretim süreci, akademik gelişimi ve " +
                "devam durumu hakkında birebir görüşme yapmak üzere {{DAVET_TARIHI}} tarihinde saat {{DAVET_SAATI}}'da " +
                "okulumuza teşriflerinizi rica ederiz.",
            SignerNameTemplate = "{{REHBER_OGRETMEN}}",
            SignerTitleTemplate = "Sınıf Rehber Öğretmeni / İdare",
            FooterLeftTemplate = "Okul Tel: {{TELEFON}}\nAdres: {{ADRES}}"
        }
    };

    public static List<PetitionTemplate> LoadAll(string? dataDir = null)
    {
        var path = GetStorePath(dataDir);
        var builtIns = CreateBuiltInTemplates();
        var byId = builtIns.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);

        if (!File.Exists(path))
        {
            SaveAll(builtIns, dataDir);
            return builtIns;
        }

        var loaded = AppStoragePaths.ReadJsonOrDefault<List<PetitionTemplate>>(path, () => new List<PetitionTemplate>());
        if (loaded.Count == 0)
        {
            long existingLen = 0;
            try { existingLen = new FileInfo(path).Length; } catch { }
            if (existingLen == 0)
            {
                SaveAll(builtIns, dataDir);
            }
            return builtIns;
        }

        bool updated = false;
        foreach (var tpl in loaded)
        {
            if (byId.TryGetValue(tpl.Id, out var def))
            {
                if (string.IsNullOrWhiteSpace(tpl.SubjectTemplate) && !string.IsNullOrWhiteSpace(def.SubjectTemplate))
                {
                    tpl.SubjectTemplate = def.SubjectTemplate;
                    tpl.Category = def.Category;
                    tpl.DateTemplate = string.IsNullOrWhiteSpace(tpl.DateTemplate) ? def.DateTemplate : tpl.DateTemplate;
                    tpl.SignerNameTemplate = string.IsNullOrWhiteSpace(tpl.SignerNameTemplate) ? def.SignerNameTemplate : tpl.SignerNameTemplate;
                    tpl.SignerTitleTemplate = string.IsNullOrWhiteSpace(tpl.SignerTitleTemplate) ? def.SignerTitleTemplate : tpl.SignerTitleTemplate;
                    tpl.FooterLeftTemplate = string.IsNullOrWhiteSpace(tpl.FooterLeftTemplate) ? def.FooterLeftTemplate : tpl.FooterLeftTemplate;
                    updated = true;
                }
            }
        }

        if (MergeBuiltInTemplates(loaded) > 0 || updated)
        {
            SaveAll(loaded, dataDir);
        }
        return loaded;
    }

    public static int MergeBuiltInTemplates(List<PetitionTemplate> current)
    {
        var existingIds = current.Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0;
        foreach (var builtIn in CreateBuiltInTemplates())
        {
            if (!existingIds.Contains(builtIn.Id))
            {
                current.Add(builtIn);
                added++;
            }
        }
        return added;
    }

    public static void SaveAll(IReadOnlyList<PetitionTemplate> templates, string? dataDir = null) =>
        AppStoragePaths.WriteJsonAtomic(GetStorePath(dataDir), templates);
}
