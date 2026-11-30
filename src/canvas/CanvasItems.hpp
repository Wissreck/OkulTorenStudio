#pragma once

#include "models/DocumentModels.hpp"

#include <QGraphicsObject>
#include <QImage>
#include <QPainter>
#include <QPainterPath>
#include <QSvgRenderer>
#include <memory>

namespace OkulToren {

class CanvasRenderer {
public:
    static void paintBackground(QPainter* painter, const QRectF& pageRect, const BackgroundStyle& bg);
    static void paintElement(QPainter* painter, const CanvasElementData& data, const QRectF& localRect, bool editorHints = false);
    static QPainterPath buildShapePath(ShapeKind kind, const QRectF& rect, double cornerRadius = 14.0);
    static QImage renderSlideToImage(const SlideData& slide, const QSize& targetSize);
    static QImage renderPosterToImage(const PosterDocument& poster, const QSize& targetSize);
};

class CanvasObjectItem : public QGraphicsObject {
    Q_OBJECT
public:
    enum class HandleRole {
        None = 0,
        Move,
        ResizeNW,
        ResizeN,
        ResizeNE,
        ResizeE,
        ResizeSE,
        ResizeS,
        ResizeSW,
        ResizeW,
        Rotate
    };

    explicit CanvasObjectItem(const CanvasElementData& data, QGraphicsItem* parent = nullptr);

    const CanvasElementData& elementData() const { return m_data; }
    void setElementData(const CanvasElementData& data);
    QString elementId() const { return m_data.id; }

    void setPresentationMode(bool presentationMode);
    bool isPresentationMode() const { return m_presentationMode; }

    QRectF boundingRect() const override;
    void paint(QPainter* painter, const QStyleOptionGraphicsItem* option, QWidget* widget) override;

    // Hit-test table cell at item-local point
    bool hitTestTableCell(const QPointF& localPos, int& outRow, int& outCol, QRectF& outCellRect) const;

signals:
    void geometryChangeCommitted(const CanvasElementData& before, const CanvasElementData& after);
    void requestInlineEdit(CanvasObjectItem* item, int tableRow, int tableCol);
    void itemClickedInEditor(CanvasObjectItem* item);

protected:
    void mousePressEvent(QGraphicsSceneMouseEvent* event) override;
    void mouseMoveEvent(QGraphicsSceneMouseEvent* event) override;
    void mouseReleaseEvent(QGraphicsSceneMouseEvent* event) override;
    void mouseDoubleClickEvent(QGraphicsSceneMouseEvent* event) override;
    void hoverMoveEvent(QGraphicsSceneHoverEvent* event) override;

private:
    void syncTransformFromData();
    HandleRole hitTestHandle(const QPointF& localPos) const;
    QRectF handleRect(HandleRole role) const;

    CanvasElementData m_data;
    CanvasElementData m_interactionBefore;
    HandleRole m_activeHandle = HandleRole::None;
    QPointF m_pressScenePos;
    QRectF m_pressRect;
    double m_pressRotation = 0.0;
    bool m_interacting = false;
    bool m_presentationMode = false;

    mutable QImage m_cachedImage;
    mutable QByteArray m_cachedImageSignature;
    mutable std::unique_ptr<QSvgRenderer> m_svgRenderer;
    mutable QByteArray m_cachedSvgData;
};

} // namespace OkulToren
