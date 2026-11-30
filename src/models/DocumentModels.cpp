#include "models/DocumentModels.hpp"

#include <algorithm>

namespace OkulToren {

namespace {

QString colorToRgbaHex(const QColor& c) {
    return c.name(QColor::HexArgb);
}

QColor rgbaHexToColor(const QString& s, const QColor& fallback = Qt::transparent) {
    if (s.isEmpty()) {
        return fallback;
    }
    QColor c(s);
    return c.isValid() ? c : fallback;
}

} // namespace

QJsonObject ObjectAnimation::toJson() const {
    QJsonObject obj;
    obj["type"] = static_cast<int>(type);
    obj["trigger"] = static_cast<int>(trigger);
    obj["durationMs"] = durationMs;
    obj["delayMs"] = delayMs;
    return obj;
}

ObjectAnimation ObjectAnimation::fromJson(const QJsonObject& obj) {
    ObjectAnimation a;
    a.type = static_cast<ObjectAnimationType>(obj["type"].toInt(0));
    a.trigger = static_cast<AnimationTrigger>(obj["trigger"].toInt(0));
    a.durationMs = obj["durationMs"].toInt(500);
    a.delayMs = obj["delayMs"].toInt(0);
    return a;
}

QJsonObject TableCellData::toJson() const {
    QJsonObject obj;
    obj["text"] = text;
    obj["bgColor"] = colorToRgbaHex(bgColor);
    obj["textColor"] = colorToRgbaHex(textColor);
    obj["bold"] = bold;
    obj["alignment"] = static_cast<int>(alignment);
    return obj;
}

TableCellData TableCellData::fromJson(const QJsonObject& obj) {
    TableCellData c;
    c.text = obj["text"].toString();
    c.bgColor = rgbaHexToColor(obj["bgColor"].toString(), QColor(255, 255, 255, 235));
    c.textColor = rgbaHexToColor(obj["textColor"].toString(), QColor(25, 30, 40));
    c.bold = obj["bold"].toBool(false);
    c.alignment = static_cast<Qt::Alignment>(obj["alignment"].toInt(static_cast<int>(Qt::AlignCenter)));
    return c;
}

QString CanvasElementData::createId() {
    return QUuid::createUuid().toString(QUuid::WithoutBraces);
}

void CanvasElementData::ensureValidTable() {
    rows = std::max(1, rows);
    cols = std::max(1, cols);
    cells.resize(rows);
    for (int r = 0; r < rows; ++r) {
        cells[r].resize(cols);
    }
}

QJsonObject CanvasElementData::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? createId() : id;
    obj["name"] = name;
    obj["type"] = static_cast<int>(type);
    obj["shapeKind"] = static_cast<int>(shapeKind);

    QJsonObject rObj;
    rObj["x"] = rect.x();
    rObj["y"] = rect.y();
    rObj["w"] = rect.width();
    rObj["h"] = rect.height();
    obj["rect"] = rObj;

    obj["rotation"] = rotation;
    obj["opacity"] = opacity;
    obj["zValue"] = zValue;
    obj["locked"] = locked;
    obj["visible"] = visible;

    obj["text"] = text;
    obj["fontFamily"] = fontFamily;
    obj["fontSize"] = fontSize;
    obj["bold"] = bold;
    obj["italic"] = italic;
    obj["underline"] = underline;
    obj["textColor"] = colorToRgbaHex(textColor);
    obj["textAlignment"] = static_cast<int>(textAlignment);
    obj["lineSpacing"] = lineSpacing;
    obj["textShadow"] = textShadow;

    obj["fillColor"] = colorToRgbaHex(fillColor);
    obj["fillColor2"] = colorToRgbaHex(fillColor2);
    obj["useGradientFill"] = useGradientFill;
    obj["strokeColor"] = colorToRgbaHex(strokeColor);
    obj["strokeWidth"] = strokeWidth;
    obj["cornerRadius"] = cornerRadius;

