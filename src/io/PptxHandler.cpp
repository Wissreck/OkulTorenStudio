#include "io/PptxHandler.hpp"
#include "canvas/CanvasItems.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"

#include <QBuffer>
#include <QDir>
#include <QFileInfo>
#include <QHash>
#include <QImage>
#include <QPainter>
#include <QTemporaryDir>
#include <pugixml.hpp>
#include <zip.h>

#include <algorithm>
#include <cmath>
#include <sstream>
#include <string>
#include <vector>

namespace OkulToren {

namespace {

constexpr double kEmuPerPoint = 12700.0;

QString localTag(const char* name) {
    const QString s = QString::fromUtf8(name);
    const int idx = s.indexOf(QLatin1Char(':'));
    return (idx >= 0) ? s.mid(idx + 1) : s;
}

pugi::xml_node childLocal(const pugi::xml_node& parent, const QString& wanted) {
    for (pugi::xml_node ch : parent.children()) {
        if (ch.type() == pugi::node_element && localTag(ch.name()) == wanted) {
            return ch;
        }
    }
    return {};
}

QString attrLocal(const pugi::xml_node& node, const QString& wanted) {
    for (pugi::xml_attribute attr : node.attributes()) {
        if (localTag(attr.name()) == wanted) {
            return QString::fromUtf8(attr.as_string());
        }
    }
    return {};
}

QString normalizeZipPath(const QString& baseDir, const QString& relTarget) {
    if (relTarget.isEmpty()) return {};
    if (relTarget.startsWith(QLatin1Char('/'))) {
        return QDir::cleanPath(relTarget.mid(1));
    }
    const QString combined = baseDir.isEmpty() ? relTarget : (baseDir + QLatin1Char('/') + relTarget);
    return QDir::cleanPath(combined);
}

QString parentZipDir(const QString& zipPath) {
    const int slash = zipPath.lastIndexOf(QLatin1Char('/'));
    return (slash >= 0) ? zipPath.left(slash) : QString();
}

QString relsPathForPart(const QString& partZipPath) {
    const QString dir = parentZipDir(partZipPath);
    const QString file = (dir.isEmpty()) ? partZipPath : partZipPath.mid(dir.size() + 1);
    return dir.isEmpty()
        ? QStringLiteral("_rels/%1.rels").arg(file)
        : QStringLiteral("%1/_rels/%2.rels").arg(dir, file);
}

using ZipArchiveMap = QHash<QString, QByteArray>;
using RelsMap = QHash<QString, QString>; // rId -> normalized zip path
using ThemeColorMap = QHash<QString, QColor>;

bool readZipArchive(const QString& zipFilePath, ZipArchiveMap& outFiles, QString* errorMessage) {
    int err = 0;
    zip_t* za = zip_open(zipFilePath.toUtf8().constData(), ZIP_RDONLY, &err);
    if (!za) {
        if (errorMessage) *errorMessage = QStringLiteral("PPTX arşivi açılamadı: ") + zipFilePath;
        return false;
    }

    const zip_int64_t numEntries = zip_get_num_entries(za, 0);
    for (zip_int64_t i = 0; i < numEntries; ++i) {
        struct zip_stat st{};
        if (zip_stat_index(za, static_cast<zip_uint64_t>(i), 0, &st) == 0 && (st.valid & ZIP_STAT_NAME)) {
            QString entryName = QString::fromUtf8(st.name);
            if (entryName.endsWith(QLatin1Char('/'))) continue;
            if (entryName.startsWith(QLatin1Char('/'))) entryName = entryName.mid(1);

            zip_file_t* zf = zip_fopen_index(za, static_cast<zip_uint64_t>(i), 0);
            if (!zf) continue;

            QByteArray content;
            if (st.valid & ZIP_STAT_SIZE) {
                content.reserve(static_cast<qsizetype>(st.size));
            }
            char buf[8192];
            zip_int64_t nRead = 0;
            while ((nRead = zip_fread(zf, buf, sizeof(buf))) > 0) {
                content.append(buf, static_cast<qsizetype>(nRead));
            }
            zip_fclose(zf);
            outFiles.insert(QDir::cleanPath(entryName), content);
        }
    }

    zip_close(za);
    return !outFiles.isEmpty();
}

RelsMap parseRels(const ZipArchiveMap& archive, const QString& partPath) {
    RelsMap map;
    const QString relsPath = relsPathForPart(partPath);
    if (!archive.contains(relsPath)) return map;

    const QByteArray& bytes = archive[relsPath];
    pugi::xml_document doc;
    if (!doc.load_buffer(bytes.constData(), static_cast<size_t>(bytes.size()))) {
        return map;
    }

    const QString baseDir = parentZipDir(partPath);
    pugi::xml_node root = childLocal(doc, QStringLiteral("Relationships"));
    for (pugi::xml_node rel : root.children()) {
        if (localTag(rel.name()) != QStringLiteral("Relationship")) continue;
        const QString id = attrLocal(rel, QStringLiteral("Id"));
        const QString target = attrLocal(rel, QStringLiteral("Target"));
        const QString mode = attrLocal(rel, QStringLiteral("TargetMode"));
        if (!id.isEmpty() && !target.isEmpty()) {
            if (mode.compare(QStringLiteral("External"), Qt::CaseInsensitive) == 0) {
                map.insert(id, target);
            } else {
                map.insert(id, normalizeZipPath(baseDir, target));
            }
        }
    }
    return map;
}

QColor applyColorModifiers(QColor base, const pugi::xml_node& colorNode) {
    if (!base.isValid()) return base;
    float h = 0.0f, s = 0.0f, l = 0.0f, a = 1.0f;
    base.getHslF(&h, &s, &l, &a);

    for (pugi::xml_node mod : colorNode.children()) {
        const QString tag = localTag(mod.name());
        const double val = attrLocal(mod, QStringLiteral("val")).toDouble() / 100000.0;
        if (tag == QStringLiteral("lumMod")) {
            l = static_cast<float>(std::clamp(l * val, 0.0, 1.0));
        } else if (tag == QStringLiteral("lumOff")) {
            l = static_cast<float>(std::clamp(l + val, 0.0, 1.0));
        } else if (tag == QStringLiteral("tint")) {
            base = QColor::fromRgbF(
                base.redF() * val + (1.0 - val),
                base.greenF() * val + (1.0 - val),
                base.blueF() * val + (1.0 - val),
                a);
            base.getHslF(&h, &s, &l, &a);
        } else if (tag == QStringLiteral("shade")) {
            base = QColor::fromRgbF(
                base.redF() * val,
                base.greenF() * val,
                base.blueF() * val,
                a);
            base.getHslF(&h, &s, &l, &a);
        } else if (tag == QStringLiteral("alpha")) {
            a = static_cast<float>(std::clamp(val, 0.0, 1.0));
        }
    }
    return QColor::fromHslF(std::max(0.0f, h), std::clamp(s, 0.0f, 1.0f), std::clamp(l, 0.0f, 1.0f), std::clamp(a, 0.0f, 1.0f));
}

QColor parseOoxmlColorContainer(const pugi::xml_node& container, const ThemeColorMap& theme, const QColor& fallback = Qt::transparent) {
    if (!container) return fallback;

    pugi::xml_node srgb = childLocal(container, QStringLiteral("srgbClr"));
    if (srgb) {
        QColor c(QLatin1Char('#') + attrLocal(srgb, QStringLiteral("val")));
        return applyColorModifiers(c, srgb);
    }

    pugi::xml_node sys = childLocal(container, QStringLiteral("sysClr"));
    if (sys) {
        QString hex = attrLocal(sys, QStringLiteral("lastClr"));
        if (hex.isEmpty()) hex = QStringLiteral("000000");
        QColor c(QLatin1Char('#') + hex);
        return applyColorModifiers(c, sys);
    }

    pugi::xml_node scheme = childLocal(container, QStringLiteral("schemeClr"));
    if (scheme) {
        QString key = attrLocal(scheme, QStringLiteral("val"));
        if (key == QStringLiteral("bg1")) key = QStringLiteral("lt1");
        else if (key == QStringLiteral("tx1")) key = QStringLiteral("dk1");
        else if (key == QStringLiteral("bg2")) key = QStringLiteral("lt2");
        else if (key == QStringLiteral("tx2")) key = QStringLiteral("dk2");
        const QColor base = theme.value(key, QColor(40, 55, 80));
        return applyColorModifiers(base, scheme);
    }

    pugi::xml_node prst = childLocal(container, QStringLiteral("prstClr"));
    if (prst) {
        QColor c(attrLocal(prst, QStringLiteral("val")));
        if (c.isValid()) return applyColorModifiers(c, prst);
    }

    return fallback;
}

ThemeColorMap parseThemeColors(const ZipArchiveMap& archive) {
    ThemeColorMap theme;
    // Sensible Office defaults
    theme["dk1"] = QColor("#000000");
    theme["lt1"] = QColor("#FFFFFF");
    theme["dk2"] = QColor("#1F497D");
    theme["lt2"] = QColor("#EEECE1");
    theme["accent1"] = QColor("#4F81BD");
    theme["accent2"] = QColor("#C0504D");
    theme["accent3"] = QColor("#9BBB59");
    theme["accent4"] = QColor("#8064A2");
    theme["accent5"] = QColor("#4BACC6");
    theme["accent6"] = QColor("#F79646");

    for (auto it = archive.constBegin(); it != archive.constEnd(); ++it) {
        if (it.key().startsWith(QStringLiteral("ppt/theme/theme")) && it.key().endsWith(QStringLiteral(".xml"))) {
            pugi::xml_document doc;
            if (!doc.load_buffer(it.value().constData(), static_cast<size_t>(it.value().size()))) continue;
            pugi::xml_node root = childLocal(doc, QStringLiteral("theme"));
            pugi::xml_node elems = childLocal(root, QStringLiteral("themeElements"));
            pugi::xml_node clrScheme = childLocal(elems, QStringLiteral("clrScheme"));
            for (pugi::xml_node cNode : clrScheme.children()) {
                if (cNode.type() != pugi::node_element) continue;
                const QString name = localTag(cNode.name());
                const QColor col = parseOoxmlColorContainer(cNode, theme, theme.value(name));
                if (col.isValid()) {
                    theme[name] = col;
                }
            }
            break;
        }
    }
    return theme;
}

struct PlaceholderMap {
    QHash<QString, QRectF> byKey; // "type:idx" or "type:" -> logical rect
};

QRectF parseXfrmRect(const pugi::xml_node& xfrm, double emuToX, double emuToY, bool* foundOut = nullptr) {
    if (!xfrm) {
        if (foundOut) *foundOut = false;
        return {};
    }
    pugi::xml_node off = childLocal(xfrm, QStringLiteral("off"));
    pugi::xml_node ext = childLocal(xfrm, QStringLiteral("ext"));
    if (!off || !ext) {
        if (foundOut) *foundOut = false;
        return {};
    }
    if (foundOut) *foundOut = true;
    const double x = attrLocal(off, QStringLiteral("x")).toLongLong() * emuToX;
    const double y = attrLocal(off, QStringLiteral("y")).toLongLong() * emuToY;
    const double w = std::max(4.0, attrLocal(ext, QStringLiteral("cx")).toLongLong() * emuToX);
    const double h = std::max(4.0, attrLocal(ext, QStringLiteral("cy")).toLongLong() * emuToY);
    return QRectF(x, y, w, h);
}

bool parseSlideBackgroundNode(
    const pugi::xml_node& sldOrLayoutRoot,
    const ZipArchiveMap& archive,
    const RelsMap& rels,
    const ThemeColorMap& theme,
    BackgroundStyle& outBg) {
    pugi::xml_node cSld = childLocal(sldOrLayoutRoot, QStringLiteral("cSld"));
    pugi::xml_node bg = childLocal(cSld, QStringLiteral("bg"));
    if (!bg) return false;

    pugi::xml_node bgPr = childLocal(bg, QStringLiteral("bgPr"));
    pugi::xml_node bgRef = childLocal(bg, QStringLiteral("bgRef"));
    const pugi::xml_node propNode = bgPr ? bgPr : bgRef;
    if (!propNode) return false;

    pugi::xml_node solid = childLocal(propNode, QStringLiteral("solidFill"));
    if (solid) {
        outBg.mode = BackgroundFillMode::Solid;
        outBg.color1 = parseOoxmlColorContainer(solid, theme, Qt::white);
        return true;
    }

    pugi::xml_node grad = childLocal(propNode, QStringLiteral("gradFill"));
    if (grad) {
        pugi::xml_node gsLst = childLocal(grad, QStringLiteral("gsLst"));
        QVector<QColor> stops;
        for (pugi::xml_node gs : gsLst.children()) {
            if (localTag(gs.name()) == QStringLiteral("gs")) {
                stops.append(parseOoxmlColorContainer(gs, theme, Qt::white));
            }
        }
        if (!stops.isEmpty()) {
            outBg.mode = BackgroundFillMode::LinearGradient;
            outBg.color1 = stops.first();
            outBg.color2 = stops.last();
            return true;
        }
    }

    pugi::xml_node blipFill = childLocal(propNode, QStringLiteral("blipFill"));
    if (blipFill) {
        pugi::xml_node blip = childLocal(blipFill, QStringLiteral("blip"));
        const QString rId = attrLocal(blip, QStringLiteral("embed"));
        const QString mediaPath = rels.value(rId);
        if (!mediaPath.isEmpty() && archive.contains(mediaPath)) {
            outBg.mode = BackgroundFillMode::Image;
            outBg.imageData = archive.value(mediaPath);
            outBg.imageFormat = QFileInfo(mediaPath).suffix().toUpper();
            return true;
        }
    }

    if (bgRef) {
        const QColor c = parseOoxmlColorContainer(bgRef, theme, Qt::transparent);
        if (c.alpha() > 0) {
            outBg.mode = BackgroundFillMode::Solid;
            outBg.color1 = c;
            return true;
        }
    }
    return false;
}

void collectPlaceholdersFromPart(
    const ZipArchiveMap& archive,
    const QString& partPath,
    double emuToX,
    double emuToY,
    PlaceholderMap& ioMap) {
    if (partPath.isEmpty() || !archive.contains(partPath)) return;
    pugi::xml_document doc;
    const QByteArray& bytes = archive[partPath];
    if (!doc.load_buffer(bytes.constData(), static_cast<size_t>(bytes.size()))) return;

    pugi::xml_node root = doc.first_child();
    pugi::xml_node cSld = childLocal(root, QStringLiteral("cSld"));
    pugi::xml_node spTree = childLocal(cSld, QStringLiteral("spTree"));
    for (pugi::xml_node sp : spTree.children()) {
        if (localTag(sp.name()) != QStringLiteral("sp")) continue;
        pugi::xml_node nvSpPr = childLocal(sp, QStringLiteral("nvSpPr"));
        pugi::xml_node nvPr = childLocal(nvSpPr, QStringLiteral("nvPr"));
        pugi::xml_node ph = childLocal(nvPr, QStringLiteral("ph"));
        if (!ph) continue;

        pugi::xml_node spPr = childLocal(sp, QStringLiteral("spPr"));
        pugi::xml_node xfrm = childLocal(spPr, QStringLiteral("xfrm"));
        bool ok = false;
        const QRectF r = parseXfrmRect(xfrm, emuToX, emuToY, &ok);
        if (!ok) continue;

        const QString type = attrLocal(ph, QStringLiteral("type"));
        const QString idx = attrLocal(ph, QStringLiteral("idx"));
        if (!idx.isEmpty()) {
            ioMap.byKey.insert(QStringLiteral("idx:") + idx, r);
        }
        if (!type.isEmpty()) {
            ioMap.byKey.insert(QStringLiteral("type:") + type, r);
        }
    }
}

ShapeKind mapPrstGeomToShapeKind(const QString& prst) {
    if (prst == QStringLiteral("roundRect") || prst == QStringLiteral("snipRoundRect")) return ShapeKind::RoundedRect;
    if (prst == QStringLiteral("ellipse") || prst == QStringLiteral("donut")) return ShapeKind::Ellipse;
    if (prst == QStringLiteral("triangle") || prst == QStringLiteral("rtTriangle")) return ShapeKind::Triangle;
    if (prst == QStringLiteral("diamond")) return ShapeKind::Diamond;
    if (prst == QStringLiteral("pentagon")) return ShapeKind::Pentagon;
    if (prst == QStringLiteral("hexagon")) return ShapeKind::Hexagon;
    if (prst == QStringLiteral("star5")) return ShapeKind::Star5;
    if (prst == QStringLiteral("star8") || prst == QStringLiteral("star10") || prst == QStringLiteral("star12")) return ShapeKind::Star8;
    if (prst == QStringLiteral("moon") || prst == QStringLiteral("crescent")) return ShapeKind::CrescentStar;
    if (prst == QStringLiteral("rightArrow") || prst == QStringLiteral("stripedRightArrow")) return ShapeKind::ArrowRight;
    if (prst == QStringLiteral("leftArrow")) return ShapeKind::ArrowLeft;
    if (prst == QStringLiteral("upArrow")) return ShapeKind::ArrowUp;
    if (prst == QStringLiteral("downArrow")) return ShapeKind::ArrowDown;
    if (prst == QStringLiteral("line") || prst.startsWith(QStringLiteral("straightConnector"))) return ShapeKind::Line;
    if (prst.contains(QStringLiteral("Callout"), Qt::CaseInsensitive)) return ShapeKind::Callout;
    if (prst.contains(QStringLiteral("ribbon"), Qt::CaseInsensitive) || prst == QStringLiteral("chevron")) return ShapeKind::BannerRibbon;
    if (prst == QStringLiteral("frame") || prst == QStringLiteral("halfFrame")) return ShapeKind::FrameBorder;
    if (prst == QStringLiteral("star24") || prst == QStringLiteral("star16") || prst == QStringLiteral("seal24")) return ShapeKind::BadgeRosette;
    return ShapeKind::Rectangle;
}

QString shapeKindToPrstGeom(ShapeKind kind) {
    switch (kind) {
        case ShapeKind::Rectangle:     return QStringLiteral("rect");
        case ShapeKind::RoundedRect:   return QStringLiteral("roundRect");
        case ShapeKind::Ellipse:       return QStringLiteral("ellipse");
        case ShapeKind::Triangle:      return QStringLiteral("triangle");
        case ShapeKind::Diamond:       return QStringLiteral("diamond");
        case ShapeKind::Pentagon:      return QStringLiteral("pentagon");
        case ShapeKind::Hexagon:       return QStringLiteral("hexagon");
        case ShapeKind::Star5:         return QStringLiteral("star5");
        case ShapeKind::Star8:         return QStringLiteral("star8");
        case ShapeKind::CrescentStar:  return QStringLiteral("moon");
        case ShapeKind::ArrowRight:    return QStringLiteral("rightArrow");
        case ShapeKind::ArrowLeft:     return QStringLiteral("leftArrow");
        case ShapeKind::ArrowUp:       return QStringLiteral("upArrow");
        case ShapeKind::ArrowDown:     return QStringLiteral("downArrow");
        case ShapeKind::Line:          return QStringLiteral("line");
        case ShapeKind::Callout:       return QStringLiteral("wedgeRoundRectCallout");
        case ShapeKind::BannerRibbon:  return QStringLiteral("ribbon2");
        case ShapeKind::FrameBorder:   return QStringLiteral("frame");
        case ShapeKind::BadgeRosette:  return QStringLiteral("star24");
    }
    return QStringLiteral("rect");
}

void parseTxBodyIntoElement(
    const pugi::xml_node& txBody,
    const ThemeColorMap& theme,
    double ptToLogicalPx,
    CanvasElementData& el,
    bool isTitlePlaceholder = false) {
    if (!txBody) return;

    QStringList paragraphTexts;
    bool styleCaptured = false;

    for (pugi::xml_node p : txBody.children()) {
        if (localTag(p.name()) != QStringLiteral("p")) continue;

        pugi::xml_node pPr = childLocal(p, QStringLiteral("pPr"));
        QString bulletPrefix;
        if (pPr) {
            pugi::xml_node buChar = childLocal(pPr, QStringLiteral("buChar"));
            if (buChar) {
                const QString ch = attrLocal(buChar, QStringLiteral("char"));
                if (!ch.isEmpty()) bulletPrefix = ch + QLatin1Char(' ');
            }
        }

        QString lineStr;
        for (pugi::xml_node run : p.children()) {
            const QString rTag = localTag(run.name());
            if (rTag == QStringLiteral("r") || rTag == QStringLiteral("fld")) {
                pugi::xml_node rPr = childLocal(run, QStringLiteral("rPr"));
                pugi::xml_node tNode = childLocal(run, QStringLiteral("t"));
                const QString chunk = QString::fromUtf8(tNode.text().as_string());
                lineStr += chunk;

                if (!styleCaptured && !chunk.trimmed().isEmpty()) {
                    styleCaptured = true;
                    if (pPr) {
                        const QString algn = attrLocal(pPr, QStringLiteral("algn"));
                        if (algn == QStringLiteral("ctr")) el.textAlignment = Qt::AlignCenter;
                        else if (algn == QStringLiteral("r")) el.textAlignment = Qt::AlignRight | Qt::AlignVCenter;
                        else el.textAlignment = Qt::AlignLeft | Qt::AlignVCenter;
                    }
                    if (rPr) {
                        const double szHunPt = attrLocal(rPr, QStringLiteral("sz")).toDouble();
                        if (szHunPt > 0.0) {
                            el.fontSize = std::clamp((szHunPt / 100.0) * ptToLogicalPx, 8.0, 240.0);
                        } else {
                            el.fontSize = (isTitlePlaceholder ? 44.0 : 24.0);
                        }
                        const QString bAttr = attrLocal(rPr, QStringLiteral("b"));
                        el.bold = (bAttr == QStringLiteral("1") || bAttr == QStringLiteral("true"));
                        const QString iAttr = attrLocal(rPr, QStringLiteral("i"));
                        el.italic = (iAttr == QStringLiteral("1") || iAttr == QStringLiteral("true"));
                        const QString uAttr = attrLocal(rPr, QStringLiteral("u"));
                        el.underline = (!uAttr.isEmpty() && uAttr != QStringLiteral("none"));

                        pugi::xml_node solid = childLocal(rPr, QStringLiteral("solidFill"));
                        if (solid) {
                            const QColor tc = parseOoxmlColorContainer(solid, theme, el.textColor);
                            if (tc.alpha() > 0) el.textColor = tc;
                        } else {
                            el.textColor = theme.value(QStringLiteral("dk1"), QColor(25, 30, 40));
                        }

                        pugi::xml_node latin = childLocal(rPr, QStringLiteral("latin"));
                        const QString typeface = attrLocal(latin, QStringLiteral("typeface"));
                        if (!typeface.isEmpty() && !typeface.startsWith(QLatin1Char('+'))) {
                            el.fontFamily = typeface;
                        }
                    } else {
                        el.fontSize = isTitlePlaceholder ? 44.0 : 24.0;
                    }
                }
            } else if (rTag == QStringLiteral("br")) {
                lineStr += QLatin1Char('\n');
            }
        }

        if (!lineStr.isEmpty() || !paragraphTexts.isEmpty()) {
            paragraphTexts << (lineStr.trimmed().isEmpty() ? QString() : (bulletPrefix + lineStr));
        }
    }

    while (!paragraphTexts.isEmpty() && paragraphTexts.last().isEmpty()) {
        paragraphTexts.removeLast();
    }
    el.text = paragraphTexts.join(QLatin1Char('\n'));
}

struct GroupTransformContext {
    // Maps EMU coordinate p inside group child space to logical canvas pixels
    QRectF chRectEmu;
    QRectF destRectLogic;
    bool active = false;

