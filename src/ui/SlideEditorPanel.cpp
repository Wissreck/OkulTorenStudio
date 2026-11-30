#include "ui/SlideEditorPanel.hpp"
#include "canvas/CanvasItems.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"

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
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

SlideEditorPanel::SlideEditorPanel(QWidget* parent)
    : QWidget(parent) {
    auto* rootLayout = new QVBoxLayout(this);
    rootLayout->setContentsMargins(8, 8, 8, 8);
    rootLayout->setSpacing(6);

    // =========================================================================
    // Top PowerPoint-Style Ribbon Toolbar (2 compact rows for full clarity)
    // =========================================================================
    auto* ribbonFrame = new QFrame(this);
    ribbonFrame->setStyleSheet(QStringLiteral("QFrame { background-color: #1E293B; border-radius: 6px; }"));
    auto* ribbonV = new QVBoxLayout(ribbonFrame);
    ribbonV->setContentsMargins(8, 6, 8, 6);
    ribbonV->setSpacing(6);

    auto* row1 = new QHBoxLayout();
    auto* btnOpenDoc = new QPushButton(QStringLiteral("📂 PPTX / PPT / ODP / PDF Aç"), ribbonFrame);
    btnOpenDoc->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: bold; padding: 5px 10px; border-radius: 4px;"));
    auto* btnSavePptx = new QPushButton(QStringLiteral("💾 PPTX Kaydet"), ribbonFrame);
    auto* btnExportPdf = new QPushButton(QStringLiteral("📄 PDF Dışa Aktar"), ribbonFrame);

    auto* btnAddSlide = new QPushButton(QStringLiteral("+ Slayt"), ribbonFrame);
    auto* btnDupSlide = new QPushButton(QStringLiteral("Çoğalt"), ribbonFrame);
    auto* btnDelSlide = new QPushButton(QStringLiteral("Slayt Sil"), ribbonFrame);

    auto* btnUndo = new QPushButton(QStringLiteral("↶ Geri Al"), ribbonFrame);
    auto* btnRedo = new QPushButton(QStringLiteral("↷ Yinele"), ribbonFrame);

    m_transitionPicker = new QComboBox(ribbonFrame);
    m_transitionPicker->addItems({
        QStringLiteral("Geçiş: Yok"),
        QStringLiteral("Geçiş: Yumuşak (Fade)"),
        QStringLiteral("Geçiş: Soldan İtme"),
        QStringLiteral("Geçiş: Alttan İtme"),
        QStringLiteral("Geçiş: Sağa Silme"),
        QStringLiteral("Geçiş: Yakınlaşma")
    });
    m_transitionPicker->setCurrentIndex(1);

    auto* btnStartShow = new QPushButton(QStringLiteral("▶ SUNUCU VE SUNUM EKRANI BAŞLAT (F5)"), ribbonFrame);
    btnStartShow->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-weight: bold; padding: 6px 14px; border-radius: 5px;"));

    row1->addWidget(btnOpenDoc);
    row1->addWidget(btnSavePptx);
    row1->addWidget(btnExportPdf);
    row1->addSpacing(10);
    row1->addWidget(btnAddSlide);
    row1->addWidget(btnDupSlide);
    row1->addWidget(btnDelSlide);
    row1->addSpacing(10);
    row1->addWidget(btnUndo);
    row1->addWidget(btnRedo);
    row1->addWidget(m_transitionPicker);
    row1->addStretch(1);
    row1->addWidget(btnStartShow);
    ribbonV->addLayout(row1);

    // Row 2: Insert & Object Layout Tools
    auto* row2 = new QHBoxLayout();
    auto* btnAddText = new QPushButton(QStringLiteral("T Metin Kutusu"), ribbonFrame);

    m_shapePicker = new QComboBox(ribbonFrame);
    for (int i = 0; i <= static_cast<int>(ShapeKind::BadgeRosette); ++i) {
        m_shapePicker->addItem(shapeKindDisplayName(static_cast<ShapeKind>(i)), i);
    }
    m_shapePicker->setCurrentIndex(static_cast<int>(ShapeKind::CrescentStar));
    auto* btnAddShape = new QPushButton(QStringLiteral("+ Şekil Ekle"), ribbonFrame);

    auto* btnAddTable = new QPushButton(QStringLiteral("⊞ Tablo Ekle"), ribbonFrame);
    auto* btnAddImg = new QPushButton(QStringLiteral("🖼 Görsel / SVG Ekle"), ribbonFrame);
    auto* btnAddMedia = new QPushButton(QStringLiteral("🎬 Video / Ses Ekle"), ribbonFrame);

    m_btnSmartPatch = new QPushButton(QStringLiteral("🩹 Eski Yazıyı Kapat ve Değiştir"), ribbonFrame);
    m_btnSmartPatch->setCheckable(true);

    auto* btnGroup = new QPushButton(QStringLiteral("Grupla"), ribbonFrame);
    auto* btnUngroup = new QPushButton(QStringLiteral("Grubu Çöz"), ribbonFrame);
    auto* btnCenterH = new QPushButton(QStringLiteral("Yatay Ortala"), ribbonFrame);
    auto* btnFit = new QPushButton(QStringLiteral("Sayfaya Sığdır"), ribbonFrame);

    row2->addWidget(btnAddText);
    row2->addWidget(m_shapePicker);
    row2->addWidget(btnAddShape);
    row2->addWidget(btnAddTable);
    row2->addWidget(btnAddImg);
    row2->addWidget(btnAddMedia);
    row2->addWidget(m_btnSmartPatch);
    row2->addStretch(1);
    row2->addWidget(btnGroup);
    row2->addWidget(btnUngroup);
    row2->addWidget(btnCenterH);
    row2->addWidget(btnFit);
    ribbonV->addLayout(row2);

    rootLayout->addWidget(ribbonFrame);

    // =========================================================================
    // Main 3-Pane Workspace: Thumbnails | Canvas + Notes | Inspector
    // =========================================================================
    auto* hSplit = new QSplitter(Qt::Horizontal, this);
    rootLayout->addWidget(hSplit, 1);

    // Left: Slide thumbnail list
    auto* leftThumbPane = new QWidget(hSplit);
    leftThumbPane->setMinimumWidth(210);
    leftThumbPane->setMaximumWidth(270);
    auto* leftV = new QVBoxLayout(leftThumbPane);
    leftV->setContentsMargins(0, 0, 0, 0);

    m_slideList = new QListWidget(leftThumbPane);
    m_slideList->setIconSize(QSize(168, 95));
    m_slideList->setSpacing(6);
    leftV->addWidget(m_slideList, 1);

    auto* moveRow = new QHBoxLayout();
    auto* btnSlideUp = new QPushButton(QStringLiteral("▲ Yukarı Taşı"), leftThumbPane);
    auto* btnSlideDown = new QPushButton(QStringLiteral("▼ Aşağı Taşı"), leftThumbPane);
    moveRow->addWidget(btnSlideUp);
    moveRow->addWidget(btnSlideDown);
    leftV->addLayout(moveRow);

    // Center: Canvas + Speaker Notes
    auto* centerSplit = new QSplitter(Qt::Vertical, hSplit);
    m_scene = new CanvasScene(this);
    m_view = new CanvasView(m_scene, centerSplit);
    centerSplit->addWidget(m_view);

    auto* notesGroup = new QGroupBox(QStringLiteral("Konuşmacı Notları / Sunucu Ekranı Prompter Metni"), centerSplit);
    auto* notesLayout = new QVBoxLayout(notesGroup);
    notesLayout->setContentsMargins(6, 4, 6, 6);
    m_notesEdit = new QPlainTextEdit(notesGroup);
    m_notesEdit->setPlaceholderText(QStringLiteral("Bu slayt ekrandayken Sunucu (Öğretmen) ekranında görünecek konuşma metni, şiir veya tören notu..."));
    m_notesEdit->setMaximumHeight(95);
    notesLayout->addWidget(m_notesEdit);
    centerSplit->addWidget(notesGroup);
    centerSplit->setStretchFactor(0, 5);
    centerSplit->setStretchFactor(1, 1);

    // Right: Inspector
    m_inspector = new InspectorWidget(m_scene, true, hSplit);
    m_inspector->setMinimumWidth(310);
    m_inspector->setMaximumWidth(370);

    hSplit->setStretchFactor(0, 0);
    hSplit->setStretchFactor(1, 1);
    hSplit->setStretchFactor(2, 0);

    // =========================================================================
    // Wire actions
    // =========================================================================
    connect(btnOpenDoc, &QPushButton::clicked, this, &SlideEditorPanel::openPresentationFileDialog);
    connect(btnSavePptx, &QPushButton::clicked, this, &SlideEditorPanel::savePptxFileDialog);
    connect(btnExportPdf, &QPushButton::clicked, this, &SlideEditorPanel::exportPdfFileDialog);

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

    setSlides({SlideData::createDefault(QStringLiteral("Slayt 1"))});
}