    if (!imageData.isEmpty()) {
        obj["imageData"] = QString::fromLatin1(imageData.toBase64());
        obj["imageFormat"] = imageFormat;
    }
    if (!sourceFilePath.isEmpty()) {
        obj["sourceFilePath"] = sourceFilePath;
    }
    QJsonObject cropObj;
    cropObj["x"] = cropNormalized.x();
    cropObj["y"] = cropNormalized.y();
    cropObj["w"] = cropNormalized.width();
    cropObj["h"] = cropNormalized.height();
    obj["cropNormalized"] = cropObj;

    if (!svgData.isEmpty()) {
        obj["svgData"] = QString::fromLatin1(svgData.toBase64());
    }

    if (type == ElementType::Table) {
        obj["rows"] = rows;
        obj["cols"] = cols;
        QJsonArray rowsArr;
        for (const auto& row : cells) {
            QJsonArray colArr;
            for (const auto& cell : row) {
                colArr.append(cell.toJson());
            }
            rowsArr.append(colArr);
        }
        obj["cells"] = rowsArr;
    }

    if (!children.isEmpty()) {
        QJsonArray chArr;
        for (const auto& ch : children) {
            chArr.append(ch.toJson());
        }
        obj["children"] = chArr;
    }

    if (!mediaPath.isEmpty()) {
        obj["mediaPath"] = mediaPath;
        obj["mediaIsVideo"] = mediaIsVideo;
        obj["autoPlay"] = autoPlay;
        obj["loopMedia"] = loopMedia;
    }

    obj["animation"] = animation.toJson();
    return obj;
}

CanvasElementData CanvasElementData::fromJson(const QJsonObject& obj) {
    CanvasElementData d;
    d.id = obj["id"].toString();
    if (d.id.isEmpty()) {
        d.id = createId();
    }
    d.name = obj["name"].toString();
    d.type = static_cast<ElementType>(obj["type"].toInt(0));
    d.shapeKind = static_cast<ShapeKind>(obj["shapeKind"].toInt(0));

    const QJsonObject rObj = obj["rect"].toObject();
    d.rect = QRectF(
        rObj["x"].toDouble(100.0),
        rObj["y"].toDouble(100.0),
        rObj["w"].toDouble(320.0),
        rObj["h"].toDouble(120.0));

    d.rotation = obj["rotation"].toDouble(0.0);
    d.opacity = obj["opacity"].toDouble(1.0);
    d.zValue = obj["zValue"].toDouble(0.0);
    d.locked = obj["locked"].toBool(false);
    d.visible = obj["visible"].toBool(true);

    d.text = obj["text"].toString();
    d.fontFamily = obj["fontFamily"].toString(QStringLiteral("DejaVu Sans"));
    d.fontSize = obj["fontSize"].toDouble(28.0);
    d.bold = obj["bold"].toBool(false);
    d.italic = obj["italic"].toBool(false);
    d.underline = obj["underline"].toBool(false);
    d.textColor = rgbaHexToColor(obj["textColor"].toString(), Qt::white);
    d.textAlignment = static_cast<Qt::Alignment>(obj["textAlignment"].toInt(static_cast<int>(Qt::AlignLeft | Qt::AlignVCenter)));
    d.lineSpacing = obj["lineSpacing"].toDouble(1.15);
    d.textShadow = obj["textShadow"].toBool(false);

    d.fillColor = rgbaHexToColor(obj["fillColor"].toString(), Qt::transparent);
    d.fillColor2 = rgbaHexToColor(obj["fillColor2"].toString(), QColor(180, 20, 30));
    d.useGradientFill = obj["useGradientFill"].toBool(false);
    d.strokeColor = rgbaHexToColor(obj["strokeColor"].toString(), Qt::transparent);
    d.strokeWidth = obj["strokeWidth"].toDouble(2.0);
    d.cornerRadius = obj["cornerRadius"].toDouble(14.0);

    if (obj.contains("imageData")) {
        d.imageData = QByteArray::fromBase64(obj["imageData"].toString().toLatin1());
        d.imageFormat = obj["imageFormat"].toString(QStringLiteral("PNG"));
    }
    d.sourceFilePath = obj["sourceFilePath"].toString();
    if (obj.contains("cropNormalized")) {
        const QJsonObject cObj = obj["cropNormalized"].toObject();
        d.cropNormalized = QRectF(
            cObj["x"].toDouble(0.0),
            cObj["y"].toDouble(0.0),
            cObj["w"].toDouble(1.0),
            cObj["h"].toDouble(1.0));
    }
    if (obj.contains("svgData")) {
        d.svgData = QByteArray::fromBase64(obj["svgData"].toString().toLatin1());
    }

    if (d.type == ElementType::Table) {
        d.rows = obj["rows"].toInt(3);
        d.cols = obj["cols"].toInt(3);
        d.cells.clear();
        const QJsonArray rowsArr = obj["cells"].toArray();
        for (const auto& rVal : rowsArr) {
            QVector<TableCellData> rowVec;
            for (const auto& cVal : rVal.toArray()) {
                rowVec.append(TableCellData::fromJson(cVal.toObject()));
            }
            d.cells.append(rowVec);
        }
        d.ensureValidTable();
    }

    if (obj.contains("children")) {
        for (const auto& chVal : obj["children"].toArray()) {
            d.children.append(CanvasElementData::fromJson(chVal.toObject()));
        }
    }

    d.mediaPath = obj["mediaPath"].toString();
    d.mediaIsVideo = obj["mediaIsVideo"].toBool(true);
    d.autoPlay = obj["autoPlay"].toBool(false);
    d.loopMedia = obj["loopMedia"].toBool(false);

    if (obj.contains("animation")) {
        d.animation = ObjectAnimation::fromJson(obj["animation"].toObject());
    }
    return d;
}

