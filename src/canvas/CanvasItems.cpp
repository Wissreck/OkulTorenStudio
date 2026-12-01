#include "canvas/CanvasItems.hpp"
#include "canvas/CanvasScene.hpp"

#include <QCursor>
#include <QFileInfo>
#include <QFont>
#include <QGraphicsScene>
#include <QGraphicsSceneHoverEvent>
#include <QGraphicsSceneMouseEvent>
#include <QLinearGradient>
#include <QRadialGradient>
#include <QStyleOptionGraphicsItem>
#include <QTextOption>
#include <algorithm>
#include <cmath>
#include <numbers>

namespace OkulToren {

namespace {

constexpr double kHandleHalf = 6.5;
constexpr double kRotateStem = 26.0;

QPolygonF regularPolygon(const QRectF& rect, int sides, double startAngleRad = -std::numbers::pi / 2.0) {
    QPolygonF poly;
    const QPointF c = rect.center();
    const double rx = rect.width() * 0.5;
    const double ry = rect.height() * 0.5;
    const double step = 2.0 * std::numbers::pi / sides;
    for (int i = 0; i < sides; ++i) {
        const double a = startAngleRad + i * step;
        poly << QPointF(c.x() + rx * std::cos(a), c.y() + ry * std::sin(a));
    }
    return poly;
}

QPolygonF starPolygon(const QRectF& rect, int points, double innerRatio = 0.382, double startAngleRad = -std::numbers::pi / 2.0) {
    QPolygonF poly;
    const QPointF c = rect.center();
    const double rx = rect.width() * 0.5;
    const double ry = rect.height() * 0.5;
    const double step = std::numbers::pi / points;
    for (int i = 0; i < 2 * points; ++i) {
        const double r = (i % 2 == 0) ? 1.0 : innerRatio;
        const double a = startAngleRad + i * step;
        poly << QPointF(c.x() + rx * r * std::cos(a), c.y() + ry * r * std::sin(a));
    }
    return poly;
}

void drawStyledText(QPainter* painter, const CanvasElementData& d, const QRectF& textRect) {
    if (d.text.isEmpty() || textRect.width() < 2.0 || textRect.height() < 2.0) {
        return;
    }

    QFont font(d.fontFamily);
    font.setPixelSize(std::max(6, static_cast<int>(std::round(d.fontSize))));
    font.setBold(d.bold);
    font.setItalic(d.italic);
    font.setUnderline(d.underline);
    painter->setFont(font);

    QTextOption opt;
    opt.setAlignment(d.textAlignment);
    opt.setWrapMode(QTextOption::WrapAtWordBoundaryOrAnywhere);

    if (d.textShadow) {
        painter->setPen(QColor(0, 0, 0, 155));
        painter->drawText(textRect.translated(2.5, 2.5), d.text, opt);
    }

    painter->setPen(d.textColor);
    painter->drawText(textRect, d.text, opt);
}

} // namespace

void CanvasRenderer::paintBackground(QPainter* painter, const QRectF& pageRect, const BackgroundStyle& bg) {
    painter->save();
    if (bg.mode == BackgroundFillMode::Image && !bg.imageData.isEmpty()) {
        QImage img;
        if (img.loadFromData(bg.imageData)) {
            painter->drawImage(pageRect, img);
            painter->restore();
            return;
        }
    }

    if (bg.mode == BackgroundFillMode::LinearGradient) {
        const double rad = bg.angleDeg * std::numbers::pi / 180.0;
        const QPointF c = pageRect.center();
        const double halfDiag = std::hypot(pageRect.width(), pageRect.height()) * 0.5;
        QLinearGradient grad(
            c.x() - std::cos(rad) * halfDiag, c.y() - std::sin(rad) * halfDiag,
            c.x() + std::cos(rad) * halfDiag, c.y() + std::sin(rad) * halfDiag);
        grad.setColorAt(0.0, bg.color1);
        grad.setColorAt(1.0, bg.color2);
        painter->fillRect(pageRect, grad);
    } else if (bg.mode == BackgroundFillMode::RadialGradient) {
        QRadialGradient grad(pageRect.center(), std::max(pageRect.width(), pageRect.height()) * 0.65);
        grad.setColorAt(0.0, bg.color1);
        grad.setColorAt(1.0, bg.color2);
        painter->fillRect(pageRect, grad);
    } else {
        painter->fillRect(pageRect, bg.color1);
    }
    painter->restore();
}

QPainterPath CanvasRenderer::buildShapePath(ShapeKind kind, const QRectF& rect, double cornerRadius) {
    QPainterPath path;
    const double x = rect.x();
    const double y = rect.y();
    const double w = rect.width();
    const double h = rect.height();

    switch (kind) {
        case ShapeKind::Rectangle:
            path.addRect(rect);
            break;
        case ShapeKind::RoundedRect:
            path.addRoundedRect(rect, cornerRadius, cornerRadius);
            break;
        case ShapeKind::Ellipse:
            path.addEllipse(rect);
            break;
        case ShapeKind::Triangle:
            path.addPolygon(QPolygonF({QPointF(x + w * 0.5, y), QPointF(x + w, y + h), QPointF(x, y + h)}));
            path.closeSubpath();
            break;
        case ShapeKind::Diamond:
            path.addPolygon(QPolygonF({QPointF(x + w * 0.5, y), QPointF(x + w, y + h * 0.5),
                                       QPointF(x + w * 0.5, y + h), QPointF(x, y + h * 0.5)}));
            path.closeSubpath();
            break;
        case ShapeKind::Pentagon:
            path.addPolygon(regularPolygon(rect, 5));
            path.closeSubpath();
            break;
        case ShapeKind::Hexagon:
            path.addPolygon(regularPolygon(rect, 6, 0.0));
            path.closeSubpath();
            break;
        case ShapeKind::Star5:
            path.addPolygon(starPolygon(rect, 5, 0.382));
            path.closeSubpath();
            break;
        case ShapeKind::Star8:
            path.addPolygon(starPolygon(rect, 8, 0.52));
            path.closeSubpath();
            break;
        case ShapeKind::CrescentStar: {
            // Authentic Turkish Flag proportions inside rect
            const double unit = std::min(w / 1.25, h);
            const double cy = y + h * 0.5;
            const double outerR = unit * 0.44;
            const double outerCx = x + w * 0.38;
            QPainterPath outerCircle;
            outerCircle.addEllipse(QPointF(outerCx, cy), outerR, outerR);

            const double innerR = outerR * 0.80;
            const double innerCx = outerCx + outerR * 0.25;
            QPainterPath innerCircle;
            innerCircle.addEllipse(QPointF(innerCx, cy), innerR, innerR);

            path = outerCircle.subtracted(innerCircle);

            const double starR = outerR * 0.45;
            const QRectF starBox(outerCx + outerR * 0.62, cy - starR, starR * 2.0, starR * 2.0);
            QPainterPath starP;
            // Pointing slightly toward crescent center (-pi + pi/10)
            starP.addPolygon(starPolygon(starBox, 5, 0.382, -std::numbers::pi));
            starP.closeSubpath();
            path.addPath(starP);
            break;
        }
        case ShapeKind::ArrowRight: {
            const double headX = x + w * 0.65;
            path.addPolygon(QPolygonF({
                QPointF(x, y + h * 0.25), QPointF(headX, y + h * 0.25), QPointF(headX, y),
                QPointF(x + w, y + h * 0.5), QPointF(headX, y + h), QPointF(headX, y + h * 0.75),
                QPointF(x, y + h * 0.75)}));
            path.closeSubpath();
            break;
        }
        case ShapeKind::ArrowLeft: {
            const double headX = x + w * 0.35;
            path.addPolygon(QPolygonF({
                QPointF(x + w, y + h * 0.25), QPointF(headX, y + h * 0.25), QPointF(headX, y),
                QPointF(x, y + h * 0.5), QPointF(headX, y + h), QPointF(headX, y + h * 0.75),
                QPointF(x + w, y + h * 0.75)}));
            path.closeSubpath();
            break;
        }
        case ShapeKind::ArrowUp: {
            const double headY = y + h * 0.35;
            path.addPolygon(QPolygonF({
                QPointF(x + w * 0.5, y), QPointF(x + w, headY), QPointF(x + w * 0.75, headY),
                QPointF(x + w * 0.75, y + h), QPointF(x + w * 0.25, y + h),
                QPointF(x + w * 0.25, headY), QPointF(x, headY)}));
            path.closeSubpath();
            break;
        }
        case ShapeKind::ArrowDown: {
            const double headY = y + h * 0.65;
            path.addPolygon(QPolygonF({
                QPointF(x + w * 0.25, y), QPointF(x + w * 0.75, y), QPointF(x + w * 0.75, headY),
                QPointF(x + w, headY), QPointF(x + w * 0.5, y + h),
                QPointF(x, headY), QPointF(x + w * 0.25, headY)}));
            path.closeSubpath();
            break;
        }
        case ShapeKind::Line:
            path.moveTo(x, y + h * 0.5);
            path.lineTo(x + w, y + h * 0.5);
            break;
        case ShapeKind::Callout: {
            const QRectF body(x, y, w, h * 0.78);
            path.addRoundedRect(body, 14.0, 14.0);
            QPainterPath tail;
            tail.addPolygon(QPolygonF({
                QPointF(x + w * 0.22, y + h * 0.76),
                QPointF(x + w * 0.36, y + h * 0.76),
                QPointF(x + w * 0.18, y + h)}));
            tail.closeSubpath();
            path = path.united(tail);
            break;
        }
        case ShapeKind::BannerRibbon: {
            const double notch = std::min(w * 0.05, h * 0.42);
            path.addPolygon(QPolygonF({
                QPointF(x, y),
                QPointF(x + w, y),
                QPointF(x + w - notch, y + h * 0.5),
                QPointF(x + w, y + h),
                QPointF(x, y + h),
                QPointF(x + notch, y + h * 0.5)}));
            path.closeSubpath();
            break;
        }
        case ShapeKind::FrameBorder: {
            path.addRect(rect);
            const double inset = std::clamp(std::min(w, h) * 0.02, 8.0, 22.0);
            path.addRect(rect.adjusted(inset, inset, -inset, -inset));
            break;
        }
        case ShapeKind::BadgeRosette: {
            path.addPolygon(starPolygon(rect, 24, 0.88));
            path.closeSubpath();
            break;
        }
    }
    return path;
}

void CanvasRenderer::paintElement(QPainter* painter, const CanvasElementData& d, const QRectF& localRect, bool editorHints) {
    if (!d.visible) {
        return;
    }

    painter->save();
    painter->setRenderHint(QPainter::Antialiasing, true);
    painter->setRenderHint(QPainter::TextAntialiasing, true);
    painter->setRenderHint(QPainter::SmoothPixmapTransform, true);
    painter->setOpacity(painter->opacity() * std::clamp(d.opacity, 0.0, 1.0));

    auto makeFillBrush = [&](const QRectF& box) -> QBrush {
        if (d.useGradientFill) {
            QLinearGradient g(box.topLeft(), box.bottomRight());
            g.setColorAt(0.0, d.fillColor);
            g.setColorAt(1.0, d.fillColor2);
            return QBrush(g);
        }
        return QBrush(d.fillColor);
    };

    auto makeStrokePen = [&]() -> QPen {
        if (d.strokeWidth <= 0.01 || d.strokeColor.alpha() == 0) {
            return Qt::NoPen;
        }
        QPen p(d.strokeColor, d.strokeWidth);
        p.setJoinStyle(Qt::RoundJoin);
        return p;
    };

    switch (d.type) {
        case ElementType::BackgroundPatch: {
            painter->setPen(editorHints ? QPen(QColor(255, 200, 60, 120), 1.0, Qt::DashLine) : Qt::NoPen);
            painter->setBrush(makeFillBrush(localRect));
            painter->drawRoundedRect(localRect, d.cornerRadius, d.cornerRadius);
            break;
        }
        case ElementType::Text: {
            if (d.fillColor.alpha() > 0 || d.useGradientFill || (d.strokeWidth > 0.01 && d.strokeColor.alpha() > 0)) {
                painter->setBrush(makeFillBrush(localRect));
                painter->setPen(makeStrokePen());
                painter->drawRoundedRect(localRect, d.cornerRadius, d.cornerRadius);
            } else if (editorHints) {
                painter->setBrush(Qt::NoBrush);
                painter->setPen(QPen(QColor(255, 255, 255, 45), 1.0, Qt::DotLine));
                painter->drawRect(localRect);
            }
            const QRectF padRect = localRect.adjusted(10.0, 6.0, -10.0, -6.0);
            drawStyledText(painter, d, padRect.width() > 8.0 ? padRect : localRect);
            break;
        }
        case ElementType::Shape: {
            const QPainterPath shapePath = buildShapePath(d.shapeKind, localRect, d.cornerRadius);
            if (d.shapeKind == ShapeKind::Line) {
                QPen linePen(d.strokeColor.alpha() > 0 ? d.strokeColor : d.fillColor, std::max(2.0, d.strokeWidth));
                linePen.setCapStyle(Qt::RoundCap);
                painter->setPen(linePen);
                painter->setBrush(Qt::NoBrush);
                painter->drawPath(shapePath);
            } else if (d.shapeKind == ShapeKind::FrameBorder) {
                painter->setBrush(Qt::NoBrush);
                QPen framePen(d.strokeColor.alpha() > 0 ? d.strokeColor : QColor(245, 205, 105), std::max(1.5, d.strokeWidth));
                painter->setPen(framePen);
                painter->drawPath(shapePath);
            } else {
                painter->setBrush(makeFillBrush(localRect));
                painter->setPen(makeStrokePen());
                painter->drawPath(shapePath);
            }
            if (!d.text.isEmpty()) {
                drawStyledText(painter, d, localRect.adjusted(12.0, 8.0, -12.0, -8.0));
            }
            break;
        }
        case ElementType::Image: {
            QImage img;
            if (!d.imageData.isEmpty()) {
                img.loadFromData(d.imageData);
            } else if (!d.sourceFilePath.isEmpty() && QFileInfo::exists(d.sourceFilePath)) {
                img.load(d.sourceFilePath);
            }

            if (!img.isNull()) {
                const QRect srcRect(
                    static_cast<int>(d.cropNormalized.x() * img.width()),
                    static_cast<int>(d.cropNormalized.y() * img.height()),
                    std::max(1, static_cast<int>(d.cropNormalized.width() * img.width())),
                    std::max(1, static_cast<int>(d.cropNormalized.height() * img.height())));

                if (d.cornerRadius > 0.5) {
                    QPainterPath clip;
                    clip.addRoundedRect(localRect, d.cornerRadius, d.cornerRadius);
                    painter->save();
                    painter->setClipPath(clip);
                    painter->drawImage(localRect, img, srcRect);
                    painter->restore();
                } else {
                    painter->drawImage(localRect, img, srcRect);
                }
            } else {
                painter->fillRect(localRect, QColor(50, 60, 80, 180));
                painter->setPen(Qt::white);
                painter->drawText(localRect, Qt::AlignCenter, QStringLiteral("[Görsel]"));
            }

            if (d.strokeWidth > 0.01 && d.strokeColor.alpha() > 0) {
                painter->setBrush(Qt::NoBrush);
                painter->setPen(makeStrokePen());
                painter->drawRoundedRect(localRect, d.cornerRadius, d.cornerRadius);
            }
            break;
        }
        case ElementType::SvgVector: {
            if (!d.svgData.isEmpty()) {
                QSvgRenderer svg(d.svgData);
                if (svg.isValid()) {
                    svg.render(painter, localRect);
                }
            } else if (!d.sourceFilePath.isEmpty() && QFileInfo::exists(d.sourceFilePath)) {
                QSvgRenderer svg(d.sourceFilePath);
                if (svg.isValid()) {
                    svg.render(painter, localRect);
                }
            }
            break;
        }
        case ElementType::Table: {
            const int rows = std::max(1, d.rows);
            const int cols = std::max(1, d.cols);
            const double cellW = localRect.width() / cols;
            const double cellH = localRect.height() / rows;

            QFont baseFont(d.fontFamily);
            baseFont.setPixelSize(std::max(8, static_cast<int>(std::round(d.fontSize))));

            const QPen gridPen(d.strokeColor.alpha() > 0 ? d.strokeColor : QColor(160, 175, 195), std::max(1.0, d.strokeWidth));

            for (int r = 0; r < rows; ++r) {
                for (int c = 0; c < cols; ++c) {
                    const QRectF cellRect(localRect.x() + c * cellW, localRect.y() + r * cellH, cellW, cellH);
                    TableCellData cell;
                    if (r < d.cells.size() && c < d.cells[r].size()) {
                        cell = d.cells[r][c];
                    }

                    painter->setPen(gridPen);
                    painter->setBrush(cell.bgColor);
                    painter->drawRect(cellRect);

                    if (!cell.text.isEmpty()) {
                        QFont cf = baseFont;
                        cf.setBold(cell.bold);
                        painter->setFont(cf);
                        painter->setPen(cell.textColor);
                        QTextOption opt;
                        opt.setAlignment(cell.alignment);
                        opt.setWrapMode(QTextOption::WrapAtWordBoundaryOrAnywhere);
                        painter->drawText(cellRect.adjusted(8.0, 4.0, -8.0, -4.0), cell.text, opt);
                    }
                }
            }
            break;
        }
        case ElementType::Group: {
            if (editorHints) {
                painter->setBrush(Qt::NoBrush);
                painter->setPen(QPen(QColor(110, 190, 255, 90), 1.0, Qt::DashLine));
                painter->drawRect(localRect);
            }
            // Children store rect relative to group's top-left (0..groupWidth, 0..groupHeight)
            for (const auto& child : d.children) {
                painter->save();
                const QRectF childLocal(
                    localRect.x() + child.rect.x(),
                    localRect.y() + child.rect.y(),
                    child.rect.width(),
                    child.rect.height());
                if (std::abs(child.rotation) > 0.01) {
                    const QPointF cc = childLocal.center();
                    painter->translate(cc);
                    painter->rotate(child.rotation);
                    painter->translate(-cc);
                }
                paintElement(painter, child, childLocal, false);
                painter->restore();
            }
            break;
        }
        case ElementType::Media: {
            painter->setBrush(QColor(18, 24, 36, 235));
            painter->setPen(QPen(QColor(90, 165, 255), 2.5));
            painter->drawRoundedRect(localRect, 12.0, 12.0);

            // Play triangle icon
            const double iconR = std::min(localRect.width(), localRect.height()) * 0.22;
            const QPointF c = localRect.center() - QPointF(0, 14);
            painter->setBrush(QColor(235, 65, 80));
            painter->setPen(Qt::NoPen);
            painter->drawEllipse(c, iconR, iconR);

            painter->setBrush(Qt::white);
            const double tri = iconR * 0.48;
            painter->drawPolygon(QPolygonF({
                QPointF(c.x() - tri * 0.6, c.y() - tri),
                QPointF(c.x() - tri * 0.6, c.y() + tri),
                QPointF(c.x() + tri, c.y())}));

            const QFileInfo fi(d.mediaPath);
            const QString label = QStringLiteral("%1: %2")
                                      .arg(d.mediaIsVideo ? QStringLiteral("VİDEO") : QStringLiteral("SES"))
                                      .arg(fi.fileName().isEmpty() ? d.name : fi.fileName());
            QFont f(d.fontFamily);
            f.setPixelSize(18);
            f.setBold(true);
            painter->setFont(f);
            painter->setPen(Qt::white);
            painter->drawText(QRectF(localRect.x() + 12, localRect.bottom() - 44, localRect.width() - 24, 34),
                              Qt::AlignCenter, label);
            break;
        }
    }

    painter->restore();
}

QImage CanvasRenderer::renderSlideToImage(const SlideData& slide, const QSize& targetSize) {
    QImage img(targetSize, QImage::Format_ARGB32_Premultiplied);
    img.fill(Qt::black);

    QPainter painter(&img);
    painter.setRenderHint(QPainter::Antialiasing, true);
    painter.setRenderHint(QPainter::TextAntialiasing, true);
    painter.setRenderHint(QPainter::SmoothPixmapTransform, true);

    const double sx = static_cast<double>(targetSize.width()) / std::max(1.0, slide.size.width());
    const double sy = static_cast<double>(targetSize.height()) / std::max(1.0, slide.size.height());
    painter.scale(sx, sy);

    const QRectF logicalRect(0.0, 0.0, slide.size.width(), slide.size.height());
    paintBackground(&painter, logicalRect, slide.background);

    QVector<CanvasElementData> sorted = slide.elements;
    std::stable_sort(sorted.begin(), sorted.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
        return a.zValue < b.zValue;
    });

