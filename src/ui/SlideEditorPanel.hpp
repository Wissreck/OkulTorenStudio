#pragma once

#include "canvas/CanvasScene.hpp"
#include "canvas/CanvasView.hpp"
#include "models/DocumentModels.hpp"
#include "ui/InspectorWidget.hpp"

#include <QComboBox>
#include <QDoubleSpinBox>
#include <QFontComboBox>
#include <QImage>
#include <QLabel>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSlider>
#include <QWidget>

namespace OkulToren {

class SlideEditorPanel : public QWidget {
    Q_OBJECT
public:
    explicit SlideEditorPanel(PagePreset initialPreset = PagePreset::Presentation_16_9, QWidget* parent = nullptr);

    void setSlides(const QVector<SlideData>& slides);
    QVector<SlideData> exportSlides();
    int currentSlideIndex() const { return m_currentIndex; }
    void selectSlide(int index);
    void refreshCanvasTheme();

    void openAnyFileDialog();
    void savePptxFileDialog();
    void exportPdfFileDialog();
    void exportPngFileDialog();
    void exportSvgFileDialog();

    bool loadFromFile(const QString& filePath, QString* errorMessage = nullptr);
    void insertEditedPhoto(const QImage& image, const QString& name);

    QString projectFilePath() const { return m_projectFilePath; }
    void setProjectFilePath(const QString& path) { m_projectFilePath = path; }
    QString recoveryId() const { return m_recoveryId; }
    PagePreset currentPagePreset() const;

    bool isModified() const { return m_dirty; }
    void setModified(bool dirty);

signals:
    void startPresentationRequested(int startSlideIndex);
    void slidesChanged();
    void saveProjectRequested();
    void saveProjectAsRequested();
    void modifiedChanged(bool modified);

private slots:
    void onSlideListRowChanged(int row);
    void onPagePresetChanged(int index);
    void syncActiveSceneToSlideModel();
    void refreshCurrentThumbnail();

    void addNewSlide();
    void duplicateCurrentSlide();
    void deleteCurrentSlide();
    void moveCurrentSlide(int delta);
    void applySlideLayout(int layoutKind);
    void applyBackgroundToAllSlides(const BackgroundStyle& bg);

    void insertTextBox();
    void insertShape(ShapeKind kind);
    void insertTable();
    void insertImageOrSvg();
    void insertMediaElement();
    void insertQrCode();

    void onPrimarySelectionChangedForQuickBar(const CanvasElementData* elem);

private:
    void rebuildThumbnailList();

    QVector<SlideData> m_slides;
    int m_currentIndex = 0;
    bool m_switchingSlide = false;
    bool m_syncingQuickBar = false;
    bool m_syncingZoom = false;

    QListWidget* m_slideList = nullptr;
    CanvasScene* m_scene = nullptr;
    CanvasView* m_view = nullptr;
    InspectorWidget* m_inspector = nullptr;
    QWidget* m_notesCard = nullptr;
    QPlainTextEdit* m_notesEdit = nullptr;

    // Contextual Quick Format Bar
    QWidget* m_quickFormatBar = nullptr;
    QFontComboBox* m_qfFont = nullptr;
    QDoubleSpinBox* m_qfSize = nullptr;
    QPushButton* m_qfBold = nullptr;
    QPushButton* m_qfItalic = nullptr;
    QPushButton* m_qfUnderline = nullptr;

    // Bottom Zoom & Grid Bar
    QSlider* m_zoomSlider = nullptr;
    QLabel* m_zoomLabel = nullptr;

    QComboBox* m_pagePresetCombo = nullptr;
    QComboBox* m_transitionPicker = nullptr;
    QPushButton* m_btnSmartPatch = nullptr;

    QString m_projectFilePath;
    QString m_recoveryId;
    bool m_dirty = false;
};

} // namespace OkulToren
