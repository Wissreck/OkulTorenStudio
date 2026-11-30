#include "templates/TemplateFactory.hpp"

#include <QLocale>

namespace OkulToren {

namespace {

QString trUpper(const QString& s) {
    return QLocale(QLocale::Turkish, QLocale::Turkey).toUpper(s);
}

CanvasElementData makeText(
    const QString& name,
    const QRectF& rect,
    const QString& text,
    double fontSize,
    bool bold,
    const QColor& color,
    Qt::Alignment align = Qt::AlignCenter,
    double z = 10.0) {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = name;
    el.type = ElementType::Text;
    el.rect = rect;
    el.text = text;
    el.fontSize = fontSize;
    el.bold = bold;
    el.textColor = color;
    el.textAlignment = align;
    el.zValue = z;
    el.textShadow = true;
    return el;
}

CanvasElementData makeShape(
    const QString& name,
    ShapeKind kind,
    const QRectF& rect,
    const QColor& fill,
    const QColor& stroke,
    double strokeW = 2.0,
    double z = 2.0) {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = name;
    el.type = ElementType::Shape;
    el.shapeKind = kind;
    el.rect = rect;
    el.fillColor = fill;
    el.strokeColor = stroke;
    el.strokeWidth = strokeW;
    el.zValue = z;
    return el;
}

QVector<AudioLibraryItem> defaultAudioLibrary() {
    QVector<AudioLibraryItem> list;
    {
        AudioLibraryItem s;
        s.id = CanvasElementData::createId();
        s.title = QStringLiteral("10 Kasım Anma Sireni (Offline Sentez)");
        s.category = QStringLiteral("Siren / Ton");
        s.isBuiltIn = true;
        s.builtInTone = BuiltInToneKind::Siren10Kasim;
        s.builtInDurationSec = 30;
        list.append(s);
    }
    {
        AudioLibraryItem t;
        t.id = CanvasElementData::createId();
        t.title = QStringLiteral("Saygı Duruşu Ti Borusu (Offline Sentez)");
        t.category = QStringLiteral("Siren / Ton");
        t.isBuiltIn = true;
        t.builtInTone = BuiltInToneKind::TiTone;
        t.builtInDurationSec = 4;
        list.append(t);
    }
    {
        AudioLibraryItem b;
        b.id = CanvasElementData::createId();
        b.title = QStringLiteral("Tören Toplanma Uyarı Tonu (Offline Sentez)");
        b.category = QStringLiteral("Siren / Ton");
        b.isBuiltIn = true;
        b.builtInTone = BuiltInToneKind::CeremonyBell;
        b.builtInDurationSec = 3;
        list.append(b);
    }
    return list;
}

} // namespace

QStringList TemplateFactory::ceremonyPresetNames() {
    return {
        QStringLiteral("Pazartesi / Cuma Bayrak Töreni"),
        QStringLiteral("10 Kasım Atatürk'ü Anma Töreni (09:05 Saat Tetikleyicili)"),
        QStringLiteral("29 Ekim Cumhuriyet Bayramı Kutlama Programı"),
        QStringLiteral("23 Nisan Ulusal Egemenlik ve Çocuk Bayramı"),
        QStringLiteral("19 Mayıs Atatürk'ü Anma, Gençlik ve Spor Bayramı"),
        QStringLiteral("18 Mart Çanakkale Zaferi ve Şehitleri Anma Günü")
    };
}

QVector<CeremonyStep> TemplateFactory::createCeremonySteps(int presetIndex) {
    QVector<CeremonyStep> steps;

    auto addStep = [&](const QString& title,
                       CeremonyStepType type,
                       int durationSec,
                       BuiltInToneKind tone,
                       int slideIdx,
                       const QString& prompt,
                       const QString& lowerThird) {
        CeremonyStep st;
        st.id = CanvasElementData::createId();
        st.title = title;
        st.type = type;
        st.durationSec = durationSec;
        st.builtInTone = tone;
        st.linkedSlideIndex = slideIdx;
        st.speakerPromptText = prompt;
        st.lowerThirdText = lowerThird;
        steps.append(st);
    };

    if (presetIndex == 1) {
        // 10 Kasım
        addStep(QStringLiteral("1. Açılış ve Tören Düzeni"),
                CeremonyStepType::Announcement, 60, BuiltInToneKind::CeremonyBell, 0,
                QStringLiteral("Sayın Müdürüm, değerli öğretmenlerim ve sevgili arkadaşlar; Cumhuriyetimizin kurucusu Gazi Mustafa Kemal Atatürk'ü ebediyete intikalinin yıl dönümünde anma programımıza hoş geldiniz."),
                QStringLiteral("10 KASIM ATATÜRK'Ü ANMA PROGRAMI"));
        addStep(QStringLiteral("2. Saat 09:05 Siren ve 2 Dakika Saygı Duruşu"),
                CeremonyStepType::MomentOfSilence, 120, BuiltInToneKind::Siren10Kasim, 1,
                QStringLiteral("Sizleri, Cumhuriyetimizin kurucusu Ulu Önder Gazi Mustafa Kemal Atatürk, silah arkadaşları ve aziz şehitlerimizin manevi huzurunda iki dakikalık saygı duruşuna davet ediyorum."),
                QStringLiteral("SAYGI DURUŞU (09:05)"));
        addStep(QStringLiteral("3. İstiklal Marşı"),
                CeremonyStepType::NationalAnthem, 105, BuiltInToneKind::None, 2,
                QStringLiteral("Şimdi coşkuyla İstiklal Marşımızı okuyacağız."),
                QStringLiteral("İSTİKLAL MARŞI"));
        addStep(QStringLiteral("4. Günün Anlam ve Önemini Belirten Konuşma"),
                CeremonyStepType::SpeechOrPoem, 300, BuiltInToneKind::None, 3,
                QStringLiteral("Günün anlam ve önemini belirten konuşmayı yapmak üzere Tarih Öğretmenimizi kürsüye davet ediyorum."),
                QStringLiteral("GÜNÜN ANLAM VE ÖNEMİ"));
        addStep(QStringLiteral("5. 'Mustafa Kemal Seslense' Şiiri ve Oratoryo"),
                CeremonyStepType::SpeechOrPoem, 240, BuiltInToneKind::None, 3,
                QStringLiteral("Öğrencilerimizin hazırladığı 10 Kasım Oratoryosunu izliyoruz."),
                QStringLiteral("10 KASIM ORATORYOSU"));
        addStep(QStringLiteral("6. Kapanış"),
                CeremonyStepType::Announcement, 45, BuiltInToneKind::None, 0,
                QStringLiteral("Anma programımız sona ermiştir. Emeği geçen öğretmen ve öğrencilerimize teşekkür ederiz."),
                QStringLiteral("TEŞEKKÜR EDERİZ"));
        return steps;
    }

    if (presetIndex == 0) {
        // Bayrak Töreni
        addStep(QStringLiteral("1. Tören Alanında Toplanma ve Yoklama"),
                CeremonyStepType::Announcement, 60, BuiltInToneKind::CeremonyBell, 0,
                QStringLiteral("Sevgili öğrenciler, lütfen sınıf sırasına geçelim ve tören düzenini alalım."),
                QStringLiteral("BAYRAK TÖRENİ BAŞLIYOR"));
        addStep(QStringLiteral("2. Okul Müdürlüğü / Nöbetçi Öğretmen Duyuruları"),
                CeremonyStepType::SpeechOrPoem, 180, BuiltInToneKind::None, 3,
                QStringLiteral("Haftalık bilgilendirme ve duyurular için Okul Müdürümüzü mikrofona davet ediyoruz."),
                QStringLiteral("HAFTALIK OKUL DUYURULARI"));
        addStep(QStringLiteral("3. 1 Dakikalık Saygı Duruşu (Ti Borusu ile)"),
                CeremonyStepType::MomentOfSilence, 60, BuiltInToneKind::TiTone, 1,
                QStringLiteral("Başkomutan Gazi Mustafa Kemal Atatürk ve aziz şehitlerimizin manevi huzurunda bir dakikalık saygı duruşuna ve ardından İstiklal Marşımızı okumaya davet ediyorum. Rahat... Hazır ol!"),
                QStringLiteral("SAYGI DURUŞU"));
        addStep(QStringLiteral("4. İstiklal Marşı ve Bayrağın Göndere Çekilmesi"),
                CeremonyStepType::NationalAnthem, 105, BuiltInToneKind::None, 2,
                QStringLiteral("İstiklal Marşı!"),
                QStringLiteral("İSTİKLAL MARŞI"));
        addStep(QStringLiteral("5. Sınıflara Düzenli Geçiş"),
                CeremonyStepType::Announcement, 60, BuiltInToneKind::None, 0,
                QStringLiteral("Hepinize sağlıklı ve başarılı bir hafta / iyi tatiller dileriz."),
                QStringLiteral("İYİ DERSLER DİLERİZ"));
        return steps;
    }

    // 29 Ekim / 23 Nisan / 19 Mayıs / 18 Mart genel milli bayram akışı
    const QString holidayTitle = ceremonyPresetNames().value(presetIndex, QStringLiteral("Milli Bayram Töreni"));
    addStep(QStringLiteral("1. Açılış Sunumu"),
            CeremonyStepType::Announcement, 60, BuiltInToneKind::CeremonyBell, 0,
            QStringLiteral("Sayın Müdürüm, değerli öğretmenlerim, kıymetli veliler ve sevgili arkadaşlar; %1 programımıza hoş geldiniz.").arg(holidayTitle),
            trUpper(holidayTitle));
    addStep(QStringLiteral("2. Saygı Duruşu (1 Dakika)"),
            CeremonyStepType::MomentOfSilence, 60, BuiltInToneKind::TiTone, 1,
            QStringLiteral("Cumhuriyetimizin kurucusu Gazi Mustafa Kemal Atatürk ve tüm şehitlerimizin manevi huzurunda bir dakikalık saygı duruşuna davet ediyorum."),
            QStringLiteral("SAYGI DURUŞU"));
    addStep(QStringLiteral("3. İstiklal Marşı"),
            CeremonyStepType::NationalAnthem, 105, BuiltInToneKind::None, 2,
            QStringLiteral("Şimdi hep birlikte gür bir sesle İstiklal Marşımızı söylüyoruz."),
            QStringLiteral("İSTİKLAL MARŞI"));
    addStep(QStringLiteral("4. Günün Anlam ve Önemi Konuşması"),
            CeremonyStepType::SpeechOrPoem, 300, BuiltInToneKind::None, 3,
            QStringLiteral("Günün anlam ve önemini belirten konuşmayı yapmak üzere görevli öğretmenimizi kürsüye davet ediyorum."),
            QStringLiteral("GÜNÜN ANLAM VE ÖNEMİ"));
    addStep(QStringLiteral("5. Şiirler, Koro ve Gösteriler"),
            CeremonyStepType::SlideCue, 420, BuiltInToneKind::None, 3,
            QStringLiteral("Öğrencilerimizin hazırladığı şiir dinletisi ve koro gösterisini ilgiyle izliyoruz."),
            QStringLiteral("ŞİİR VE KORO GÖSTERİSİ"));
    addStep(QStringLiteral("6. Ödül Töreni ve Kapanış"),
            CeremonyStepType::Announcement, 120, BuiltInToneKind::None, 0,
            QStringLiteral("Yarışmalarda dereceye giren öğrencilerimizi tebrik ediyor, katılımınız için teşekkür ediyoruz."),
            QStringLiteral("KUTLU OLSUN!"));
    return steps;
}

QVector<SlideData> TemplateFactory::createPresentationDeck(int presetIndex, const QString& schoolName) {
    QVector<SlideData> deck;
    const QString presetName = ceremonyPresetNames().value(presetIndex, QStringLiteral("Okul Tören Programı"));
    const bool is10Kasim = (presetIndex == 1);

    const QColor primaryBg1 = is10Kasim ? QColor(16, 18, 24) : QColor(150, 14, 28);
    const QColor primaryBg2 = is10Kasim ? QColor(44, 48, 60) : QColor(68, 8, 18);
    const QColor accentGold = is10Kasim ? QColor(235, 195, 110) : QColor(255, 215, 115);

    // Slide 1: Kapak Slaydı
    {
        SlideData s = SlideData::createDefault(QStringLiteral("Kapak - ") + presetName);
        s.background.mode = BackgroundFillMode::LinearGradient;
        s.background.color1 = primaryBg1;
        s.background.color2 = primaryBg2;
        s.transition = SlideTransitionType::Fade;

        s.elements.append(makeShape(
            QStringLiteral("Dış Çerçeve"), ShapeKind::FrameBorder,
            QRectF(60, 50, 1800, 980), Qt::transparent, accentGold, 4.0, 1.0));

        auto crescent = makeShape(
            QStringLiteral("Ay-Yıldız Motifi"), ShapeKind::CrescentStar,
            QRectF(860, 120, 200, 160), QColor(255, 255, 255, 245), Qt::transparent, 0.0, 3.0);
        crescent.animation.type = ObjectAnimationType::ZoomIn;
        crescent.animation.trigger = AnimationTrigger::WithPrevious;
        s.elements.append(crescent);

        auto schoolTxt = makeText(
            QStringLiteral("Okul Adı"), QRectF(160, 310, 1600, 80),
            trUpper(schoolName), 34.0, true, accentGold, Qt::AlignCenter, 5.0);
        schoolTxt.animation.type = ObjectAnimationType::FadeIn;
        schoolTxt.animation.trigger = AnimationTrigger::WithPrevious;
        s.elements.append(schoolTxt);

        auto titleTxt = makeText(
            QStringLiteral("Tören Başlığı"), QRectF(140, 420, 1640, 220),
            trUpper(presetName), 54.0, true, Qt::white, Qt::AlignCenter, 6.0);
        titleTxt.animation.type = ObjectAnimationType::FlyInBottom;
        titleTxt.animation.trigger = AnimationTrigger::WithPrevious;
        s.elements.append(titleTxt);

        s.elements.append(makeShape(
            QStringLiteral("Alt Şerit"), ShapeKind::BannerRibbon,
            QRectF(510, 720, 900, 95), QColor(255, 255, 255, 32), accentGold, 2.0, 4.0));

        s.elements.append(makeText(
            QStringLiteral("Alt Slogan"), QRectF(530, 725, 860, 85),
            is10Kasim ? QStringLiteral("SAYGI, MİNNET VE ÖZLEMLE ANIYORUZ (1881 - 193∞)")
                      : QStringLiteral("TÖREN VE KUTLAMA PROGRAMINA HOŞ GELDİNİZ"),
            24.0, true, Qt::white, Qt::AlignCenter, 7.0));

        s.speakerNotes = QStringLiteral("Açılış slaydı. Misafirler yerini alırken ekranda kalır.");
        deck.append(s);
    }

    // Slide 2: Saygı Duruşu Slaydı
    {
        SlideData s = SlideData::createDefault(QStringLiteral("Saygı Duruşu"));
        s.background.mode = BackgroundFillMode::LinearGradient;
        s.background.color1 = QColor(12, 14, 20);
        s.background.color2 = QColor(32, 36, 48);
        s.transition = SlideTransitionType::Fade;

        s.elements.append(makeShape(
            QStringLiteral("Ay-Yıldız"), ShapeKind::CrescentStar,
            QRectF(835, 140, 250, 200), QColor(227, 10, 23), Qt::white, 2.0, 3.0));

        s.elements.append(makeText(
            QStringLiteral("Saygı Duruşu Başlık"), QRectF(200, 400, 1520, 140),
            QStringLiteral("SAYGI DURUŞU"), 72.0, true, Qt::white, Qt::AlignCenter, 5.0));

        s.elements.append(makeText(
            QStringLiteral("Alt Metin"), QRectF(220, 580, 1480, 140),
            QStringLiteral("Cumhuriyetimizin Kurucusu Gazi Mustafa Kemal Atatürk,\nSilah Arkadaşları ve Aziz Şehitlerimizin Manevi Huzurunda..."),
            30.0, false, QColor(220, 225, 235), Qt::AlignCenter, 6.0));

        s.speakerNotes = QStringLiteral("Sunucu ekranından 'Saygı Duruşu Başlat' butonuna basarak geri sayım ve Ti/Siren sesini tetikleyebilirsiniz.");
        deck.append(s);
    }

    // Slide 3: İstiklal Marşı Slaydı (İlk 2 Kıt'a)
    {
        SlideData s = SlideData::createDefault(QStringLiteral("İstiklal Marşı"));
        s.background.mode = BackgroundFillMode::LinearGradient;
        s.background.color1 = QColor(175, 12, 26);
        s.background.color2 = QColor(95, 6, 14);
        s.transition = SlideTransitionType::PushLeft;

        s.elements.append(makeShape(
            QStringLiteral("Çerçeve"), ShapeKind::RoundedRect,
            QRectF(90, 80, 1740, 920), QColor(0, 0, 0, 55), QColor(255, 255, 255, 140), 3.0, 1.0));

        s.elements.append(makeShape(
            QStringLiteral("Sol Ay-Yıldız"), ShapeKind::CrescentStar,
            QRectF(140, 120, 150, 120), Qt::white, Qt::transparent, 0.0, 3.0));

        s.elements.append(makeText(
            QStringLiteral("Başlık"), QRectF(320, 120, 1280, 110),
            QStringLiteral("İSTİKLAL MARŞI"), 58.0, true, Qt::white, Qt::AlignCenter, 5.0));

        const QString kita12 = QStringLiteral(
            "Korkma, sönmez bu şafaklarda yüzen al sancak;\n"
            "Sönmeden yurdumun üstünde tüten en son ocak.\n"
            "O benim milletimin yıldızıdır, parlayacak;\n"
            "O benimdir, o benim milletimindir ancak.\n\n"
            "Çatma, kurban olayım, çehreni ey nazlı hilâl!\n"
            "Kahraman ırkıma bir gül! Ne bu şiddet, bu celâl?\n"
            "Sana olmaz dökülen kanlarımız sonra helâl...\n"
            "Hakkıdır, Hakk'a tapan, milletimin istiklâl!");

        s.elements.append(makeText(
            QStringLiteral("İstiklal Marşı Metni"), QRectF(200, 260, 1520, 620),
            kita12, 34.0, true, Qt::white, Qt::AlignCenter, 6.0));

        s.elements.append(makeText(
            QStringLiteral("Şair"), QRectF(1200, 895, 580, 60),
            QStringLiteral("Mehmet Âkif ERSOY"), 24.0, true, accentGold, Qt::AlignRight | Qt::AlignVCenter, 7.0));

        s.speakerNotes = QStringLiteral("İstiklal Marşı ses kaydını Sunucu Ekranından tek tıkla başlatabilirsiniz.");
        deck.append(s);
    }

    // Slide 4: Tören Akışı Tablo Slaydı (Tablo özelliğini de gösteren düzenlenebilir slayt)
    {
        SlideData s = SlideData::createDefault(QStringLiteral("Tören Program Akışı"));
        s.background.mode = BackgroundFillMode::LinearGradient;
        s.background.color1 = QColor(22, 34, 56);
        s.background.color2 = QColor(14, 22, 38);
        s.transition = SlideTransitionType::WipeRight;

        s.elements.append(makeText(
            QStringLiteral("Akış Başlığı"), QRectF(120, 70, 1680, 100),
            QStringLiteral("TÖREN PROGRAM AKIŞI"), 48.0, true, accentGold, Qt::AlignCenter, 5.0));

        CanvasElementData tbl;
        tbl.id = CanvasElementData::createId();
        tbl.name = QStringLiteral("Program Akış Tablosu");
        tbl.type = ElementType::Table;
        tbl.rect = QRectF(180, 210, 1560, 720);
        tbl.rows = 6;
        tbl.cols = 3;
        tbl.fontSize = 24.0;
        tbl.strokeColor = QColor(255, 255, 255, 90);
        tbl.strokeWidth = 2.0;
        tbl.zValue = 4.0;
        tbl.ensureValidTable();

        const QStringList headers = {QStringLiteral("Sıra"), QStringLiteral("Program Maddesi"), QStringLiteral("Görevli / Açıklama")};
        for (int c = 0; c < 3; ++c) {
            tbl.cells[0][c].text = headers[c];
            tbl.cells[0][c].bold = true;
            tbl.cells[0][c].bgColor = QColor(180, 24, 38, 235);
            tbl.cells[0][c].textColor = Qt::white;
        }

        const auto steps = createCeremonySteps(presetIndex);
        for (int r = 1; r < 6; ++r) {
            const QColor rowBg = (r % 2 == 1) ? QColor(255, 255, 255, 235) : QColor(232, 238, 248, 235);
            tbl.cells[r][0].text = QString::number(r);
            tbl.cells[r][0].bold = true;
            tbl.cells[r][0].bgColor = rowBg;
            tbl.cells[r][1].text = (r - 1 < steps.size()) ? steps[r - 1].title : QStringLiteral("Etkinlik %1").arg(r);
            tbl.cells[r][1].alignment = Qt::AlignLeft | Qt::AlignVCenter;
            tbl.cells[r][1].bgColor = rowBg;
            tbl.cells[r][2].text = (r - 1 < steps.size()) ? ceremonyStepTypeDisplayName(steps[r - 1].type) : QStringLiteral("Tören Ekibi");
            tbl.cells[r][2].bgColor = rowBg;
        }
        s.elements.append(tbl);
        s.speakerNotes = QStringLiteral("Tablo hücrelerine çift tıklayarak tören maddelerini istediğiniz gibi düzenleyebilirsiniz.");
        deck.append(s);
    }

    return deck;
}

ProjectData TemplateFactory::createProjectFromPreset(int presetIndex, const QString& schoolName) {
    ProjectData proj;
    proj.schoolName = schoolName;
    proj.projectTitle = ceremonyPresetNames().value(presetIndex, QStringLiteral("Okul Tören Projesi"));
    proj.ceremonySteps = createCeremonySteps(presetIndex);
    proj.slides = createPresentationDeck(presetIndex, schoolName);
    proj.posters.append(createPosterFromTemplate(presetIndex, schoolName));
    proj.activePosterIndex = 0;
    proj.audioLibrary = defaultAudioLibrary();

    ScheduledTrigger t10;
    t10.id = CanvasElementData::createId();
    t10.title = QStringLiteral("09:05 Otomatik Siren + Saygı Duruşu + İstiklal Marşı");
    t10.enabled = (presetIndex == 1);
    t10.targetTime = QTime(9, 5, 0);
    t10.action = TriggerActionKind::Chain10Kasim;
    t10.silenceDurationSec = 120;
    t10.playAnthemAfter = true;
    proj.triggers.append(t10);

    return proj;
}

QStringList TemplateFactory::posterTemplateNames() {
    return {
        QStringLiteral("Bayrak Töreni ve Haftalık Duyuru Afişi"),
        QStringLiteral("10 Kasım Atatürk'ü Anma Günü Afişi"),
        QStringLiteral("29 Ekim Cumhuriyet Bayramı Kutlama Afişi"),
        QStringLiteral("23 Nisan Ulusal Egemenlik ve Çocuk Bayramı Afişi"),
        QStringLiteral("19 Mayıs Atatürk'ü Anma, Gençlik ve Spor Bayramı Afişi"),
        QStringLiteral("18 Mart Çanakkale Zaferi ve Şehitleri Anma Afişi")
    };
}

PosterDocument TemplateFactory::createPosterFromTemplate(int templateIndex, const QString& schoolName) {
    PosterDocument doc = PosterDocument::createDefault(posterTemplateNames().value(templateIndex, QStringLiteral("Tören Afişi")));
    doc.preset = PosterPagePreset::A4_Portrait;
    doc.pageSize = PosterDocument::presetSize(doc.preset); // 1240 x 1754

    struct ThemeSpec {
        QColor bg1;
        QColor bg2;
        QColor accent;
        QString mainTitle;
        QString subTitle;
        QString dateBanner;
        QString quoteText;
    };

    QVector<ThemeSpec> specs = {
        {QColor(22, 48, 88), QColor(12, 24, 48), QColor(255, 210, 95),
         QStringLiteral("OKUL TÖREN DUYURUSU"),
         QStringLiteral("PAZARTESİ SABAH BAYRAK TÖRENİ VE ÖDÜL TAKDİMİ"),
         QStringLiteral("PAZARTESİ  |  SAAT: 08:30  |  OKUL TÖREN ALANI"),
         QStringLiteral("\"İstiklâl ve Cumhuriyetine kastedecek düşmanlar, bütün dünyada emsali görülmemiş bir galibiyetin mümessili olabilirler.\"")},
        {QColor(18, 20, 26), QColor(46, 50, 62), QColor(232, 192, 108),
         QStringLiteral("10 KASIM"),
         QStringLiteral("GAZİ MUSTAFA KEMAL ATATÜRK'Ü ANMA PROGRAMI"),
         QStringLiteral("10 KASIM  |  SAAT: 09:00  |  KONFERANS SALONU / TÖREN ALANI"),
         QStringLiteral("\"Benim naçiz vücudum elbet bir gün toprak olacaktır, ancak Türkiye Cumhuriyeti ilelebet payidar kalacaktır.\"")},
        {QColor(178, 14, 28), QColor(88, 6, 14), QColor(255, 220, 120),
         QStringLiteral("29 EKİM\nCUMHURİYET BAYRAMI"),
         QStringLiteral("CUMHURİYETİMİZİN KURULUŞ YIL DÖNÜMÜ KUTLAMA TÖRENİ"),
         QStringLiteral("29 EKİM  |  SAAT: 10:00  |  OKUL TÖREN ALANI"),
         QStringLiteral("\"Efendiler! Yarın Cumhuriyeti ilan edeceğiz.\" — Gazi Mustafa Kemal ATATÜRK")},
        {QColor(18, 105, 178), QColor(168, 22, 44), QColor(255, 230, 105),
         QStringLiteral("23 NİSAN"),
         QStringLiteral("ULUSAL EGEMENLİK VE ÇOCUK BAYRAMI ŞENLİĞİ"),
         QStringLiteral("23 NİSAN  |  SAAT: 10:00  |  OKUL BAHÇESİ"),
         QStringLiteral("\"Küçük hanımlar, küçük beyler! Sizler hepiniz geleceğin bir gülü, yıldızı ve ikbal ışığısınız.\"")},
        {QColor(165, 16, 32), QColor(22, 52, 92), QColor(255, 214, 102),
         QStringLiteral("19 MAYIS"),
         QStringLiteral("ATATÜRK'Ü ANMA, GENÇLİK VE SPOR BAYRAMI"),
         QStringLiteral("19 MAYIS  |  SAAT: 09:30  |  SPOR SALONU VE TÖREN ALANI"),
         QStringLiteral("\"Bütün ümidim gençliktedir!\" — Gazi Mustafa Kemal ATATÜRK")},
        {QColor(115, 22, 22), QColor(28, 24, 24), QColor(238, 198, 112),
         QStringLiteral("18 MART\nÇANAKKALE ZAFERİ"),
         QStringLiteral("ÇANAKKALE DENİZ ZAFERİ VE ŞEHİTLERİ ANMA GÜNÜ"),
         QStringLiteral("18 MART  |  SAAT: 10:00  |  OKUL KONFERANS SALONU"),
         QStringLiteral("\"Çanakkale Geçilmez!\" — Aziz Şehitlerimizi Rahmet ve Minnetle Anıyoruz.")}
    };

    const ThemeSpec sp = specs.value(templateIndex, specs[2]);
    doc.background.mode = BackgroundFillMode::LinearGradient;
    doc.background.color1 = sp.bg1;
    doc.background.color2 = sp.bg2;

    // 1. Dış altın tören çerçevesi
    doc.elements.append(makeShape(
        QStringLiteral("Dış Tören Çerçevesi"), ShapeKind::FrameBorder,
        QRectF(45, 45, 1150, 1664), Qt::transparent, sp.accent, 5.0, 1.0));

    // 2. Üst rozet / Ay-Yıldız
    doc.elements.append(makeShape(
        QStringLiteral("Üst Madalyon"), ShapeKind::BadgeRosette,
        QRectF(490, 95, 260, 260), QColor(255, 255, 255, 28), sp.accent, 3.0, 2.0));

    doc.elements.append(makeShape(
        QStringLiteral("Ay-Yıldız Sembolü"), ShapeKind::CrescentStar,
        QRectF(525, 145, 190, 155), Qt::white, Qt::transparent, 0.0, 3.0));

    // 3. Okul Adı Üst Başlık
    doc.elements.append(makeText(
        QStringLiteral("Okul Adı"), QRectF(100, 390, 1040, 80),
        trUpper(schoolName), 32.0, true, sp.accent, Qt::AlignCenter, 5.0));

    // 4. Ana Bayram Başlığı
    doc.elements.append(makeText(
        QStringLiteral("Ana Başlık"), QRectF(90, 495, 1060, 270),
        sp.mainTitle, 78.0, true, Qt::white, Qt::AlignCenter, 6.0));

    // 5. Alt Başlık
    doc.elements.append(makeText(
        QStringLiteral("Program Alt Başlığı"), QRectF(110, 790, 1020, 130),
        sp.subTitle, 32.0, true, sp.accent, Qt::AlignCenter, 7.0));

    // 6. Vecize / Özlü Söz Kutusu
    doc.elements.append(makeShape(
        QStringLiteral("Özlü Söz Arka Planı"), ShapeKind::RoundedRect,
        QRectF(120, 960, 1000, 260), QColor(0, 0, 0, 75), QColor(255, 255, 255, 90), 2.0, 4.0));

    auto quoteEl = makeText(
        QStringLiteral("Vecize Metni"), QRectF(155, 985, 930, 210),
        sp.quoteText, 26.0, false, Qt::white, Qt::AlignCenter, 8.0);
    quoteEl.italic = true;
    doc.elements.append(quoteEl);

    // 7. Tarih / Saat / Yer Şeridi
    doc.elements.append(makeShape(
        QStringLiteral("Tarih Yer Şeridi"), ShapeKind::BannerRibbon,
        QRectF(110, 1300, 1020, 120), sp.accent, Qt::white, 2.0, 5.0));

    auto dateTxt = makeText(
        QStringLiteral("Tarih Saat Bilgisi"), QRectF(130, 1310, 980, 100),
        sp.dateBanner, 26.0, true, QColor(20, 22, 28), Qt::AlignCenter, 9.0);
    dateTxt.textShadow = false;
    doc.elements.append(dateTxt);

    // 8. Davet Alt Metni
    doc.elements.append(makeText(
        QStringLiteral("Davet Metni"), QRectF(120, 1485, 1000, 130),
        QStringLiteral("Tüm öğretmen, öğrenci ve velilerimiz tören programımıza davetlidir."),
        24.0, false, QColor(235, 238, 245), Qt::AlignCenter, 10.0));

    return doc;
}

} // namespace OkulToren
