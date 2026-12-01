#pragma once

#include "canvas/CanvasScene.hpp"
#include "canvas/CanvasView.hpp"
#include "models/DocumentModels.hpp"
#include "ui/InspectorWidget.hpp"

#include <QComboBox>
#include <QImage>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QPushButton>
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

signals:
    void startPresentationRequested(int startSlideIndex);
    void slidesChanged();

private slots:
    void onSlideListRowChanged(int row);
    void onPagePresetChanged(int index);
    void syncActiveSceneToSlideModel();
    void refreshCurrentThumbnail();

    void addNewSlide();
    void duplicateCurrentSlide();
    void deleteCurrentSlide();
    void moveCurrentSlide(int delta);

    void insertTextBox();
    void insertShape(ShapeKind kind);
    void insertTable();
    void insertImageOrSvg();
    void insertMediaElement();

private:
    void rebuildThumbnailList();

    QVector<SlideData> m_slides;
    int m_currentIndex = 0;
    bool m_switchingSlide = false;

    QListWidget* m_slideList = nullptr;
    CanvasScene* m_scene = nullptr;
    CanvasView* m_view = nullptr;
    InspectorWidget* m_inspector = nullptr;
    QWidget* m_notesCard = nullptr;
    QPlainTextEdit* m_notesEdit = nullptr;

    QComboBox* m_pagePresetCombo = nullptr;
    QComboBox* m_transitionPicker = nullptr;
    QPushButton* m_btnSmartPatch = nullptr;
};

} // namespace OkulToren
