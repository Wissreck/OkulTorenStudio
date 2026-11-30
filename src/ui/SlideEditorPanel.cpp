#include "ui/SlideEditorPanel.hpp"
#include "canvas/CanvasItems.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/SvgLayerExtractor.hpp"

#include <QBuffer>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QIcon>
#include <QLabel>
#include <QMessageBox>
#include <QPixmap>
#include <QSplitter>
#include <QTemporaryDir>
#include <QVBoxLayout>
#include <algorithm>
#include <cmath>

namespace OkulToren {

SlideEditorPanel::SlideEditorPanel(PagePreset initialPreset, QWidget* parent)
    : QWidget(parent) {
    auto* rootLayout = new QVBoxLayout(this);
    rootLayout->setContentsMargins(8, 8, 8, 8);
    rootLayout->setSpacing(6);

    // Clean 2-row Ribbon
    auto* ribbonFrame = new QGroupBox(this);
    auto* ribbonV = new QVBoxLayout(ribbonFrame);
    ribbonV->setContentsMargins(8, 6, 8, 6);
    ribbonV->setSpacing(6);

    auto* row1 = new QHBoxLayout();
    auto* btnOpenDoc = new QPushButton(QStringLiteral("Dosya Aç (PPTX / PDF / SVG / PNG)..."), ribbonFrame);
    btnOpenDoc->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: 600;"));
    auto* btnSavePptx = new QPushButton(QStringLiteral("PPTX Kaydet"), ribbonFrame);
    auto* btnExportPdf = new QPushButton(QStringLiteral("PDF Kaydet"), ribbonFrame);
    auto* btnExportPng = new QPushButton(QStringLiteral("PNG İndir"), ribbonFrame);
    auto* btnExportSvg = new QPushButton(QStringLiteral("SVG Kaydet"), ribbonFrame);

    m_pagePresetCombo = new QComboBox(ribbonFrame);
    for (int i = 0; i <= static_cast<int>(PagePreset::Social_Square); ++i) {
        m_pagePresetCombo->addItem(pagePresetDisplayName(static_cast<PagePreset>(i)), i);
    }
    m_pagePresetCombo->setCurrentIndex(static_cast<int>(initialPreset));

    auto* btnAddSlide = new QPushButton(QStringLiteral("+ Sayfa"), ribbonFrame);
    auto* btnDupSlide = new QPushButton(QStringLiteral("Çoğalt"), ribbonFrame);
    auto* btnDelSlide = new QPushButton(QStringLiteral("Sil"), ribbonFrame);

    auto* btnStartShow = new QPushButton(QStringLiteral("Sunumu Başlat (F5)"), ribbonFrame);
    btnStartShow->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-weight: 600; padding: 5px 12px;"));

    row1->addWidget(btnOpenDoc);
    row1->addWidget(btnSavePptx);
    row1->addWidget(btnExportPdf);
    row1->addWidget(btnExportPng);
    row1->addWidget(btnExportSvg);
    row1->addSpacing(8);
    row1->addWidget(m_pagePresetCombo);
    row1->addWidget(btnAddSlide);
    row1->addWidget(btnDupSlide);
    row1->addWidget(btnDelSlide);
    row1->addStretch(1);
    row1->addWidget(btnStartShow);
    ribbonV->addLayout(row1);

    auto* row2 = new QHBoxLayout();
    auto* btnUndo = new QPushButton(QStringLiteral("Geri Al"), ribbonFrame);
    auto* btnRedo = new QPushButton(QStringLiteral("Yinele"), ribbonFrame);
    auto* btnAddText = new QPushButton(QStringLiteral("+ Metin"), ribbonFrame);

    m_shapePicker = new QComboBox(ribbonFrame);
    for (int i = 0; i <= static_cast<int>(ShapeKind::BadgeRosette); ++i) {
        m_shapePicker->addItem(shapeKindDisplayName(static_cast<ShapeKind>(i)), i);
    }
    m_shapePicker->setCurrentIndex(static_cast<int>(ShapeKind::RoundedRect));
    auto* btnAddShape = new QPushButton(QStringLiteral("+ Şekil"), ribbonFrame);

    auto* btnAddTable = new QPushButton(QStringLiteral("+ Tablo"), ribbonFrame);
    auto* btnAddImg = new QPushButton(QStringLiteral("+ Görsel / SVG"), ribbonFrame);
    auto* btnAddMedia = new QPushButton(QStringLiteral("+ Video / Ses"), ribbonFrame);

    m_btnSmartPatch = new QPushButton(QStringLiteral("Yazı Sil / Değiştir"), ribbonFrame);
    m_btnSmartPatch->setCheckable(true);

    m_transitionPicker = new QComboBox(ribbonFrame);
    m_transitionPicker->addItems({
        QStringLiteral("Geçiş: Yok"),
        QStringLiteral("Geçiş: Yumuşak"),
        QStringLiteral("Geçiş: Soldan İtme"),
        QStringLiteral("Geçiş: Alttan İtme"),
        QStringLiteral("Geçiş: Sağa Silme"),
        QStringLiteral("Geçiş: Yakınlaşma")
    });

    auto* btnGroup = new QPushButton(QStringLiteral("Grupla"), ribbonFrame);
    auto* btnUngroup = new QPushButton(QStringLiteral("Çöz"), ribbonFrame);
    auto* btnCenterH = new QPushButton(QStringLiteral("Ortala"), ribbonFrame);
    auto* btnFit = new QPushButton(QStringLiteral("Sığdır"), ribbonFrame);

    row2->addWidget(btnUndo);
    row2->addWidget(btnRedo);
    row2->addSpacing(6);
    row2->addWidget(btnAddText);
    row2->addWidget(m_shapePicker);
    row2->addWidget(btnAddShape);
    row2->addWidget(btnAddTable);
    row2->addWidget(btnAddImg);
    row2->addWidget(btnAddMedia);
    row2->addWidget(m_btnSmartPatch);
    row2->addWidget(m_transitionPicker);
    row2->addStretch(1);
    row2->addWidget(btnGroup);
    row2->addWidget(btnUngroup);
    row2->addWidget(btnCenterH);
    row2->addWidget(btnFit);
    ribbonV->addLayout(row2);

    rootLayout->addWidget(ribbonFrame);

    // 3-Pane Workspace: Page Thumbnails | Canvas + Notes | Inspector
    auto* hSplit = new QSplitter(Qt::Horizontal, this);
    rootLayout->addWidget(hSplit, 1);

    auto* leftThumbPane = new QWidget(hSplit);
    leftThumbPane->setMinimumWidth(185);
    leftThumbPane->setMaximumWidth(240);
    auto* leftV = new QVBoxLayout(leftThumbPane);
    leftV->setContentsMargins(0, 0, 0, 0);

    m_slideList = new QListWidget(leftThumbPane);
    m_slideList->setIconSize(QSize(156, 92));
    m_slideList->setSpacing(6);
    leftV->addWidget(m_slideList, 1);

    auto* moveRow = new QHBoxLayout();
    auto* btnSlideUp = new QPushButton(QStringLiteral("Yukarı"), leftThumbPane);
    auto* btnSlideDown = new QPushButton(QStringLiteral("Aşağı"), leftThumbPane);
    moveRow->addWidget(btnSlideUp);
    moveRow->addWidget(btnSlideDown);
    leftV->addLayout(moveRow);

    auto* centerSplit = new QSplitter(Qt::Vertical, hSplit);
    m_scene = new CanvasScene(this);
    m_view = new CanvasView(m_scene, centerSplit);
    centerSplit->addWidget(m_view);

    auto* notesGroup = new QGroupBox(QStringLiteral("Konuşmacı Notları (Sunucu Ekranında Görünür)"), centerSplit);
    auto* notesLayout = new QVBoxLayout(notesGroup);
    notesLayout->setContentsMargins(6, 4, 6, 6);
    m_notesEdit = new QPlainTextEdit(notesGroup);
    m_notesEdit->setPlaceholderText(QStringLiteral("Bu sayfa / slayt için konuşmacı notu ekleyin..."));
    m_notesEdit->setMaximumHeight(80);
    notesLayout->addWidget(m_notesEdit);
    centerSplit->addWidget(notesGroup);
    centerSplit->setStretchFactor(0, 6);
    centerSplit->setStretchFactor(1, 1);

    m_inspector = new InspectorWidget(m_scene, true, hSplit);
    m_inspector->setMinimumWidth(300);
    m_inspector->setMaximumWidth(360);

    hSplit->setStretchFactor(0, 0);
    hSplit->setStretchFactor(1, 1);
    hSplit->setStretchFactor(2, 0);

    // Connections
    connect(btnOpenDoc, &QPushButton::clicked, this, &SlideEditorPanel::openAnyFileDialog);
    connect(btnSavePptx, &QPushButton::clicked, this, &SlideEditorPanel::savePptxFileDialog);
    connect(btnExportPdf, &QPushButton::clicked, this, &SlideEditorPanel::exportPdfFileDialog);
    connect(btnExportPng, &QPushButton::clicked, this, &SlideEditorPanel::exportPngFileDialog);
    connect(btnExportSvg, &QPushButton::clicked, this, &SlideEditorPanel::exportSvgFileDialog);

    connect(m_pagePresetCombo, &QComboBox::currentIndexChanged, this, &SlideEditorPanel::onPagePresetChanged);
    connect(btnAddSlide, &QPushButton::clicked, this, &SlideEditorPanel::addNewSlide);
    connect(btnDupSlide, &QPushButton::clicked, this, &SlideEditorPanel::duplicateCurrentSlide);
    connect(btnDelSlide, &QPushButton::clicked, this, &SlideEditorPanel::deleteCurrentSlide);
    connect(btnSlideUp, &QPushButton::clicked, this, [this]() { moveCurrentSlide(-1); });
    connect(btnSlideDown, &QPushButton::clicked, this, [this]() { moveCurrentSlide(1); });

    connect(btnUndo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::undo);
    connect(btnRedo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::redo);

    connect(btnAddText, &QPushButton::clicked, this, &SlideEditorPanel::insertTextBox);
    connect(btnAddShape, &QPushButton::clicked, this, &SlideEditorPanel::insertSelectedShape);
    connect(btnAddTable, &QPushButton::clicked, this, &SlideEditorPanel::insertTable);
    connect(btnAddImg, &QPushButton::clicked, this, &SlideEditorPanel::insertImageOrSvg);
    connect(btnAddMedia, &QPushButton::clicked, this, &SlideEditorPanel::insertMediaElement);

    connect(m_btnSmartPatch, &QPushButton::toggled, m_view, &CanvasView::setSmartPatchToolActive);
    connect(m_view, &CanvasView::smartPatchFinished, this, [this]() {
        m_btnSmartPatch->setChecked(false);
    });

    connect(btnGroup, &QPushButton::clicked, m_scene, &CanvasScene::groupSelectedWithUndo);
    connect(btnUngroup, &QPushButton::clicked, m_scene, &CanvasScene::ungroupSelectedWithUndo);
    connect(btnCenterH, &QPushButton::clicked, this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::HCenter); });
    connect(btnFit, &QPushButton::clicked, m_view, &CanvasView::fitPageInView);

    connect(btnStartShow, &QPushButton::clicked, this, [this]() {
        syncActiveSceneToSlideModel();
        emit startPresentationRequested(m_currentIndex);
    });

    connect(m_slideList, &QListWidget::currentRowChanged, this, &SlideEditorPanel::onSlideListRowChanged);

    connect(m_scene, &CanvasScene::documentModified, this, [this]() {
        if (m_switchingSlide) return;
        syncActiveSceneToSlideModel();
        refreshCurrentThumbnail();
        emit slidesChanged();
    });

    connect(m_notesEdit, &QPlainTextEdit::textChanged, this, [this]() {
        if (m_switchingSlide) return;
        if (m_currentIndex >= 0 && m_currentIndex < m_slides.size()) {
            m_slides[m_currentIndex].speakerNotes = m_notesEdit->toPlainText();
        }
    });

    connect(m_transitionPicker, &QComboBox::currentIndexChanged, this, [this](int idx) {
        if (m_switchingSlide) return;
        if (m_currentIndex >= 0 && m_currentIndex < m_slides.size()) {
            m_slides[m_currentIndex].transition = static_cast<SlideTransitionType>(idx);
        }
    });

    setSlides({SlideData::createBlank(QStringLiteral("Sayfa 1"), initialPreset)});
}