    for (const auto& el : sorted) {
        if (!el.visible) continue;
        painter.save();
        if (std::abs(el.rotation) > 0.01) {
            const QPointF c = el.rect.center();
            painter.translate(c);
            painter.rotate(el.rotation);
            painter.translate(-c);
        }
        paintElement(&painter, el, el.rect, false);
        painter.restore();
    }
    return img;
}

QImage CanvasRenderer::renderPosterToImage(const PosterDocument& poster, const QSize& targetSize) {
    SlideData adapter;
    adapter.size = poster.pageSize;
    adapter.background = poster.background;
    adapter.elements = poster.elements;
    return renderSlideToImage(adapter, targetSize);
}

// ============================================================================
// CanvasObjectItem
// ============================================================================

CanvasObjectItem::CanvasObjectItem(const CanvasElementData& data, QGraphicsItem* parent)
    : QGraphicsObject(parent), m_data(data) {
    if (m_data.id.isEmpty()) {
        m_data.id = CanvasElementData::createId();
    }
    if (m_data.type == ElementType::Table) {
        m_data.ensureValidTable();
    }
    setAcceptHoverEvents(true);
    setFlags(QGraphicsItem::ItemIsSelectable | QGraphicsItem::ItemSendsGeometryChanges);
    syncTransformFromData();
}

