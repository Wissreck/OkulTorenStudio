using System.Text.Json;
using System.Text.RegularExpressions;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.Petition;

public class PetitionTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "Yeni Dilekçe";
    public string InstitutionHeader { get; set; } = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜNE";
    public string BodyTemplate { get; set; } =
        "{{TARIH}}\n\n" +
        "Okulunuzda {{UNVAN_SINIF}} olarak görev yapmakta / öğrenim görmekteyim. " +
        "{{KONU_ACIKLAMA}} hususunda gereğinin yapılmasını arz ederim.\n\n" +
        "Ad Soyad: {{AD_SOYAD}}\nT.C. Kimlik / No: {{KIMLIK_NO}}\nTelefon: {{TELEFON}}";

    public List<string> ExtractPlaceholders()
    {
        var combined = InstitutionHeader + "\n" + BodyTemplate;
        var matches = Regex.Matches(combined, @"\{\{([A-Za-z0-9_ÇĞİÖŞÜçğıöşü]+)\}\}");
        return matches.Select(m => m.Groups[1].Value).Distinct().ToList();
    }

    public (string Header, string Body) RenderParts(Dictionary<string, string> values)
    {
        string Replace(string text) => Regex.Replace(text, @"\{\{([A-Za-z0-9_ÇĞİÖŞÜçğıöşü]+)\}\}", m =>
        {
            var key = m.Groups[1].Value;
            return values.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : $"[{key}]";
        });

        return (Replace(InstitutionHeader), Replace(BodyTemplate));
    }

    public string Render(Dictionary<string, string> values)
    {
        var (hdr, body) = RenderParts(values);
        return hdr + "\n\n" + body;
    }
}

