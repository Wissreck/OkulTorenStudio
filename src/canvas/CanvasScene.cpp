#include "canvas/CanvasScene.hpp"
#include "canvas/CanvasCommands.hpp"
#include "ui/ThemeManager.hpp"

#include <QKeyEvent>
#include <QPainter>
#include <QSet>
#include <algorithm>
#include <limits>

namespace OkulToren {

CanvasScene::CanvasScene(QObject* parent)
    : QGraphicsScene(parent) {
    m_undoStack = new QUndoStack(this);
    setSceneRect(QRectF(-300.0, -300.0, 2520.0, 1680.0));

    connect(this, &QGraphicsScene::selectionChanged, this, [this]() {
        CanvasObjectItem* item = primarySelectedItem();
        emit primarySelectionChanged(item ? &item->elementData() : nullptr);
    });
}

void CanvasScene::setPageSize(const QSizeF& size) {
    m_pageSize = QSizeF(std::max(100.0, size.width()), std::max(100.0, size.height()));
    const double pad = 350.0;
    setSceneRect(QRectF(-pad, -pad, m_pageSize.width() + pad * 2.0, m_pageSize.height() + pad * 2.0));
    update();
}

void CanvasScene::loadDocument(const QSizeF& size, const BackgroundStyle& bg, const QVector<CanvasElementData>& elements) {
    m_undoStack->clear();
    m_background = bg;
    setPageSize(size);
    replaceAllElementsDirect(elements);
}

QVector<CanvasElementData> CanvasScene::exportElements() const {
    QVector<CanvasElementData> out;
    for (QGraphicsItem* gi : items()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            out.append(ci->elementData());
        }
    }
    std::stable_sort(out.begin(), out.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
        return a.zValue < b.zValue;
    });
    return out;
}

void CanvasScene::applyBackgroundDirect(const BackgroundStyle& bg) {
    m_background = bg;
    update();
    emit documentModified();
}

void CanvasScene::changeBackgroundWithUndo(const BackgroundStyle& bg) {
    m_undoStack->push(new ChangeBackgroundCommand(this, m_background, bg));
}

void CanvasScene::connectItemSignals(CanvasObjectItem* item) {
    connect(item, &CanvasObjectItem::geometryChangeCommitted, this,
            [this](const CanvasElementData& before, const CanvasElementData& after) {
                m_undoStack->push(new ModifyElementCommand(this, before, after, QStringLiteral("Taşı / Boyutlandır")));
            });
    connect(item, &CanvasObjectItem::requestInlineEdit, this,
            [this](CanvasObjectItem* it, int row, int col) {
                emit inlineEditRequested(it, row, col);
            });
}

void CanvasScene::addElementDirect(const CanvasElementData& data, bool selectNew) {
    if (auto* existing = findItemById(data.id)) {
        existing->setElementData(data);
    } else {
        auto* item = new CanvasObjectItem(data);
        connectItemSignals(item);
        addItem(item);
        if (selectNew) {
            clearSelection();
            item->setSelected(true);
        }
    }
    emit documentModified();
    CanvasObjectItem* sel = primarySelectedItem();
    emit primarySelectionChanged(sel ? &sel->elementData() : nullptr);
}

void CanvasScene::removeElementByIdDirect(const QString& id) {
    if (auto* item = findItemById(id)) {
        removeItem(item);
        item->deleteLater();
        emit documentModified();
        CanvasObjectItem* sel = primarySelectedItem();
        emit primarySelectionChanged(sel ? &sel->elementData() : nullptr);
    }
}

void CanvasScene::updateElementDirect(const CanvasElementData& data) {
    if (auto* item = findItemById(data.id)) {
        item->setElementData(data);
        emit documentModified();
        if (item == primarySelectedItem()) {
            emit primarySelectionChanged(&item->elementData());
        }
    }
}