void CanvasObjectItem::setElementData(const CanvasElementData& data) {
    prepareGeometryChange();
    m_data = data;
    if (m_data.type == ElementType::Table) {
        m_data.ensureValidTable();
    }
    syncTransformFromData();
    update();
}

void CanvasObjectItem::setPresentationMode(bool presentationMode) {
    m_presentationMode = presentationMode;
    setFlag(QGraphicsItem::ItemIsSelectable, !presentationMode && !m_data.locked);
    setAcceptHoverEvents(!presentationMode);
    update();
}

void CanvasObjectItem::syncTransformFromData() {
    setPos(m_data.rect.topLeft());
    setTransformOriginPoint(QPointF(m_data.rect.width() * 0.5, m_data.rect.height() * 0.5));
    setRotation(m_data.rotation);
    setZValue(m_data.zValue);
    setVisible(m_data.visible);
    setFlag(QGraphicsItem::ItemIsSelectable, !m_presentationMode && !m_data.locked);
}

QRectF CanvasObjectItem::boundingRect() const {
    const double pad = m_presentationMode ? 4.0 : (kRotateStem + 14.0);
    return QRectF(0.0, 0.0, m_data.rect.width(), m_data.rect.height()).adjusted(-pad, -pad, pad, pad);
}

QRectF CanvasObjectItem::handleRect(HandleRole role) const {
    const double w = m_data.rect.width();
    const double h = m_data.rect.height();
    QPointF c;
    switch (role) {
        case HandleRole::ResizeNW: c = QPointF(0.0, 0.0); break;
        case HandleRole::ResizeN:  c = QPointF(w * 0.5, 0.0); break;
        case HandleRole::ResizeNE: c = QPointF(w, 0.0); break;
        case HandleRole::ResizeE:  c = QPointF(w, h * 0.5); break;
        case HandleRole::ResizeSE: c = QPointF(w, h); break;
        case HandleRole::ResizeS:  c = QPointF(w * 0.5, h); break;
        case HandleRole::ResizeSW: c = QPointF(0.0, h); break;
        case HandleRole::ResizeW:  c = QPointF(0.0, h * 0.5); break;
        case HandleRole::Rotate:   c = QPointF(w * 0.5, -kRotateStem); break;
        default: return QRectF();
    }
    return QRectF(c.x() - kHandleHalf, c.y() - kHandleHalf, kHandleHalf * 2.0, kHandleHalf * 2.0);
}