void SlideEditorPanel::setSlides(const QVector<SlideData>& slides) {
    m_switchingSlide = true;
    m_slides = slides.isEmpty() ? QVector<SlideData>{SlideData::createBlank()} : slides;
    m_currentIndex = 0;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(0);
}

QVector<SlideData> SlideEditorPanel::exportSlides() {
    syncActiveSceneToSlideModel();
    return m_slides;
}

void SlideEditorPanel::selectSlide(int index) {
    if (m_slides.isEmpty()) return;
    const int clamped = std::clamp(index, 0, static_cast<int>(m_slides.size()) - 1);
    m_switchingSlide = true;
    m_currentIndex = clamped;
    m_slideList->setCurrentRow(clamped);

    const SlideData& s = m_slides[clamped];
    m_scene->loadDocument(s.size, s.background, s.elements);
    m_notesEdit->setPlainText(s.speakerNotes);
    m_transitionPicker->setCurrentIndex(static_cast<int>(s.transition));
    m_view->fitPageInView();
    m_inspector->refreshLayerList();
    m_switchingSlide = false;
}

void SlideEditorPanel::onSlideListRowChanged(int row) {
    if (m_switchingSlide || row < 0 || row >= m_slides.size()) return;
    syncActiveSceneToSlideModel();
    selectSlide(row);
}