void CanvasScene::replaceAllElementsDirect(const QVector<CanvasElementData>& elements) {
    clearSelection();
    const QList<QGraphicsItem*> current = items();
    for (QGraphicsItem* gi : current) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            removeItem(ci);
            ci->deleteLater();
        }
    }
    for (const auto& el : elements) {
        auto* item = new CanvasObjectItem(el);
        connectItemSignals(item);
        addItem(item);
    }
    emit documentModified();
    emit primarySelectionChanged(nullptr);
}

double CanvasScene::nextTopZValue() const {
    double maxZ = 0.0;
    for (QGraphicsItem* gi : items()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            maxZ = std::max(maxZ, ci->elementData().zValue);
        }
    }
    return maxZ + 1.0;
}

void CanvasScene::addElementWithUndo(CanvasElementData data) {
    if (data.id.isEmpty()) {
        data.id = CanvasElementData::createId();
    }
    if (data.zValue <= 0.0) {
        data.zValue = nextTopZValue();
    }
    if (data.name.isEmpty()) {
        data.name = elementTypeDisplayName(data.type);
    }
    m_undoStack->push(new AddElementCommand(this, data));
}

void CanvasScene::updateElementWithUndo(const CanvasElementData& after, const QString& label) {
    if (auto* item = findItemById(after.id)) {
        m_undoStack->push(new ModifyElementCommand(this, item->elementData(), after, label));
    }
}

void CanvasScene::deleteSelectedWithUndo() {
    QVector<CanvasElementData> toRemove;
    for (auto* item : selectedCanvasItems()) {
        if (!item->elementData().locked) {
            toRemove.append(item->elementData());
        }
    }
    if (!toRemove.isEmpty()) {
        m_undoStack->push(new RemoveElementsCommand(this, toRemove));
    }
}

void CanvasScene::duplicateSelectedWithUndo() {
    const auto selected = selectedCanvasItems();
    if (selected.isEmpty()) return;
    for (auto* item : selected) {
        CanvasElementData copy = item->elementData();
        copy.id = CanvasElementData::createId();
        copy.rect.translate(30.0, 30.0);
        copy.zValue = nextTopZValue();
        m_undoStack->push(new AddElementCommand(this, copy, QStringLiteral("Nesne Çoğalt")));
    }
}

void CanvasScene::copySelectedToClipboard() {
    m_clipboard.clear();
    for (auto* item : selectedCanvasItems()) {
        m_clipboard.append(item->elementData());
    }
}

void CanvasScene::cutSelectedWithUndo() {
    copySelectedToClipboard();
    deleteSelectedWithUndo();
}

void CanvasScene::pasteFromClipboardWithUndo() {
    if (m_clipboard.isEmpty()) return;
    for (auto copy : m_clipboard) {
        copy.id = CanvasElementData::createId();
        copy.rect.translate(28.0, 28.0);
        copy.zValue = nextTopZValue();
        m_undoStack->push(new AddElementCommand(this, copy, QStringLiteral("Yapıştır")));
    }
}

void CanvasScene::groupSelectedWithUndo() {
    const auto selected = selectedCanvasItems();
    if (selected.size() < 2) {
        return;
    }

    const QVector<CanvasElementData> before = exportElements();
    QSet<QString> groupedIds;
    QRectF unionRect;
    bool first = true;
    double topZ = 0.0;

    QVector<CanvasElementData> selectedSorted;
    for (auto* it : selected) {
        selectedSorted.append(it->elementData());
        groupedIds.insert(it->elementId());
        topZ = std::max(topZ, it->elementData().zValue);
        if (first) {
            unionRect = it->elementData().rect;
            first = false;
        } else {
            unionRect = unionRect.united(it->elementData().rect);
        }
    }

    std::stable_sort(selectedSorted.begin(), selectedSorted.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
        return a.zValue < b.zValue;
    });

    CanvasElementData groupEl;
    groupEl.id = CanvasElementData::createId();
    groupEl.name = QStringLiteral("Grup (%1 öğe)").arg(selectedSorted.size());
    groupEl.type = ElementType::Group;
    groupEl.rect = unionRect;
    groupEl.zValue = topZ;

    for (auto child : selectedSorted) {
        child.rect.translate(-unionRect.topLeft());
        groupEl.children.append(child);
    }

    QVector<CanvasElementData> after;
    for (const auto& el : before) {
        if (!groupedIds.contains(el.id)) {
            after.append(el);
        }
    }
    after.append(groupEl);

    m_undoStack->push(new ReplaceElementListCommand(this, before, after, QStringLiteral("Nesneleri Grupla")));
    if (auto* gItem = findItemById(groupEl.id)) {
        gItem->setSelected(true);
    }
}