CanvasObjectItem::HandleRole CanvasObjectItem::hitTestHandle(const QPointF& localPos) const {
    if (!isSelected() || m_data.locked || m_presentationMode) {
        return HandleRole::None;
    }

    const HandleRole roles[] = {
        HandleRole::Rotate,
        HandleRole::ResizeNW, HandleRole::ResizeN, HandleRole::ResizeNE,
        HandleRole::ResizeE, HandleRole::ResizeSE, HandleRole::ResizeS,
        HandleRole::ResizeSW, HandleRole::ResizeW
    };
    for (HandleRole r : roles) {
        if (handleRect(r).adjusted(-3.0, -3.0, 3.0, 3.0).contains(localPos)) {
            return r;
        }
    }
    if (QRectF(0.0, 0.0, m_data.rect.width(), m_data.rect.height()).contains(localPos)) {
        return HandleRole::Move;
    }
    return HandleRole::None;
}

void CanvasObjectItem::paint(QPainter* painter, const QStyleOptionGraphicsItem* option, QWidget* /*widget*/) {
    const QRectF localBox(0.0, 0.0, m_data.rect.width(), m_data.rect.height());
    CanvasRenderer::paintElement(painter, m_data, localBox, !m_presentationMode);

    if (!m_presentationMode && (option->state & QStyle::State_Selected)) {
        painter->save();
        painter->setRenderHint(QPainter::Antialiasing, true);

        QPen selPen(QColor(56, 165, 255), 2.0, Qt::DashLine);
        painter->setPen(selPen);
        painter->setBrush(Qt::NoBrush);
        painter->drawRect(localBox);

        if (!m_data.locked) {
            // Rotation stem + circle
            painter->setPen(QPen(QColor(56, 165, 255), 1.8));
            painter->drawLine(QPointF(localBox.width() * 0.5, 0.0), QPointF(localBox.width() * 0.5, -kRotateStem));

            painter->setBrush(QColor(255, 210, 80));
            painter->setPen(QPen(QColor(30, 40, 55), 1.5));
            painter->drawEllipse(handleRect(HandleRole::Rotate));

            // 8 resize handles
            painter->setBrush(Qt::white);
            painter->setPen(QPen(QColor(32, 130, 230), 1.8));
            const HandleRole resizeRoles[] = {
                HandleRole::ResizeNW, HandleRole::ResizeN, HandleRole::ResizeNE,
                HandleRole::ResizeE, HandleRole::ResizeSE, HandleRole::ResizeS,
                HandleRole::ResizeSW, HandleRole::ResizeW
            };
            for (HandleRole r : resizeRoles) {
                painter->drawRect(handleRect(r));
            }
        }
        painter->restore();
    }
}