void SlideEditorPanel::onPagePresetChanged(int index) {
    if (m_switchingSlide || m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    const QSizeF sz = SlideData::presetDimensions(static_cast<PagePreset>(index));
    m_slides[m_currentIndex].size = sz;
    m_scene->setPageSize(sz);
    m_view->fitPageInView();
    refreshCurrentThumbnail();
}

void SlideEditorPanel::syncActiveSceneToSlideModel() {
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    SlideData& cur = m_slides[m_currentIndex];
    cur.size = m_scene->pageSize();
    cur.background = m_scene->backgroundStyle();
    cur.elements = m_scene->exportElements();
    cur.speakerNotes = m_notesEdit->toPlainText();
    cur.transition = static_cast<SlideTransitionType>(m_transitionPicker->currentIndex());
}

void SlideEditorPanel::rebuildThumbnailList() {
    m_slideList->clear();
    for (int i = 0; i < m_slides.size(); ++i) {
        const QImage thumb = CanvasRenderer::renderSlideToImage(m_slides[i], QSize(220, 128));
        auto* item = new QListWidgetItem(
            QIcon(QPixmap::fromImage(thumb)),
            QStringLiteral("%1. %2").arg(i + 1).arg(m_slides[i].title));
        m_slideList->addItem(item);
    }
}

void SlideEditorPanel::refreshCurrentThumbnail() {
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    if (auto* item = m_slideList->item(m_currentIndex)) {
        const QImage thumb = CanvasRenderer::renderSlideToImage(m_slides[m_currentIndex], QSize(220, 128));
        item->setIcon(QIcon(QPixmap::fromImage(thumb)));
        item->setText(QStringLiteral("%1. %2").arg(m_currentIndex + 1).arg(m_slides[m_currentIndex].title));
    }
}

void SlideEditorPanel::addNewSlide() {
    syncActiveSceneToSlideModel();
    const auto preset = static_cast<PagePreset>(m_pagePresetCombo->currentIndex());
    SlideData s = SlideData::createBlank(QStringLiteral("Sayfa %1").arg(m_slides.size() + 1), preset);
    if (!m_slides.isEmpty()) {
        s.size = m_slides[m_currentIndex].size;
    }

    const int insertPos = std::clamp(m_currentIndex + 1, 0, static_cast<int>(m_slides.size()));
    m_slides.insert(insertPos, s);
    m_switchingSlide = true;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(insertPos);
    emit slidesChanged();
}

void SlideEditorPanel::duplicateCurrentSlide() {
    syncActiveSceneToSlideModel();
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    SlideData copy = m_slides[m_currentIndex];
    copy.id = CanvasElementData::createId();
    copy.title += QStringLiteral(" (Kopya)");
    for (auto& el : copy.elements) el.id = CanvasElementData::createId();
    const int pos = m_currentIndex + 1;
    m_slides.insert(pos, copy);
    m_switchingSlide = true;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(pos);
    emit slidesChanged();
}

void SlideEditorPanel::deleteCurrentSlide() {
    if (m_slides.size() <= 1) {
        QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("En az 1 sayfa bulunmalıdır."));
        return;
    }
    m_slides.removeAt(m_currentIndex);
    const int nextIdx = std::min(m_currentIndex, static_cast<int>(m_slides.size()) - 1);
    m_switchingSlide = true;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(nextIdx);
    emit slidesChanged();
}

