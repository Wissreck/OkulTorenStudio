#pragma once

#include "canvas/CanvasItems.hpp"
#include "models/DocumentModels.hpp"

#include <QGraphicsScene>
#include <QUndoStack>
#include <QVector>

namespace OkulToren {

class CanvasScene : public QGraphicsScene {
    Q_OBJECT
public:
    enum class AlignMode {
        Left = 0,
        HCenter,
        Right,
        Top,
        VCenter,
        Bottom
    };

    explicit CanvasScene(QObject* parent = nullptr);

    void setPageSize(const QSizeF& size);
    QSizeF pageSize() const { return m_pageSize; }
    QRectF pageRect() const { return QRectF(0.0, 0.0, m_pageSize.width(), m_pageSize.height()); }

    void loadDocument(const QSizeF& size, const BackgroundStyle& bg, const QVector<CanvasElementData>& elements);
    QVector<CanvasElementData> exportElements() const;

    const BackgroundStyle& backgroundStyle() const { return m_background; }
    void applyBackgroundDirect(const BackgroundStyle& bg);
    void changeBackgroundWithUndo(const BackgroundStyle& bg);

    QUndoStack* undoStack() const { return m_undoStack; }

    // Direct mutations called by Undo/Redo commands
    void addElementDirect(const CanvasElementData& data, bool selectNew = true);
    void removeElementByIdDirect(const QString& id);
    void updateElementDirect(const CanvasElementData& data);
    void replaceAllElementsDirect(const QVector<CanvasElementData>& elements);

    // User-facing undoable actions
    void addElementWithUndo(CanvasElementData data);
    void updateElementWithUndo(const CanvasElementData& after, const QString& label = QStringLiteral("Özellik Değiştir"));
    void deleteSelectedWithUndo();
    void duplicateSelectedWithUndo();
    void copySelectedToClipboard();
    void cutSelectedWithUndo();
    void pasteFromClipboardWithUndo();
    bool hasClipboard() const { return !m_clipboard.isEmpty(); }
    void groupSelectedWithUndo();
    void ungroupSelectedWithUndo();
    void toggleLockSelectedWithUndo();
    void bringSelectedForward(bool toFront);
    void sendSelectedBackward(bool toBack);
    void alignSelected(AlignMode mode);
    void distributeSelected(bool horizontal);

    // Grid & Smart Snap Guides
    void setShowGrid(bool show);
    bool showGrid() const { return m_showGrid; }
    void setSnapEnabled(bool enabled) { m_snapEnabled = enabled; }
    bool snapEnabled() const { return m_snapEnabled; }
    QRectF snapRectWhileMoving(const QString& movingId, const QRectF& proposed);
    void clearSnapGuides();

    CanvasObjectItem* findItemById(const QString& id) const;
    QVector<CanvasObjectItem*> selectedCanvasItems() const;
    CanvasObjectItem* primarySelectedItem() const;

    // Sample background color at a scene rectangle (used by Smart Patch Tool)
    QColor sampleRegionColor(const QRectF& targetRect) const;

signals:
    void documentModified();
    void primarySelectionChanged(const CanvasElementData* selectedOrNull);
    void inlineEditRequested(CanvasObjectItem* item, int tableRow, int tableCol);

protected:
    void drawBackground(QPainter* painter, const QRectF& rect) override;
    void drawForeground(QPainter* painter, const QRectF& rect) override;
    void keyPressEvent(QKeyEvent* event) override;

private:
    double nextTopZValue() const;
    void connectItemSignals(CanvasObjectItem* item);

    QSizeF m_pageSize = QSizeF(1920.0, 1080.0);
    BackgroundStyle m_background;
    QUndoStack* m_undoStack = nullptr;
    QVector<CanvasElementData> m_clipboard;

    bool m_showGrid = false;
    bool m_snapEnabled = true;
    QVector<QLineF> m_activeSnapGuides;
};

} // namespace OkulToren