bool CanvasObjectItem::hitTestTableCell(const QPointF& localPos, int& outRow, int& outCol, QRectF& outCellRect) const {
    if (m_data.type != ElementType::Table) {
        return false;
    }
    const int rows = std::max(1, m_data.rows);
    const int cols = std::max(1, m_data.cols);
    const double w = m_data.rect.width();
    const double h = m_data.rect.height();
    if (localPos.x() < 0 || localPos.y() < 0 || localPos.x() > w || localPos.y() > h) {
        return false;
    }
    const double cellW = w / cols;
    const double cellH = h / rows;
    outCol = std::clamp(static_cast<int>(localPos.x() / cellW), 0, cols - 1);
    outRow = std::clamp(static_cast<int>(localPos.y() / cellH), 0, rows - 1);
    outCellRect = QRectF(outCol * cellW, outRow * cellH, cellW, cellH);
    return true;
}

void CanvasObjectItem::hoverMoveEvent(QGraphicsSceneHoverEvent* event) {
    if (m_presentationMode || m_data.locked) {
        setCursor(Qt::ArrowCursor);
        return;
    }

    switch (hitTestHandle(event->pos())) {
        case HandleRole::ResizeNW:
        case HandleRole::ResizeSE:
            setCursor(Qt::SizeFDiagCursor);
            break;
        case HandleRole::ResizeNE:
        case HandleRole::ResizeSW:
            setCursor(Qt::SizeBDiagCursor);
            break;
        case HandleRole::ResizeN:
        case HandleRole::ResizeS:
            setCursor(Qt::SizeVerCursor);
            break;
        case HandleRole::ResizeE:
        case HandleRole::ResizeW:
            setCursor(Qt::SizeHorCursor);
            break;
        case HandleRole::Rotate:
            setCursor(Qt::CrossCursor);
            break;
        case HandleRole::Move:
            setCursor(Qt::SizeAllCursor);
            break;
        case HandleRole::None:
            setCursor(isSelected() ? Qt::SizeAllCursor : Qt::PointingHandCursor);
            break;
    }
    QGraphicsObject::hoverMoveEvent(event);
}