void SlideEditorPanel::moveCurrentSlide(int delta) {
    syncActiveSceneToSlideModel();
    const int target = m_currentIndex + delta;
    if (target < 0 || target >= m_slides.size()) return;
    m_slides.swapItemsAt(m_currentIndex, target);
    m_switchingSlide = true;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(target);
    emit slidesChanged();
}

void SlideEditorPanel::insertTextBox() {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = QStringLiteral("Metin");
    el.type = ElementType::Text;
    el.rect = QRectF(m_scene->pageSize().width() * 0.2, m_scene->pageSize().height() * 0.35, 680, 140);
    el.text = QStringLiteral("Metin eklemek için çift tıklayın");
    el.fontSize = 38.0;
    el.bold = true;
    el.textColor = (m_scene->backgroundStyle().color1.lightness() > 128) ? QColor(15, 23, 42) : Qt::white;
    el.textAlignment = Qt::AlignCenter;
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertSelectedShape() {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.shapeKind = static_cast<ShapeKind>(m_shapePicker->currentData().toInt());
    el.name = shapeKindDisplayName(el.shapeKind);
    el.type = ElementType::Shape;
    el.rect = QRectF(m_scene->pageSize().width() * 0.35, m_scene->pageSize().height() * 0.3, 360, 260);
    el.fillColor = QColor(37, 99, 235, 225);
    el.strokeColor = QColor(30, 64, 175);
    el.strokeWidth = 2.0;
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertTable() {
    CanvasElementData tbl;
    tbl.id = CanvasElementData::createId();
    tbl.name = QStringLiteral("Tablo");
    tbl.type = ElementType::Table;
    tbl.rect = QRectF(180, 220, 960, 380);
    tbl.rows = 4;
    tbl.cols = 3;
    tbl.fontSize = 22.0;
    tbl.strokeColor = QColor(148, 163, 184);
    tbl.strokeWidth = 1.5;
    tbl.ensureValidTable();

    for (int c = 0; c < tbl.cols; ++c) {
        tbl.cells[0][c].text = QStringLiteral("Başlık %1").arg(c + 1);
        tbl.cells[0][c].bold = true;
        tbl.cells[0][c].bgColor = QColor(37, 99, 235);
        tbl.cells[0][c].textColor = Qt::white;
    }
    for (int r = 1; r < tbl.rows; ++r) {
        for (int c = 0; c < tbl.cols; ++c) {
            tbl.cells[r][c].text = QStringLiteral("Hücre %1-%2").arg(r).arg(c + 1);
        }
    }
    m_scene->addElementWithUndo(tbl);
}

void SlideEditorPanel::insertImageOrSvg() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Görsel veya SVG Ekle"), QString(),
        QStringLiteral("Görsel ve SVG (*.png *.jpg *.jpeg *.webp *.bmp *.svg)"));
    if (path.isEmpty()) return;

    const QFileInfo fi(path);
    QFile file(path);
    if (!file.open(QIODevice::ReadOnly)) return;
    const QByteArray bytes = file.readAll();

    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = fi.baseName();
    if (fi.suffix().compare(QStringLiteral("svg"), Qt::CaseInsensitive) == 0) {
        el.type = ElementType::SvgVector;
        el.svgData = bytes;
        el.rect = QRectF(300, 200, 480, 480);
    } else {
        el.type = ElementType::Image;
        el.imageData = bytes;
        el.imageFormat = fi.suffix().toUpper();
        el.cornerRadius = 0.0;
        QImage img;
        img.loadFromData(bytes);
        const double aspect = (!img.isNull() && img.height() > 0) ? (double(img.width()) / img.height()) : 1.5;
        el.rect = QRectF(260, 180, std::min(960.0, 480.0 * aspect), 480.0);
    }
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertEditedPhoto(const QImage& image, const QString& name) {
    if (image.isNull()) return;
    QByteArray pngBytes;
    QBuffer buf(&pngBytes);
    buf.open(QIODevice::WriteOnly);
    image.save(&buf, "PNG");

    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = name.isEmpty() ? QStringLiteral("Düzenlenmiş Fotoğraf") : name;
    el.type = ElementType::Image;
    el.imageData = pngBytes;
    el.imageFormat = QStringLiteral("PNG");
    el.cornerRadius = 0.0;
    const double aspect = (image.height() > 0) ? (double(image.width()) / image.height()) : 1.5;
    el.rect = QRectF(220, 160, std::min(920.0, 460.0 * aspect), 460.0);
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertMediaElement() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Video veya Ses Ekle"), QString(),
        QStringLiteral("Medya Dosyaları (*.mp4 *.mkv *.webm *.avi *.mov *.mp3 *.wav *.ogg)"));
    if (path.isEmpty()) return;

    const QFileInfo fi(path);
    const QString ext = fi.suffix().toLower();
    const bool isAudio = (ext == QStringLiteral("mp3") || ext == QStringLiteral("wav") || ext == QStringLiteral("ogg"));

    CanvasElementData med;
    med.id = CanvasElementData::createId();
    med.name = fi.fileName();
    med.type = ElementType::Media;
    med.mediaPath = fi.absoluteFilePath();
    med.mediaIsVideo = !isAudio;
    med.autoPlay = true;
    med.rect = isAudio ? QRectF(120, 760, 420, 130) : QRectF(320, 180, 960, 540);
    m_scene->addElementWithUndo(med);
}

