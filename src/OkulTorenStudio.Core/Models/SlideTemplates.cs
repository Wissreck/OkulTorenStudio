using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.Core.Models;

public record SlideTemplateInfo(string Id, string Name, string Description);

public static class SlideTemplateLibrary
{
    public static IReadOnlyList<SlideTemplateInfo> GetAvailableTemplates() => new List<SlideTemplateInfo>
    {
        new("29_ekim", "29 Ekim Cumhuriyet Bayramı", "Ay-yıldız kırmızı kapak ve törensel program akışı tablosu (2 slayt)"),
        new("10_kasim", "10 Kasım Atatürk'ü Anma", "Koyu anma kapağı, altın şerit/rozet ve Saygı Duruşu slaydı (2 slayt)"),
        new("23_nisan", "23 Nisan Ulusal Egemenlik ve Çocuk Bayramı", "Canlı mavi/kehribar çocuk şenliği kapağı ve etkinlik çizelgesi (2 slayt)"),
        new("19_mayis", "19 Mayıs Gençlik ve Spor Bayramı", "Lacivert/kırmızı gençlik şenliği kapağı ve tören akışı (2 slayt)"),
        new("veli_toplanti", "Veli Toplantısı / Okul Duyuru Afişi", "Gündem tablosu ve tarih/yer bilgisi içeren tek sayfa duyuru afişi"),
        new("karne_basari", "Başarı / Tebrik Kartı", "Rozet, kurdele ve müdür tebrik metni içeren kutlama kartı")
    };