void CanvasScene::ungroupSelectedWithUndo() {
    const auto selected = selectedCanvasItems();
    bool hasGroup = false;
    for (auto* it : selected) {
        if (it->elementData().type == ElementType::Group) {
            hasGroup = true;
            break;
        }
    }
    if (!hasGroup) return;

    const QVector<CanvasElementData> before = exportElements();
    QSet<QString> ungroupIds;
    for (auto* it : selected) {
        if (it->elementData().type == ElementType::Group) {
            ungroupIds.insert(it->elementId());
        }
    }

    QVector<CanvasElementData> after;
    double zCursor = nextTopZValue();
    for (const auto& el : before) {
        if (ungroupIds.contains(el.id)) {
            for (auto child : el.children) {
                child.id = CanvasElementData::createId();
                child.rect.translate(el.rect.topLeft());
                child.zValue = zCursor;
                zCursor += 1.0;
                after.append(child);
            }
        } else {
            after.append(el);
        }
    }

    m_undoStack->push(new ReplaceElementListCommand(this, before, after, QStringLiteral("Grubu Çöz")));
}

void CanvasScene::bringSelectedForward(bool toFront) {
    auto* item = primarySelectedItem();
    if (!item) return;
    CanvasElementData after = item->elementData();
    after.zValue = toFront ? nextTopZValue() : (after.zValue + 1.5);
    updateElementWithUndo(after, QStringLiteral("Öne Getir"));
}

void CanvasScene::sendSelectedBackward(bool toBack) {
    auto* item = primarySelectedItem();
    if (!item) return;
    double minZ = 0.0;
    for (QGraphicsItem* gi : items()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            minZ = std::min(minZ, ci->elementData().zValue);
        }
    }
    CanvasElementData after = item->elementData();
    after.zValue = toBack ? (minZ - 1.0) : (after.zValue - 1.5);
    updateElementWithUndo(after, QStringLiteral("Arkaya Gönder"));
}

void CanvasScene::alignSelected(AlignMode mode) {
    const auto selected = selectedCanvasItems();
    if (selected.isEmpty()) return;

    if (selected.size() == 1) {
        CanvasElementData d = selected[0]->elementData();
        switch (mode) {
            case AlignMode::Left:    d.rect.moveLeft(40.0); break;
            case AlignMode::HCenter: d.rect.moveLeft((m_pageSize.width() - d.rect.width()) * 0.5); break;
            case AlignMode::Right:   d.rect.moveRight(m_pageSize.width() - 40.0); break;
            case AlignMode::Top:     d.rect.moveTop(40.0); break;
            case AlignMode::VCenter: d.rect.moveTop((m_pageSize.height() - d.rect.height()) * 0.5); break;
            case AlignMode::Bottom:  d.rect.moveBottom(m_pageSize.height() - 40.0); break;
        }
        updateElementWithUndo(d, QStringLiteral("Sayfaya Hizala"));
        return;
    }

    QRectF bounds = selected[0]->elementData().rect;
    for (auto* it : selected) {
        bounds = bounds.united(it->elementData().rect);
    }
    for (auto* it : selected) {
        CanvasElementData d = it->elementData();
        switch (mode) {
            case AlignMode::Left:    d.rect.moveLeft(bounds.left()); break;
            case AlignMode::HCenter: d.rect.moveLeft(bounds.center().x() - d.rect.width() * 0.5); break;
            case AlignMode::Right:   d.rect.moveRight(bounds.right()); break;
            case AlignMode::Top:     d.rect.moveTop(bounds.top()); break;
            case AlignMode::VCenter: d.rect.moveTop(bounds.center().y() - d.rect.height() * 0.5); break;
            case AlignMode::Bottom:  d.rect.moveBottom(bounds.bottom()); break;
        }
        updateElementWithUndo(d, QStringLiteral("Seçimi Hizala"));
    }
}