bool SlideEditorPanel::loadFromFile(const QString& filePath, QString* errorMessage) {
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya bulunamadı: ") + filePath;
        return false;
    }

    const QString ext = fi.suffix().toLower();
    QVector<SlideData> loaded;

    if (ext == QStringLiteral("pdf")) {
        if (!PdfLayerExtractor::importPdfAsSlides(filePath, loaded, true, errorMessage)) return false;
    } else if (ext == QStringLiteral("svg") || ext == QStringLiteral("odg")) {
        QString effectiveSvg = filePath;
        QTemporaryDir tmp;
        if (ext == QStringLiteral("odg")) {
            effectiveSvg = LibreOfficeBridge::convertDocument(filePath, QStringLiteral("svg"), tmp.path(), errorMessage);
            if (effectiveSvg.isEmpty()) return false;
        }
        PosterDocument p;
        if (!SvgLayerExtractor::importSvgAsPoster(effectiveSvg, p, errorMessage)) return false;
        loaded.append(p.toSlide());
    } else if (ext == QStringLiteral("png") || ext == QStringLiteral("jpg") || ext == QStringLiteral("jpeg") ||
               ext == QStringLiteral("webp") || ext == QStringLiteral("bmp")) {
        QFile f(filePath);
        if (!f.open(QIODevice::ReadOnly)) return false;
        const QByteArray bytes = f.readAll();
        QImage img;
        if (!img.loadFromData(bytes)) return false;

        SlideData s = SlideData::createBlank(fi.baseName());
        const double baseW = (img.width() >= img.height()) ? 1920.0 : 1240.0;
        s.size = QSizeF(baseW, std::round(baseW * (double(img.height()) / std::max(1, img.width()))));
        s.background.mode = BackgroundFillMode::Image;
        s.background.imageData = bytes;
        s.background.imageFormat = ext.toUpper();
        loaded.append(s);
    } else {
        if (!PptxHandler::importPresentation(filePath, loaded, errorMessage)) return false;
    }

    if (loaded.isEmpty()) return false;
    setSlides(loaded);
    emit slidesChanged();
    return true;
}