QJsonObject BackgroundStyle::toJson() const {
    QJsonObject obj;
    obj["mode"] = static_cast<int>(mode);
    obj["color1"] = colorToRgbaHex(color1);
    obj["color2"] = colorToRgbaHex(color2);
    obj["angleDeg"] = angleDeg;
    if (!imageData.isEmpty()) {
        obj["imageData"] = QString::fromLatin1(imageData.toBase64());
        obj["imageFormat"] = imageFormat;
    }
    return obj;
}

BackgroundStyle BackgroundStyle::fromJson(const QJsonObject& obj) {
    BackgroundStyle b;
    b.mode = static_cast<BackgroundFillMode>(obj["mode"].toInt(0));
    b.color1 = rgbaHexToColor(obj["color1"].toString(), QColor(18, 26, 42));
    b.color2 = rgbaHexToColor(obj["color2"].toString(), QColor(42, 62, 98));
    b.angleDeg = obj["angleDeg"].toDouble(135.0);
    if (obj.contains("imageData")) {
        b.imageData = QByteArray::fromBase64(obj["imageData"].toString().toLatin1());
        b.imageFormat = obj["imageFormat"].toString(QStringLiteral("PNG"));
    }
    return b;
}

SlideData SlideData::createDefault(const QString& title) {
    SlideData s;
    s.id = CanvasElementData::createId();
    s.title = title;
    s.size = QSizeF(1920.0, 1080.0);
    s.background.mode = BackgroundFillMode::LinearGradient;
    s.background.color1 = QColor(20, 30, 48);
    s.background.color2 = QColor(36, 59, 85);
    return s;
}

QJsonObject SlideData::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["width"] = size.width();
    obj["height"] = size.height();
    obj["background"] = background.toJson();
    obj["speakerNotes"] = speakerNotes;
    obj["transition"] = static_cast<int>(transition);
    obj["transitionDurationMs"] = transitionDurationMs;

    QJsonArray elArr;
    for (const auto& el : elements) {
        elArr.append(el.toJson());
    }
    obj["elements"] = elArr;
    return obj;
}