    public static List<SlideData> BuildTemplate(string templateId, PagePreset preset, SchoolProfile? profile = null)
    {
        var (w, h) = PagePresetHelper.GetDimensions(preset);
        double fs = Math.Clamp(Math.Min(w, h) / 1080.0, 0.72, 1.35);

        string schoolName = profile is { IsConfigured: true }
            ? profile.SchoolName
            : "T.C. OKUL MÜDÜRLÜĞÜ";
        string year = string.IsNullOrWhiteSpace(profile?.AcademicYear)
            ? SchoolProfile.GetDefaultAcademicYear()
            : profile.AcademicYear;
        string signLine = !string.IsNullOrWhiteSpace(profile?.PrincipalName)
            ? $"{profile.PrincipalName}  •  {(string.IsNullOrWhiteSpace(profile.PrincipalTitle) ? "Okul Müdürü" : profile.PrincipalTitle)}"
            : "Okul İdaresi ve Tören Komisyonu";

        double Fs(double basePt) => Math.Round(Math.Clamp(basePt * fs, 14, 150));

        SlideData MakeSlide(string title, BackgroundFillMode mode, string c1, string c2, double angle = 135) => new()
        {
            Title = title,
            Width = w,
            Height = h,
            Background = new BackgroundStyle
            {
                Mode = mode,
                PrimaryColor = c1,
                SecondaryColor = c2,
                GradientAngle = angle
            }
        };

        switch ((templateId ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "10_kasim":
            {
                var s1 = MakeSlide("10 Kasım Anma Kapağı", BackgroundFillMode.LinearGradient, "#090D16", "#1F2937", 135);
                s1.SpeakerNotes = "Saat 09:05'te 2 dakikalık Saygı Duruşu ve akabinde İstiklal Marşı.";
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Üst Rozet",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BadgeRosette,
                    X = w * 0.44, Y = h * 0.08, Width = Math.Min(w, h) * 0.14, Height = Math.Min(w, h) * 0.14,
                    FillColor = "#B45309", StrokeColor = "#FCD34D", StrokeWidth = 4, ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Ana Başlık",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.27, Width = w * 0.84, Height = h * 0.16,
                    Text = "10 KASIM\nATATÜRK'Ü ANMA GÜNÜ",
                    FontSize = Fs(58), Bold = true, TextColor = "#F8FAFC", TextAlignment = "Center", ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Altın Çizgi",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.Line,
                    X = w * 0.25, Y = h * 0.48, Width = w * 0.50, Height = h * 0.04,
                    StrokeColor = "#F59E0B", StrokeWidth = 6, ZIndex = 3
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Söz / Alt Başlık",
                    Type = ElementType.Text,
                    X = w * 0.12, Y = h * 0.56, Width = w * 0.76, Height = h * 0.16,
                    Text = "“Benim naçiz vücudum elbet bir gün toprak olacaktır;\nfakat Türkiye Cumhuriyeti ilelebet payidar kalacaktır.”",
                    FontSize = Fs(28), Italic = true, TextColor = "#CBD5E1", TextAlignment = "Center", ZIndex = 4
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Okul Bilgisi",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.80, Width = w * 0.80, Height = h * 0.10,
                    Text = $"{schoolName}  •  {year}",
                    FontSize = Fs(24), Bold = true, TextColor = "#FCD34D", TextAlignment = "Center", ZIndex = 5
                });

                var s2 = MakeSlide("Saygı Duruşu ve Program", BackgroundFillMode.LinearGradient, "#111827", "#0F172A", 180);
                s2.SpeakerNotes = "Sunucu saygı duruşu anonsunu yapar, siren/ti işareti ile birlikte 2 dakika beklenir.";
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Anma Akışı Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.08, Width = w * 0.84, Height = h * 0.12,
                    Text = "SAYGI DURUŞU VE ANMA PROGRAMI",
                    FontSize = Fs(42), Bold = true, TextColor = "#FCD34D", TextAlignment = "Center", ZIndex = 1
                });
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Anma Programı Tablosu",
                    Type = ElementType.Table,
                    X = w * 0.08, Y = h * 0.24, Width = w * 0.84, Height = h * 0.62,
                    FillColor = "#92400E", StrokeColor = "#475569", StrokeWidth = 2,
                    FontSize = Fs(22), ZIndex = 2,
                    TableCells = new List<List<string>>
                    {
                        new() { "Saat", "Etkinlik", "Görevli" },
                        new() { "09:05", "Saygı Duruşu ve İstiklal Marşı", "Tüm Okul" },
                        new() { "09:10", "Günün Anlam ve Önemi Konuşması", "Tarih Zümresi" },
                        new() { "09:20", "Atatürk Oratoryosu ve Şiirler", "Öğrenci Korosu" }
                    }
                });
                return new List<SlideData> { s1, s2 };
            }

            case "23_nisan":
            {
                var s1 = MakeSlide("23 Nisan Bayram Kapağı", BackgroundFillMode.LinearGradient, "#0284C7", "#1D4ED8", 135);
                s1.SpeakerNotes = "23 Nisan Ulusal Egemenlik ve Çocuk Bayramı açılış slaydı.";
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Yıldız Süsleme Sol",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.Star,
                    X = w * 0.08, Y = h * 0.10, Width = Math.Min(w, h) * 0.12, Height = Math.Min(w, h) * 0.12,
                    FillColor = "#FBBF24", StrokeColor = "#FEF3C7", StrokeWidth = 3, ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Yıldız Süsleme Sağ",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.Star,
                    X = w * 0.80, Y = h * 0.10, Width = Math.Min(w, h) * 0.12, Height = Math.Min(w, h) * 0.12,
                    FillColor = "#FBBF24", StrokeColor = "#FEF3C7", StrokeWidth = 3, ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Kurdele Başlık",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BannerRibbon,
                    X = w * 0.12, Y = h * 0.14, Width = w * 0.76, Height = h * 0.12,
                    FillColor = "#F59E0B", StrokeColor = "#FEF3C7", StrokeWidth = 3,
                    Text = "EGEMENLİK KAYITSIZ ŞARTSIZ MİLLETİNDİR",
                    FontSize = Fs(22), Bold = true, TextColor = "#0F172A", TextAlignment = "Center", ZIndex = 3
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Bayram Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.34, Width = w * 0.84, Height = h * 0.24,
                    Text = "23 NİSAN\nULUSAL EGEMENLİK VE ÇOCUK BAYRAMI",
                    FontSize = Fs(52), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 4
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Okul Alt Bilgisi",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.74, Width = w * 0.80, Height = h * 0.12,
                    Text = $"{schoolName}  •  Kutlama Programı ({year})",
                    FontSize = Fs(24), Bold = true, TextColor = "#E0F2FE", TextAlignment = "Center", ZIndex = 5
                });

                var s2 = MakeSlide("Etkinlik Çizelgesi", BackgroundFillMode.Solid, "#F8FAFC", "#E2E8F0");
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Etkinlik Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.07, Y = h * 0.07, Width = w * 0.86, Height = h * 0.11,
                    Text = "23 NİSAN KUTLAMA ETKİNLİKLERİ",
                    FontSize = Fs(40), Bold = true, TextColor = "#1D4ED8", TextAlignment = "Center", ZIndex = 1
                });
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Etkinlik Tablosu",
                    Type = ElementType.Table,
                    X = w * 0.07, Y = h * 0.22, Width = w * 0.86, Height = h * 0.66,
                    FillColor = "#0284C7", StrokeColor = "#CBD5E1", StrokeWidth = 2,
                    FontSize = Fs(22), ZIndex = 2,
                    TableCells = new List<List<string>>
                    {
                        new() { "Bölüm", "Gösteri / Etkinlik", "Hazırlayan Sınıf" },
                        new() { "1", "Saygı Duruşu, İstiklal Marşı ve Açılış", "Tören Komisyonu" },
                        new() { "2", "Şiirler ve Çocuk Korosu", "5-A ve 6-B Sınıfları" },
                        new() { "3", "Halk Oyunları ve Ritim Gösterisi", "Müzik & Beden Eğt." }
                    }
                });
                return new List<SlideData> { s1, s2 };
            }

            case "19_mayis":
            {
                var s1 = MakeSlide("19 Mayıs Kapak", BackgroundFillMode.LinearGradient, "#0F172A", "#991B1B", 135);
                s1.SpeakerNotes = "19 Mayıs Atatürk'ü Anma, Gençlik ve Spor Bayramı açılış slaydı.";
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Kurdele",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BannerRibbon,
                    X = w * 0.16, Y = h * 0.12, Width = w * 0.68, Height = h * 0.11,
                    FillColor = "#DC2626", StrokeColor = "#FCA5A5", StrokeWidth = 3,
                    Text = "GENÇLİK GELECEKTİR • 1919",
                    FontSize = Fs(24), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Ana Başlık",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.32, Width = w * 0.84, Height = h * 0.24,
                    Text = "19 MAYIS\nATATÜRK'Ü ANMA, GENÇLİK VE SPOR BAYRAMI",
                    FontSize = Fs(50), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Okul",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.72, Width = w * 0.80, Height = h * 0.12,
                    Text = $"{schoolName}  •  {year}",
                    FontSize = Fs(24), Bold = true, TextColor = "#FDE68A", TextAlignment = "Center", ZIndex = 3
                });

                var s2 = MakeSlide("Gençlik Programı", BackgroundFillMode.Solid, "#F8FAFC", "#E2E8F0");
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Akış Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.07, Width = w * 0.84, Height = h * 0.11,
                    Text = "19 MAYIS TÖREN AKIŞI",
                    FontSize = Fs(40), Bold = true, TextColor = "#991B1B", TextAlignment = "Center", ZIndex = 1
                });
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Akış Tablosu",
                    Type = ElementType.Table,
                    X = w * 0.08, Y = h * 0.22, Width = w * 0.84, Height = h * 0.65,
                    FillColor = "#991B1B", StrokeColor = "#CBD5E1", StrokeWidth = 2,
                    FontSize = Fs(22), ZIndex = 2,
                    TableCells = new List<List<string>>
                    {
                        new() { "Sıra", "Program Maddesi", "Sorumlu" },
                        new() { "1", "Saygı Duruşu ve İstiklal Marşı", "Bando / Müzik Zümresi" },
                        new() { "2", "Gençliğe Hitabe ve Gençliğin Ata'ya Cevabı", "Öğrenci Temsilcileri" },
                        new() { "3", "Spor ve Halk Oyunları Gösterisi", "Beden Eğitimi Zümresi" }
                    }
                });
                return new List<SlideData> { s1, s2 };
            }

            case "veli_toplanti":
            {
                var s1 = MakeSlide("Veli Toplantısı Duyurusu", BackgroundFillMode.Solid, "#F8FAFC", "#E2E8F0");
                s1.SpeakerNotes = "Veli toplantısı salon yönlendirme ve gündem bilgilendirmesi.";
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Üst Kurdele",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BannerRibbon,
                    X = w * 0.08, Y = h * 0.06, Width = w * 0.84, Height = h * 0.11,
                    FillColor = "#1E3A8A", StrokeColor = "#93C5FD", StrokeWidth = 2,
                    Text = schoolName.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")),
                    FontSize = Fs(24), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Duyuru Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.20, Width = w * 0.84, Height = h * 0.14,
                    Text = "VELİ TOPLANTISI BİLGİLENDİRME VE GÜNDEM",
                    FontSize = Fs(38), Bold = true, TextColor = "#0F172A", TextAlignment = "Center", Underline = true, ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Gündem Tablosu",
                    Type = ElementType.Table,
                    X = w * 0.08, Y = h * 0.37, Width = w * 0.84, Height = h * 0.44,
                    FillColor = "#1D4ED8", StrokeColor = "#CBD5E1", StrokeWidth = 2,
                    FontSize = Fs(22), ZIndex = 3,
                    TableCells = new List<List<string>>
                    {
                        new() { "Saat", "Toplantı Gündem Maddesi", "Yer" },
                        new() { "10:00", "Açılış, Eğitim-Öğretim Yılı Hedefleri", "Konferans Salonu" },
                        new() { "10:30", "Devamsızlık, Sınav ve Başarı Değerlendirmesi", "Sınıf Derslikleri" },
                        new() { "11:15", "Sınıf Rehber Öğretmenleri ile Bireysel Görüşme", "Sınıf Derslikleri" }
                    }
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "İmza / Alt Bilgi",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.85, Width = w * 0.84, Height = h * 0.09,
                    Text = $"{signLine}  •  Katılımınız için teşekkür ederiz.",
                    FontSize = Fs(20), Bold = true, TextColor = "#475569", TextAlignment = "Center", ZIndex = 4
                });
                return new List<SlideData> { s1 };
            }

            case "karne_basari":
            {
                var s1 = MakeSlide("Başarı / Tebrik Kartı", BackgroundFillMode.LinearGradient, "#EFF6FF", "#DBEAFE", 145);
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Başarı Rozeti",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BadgeRosette,
                    X = w * 0.43, Y = h * 0.07, Width = Math.Min(w, h) * 0.16, Height = Math.Min(w, h) * 0.16,
                    FillColor = "#D97706", StrokeColor = "#FDE68A", StrokeWidth = 4, ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Tebrik Kurdelesi",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BannerRibbon,
                    X = w * 0.16, Y = h * 0.27, Width = w * 0.68, Height = h * 0.11,
                    FillColor = "#1D4ED8", StrokeColor = "#93C5FD", StrokeWidth = 3,
                    Text = "ÜSTÜN BAŞARI VE TEBRİK BELGESİ",
                    FontSize = Fs(26), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Tebrik Metni",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.44, Width = w * 0.80, Height = h * 0.26,
                    Text = "Akademik, sosyal ve sportif alandaki özverili çalışmalarınızdan\ndolayı sizi tebrik eder, başarılarınızın devamını dileriz.",
                    FontSize = Fs(30), Bold = true, TextColor = "#0F172A", TextAlignment = "Center", ZIndex = 3
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Okul / Müdür",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.78, Width = w * 0.80, Height = h * 0.12,
                    Text = $"{schoolName}\n{signLine}",
                    FontSize = Fs(22), Bold = true, TextColor = "#1E3A8A", TextAlignment = "Center", ZIndex = 4
                });
                return new List<SlideData> { s1 };
            }

            default: // "29_ekim"
            {
                var s1 = MakeSlide("29 Ekim Cumhuriyet Kapağı", BackgroundFillMode.LinearGradient, "#991B1B", "#DC2626", 135);
                s1.SpeakerNotes = "29 Ekim Cumhuriyet Bayramı açılış töreni sunumu.";
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Yıldız Amblem",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.Star,
                    X = w * 0.44, Y = h * 0.08, Width = Math.Min(w, h) * 0.14, Height = Math.Min(w, h) * 0.14,
                    FillColor = "#FFFFFF", StrokeColor = "#FEE2E2", StrokeWidth = 3, ZIndex = 1
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Kurdele",
                    Type = ElementType.Shape,
                    ShapeKind = ShapeKind.BannerRibbon,
                    X = w * 0.16, Y = h * 0.25, Width = w * 0.68, Height = h * 0.10,
                    FillColor = "#F8FAFC", StrokeColor = "#FECACA", StrokeWidth = 3,
                    Text = "YAŞASIN CUMHURİYET",
                    FontSize = Fs(24), Bold = true, TextColor = "#991B1B", TextAlignment = "Center", ZIndex = 2
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Cumhuriyet Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.08, Y = h * 0.40, Width = w * 0.84, Height = h * 0.24,
                    Text = "29 EKİM\nCUMHURİYET BAYRAMI",
                    FontSize = Fs(60), Bold = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 3
                });
                s1.Elements.Add(new CanvasElementData
                {
                    Name = "Okul Alt Başlık",
                    Type = ElementType.Text,
                    X = w * 0.10, Y = h * 0.74, Width = w * 0.80, Height = h * 0.12,
                    Text = $"{schoolName}  •  {year} Kutlama Töreni",
                    FontSize = Fs(24), Bold = true, TextColor = "#FEF3C7", TextAlignment = "Center", ZIndex = 4
                });

                var s2 = MakeSlide("Tören Akışı", BackgroundFillMode.Solid, "#F8FAFC", "#E2E8F0");
                s2.SpeakerNotes = "Protokol konuşması ve öğrenci korosu sıralaması.";
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Program Başlığı",
                    Type = ElementType.Text,
                    X = w * 0.07, Y = h * 0.07, Width = w * 0.86, Height = h * 0.11,
                    Text = "29 EKİM CUMHURİYET BAYRAMI TÖREN AKIŞI",
                    FontSize = Fs(38), Bold = true, TextColor = "#991B1B", TextAlignment = "Center", ZIndex = 1
                });
                s2.Elements.Add(new CanvasElementData
                {
                    Name = "Program Tablosu",
                    Type = ElementType.Table,
                    X = w * 0.07, Y = h * 0.22, Width = w * 0.86, Height = h * 0.65,
                    FillColor = "#991B1B", StrokeColor = "#CBD5E1", StrokeWidth = 2,
                    FontSize = Fs(22), ZIndex = 2,
                    TableCells = new List<List<string>>
                    {
                        new() { "Sıra", "Etkinlik", "Görevli" },
                        new() { "1", "Saygı Duruşu ve İstiklal Marşı", "Tüm Okul" },
                        new() { "2", "Günün Anlam ve Önemi Konuşması", signLine },
                        new() { "3", "Cumhuriyet Şiirleri, Oratoryo ve Koro", "Edebiyat & Müzik Zümresi" }
                    }
                });
                return new List<SlideData> { s1, s2 };
            }
        }
    }
}