void CanvasObjectItem::mousePressEvent(QGraphicsSceneMouseEvent* event) {
    if (m_presentationMode) {
        event->ignore();
        return;
    }

    emit itemClickedInEditor(this);

    if (event->button() == Qt::LeftButton && !m_data.locked) {
        HandleRole role = hitTestHandle(event->pos());
        if (role == HandleRole::None && QRectF(0.0, 0.0, m_data.rect.width(), m_data.rect.height()).contains(event->pos())) {
            role = HandleRole::Move;
        }
        if (role != HandleRole::None) {
            if (!isSelected()) {
                if (!(event->modifiers() & (Qt::ControlModifier | Qt::ShiftModifier)) && scene()) {
                    scene()->clearSelection();
                }
                setSelected(true);
            }
            m_activeHandle = role;
            m_interactionBefore = m_data;
            m_pressScenePos = event->scenePos();
            m_pressRect = m_data.rect;
            m_pressRotation = m_data.rotation;
            m_interacting = true;
            event->accept();
            return;
        }
    }

    QGraphicsObject::mousePressEvent(event);
}

void CanvasObjectItem::mouseMoveEvent(QGraphicsSceneMouseEvent* event) {
    if (!m_interacting || m_activeHandle == HandleRole::None) {
        QGraphicsObject::mouseMoveEvent(event);
        return;
    }

    const QPointF delta = event->scenePos() - m_pressScenePos;
    prepareGeometryChange();

    if (m_activeHandle == HandleRole::Move) {
        QRectF proposed = m_pressRect.translated(delta);
        if (!(event->modifiers() & Qt::AltModifier)) {
            if (auto* cs = dynamic_cast<CanvasScene*>(scene())) {
                proposed = cs->snapRectWhileMoving(m_data.id, proposed);
            }
        }
        m_data.rect = proposed;
    } else if (m_activeHandle == HandleRole::Rotate) {
        const QPointF centerScene = m_pressRect.center();
        const double angleRad = std::atan2(event->scenePos().y() - centerScene.y(),
                                           event->scenePos().x() - centerScene.x());
        double deg = angleRad * 180.0 / std::numbers::pi + 90.0;
        if (event->modifiers() & Qt::ShiftModifier) {
            deg = std::round(deg / 15.0) * 15.0;
        }
        m_data.rotation = deg;
    } else {
        QRectF r = m_pressRect;
        constexpr double minSize = 24.0;

        if (m_activeHandle == HandleRole::ResizeE || m_activeHandle == HandleRole::ResizeNE || m_activeHandle == HandleRole::ResizeSE) {
            r.setWidth(std::max(minSize, m_pressRect.width() + delta.x()));
        }
        if (m_activeHandle == HandleRole::ResizeS || m_activeHandle == HandleRole::ResizeSE || m_activeHandle == HandleRole::ResizeSW) {
            r.setHeight(std::max(minSize, m_pressRect.height() + delta.y()));
        }
        if (m_activeHandle == HandleRole::ResizeW || m_activeHandle == HandleRole::ResizeNW || m_activeHandle == HandleRole::ResizeSW) {
            const double newLeft = std::min(m_pressRect.right() - minSize, m_pressRect.left() + delta.x());
            r.setLeft(newLeft);
        }
        if (m_activeHandle == HandleRole::ResizeN || m_activeHandle == HandleRole::ResizeNW || m_activeHandle == HandleRole::ResizeNE) {
            const double newTop = std::min(m_pressRect.bottom() - minSize, m_pressRect.top() + delta.y());
            r.setTop(newTop);
        }

        // Scale group children proportionally when group is resized
        if (m_data.type == ElementType::Group && m_pressRect.width() > 1.0 && m_pressRect.height() > 1.0) {
            const double sx = r.width() / m_pressRect.width();
            const double sy = r.height() / m_pressRect.height();
            for (int i = 0; i < m_data.children.size() && i < m_interactionBefore.children.size(); ++i) {
                const QRectF orig = m_interactionBefore.children[i].rect;
                m_data.children[i].rect = QRectF(orig.x() * sx, orig.y() * sy, orig.width() * sx, orig.height() * sy);
            }
        }
        m_data.rect = r;
    }

    syncTransformFromData();
    update();
    event->accept();
}