SlideData SlideData::fromJson(const QJsonObject& obj) {
    SlideData s;
    s.id = obj["id"].toString();
    if (s.id.isEmpty()) {
        s.id = CanvasElementData::createId();
    }
    s.title = obj["title"].toString(QStringLiteral("Slayt"));
    s.size = QSizeF(obj["width"].toDouble(1920.0), obj["height"].toDouble(1080.0));
    s.background = BackgroundStyle::fromJson(obj["background"].toObject());
    s.speakerNotes = obj["speakerNotes"].toString();
    s.transition = static_cast<SlideTransitionType>(obj["transition"].toInt(1));
    s.transitionDurationMs = obj["transitionDurationMs"].toInt(450);

    for (const auto& v : obj["elements"].toArray()) {
        s.elements.append(CanvasElementData::fromJson(v.toObject()));
    }
    return s;
}

QSizeF PosterDocument::presetSize(PosterPagePreset preset) {
    switch (preset) {
        case PosterPagePreset::A4_Portrait:
            return QSizeF(1240.0, 1754.0);
        case PosterPagePreset::A4_Landscape:
            return QSizeF(1754.0, 1240.0);
        case PosterPagePreset::A3_Portrait:
            return QSizeF(1754.0, 2480.0);
        case PosterPagePreset::SocialSquare:
            return QSizeF(1400.0, 1400.0);
        case PosterPagePreset::Custom:
            return QSizeF(1240.0, 1754.0);
    }
    return QSizeF(1240.0, 1754.0);
}

PosterDocument PosterDocument::createDefault(const QString& title) {
    PosterDocument p;
    p.id = CanvasElementData::createId();
    p.title = title;
    p.preset = PosterPagePreset::A4_Portrait;
    p.pageSize = presetSize(p.preset);
    p.background.mode = BackgroundFillMode::LinearGradient;
    p.background.color1 = QColor(155, 17, 30);
    p.background.color2 = QColor(85, 10, 18);
    return p;
}

QJsonObject PosterDocument::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["preset"] = static_cast<int>(preset);
    obj["width"] = pageSize.width();
    obj["height"] = pageSize.height();
    obj["background"] = background.toJson();

    QJsonArray elArr;
    for (const auto& el : elements) {
        elArr.append(el.toJson());
    }
    obj["elements"] = elArr;
    return obj;
}

PosterDocument PosterDocument::fromJson(const QJsonObject& obj) {
    PosterDocument p;
    p.id = obj["id"].toString();
    if (p.id.isEmpty()) {
        p.id = CanvasElementData::createId();
    }
    p.title = obj["title"].toString(QStringLiteral("Tören Afişi"));
    p.preset = static_cast<PosterPagePreset>(obj["preset"].toInt(0));
    p.pageSize = QSizeF(obj["width"].toDouble(1240.0), obj["height"].toDouble(1754.0));
    p.background = BackgroundStyle::fromJson(obj["background"].toObject());

    for (const auto& v : obj["elements"].toArray()) {
        p.elements.append(CanvasElementData::fromJson(v.toObject()));
    }
    return p;
}

QJsonObject CeremonyStep::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["type"] = static_cast<int>(type);
    obj["durationSec"] = durationSec;
    obj["audioFilePath"] = audioFilePath;
    obj["builtInTone"] = static_cast<int>(builtInTone);
    obj["linkedSlideIndex"] = linkedSlideIndex;
    obj["speakerPromptText"] = speakerPromptText;
    obj["lowerThirdText"] = lowerThirdText;
    obj["autoAdvanceNext"] = autoAdvanceNext;
    obj["completed"] = completed;
    return obj;
}

CeremonyStep CeremonyStep::fromJson(const QJsonObject& obj) {
    CeremonyStep s;
    s.id = obj["id"].toString();
    if (s.id.isEmpty()) {
        s.id = CanvasElementData::createId();
    }
    s.title = obj["title"].toString();
    s.type = static_cast<CeremonyStepType>(obj["type"].toInt(0));
    s.durationSec = obj["durationSec"].toInt(60);
    s.audioFilePath = obj["audioFilePath"].toString();
    s.builtInTone = static_cast<BuiltInToneKind>(obj["builtInTone"].toInt(0));
    s.linkedSlideIndex = obj["linkedSlideIndex"].toInt(-1);
    s.speakerPromptText = obj["speakerPromptText"].toString();
    s.lowerThirdText = obj["lowerThirdText"].toString();
    s.autoAdvanceNext = obj["autoAdvanceNext"].toBool(false);
    s.completed = obj["completed"].toBool(false);
    return s;
}