void CanvasScene::toggleLockSelectedWithUndo() {
    const auto selected = selectedCanvasItems();
    if (selected.isEmpty()) return;
    const bool lockAll = !selected.first()->elementData().locked;
    for (auto* it : selected) {
        CanvasElementData d = it->elementData();
        d.locked = lockAll;
        updateElementWithUndo(d, lockAll ? QStringLiteral("Kilitle") : QStringLiteral("Kilidi Aç"));
    }
}

void CanvasScene::distributeSelected(bool horizontal) {
    auto selected = selectedCanvasItems();
    if (selected.size() < 3) return;

    if (horizontal) {
        std::sort(selected.begin(), selected.end(), [](CanvasObjectItem* a, CanvasObjectItem* b) {
            return a->elementData().rect.left() < b->elementData().rect.left();
        });
        const double minX = selected.first()->elementData().rect.left();
        const double maxRight = selected.last()->elementData().rect.right();
        double totalW = 0.0;
        for (auto* it : selected) totalW += it->elementData().rect.width();
        const double gap = (maxRight - minX - totalW) / (selected.size() - 1);
        double cursor = minX;
        for (auto* it : selected) {
            CanvasElementData d = it->elementData();
            d.rect.moveLeft(cursor);
            cursor += d.rect.width() + gap;
            updateElementWithUndo(d, QStringLiteral("Yatay Eşit Dağıt"));
        }
    } else {
        std::sort(selected.begin(), selected.end(), [](CanvasObjectItem* a, CanvasObjectItem* b) {
            return a->elementData().rect.top() < b->elementData().rect.top();
        });
        const double minY = selected.first()->elementData().rect.top();
        const double maxBottom = selected.last()->elementData().rect.bottom();
        double totalH = 0.0;
        for (auto* it : selected) totalH += it->elementData().rect.height();
        const double gap = (maxBottom - minY - totalH) / (selected.size() - 1);
        double cursor = minY;
        for (auto* it : selected) {
            CanvasElementData d = it->elementData();
            d.rect.moveTop(cursor);
            cursor += d.rect.height() + gap;
            updateElementWithUndo(d, QStringLiteral("Dikey Eşit Dağıt"));
        }
    }
}

void CanvasScene::setShowGrid(bool show) {
    if (m_showGrid == show) return;
    m_showGrid = show;
    update();
}

QRectF CanvasScene::snapRectWhileMoving(const QString& movingId, const QRectF& proposed) {
    m_activeSnapGuides.clear();
    if (!m_snapEnabled) {
        update();
        return proposed;
    }

    constexpr double kThreshold = 10.0;
    QRectF snapped = proposed;

    QVector<double> vTargets = {0.0, 40.0, m_pageSize.width() * 0.5, m_pageSize.width() - 40.0, m_pageSize.width()};
    QVector<double> hTargets = {0.0, 40.0, m_pageSize.height() * 0.5, m_pageSize.height() - 40.0, m_pageSize.height()};

    for (QGraphicsItem* gi : items()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            if (ci->elementId() == movingId) continue;
            const QRectF r = ci->elementData().rect;
            vTargets.append(r.left());
            vTargets.append(r.center().x());
            vTargets.append(r.right());
            hTargets.append(r.top());
            hTargets.append(r.center().y());
            hTargets.append(r.bottom());
        }
    }

    double bestDx = kThreshold + 1.0;
    double snapGuideX = -1.0;
    const double xAnchors[3] = {proposed.left(), proposed.center().x(), proposed.right()};
    for (double target : vTargets) {
        for (double anchor : xAnchors) {
            const double diff = target - anchor;
            if (std::abs(diff) < std::abs(bestDx)) {
                bestDx = diff;
                snapGuideX = target;
            }
        }
    }
    if (std::abs(bestDx) <= kThreshold) {
        snapped.translate(bestDx, 0.0);
        m_activeSnapGuides.append(QLineF(snapGuideX, 0.0, snapGuideX, m_pageSize.height()));
    }

    double bestDy = kThreshold + 1.0;
    double snapGuideY = -1.0;
    const double yAnchors[3] = {proposed.top(), proposed.center().y(), proposed.bottom()};
    for (double target : hTargets) {
        for (double anchor : yAnchors) {
            const double diff = target - anchor;
            if (std::abs(diff) < std::abs(bestDy)) {
                bestDy = diff;
                snapGuideY = target;
            }
        }
    }
    if (std::abs(bestDy) <= kThreshold) {
        snapped.translate(0.0, bestDy);
        m_activeSnapGuides.append(QLineF(0.0, snapGuideY, m_pageSize.width(), snapGuideY));
    }

    update();
    return snapped;
}

