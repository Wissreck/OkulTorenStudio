#include "io/SvgLayerExtractor.hpp"
#include "canvas/CanvasItems.hpp"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QHash>
#include <QRegularExpression>
#include <QSvgRenderer>
#include <pugixml.hpp>
#include <algorithm>
#include <cmath>
#include <sstream>

namespace OkulToren {

namespace {

double parseSvgLength(const QString& raw, double fallback = 0.0) {
    if (raw.trimmed().isEmpty()) return fallback;
    QString s = raw.trimmed();
    double mult = 1.0;
    if (s.endsWith(QStringLiteral("pt"), Qt::CaseInsensitive)) {
        mult = 1.333333;
        s.chop(2);
    } else if (s.endsWith(QStringLiteral("mm"), Qt::CaseInsensitive)) {
        mult = 3.779527;
        s.chop(2);
    } else if (s.endsWith(QStringLiteral("cm"), Qt::CaseInsensitive)) {
        mult = 37.79527;
        s.chop(2);
    } else if (s.endsWith(QStringLiteral("px"), Qt::CaseInsensitive)) {
        s.chop(2);
    }
    bool ok = false;
    const double val = s.trimmed().toDouble(&ok);
    return ok ? (val * mult) : fallback;
}

QHash<QString, QString> parseInlineStyle(const pugi::xml_node& node) {
    QHash<QString, QString> map;
    const QString style = QString::fromUtf8(node.attribute("style").as_string());
    const QStringList parts = style.split(QLatin1Char(';'), Qt::SkipEmptyParts);
    for (const QString& part : parts) {
        const int colon = part.indexOf(QLatin1Char(':'));
        if (colon > 0) {
            map.insert(part.left(colon).trimmed().toLower(), part.mid(colon + 1).trimmed());
        }
    }
    return map;
}

QString getSvgProp(const pugi::xml_node& node, const QHash<QString, QString>& style, const char* key) {
    const QString k = QString::fromLatin1(key).toLower();
    if (style.contains(k)) {
        return style.value(k);
    }
    const pugi::xml_attribute attr = node.attribute(key);
    if (attr) {
        return QString::fromUtf8(attr.as_string()).trimmed();
    }
    return {};
}

QColor parseSvgColor(const QString& val, const QColor& fallback = Qt::transparent) {
    const QString v = val.trimmed();
    if (v.isEmpty() || v.compare(QStringLiteral("none"), Qt::CaseInsensitive) == 0) {
        return Qt::transparent;
    }
    if (v.startsWith(QStringLiteral("rgb("), Qt::CaseInsensitive)) {
        static const QRegularExpression re(QStringLiteral(R"(rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\))"));
        const auto m = re.match(v);
        if (m.hasMatch()) {
            return QColor(m.captured(1).toInt(), m.captured(2).toInt(), m.captured(3).toInt());
        }
    }
    QColor c(v);
    return c.isValid() ? c : fallback;
}

QPointF parseTranslateOffset(const pugi::xml_node& node) {
    const QString tr = QString::fromUtf8(node.attribute("transform").as_string());
    static const QRegularExpression re(QStringLiteral(R"(translate\(\s*([-+]?\d*\.?\d+)(?:[\s,]+([-+]?\d*\.?\d+))?\s*\))"));
    const auto m = re.match(tr);
    if (m.hasMatch()) {
        const double tx = m.captured(1).toDouble();
        const double ty = m.captured(2).isEmpty() ? 0.0 : m.captured(2).toDouble();
        return QPointF(tx, ty);
    }
    return QPointF(0.0, 0.0);
}

QString collectSvgText(const pugi::xml_node& textNode) {
    QStringList lines;
    QString direct = QString::fromUtf8(textNode.text().as_string()).trimmed();
    if (!direct.isEmpty()) {
        lines << direct;
    }
    for (pugi::xml_node child : textNode.children()) {
        if (QString::fromUtf8(child.name()).endsWith(QStringLiteral("tspan"))) {
            const QString seg = QString::fromUtf8(child.text().as_string());
            if (!seg.trimmed().isEmpty()) {
                lines << seg.trimmed();
            }
        }
    }
    return lines.join(QLatin1Char('\n'));
}

QString svgPathDataFromPainterPath(const QPainterPath& path) {
    QString out;
    for (int i = 0; i < path.elementCount(); ++i) {
        const QPainterPath::Element el = path.elementAt(i);
        if (el.isMoveTo()) {
            out += QStringLiteral("M %1 %2 ").arg(el.x, 0, 'f', 2).arg(el.y, 0, 'f', 2);
        } else if (el.isLineTo()) {
            out += QStringLiteral("L %1 %2 ").arg(el.x, 0, 'f', 2).arg(el.y, 0, 'f', 2);
        } else if (el.type == QPainterPath::CurveToElement) {
            const auto c2 = path.elementAt(i + 1);
            const auto end = path.elementAt(i + 2);
            out += QStringLiteral("C %1 %2 %3 %4 %5 %6 ")
                       .arg(el.x, 0, 'f', 2).arg(el.y, 0, 'f', 2)
                       .arg(c2.x, 0, 'f', 2).arg(c2.y, 0, 'f', 2)
                       .arg(end.x, 0, 'f', 2).arg(end.y, 0, 'f', 2);
            i += 2;
        }
    }
    out += QStringLiteral("Z");
    return out;
}

} // namespace

bool SvgLayerExtractor::importSvgAsPoster(
    const QString& svgFilePath,
    PosterDocument& outPoster,
    QString* errorMessage) {
    QFile file(svgFilePath);
    if (!file.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("SVG dosyası açılamadı: ") + svgFilePath;
        return false;
    }
    const QByteArray rawSvg = file.readAll();
    file.close();

    pugi::xml_document doc;
    const pugi::xml_parse_result parseRes = doc.load_buffer(rawSvg.constData(), static_cast<size_t>(rawSvg.size()));
    if (!parseRes) {
        if (errorMessage) *errorMessage = QStringLiteral("SVG XML ayrıştırma hatası: ") + QString::fromUtf8(parseRes.description());
        return false;
    }

    pugi::xml_node svgRoot = doc.child("svg");
    if (!svgRoot) {
        for (pugi::xml_node n : doc.children()) {
            if (QString::fromUtf8(n.name()).endsWith(QStringLiteral("svg"))) {
                svgRoot = n;
                break;
            }
        }
    }
    if (!svgRoot) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçerli <svg> kök etiketi bulunamadı.");
        return false;
    }