QJsonObject ScheduledTrigger::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["enabled"] = enabled;
    obj["targetTime"] = targetTime.toString(QStringLiteral("HH:mm:ss"));
    obj["action"] = static_cast<int>(action);
    obj["silenceDurationSec"] = silenceDurationSec;
    obj["playAnthemAfter"] = playAnthemAfter;
    obj["anthemFilePath"] = anthemFilePath;
    return obj;
}

ScheduledTrigger ScheduledTrigger::fromJson(const QJsonObject& obj) {
    ScheduledTrigger t;
    t.id = obj["id"].toString();
    if (t.id.isEmpty()) {
        t.id = CanvasElementData::createId();
    }
    t.title = obj["title"].toString(QStringLiteral("Zamanlı Tetikleyici"));
    t.enabled = obj["enabled"].toBool(false);
    t.targetTime = QTime::fromString(obj["targetTime"].toString(QStringLiteral("09:05:00")), QStringLiteral("HH:mm:ss"));
    if (!t.targetTime.isValid()) {
        t.targetTime = QTime(9, 5, 0);
    }
    t.action = static_cast<TriggerActionKind>(obj["action"].toInt(0));
    t.silenceDurationSec = obj["silenceDurationSec"].toInt(120);
    t.playAnthemAfter = obj["playAnthemAfter"].toBool(true);
    t.anthemFilePath = obj["anthemFilePath"].toString();
    return t;
}

QJsonObject AudioLibraryItem::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["category"] = category;
    obj["filePath"] = filePath;
    obj["isBuiltIn"] = isBuiltIn;
    obj["builtInTone"] = static_cast<int>(builtInTone);
    obj["builtInDurationSec"] = builtInDurationSec;
    return obj;
}

AudioLibraryItem AudioLibraryItem::fromJson(const QJsonObject& obj) {
    AudioLibraryItem item;
    item.id = obj["id"].toString();
    if (item.id.isEmpty()) {
        item.id = CanvasElementData::createId();
    }
    item.title = obj["title"].toString();
    item.category = obj["category"].toString();
    item.filePath = obj["filePath"].toString();
    item.isBuiltIn = obj["isBuiltIn"].toBool(false);
    item.builtInTone = static_cast<BuiltInToneKind>(obj["builtInTone"].toInt(0));
    item.builtInDurationSec = obj["builtInDurationSec"].toInt(15);
    return item;
}

QJsonObject ProjectData::toJson() const {
    QJsonObject obj;
    obj["projectTitle"] = projectTitle;
    obj["schoolName"] = schoolName;
    obj["activePosterIndex"] = activePosterIndex;

    QJsonArray slidesArr;
    for (const auto& s : slides) {
        slidesArr.append(s.toJson());
    }
    obj["slides"] = slidesArr;

    QJsonArray postersArr;
    for (const auto& p : posters) {
        postersArr.append(p.toJson());
    }
    obj["posters"] = postersArr;

    QJsonArray stepsArr;
    for (const auto& st : ceremonySteps) {
        stepsArr.append(st.toJson());
    }
    obj["ceremonySteps"] = stepsArr;

    QJsonArray trigArr;
    for (const auto& tr : triggers) {
        trigArr.append(tr.toJson());
    }
    obj["triggers"] = trigArr;

    QJsonArray audArr;
    for (const auto& au : audioLibrary) {
        audArr.append(au.toJson());
    }
    obj["audioLibrary"] = audArr;

    return obj;
}

