#pragma once

#include "canvas/CanvasScene.hpp"

#include <QGraphicsRectItem>
#include <QGraphicsView>

namespace OkulToren {

class CanvasView : public QGraphicsView {
    Q_OBJECT
public:
    explicit CanvasView(CanvasScene* scene, QWidget* parent = nullptr);

    CanvasScene* canvasScene() const { return m_canvasScene; }

    void fitPageInView();
    void setZoomPercent(int percent);
    int zoomPercent() const { return m_zoomPercent; }

    void setSmartPatchToolActive(bool active);
    bool isSmartPatchToolActive() const { return m_smartPatchActive; }

signals:
    void zoomChanged(int percent);
    void smartPatchFinished();
    void quickInsertTextRequested();
    void quickInsertShapeRequested(ShapeKind kind);
    void quickInsertTableRequested();
    void quickInsertImageRequested();
    void quickInsertMediaRequested();

protected:
    void wheelEvent(QWheelEvent* event) override;
    void resizeEvent(QResizeEvent* event) override;
    void mousePressEvent(QMouseEvent* event) override;
    void mouseMoveEvent(QMouseEvent* event) override;
    void mouseReleaseEvent(QMouseEvent* event) override;
    void contextMenuEvent(QContextMenuEvent* event) override;

private slots:
    void onInlineEditRequested(CanvasObjectItem* item, int tableRow, int tableCol);

private:
    CanvasScene* m_canvasScene = nullptr;
    int m_zoomPercent = 50;
    bool m_autoFitOnResize = true;
    bool m_fitting = false;
    bool m_fitScheduled = false;

    bool m_smartPatchActive = false;
    bool m_draggingPatch = false;
    QPointF m_patchStartScene;
    QGraphicsRectItem* m_patchPreviewItem = nullptr;
};

} // namespace OkulToren