void CanvasScene::clearSnapGuides() {
    if (!m_activeSnapGuides.isEmpty()) {
        m_activeSnapGuides.clear();
        update();
    }
}

CanvasObjectItem* CanvasScene::findItemById(const QString& id) const {
    for (QGraphicsItem* gi : items()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            if (ci->elementId() == id) {
                return ci;
            }
        }
    }
    return nullptr;
}

QVector<CanvasObjectItem*> CanvasScene::selectedCanvasItems() const {
    QVector<CanvasObjectItem*> list;
    for (QGraphicsItem* gi : selectedItems()) {
        if (auto* ci = dynamic_cast<CanvasObjectItem*>(gi)) {
            list.append(ci);
        }
    }
    return list;
}

CanvasObjectItem* CanvasScene::primarySelectedItem() const {
    const auto list = selectedCanvasItems();
    return list.isEmpty() ? nullptr : list.first();
}

QColor CanvasScene::sampleRegionColor(const QRectF& targetRect) const {
    SlideData temp;
    temp.size = m_pageSize;
    temp.background = m_background;
    temp.elements = exportElements();

    const QImage img = CanvasRenderer::renderSlideToImage(temp, QSize(
        std::max(100, static_cast<int>(m_pageSize.width() * 0.5)),
        std::max(100, static_cast<int>(m_pageSize.height() * 0.5))));

    const double sx = static_cast<double>(img.width()) / m_pageSize.width();
    const double sy = static_cast<double>(img.height()) / m_pageSize.height();

    // Sample perimeter pixels just outside targetRect so we capture the clean background color around the old text
    const QRect borderBox(
        std::clamp(static_cast<int>((targetRect.left() - 4.0) * sx), 0, img.width() - 1),
        std::clamp(static_cast<int>((targetRect.top() - 4.0) * sy), 0, img.height() - 1),
        std::max(2, static_cast<int>((targetRect.width() + 8.0) * sx)),
        std::max(2, static_cast<int>((targetRect.height() + 8.0) * sy)));

    long long rSum = 0, gSum = 0, bSum = 0, count = 0;
    auto accum = [&](int px, int py) {
        px = std::clamp(px, 0, img.width() - 1);
        py = std::clamp(py, 0, img.height() - 1);
        const QColor c = img.pixelColor(px, py);
        rSum += c.red();
        gSum += c.green();
        bSum += c.blue();
        ++count;
    };

    for (int x = borderBox.left(); x <= borderBox.right(); x += 2) {
        accum(x, borderBox.top());
        accum(x, borderBox.bottom());
    }
    for (int y = borderBox.top(); y <= borderBox.bottom(); y += 2) {
        accum(borderBox.left(), y);
        accum(borderBox.right(), y);
    }

    if (count == 0) {
        return m_background.color1;
    }
    return QColor(static_cast<int>(rSum / count),
                  static_cast<int>(gSum / count),
                  static_cast<int>(bSum / count));
}

