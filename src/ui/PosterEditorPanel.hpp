#pragma once

#include "canvas/CanvasScene.hpp"
#include "canvas/CanvasView.hpp"
#include "models/DocumentModels.hpp"
#include "ui/InspectorWidget.hpp"

#include <QComboBox>
#include <QListWidget>
#include <QPushButton>
#include <QWidget>

namespace OkulToren {

class PosterEditorPanel : public QWidget {
    Q_OBJECT
public:
    explicit PosterEditorPanel(QWidget* parent = nullptr);

    void setPosterDocument(const PosterDocument& doc);
    PosterDocument exportPosterDocument() const;
    void setSchoolNameHint(const QString& schoolName) { m_schoolName = schoolName; }

    bool openAnyPosterFile(const QString& filePath, QString* errorMessage = nullptr);
    void openPosterFileDialog();
    void exportPdfDialog();
    void exportPngDialog();
    void exportSvgDialog();
    void exportPptxDialog();

private slots:
    void onTemplateGalleryActivated(QListWidgetItem* item);
    void onPagePresetChanged(int index);

    void insertTextBox();
    void insertSelectedShape();
    void insertTable();
    void insertImageOrSvg();

private:
    PosterDocument m_currentDoc;
    QString m_schoolName = QStringLiteral("Cumhuriyet Anadolu Lisesi");
    bool m_updatingUi = false;

    QListWidget* m_templateGallery = nullptr;
    QComboBox* m_pagePresetCombo = nullptr;
    QComboBox* m_shapeCombo = nullptr;
    QPushButton* m_btnSmartPatch = nullptr;

    CanvasScene* m_scene = nullptr;
    CanvasView* m_view = nullptr;
    InspectorWidget* m_inspector = nullptr;
};

} // namespace OkulToren
