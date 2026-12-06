using System.Text.Json;
using System.Text.RegularExpressions;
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

    public string Render(Dictionary<string, string> values)
    {
        string Replace(string text) => Regex.Replace(text, @"\{\{([A-Za-z0-9_ÇĞİÖŞÜçğıöşü]+)\}\}", m =>
        {
            var key = m.Groups[1].Value;
            return values.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : $"[{key}]";
        });

        return Replace(InstitutionHeader) + "\n\n" + Replace(BodyTemplate);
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

    public static void SaveAll(List<PetitionTemplate> templates)
    {
        try
        {
            File.WriteAllText(StorePath, JsonSerializer.Serialize(templates, StudioJsonOptions.Default));
        }
        catch { }
    }
}