void SlideEditorPanel::openAnyFileDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Sunum, PDF, SVG veya Görsel Aç"), QString(),
        QStringLiteral("Tüm Desteklenenler (*.pptx *.ppt *.odp *.pdf *.svg *.odg *.png *.jpg *.jpeg *.webp *.bmp);;"
                       "PowerPoint & Impress (*.pptx *.ppt *.odp);;"
                       "PDF Belgesi (*.pdf);;"
                       "SVG Vektör / Çizim (*.svg *.odg);;"
                       "Görseller (*.png *.jpg *.jpeg *.webp *.bmp)"));
    if (path.isEmpty()) return;

    QString err;
    if (!loadFromFile(path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Dosya Açılamadı"), err);
    }
}

void SlideEditorPanel::savePptxFileDialog() {
    syncActiveSceneToSlideModel();
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("PowerPoint (.pptx) Kaydet"), QStringLiteral("Sunum.pptx"),
        QStringLiteral("PowerPoint (*.pptx)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pptx"), Qt::CaseInsensitive)) path += QStringLiteral(".pptx");

    QString err;
    if (!PptxHandler::exportPresentation(m_slides, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Kaydetme Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("Kaydedildi"), QStringLiteral("Dosya kaydedildi:\n") + path);
    }
}

void SlideEditorPanel::exportPdfFileDialog() {
    syncActiveSceneToSlideModel();
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("PDF Olarak Kaydet"), QStringLiteral("Tasarim.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QString err;
    if (!PdfLayerExtractor::exportSlidesToPdf(m_slides, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("PDF Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("Kaydedildi"), QStringLiteral("PDF oluşturuldu:\n") + path);
    }
}

void SlideEditorPanel::exportPngFileDialog() {
    syncActiveSceneToSlideModel();
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Aktif Sayfayı PNG / JPG İndir"), QStringLiteral("Tasarim.png"),
        QStringLiteral("PNG (*.png);;JPEG (*.jpg)"));
    if (path.isEmpty()) return;

    const SlideData& s = m_slides[m_currentIndex];
    const QSize hiRes(static_cast<int>(s.size.width() * 2.0), static_cast<int>(s.size.height() * 2.0));
    const QImage img = CanvasRenderer::renderSlideToImage(s, hiRes);
    img.save(path);
}

void SlideEditorPanel::exportSvgFileDialog() {
    syncActiveSceneToSlideModel();
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Aktif Sayfayı SVG Kaydet"), QStringLiteral("Tasarim.svg"),
        QStringLiteral("SVG (*.svg)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".svg"), Qt::CaseInsensitive)) path += QStringLiteral(".svg");

    QString err;
    if (!SvgLayerExtractor::exportPosterToSvg(PosterDocument::fromSlide(m_slides[m_currentIndex]), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("SVG Hatası"), err);
    }
}

} // namespace OkulToren