void CanvasObjectItem::mouseReleaseEvent(QGraphicsSceneMouseEvent* event) {
    if (m_interacting) {
        m_interacting = false;
        m_activeHandle = HandleRole::None;
        if (auto* cs = dynamic_cast<CanvasScene*>(scene())) {
            cs->clearSnapGuides();
        }
        if (m_data.rect != m_interactionBefore.rect || std::abs(m_data.rotation - m_interactionBefore.rotation) > 0.01) {
            emit geometryChangeCommitted(m_interactionBefore, m_data);
        }
        event->accept();
        return;
    }
    QGraphicsObject::mouseReleaseEvent(event);
}

void CanvasObjectItem::mouseDoubleClickEvent(QGraphicsSceneMouseEvent* event) {
    if (m_presentationMode || m_data.locked) {
        event->ignore();
        return;
    }

    if (m_data.type == ElementType::Table) {
        int r = 0, c = 0;
        QRectF cellBox;
        if (hitTestTableCell(event->pos(), r, c, cellBox)) {
            emit requestInlineEdit(this, r, c);
            event->accept();
            return;
        }
    } else if (m_data.type == ElementType::Text || m_data.type == ElementType::Shape) {
        emit requestInlineEdit(this, -1, -1);
        event->accept();
        return;
    }

    QGraphicsObject::mouseDoubleClickEvent(event);
}

} // namespace OkulToren