    QRectF mapEmuRect(double emuX, double emuY, double emuW, double emuH, double defaultEmuToX, double defaultEmuToY) const {
        if (!active || chRectEmu.width() <= 1.0 || chRectEmu.height() <= 1.0) {
            return QRectF(emuX * defaultEmuToX, emuY * defaultEmuToY,
                          std::max(4.0, emuW * defaultEmuToX), std::max(4.0, emuH * defaultEmuToY));
        }
        const double sx = destRectLogic.width() / chRectEmu.width();
        const double sy = destRectLogic.height() / chRectEmu.height();
        return QRectF(
            destRectLogic.x() + (emuX - chRectEmu.x()) * sx,
            destRectLogic.y() + (emuY - chRectEmu.y()) * sy,
            std::max(4.0, emuW * sx),
            std::max(4.0, emuH * sy));
    }
};

} // namespace

bool PptxHandler::importPresentation(
    const QString& filePath,
    QVector<SlideData>& outSlides,
    QString* errorMessage) {
    const QFileInfo inFi(filePath);
    if (!inFi.exists()) {
        if (errorMessage) *errorMessage = QStringLiteral("Sunum dosyası bulunamadı: ") + filePath;
        return false;
    }

    QTemporaryDir tempWorkDir;
    QString effectivePptxPath = inFi.absoluteFilePath();
    const QString suffix = inFi.suffix().toLower();

    // Seamless .ppt and .odp support via LibreOfficeBridge -> .pptx
    if (suffix == QStringLiteral("ppt") || suffix == QStringLiteral("odp")) {
        const QString converted = LibreOfficeBridge::convertDocument(
            inFi.absoluteFilePath(), QStringLiteral("pptx"), tempWorkDir.path(), errorMessage);
        if (converted.isEmpty()) {
            return false;
        }
        effectivePptxPath = converted;
    }

    ZipArchiveMap archive;
    if (!readZipArchive(effectivePptxPath, archive, errorMessage)) {
        return false;
    }

    if (!archive.contains(QStringLiteral("ppt/presentation.xml"))) {
        if (errorMessage) *errorMessage = QStringLiteral("ppt/presentation.xml bulunamadı.");
        return false;
    }

    const ThemeColorMap theme = parseThemeColors(archive);
    const RelsMap presRels = parseRels(archive, QStringLiteral("ppt/presentation.xml"));

    pugi::xml_document presDoc;
    const QByteArray& presBytes = archive[QStringLiteral("ppt/presentation.xml")];
    if (!presDoc.load_buffer(presBytes.constData(), static_cast<size_t>(presBytes.size()))) {
        if (errorMessage) *errorMessage = QStringLiteral("presentation.xml ayrıştırılamadı.");
        return false;
    }

    pugi::xml_node presRoot = childLocal(presDoc, QStringLiteral("presentation"));
    pugi::xml_node sldSz = childLocal(presRoot, QStringLiteral("sldSz"));
    double slideCxEmu = attrLocal(sldSz, QStringLiteral("cx")).toDouble();
    double slideCyEmu = attrLocal(sldSz, QStringLiteral("cy")).toDouble();
    if (slideCxEmu <= 1000.0 || slideCyEmu <= 1000.0) {
        slideCxEmu = 12192000.0; // Standard 16:9 widescreen 13.333 x 7.5 in
        slideCyEmu = 6858000.0;
    }

    const double aspect = slideCxEmu / slideCyEmu;
    const QSizeF logicalSize = (aspect >= 1.0)
        ? QSizeF(1920.0, std::round(1920.0 / aspect))
        : QSizeF(1240.0, std::round(1240.0 / aspect));

    const double emuToX = logicalSize.width() / slideCxEmu;
    const double emuToY = logicalSize.height() / slideCyEmu;
    const double slidePtHeight = slideCyEmu / kEmuPerPoint;
    const double ptToLogicalPx = (slidePtHeight > 1.0) ? (logicalSize.height() / slidePtHeight) : 2.0;

    // Collect ordered slide zip paths
    QStringList slidePaths;
    pugi::xml_node sldIdLst = childLocal(presRoot, QStringLiteral("sldIdLst"));
    for (pugi::xml_node sldId : sldIdLst.children()) {
        if (localTag(sldId.name()) != QStringLiteral("sldId")) continue;
        const QString rId = attrLocal(sldId, QStringLiteral("id"));
        const QString path = presRels.value(rId);
        if (!path.isEmpty() && archive.contains(path)) {
            slidePaths.append(path);
        }
    }

    // Fallback if sldIdLst missing
    if (slidePaths.isEmpty()) {
        for (int i = 1; i <= 500; ++i) {
            const QString candidate = QStringLiteral("ppt/slides/slide%1.xml").arg(i);
            if (archive.contains(candidate)) slidePaths.append(candidate);
        }
    }

    // Lazy LibreOffice PDF render cache for 100% fidelity SmartArt / Chart / Equation graphicFrames
    QString cachedHelperPdfPath;
    auto ensureHelperPdf = [&]() -> QString {
        if (!cachedHelperPdfPath.isEmpty()) return cachedHelperPdfPath;
        if (!LibreOfficeBridge::isAvailable()) return {};
        cachedHelperPdfPath = LibreOfficeBridge::convertDocument(
            effectivePptxPath, QStringLiteral("pdf"), tempWorkDir.path(), nullptr);
        return cachedHelperPdfPath;
    };

    outSlides.clear();

    for (int slideIndex = 0; slideIndex < slidePaths.size(); ++slideIndex) {
        const QString& slideZipPath = slidePaths[slideIndex];
        const QByteArray& slideBytes = archive[slideZipPath];
        pugi::xml_document slideDoc;
        if (!slideDoc.load_buffer(slideBytes.constData(), static_cast<size_t>(slideBytes.size()))) {
            continue;
        }

        SlideData slide = SlideData::createDefault(QStringLiteral("Slayt %1").arg(slideIndex + 1));
        slide.size = logicalSize;
        slide.background.mode = BackgroundFillMode::Solid;
        slide.background.color1 = theme.value(QStringLiteral("lt1"), Qt::white);

        const RelsMap slideRels = parseRels(archive, slideZipPath);

        // Locate slideLayout and slideMaster for placeholder geometry & inherited background
        QString layoutPath;
        QString notesPath;
        for (auto it = slideRels.constBegin(); it != slideRels.constEnd(); ++it) {
            if (it.value().contains(QStringLiteral("slideLayouts/"))) layoutPath = it.value();
            else if (it.value().contains(QStringLiteral("notesSlides/"))) notesPath = it.value();
        }

        QString masterPath;
        RelsMap layoutRels;
        if (!layoutPath.isEmpty()) {
            layoutRels = parseRels(archive, layoutPath);
            for (auto it = layoutRels.constBegin(); it != layoutRels.constEnd(); ++it) {
                if (it.value().contains(QStringLiteral("slideMasters/"))) {
                    masterPath = it.value();
                    break;
                }
            }
        }

        PlaceholderMap phMap;
        if (!masterPath.isEmpty()) {
            collectPlaceholdersFromPart(archive, masterPath, emuToX, emuToY, phMap);
            const RelsMap masterRels = parseRels(archive, masterPath);
            pugi::xml_document mDoc;
            if (mDoc.load_buffer(archive[masterPath].constData(), static_cast<size_t>(archive[masterPath].size()))) {
                parseSlideBackgroundNode(mDoc.first_child(), archive, masterRels, theme, slide.background);
            }
        }
        if (!layoutPath.isEmpty()) {
            collectPlaceholdersFromPart(archive, layoutPath, emuToX, emuToY, phMap);
            pugi::xml_document lDoc;
            if (lDoc.load_buffer(archive[layoutPath].constData(), static_cast<size_t>(archive[layoutPath].size()))) {
                parseSlideBackgroundNode(lDoc.first_child(), archive, layoutRels, theme, slide.background);
            }
        }

        pugi::xml_node sldRoot = slideDoc.first_child();
        parseSlideBackgroundNode(sldRoot, archive, slideRels, theme, slide.background);

        // Parse Slide Transition
        pugi::xml_node transNode = childLocal(sldRoot, QStringLiteral("transition"));
        if (transNode) {
            if (childLocal(transNode, QStringLiteral("push"))) slide.transition = SlideTransitionType::PushLeft;
            else if (childLocal(transNode, QStringLiteral("wipe"))) slide.transition = SlideTransitionType::WipeRight;
            else if (childLocal(transNode, QStringLiteral("zoom"))) slide.transition = SlideTransitionType::ZoomIn;
            else slide.transition = SlideTransitionType::Fade;
        }

        // Parse Speaker Notes if present
        if (!notesPath.isEmpty() && archive.contains(notesPath)) {
            pugi::xml_document nDoc;
            if (nDoc.load_buffer(archive[notesPath].constData(), static_cast<size_t>(archive[notesPath].size()))) {
                pugi::xml_node nRoot = nDoc.first_child();
                pugi::xml_node nCSld = childLocal(nRoot, QStringLiteral("cSld"));
                pugi::xml_node nTree = childLocal(nCSld, QStringLiteral("spTree"));
                QStringList noteChunks;
                for (pugi::xml_node sp : nTree.children()) {
                    if (localTag(sp.name()) != QStringLiteral("sp")) continue;
                    pugi::xml_node nvSpPr = childLocal(sp, QStringLiteral("nvSpPr"));
                    pugi::xml_node nvPr = childLocal(nvSpPr, QStringLiteral("nvPr"));
                    pugi::xml_node ph = childLocal(nvPr, QStringLiteral("ph"));
                    if (ph && attrLocal(ph, QStringLiteral("type")) == QStringLiteral("sldNum")) continue;

                    CanvasElementData tempEl;
                    parseTxBodyIntoElement(childLocal(sp, QStringLiteral("txBody")), theme, ptToLogicalPx, tempEl);
                    if (!tempEl.text.trimmed().isEmpty()) {
                        noteChunks << tempEl.text.trimmed();
                    }
                }
                slide.speakerNotes = noteChunks.join(QStringLiteral("\n\n"));
            }
        }

        double zCounter = 1.0;

        auto parseShapeTree = [&](auto& self,
                                  const pugi::xml_node& treeNode,
                                  const GroupTransformContext& grpCtx,
                                  QVector<CanvasElementData>& targetList) -> void {
            for (pugi::xml_node item : treeNode.children()) {
                if (item.type() != pugi::node_element) continue;
                const QString tag = localTag(item.name());

                auto readMappedXfrm = [&](const pugi::xml_node& xfrmNode, bool* okOut, double* rotOut) -> QRectF {
                    if (rotOut) *rotOut = 0.0;
                    if (!xfrmNode) {
                        if (okOut) *okOut = false;
                        return {};
                    }
                    if (rotOut) {
                        const double rawRot = attrLocal(xfrmNode, QStringLiteral("rot")).toDouble();
                        *rotOut = rawRot / 60000.0;
                    }
                    pugi::xml_node off = childLocal(xfrmNode, QStringLiteral("off"));
                    pugi::xml_node ext = childLocal(xfrmNode, QStringLiteral("ext"));
                    if (!off || !ext) {
                        if (okOut) *okOut = false;
                        return {};
                    }
                    if (okOut) *okOut = true;
                    return grpCtx.mapEmuRect(
                        attrLocal(off, QStringLiteral("x")).toDouble(),
                        attrLocal(off, QStringLiteral("y")).toDouble(),
                        attrLocal(ext, QStringLiteral("cx")).toDouble(),
                        attrLocal(ext, QStringLiteral("cy")).toDouble(),
                        emuToX, emuToY);
                };

                if (tag == QStringLiteral("sp") || tag == QStringLiteral("cxnSp")) {
                    pugi::xml_node nvContainer = childLocal(item, tag == QStringLiteral("sp") ? QStringLiteral("nvSpPr") : QStringLiteral("nvCxnSpPr"));
                    pugi::xml_node cNvPr = childLocal(nvContainer, QStringLiteral("cNvPr"));
                    pugi::xml_node nvPr = childLocal(nvContainer, QStringLiteral("nvPr"));
                    pugi::xml_node ph = childLocal(nvPr, QStringLiteral("ph"));
                    pugi::xml_node spPr = childLocal(item, QStringLiteral("spPr"));
                    pugi::xml_node txBody = childLocal(item, QStringLiteral("txBody"));

                    bool hasXfrm = false;
                    double rotDeg = 0.0;
                    QRectF rectLogic = readMappedXfrm(childLocal(spPr, QStringLiteral("xfrm")), &hasXfrm, &rotDeg);

                    bool isTitlePh = false;
                    if (ph) {
                        const QString phType = attrLocal(ph, QStringLiteral("type"));
                        const QString phIdx = attrLocal(ph, QStringLiteral("idx"));
                        isTitlePh = (phType == QStringLiteral("title") || phType == QStringLiteral("ctrTitle"));
                        if (!hasXfrm) {
                            if (!phIdx.isEmpty() && phMap.byKey.contains(QStringLiteral("idx:") + phIdx)) {
                                rectLogic = phMap.byKey.value(QStringLiteral("idx:") + phIdx);
                                hasXfrm = true;
                            } else if (!phType.isEmpty() && phMap.byKey.contains(QStringLiteral("type:") + phType)) {
                                rectLogic = phMap.byKey.value(QStringLiteral("type:") + phType);
                                hasXfrm = true;
                            } else {
                                rectLogic = isTitlePh ? QRectF(120, 80, 1680, 180) : QRectF(120, 290, 1680, 660);
                                hasXfrm = true;
                            }
                        }
                    }
                    if (!hasXfrm) continue;

                    CanvasElementData el;
                    el.id = CanvasElementData::createId();
                    el.name = attrLocal(cNvPr, QStringLiteral("name"));
                    el.rect = rectLogic;
                    el.rotation = rotDeg;
                    el.zValue = zCounter++;
                    el.textColor = (slide.background.color1.lightness() < 128) ? Qt::white : QColor(25, 30, 40);

                    pugi::xml_node prstGeom = childLocal(spPr, QStringLiteral("prstGeom"));
                    const QString prst = prstGeom ? attrLocal(prstGeom, QStringLiteral("prst")) : QStringLiteral("rect");
                    el.shapeKind = (tag == QStringLiteral("cxnSp")) ? ShapeKind::Line : mapPrstGeomToShapeKind(prst);

                    // Fill
                    bool hasVisibleShapeStyle = false;
                    pugi::xml_node solidFill = childLocal(spPr, QStringLiteral("solidFill"));
                    pugi::xml_node gradFill = childLocal(spPr, QStringLiteral("gradFill"));
                    if (solidFill) {
                        el.fillColor = parseOoxmlColorContainer(solidFill, theme, Qt::transparent);
                        hasVisibleShapeStyle = (el.fillColor.alpha() > 0);
                    } else if (gradFill) {
                        pugi::xml_node gsLst = childLocal(gradFill, QStringLiteral("gsLst"));
                        QVector<QColor> stops;
                        for (pugi::xml_node gs : gsLst.children()) {
                            if (localTag(gs.name()) == QStringLiteral("gs")) {
                                stops.append(parseOoxmlColorContainer(gs, theme, Qt::transparent));
                            }
                        }
                        if (stops.size() >= 2) {
                            el.useGradientFill = true;
                            el.fillColor = stops.first();
                            el.fillColor2 = stops.last();
                            hasVisibleShapeStyle = true;
                        }
                    }

                    // Stroke / Line
                    pugi::xml_node ln = childLocal(spPr, QStringLiteral("ln"));
                    if (ln && !childLocal(ln, QStringLiteral("noFill"))) {
                        pugi::xml_node lnSolid = childLocal(ln, QStringLiteral("solidFill"));
                        if (lnSolid) {
                            el.strokeColor = parseOoxmlColorContainer(lnSolid, theme, Qt::transparent);
                            const double wEmu = attrLocal(ln, QStringLiteral("w")).toDouble();
                            el.strokeWidth = (wEmu > 0.0) ? std::max(1.0, (wEmu / kEmuPerPoint) * ptToLogicalPx * 0.65) : 2.0;
                            if (el.strokeColor.alpha() > 0) hasVisibleShapeStyle = true;
                        }
                    }

                    parseTxBodyIntoElement(txBody, theme, ptToLogicalPx, el, isTitlePh);

                    // Classify pure text boxes vs geometric shapes
                    const bool isTextBoxAttr = (attrLocal(childLocal(nvContainer, QStringLiteral("cNvSpPr")), QStringLiteral("txBox")) == QStringLiteral("1"));
                    if ((isTextBoxAttr || ph || (!hasVisibleShapeStyle && el.shapeKind == ShapeKind::Rectangle)) && !el.text.isEmpty()) {
                        el.type = ElementType::Text;
                    } else if (hasVisibleShapeStyle || el.shapeKind != ShapeKind::Rectangle || !el.text.isEmpty()) {
                        el.type = ElementType::Shape;
                    } else {
                        continue; // empty invisible placeholder
                    }

                    if (isTitlePh && !el.text.trimmed().isEmpty()) {
                        slide.title = el.text.section(QLatin1Char('\n'), 0, 0).left(48);
                    }

                    targetList.append(el);
                } else if (tag == QStringLiteral("pic")) {
                    pugi::xml_node nvPicPr = childLocal(item, QStringLiteral("nvPicPr"));
                    pugi::xml_node cNvPr = childLocal(nvPicPr, QStringLiteral("cNvPr"));
                    pugi::xml_node nvPr = childLocal(nvPicPr, QStringLiteral("nvPr"));
                    pugi::xml_node spPr = childLocal(item, QStringLiteral("spPr"));
                    pugi::xml_node blipFill = childLocal(item, QStringLiteral("blipFill"));

                    bool hasXfrm = false;
                    double rotDeg = 0.0;
                    const QRectF rectLogic = readMappedXfrm(childLocal(spPr, QStringLiteral("xfrm")), &hasXfrm, &rotDeg);
                    if (!hasXfrm) continue;

                    // Check if pic is actually an embedded video/audio frame
                    pugi::xml_node vidNode = childLocal(nvPr, QStringLiteral("videoFile"));
                    pugi::xml_node audNode = childLocal(nvPr, QStringLiteral("audioFile"));
                    if (vidNode || audNode) {
                        const QString mediaRId = attrLocal(vidNode ? vidNode : audNode, QStringLiteral("link"));
                        const QString mZipPath = slideRels.value(mediaRId);
                        CanvasElementData medEl;
                        medEl.id = CanvasElementData::createId();
                        medEl.name = attrLocal(cNvPr, QStringLiteral("name"));
                        medEl.type = ElementType::Media;
                        medEl.rect = rectLogic;
                        medEl.mediaIsVideo = static_cast<bool>(vidNode);
                        medEl.mediaPath = mZipPath;
                        medEl.zValue = zCounter++;
                        targetList.append(medEl);
                        continue;
                    }

                    pugi::xml_node blip = childLocal(blipFill, QStringLiteral("blip"));
                    const QString rId = attrLocal(blip, QStringLiteral("embed"));
                    const QString mediaZipPath = slideRels.value(rId);
                    if (mediaZipPath.isEmpty() || !archive.contains(mediaZipPath)) continue;

                    CanvasElementData imgEl;
                    imgEl.id = CanvasElementData::createId();
                    imgEl.name = attrLocal(cNvPr, QStringLiteral("name"));
                    imgEl.type = ElementType::Image;
                    imgEl.rect = rectLogic;
                    imgEl.rotation = rotDeg;
                    imgEl.cornerRadius = 0.0;
                    imgEl.imageData = archive.value(mediaZipPath);
                    imgEl.imageFormat = QFileInfo(mediaZipPath).suffix().toUpper();
                    imgEl.zValue = zCounter++;

                    pugi::xml_node srcRect = childLocal(blipFill, QStringLiteral("srcRect"));
                    if (srcRect) {
                        const double l = attrLocal(srcRect, QStringLiteral("l")).toDouble() / 100000.0;
                        const double t = attrLocal(srcRect, QStringLiteral("t")).toDouble() / 100000.0;
                        const double r = attrLocal(srcRect, QStringLiteral("r")).toDouble() / 100000.0;
                        const double b = attrLocal(srcRect, QStringLiteral("b")).toDouble() / 100000.0;
                        imgEl.cropNormalized = QRectF(l, t, std::max(0.05, 1.0 - l - r), std::max(0.05, 1.0 - t - b));
                    }

                    // If SVG media inside Office 365 PPTX (asvg:svgBlip), load crisp vector!
                    if (imgEl.imageFormat == QStringLiteral("SVG")) {
                        imgEl.type = ElementType::SvgVector;
                        imgEl.svgData = imgEl.imageData;
                        imgEl.imageData.clear();
                    }

                    targetList.append(imgEl);
                } else if (tag == QStringLiteral("graphicFrame")) {
                    pugi::xml_node nvGfPr = childLocal(item, QStringLiteral("nvGraphicFramePr"));
                    pugi::xml_node cNvPr = childLocal(nvGfPr, QStringLiteral("cNvPr"));
                    bool hasXfrm = false;
                    double rotDeg = 0.0;
                    const QRectF rectLogic = readMappedXfrm(childLocal(item, QStringLiteral("xfrm")), &hasXfrm, &rotDeg);
                    if (!hasXfrm) continue;

                    pugi::xml_node graphic = childLocal(item, QStringLiteral("graphic"));
                    pugi::xml_node graphicData = childLocal(graphic, QStringLiteral("graphicData"));
                    pugi::xml_node tblNode = childLocal(graphicData, QStringLiteral("tbl"));

                    if (tblNode) {
                        // Parse full OOXML Table
                        CanvasElementData tblEl;
                        tblEl.id = CanvasElementData::createId();
                        tblEl.name = attrLocal(cNvPr, QStringLiteral("name"));
                        if (tblEl.name.isEmpty()) tblEl.name = QStringLiteral("Tablo");
                        tblEl.type = ElementType::Table;
                        tblEl.rect = rectLogic;
                        tblEl.zValue = zCounter++;
                        tblEl.strokeColor = QColor(150, 165, 190);
                        tblEl.strokeWidth = 1.5;
                        tblEl.cells.clear();

                        double detectedFontSz = 22.0;
                        bool fontCaptured = false;

                        for (pugi::xml_node tr : tblNode.children()) {
                            if (localTag(tr.name()) != QStringLiteral("tr")) continue;
                            QVector<TableCellData> rowCells;
                            for (pugi::xml_node tc : tr.children()) {
                                if (localTag(tc.name()) != QStringLiteral("tc")) continue;
                                TableCellData cell;
                                CanvasElementData tmpTxt;
                                tmpTxt.textColor = QColor(25, 30, 40);
                                parseTxBodyIntoElement(childLocal(tc, QStringLiteral("txBody")), theme, ptToLogicalPx, tmpTxt);
                                cell.text = tmpTxt.text;
                                cell.bold = tmpTxt.bold;
                                cell.textColor = tmpTxt.textColor;
                                cell.alignment = tmpTxt.textAlignment;
                                if (!fontCaptured && !cell.text.isEmpty()) {
                                    detectedFontSz = tmpTxt.fontSize;
                                    fontCaptured = true;
                                }

                                pugi::xml_node tcPr = childLocal(tc, QStringLiteral("tcPr"));
                                pugi::xml_node tcSolid = childLocal(tcPr, QStringLiteral("solidFill"));
                                if (tcSolid) {
                                    const QColor bg = parseOoxmlColorContainer(tcSolid, theme, cell.bgColor);
                                    if (bg.alpha() > 0) cell.bgColor = bg;
                                }
                                rowCells.append(cell);
                            }
                            if (!rowCells.isEmpty()) {
                                tblEl.cells.append(rowCells);
                            }
                        }

                        if (!tblEl.cells.isEmpty()) {
                            tblEl.rows = tblEl.cells.size();
                            tblEl.cols = tblEl.cells[0].size();
                            tblEl.fontSize = detectedFontSz;
                            tblEl.ensureValidTable();
                            targetList.append(tblEl);
                        }
                    } else {
                        // SmartArt, Chart, Equation, or OLE Diagram -> High-fidelity LibreOffice Bridge region crop!
                        const QString pdfPath = ensureHelperPdf();
                        bool croppedOk = false;
                        if (!pdfPath.isEmpty()) {
                            const QImage pageImg = PdfLayerExtractor::renderPdfPageImage(pdfPath, slideIndex, 180.0);
                            if (!pageImg.isNull()) {
                                const double ix = pageImg.width() / logicalSize.width();
                                const double iy = pageImg.height() / logicalSize.height();
                                const QRect cropPx(
                                    std::clamp(static_cast<int>(rectLogic.x() * ix), 0, pageImg.width() - 1),
                                    std::clamp(static_cast<int>(rectLogic.y() * iy), 0, pageImg.height() - 1),
                                    std::max(4, static_cast<int>(rectLogic.width() * ix)),
                                    std::max(4, static_cast<int>(rectLogic.height() * iy)));
                                const QImage sub = pageImg.copy(cropPx.intersected(pageImg.rect()));
                                if (!sub.isNull()) {
                                    QByteArray pngBytes;
                                    QBuffer buf(&pngBytes);
                                    buf.open(QIODevice::WriteOnly);
                                    sub.save(&buf, "PNG");

                                    CanvasElementData smartImg;
                                    smartImg.id = CanvasElementData::createId();
                                    smartImg.name = QStringLiteral("Diyagram / Grafik (%1)").arg(attrLocal(cNvPr, QStringLiteral("name")));
                                    smartImg.type = ElementType::Image;
                                    smartImg.rect = rectLogic;
                                    smartImg.cornerRadius = 0.0;
                                    smartImg.imageData = pngBytes;
                                    smartImg.zValue = zCounter++;
                                    targetList.append(smartImg);
                                    croppedOk = true;
                                }
                            }
                        }
                        if (!croppedOk) {
                            CanvasElementData fallbackBox;
                            fallbackBox.id = CanvasElementData::createId();
                            fallbackBox.name = attrLocal(cNvPr, QStringLiteral("name"));
                            fallbackBox.type = ElementType::Shape;
                            fallbackBox.shapeKind = ShapeKind::RoundedRect;
                            fallbackBox.rect = rectLogic;
                            fallbackBox.fillColor = QColor(45, 65, 95, 180);
                            fallbackBox.text = fallbackBox.name;
                            fallbackBox.zValue = zCounter++;
                            targetList.append(fallbackBox);
                        }
                    }
                } else if (tag == QStringLiteral("grpSp")) {
                    pugi::xml_node grpSpPr = childLocal(item, QStringLiteral("grpSpPr"));
                    pugi::xml_node xfrm = childLocal(grpSpPr, QStringLiteral("xfrm"));
                    bool hasXfrm = false;
                    double rotDeg = 0.0;
                    const QRectF groupDestRect = readMappedXfrm(xfrm, &hasXfrm, &rotDeg);
                    if (!hasXfrm) continue;

                    pugi::xml_node chOff = childLocal(xfrm, QStringLiteral("chOff"));
                    pugi::xml_node chExt = childLocal(xfrm, QStringLiteral("chExt"));
                    GroupTransformContext childCtx;
                    childCtx.active = (chOff && chExt);
                    if (childCtx.active) {
                        childCtx.chRectEmu = QRectF(
                            attrLocal(chOff, QStringLiteral("x")).toDouble(),
                            attrLocal(chOff, QStringLiteral("y")).toDouble(),
                            std::max(1.0, attrLocal(chExt, QStringLiteral("cx")).toDouble()),
                            std::max(1.0, attrLocal(chExt, QStringLiteral("cy")).toDouble()));
                        childCtx.destRectLogic = groupDestRect;
                    }

                    QVector<CanvasElementData> rawChildren;
                    self(self, item, childCtx, rawChildren);
                    if (!rawChildren.isEmpty()) {
                        CanvasElementData grpEl;
                        grpEl.id = CanvasElementData::createId();
                        grpEl.name = QStringLiteral("Grup (%1 öğe)").arg(rawChildren.size());
                        grpEl.type = ElementType::Group;
                        grpEl.rect = groupDestRect;
                        grpEl.rotation = rotDeg;
                        grpEl.zValue = zCounter++;
                        for (auto ch : rawChildren) {
                            ch.rect.translate(-groupDestRect.topLeft());
                            grpEl.children.append(ch);
                        }
                        targetList.append(grpEl);
                    }
                }
            }
        };

        pugi::xml_node cSld = childLocal(sldRoot, QStringLiteral("cSld"));
        pugi::xml_node spTree = childLocal(cSld, QStringLiteral("spTree"));
        GroupTransformContext rootCtx{};
        parseShapeTree(parseShapeTree, spTree, rootCtx, slide.elements);

        outSlides.append(slide);
    }

    return !outSlides.isEmpty();
}

// ============================================================================
// Standard-Compliant OpenXML .pptx Writer
// ============================================================================

namespace {

QString colorHex6(const QColor& c) {
    return QStringLiteral("%1%2%3")
        .arg(c.red(), 2, 16, QLatin1Char('0'))
        .arg(c.green(), 2, 16, QLatin1Char('0'))
        .arg(c.blue(), 2, 16, QLatin1Char('0'))
        .toUpper();
}

QString xmlEscape(const QString& in) {
    QString out;
    out.reserve(in.size());
    for (QChar ch : in) {
        if (ch == QLatin1Char('&')) out += QStringLiteral("&amp;");
        else if (ch == QLatin1Char('<')) out += QStringLiteral("&lt;");
        else if (ch == QLatin1Char('>')) out += QStringLiteral("&gt;");
        else if (ch == QLatin1Char('"')) out += QStringLiteral("&quot;");
        else if (ch == QLatin1Char('\'')) out += QStringLiteral("&apos;");
        else out += ch;
    }
    return out;
}

QString buildSolidFillXml(const QColor& c) {
    if (c.alpha() == 0) {
        return QStringLiteral("<a:noFill/>");
    }
    if (c.alpha() < 255) {
        const int alphaVal = static_cast<int>(std::round((c.alpha() / 255.0) * 100000.0));
        return QStringLiteral("<a:solidFill><a:srgbClr val=\"%1\"><a:alpha val=\"%2\"/></a:srgbClr></a:solidFill>")
            .arg(colorHex6(c))
            .arg(alphaVal);
    }
    return QStringLiteral("<a:solidFill><a:srgbClr val=\"%1\"/></a:solidFill>").arg(colorHex6(c));
}

QString buildTxBodyXml(const CanvasElementData& el, double logicalPxToPt, const QString& tagPrefix = QStringLiteral("p")) {
    QString algn = QStringLiteral("l");
    if (el.textAlignment & Qt::AlignHCenter) algn = QStringLiteral("ctr");
    else if (el.textAlignment & Qt::AlignRight) algn = QStringLiteral("r");

    const int szHunPt = std::clamp(static_cast<int>(std::round(el.fontSize * logicalPxToPt * 100.0)), 600, 24000);
    const QString bAttr = el.bold ? QStringLiteral(" b=\"1\"") : QString();
    const QString iAttr = el.italic ? QStringLiteral(" i=\"1\"") : QString();
    const QString uAttr = el.underline ? QStringLiteral(" u=\"sng\"") : QString();
    const QString colorHex = colorHex6(el.textColor.alpha() > 0 ? el.textColor : QColor(20, 24, 32));

    QString xml = QStringLiteral("<%1:txBody><a:bodyPr wrap=\"square\" anchor=\"ctr\"/><a:lstStyle/>").arg(tagPrefix);
    const QStringList lines = el.text.split(QLatin1Char('\n'));
    for (const QString& line : lines) {
        xml += QStringLiteral("<a:p><a:pPr algn=\"%1\"/>").arg(algn);
        if (!line.isEmpty()) {
            xml += QStringLiteral("<a:r><a:rPr lang=\"tr-TR\" sz=\"%1\"%2%3%4><a:solidFill><a:srgbClr val=\"%5\"/></a:solidFill><a:latin typeface=\"%6\"/></a:rPr><a:t>%7</a:t></a:r>")
                       .arg(szHunPt)
                       .arg(bAttr, iAttr, uAttr, colorHex, xmlEscape(el.fontFamily), xmlEscape(line));
        } else {
            xml += QStringLiteral("<a:endParaRPr lang=\"tr-TR\" sz=\"%1\"/>").arg(szHunPt);
        }
        xml += QStringLiteral("</a:p>");
    }
    xml += QStringLiteral("</%1:txBody>").arg(tagPrefix);
    return xml;
}

} // namespace

bool PptxHandler::exportPresentation(
    const QVector<SlideData>& slides,
    const QString& outputPptxPath,
    QString* errorMessage) {
    if (slides.isEmpty()) {
        if (errorMessage) *errorMessage = QStringLiteral("Kaydedilecek slayt yok.");
        return false;
    }

    const QSizeF baseSize = slides[0].size;
    const double aspect = (baseSize.height() > 1.0) ? (baseSize.width() / baseSize.height()) : (16.0 / 9.0);
    const long long sldCxEmu = 12192000LL; // 13.333 in
    const long long sldCyEmu = std::max(3000000LL, static_cast<long long>(std::llround(sldCxEmu / aspect)));

    const double xToEmu = static_cast<double>(sldCxEmu) / std::max(1.0, baseSize.width());
    const double yToEmu = static_cast<double>(sldCyEmu) / std::max(1.0, baseSize.height());
    const double logicalPxToPt = (sldCyEmu / kEmuPerPoint) / std::max(1.0, baseSize.height());

    struct PendingZipEntry {
        std::string zipPath;
        std::string bytes;
    };
    std::vector<PendingZipEntry> entries;
    auto addEntry = [&](const QString& path, const QByteArray& content) {
        entries.push_back({path.toStdString(), std::string(content.constData(), static_cast<size_t>(content.size()))});
    };

    int mediaCounter = 0;
    QStringList slideContentTypeOverrides;
    QStringList notesContentTypeOverrides;
    QStringList presSlideRelXml;
    QStringList presSldIdXml;

    for (int sIdx = 0; sIdx < slides.size(); ++sIdx) {
        const SlideData& slide = slides[sIdx];
        const int slideNum = sIdx + 1;
        const QString slideRelId = QStringLiteral("rId%1").arg(slideNum + 10);

        presSlideRelXml << QStringLiteral("<Relationship Id=\"%1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide%2.xml\"/>")
                               .arg(slideRelId)
                               .arg(slideNum);
        presSldIdXml << QStringLiteral("<p:sldId id=\"%1\" r:id=\"%2\"/>").arg(256 + sIdx).arg(slideRelId);
        slideContentTypeOverrides << QStringLiteral("<Override PartName=\"/ppt/slides/slide%1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>").arg(slideNum);

        QStringList slideRels;
        slideRels << QStringLiteral("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>");

        int localRelCounter = 2;
        auto embedPngBytes = [&](const QByteArray& rawImgBytes) -> QString {
            QImage img;
            img.loadFromData(rawImgBytes);
            QByteArray pngData = rawImgBytes;
            if (!img.isNull()) {
                QBuffer b(&pngData);
                b.open(QIODevice::WriteOnly);
                img.save(&b, "PNG");
            }
            const int mIdx = ++mediaCounter;
            const QString mediaName = QStringLiteral("image%1.png").arg(mIdx);
            addEntry(QStringLiteral("ppt/media/") + mediaName, pngData);

            const QString rId = QStringLiteral("rId%1").arg(localRelCounter++);
            slideRels << QStringLiteral("<Relationship Id=\"%1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/%2\"/>")
                             .arg(rId, mediaName);
            return rId;
        };

        // Background XML
        QString bgXml;
        if (slide.background.mode == BackgroundFillMode::Image && !slide.background.imageData.isEmpty()) {
            const QString bgRId = embedPngBytes(slide.background.imageData);
            bgXml = QStringLiteral("<p:bg><p:bgPr><a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"%1\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:effectLst/></p:bgPr></p:bg>").arg(bgRId);
        } else if (slide.background.mode == BackgroundFillMode::LinearGradient || slide.background.mode == BackgroundFillMode::RadialGradient) {
            bgXml = QStringLiteral("<p:bg><p:bgPr><a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"%1\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"%2\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"1\"/></a:gradFill><a:effectLst/></p:bgPr></p:bg>")
                        .arg(colorHex6(slide.background.color1), colorHex6(slide.background.color2));
        } else {
            bgXml = QStringLiteral("<p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"%1\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>")
                        .arg(colorHex6(slide.background.color1));
        }

        int shapeIdCounter = 2;

        auto serializeElement = [&](auto& self, const CanvasElementData& el, const QPointF& offsetLogic) -> QString {
            if (!el.visible) return {};
            const QRectF r = el.rect.translated(offsetLogic);
            const long long ex = static_cast<long long>(std::llround(r.x() * xToEmu));
            const long long ey = static_cast<long long>(std::llround(r.y() * yToEmu));
            const long long ew = std::max(1000LL, static_cast<long long>(std::llround(r.width() * xToEmu)));
            const long long eh = std::max(1000LL, static_cast<long long>(std::llround(r.height() * yToEmu)));
            const long long rotAttr = static_cast<long long>(std::llround(el.rotation * 60000.0));
            const QString rotXml = (rotAttr != 0) ? QStringLiteral(" rot=\"%1\"").arg(rotAttr) : QString();
            const int curId = shapeIdCounter++;
            const QString safeName = xmlEscape(el.name.isEmpty() ? QStringLiteral("Nesne %1").arg(curId) : el.name);

            // For SvgVector or CrescentStar, rasterize high-DPI transparent PNG if SvgVector so every PPTX viewer renders it crisply!
            if (el.type == ElementType::Image || el.type == ElementType::SvgVector ||
                (el.type == ElementType::Shape && el.shapeKind == ShapeKind::CrescentStar)) {
                QByteArray imgBytes = el.imageData;
                if (el.type != ElementType::Image) {
                    const QSize pxSize(std::max(64, static_cast<int>(r.width() * 2.0)),
                                       std::max(64, static_cast<int>(r.height() * 2.0)));
                    QImage rendered(pxSize, QImage::Format_ARGB32_Premultiplied);
                    rendered.fill(Qt::transparent);
                    QPainter p(&rendered);
                    p.scale(2.0, 2.0);
                    CanvasElementData localCopy = el;
                    localCopy.rect = QRectF(0, 0, r.width(), r.height());
                    CanvasRenderer::paintElement(&p, localCopy, localCopy.rect, false);
                    p.end();
                    QBuffer b(&imgBytes);
                    b.open(QIODevice::WriteOnly);
                    rendered.save(&b, "PNG");
                }
                if (imgBytes.isEmpty()) return {};
                const QString rId = embedPngBytes(imgBytes);
                return QStringLiteral(
                    "<p:pic>"
                    "<p:nvPicPr><p:cNvPr id=\"%1\" name=\"%2\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr>"
                    "<p:blipFill><a:blip r:embed=\"%3\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
                    "<p:spPr><a:xfrm%4><a:off x=\"%5\" y=\"%6\"/><a:ext cx=\"%7\" cy=\"%8\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
                    "</p:pic>")
                    .arg(curId)
                    .arg(safeName, rId, rotXml)
                    .arg(ex).arg(ey).arg(ew).arg(eh);
            }

            if (el.type == ElementType::Table) {
                CanvasElementData tbl = el;
                tbl.ensureValidTable();
                const long long colW = ew / std::max(1, tbl.cols);
                const long long rowH = eh / std::max(1, tbl.rows);

                QString gridXml = QStringLiteral("<a:tblGrid>");
                for (int c = 0; c < tbl.cols; ++c) {
                    gridXml += QStringLiteral("<a:gridCol w=\"%1\"/>").arg(colW);
                }
                gridXml += QStringLiteral("</a:tblGrid>");

                QString rowsXml;
                for (int row = 0; row < tbl.rows; ++row) {
                    rowsXml += QStringLiteral("<a:tr h=\"%1\">").arg(rowH);
                    for (int col = 0; col < tbl.cols; ++col) {
                        const TableCellData& cell = tbl.cells[row][col];
                        CanvasElementData cellTextAdapter;
                        cellTextAdapter.text = cell.text;
                        cellTextAdapter.fontFamily = tbl.fontFamily;
                        cellTextAdapter.fontSize = tbl.fontSize;
                        cellTextAdapter.bold = cell.bold;
                        cellTextAdapter.textColor = cell.textColor;
                        cellTextAdapter.textAlignment = cell.alignment;

                        rowsXml += QStringLiteral("<a:tc>%1<a:tcPr>%2</a:tcPr></a:tc>")
                                       .arg(buildTxBodyXml(cellTextAdapter, logicalPxToPt, QStringLiteral("a")),
                                            buildSolidFillXml(cell.bgColor));
                    }
                    rowsXml += QStringLiteral("</a:tr>");
                }

                return QStringLiteral(
                    "<p:graphicFrame>"
                    "<p:nvGraphicFramePr><p:cNvPr id=\"%1\" name=\"%2\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
                    "<p:xfrm><a:off x=\"%3\" y=\"%4\"/><a:ext cx=\"%5\" cy=\"%6\"/></p:xfrm>"
                    "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
                    "<a:tbl><a:tblPr firstRow=\"1\" bandRow=\"1\"/>%7%8</a:tbl>"
                    "</a:graphicData></a:graphic>"
                    "</p:graphicFrame>")
                    .arg(curId)
                    .arg(safeName)
                    .arg(ex).arg(ey).arg(ew).arg(eh)
                    .arg(gridXml, rowsXml);
            }

            if (el.type == ElementType::Group) {
                QString childrenXml;
                for (const auto& ch : el.children) {
                    childrenXml += self(self, ch, r.topLeft());
                }
                return QStringLiteral(
                    "<p:grpSp>"
                    "<p:nvGrpSpPr><p:cNvPr id=\"%1\" name=\"%2\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
                    "<p:grpSpPr><a:xfrm%3><a:off x=\"%4\" y=\"%5\"/><a:ext cx=\"%6\" cy=\"%7\"/><a:chOff x=\"%4\" y=\"%5\"/><a:chExt cx=\"%6\" cy=\"%7\"/></a:xfrm></p:grpSpPr>"
                    "%8</p:grpSp>")
                    .arg(curId)
                    .arg(safeName, rotXml)
                    .arg(ex).arg(ey).arg(ew).arg(eh)
                    .arg(childrenXml);
            }

            // Text, Shape, BackgroundPatch, Media placeholder
            const bool isTextBox = (el.type == ElementType::Text);
            const QString prst = isTextBox
                ? (el.cornerRadius > 0.5 && el.fillColor.alpha() > 0 ? QStringLiteral("roundRect") : QStringLiteral("rect"))
                : (el.type == ElementType::BackgroundPatch ? QStringLiteral("roundRect") : shapeKindToPrstGeom(el.shapeKind));

            QString fillXml;
            if (el.useGradientFill) {
                fillXml = QStringLiteral("<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"%1\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"%2\"/></a:gs></a:gsLst><a:lin ang=\"2700000\" scaled=\"1\"/></a:gradFill>")
                              .arg(colorHex6(el.fillColor), colorHex6(el.fillColor2));
            } else {
                fillXml = buildSolidFillXml(el.fillColor);
            }

            QString strokeXml;
            if (el.strokeColor.alpha() > 0 && el.strokeWidth > 0.1) {
                const long long lnW = std::max(6350LL, static_cast<long long>(std::llround(el.strokeWidth * logicalPxToPt * kEmuPerPoint)));
                strokeXml = QStringLiteral("<a:ln w=\"%1\">%2</a:ln>").arg(lnW).arg(buildSolidFillXml(el.strokeColor));
            } else {
                strokeXml = QStringLiteral("<a:ln><a:noFill/></a:ln>");
            }

            const QString txBoxFlag = isTextBox ? QStringLiteral(" txBox=\"1\"") : QString();
            const QString txXml = (!el.text.isEmpty() || isTextBox)
                ? buildTxBodyXml(el, logicalPxToPt, QStringLiteral("p"))
                : QString();

            return QStringLiteral(
                "<p:sp>"
                "<p:nvSpPr><p:cNvPr id=\"%1\" name=\"%2\"/><p:cNvSpPr%3/><p:nvPr/></p:nvSpPr>"
                "<p:spPr><a:xfrm%4><a:off x=\"%5\" y=\"%6\"/><a:ext cx=\"%7\" cy=\"%8\"/></a:xfrm><a:prstGeom prst=\"%9\"><a:avLst/></a:prstGeom>%10%11</p:spPr>"
                "%12</p:sp>")
                .arg(curId)
                .arg(safeName, txBoxFlag, rotXml)
                .arg(ex).arg(ey).arg(ew).arg(eh)
                .arg(prst, fillXml, strokeXml, txXml);
        };

        QVector<CanvasElementData> sorted = slide.elements;
        std::stable_sort(sorted.begin(), sorted.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
            return a.zValue < b.zValue;
        });

        QString shapesXml;
        for (const auto& el : sorted) {
            shapesXml += serializeElement(serializeElement, el, QPointF(0.0, 0.0));
        }

        // Speaker notes part if non-empty
        if (!slide.speakerNotes.trimmed().isEmpty()) {
            const QString notesRId = QStringLiteral("rId%1").arg(localRelCounter++);
            slideRels << QStringLiteral("<Relationship Id=\"%1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide\" Target=\"../notesSlides/notesSlide%2.xml\"/>")
                             .arg(notesRId)
                             .arg(slideNum);
            notesContentTypeOverrides << QStringLiteral("<Override PartName=\"/ppt/notesSlides/notesSlide%1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.notesSlide+xml\"/>").arg(slideNum);

            CanvasElementData noteEl;
            noteEl.text = slide.speakerNotes;
            noteEl.fontSize = 18.0;
            noteEl.textColor = Qt::black;

            const QString notesXml = QStringLiteral(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                "<p:notes xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
                "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
                "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">"
                "<p:cSld><p:spTree>"
                "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
                "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
                "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Notes\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr>"
                "<p:spPr/>%1</p:sp>"
                "</p:spTree></p:cSld></p:notes>")
                .arg(buildTxBodyXml(noteEl, logicalPxToPt, QStringLiteral("p")));

            addEntry(QStringLiteral("ppt/notesSlides/notesSlide%1.xml").arg(slideNum), notesXml.toUtf8());

            const QString notesRelsXml = QStringLiteral(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"../slides/slide%1.xml\"/>"
                "</Relationships>").arg(slideNum);
            addEntry(QStringLiteral("ppt/notesSlides/_rels/notesSlide%1.xml.rels").arg(slideNum), notesRelsXml.toUtf8());
        }

        // Transition XML
        QString transitionXml;
        if (slide.transition == SlideTransitionType::Fade) {
            transitionXml = QStringLiteral("<p:transition spd=\"med\"><p:fade/></p:transition>");
        } else if (slide.transition == SlideTransitionType::PushLeft) {
            transitionXml = QStringLiteral("<p:transition spd=\"med\"><p:push dir=\"l\"/></p:transition>");
        } else if (slide.transition == SlideTransitionType::WipeRight) {
            transitionXml = QStringLiteral("<p:transition spd=\"med\"><p:wipe dir=\"r\"/></p:transition>");
        } else if (slide.transition == SlideTransitionType::ZoomIn) {
            transitionXml = QStringLiteral("<p:transition spd=\"med\"><p:zoom dir=\"in\"/></p:transition>");
        }

        const QString slideXml = QStringLiteral(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
            "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">"
            "<p:cSld>%1<p:spTree>"
            "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
            "%2</p:spTree></p:cSld>"
            "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>%3</p:sld>")
            .arg(bgXml, shapesXml, transitionXml);

        addEntry(QStringLiteral("ppt/slides/slide%1.xml").arg(slideNum), slideXml.toUtf8());

        const QString slideRelsDoc = QStringLiteral(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">%1</Relationships>")
            .arg(slideRels.join(QString()));
        addEntry(QStringLiteral("ppt/slides/_rels/slide%1.xml.rels").arg(slideNum), slideRelsDoc.toUtf8());
    }

    // Core OpenXML package scaffolding
    const QString contentTypesXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
        "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
        "<Default Extension=\"png\" ContentType=\"image/png\"/>"
        "<Default Extension=\"jpg\" ContentType=\"image/jpeg\"/>"
        "<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>"
        "<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>"
        "<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>"
        "<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>"
        "<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>"
        "%1%2</Types>")
        .arg(slideContentTypeOverrides.join(QString()), notesContentTypeOverrides.join(QString()));
    addEntry(QStringLiteral("[Content_Types].xml"), contentTypesXml.toUtf8());

    const QString rootRelsXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>"
        "</Relationships>");
    addEntry(QStringLiteral("_rels/.rels"), rootRelsXml.toUtf8());

