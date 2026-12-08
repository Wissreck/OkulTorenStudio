using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.Ceremony;

public enum CeremonyCueType
{
    LogoHold = 0,
    MomentOfSilenceAndAnthem = 1,
    SlideDeck = 2,
    Video = 3,
    Audio = 4,
    Blackout = 5
}

public class CeremonyCue
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Title { get; set; } = "Yeni Tören Öğesi";
    public CeremonyCueType Type { get; set; } = CeremonyCueType.LogoHold;

    // Speaker / Lower-Third (KJ) & Prompter
    public string SpeakerOrKjTitle { get; set; } = string.Empty;
    public string SpeakerOrKjSubtitle { get; set; } = string.Empty;
    public bool AutoShowKj { get; set; } = false;
    public string PrompterNotes { get; set; } = string.Empty;
    public int TargetDurationSeconds { get; set; } = 0;

    // Media (Video / Audio)
    public string MediaPath { get; set; } = string.Empty;
    public bool PlayAudioAsBackground { get; set; } = false;
    public bool LoopMedia { get; set; } = false;

    // Moment of Silence & Anthem
    public int SilenceDurationSeconds { get; set; } = 60;
    public string SilenceAudioPath { get; set; } = string.Empty;
    public string AnthemAudioPath { get; set; } = string.Empty;

    // Logo Hold
    public string HoldHeading { get; set; } = string.Empty;
    public string HoldSubheading { get; set; } = string.Empty;

    // Slide Deck
    public List<SlideData> Slides { get; set; } = new();

    public CeremonyCue Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid().ToString("N")[..10] : Id,
        Title = Title,
        Type = Type,
        SpeakerOrKjTitle = SpeakerOrKjTitle,
        SpeakerOrKjSubtitle = SpeakerOrKjSubtitle,
        AutoShowKj = AutoShowKj,
        PrompterNotes = PrompterNotes,
        TargetDurationSeconds = TargetDurationSeconds,
        MediaPath = MediaPath,
        PlayAudioAsBackground = PlayAudioAsBackground,
        LoopMedia = LoopMedia,
        SilenceDurationSeconds = SilenceDurationSeconds,
        SilenceAudioPath = SilenceAudioPath,
        AnthemAudioPath = AnthemAudioPath,
        HoldHeading = HoldHeading,
        HoldSubheading = HoldSubheading,
        Slides = Slides.Select(s => s.Clone(newId)).ToList()
    };

    public static string GetTypeDisplayName(CeremonyCueType type) => type switch
    {
        CeremonyCueType.LogoHold => "Logo Bekleme",
        CeremonyCueType.MomentOfSilenceAndAnthem => "Saygı Duruşu & İstiklal Marşı",
        CeremonyCueType.SlideDeck => "Slayt / Sunum",
        CeremonyCueType.Video => "Video",
        CeremonyCueType.Audio => "Ses / Fon Müziği",
        CeremonyCueType.Blackout => "Ekran Karartma",
        _ => "Öğe"
    };

    public static string GetTypeShortBadge(CeremonyCueType type) => type switch
    {
        CeremonyCueType.LogoHold => "LOGO",
        CeremonyCueType.MomentOfSilenceAndAnthem => "MARŞ",
        CeremonyCueType.SlideDeck => "SLYT",
        CeremonyCueType.Video => "VİDEO",
        CeremonyCueType.Audio => "SES",
        CeremonyCueType.Blackout => "KARA",
        _ => "ÖĞE"
    };
}

public class CeremonyRundown
{
    public int SchemaVersion { get; set; } = 1;
    public string Title { get; set; } = "Yeni Tören Akışı";
    public string EventDate { get; set; } = DateTime.Now.ToString("dd.MM.yyyy");
    public string DefaultAnthemPath { get; set; } = string.Empty;
    public string DefaultSilenceAudioPath { get; set; } = "sounds/toren_sinyali.wav";
    public string DefaultBackgroundMusicPath { get; set; } = string.Empty;
    public List<CeremonyCue> Cues { get; set; } = new();

    public CeremonyRundown Clone(bool newIds = false) => new()
    {
        SchemaVersion = SchemaVersion,
        Title = Title,
        EventDate = EventDate,
        DefaultAnthemPath = DefaultAnthemPath,
        DefaultSilenceAudioPath = DefaultSilenceAudioPath,
        DefaultBackgroundMusicPath = DefaultBackgroundMusicPath,
        Cues = Cues.Select(c => c.Clone(newIds)).ToList()
    };