public static class PetitionStore
{
    public static List<PetitionTemplate> CreateBuiltInTemplates() => new()
    {
        new PetitionTemplate
        {
            Id = "mazeret-izni",
            Name = "Öğretmen Mazeret İzni Dilekçesi",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            BodyTemplate =
                "Tarih: {{TARIH}}\n\n" +
                "Okulunuzda {{BRANS}} öğretmeni olarak görev yapmaktayım. {{MAZERET}} sebebiyle {{BASLANGIC_TARIHI}} - {{BITIS_TARIHI}} tarihleri arasında {{GUN_SAYISI}} gün mazeret izni kullanmak istiyorum.\n\n" +
                "Gereğini bilgilerinize arz ederim.\n\n" +
                "Ad Soyad: {{AD_SOYAD}}\nT.C. Kimlik No: {{TC_NO}}\nTelefon: {{TELEFON}}"
        },
        new PetitionTemplate
        {
            Id = "veli-izin",
            Name = "Veli İzin / Gezi Muvafakatnamesi",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            BodyTemplate =
                "Tarih: {{TARIH}}\n\n" +
                "Velisi bulunduğum {{SINIF}} sınıfı {{OGRENCI_NO}} numaralı öğrenciniz {{OGRENCI_AD_SOYAD}}'ın {{ETKINLIK_TARIHI}} tarihinde düzenlenecek {{ETKINLIK_ADI}} etkinliğine katılmasına muvafakat ediyorum.\n\n" +
                "Veli Ad Soyad: {{VELI_AD_SOYAD}}\nTelefon: {{TELEFON}}\nİmza:"
        },
        new PetitionTemplate
        {
            Id = "ogrenci-belgesi",
            Name = "Öğrenci Belgesi Talep Dilekçesi",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            BodyTemplate =
                "Tarih: {{TARIH}}\n\n" +
                "Okulunuz {{SINIF}} sınıfı {{OGRENCI_NO}} numaralı öğrencisi {{OGRENCI_AD_SOYAD}} için {{TALEP_NEDENI}} amacıyla kullanılmak üzere onaylı öğrenci belgesi verilmesini arz ederim.\n\n" +
                "Ad Soyad: {{BASVURAN_AD_SOYAD}}\nTelefon: {{TELEFON}}"
        },
        new PetitionTemplate
        {
            Id = "resmi-ust-yazi",
            Name = "Resmî Üst Yazı (İlçe MEM / Kurumlara)",
            InstitutionHeader = "T.C.\n{{ILCE}} KAYMAKAMLIĞI\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            BodyTemplate =
                "Sayı: {{SAYI_NO}}\nKonu: {{KONU}}\nTarih: {{TARIH}}\n\n" +
                "{{ALICI_MAKAM}}\n\n" +
                "{{YAZI_METNI}}\n\n" +
                "Bilgilerinize arz / rica ederim.\n\n" +
                "{{MUDUR_ADI}}\nOkul Müdürü"
        },
        new PetitionTemplate
        {
            Id = "toplanti-tutanagi",
            Name = "Kurul / Zümre / Olay Tutanağı",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            BodyTemplate =
                "TUTANAK\nTarih / Saat: {{TARIH}} — {{SAAT}}\nYer: {{YER}}\n\n" +
                "Konu: {{KONU}}\n\n" +
                "{{TUTANAK_METNI}}\n\n" +
                "İşbu tutanak tarafımızca okunarak imza altına alınmıştır.\n\n" +
                "Başkan / İlgili 1: {{IMZA_1}}        Üye / İlgili 2: {{IMZA_2}}"
        },
        new PetitionTemplate
        {
            Id = "gorevlendirme",
            Name = "Öğretmen / Personel Görevlendirme Yazısı",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            BodyTemplate =
                "Sayın {{GOREVLI_AD_SOYAD}} ({{BRANS_UNVAN}})\nTarih: {{TARIH}}\n\n" +
                "Okulumuzda {{ETKINLIK_TARIHI}} tarihinde gerçekleştirilecek {{GOREV_KONUSU}} kapsamında {{GOREV_TANIMI}} görevi tarafınıza tevdi edilmiştir.\n\n" +
                "Bilgilerinizi ve gereğini rica ederim.\n\n" +
                "{{MUDUR_ADI}}\nOkul Müdürü"
        },
        new PetitionTemplate
        {
            Id = "veli-toplanti-daveti",
            Name = "Veli Toplantısı Davetiyesi",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜ",
            BodyTemplate =
                "Sayın Veli,\nTarih: {{TARIH}}\n\n" +
                "{{EGITIM_YILI}} Eğitim-Öğretim Yılı {{SINIF}} sınıfı öğrencilerinin akademik ve sosyal gelişimlerini değerlendirmek amacıyla {{TOPLANTI_TARIHI}} günü saat {{TOPLANTI_SAATI}}'da {{TOPLANTI_YERI}}'nde Veli Toplantısı düzenlenecektir.\n\n" +
                "Katılımınız öğrencimizin başarısı açısından büyük önem taşımaktadır.\n\n" +
                "Sınıf Rehber Öğretmeni: {{OGRETMEN_ADI}}\n{{MUDUR_ADI}} — Okul Müdürü"
        },
        new PetitionTemplate
        {
            Id = "salon-tahsis",
            Name = "Konferans Salonu / Tören Kullanım Talebi",
            InstitutionHeader = "{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            BodyTemplate =
                "Tarih: {{TARIH}}\n\n" +
                "{{KULUP_ZUMRE}} olarak {{ETKINLIK_TARIHI}} tarihinde {{BASLANGIC_SAATI}} - {{BITIS_SAATI}} saatleri arasında düzenlenecek {{ETKINLIK_ADI}} programı için okulumuz Konferans Salonu'nun ses ve projeksiyon sistemi ile birlikte tahsis edilmesini arz ederim.\n\n" +
                "Sorumlu Öğretmen: {{AD_SOYAD}}\nTelefon: {{TELEFON}}"
        },
        new PetitionTemplate
        {
            Id = "saglik-izin-bildirimi",
            Name = "Hastalık Raporu / Sevk Bildirim Dilekçesi",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} MÜDÜRLÜĞÜNE",
            BodyTemplate =
                "Tarih: {{TARIH}}\n\n" +
                "Okulunuzda {{BRANS}} öğretmeni olarak görev yapmaktayım. {{SAGLIK_KURUMU}} tarafından tarafıma {{BASLANGIC_TARIHI}} tarihinden itibaren {{GUN_SAYISI}} gün istirahat raporu düzenlenmiştir.\n\n" +
                "Rapor örneği ekte sunulmuş olup gereğinin yapılmasını arz ederim.\n\n" +
                "Ad Soyad: {{AD_SOYAD}}\nT.C. Kimlik No: {{TC_NO}}"
        },
        new PetitionTemplate
        {
            Id = "rehberlik-gorusme",
            Name = "Öğrenci / Veli Rehberlik Görüşme Tutanağı",
            InstitutionHeader = "T.C.\n{{OKUL_ADI}} REHBERLİK SERVİSİ",
            BodyTemplate =
                "Görüşme Tarihi: {{TARIH}}\nÖğrenci: {{SINIF}} / {{OGRENCI_NO}} — {{OGRENCI_AD_SOYAD}}\nVeli: {{VELI_AD_SOYAD}} ({{TELEFON}})\n\n" +
                "Görüşme Konusu ve Değerlendirme:\n{{GORUSME_NOTU}}\n\n" +
                "Alınan Kararlar:\n{{KARARLAR}}\n\n" +
                "Veli İmza:                        Rehber Öğretmen: {{REHBER_OGRETMEN}}"
        }
    };

    private static string StorePath => Path.Combine(ProjectSerializer.GetAppDataDirectory(), "petitions.json");

    public static List<PetitionTemplate> LoadAll()
    {
        try
        {
            if (File.Exists(StorePath))
            {
                var list = JsonSerializer.Deserialize<List<PetitionTemplate>>(File.ReadAllText(StorePath), StudioJsonOptions.Default);
                if (list is not null && list.Count > 0) return list;
            }
        }
        catch { }
        return CreateBuiltInTemplates();
    }

    public static int MergeBuiltInTemplates(List<PetitionTemplate> existing)
    {
        int added = 0;
        var ids = new HashSet<string>(existing.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var tpl in CreateBuiltInTemplates())
        {
            if (ids.Add(tpl.Id))
            {
                existing.Add(tpl);
                added++;
            }
        }
        return added;
    }

    public static void SaveAll(List<PetitionTemplate> templates)
    {
        try
        {
            AppStoragePaths.WriteJsonAtomic(StorePath, templates);
        }
        catch { }
    }
}
