#include "models/DocumentModels.hpp"

#include <algorithm>

namespace OkulToren {

namespace {

QString colorToRgbaHex(const QColor& c) {
    return c.name(QColor::HexArgb);
}

QColor rgbaHexToColor(const QString& s, const QColor& fallback = Qt::transparent) {
    if (s.isEmpty()) return fallback;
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
    a.durationMs = obj["durationMs"].toInt(450);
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
    c.bgColor = rgbaHexToColor(obj["bgColor"].toString(), Qt::white);
    c.textColor = rgbaHexToColor(obj["textColor"].toString(), QColor(15, 23, 42));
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
    if (d.id.isEmpty()) d.id = createId();
    d.name = obj["name"].toString();
    d.type = static_cast<ElementType>(obj["type"].toInt(0));
    d.shapeKind = static_cast<ShapeKind>(obj["shapeKind"].toInt(0));

    const QJsonObject rObj = obj["rect"].toObject();
    d.rect = QRectF(
        rObj["x"].toDouble(120.0),
        rObj["y"].toDouble(120.0),
        rObj["w"].toDouble(360.0),
        rObj["h"].toDouble(120.0));

    d.rotation = obj["rotation"].toDouble(0.0);
    d.opacity = obj["opacity"].toDouble(1.0);
    d.zValue = obj["zValue"].toDouble(0.0);
    d.locked = obj["locked"].toBool(false);
    d.visible = obj["visible"].toBool(true);

    d.text = obj["text"].toString();
    d.fontFamily = obj["fontFamily"].toString(QStringLiteral("DejaVu Sans"));
    d.fontSize = obj["fontSize"].toDouble(32.0);
    d.bold = obj["bold"].toBool(false);
    d.italic = obj["italic"].toBool(false);
    d.underline = obj["underline"].toBool(false);
    d.textColor = rgbaHexToColor(obj["textColor"].toString(), QColor(15, 23, 42));
    d.textAlignment = static_cast<Qt::Alignment>(obj["textAlignment"].toInt(static_cast<int>(Qt::AlignLeft | Qt::AlignVCenter)));
    d.lineSpacing = obj["lineSpacing"].toDouble(1.15);
    d.textShadow = obj["textShadow"].toBool(false);

    d.fillColor = rgbaHexToColor(obj["fillColor"].toString(), Qt::transparent);
    d.fillColor2 = rgbaHexToColor(obj["fillColor2"].toString(), QColor(37, 99, 235));
    d.useGradientFill = obj["useGradientFill"].toBool(false);
    d.strokeColor = rgbaHexToColor(obj["strokeColor"].toString(), Qt::transparent);
    d.strokeWidth = obj["strokeWidth"].toDouble(2.0);
    d.cornerRadius = obj["cornerRadius"].toDouble(12.0);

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
        for (const auto& rVal : obj["cells"].toArray()) {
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
    b.color1 = rgbaHexToColor(obj["color1"].toString(), Qt::white);
    b.color2 = rgbaHexToColor(obj["color2"].toString(), QColor(241, 245, 249));
    b.angleDeg = obj["angleDeg"].toDouble(135.0);
    if (obj.contains("imageData")) {
        b.imageData = QByteArray::fromBase64(obj["imageData"].toString().toLatin1());
        b.imageFormat = obj["imageFormat"].toString(QStringLiteral("PNG"));
    }
    return b;
}

QSizeF SlideData::presetDimensions(PagePreset preset) {
    switch (preset) {
        case PagePreset::Presentation_16_9: return QSizeF(1920.0, 1080.0);
        case PagePreset::Presentation_4_3:  return QSizeF(1440.0, 1080.0);
        case PagePreset::Poster_A4_Portrait:  return QSizeF(1240.0, 1754.0);
        case PagePreset::Poster_A4_Landscape: return QSizeF(1754.0, 1240.0);
        case PagePreset::Poster_A3_Portrait:  return QSizeF(1754.0, 2480.0);
        case PagePreset::Social_Square:       return QSizeF(1080.0, 1080.0);
        case PagePreset::Custom:              return QSizeF(1920.0, 1080.0);
    }
    return QSizeF(1920.0, 1080.0);
}

SlideData SlideData::createBlank(const QString& title, PagePreset preset) {
    SlideData s;
    s.id = CanvasElementData::createId();
    s.title = title;
    s.size = presetDimensions(preset);
    s.background.mode = BackgroundFillMode::Solid;
    s.background.color1 = Qt::white;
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
    if (s.id.isEmpty()) s.id = CanvasElementData::createId();
    s.title = obj["title"].toString(QStringLiteral("Sayfa"));
    s.size = QSizeF(obj["width"].toDouble(1920.0), obj["height"].toDouble(1080.0));
    s.background = BackgroundStyle::fromJson(obj["background"].toObject());
    s.speakerNotes = obj["speakerNotes"].toString();
    s.transition = static_cast<SlideTransitionType>(obj["transition"].toInt(0));
    s.transitionDurationMs = obj["transitionDurationMs"].toInt(400);

    for (const auto& v : obj["elements"].toArray()) {
        s.elements.append(CanvasElementData::fromJson(v.toObject()));
    }
    return s;
}

PosterDocument PosterDocument::fromSlide(const SlideData& slide) {
    PosterDocument p;
    p.id = slide.id;
    p.title = slide.title;
    p.pageSize = slide.size;
    p.background = slide.background;
    p.elements = slide.elements;
    return p;
}

SlideData PosterDocument::toSlide() const {
    SlideData s;
    s.id = id.isEmpty() ? CanvasElementData::createId() : id;
    s.title = title;
    s.size = pageSize;
    s.background = background;
    s.elements = elements;
    return s;
}

QJsonObject PosterDocument::toJson() const {
    return toSlide().toJson();
}

PosterDocument PosterDocument::fromJson(const QJsonObject& obj) {
    return fromSlide(SlideData::fromJson(obj));
}

QJsonObject ImportedAudioTrack::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["title"] = title;
    obj["filePath"] = filePath;
    return obj;
}

ImportedAudioTrack ImportedAudioTrack::fromJson(const QJsonObject& obj) {
    ImportedAudioTrack t;
    t.id = obj["id"].toString();
    if (t.id.isEmpty()) t.id = CanvasElementData::createId();
    t.title = obj["title"].toString();
    t.filePath = obj["filePath"].toString();
    return t;
}

ProjectData ProjectData::createBlankProject(PagePreset preset) {
    ProjectData p;
    p.projectTitle = QStringLiteral("Adsız Tasarım");
    p.pagePreset = preset;
    p.slides = {SlideData::createBlank(QStringLiteral("Sayfa 1"), preset)};
    return p;
}

QJsonObject ProjectData::toJson() const {
    QJsonObject obj;
    obj["projectTitle"] = projectTitle;
    obj["pagePreset"] = static_cast<int>(pagePreset);

    QJsonArray slidesArr;
    for (const auto& s : slides) {
        slidesArr.append(s.toJson());
    }
    obj["slides"] = slidesArr;

    QJsonArray audArr;
    for (const auto& tr : audioTracks) {
        audArr.append(tr.toJson());
    }
    obj["audioTracks"] = audArr;
    return obj;
}

ProjectData ProjectData::fromJson(const QJsonObject& obj) {
    ProjectData p;
    p.projectTitle = obj["projectTitle"].toString(QStringLiteral("Adsız Tasarım"));
    p.pagePreset = static_cast<PagePreset>(obj["pagePreset"].toInt(0));
    for (const auto& v : obj["slides"].toArray()) {
        p.slides.append(SlideData::fromJson(v.toObject()));
    }
    for (const auto& v : obj["audioTracks"].toArray()) {
        p.audioTracks.append(ImportedAudioTrack::fromJson(v.toObject()));
    }
    if (p.slides.isEmpty()) {
        p.slides.append(SlideData::createBlank(QStringLiteral("Sayfa 1"), p.pagePreset));
    }
    return p;
}

QString elementTypeDisplayName(ElementType type) {
    switch (type) {
        case ElementType::Text: return QStringLiteral("Metin");
        case ElementType::Shape: return QStringLiteral("Şekil");
        case ElementType::Image: return QStringLiteral("Fotoğraf");
        case ElementType::SvgVector: return QStringLiteral("Vektör (SVG)");
        case ElementType::Table: return QStringLiteral("Tablo");
        case ElementType::Group: return QStringLiteral("Grup");
        case ElementType::Media: return QStringLiteral("Video / Ses");
        case ElementType::BackgroundPatch: return QStringLiteral(" Silgi Yaması");
    }
    return QStringLiteral("Öğe");
}

QString shapeKindDisplayName(ShapeKind kind) {
    switch (kind) {
        case ShapeKind::Rectangle: return QStringLiteral("Dikdörtgen");
        case ShapeKind::RoundedRect: return QStringLiteral("Yuvarlak Köşeli Kutu");
        case ShapeKind::Ellipse: return QStringLiteral("Daire / Elips");
        case ShapeKind::Triangle: return QStringLiteral("Üçgen");
        case ShapeKind::Diamond: return QStringLiteral("Eşkenar Dörtgen");
        case ShapeKind::Pentagon: return QStringLiteral("Beşgen");
        case ShapeKind::Hexagon: return QStringLiteral("Altıgen");
        case ShapeKind::Star5: return QStringLiteral("5 Köşeli Yıldız");
        case ShapeKind::Star8: return QStringLiteral("8 Köşeli Yıldız");
        case ShapeKind::CrescentStar: return QStringLiteral("Ay-Yıldız");
        case ShapeKind::ArrowRight: return QStringLiteral("Sağ Ok");
        case ShapeKind::ArrowLeft: return QStringLiteral("Sol Ok");
        case ShapeKind::ArrowUp: return QStringLiteral("Yukarı Ok");
        case ShapeKind::ArrowDown: return QStringLiteral("Aşağı Ok");
        case ShapeKind::Line: return QStringLiteral("Çizgi");
        case ShapeKind::Callout: return QStringLiteral("Konuşma Balonu");
        case ShapeKind::BannerRibbon: return QStringLiteral("Şerit / Kurdele");
        case ShapeKind::FrameBorder: return QStringLiteral("Çerçeve");
        case ShapeKind::BadgeRosette: return QStringLiteral("Rozet");
    }
    return QStringLiteral("Şekil");
}

QString pagePresetDisplayName(PagePreset preset) {
    switch (preset) {
        case PagePreset::Presentation_16_9:   return QStringLiteral("Sunum (16:9 Geniş Ekran)");
        case PagePreset::Presentation_4_3:    return QStringLiteral("Sunum (4:3 Klasik)");
        case PagePreset::Poster_A4_Portrait:  return QStringLiteral("Afiş / Belge (A4 Dikey)");
        case PagePreset::Poster_A4_Landscape: return QStringLiteral("Afiş / Belge (A4 Yatay)");
        case PagePreset::Poster_A3_Portrait:  return QStringLiteral("Büyük Afiş (A3 Dikey)");
        case PagePreset::Social_Square:       return QStringLiteral("Kare Görsel (1080 × 1080)");
        case PagePreset::Custom:              return QStringLiteral("Özel Boyut");
    }
    return QStringLiteral("Sayfa");
}

} // namespace OkulToren