    // Assign synthetic IDs where missing so QSvgRenderer::boundsOnElement works on every element
    int autoId = 1;
    auto assignIds = [&](auto& self, pugi::xml_node parent) -> void {
        for (pugi::xml_node ch : parent.children()) {
            if (ch.type() == pugi::node_element) {
                if (!ch.attribute("id")) {
                    const QByteArray genId = QStringLiteral("__ots_id_%1").arg(autoId++).toUtf8();
                    ch.append_attribute("id") = genId.constData();
                }
                self(self, ch);
            }
        }
    };
    assignIds(assignIds, svgRoot);

    std::ostringstream annotatedStream;
    doc.save(annotatedStream, "  ");
    const QByteArray annotatedBytes = QByteArray::fromStdString(annotatedStream.str());
    QSvgRenderer renderer(annotatedBytes);

    QRectF viewBox = renderer.viewBoxF();
    if (viewBox.width() <= 1.0 || viewBox.height() <= 1.0) {
        const double w = parseSvgLength(QString::fromUtf8(svgRoot.attribute("width").as_string()), 1240.0);
        const double h = parseSvgLength(QString::fromUtf8(svgRoot.attribute("height").as_string()), 1754.0);
        viewBox = QRectF(0.0, 0.0, std::max(100.0, w), std::max(100.0, h));
    }

    outPoster = PosterDocument::fromSlide(SlideData::createBlank(QFileInfo(svgFilePath).baseName()));
    const bool landscape = viewBox.width() > viewBox.height();
    outPoster.preset = landscape ? PagePreset::Poster_A4_Landscape : PagePreset::Poster_A4_Portrait;
    const double targetW = landscape ? 1754.0 : 1240.0;
    const double targetH = std::round(targetW * (viewBox.height() / viewBox.width()));
    outPoster.pageSize = QSizeF(targetW, targetH);
    outPoster.background.mode = BackgroundFillMode::Solid;
    outPoster.background.color1 = Qt::white;
    outPoster.elements.clear();

    const double sx = outPoster.pageSize.width() / viewBox.width();
    const double sy = outPoster.pageSize.height() / viewBox.height();
    const QDir baseDir = QFileInfo(svgFilePath).absoluteDir();

