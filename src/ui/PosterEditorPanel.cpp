#include "ui/PosterEditorPanel.hpp"
#include "canvas/CanvasItems.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/ProjectSerializer.hpp"
#include "io/SvgLayerExtractor.hpp"
#include "templates/TemplateFactory.hpp"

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

namespace OkulToren {

PosterEditorPanel::PosterEditorPanel(QWidget* parent)
    : QWidget(parent) {
    auto* rootLayout = new QVBoxLayout(this);
    rootLayout->setContentsMargins(8, 8, 8, 8);
    rootLayout->setSpacing(6);

    // =========================================================================
    // Top Poster Studio Ribbon
    // =========================================================================
    auto* bar = new QFrame(this);
    bar->setStyleSheet(QStringLiteral("QFrame { background-color: #1E293B; border-radius: 6px; }"));
    auto* barV = new QVBoxLayout(bar);
    barV->setContentsMargins(8, 6, 8, 6);
    barV->setSpacing(6);

    auto* row1 = new QHBoxLayout();
    auto* btnOpenAny = new QPushButton(QStringLiteral("📂 Dışarıdan Afiş Aç ve Düzenle (PDF / SVG / PPTX / PNG / .afis)"), bar);
    btnOpenAny->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: bold; padding: 6px 12px; border-radius: 5px;"));

    auto* btnSaveAfis = new QPushButton(QStringLiteral("💾 Proje (.afis)"), bar);
    auto* btnExportPdf = new QPushButton(QStringLiteral("🖨 Baskılık PDF (300 DPI)"), bar);
    btnExportPdf->setStyleSheet(QStringLiteral("background-color: #DC2626; color: white; font-weight: bold; padding: 6px 10px; border-radius: 5px;"));
    auto* btnExportPng = new QPushButton(QStringLiteral("🖼 PNG / JPG İndir"), bar);
    auto* btnExportSvg = new QPushButton(QStringLiteral("✒ SVG Kaydet"), bar);
    auto* btnExportPptx = new QPushButton(QStringLiteral("📊 PPTX Kaydet"), bar);

    m_pagePresetCombo = new QComboBox(bar);
    m_pagePresetCombo->addItems({
        QStringLiteral("A4 Dikey (Baskı)"),
        QStringLiteral("A4 Yatay"),
        QStringLiteral("A3 Dikey (Büyük Afiş)"),
        QStringLiteral("Sosyal Medya / Kare")
    });

    row1->addWidget(btnOpenAny);
    row1->addWidget(m_pagePresetCombo);
    row1->addStretch(1);
    row1->addWidget(btnSaveAfis);
    row1->addWidget(btnExportPdf);
    row1->addWidget(btnExportPng);
    row1->addWidget(btnExportSvg);
    row1->addWidget(btnExportPptx);
    barV->addLayout(row1);

    auto* row2 = new QHBoxLayout();
    auto* btnAddText = new QPushButton(QStringLiteral("T Başlık / Metin Ekle"), bar);
    m_shapeCombo = new QComboBox(bar);
    for (int i = 0; i <= static_cast<int>(ShapeKind::BadgeRosette); ++i) {
        m_shapeCombo->addItem(shapeKindDisplayName(static_cast<ShapeKind>(i)), i);
    }
    m_shapeCombo->setCurrentIndex(static_cast<int>(ShapeKind::CrescentStar));
    auto* btnAddShape = new QPushButton(QStringLiteral("+ Motif / Şekil Ekle"), bar);
    auto* btnAddTable = new QPushButton(QStringLiteral("⊞ Program Tablosu Ekle"), bar);
    auto* btnAddImage = new QPushButton(QStringLiteral("🖼 Fotoğraf / Logo Ekle"), bar);

    m_btnSmartPatch = new QPushButton(QStringLiteral("🩹 Hazır Afişteki Eski Yazıyı Sil ve Yenisini Yaz"), bar);
    m_btnSmartPatch->setCheckable(true);
    m_btnSmartPatch->setStyleSheet(QStringLiteral("QPushButton:checked { background-color: #D97706; color: white; font-weight: bold; }"));

    auto* btnUndo = new QPushButton(QStringLiteral("↶ Geri Al"), bar);
    auto* btnRedo = new QPushButton(QStringLiteral("↷ Yinele"), bar);
    auto* btnGroup = new QPushButton(QStringLiteral("Grupla"), bar);
    auto* btnUngroup = new QPushButton(QStringLiteral("Çöz"), bar);
    auto* btnCenter = new QPushButton(QStringLiteral("Ortala"), bar);
    auto* btnFit = new QPushButton(QStringLiteral("Sayfaya Sığdır"), bar);

    row2->addWidget(btnAddText);
    row2->addWidget(m_shapeCombo);
    row2->addWidget(btnAddShape);
    row2->addWidget(btnAddTable);
    row2->addWidget(btnAddImage);
    row2->addWidget(m_btnSmartPatch);
    row2->addStretch(1);
    row2->addWidget(btnUndo);
    row2->addWidget(btnRedo);
    row2->addWidget(btnGroup);
    row2->addWidget(btnUngroup);
    row2->addWidget(btnCenter);
    row2->addWidget(btnFit);
    barV->addLayout(row2);

    rootLayout->addWidget(bar);

    // =========================================================================
    // 3-Pane Poster Studio: Holiday Template Gallery | Canvas | Inspector
    // =========================================================================
    auto* split = new QSplitter(Qt::Horizontal, this);
    rootLayout->addWidget(split, 1);

    auto* leftGroup = new QGroupBox(QStringLiteral("Belirli Günler Hazır Afiş Şablonları"), split);
    leftGroup->setMinimumWidth(235);
    leftGroup->setMaximumWidth(280);
    auto* leftV = new QVBoxLayout(leftGroup);
    auto* hintLbl = new QLabel(QStringLiteral("Çift tıklayarak şablonu tuvale yükleyin; tüm katmanlar ayrı ayrı düzenlenebilir:"), leftGroup);
    hintLbl->setWordWrap(true);
    leftV->addWidget(hintLbl);

    m_templateGallery = new QListWidget(leftGroup);
    m_templateGallery->setIconSize(QSize(110, 155));
    m_templateGallery->setSpacing(8);
    const QStringList tplNames = TemplateFactory::posterTemplateNames();
    for (int i = 0; i < tplNames.size(); ++i) {
        const PosterDocument previewDoc = TemplateFactory::createPosterFromTemplate(i, m_schoolName);
        const QImage previewImg = CanvasRenderer::renderPosterToImage(previewDoc, QSize(160, 226));
        auto* item = new QListWidgetItem(QIcon(QPixmap::fromImage(previewImg)), tplNames[i]);
        item->setData(Qt::UserRole, i);
        m_templateGallery->addItem(item);
    }
    leftV->addWidget(m_templateGallery, 1);

    m_scene = new CanvasScene(this);
    m_view = new CanvasView(m_scene, split);

    m_inspector = new InspectorWidget(m_scene, false, split);
    m_inspector->setMinimumWidth(310);
    m_inspector->setMaximumWidth(370);

    split->setStretchFactor(0, 0);
    split->setStretchFactor(1, 1);
    split->setStretchFactor(2, 0);

    // Wire connections
    connect(btnOpenAny, &QPushButton::clicked, this, &PosterEditorPanel::openPosterFileDialog);
    connect(btnSaveAfis, &QPushButton::clicked, this, [this]() {
        QString path = QFileDialog::getSaveFileName(
            this, QStringLiteral("Afiş Projesini Kaydet"), QStringLiteral("OkulAfisi.afis"),
            QStringLiteral("OkulToren Afiş Dosyası (*.afis)"));
        if (path.isEmpty()) return;
        if (!path.endsWith(QStringLiteral(".afis"), Qt::CaseInsensitive)) path += QStringLiteral(".afis");
        QString err;
        if (!ProjectSerializer::savePosterFile(exportPosterDocument(), path, &err)) {
            QMessageBox::warning(this, QStringLiteral("Hata"), err);
        }
    });
    connect(btnExportPdf, &QPushButton::clicked, this, &PosterEditorPanel::exportPdfDialog);
    connect(btnExportPng, &QPushButton::clicked, this, &PosterEditorPanel::exportPngDialog);
    connect(btnExportSvg, &QPushButton::clicked, this, &PosterEditorPanel::exportSvgDialog);
    connect(btnExportPptx, &QPushButton::clicked, this, &PosterEditorPanel::exportPptxDialog);

    connect(m_templateGallery, &QListWidget::itemDoubleClicked, this, &PosterEditorPanel::onTemplateGalleryActivated);
    connect(m_pagePresetCombo, &QComboBox::currentIndexChanged, this, &PosterEditorPanel::onPagePresetChanged);

    connect(btnAddText, &QPushButton::clicked, this, &PosterEditorPanel::insertTextBox);
    connect(btnAddShape, &QPushButton::clicked, this, &PosterEditorPanel::insertSelectedShape);
    connect(btnAddTable, &QPushButton::clicked, this, &PosterEditorPanel::insertTable);
    connect(btnAddImage, &QPushButton::clicked, this, &PosterEditorPanel::insertImageOrSvg);

    connect(m_btnSmartPatch, &QPushButton::toggled, m_view, &CanvasView::setSmartPatchToolActive);
    connect(m_view, &CanvasView::smartPatchFinished, this, [this]() {
        m_btnSmartPatch->setChecked(false);
    });

    connect(btnUndo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::undo);
    connect(btnRedo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::redo);
    connect(btnGroup, &QPushButton::clicked, m_scene, &CanvasScene::groupSelectedWithUndo);
    connect(btnUngroup, &QPushButton::clicked, m_scene, &CanvasScene::ungroupSelectedWithUndo);
    connect(btnCenter, &QPushButton::clicked, this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::HCenter); });
    connect(btnFit, &QPushButton::clicked, m_view, &CanvasView::fitPageInView);

    setPosterDocument(TemplateFactory::createPosterFromTemplate(2, m_schoolName));
}

