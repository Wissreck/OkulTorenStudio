#pragma once

#include "photo/ImageProcessor.hpp"

#include <QCheckBox>
#include <QComboBox>
#include <QImage>
#include <QLabel>
#include <QPushButton>
#include <QSlider>
#include <QVector>
#include <QWidget>

namespace OkulToren {

class PhotoPreviewCanvas : public QWidget {
    Q_OBJECT
public:
    explicit PhotoPreviewCanvas(QWidget* parent = nullptr);

    void setDisplayImage(const QImage& img);
    void setCropMode(bool active);
    bool isCropMode() const { return m_cropMode; }

signals:
    void cropRegionSelected(const QRectF& normalizedRect);
    void colorPicked(const QColor& color);

protected:
    void paintEvent(QPaintEvent* event) override;
    void mousePressEvent(QMouseEvent* event) override;
    void mouseMoveEvent(QMouseEvent* event) override;
    void mouseReleaseEvent(QMouseEvent* event) override;

private:
    QRectF fittedImageRect() const;

    QImage m_image;
    bool m_cropMode = false;
    bool m_draggingCrop = false;
    QPointF m_cropStart;
    QPointF m_cropCurrent;
};

class PhotoEditorPanel : public QWidget {
    Q_OBJECT
public:
    explicit PhotoEditorPanel(QWidget* parent = nullptr);

    bool loadImageFromFile(const QString& filePath);
    QImage currentProcessedImage() const { return m_processedImage; }

signals:
    void sendImageToActiveDesign(const QImage& image, const QString& name);

private slots:
    void openImageDialog();
    void saveImageDialog();
    void recomputePreview();
    void resetAdjustments();
    void pushUndoSnapshot();
    void undoEdit();

private:
    QImage m_baseImage;       // Image after destructive ops (crop/rotate/flip/bg-remove)
    QImage m_processedImage;  // Image after live adjustments
    QVector<QImage> m_undoStack;
    QString m_currentFileName = QStringLiteral("duzenlenmis_foto");
    QColor m_keyColor = Qt::white;
    bool m_updatingUi = false;

    PhotoPreviewCanvas* m_canvas = nullptr;
    QLabel* m_infoLabel = nullptr;

    QComboBox* m_filterCombo = nullptr;
    QSlider* m_slBrightness = nullptr;
    QSlider* m_slContrast = nullptr;
    QSlider* m_slSaturation = nullptr;
    QSlider* m_slWarmth = nullptr;
    QSlider* m_slSharpness = nullptr;
    QSlider* m_slBlur = nullptr;
    QSlider* m_slVignette = nullptr;

    QPushButton* m_btnCrop = nullptr;
    QPushButton* m_btnKeyColor = nullptr;
    QSlider* m_slBgTolerance = nullptr;
    QCheckBox* m_chkContiguousBg = nullptr;
};

} // namespace OkulToren