    pugi::xml_node defsNode = svgRoot.child("defs");
    double zIndex = 1.0;

    auto mapRect = [&](const QRectF& svgR) -> QRectF {
        return QRectF(
            (svgR.x() - viewBox.x()) * sx,
            (svgR.y() - viewBox.y()) * sy,
            std::max(8.0, svgR.width() * sx),
            std::max(8.0, svgR.height() * sy));
    };

    auto processNodeList = [&](auto& self, pugi::xml_node container, QPointF parentOffset) -> void {
        for (pugi::xml_node node : container.children()) {
            if (node.type() != pugi::node_element) continue;
            QString tag = QString::fromUtf8(node.name());
            const int colonIdx = tag.indexOf(QLatin1Char(':'));
            if (colonIdx >= 0) tag = tag.mid(colonIdx + 1);

            if (tag == QStringLiteral("defs") || tag == QStringLiteral("metadata") ||
                tag == QStringLiteral("title") || tag == QStringLiteral("desc") ||
                tag == QStringLiteral("style") || tag == QStringLiteral("namedview")) {
                continue;
            }

            const QPointF curOffset = parentOffset + parseTranslateOffset(node);
            const auto style = parseInlineStyle(node);
            const QString nodeId = QString::fromUtf8(node.attribute("id").as_string());

            if (tag == QStringLiteral("g") && !node.attribute("filter")) {
                // Flatten simple groups or recurse so children become individually editable!
                self(self, node, curOffset);
                continue;
            }

            if (tag == QStringLiteral("text")) {
                const QString txt = collectSvgText(node);
                if (txt.isEmpty()) continue;

                QRectF b = renderer.boundsOnElement(nodeId);
                const double fontSzSvg = parseSvgLength(getSvgProp(node, style, "font-size"), 28.0);
                if (b.width() <= 1.0 || b.height() <= 1.0) {
                    const double x = parseSvgLength(QString::fromUtf8(node.attribute("x").as_string())) + curOffset.x();
                    const double y = parseSvgLength(QString::fromUtf8(node.attribute("y").as_string())) + curOffset.y();
                    b = QRectF(x, y - fontSzSvg, std::max(120.0, txt.size() * fontSzSvg * 0.62), fontSzSvg * 1.4);
                }

                CanvasElementData el;
                el.id = CanvasElementData::createId();
                el.name = txt.left(24);
                el.type = ElementType::Text;
                el.rect = mapRect(b).adjusted(-8.0, -4.0, 16.0, 6.0);
                el.text = txt;
                el.fontSize = std::clamp(fontSzSvg * sy, 8.0, 220.0);
                const QString weight = getSvgProp(node, style, "font-weight");
                el.bold = weight.contains(QStringLiteral("bold"), Qt::CaseInsensitive) || weight.toInt() >= 600;
                const QString fStyle = getSvgProp(node, style, "font-style");
                el.italic = fStyle.contains(QStringLiteral("italic"), Qt::CaseInsensitive);
                el.textColor = parseSvgColor(getSvgProp(node, style, "fill"), QColor(20, 24, 32));
                if (el.textColor.alpha() == 0) el.textColor = QColor(20, 24, 32);

                const QString anchor = getSvgProp(node, style, "text-anchor");
                if (anchor == QStringLiteral("middle")) {
                    el.textAlignment = Qt::AlignCenter;
                } else if (anchor == QStringLiteral("end")) {
                    el.textAlignment = Qt::AlignRight | Qt::AlignVCenter;
                } else {
                    el.textAlignment = Qt::AlignLeft | Qt::AlignVCenter;
                }
                el.zValue = zIndex++;
                outPoster.elements.append(el);
                continue;
            }

            if (tag == QStringLiteral("rect")) {
                const double x = parseSvgLength(QString::fromUtf8(node.attribute("x").as_string())) + curOffset.x();
                const double y = parseSvgLength(QString::fromUtf8(node.attribute("y").as_string())) + curOffset.y();
                const double w = parseSvgLength(QString::fromUtf8(node.attribute("width").as_string()));
                const double h = parseSvgLength(QString::fromUtf8(node.attribute("height").as_string()));
                const double rx = parseSvgLength(QString::fromUtf8(node.attribute("rx").as_string()));
                const QColor fill = parseSvgColor(getSvgProp(node, style, "fill"), Qt::black);

                // Full-page background rect check
                if (zIndex == 1.0 && std::abs(x - viewBox.x()) < 4.0 && std::abs(y - viewBox.y()) < 4.0 &&
                    w >= viewBox.width() * 0.96 && h >= viewBox.height() * 0.96 && fill.alpha() > 0) {
                    outPoster.background.mode = BackgroundFillMode::Solid;
                    outPoster.background.color1 = fill;
                    continue;
                }

                CanvasElementData el;
                el.id = CanvasElementData::createId();
                el.name = QStringLiteral("SVG Kutu");
                el.type = ElementType::Shape;
                el.shapeKind = (rx > 0.5) ? ShapeKind::RoundedRect : ShapeKind::Rectangle;
                el.cornerRadius = rx * sx;
                el.rect = mapRect(QRectF(x, y, w, h));
                el.fillColor = fill;
                el.strokeColor = parseSvgColor(getSvgProp(node, style, "stroke"), Qt::transparent);
                el.strokeWidth = parseSvgLength(getSvgProp(node, style, "stroke-width"), 0.0) * sx;
                el.opacity = getSvgProp(node, style, "opacity").isEmpty() ? 1.0 : getSvgProp(node, style, "opacity").toDouble();
                el.zValue = zIndex++;
                outPoster.elements.append(el);
                continue;
            }

            if (tag == QStringLiteral("circle") || tag == QStringLiteral("ellipse")) {
                const double cx = parseSvgLength(QString::fromUtf8(node.attribute("cx").as_string())) + curOffset.x();
                const double cy = parseSvgLength(QString::fromUtf8(node.attribute("cy").as_string())) + curOffset.y();
                const double rx = (tag == QStringLiteral("circle"))
                    ? parseSvgLength(QString::fromUtf8(node.attribute("r").as_string()))
                    : parseSvgLength(QString::fromUtf8(node.attribute("rx").as_string()));
                const double ry = (tag == QStringLiteral("circle"))
                    ? rx
                    : parseSvgLength(QString::fromUtf8(node.attribute("ry").as_string()));

                CanvasElementData el;
                el.id = CanvasElementData::createId();
                el.name = QStringLiteral("SVG Elips");
                el.type = ElementType::Shape;
                el.shapeKind = ShapeKind::Ellipse;
                el.rect = mapRect(QRectF(cx - rx, cy - ry, rx * 2.0, ry * 2.0));
                el.fillColor = parseSvgColor(getSvgProp(node, style, "fill"), Qt::black);
                el.strokeColor = parseSvgColor(getSvgProp(node, style, "stroke"), Qt::transparent);
                el.strokeWidth = parseSvgLength(getSvgProp(node, style, "stroke-width"), 0.0) * sx;
                el.zValue = zIndex++;
                outPoster.elements.append(el);
                continue;
            }

            if (tag == QStringLiteral("image")) {
                const double x = parseSvgLength(QString::fromUtf8(node.attribute("x").as_string())) + curOffset.x();
                const double y = parseSvgLength(QString::fromUtf8(node.attribute("y").as_string())) + curOffset.y();
                const double w = parseSvgLength(QString::fromUtf8(node.attribute("width").as_string()), 200.0);
                const double h = parseSvgLength(QString::fromUtf8(node.attribute("height").as_string()), 200.0);
                QString href = QString::fromUtf8(node.attribute("href").as_string());
                if (href.isEmpty()) href = QString::fromUtf8(node.attribute("xlink:href").as_string());

                CanvasElementData el;
                el.id = CanvasElementData::createId();
                el.name = QStringLiteral("SVG Görsel");
                el.type = ElementType::Image;
                el.rect = mapRect(QRectF(x, y, w, h));
                el.cornerRadius = 0.0;
                if (href.startsWith(QStringLiteral("data:image/"))) {
                    const int comma = href.indexOf(QLatin1Char(','));
                    if (comma > 0) {
                        el.imageData = QByteArray::fromBase64(href.mid(comma + 1).toLatin1());
                    }
                } else if (!href.isEmpty()) {
                    const QString resolved = baseDir.filePath(href);
                    QFile imgF(resolved);
                    if (imgF.open(QIODevice::ReadOnly)) {
                        el.imageData = imgF.readAll();
                    }
                }
                el.zValue = zIndex++;
                outPoster.elements.append(el);
                continue;
            }

            // Arbitrary <path>, <polygon>, <polyline>, <line>, or filtered <g> -> standalone SvgVector layer!
            QRectF bounds = renderer.boundsOnElement(nodeId);
            if (bounds.width() > 0.5 && bounds.height() > 0.5) {
                pugi::xml_document subDoc;
                pugi::xml_node subSvg = subDoc.append_child("svg");
                subSvg.append_attribute("xmlns") = "http://www.w3.org/2000/svg";
                const QByteArray vbStr = QStringLiteral("%1 %2 %3 %4")
                                             .arg(bounds.x(), 0, 'f', 2)
                                             .arg(bounds.y(), 0, 'f', 2)
                                             .arg(bounds.width(), 0, 'f', 2)
                                             .arg(bounds.height(), 0, 'f', 2)
                                             .toUtf8();
                subSvg.append_attribute("viewBox") = vbStr.constData();
                if (defsNode) {
                    subSvg.append_copy(defsNode);
                }
                pugi::xml_node wrapG = subSvg.append_child("g");
                if (!curOffset.isNull() && !node.attribute("transform")) {
                    const QByteArray trAttr = QStringLiteral("translate(%1,%2)")
                                                  .arg(curOffset.x(), 0, 'f', 2)
                                                  .arg(curOffset.y(), 0, 'f', 2)
                                                  .toUtf8();
                    wrapG.append_attribute("transform") = trAttr.constData();
                }
                wrapG.append_copy(node);

                std::ostringstream subOut;
                subDoc.save(subOut, "");

                CanvasElementData vecEl;
                vecEl.id = CanvasElementData::createId();
                vecEl.name = QStringLiteral("Vektör Katman (%1)").arg(tag);
                vecEl.type = ElementType::SvgVector;
                vecEl.rect = mapRect(bounds);
                vecEl.svgData = QByteArray::fromStdString(subOut.str());
                vecEl.zValue = zIndex++;
                outPoster.elements.append(vecEl);
            }
        }
    };