void SlideEditorPanel::setSlides(const QVector<SlideData>& slides) {
    m_switchingSlide = true;
    m_slides = slides.isEmpty() ? QVector<SlideData>{SlideData::createDefault(QStringLiteral("Slayt 1"))} : slides;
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

void SlideEditorPanel::syncActiveSceneToSlideModel() {
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    SlideData& cur = m_slides[m_currentIndex];
    cur.background = m_scene->backgroundStyle();
    cur.elements = m_scene->exportElements();
    cur.speakerNotes = m_notesEdit->toPlainText();
    cur.transition = static_cast<SlideTransitionType>(m_transitionPicker->currentIndex());
}

void SlideEditorPanel::rebuildThumbnailList() {
    m_slideList->clear();
    for (int i = 0; i < m_slides.size(); ++i) {
        const QImage thumb = CanvasRenderer::renderSlideToImage(m_slides[i], QSize(240, 135));
        auto* item = new QListWidgetItem(
            QIcon(QPixmap::fromImage(thumb)),
            QStringLiteral("%1. %2").arg(i + 1).arg(m_slides[i].title));
        m_slideList->addItem(item);
    }
}

void SlideEditorPanel::refreshCurrentThumbnail() {
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    if (auto* item = m_slideList->item(m_currentIndex)) {
        const QImage thumb = CanvasRenderer::renderSlideToImage(m_slides[m_currentIndex], QSize(240, 135));
        item->setIcon(QIcon(QPixmap::fromImage(thumb)));
        item->setText(QStringLiteral("%1. %2").arg(m_currentIndex + 1).arg(m_slides[m_currentIndex].title));
    }
}

void SlideEditorPanel::addNewSlide() {
    syncActiveSceneToSlideModel();
    SlideData s = SlideData::createDefault(QStringLiteral("Slayt %1").arg(m_slides.size() + 1));
    if (!m_slides.isEmpty()) {
        s.size = m_slides.first().size;
    }
    CanvasElementData titleEl;
    titleEl.id = CanvasElementData::createId();
    titleEl.name = QStringLiteral("Başlık");
    titleEl.type = ElementType::Text;
    titleEl.rect = QRectF(140, 90, s.size.width() - 280, 130);
    titleEl.text = QStringLiteral("Slayt Başlığı Ekleyin");
    titleEl.fontSize = 52.0;
    titleEl.bold = true;
    titleEl.textColor = Qt::white;
    titleEl.textAlignment = Qt::AlignCenter;
    s.elements.append(titleEl);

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
    for (auto& el : copy.elements) {
        el.id = CanvasElementData::createId();
    }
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
        QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("Sunumda en az 1 slayt bulunmalıdır."));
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
    el.name = QStringLiteral("Metin Kutusu");
    el.type = ElementType::Text;
    el.rect = QRectF(360, 320, 900, 160);
    el.text = QStringLiteral("Çift tıklayarak metni düzenleyin");
    el.fontSize = 42.0;
    el.bold = true;
    el.textColor = Qt::white;
    el.textAlignment = Qt::AlignCenter;
    el.textShadow = true;
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertSelectedShape() {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.shapeKind = static_cast<ShapeKind>(m_shapePicker->currentData().toInt());
    el.name = shapeKindDisplayName(el.shapeKind);
    el.type = ElementType::Shape;
    el.rect = QRectF(660, 280, 420, 300);
    el.fillColor = (el.shapeKind == ShapeKind::CrescentStar) ? QColor(227, 10, 23) : QColor(37, 99, 235, 220);
    el.strokeColor = Qt::white;
    el.strokeWidth = (el.shapeKind == ShapeKind::CrescentStar) ? 0.0 : 3.0;
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertTable() {
    CanvasElementData tbl;
    tbl.id = CanvasElementData::createId();
    tbl.name = QStringLiteral("Tablo");
    tbl.type = ElementType::Table;
    tbl.rect = QRectF(260, 260, 1200, 420);
    tbl.rows = 4;
    tbl.cols = 3;
    tbl.fontSize = 24.0;
    tbl.strokeColor = QColor(148, 163, 184);
    tbl.strokeWidth = 2.0;
    tbl.ensureValidTable();

    for (int c = 0; c < tbl.cols; ++c) {
        tbl.cells[0][c].text = QStringLiteral("Başlık %1").arg(c + 1);
        tbl.cells[0][c].bold = true;
        tbl.cells[0][c].bgColor = QColor(185, 28, 28, 235);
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
        this, QStringLiteral("Görsel veya Vektör Ekle"), QString(),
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
        el.rect = QRectF(560, 220, 500, 500);
    } else {
        el.type = ElementType::Image;
        el.imageData = bytes;
        el.imageFormat = fi.suffix().toUpper();
        el.cornerRadius = 0.0;
        QImage img;
        img.loadFromData(bytes);
        const double aspect = (!img.isNull() && img.height() > 0) ? (double(img.width()) / img.height()) : 1.5;
        el.rect = QRectF(500, 200, std::min(1100.0, 520.0 * aspect), 520.0);
    }
    m_scene->addElementWithUndo(el);
}

void SlideEditorPanel::insertMediaElement() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Slayta Video veya Ses Dosyası Ekle"), QString(),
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
    med.rect = isAudio ? QRectF(120, 860, 420, 130) : QRectF(360, 180, 1200, 675);
    m_scene->addElementWithUndo(med);
}

bool SlideEditorPanel::loadPresentationFromPath(const QString& filePath, QString* errorMessage) {
    const QString ext = QFileInfo(filePath).suffix().toLower();
    QVector<SlideData> loaded;
    bool ok = false;
    if (ext == QStringLiteral("pdf")) {
        ok = PdfLayerExtractor::importPdfAsSlides(filePath, loaded, true, errorMessage);
    } else {
        ok = PptxHandler::importPresentation(filePath, loaded, errorMessage);
    }
    if (ok && !loaded.isEmpty()) {
        setSlides(loaded);
        emit slidesChanged();
        return true;
    }
    return false;
}

void SlideEditorPanel::openPresentationFileDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Sunum veya PDF Dosyası Aç (Düzenlenebilir Katmanlarla)"), QString(),
        QStringLiteral("Tüm Sunumlar (*.pptx *.ppt *.odp *.pdf);;PowerPoint & Impress (*.pptx *.ppt *.odp);;PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;

    QString err;
    if (!loadPresentationFromPath(path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Dosya Açılamadı"), err);
    }
}

void SlideEditorPanel::savePptxFileDialog() {
    syncActiveSceneToSlideModel();
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("PowerPoint (.pptx) Olarak Kaydet"), QStringLiteral("TorenSunumu.pptx"),
        QStringLiteral("PowerPoint Sunumu (*.pptx)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pptx"), Qt::CaseInsensitive)) {
        path += QStringLiteral(".pptx");
    }

    QString err;
    if (!PptxHandler::exportPresentation(m_slides, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Kaydetme Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("Kaydedildi"), QStringLiteral("Sunum başarıyla kaydedildi:\n") + path);
    }
}

void SlideEditorPanel::exportPdfFileDialog() {
    syncActiveSceneToSlideModel();
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Sunumu PDF Olarak Dışa Aktar"), QStringLiteral("TorenSunumu.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) {
        path += QStringLiteral(".pdf");
    }

    QString err;
    if (!PdfLayerExtractor::exportSlidesToPdf(m_slides, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("PDF Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("PDF Hazır"), QStringLiteral("Yüksek çözünürlüklü PDF oluşturuldu:\n") + path);
    }
}

} // namespace OkulToren