void CanvasScene::drawBackground(QPainter* painter, const QRectF& rect) {
    // Theme-aware workspace surround
    const QColor surround = ThemeManager::canvasSurroundColor();
    painter->fillRect(rect, surround);

    const QRectF page = pageRect();
    // Soft layered drop shadow behind slide/poster page
    painter->fillRect(page.translated(0.0, 10.0).adjusted(-4.0, 0.0, 4.0, 4.0), QColor(0, 0, 0, 22));
    painter->fillRect(page.translated(0.0, 5.0).adjusted(-2.0, 0.0, 2.0, 2.0), QColor(0, 0, 0, 34));

    // Actual Slide / Poster Page
    CanvasRenderer::paintBackground(painter, page, m_background);

    // Optional subtle design grid overlay
    if (m_showGrid) {
        painter->save();
        painter->setClipRect(page);
        const bool darkBg = m_background.color1.lightness() < 128;
        painter->setPen(QPen(darkBg ? QColor(255, 255, 255, 28) : QColor(15, 23, 42, 24), 1.0));
        constexpr double step = 40.0;
        for (double x = step; x < m_pageSize.width(); x += step) {
            painter->drawLine(QPointF(x, 0.0), QPointF(x, m_pageSize.height()));
        }
        for (double y = step; y < m_pageSize.height(); y += step) {
            painter->drawLine(QPointF(0.0, y), QPointF(m_pageSize.width(), y));
        }
        painter->restore();
    }

    // Subtle crisp page border
    const bool darkSurround = surround.lightness() < 128;
    painter->setPen(QPen(darkSurround ? QColor(255, 255, 255, 34) : QColor(15, 23, 42, 28), 1.0));
    painter->setBrush(Qt::NoBrush);
    painter->drawRect(page);
}

void CanvasScene::drawForeground(QPainter* painter, const QRectF& /*rect*/) {
    if (m_activeSnapGuides.isEmpty()) return;
    painter->save();
    QPen pen(QColor("#EC4899"), 1.5, Qt::DashLine);
    pen.setCosmetic(true);
    painter->setPen(pen);
    for (const QLineF& ln : m_activeSnapGuides) {
        painter->drawLine(ln);
    }
    painter->restore();
}

void CanvasScene::keyPressEvent(QKeyEvent* event) {
    const auto mods = event->modifiers();
    if (event->key() == Qt::Key_Delete || event->key() == Qt::Key_Backspace) {
        deleteSelectedWithUndo();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_Z) {
        if (mods & Qt::ShiftModifier) {
            m_undoStack->redo();
        } else {
            m_undoStack->undo();
        }
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_Y) {
        m_undoStack->redo();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_X) {
        cutSelectedWithUndo();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_C) {
        copySelectedToClipboard();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_V) {
        pasteFromClipboardWithUndo();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_D) {
        duplicateSelectedWithUndo();
        event->accept();
        return;
    }
    if ((mods & Qt::ControlModifier) && event->key() == Qt::Key_G) {
        if (mods & Qt::ShiftModifier) {
            ungroupSelectedWithUndo();
        } else {
            groupSelectedWithUndo();
        }
        event->accept();
        return;
    }

    // Arrow key nudging
    const double step = (mods & Qt::ShiftModifier) ? 10.0 : 2.0;
    QPointF nudge(0.0, 0.0);
    if (event->key() == Qt::Key_Left) nudge.setX(-step);
    else if (event->key() == Qt::Key_Right) nudge.setX(step);
    else if (event->key() == Qt::Key_Up) nudge.setY(-step);
    else if (event->key() == Qt::Key_Down) nudge.setY(step);

    if (!nudge.isNull() && !selectedCanvasItems().isEmpty()) {
        for (auto* it : selectedCanvasItems()) {
            if (!it->elementData().locked) {
                CanvasElementData d = it->elementData();
                d.rect.translate(nudge);
                updateElementWithUndo(d, QStringLiteral("Kaydır"));
            }
        }
        event->accept();
        return;
    }

    QGraphicsScene::keyPressEvent(event);
}

} // namespace OkulToren