    processNodeList(processNodeList, svgRoot, QPointF(0.0, 0.0));
    return true;
}

bool SvgLayerExtractor::exportPosterToSvg(
    const PosterDocument& poster,
    const QString& outputSvgPath,
    QString* errorMessage) {
    pugi::xml_document doc;
    pugi::xml_node svg = doc.append_child("svg");
    svg.append_attribute("xmlns") = "http://www.w3.org/2000/svg";
    svg.append_attribute("width") = QString::number(poster.pageSize.width(), 'f', 0).toUtf8().constData();
    svg.append_attribute("height") = QString::number(poster.pageSize.height(), 'f', 0).toUtf8().constData();
    const QByteArray vb = QStringLiteral("0 0 %1 %2")
                              .arg(poster.pageSize.width(), 0, 'f', 0)
                              .arg(poster.pageSize.height(), 0, 'f', 0)
                              .toUtf8();
    svg.append_attribute("viewBox") = vb.constData();

    pugi::xml_node defs = svg.append_child("defs");

    // Background
    if (poster.background.mode == BackgroundFillMode::LinearGradient) {
        pugi::xml_node grad = defs.append_child("linearGradient");
        grad.append_attribute("id") = "bgGrad";
        grad.append_attribute("x1") = "0%";
        grad.append_attribute("y1") = "0%";
        grad.append_attribute("x2") = "100%";
        grad.append_attribute("y2") = "100%";
        pugi::xml_node s1 = grad.append_child("stop");
        s1.append_attribute("offset") = "0%";
        s1.append_attribute("stop-color") = poster.background.color1.name().toUtf8().constData();
        pugi::xml_node s2 = grad.append_child("stop");
        s2.append_attribute("offset") = "100%";
        s2.append_attribute("stop-color") = poster.background.color2.name().toUtf8().constData();

        pugi::xml_node bgRect = svg.append_child("rect");
        bgRect.append_attribute("x") = "0";
        bgRect.append_attribute("y") = "0";
        bgRect.append_attribute("width") = QString::number(poster.pageSize.width(), 'f', 0).toUtf8().constData();
        bgRect.append_attribute("height") = QString::number(poster.pageSize.height(), 'f', 0).toUtf8().constData();
        bgRect.append_attribute("fill") = "url(#bgGrad)";
    } else if (poster.background.mode == BackgroundFillMode::Image && !poster.background.imageData.isEmpty()) {
        pugi::xml_node img = svg.append_child("image");
        img.append_attribute("x") = "0";
        img.append_attribute("y") = "0";
        img.append_attribute("width") = QString::number(poster.pageSize.width(), 'f', 0).toUtf8().constData();
        img.append_attribute("height") = QString::number(poster.pageSize.height(), 'f', 0).toUtf8().constData();
        const QByteArray dataUri = "data:image/png;base64," + poster.background.imageData.toBase64();
        img.append_attribute("href") = dataUri.constData();
    } else {
        pugi::xml_node bgRect = svg.append_child("rect");
        bgRect.append_attribute("x") = "0";
        bgRect.append_attribute("y") = "0";
        bgRect.append_attribute("width") = QString::number(poster.pageSize.width(), 'f', 0).toUtf8().constData();
        bgRect.append_attribute("height") = QString::number(poster.pageSize.height(), 'f', 0).toUtf8().constData();
        bgRect.append_attribute("fill") = poster.background.color1.name().toUtf8().constData();
    }

    QVector<CanvasElementData> sorted = poster.elements;
    std::stable_sort(sorted.begin(), sorted.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
        return a.zValue < b.zValue;
    });

    for (const auto& el : sorted) {
        if (!el.visible) continue;

        if (el.type == ElementType::Text) {
            pugi::xml_node tNode = svg.append_child("text");
            const bool center = (el.textAlignment & Qt::AlignHCenter);
            const bool right = (el.textAlignment & Qt::AlignRight);
            const double anchorX = center ? el.rect.center().x() : (right ? el.rect.right() - 8.0 : el.rect.left() + 8.0);
            const QStringList lines = el.text.split(QLatin1Char('\n'));
            const double lineH = el.fontSize * 1.2;
            const double startY = el.rect.center().y() - ((lines.size() - 1) * lineH * 0.5) + el.fontSize * 0.35;

            tNode.append_attribute("x") = QString::number(anchorX, 'f', 1).toUtf8().constData();
            tNode.append_attribute("y") = QString::number(startY, 'f', 1).toUtf8().constData();
            tNode.append_attribute("font-family") = el.fontFamily.toUtf8().constData();
            tNode.append_attribute("font-size") = QString::number(el.fontSize, 'f', 1).toUtf8().constData();
            tNode.append_attribute("fill") = el.textColor.name().toUtf8().constData();
            if (el.bold) tNode.append_attribute("font-weight") = "bold";
            if (el.italic) tNode.append_attribute("font-style") = "italic";
            tNode.append_attribute("text-anchor") = center ? "middle" : (right ? "end" : "start");

            if (lines.size() <= 1) {
                tNode.text().set(el.text.toUtf8().constData());
            } else {
                for (int i = 0; i < lines.size(); ++i) {
                    pugi::xml_node ts = tNode.append_child("tspan");
                    ts.append_attribute("x") = QString::number(anchorX, 'f', 1).toUtf8().constData();
                    ts.append_attribute("dy") = (i == 0 ? "0" : QString::number(lineH, 'f', 1).toUtf8().constData());
                    ts.text().set(lines[i].toUtf8().constData());
                }
            }
        } else if (el.type == ElementType::Shape || el.type == ElementType::BackgroundPatch) {
            if (el.type == ElementType::BackgroundPatch || el.shapeKind == ShapeKind::Rectangle || el.shapeKind == ShapeKind::RoundedRect) {
                pugi::xml_node rNode = svg.append_child("rect");
                rNode.append_attribute("x") = QString::number(el.rect.x(), 'f', 1).toUtf8().constData();
                rNode.append_attribute("y") = QString::number(el.rect.y(), 'f', 1).toUtf8().constData();
                rNode.append_attribute("width") = QString::number(el.rect.width(), 'f', 1).toUtf8().constData();
                rNode.append_attribute("height") = QString::number(el.rect.height(), 'f', 1).toUtf8().constData();
                if (el.cornerRadius > 0.5 && el.shapeKind != ShapeKind::Rectangle) {
                    rNode.append_attribute("rx") = QString::number(el.cornerRadius, 'f', 1).toUtf8().constData();
                }
                rNode.append_attribute("fill") = (el.fillColor.alpha() > 0) ? el.fillColor.name().toUtf8().constData() : "none";
                if (el.strokeColor.alpha() > 0 && el.strokeWidth > 0.1) {
                    rNode.append_attribute("stroke") = el.strokeColor.name().toUtf8().constData();
                    rNode.append_attribute("stroke-width") = QString::number(el.strokeWidth, 'f', 1).toUtf8().constData();
                }
            } else if (el.shapeKind == ShapeKind::Ellipse) {
                pugi::xml_node eNode = svg.append_child("ellipse");
                eNode.append_attribute("cx") = QString::number(el.rect.center().x(), 'f', 1).toUtf8().constData();
                eNode.append_attribute("cy") = QString::number(el.rect.center().y(), 'f', 1).toUtf8().constData();
                eNode.append_attribute("rx") = QString::number(el.rect.width() * 0.5, 'f', 1).toUtf8().constData();
                eNode.append_attribute("ry") = QString::number(el.rect.height() * 0.5, 'f', 1).toUtf8().constData();
                eNode.append_attribute("fill") = (el.fillColor.alpha() > 0) ? el.fillColor.name().toUtf8().constData() : "none";
                if (el.strokeColor.alpha() > 0 && el.strokeWidth > 0.1) {
                    eNode.append_attribute("stroke") = el.strokeColor.name().toUtf8().constData();
                    eNode.append_attribute("stroke-width") = QString::number(el.strokeWidth, 'f', 1).toUtf8().constData();
                }
            } else {
                const QPainterPath p = CanvasRenderer::buildShapePath(el.shapeKind, el.rect, el.cornerRadius);
                pugi::xml_node pNode = svg.append_child("path");
                pNode.append_attribute("d") = svgPathDataFromPainterPath(p).toUtf8().constData();
                pNode.append_attribute("fill") = (el.fillColor.alpha() > 0 && el.shapeKind != ShapeKind::FrameBorder)
                    ? el.fillColor.name().toUtf8().constData() : "none";
                if (el.strokeColor.alpha() > 0 && el.strokeWidth > 0.1) {
                    pNode.append_attribute("stroke") = el.strokeColor.name().toUtf8().constData();
                    pNode.append_attribute("stroke-width") = QString::number(el.strokeWidth, 'f', 1).toUtf8().constData();
                }
            }
        } else if (el.type == ElementType::Image && !el.imageData.isEmpty()) {
            pugi::xml_node img = svg.append_child("image");
            img.append_attribute("x") = QString::number(el.rect.x(), 'f', 1).toUtf8().constData();
            img.append_attribute("y") = QString::number(el.rect.y(), 'f', 1).toUtf8().constData();
            img.append_attribute("width") = QString::number(el.rect.width(), 'f', 1).toUtf8().constData();
            img.append_attribute("height") = QString::number(el.rect.height(), 'f', 1).toUtf8().constData();
            const QByteArray uri = "data:image/png;base64," + el.imageData.toBase64();
            img.append_attribute("href") = uri.constData();
        } else if (el.type == ElementType::SvgVector && !el.svgData.isEmpty()) {
            pugi::xml_document subDoc;
            if (subDoc.load_buffer(el.svgData.constData(), static_cast<size_t>(el.svgData.size()))) {
                pugi::xml_node subRoot = subDoc.child("svg");
                if (subRoot) {
                    pugi::xml_node nested = svg.append_copy(subRoot);
                    nested.append_attribute("x") = QString::number(el.rect.x(), 'f', 1).toUtf8().constData();
                    nested.append_attribute("y") = QString::number(el.rect.y(), 'f', 1).toUtf8().constData();
                    nested.append_attribute("width") = QString::number(el.rect.width(), 'f', 1).toUtf8().constData();
                    nested.append_attribute("height") = QString::number(el.rect.height(), 'f', 1).toUtf8().constData();
                }
            }
        }
    }

    QFile outFile(outputSvgPath);
    if (!outFile.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("SVG kaydedilemedi: ") + outputSvgPath;
        return false;
    }
    std::ostringstream oss;
    doc.save(oss, "  ");
    const std::string xmlStr = oss.str();
    outFile.write(xmlStr.data(), static_cast<qint64>(xmlStr.size()));
    outFile.close();
    return true;
}

} // namespace OkulToren