void PosterEditorPanel::setPosterDocument(const PosterDocument& doc) {
    m_updatingUi = true;
    m_currentDoc = doc;
    m_pagePresetCombo->setCurrentIndex(std::clamp(static_cast<int>(doc.preset), 0, 3));
    m_scene->loadDocument(doc.pageSize, doc.background, doc.elements);
    m_view->fitPageInView();
    m_inspector->refreshLayerList();
    m_updatingUi = false;
}

PosterDocument PosterEditorPanel::exportPosterDocument() const {
    PosterDocument out = m_currentDoc;
    out.pageSize = m_scene->pageSize();
    out.background = m_scene->backgroundStyle();
    out.elements = m_scene->exportElements();
    return out;
}

void PosterEditorPanel::onTemplateGalleryActivated(QListWidgetItem* item) {
    if (!item) return;
    const int idx = item->data(Qt::UserRole).toInt();
    setPosterDocument(TemplateFactory::createPosterFromTemplate(idx, m_schoolName));
}

void PosterEditorPanel::onPagePresetChanged(int index) {
    if (m_updatingUi) return;
    const auto preset = static_cast<PosterPagePreset>(index);
    m_currentDoc.preset = preset;
    m_scene->setPageSize(PosterDocument::presetSize(preset));
    m_view->fitPageInView();
}