ProjectData ProjectData::fromJson(const QJsonObject& obj) {
    ProjectData p;
    p.projectTitle = obj["projectTitle"].toString(QStringLiteral("Okul Tören Projesi"));
    p.schoolName = obj["schoolName"].toString(QStringLiteral("Okulumuz"));
    p.activePosterIndex = obj["activePosterIndex"].toInt(0);

    for (const auto& v : obj["slides"].toArray()) {
        p.slides.append(SlideData::fromJson(v.toObject()));
    }
    for (const auto& v : obj["posters"].toArray()) {
        p.posters.append(PosterDocument::fromJson(v.toObject()));
    }
    for (const auto& v : obj["ceremonySteps"].toArray()) {
        p.ceremonySteps.append(CeremonyStep::fromJson(v.toObject()));
    }
    for (const auto& v : obj["triggers"].toArray()) {
        p.triggers.append(ScheduledTrigger::fromJson(v.toObject()));
    }
    for (const auto& v : obj["audioLibrary"].toArray()) {
        p.audioLibrary.append(AudioLibraryItem::fromJson(v.toObject()));
    }
    return p;
}

QString elementTypeDisplayName(ElementType type) {
    switch (type) {
        case ElementType::Text: return QStringLiteral("Metin Kutusu");
        case ElementType::Shape: return QStringLiteral("Şekil");
        case ElementType::Image: return QStringLiteral("Görsel");
        case ElementType::SvgVector: return QStringLiteral("SVG Vektör");
        case ElementType::Table: return QStringLiteral("Tablo");
        case ElementType::Group: return QStringLiteral("Grup Nesnesi");
        case ElementType::Media: return QStringLiteral("Video / Ses");
        case ElementType::BackgroundPatch: return QStringLiteral("Metin Yama / Kapatıcı");
    }
    return QStringLiteral("Nesne");
}

QString shapeKindDisplayName(ShapeKind kind) {
    switch (kind) {
        case ShapeKind::Rectangle: return QStringLiteral("Dikdörtgen");
        case ShapeKind::RoundedRect: return QStringLiteral("Yuvarlatılmış Kutu");
        case ShapeKind::Ellipse: return QStringLiteral("Daire / Elips");
        case ShapeKind::Triangle: return QStringLiteral("Üçgen");
        case ShapeKind::Diamond: return QStringLiteral("Eşkenar Dörtgen");
        case ShapeKind::Pentagon: return QStringLiteral("Beşgen");
        case ShapeKind::Hexagon: return QStringLiteral("Altıgen");
        case ShapeKind::Star5: return QStringLiteral("5 Köşeli Yıldız");
        case ShapeKind::Star8: return QStringLiteral("8 Köşeli Selçuklu Yıldızı");
        case ShapeKind::CrescentStar: return QStringLiteral("Ay-Yıldız (Türk Bayrağı Motifi)");
        case ShapeKind::ArrowRight: return QStringLiteral("Sağ Ok");
        case ShapeKind::ArrowLeft: return QStringLiteral("Sol Ok");
        case ShapeKind::ArrowUp: return QStringLiteral("Yukarı Ok");
        case ShapeKind::ArrowDown: return QStringLiteral("Aşağı Ok");
        case ShapeKind::Line: return QStringLiteral("Çizgi");
        case ShapeKind::Callout: return QStringLiteral("Konuşma Balonu");
        case ShapeKind::BannerRibbon: return QStringLiteral("Kurdele / Şerit Başlık");
        case ShapeKind::FrameBorder: return QStringLiteral("Dekoratif Tören Çerçevesi");
        case ShapeKind::BadgeRosette: return QStringLiteral("Tören Rozeti / Madalyon");
    }
    return QStringLiteral("Şekil");
}

QString ceremonyStepTypeDisplayName(CeremonyStepType type) {
    switch (type) {
        case CeremonyStepType::Announcement: return QStringLiteral("Sunucu Anonsu");
        case CeremonyStepType::MomentOfSilence: return QStringLiteral("Saygı Duruşu");
        case CeremonyStepType::NationalAnthem: return QStringLiteral("İstiklal Marşı");
        case CeremonyStepType::Siren: return QStringLiteral("Siren / Uyarı Sesi");
        case CeremonyStepType::AudioTrack: return QStringLiteral("Müzik / Ses Kaydı");
        case CeremonyStepType::SpeechOrPoem: return QStringLiteral("Günün Konuşması / Şiir");
        case CeremonyStepType::SlideCue: return QStringLiteral("Sunum / Slayt Gösterimi");
    }
    return QStringLiteral("Tören Adımı");
}

} // namespace OkulToren