    const QString presentationXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">"
        "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
        "<p:sldIdLst>%1</p:sldIdLst>"
        "<p:sldSz cx=\"%2\" cy=\"%3\"/>"
        "<p:notesSz cx=\"6858000\" cy=\"9144000\"/>"
        "</p:presentation>")
        .arg(presSldIdXml.join(QString()))
        .arg(sldCxEmu)
        .arg(sldCyEmu);
    addEntry(QStringLiteral("ppt/presentation.xml"), presentationXml.toUtf8());

    const QString presRelsXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>"
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"theme/theme1.xml\"/>"
        "%1</Relationships>")
        .arg(presSlideRelXml.join(QString()));
    addEntry(QStringLiteral("ppt/_rels/presentation.xml.rels"), presRelsXml.toUtf8());

    const QString slideMasterXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<p:sldMaster xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">"
        "<p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>"
        "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
        "</p:spTree></p:cSld>"
        "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
        "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst>"
        "</p:sldMaster>");
    addEntry(QStringLiteral("ppt/slideMasters/slideMaster1.xml"), slideMasterXml.toUtf8());

    const QString slideMasterRelsXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>"
        "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"../theme/theme1.xml\"/>"
        "</Relationships>");
    addEntry(QStringLiteral("ppt/slideMasters/_rels/slideMaster1.xml.rels"), slideMasterRelsXml.toUtf8());

    const QString slideLayoutXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<p:sldLayout xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" type=\"blank\">"
        "<p:cSld name=\"Blank\"><p:spTree>"
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
        "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");
    addEntry(QStringLiteral("ppt/slideLayouts/slideLayout1.xml"), slideLayoutXml.toUtf8());

    const QString slideLayoutRelsXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>"
        "</Relationships>");
    addEntry(QStringLiteral("ppt/slideLayouts/_rels/slideLayout1.xml.rels"), slideLayoutRelsXml.toUtf8());

    const QString themeXml = QStringLiteral(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"OkulTorenTheme\">"
        "<a:themeElements>"
        "<a:clrScheme name=\"Office\">"
        "<a:dk1><a:srgbClr val=\"000000\"/></a:dk1>"
        "<a:lt1><a:srgbClr val=\"FFFFFF\"/></a:lt1>"
        "<a:dk2><a:srgbClr val=\"1F497D\"/></a:dk2>"
        "<a:lt2><a:srgbClr val=\"EEECE1\"/></a:lt2>"
        "<a:accent1><a:srgbClr val=\"C8102E\"/></a:accent1>"
        "<a:accent2><a:srgbClr val=\"1D3557\"/></a:accent2>"
        "<a:accent3><a:srgbClr val=\"E9C46A\"/></a:accent3>"
        "<a:accent4><a:srgbClr val=\"2A9D8F\"/></a:accent4>"
        "<a:accent5><a:srgbClr val=\"457B9D\"/></a:accent5>"
        "<a:accent6><a:srgbClr val=\"E76F51\"/></a:accent6>"
        "<a:hlink><a:srgbClr val=\"0000FF\"/></a:hlink>"
        "<a:folHlink><a:srgbClr val=\"800080\"/></a:folHlink>"
        "</a:clrScheme>"
        "<a:fontScheme name=\"Office\">"
        "<a:majorFont><a:latin typeface=\"DejaVu Sans\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>"
        "<a:minorFont><a:latin typeface=\"DejaVu Sans\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont>"
        "</a:fontScheme>"
        "<a:fmtScheme name=\"Office\">"
        "<a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>"
        "<a:lnStyleLst><a:ln w=\"9525\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:ln></a:lnStyleLst>"
        "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>"
        "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst>"
        "</a:fmtScheme>"
        "</a:themeElements></a:theme>");
    addEntry(QStringLiteral("ppt/theme/theme1.xml"), themeXml.toUtf8());

    // Write zip archive safely keeping entry buffers alive until zip_close completes
    int zErr = 0;
    zip_t* za = zip_open(outputPptxPath.toUtf8().constData(), ZIP_CREATE | ZIP_TRUNCATE, &zErr);
    if (!za) {
        if (errorMessage) *errorMessage = QStringLiteral("PPTX dosyası oluşturulamadı: ") + outputPptxPath;
        return false;
    }

    for (const auto& entry : entries) {
        zip_source_t* src = zip_source_buffer(za, entry.bytes.data(), entry.bytes.size(), 0);
        if (!src || zip_file_add(za, entry.zipPath.c_str(), src, ZIP_FL_OVERWRITE | ZIP_FL_ENC_UTF_8) < 0) {
            if (src) zip_source_free(src);
            zip_discard(za);
            if (errorMessage) *errorMessage = QStringLiteral("PPTX arşiv öğesi yazılamadı.");
            return false;
        }
    }

    if (zip_close(za) < 0) {
        if (errorMessage) *errorMessage = QStringLiteral("PPTX arşivi kapatılırken hata oluştu.");
        return false;
    }

    return true;
}

bool PptxHandler::importFirstSlideAsPoster(
    const QString& filePath,
    PosterDocument& outPoster,
    QString* errorMessage) {
    QVector<SlideData> slides;
    if (!importPresentation(filePath, slides, errorMessage) || slides.isEmpty()) {
        return false;
    }

    const SlideData& s = slides.first();
    outPoster = PosterDocument::createDefault(QFileInfo(filePath).baseName());
    outPoster.preset = (s.size.width() > s.size.height()) ? PosterPagePreset::A4_Landscape : PosterPagePreset::A4_Portrait;
    outPoster.pageSize = s.size;
    outPoster.background = s.background;
    outPoster.elements = s.elements;
    return true;
}

bool PptxHandler::exportPosterToPptx(
    const PosterDocument& poster,
    const QString& outputPptxPath,
    QString* errorMessage) {
    SlideData s;
    s.id = poster.id;
    s.title = poster.title;
    s.size = poster.pageSize;
    s.background = poster.background;
    s.elements = poster.elements;
    return exportPresentation({s}, outputPptxPath, errorMessage);
}

} // namespace OkulToren