bool PosterEditorPanel::openAnyPosterFile(const QString& filePath, QString* errorMessage) {
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya bulunamadı: ") + filePath;
        return false;
    }

    const QString ext = fi.suffix().toLower();
    PosterDocument loaded;

    if (ext == QStringLiteral("afis")) {
        if (!ProjectSerializer::loadPosterFile(filePath, loaded, errorMessage)) return false;
        setPosterDocument(loaded);
        return true;
    }

    if (ext == QStringLiteral("pdf")) {
        if (!PdfLayerExtractor::importPdfAsPoster(filePath, 0, loaded, true, errorMessage)) return false;
        setPosterDocument(loaded);
        return true;
    }

    if (ext == QStringLiteral("svg")) {
        if (!SvgLayerExtractor::importSvgAsPoster(filePath, loaded, errorMessage)) return false;
        setPosterDocument(loaded);
        return true;
    }

    if (ext == QStringLiteral("odg")) {
        QTemporaryDir tmp;
        const QString svgConverted = LibreOfficeBridge::convertDocument(filePath, QStringLiteral("svg"), tmp.path(), errorMessage);
        if (svgConverted.isEmpty()) return false;
        if (!SvgLayerExtractor::importSvgAsPoster(svgConverted, loaded, errorMessage)) return false;
        setPosterDocument(loaded);
        return true;
    }

    if (ext == QStringLiteral("pptx") || ext == QStringLiteral("ppt") || ext == QStringLiteral("odp")) {
        if (!PptxHandler::importFirstSlideAsPoster(filePath, loaded, errorMessage)) return false;
        setPosterDocument(loaded);
        return true;
    }

    // Raster poster formats (PNG, JPG, JPEG, WEBP, BMP)
    QFile imgFile(filePath);
    if (!imgFile.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Görsel dosyası okunamadı.");
        return false;
    }
    const QByteArray bytes = imgFile.readAll();
    QImage img;
    if (!img.loadFromData(bytes)) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz görsel formatı.");
        return false;
    }

    loaded = PosterDocument::createDefault(fi.baseName());
    const bool landscape = img.width() > img.height();
    loaded.preset = landscape ? PosterPagePreset::A4_Landscape : PosterPagePreset::A4_Portrait;
    const double baseW = landscape ? 1754.0 : 1240.0;
    loaded.pageSize = QSizeF(baseW, std::round(baseW * (double(img.height()) / std::max(1, img.width()))));
    loaded.background.mode = BackgroundFillMode::Image;
    loaded.background.imageData = bytes;
    loaded.background.imageFormat = fi.suffix().toUpper();
    loaded.elements.clear();

    setPosterDocument(loaded);
    return true;
}

