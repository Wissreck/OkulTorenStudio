#include "canvas/CanvasView.hpp"

#include <QDialog>
#include <QDialogButtonBox>
#include <QLabel>
#include <QMouseEvent>
#include <QPlainTextEdit>
#include <QTimer>
#include <QVBoxLayout>
#include <QWheelEvent>
#include <algorithm>
#include <cmath>

namespace OkulToren {

CanvasView::CanvasView(CanvasScene* scene, QWidget* parent)
    : QGraphicsView(scene, parent), m_canvasScene(scene) {
    setRenderHints(QPainter::Antialiasing | QPainter::TextAntialiasing | QPainter::SmoothPixmapTransform);
    setDragMode(QGraphicsView::RubberBandDrag);
    setViewportUpdateMode(QGraphicsView::MinimalViewportUpdate);
    setTransformationAnchor(QGraphicsView::AnchorUnderMouse);
    setResizeAnchor(QGraphicsView::AnchorViewCenter);
    setHorizontalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    setVerticalScrollBarPolicy(Qt::ScrollBarAlwaysOff);

    if (m_canvasScene) {
        connect(m_canvasScene, &CanvasScene::inlineEditRequested, this, &CanvasView::onInlineEditRequested);
    }
}

void CanvasView::fitPageInView() {
    if (!m_canvasScene || m_fitting) return;
    if (viewport()->width() < 20 || viewport()->height() < 20) return;
    m_fitting = true;
    m_autoFitOnResize = true;
    setHorizontalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    setVerticalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    const QRectF target = m_canvasScene->pageRect().adjusted(-45.0, -45.0, 45.0, 45.0);
    fitInView(target, Qt::KeepAspectRatio);
    const double scaleX = transform().m11();
    m_zoomPercent = std::clamp(static_cast<int>(std::round(scaleX * 100.0)), 10, 500);
    m_fitting = false;
    emit zoomChanged(m_zoomPercent);
}

void CanvasView::setZoomPercent(int percent) {
    m_autoFitOnResize = false;
    setHorizontalScrollBarPolicy(Qt::ScrollBarAsNeeded);
    setVerticalScrollBarPolicy(Qt::ScrollBarAsNeeded);
    m_zoomPercent = std::clamp(percent, 15, 400);
    const double s = m_zoomPercent / 100.0;
    QTransform tr;
    tr.scale(s, s);
    setTransform(tr);
    emit zoomChanged(m_zoomPercent);
}

void CanvasView::setSmartPatchToolActive(bool active) {
    m_smartPatchActive = active;
    setDragMode(active ? QGraphicsView::NoDrag : QGraphicsView::RubberBandDrag);
    viewport()->setCursor(active ? Qt::CrossCursor : Qt::ArrowCursor);
}

void CanvasView::wheelEvent(QWheelEvent* event) {
    if (event->modifiers() & Qt::ControlModifier) {
        const int delta = event->angleDelta().y();
        const int step = (delta > 0) ? 10 : -10;
        setZoomPercent(m_zoomPercent + step);
        event->accept();
        return;
    }
    QGraphicsView::wheelEvent(event);
}

void CanvasView::resizeEvent(QResizeEvent* event) {
    QGraphicsView::resizeEvent(event);
    if (m_autoFitOnResize && !m_fitting && !m_fitScheduled) {
        m_fitScheduled = true;
        QTimer::singleShot(0, this, [this]() {
            m_fitScheduled = false;
            if (m_autoFitOnResize) {
                fitPageInView();
            }
        });
    }
}

void CanvasView::mousePressEvent(QMouseEvent* event) {
    if (m_smartPatchActive && event->button() == Qt::LeftButton && m_canvasScene) {
        m_draggingPatch = true;
        m_patchStartScene = mapToScene(event->pos());
        if (!m_patchPreviewItem) {
            m_patchPreviewItem = new QGraphicsRectItem();
            m_patchPreviewItem->setPen(QPen(QColor(255, 200, 50), 2.5, Qt::DashLine));
            m_patchPreviewItem->setBrush(QColor(255, 200, 50, 55));
            m_patchPreviewItem->setZValue(999999.0);
            m_canvasScene->addItem(m_patchPreviewItem);
        }
        m_patchPreviewItem->setRect(QRectF(m_patchStartScene, m_patchStartScene));
        m_patchPreviewItem->setVisible(true);
        event->accept();
        return;
    }
    QGraphicsView::mousePressEvent(event);
}

void CanvasView::mouseMoveEvent(QMouseEvent* event) {
    if (m_smartPatchActive && m_draggingPatch && m_patchPreviewItem) {
        const QPointF cur = mapToScene(event->pos());
        m_patchPreviewItem->setRect(QRectF(m_patchStartScene, cur).normalized());
        event->accept();
        return;
    }
    QGraphicsView::mouseMoveEvent(event);
}

void CanvasView::mouseReleaseEvent(QMouseEvent* event) {
    if (m_smartPatchActive && m_draggingPatch && m_canvasScene) {
        m_draggingPatch = false;
        const QPointF endPos = mapToScene(event->pos());
        const QRectF box = QRectF(m_patchStartScene, endPos).normalized();
        if (m_patchPreviewItem) {
            m_patchPreviewItem->setVisible(false);
        }
        setSmartPatchToolActive(false);

        if (box.width() >= 12.0 && box.height() >= 12.0) {
            const QColor sampled = m_canvasScene->sampleRegionColor(box);

            CanvasElementData patch;
            patch.id = CanvasElementData::createId();
            patch.name = QStringLiteral("Metin Yama / Kapatıcı");
            patch.type = ElementType::BackgroundPatch;
            patch.rect = box;
            patch.fillColor = sampled;
            patch.cornerRadius = 4.0;
            m_canvasScene->addElementWithUndo(patch);

            // Place a fresh editable text box right over the patched region
            CanvasElementData replacementText;
            replacementText.id = CanvasElementData::createId();
            replacementText.name = QStringLiteral("Yeni Metin");
            replacementText.type = ElementType::Text;
            replacementText.rect = box;
            replacementText.text = QStringLiteral("Yeni Metin Yazın");
            replacementText.fontSize = std::clamp(box.height() * 0.52, 14.0, 96.0);
            replacementText.bold = true;
            // Contrast color against sampled background
            const int luma = (sampled.red() * 299 + sampled.green() * 587 + sampled.blue() * 114) / 1000;
            replacementText.textColor = (luma > 140) ? QColor(20, 24, 32) : Qt::white;
            replacementText.textAlignment = Qt::AlignCenter;
            m_canvasScene->addElementWithUndo(replacementText);
        }

        emit smartPatchFinished();
        event->accept();
        return;
    }
    QGraphicsView::mouseReleaseEvent(event);
}

void CanvasView::onInlineEditRequested(CanvasObjectItem* item, int tableRow, int tableCol) {
    if (!item || !m_canvasScene) return;

    const CanvasElementData before = item->elementData();
    const bool isCell = (before.type == ElementType::Table && tableRow >= 0 && tableCol >= 0
                         && tableRow < before.cells.size() && tableCol < before.cells[tableRow].size());

    QDialog dlg(this);
    dlg.setWindowTitle(isCell
        ? QStringLiteral("Tablo Hücresini Düzenle (Satır %1, Sütun %2)").arg(tableRow + 1).arg(tableCol + 1)
        : QStringLiteral("Metni Düzenle"));
    dlg.resize(520, 280);

    auto* layout = new QVBoxLayout(&dlg);
    auto* hint = new QLabel(isCell
        ? QStringLiteral("Hücre metnini girin:")
        : QStringLiteral("Metni girin (Çok satırlı yazabilirsiniz):"), &dlg);
    layout->addWidget(hint);

    auto* editor = new QPlainTextEdit(&dlg);
    editor->setPlainText(isCell ? before.cells[tableRow][tableCol].text : before.text);
    editor->selectAll();
    layout->addWidget(editor, 1);

    auto* buttons = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, &dlg);
    connect(buttons, &QDialogButtonBox::accepted, &dlg, &QDialog::accept);
    connect(buttons, &QDialogButtonBox::rejected, &dlg, &QDialog::reject);
    layout->addWidget(buttons);

    editor->setFocus();
    if (dlg.exec() == QDialog::Accepted) {
        CanvasElementData after = before;
        if (isCell) {
            after.cells[tableRow][tableCol].text = editor->toPlainText();
        } else {
            after.text = editor->toPlainText();
        }
        m_canvasScene->updateElementWithUndo(after, QStringLiteral("Metni Güncelle"));
    }
}

} // namespace OkulToren