    public static CeremonyRundown CreatePreset(string presetKey, SchoolProfile? profile = null)
    {
        var schoolName = string.IsNullOrWhiteSpace(profile?.SchoolName)
            ? "Okul Konferans Salonu"
            : profile!.SchoolName.Trim();
        var principalName = string.IsNullOrWhiteSpace(profile?.PrincipalName)
            ? "Okul Müdürü"
            : profile!.PrincipalName.Trim();
        var principalTitle = string.IsNullOrWhiteSpace(profile?.PrincipalTitle)
            ? "Okul Müdürü"
            : profile!.PrincipalTitle.Trim();

        return presetKey switch
        {
            "resmi_bayram" => new CeremonyRundown
            {
                Title = "Resmî Bayram Tören Akışı",
                Cues = new List<CeremonyCue>
                {
                    new()
                    {
                        Title = "Karşılama ve Yerleşim",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "RESMÎ BAYRAM TÖRENİMİZE HOŞ GELDİNİZ",
                        HoldSubheading = schoolName,
                        PrompterNotes = "Misafirler ve öğrenciler salona yerleşene kadar bekleme ekranı açık tutulur."
                    },
                    new()
                    {
                        Title = "Saygı Duruşu ve İstiklal Marşı",
                        Type = CeremonyCueType.MomentOfSilenceAndAnthem,
                        SilenceDurationSeconds = 60,
                        SilenceAudioPath = "sounds/toren_sinyali.wav",
                        PrompterNotes = "Sunucu: 'Sizleri başta Gazi Mustafa Kemal Atatürk ve aziz şehitlerimiz adına 1 dakikalık saygı duruşuna, ardından İstiklal Marşı'mızı okumaya davet ediyorum.'"
                    },
                    new()
                    {
                        Title = "Okul Müdürü Açılış Konuşması",
                        Type = CeremonyCueType.SlideDeck,
                        SpeakerOrKjTitle = principalName,
                        SpeakerOrKjSubtitle = principalTitle,
                        AutoShowKj = true,
                        PrompterNotes = "Kürsü mikrofonunu açın. KJ alt yazısı otomatik olarak ekrana yansıtılır.",
                        Slides = new List<SlideData>
                        {
                            BuildDeckSlide("Açılış", "Günün Anlam ve Önemi", schoolName, "#0F172A", "#1E3A8A", "#FFFFFF", "#CBD5E1"),
                            BuildDeckSlide("Kutlama Mesajı", "Bayramımız Kutlu Olsun", "Birlik, beraberlik ve gelecek hedeflerimiz", "#1E3A8A", "#2563EB", "#FFFFFF", "#E2E8F0")
                        }
                    },
                    new()
                    {
                        Title = "Öğrenci Sunumu / Oratoryo",
                        Type = CeremonyCueType.SlideDeck,
                        SpeakerOrKjTitle = "Öğrenci Sunum Grubu",
                        SpeakerOrKjSubtitle = "Türk Dili ve Edebiyatı / Tarih Zümresi",
                        AutoShowKj = false,
                        PrompterNotes = "Öğrenci sunum sırası: 1) Tarihçe  2) Atatürk'ün Gençliğe Hitabesi",
                        Slides = new List<SlideData>
                        {
                            BuildDeckSlide("Tarihçe", "Tarihî Süreç ve Kahramanlarımız", "Sunum içeriğini Tasarım Stüdyosu'ndan özelleştirebilirsiniz.", "#FFFFFF", "#F8FAFC", "#0F172A", "#475569")
                        }
                    },
                    new()
                    {
                        Title = "Video Gösterimi",
                        Type = CeremonyCueType.Video,
                        PrompterNotes = "Öğeyi düzenleyerek ilgili MP4 videosunu seçin. Video bittiğinde sonraki öğeye geçin."
                    },
                    new()
                    {
                        Title = "Şiir Dinletisi Fon Müziği",
                        Type = CeremonyCueType.Audio,
                        PlayAudioAsBackground = true,
                        LoopMedia = true,
                        PrompterNotes = "Fon müziği düşük sesle döngüde çalar; konuşmacı sırasında 'Kıs' butonunu kullanabilirsiniz."
                    },
                    new()
                    {
                        Title = "Kapanış Ekranı",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "KATILIMINIZ İÇİN TEŞEKKÜR EDERİZ",
                        HoldSubheading = schoolName,
                        PrompterNotes = "Tören sonu çıkış müziği çalınabilir."
                    }
                }
            },

            "10_kasim" => new CeremonyRundown
            {
                Title = "10 Kasım Atatürk'ü Anma Programı",
                Cues = new List<CeremonyCue>
                {
                    new()
                    {
                        Title = "Anma Programı Karşılama",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "10 KASIM ATATÜRK'Ü ANMA PROGRAMI",
                        HoldSubheading = schoolName,
                        PrompterNotes = "Salon sessizliği sağlanır; saat 09:05 öncesi bekleme ekranı."
                    },
                    new()
                    {
                        Title = "09:05 Saygı Duruşu (120 sn) & İstiklal Marşı",
                        Type = CeremonyCueType.MomentOfSilenceAndAnthem,
                        SilenceDurationSeconds = 120,
                        SilenceAudioPath = "sounds/toren_sinyali.wav",
                        PrompterNotes = "Siren sesiyle birlikte 2 dakikalık saygı duruşu, ardından otomatik İstiklal Marşı."
                    },
                    new()
                    {
                        Title = "Anma Konuşması",
                        Type = CeremonyCueType.SlideDeck,
                        SpeakerOrKjTitle = principalName,
                        SpeakerOrKjSubtitle = principalTitle,
                        AutoShowKj = true,
                        PrompterNotes = "Açılış konuşması ve Atatürk'ün eğitim vizyonu.",
                        Slides = new List<SlideData>
                        {
                            BuildDeckSlide("10 Kasım", "1881 — 193∞", "Saygı, Özlem ve Minnetle Anıyoruz", "#090D16", "#111827", "#F8FAFC", "#CBD5E1"),
                            BuildDeckSlide("İlkeler", "“Benim naçiz vücudum elbet bir gün toprak olacaktır...”", "Türkiye Cumhuriyeti ilelebet payidar kalacaktır.", "#0F172A", "#1E293B", "#F8FAFC", "#94A3B8")
                        }
                    },
                    new()
                    {
                        Title = "Atatürk Belgeseli Gösterimi",
                        Type = CeremonyCueType.Video,
                        PrompterNotes = "Belgesel videosunu (MP4) oynatın."
                    },
                    new()
                    {
                        Title = "Şiir ve Koro Fon Müziği",
                        Type = CeremonyCueType.Audio,
                        PlayAudioAsBackground = true,
                        LoopMedia = true,
                        PrompterNotes = "Koro ve şiir bölümü için arka plan enstrümantal fon."
                    },
                    new()
                    {
                        Title = "Kapanış",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "SAYGI VE MİNNETLE ANIYORUZ",
                        HoldSubheading = schoolName
                    }
                }
            },

            "veli_konferans" => new CeremonyRundown
            {
                Title = "Konferans / Veli Bilgilendirme Toplantısı",
                Cues = new List<CeremonyCue>
                {
                    new()
                    {
                        Title = "Hoş Geldiniz Bekleme Ekranı",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "HOŞ GELDİNİZ",
                        HoldSubheading = schoolName,
                        PrompterNotes = "Veliler ve konuklar salona girerken karşılama ekranı."
                    },
                    new()
                    {
                        Title = "Açılış ve Gündem Sunumu",
                        Type = CeremonyCueType.SlideDeck,
                        SpeakerOrKjTitle = principalName,
                        SpeakerOrKjSubtitle = principalTitle,
                        AutoShowKj = true,
                        PrompterNotes = "Akademik takvim, devamsızlık kuralları ve proje hedefleri.",
                        Slides = new List<SlideData>
                        {
                            BuildDeckSlide("Gündem", "Hoş Geldiniz — Gündem Maddeleri", schoolName, "#1D4ED8", "#2563EB", "#FFFFFF", "#E2E8F0"),
                            BuildDeckSlide("Bilgilendirme", "Eğitim-Öğretim Hedeflerimiz", "• Akademik Takip  • Rehberlik  • Veli İş Birliği", "#FFFFFF", "#F8FAFC", "#0F172A", "#475569")
                        }
                    },
                    new()
                    {
                        Title = "Tanıtım / Bilgilendirme Videosu",
                        Type = CeremonyCueType.Video,
                        PrompterNotes = "Okul tanıtım veya rehberlik videosu."
                    },
                    new()
                    {
                        Title = "Soru - Cevap ve Kapanış",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "KATILIMINIZ İÇİN TEŞEKKÜR EDERİZ",
                        HoldSubheading = schoolName
                    }
                }
            },

            _ => new CeremonyRundown
            {
                Title = "Yeni Tören Akışı",
                Cues = new List<CeremonyCue>
                {
                    new()
                    {
                        Title = "Karşılama Ekranı",
                        Type = CeremonyCueType.LogoHold,
                        HoldHeading = "HOŞ GELDİNİZ",
                        HoldSubheading = schoolName
                    }
                }
            }
        };
    }

    private static SlideData BuildDeckSlide(
        string title,
        string heading,
        string subheading,
        string bg1,
        string bg2,
        string titleColor,
        string subColor)
    {
        var s = SlideData.CreateBlank(title, PagePreset.Presentation_16_9);
        s.Background = new BackgroundStyle
        {
            Mode = bg1 == bg2 ? BackgroundFillMode.Solid : BackgroundFillMode.LinearGradient,
            PrimaryColor = bg1,
            SecondaryColor = bg2
        };
        s.Elements.Add(new CanvasElementData
        {
            Name = "Başlık",
            Type = ElementType.Text,
            X = 140,
            Y = 300,
            Width = 1640,
            Height = 200,
            Text = heading,
            FontSize = 68,
            Bold = true,
            TextColor = titleColor,
            TextAlignment = "Center",
            ZIndex = 1
        });
        s.Elements.Add(new CanvasElementData
        {
            Name = "Alt Başlık",
            Type = ElementType.Text,
            X = 200,
            Y = 540,
            Width = 1520,
            Height = 160,
            Text = subheading,
            FontSize = 36,
            TextColor = subColor,
            TextAlignment = "Center",
            ZIndex = 2
        });
        return s;
    }
}