void PosterEditorPanel::openPosterFileDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Herhangi Bir Afiş Dosyasını Aç ve Düzenle"), QString(),
        QStringLiteral("Tüm Afiş Dosyaları (*.pdf *.svg *.pptx *.ppt *.odp *.odg *.png *.jpg *.jpeg *.webp *.bmp *.afis);;"
                       "PDF Afiş - Katmanlı Metin Ayrıştırma (*.pdf);;"
                       "SVG Vektör Afiş - Katmanlı (*.svg);;"
                       "PowerPoint / LibreOffice (*.pptx *.ppt *.odp *.odg);;"
                       "Görsel Afiş (*.png *.jpg *.jpeg *.webp *.bmp);;"
                       "OkulToren Afiş Projesi (*.afis)"));
    if (path.isEmpty()) return;

    QString err;
    if (!openAnyPosterFile(path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Afiş Açılamadı"), err);
    }
}

void PosterEditorPanel::exportPdfDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Baskıya Hazır PDF Afiş Kaydet (300 DPI)"), QStringLiteral("TorenAfisi_Baski.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QString err;
    if (!PdfLayerExtractor::exportPosterToPdf(exportPosterDocument(), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("PDF Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("Baskılık PDF Hazır"),
                                 QStringLiteral("300 DPI vektörel baskı kalitesinde PDF kaydedildi:\n") + path);
    }
}

void PosterEditorPanel::exportPngDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Yüksek Çözünürlüklü PNG / JPG Afiş Kaydet"), QStringLiteral("TorenAfisi_300DPI.png"),
        QStringLiteral("PNG Görseli (*.png);;JPEG Görseli (*.jpg)"));
    if (path.isEmpty()) return;

    const PosterDocument doc = exportPosterDocument();
    // Export at 2x logical resolution => True 300 DPI (2480 x 3508 for A4!)
    const QSize hiResSize(static_cast<int>(doc.pageSize.width() * 2.0),
                          static_cast<int>(doc.pageSize.height() * 2.0));
    const QImage hiRes = CanvasRenderer::renderPosterToImage(doc, hiResSize);
    if (!hiRes.save(path)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), QStringLiteral("Görsel kaydedilemedi: ") + path);
    } else {
        QMessageBox::information(this, QStringLiteral("Görsel Kaydedildi"),
                                 QStringLiteral("Yüksek çözünürlüklü (%1x%2 px) afiş kaydedildi:\n%3")
                                     .arg(hiResSize.width()).arg(hiResSize.height()).arg(path));
    }
}

void PosterEditorPanel::exportSvgDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Düzenlenebilir SVG Vektör Afiş Kaydet"), QStringLiteral("TorenAfisi.svg"),
        QStringLiteral("SVG Vektör Dosyası (*.svg)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".svg"), Qt::CaseInsensitive)) path += QStringLiteral(".svg");

    QString err;
    if (!SvgLayerExtractor::exportPosterToSvg(exportPosterDocument(), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("SVG Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("SVG Kaydedildi"), QStringLiteral("Katmanlı SVG afiş kaydedildi:\n") + path);
    }
}

void PosterEditorPanel::exportPptxDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Afişi PowerPoint (.pptx) Olarak Kaydet"), QStringLiteral("TorenAfisi.pptx"),
        QStringLiteral("PowerPoint (*.pptx)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pptx"), Qt::CaseInsensitive)) path += QStringLiteral(".pptx");

    QString err;
    if (!PptxHandler::exportPosterToPptx(exportPosterDocument(), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("PPTX Hatası"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("PPTX Kaydedildi"), QStringLiteral("Afiş PowerPoint dosyası olarak kaydedildi:\n") + path);
    }
}

void PosterEditorPanel::insertTextBox() {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = QStringLiteral("Afiş Metni");
    el.type = ElementType::Text;
    el.rect = QRectF(160, 420, 920, 140);
    el.text = QStringLiteral("AFİŞ BAŞLIĞI VEYA DUYURU METNİ");
    el.fontSize = 46.0;
    el.bold = true;
    el.textColor = Qt::white;
    el.textAlignment = Qt::AlignCenter;
    el.textShadow = true;
    m_scene->addElementWithUndo(el);
}

void PosterEditorPanel::insertSelectedShape() {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.shapeKind = static_cast<ShapeKind>(m_shapeCombo->currentData().toInt());
    el.name = shapeKindDisplayName(el.shapeKind);
    el.type = ElementType::Shape;
    el.rect = QRectF(460, 260, 320, 260);
    el.fillColor = (el.shapeKind == ShapeKind::CrescentStar) ? Qt::white : QColor(245, 195, 85, 220);
    el.strokeColor = Qt::white;
    el.strokeWidth = (el.shapeKind == ShapeKind::CrescentStar) ? 0.0 : 3.0;
    m_scene->addElementWithUndo(el);
}

void PosterEditorPanel::insertTable() {
    CanvasElementData tbl;
    tbl.id = CanvasElementData::createId();
    tbl.name = QStringLiteral("Tören Program Tablosu");
    tbl.type = ElementType::Table;
    tbl.rect = QRectF(120, 950, 1000, 380);
    tbl.rows = 4;
    tbl.cols = 2;
    tbl.fontSize = 22.0;
    tbl.strokeColor = QColor(255, 255, 255, 130);
    tbl.strokeWidth = 2.0;
    tbl.ensureValidTable();

    tbl.cells[0][0].text = QStringLiteral("Saat");
    tbl.cells[0][0].bold = true;
    tbl.cells[0][0].bgColor = QColor(180, 20, 34, 235);
    tbl.cells[0][0].textColor = Qt::white;
    tbl.cells[0][1].text = QStringLiteral("Etkinlik");
    tbl.cells[0][1].bold = true;
    tbl.cells[0][1].bgColor = QColor(180, 20, 34, 235);
    tbl.cells[0][1].textColor = Qt::white;

    for (int r = 1; r < 4; ++r) {
        tbl.cells[r][0].text = QStringLiteral("09:%1").arg(r * 15, 2, 10, QLatin1Char('0'));
        tbl.cells[r][1].text = QStringLiteral("Tören Bölümü %1").arg(r);
    }
    m_scene->addElementWithUndo(tbl);
}

void PosterEditorPanel::insertImageOrSvg() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Afişe Görsel, Okul Logosu veya SVG Ekle"), QString(),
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
        el.rect = QRectF(420, 300, 400, 400);
    } else {
        el.type = ElementType::Image;
        el.imageData = bytes;
        el.imageFormat = fi.suffix().toUpper();
        el.cornerRadius = 0.0;
        QImage img;
        img.loadFromData(bytes);
        const double aspect = (!img.isNull() && img.height() > 0) ? (double(img.width()) / img.height()) : 1.0;
        el.rect = QRectF(370, 350, std::min(900.0, 420.0 * aspect), 420.0);
    }
    m_scene->addElementWithUndo(el);
}

} // namespace OkulToren
