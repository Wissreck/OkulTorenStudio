#include "ui/SlideEditorPanel.hpp"
#include "canvas/CanvasItems.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/SvgLayerExtractor.hpp"
#include "tools/QrCodeEncoder.hpp"
#include "ui/UiAnimations.hpp"

#include <QBuffer>
#include <QColorDialog>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QFrame>
#include <QHBoxLayout>
#include <QIcon>
#include <QInputDialog>
#include <QLabel>
#include <QMenu>
#include <QMessageBox>
#include <QPixmap>
#include <QSplitter>
#include <QTemporaryDir>
#include <QToolButton>
#include <QUuid>
#include <QVBoxLayout>
#include <algorithm>
#include <cmath>

namespace OkulToren {

SlideEditorPanel::SlideEditorPanel(PagePreset initialPreset, QWidget* parent)
    : QWidget(parent)
    , m_recoveryId(QUuid::createUuid().toString(QUuid::WithoutBraces)) {
    auto* rootLayout = new QVBoxLayout(this);
    rootLayout->setContentsMargins(10, 8, 10, 10);
    rootLayout->setSpacing(8);

    // =========================================================================
    // 1. TEK SATIR SADE ÜST ARAÇ ÇUBUĞU
    // =========================================================================
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLayout = new QHBoxLayout(topBar);
    topLayout->setContentsMargins(10, 7, 10, 7);
    topLayout->setSpacing(6);

    auto* btnOpenDoc = new QPushButton(QStringLiteral("Dosya Aç"), topBar);
    btnOpenDoc->setProperty("variant", QStringLiteral("primary"));
    btnOpenDoc->setToolTip(QStringLiteral("PPTX, PPT, ODP, PDF, SVG veya görsel aç"));

    auto* btnSaveProj = new QPushButton(QStringLiteral("Kaydet"), topBar);
    btnSaveProj->setToolTip(QStringLiteral("Anlık projeyi kaydet (Ctrl+S)"));

    auto* btnSaveAsProj = new QPushButton(QStringLiteral("Farklı Kaydet"), topBar);
    btnSaveAsProj->setProperty("variant", QStringLiteral("ghost"));
    btnSaveAsProj->setToolTip(QStringLiteral("Projeyi yeni bir dosya adıyla kaydet (Ctrl+Shift+S)"));

    auto* btnExport = new QToolButton(topBar);
    btnExport->setText(QStringLiteral("Dışa Aktar ▾"));
    btnExport->setPopupMode(QToolButton::InstantPopup);
    auto* exportMenu = new QMenu(btnExport);
    exportMenu->addAction(QStringLiteral("PowerPoint Sunumu (.pptx)"), this, &SlideEditorPanel::savePptxFileDialog);
    exportMenu->addAction(QStringLiteral("PDF Belgesi (.pdf)"), this, &SlideEditorPanel::exportPdfFileDialog);
    exportMenu->addSeparator();
    exportMenu->addAction(QStringLiteral("Aktif Sayfa PNG / JPG"), this, &SlideEditorPanel::exportPngFileDialog);
    exportMenu->addAction(QStringLiteral("Aktif Sayfa SVG Vektör"), this, &SlideEditorPanel::exportSvgFileDialog);
    btnExport->setMenu(exportMenu);

    auto* btnLayout = new QToolButton(topBar);
    btnLayout->setText(QStringLiteral("Düzen ▾"));
    btnLayout->setToolTip(QStringLiteral("Hazır slayt düzeni uygula"));
    btnLayout->setPopupMode(QToolButton::InstantPopup);
    auto* layoutMenu = new QMenu(btnLayout);
    layoutMenu->addAction(QStringLiteral("Kapak Slaytı (Başlık ve Alt Başlık)"), this, [this]() { applySlideLayout(1); });
    layoutMenu->addAction(QStringLiteral("Başlık ve İçerik"), this, [this]() { applySlideLayout(2); });
    layoutMenu->addAction(QStringLiteral("İki Sütunlu Karşılaştırma"), this, [this]() { applySlideLayout(3); });
    layoutMenu->addAction(QStringLiteral("Görsel Alanı ve Metin"), this, [this]() { applySlideLayout(4); });
    layoutMenu->addAction(QStringLiteral("Büyük Vurgu / Alıntı"), this, [this]() { applySlideLayout(5); });
    layoutMenu->addSeparator();
    layoutMenu->addAction(QStringLiteral("Boş Sayfa (Temizle)"), this, [this]() { applySlideLayout(0); });
    btnLayout->setMenu(layoutMenu);

    auto* btnUndo = new QPushButton(QStringLiteral("Geri Al"), topBar);
    btnUndo->setProperty("variant", QStringLiteral("ghost"));
    auto* btnRedo = new QPushButton(QStringLiteral("Yinele"), topBar);
    btnRedo->setProperty("variant", QStringLiteral("ghost"));

    m_pagePresetCombo = new QComboBox(topBar);
    for (int i = 0; i <= static_cast<int>(PagePreset::Social_Square); ++i) {
        m_pagePresetCombo->addItem(pagePresetDisplayName(static_cast<PagePreset>(i)), i);
    }
    m_pagePresetCombo->setCurrentIndex(static_cast<int>(initialPreset));
    m_pagePresetCombo->setMaximumWidth(162);

    m_transitionPicker = new QComboBox(topBar);
    m_transitionPicker->addItems({
        QStringLiteral("Geçiş: Yok"),
        QStringLiteral("Geçiş: Yumuşak"),
        QStringLiteral("Geçiş: Soldan İtme"),
        QStringLiteral("Geçiş: Alttan İtme"),
        QStringLiteral("Geçiş: Sağa Silme"),
        QStringLiteral("Geçiş: Yakınlaşma")
    });
    m_transitionPicker->setMaximumWidth(142);

    auto* btnNotes = new QPushButton(QStringLiteral("Notlar"), topBar);
    btnNotes->setProperty("variant", QStringLiteral("ghost"));
    btnNotes->setCheckable(true);

    auto* btnStartShow = new QPushButton(QStringLiteral("▶ Sunumu Başlat (F5)"), topBar);
    btnStartShow->setProperty("variant", QStringLiteral("success"));

    topLayout->addWidget(btnOpenDoc);
    topLayout->addWidget(btnSaveProj);
    topLayout->addWidget(btnSaveAsProj);
    topLayout->addWidget(btnExport);
    topLayout->addWidget(btnLayout);
    topLayout->addSpacing(4);
    topLayout->addWidget(btnUndo);
    topLayout->addWidget(btnRedo);
    topLayout->addSpacing(4);
    topLayout->addWidget(m_pagePresetCombo);
    topLayout->addWidget(m_transitionPicker);
    topLayout->addWidget(btnNotes);
    topLayout->addStretch(1);
    topLayout->addWidget(btnStartShow);
    rootLayout->addWidget(topBar);

    // =========================================================================
    // 2. ÇALIŞMA ALANI: SOL ARAÇ ŞERİDİ | SAYFALAR | TUVAL | DENETÇİ
    // =========================================================================
    auto* workRow = new QHBoxLayout();
    workRow->setSpacing(8);
    rootLayout->addLayout(workRow, 1);

    // 2A. Canva Tarzı Dikey Araç Şeridi
    auto* toolRail = new QFrame(this);
    toolRail->setProperty("card", true);
    toolRail->setFixedWidth(92);
    auto* railLayout = new QVBoxLayout(toolRail);
    railLayout->setContentsMargins(6, 8, 6, 8);
    railLayout->setSpacing(4);

    auto* lblInsert = new QLabel(QStringLiteral("EKLE"), toolRail);
    lblInsert->setProperty("sectionTitle", true);
    lblInsert->setAlignment(Qt::AlignCenter);
    railLayout->addWidget(lblInsert);

    auto makeRailBtn = [&](const QString& text, const QString& tip) {
        auto* b = new QPushButton(text, toolRail);
        b->setProperty("rail", true);
        b->setToolTip(tip);
        railLayout->addWidget(b);
        return b;
    };

    auto* btnAddText = makeRailBtn(QStringLiteral("T  Metin"), QStringLiteral("Metin kutusu ekle"));

    auto* btnAddShape = new QToolButton(toolRail);
    btnAddShape->setText(QStringLiteral("◆  Şekil ▾"));
    btnAddShape->setProperty("rail", true);
    btnAddShape->setPopupMode(QToolButton::InstantPopup);
    btnAddShape->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    auto* shapeMenu = new QMenu(btnAddShape);
    for (int i = 0; i <= static_cast<int>(ShapeKind::BadgeRosette); ++i) {
        const auto kind = static_cast<ShapeKind>(i);
        shapeMenu->addAction(shapeKindDisplayName(kind), this, [this, kind]() {
            insertShape(kind);
        });
    }
    btnAddShape->setMenu(shapeMenu);
    railLayout->addWidget(btnAddShape);

    auto* btnAddTable = makeRailBtn(QStringLiteral("⊞  Tablo"), QStringLiteral("Tablo ekle"));
    auto* btnAddImg = makeRailBtn(QStringLiteral("▣  Görsel"), QStringLiteral("Görsel veya SVG ekle"));
    auto* btnAddMedia = makeRailBtn(QStringLiteral("▶  Medya"), QStringLiteral("Video veya ses dosyası ekle"));
    auto* btnAddQr = makeRailBtn(QStringLiteral("◰  QR Kod"), QStringLiteral("Sayfaya vektörel QR kod ekle"));

    m_btnSmartPatch = makeRailBtn(QStringLiteral("✎  Yazı Sil"), QStringLiteral("PDF/Görsel üzerindeki yazıyı temizle ve değiştir"));
    m_btnSmartPatch->setCheckable(true);

    auto* sep = new QFrame(toolRail);
    sep->setFrameShape(QFrame::HLine);
    sep->setFixedHeight(1);
    sep->setStyleSheet(QStringLiteral("background-color: rgba(128, 128, 128, 0.22); border: none;"));
    railLayout->addSpacing(4);
    railLayout->addWidget(sep);
    railLayout->addSpacing(4);

    auto* lblArrange = new QLabel(QStringLiteral("DÜZEN"), toolRail);
    lblArrange->setProperty("sectionTitle", true);
    lblArrange->setAlignment(Qt::AlignCenter);
    railLayout->addWidget(lblArrange);

    auto* btnGroup = makeRailBtn(QStringLiteral("Grupla"), QStringLiteral("Seçili öğeleri grupla (Ctrl+G)"));
    auto* btnUngroup = makeRailBtn(QStringLiteral("Çöz"), QStringLiteral("Grubu çöz (Ctrl+Shift+G)"));
    auto* btnCenterH = makeRailBtn(QStringLiteral("Ortala"), QStringLiteral("Yatay ortala"));

    railLayout->addStretch(1);
    workRow->addWidget(toolRail);

    // 2B. Ana Bölücü: Sayfalar | Tuval | Denetçi
    auto* hSplit = new QSplitter(Qt::Horizontal, this);
    workRow->addWidget(hSplit, 1);

    // Sol Sayfa Kartı (Sağ Tık Menülü)
    auto* pagesCard = new QFrame(hSplit);
    pagesCard->setProperty("card", true);
    pagesCard->setMinimumWidth(174);
    pagesCard->setMaximumWidth(220);
    auto* pagesLayout = new QVBoxLayout(pagesCard);
    pagesLayout->setContentsMargins(8, 8, 8, 8);
    pagesLayout->setSpacing(6);

    auto* pagesHdr = new QHBoxLayout();
    auto* lblPages = new QLabel(QStringLiteral("SAYFALAR"), pagesCard);
    lblPages->setProperty("sectionTitle", true);
    auto* btnAddSlide = new QPushButton(QStringLiteral("+ Yeni"), pagesCard);
    btnAddSlide->setProperty("variant", QStringLiteral("primary"));
    pagesHdr->addWidget(lblPages);
    pagesHdr->addStretch(1);
    pagesHdr->addWidget(btnAddSlide);
    pagesLayout->addLayout(pagesHdr);

    m_slideList = new QListWidget(pagesCard);
    m_slideList->setViewMode(QListView::IconMode);
    m_slideList->setFlow(QListView::TopToBottom);
    m_slideList->setWrapping(false);
    m_slideList->setResizeMode(QListView::Adjust);
    m_slideList->setMovement(QListView::Static);
    m_slideList->setHorizontalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    m_slideList->setContextMenuPolicy(Qt::CustomContextMenu);
    m_slideList->setIconSize(QSize(156, 90));
    m_slideList->setGridSize(QSize(172, 118));
    m_slideList->setSpacing(6);
    pagesLayout->addWidget(m_slideList, 1);

    auto* pageActions1 = new QHBoxLayout();
    pageActions1->setSpacing(4);
    auto* btnDupSlide = new QPushButton(QStringLiteral("Çoğalt"), pagesCard);
    auto* btnDelSlide = new QPushButton(QStringLiteral("Sil"), pagesCard);
    btnDelSlide->setProperty("variant", QStringLiteral("danger"));
    pageActions1->addWidget(btnDupSlide);
    pageActions1->addWidget(btnDelSlide);
    pagesLayout->addLayout(pageActions1);

    auto* pageActions2 = new QHBoxLayout();
    pageActions2->setSpacing(4);
    auto* btnSlideUp = new QPushButton(QStringLiteral("↑ Yukarı"), pagesCard);
    btnSlideUp->setProperty("variant", QStringLiteral("ghost"));
    auto* btnSlideDown = new QPushButton(QStringLiteral("↓ Aşağı"), pagesCard);
    btnSlideDown->setProperty("variant", QStringLiteral("ghost"));
    pageActions2->addWidget(btnSlideUp);
    pageActions2->addWidget(btnSlideDown);
    pagesLayout->addLayout(pageActions2);

    // Orta Alan: Hızlı Biçim Çubuğu + Tuval + Alt Zoom/Izgara Çubuğu + Gizlenebilir Notlar
    auto* centerWidget = new QWidget(hSplit);
    auto* centerLayout = new QVBoxLayout(centerWidget);
    centerLayout->setContentsMargins(0, 0, 0, 0);
    centerLayout->setSpacing(6);

    // Bağlamsal Hızlı Biçimlendirme Çubuğu (Öğe seçilince kayarak açılır)
    m_quickFormatBar = new QFrame(centerWidget);
    m_quickFormatBar->setProperty("toolbar", true);
    m_quickFormatBar->setVisible(false);
    auto* qfLay = new QHBoxLayout(m_quickFormatBar);
    qfLay->setContentsMargins(8, 5, 8, 5);
    qfLay->setSpacing(5);

    m_qfFont = new QFontComboBox(m_quickFormatBar);
    m_qfFont->setMaximumWidth(155);
    m_qfSize = new QDoubleSpinBox(m_quickFormatBar);
    m_qfSize->setRange(6.0, 300.0);
    m_qfSize->setDecimals(0);
    m_qfSize->setFixedWidth(60);

    m_qfBold = new QPushButton(QStringLiteral("K"), m_quickFormatBar);
    m_qfBold->setCheckable(true);
    m_qfBold->setFixedWidth(30);
    m_qfBold->setToolTip(QStringLiteral("Kalın"));
    m_qfBold->setStyleSheet(QStringLiteral("font-weight: 800;"));

    m_qfItalic = new QPushButton(QStringLiteral("İ"), m_quickFormatBar);
    m_qfItalic->setCheckable(true);
    m_qfItalic->setFixedWidth(30);
    m_qfItalic->setToolTip(QStringLiteral("İtalik"));
    m_qfItalic->setStyleSheet(QStringLiteral("font-style: italic;"));

    m_qfUnderline = new QPushButton(QStringLiteral("A"), m_quickFormatBar);
    m_qfUnderline->setCheckable(true);
    m_qfUnderline->setFixedWidth(30);
    m_qfUnderline->setToolTip(QStringLiteral("Altı Çizili"));
    m_qfUnderline->setStyleSheet(QStringLiteral("text-decoration: underline;"));

    auto* btnQfTextCol = new QPushButton(QStringLiteral("Yazı Rengi"), m_quickFormatBar);
    btnQfTextCol->setProperty("variant", QStringLiteral("ghost"));
    auto* btnQfFillCol = new QPushButton(QStringLiteral("Dolgu"), m_quickFormatBar);
    btnQfFillCol->setProperty("variant", QStringLiteral("ghost"));

    auto* btnQfAlign = new QToolButton(m_quickFormatBar);
    btnQfAlign->setText(QStringLiteral("Hizala ▾"));
    btnQfAlign->setProperty("variant", QStringLiteral("ghost"));
    btnQfAlign->setPopupMode(QToolButton::InstantPopup);
    auto* qfAlignMenu = new QMenu(btnQfAlign);
    qfAlignMenu->addAction(QStringLiteral("Sola Yasla"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::Left); });
    qfAlignMenu->addAction(QStringLiteral("Yatay Ortala"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::HCenter); });
    qfAlignMenu->addAction(QStringLiteral("Sağa Yasla"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::Right); });
    qfAlignMenu->addSeparator();
    qfAlignMenu->addAction(QStringLiteral("Üste Yasla"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::Top); });
    qfAlignMenu->addAction(QStringLiteral("Dikey Ortala"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::VCenter); });
    qfAlignMenu->addAction(QStringLiteral("Alta Yasla"), this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::Bottom); });
    qfAlignMenu->addSeparator();
    qfAlignMenu->addAction(QStringLiteral("Yatay Eşit Dağıt (3+ öğe)"), this, [this]() { m_scene->distributeSelected(true); });
    qfAlignMenu->addAction(QStringLiteral("Dikey Eşit Dağıt (3+ öğe)"), this, [this]() { m_scene->distributeSelected(false); });
    btnQfAlign->setMenu(qfAlignMenu);

    qfLay->addWidget(m_qfFont);
    qfLay->addWidget(m_qfSize);
    qfLay->addWidget(m_qfBold);
    qfLay->addWidget(m_qfItalic);
    qfLay->addWidget(m_qfUnderline);
    qfLay->addWidget(btnQfTextCol);
    qfLay->addWidget(btnQfFillCol);
    qfLay->addStretch(1);
    qfLay->addWidget(btnQfAlign);
    centerLayout->addWidget(m_quickFormatBar);

    m_scene = new CanvasScene(this);
    m_view = new CanvasView(m_scene, centerWidget);
    centerLayout->addWidget(m_view, 1);

    // Alt Zoom & Izgara Çubuğu
    auto* bottomBar = new QFrame(centerWidget);
    bottomBar->setProperty("toolbar", true);
    auto* botLay = new QHBoxLayout(bottomBar);
    botLay->setContentsMargins(10, 4, 10, 4);
    botLay->setSpacing(6);

    auto* btnGrid = new QPushButton(QStringLiteral("Izgara"), bottomBar);
    btnGrid->setCheckable(true);

    auto* btnSnap = new QPushButton(QStringLiteral("Mıknatıs"), bottomBar);
    btnSnap->setCheckable(true);
    btnSnap->setChecked(true);
    btnSnap->setToolTip(QStringLiteral("Sürüklerken akıllı hizalama kılavuzlarını aç/kapat (Alt ile geçici kapatılır)"));

    auto* btnZoomOut = new QPushButton(QStringLiteral("−"), bottomBar);
    btnZoomOut->setFixedWidth(32);
    btnZoomOut->setStyleSheet(QStringLiteral("padding: 3px 6px; font-weight: 700;"));

    m_zoomSlider = new QSlider(Qt::Horizontal, bottomBar);
    m_zoomSlider->setRange(20, 250);
    m_zoomSlider->setValue(50);
    m_zoomSlider->setFixedWidth(135);

    auto* btnZoomIn = new QPushButton(QStringLiteral("+"), bottomBar);
    btnZoomIn->setFixedWidth(32);
    btnZoomIn->setStyleSheet(QStringLiteral("padding: 3px 6px; font-weight: 700;"));

    m_zoomLabel = new QLabel(QStringLiteral("50%"), bottomBar);
    m_zoomLabel->setProperty("muted", true);
    m_zoomLabel->setMinimumWidth(42);

    auto* btnFit = new QPushButton(QStringLiteral("Sığdır"), bottomBar);
    btnFit->setProperty("variant", QStringLiteral("ghost"));

    botLay->addWidget(btnGrid);
    botLay->addWidget(btnSnap);
    botLay->addStretch(1);
    botLay->addWidget(btnZoomOut);
    botLay->addWidget(m_zoomSlider);
    botLay->addWidget(btnZoomIn);
    botLay->addWidget(m_zoomLabel);
    botLay->addWidget(btnFit);
    centerLayout->addWidget(bottomBar);

    // Gizlenebilir Konuşmacı Notları Kartı
    m_notesCard = new QFrame(centerWidget);
    m_notesCard->setProperty("card", true);
    auto* notesLayout = new QVBoxLayout(m_notesCard);
    notesLayout->setContentsMargins(10, 8, 10, 8);
    notesLayout->setSpacing(4);
    auto* notesLbl = new QLabel(QStringLiteral("KONUŞMACI NOTLARI"), m_notesCard);
    notesLbl->setProperty("sectionTitle", true);
    m_notesEdit = new QPlainTextEdit(m_notesCard);
    m_notesEdit->setPlaceholderText(QStringLiteral("Sunucu ekranında görünecek notlarınızı buraya yazın..."));
    m_notesEdit->setMaximumHeight(76);
    notesLayout->addWidget(notesLbl);
    notesLayout->addWidget(m_notesEdit);
    m_notesCard->setVisible(false);
    centerLayout->addWidget(m_notesCard);

    // Sağ Denetçi Kartı
    m_inspector = new InspectorWidget(m_scene, true, hSplit);
    m_inspector->setMinimumWidth(275);
    m_inspector->setMaximumWidth(330);

    hSplit->setStretchFactor(0, 0);
    hSplit->setStretchFactor(1, 1);
    hSplit->setStretchFactor(2, 0);

    // =========================================================================
    // BAĞLANTILAR
    // =========================================================================
    connect(btnOpenDoc, &QPushButton::clicked, this, &SlideEditorPanel::openAnyFileDialog);
    connect(btnSaveProj, &QPushButton::clicked, this, &SlideEditorPanel::saveProjectRequested);
    connect(btnSaveAsProj, &QPushButton::clicked, this, &SlideEditorPanel::saveProjectAsRequested);
    connect(m_pagePresetCombo, &QComboBox::currentIndexChanged, this, &SlideEditorPanel::onPagePresetChanged);
    connect(btnAddSlide, &QPushButton::clicked, this, &SlideEditorPanel::addNewSlide);
    connect(btnDupSlide, &QPushButton::clicked, this, &SlideEditorPanel::duplicateCurrentSlide);
    connect(btnDelSlide, &QPushButton::clicked, this, &SlideEditorPanel::deleteCurrentSlide);
    connect(btnSlideUp, &QPushButton::clicked, this, [this]() { moveCurrentSlide(-1); });
    connect(btnSlideDown, &QPushButton::clicked, this, [this]() { moveCurrentSlide(1); });

    connect(btnUndo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::undo);
    connect(btnRedo, &QPushButton::clicked, m_scene->undoStack(), &QUndoStack::redo);

    connect(btnAddText, &QPushButton::clicked, this, &SlideEditorPanel::insertTextBox);
    connect(btnAddTable, &QPushButton::clicked, this, &SlideEditorPanel::insertTable);
    connect(btnAddImg, &QPushButton::clicked, this, &SlideEditorPanel::insertImageOrSvg);
    connect(btnAddMedia, &QPushButton::clicked, this, &SlideEditorPanel::insertMediaElement);
    connect(btnAddQr, &QPushButton::clicked, this, &SlideEditorPanel::insertQrCode);

    // CanvasView sağ tık Hızlı Ekle bağlantıları
    connect(m_view, &CanvasView::quickInsertTextRequested, this, &SlideEditorPanel::insertTextBox);
    connect(m_view, &CanvasView::quickInsertShapeRequested, this, &SlideEditorPanel::insertShape);
    connect(m_view, &CanvasView::quickInsertTableRequested, this, &SlideEditorPanel::insertTable);
    connect(m_view, &CanvasView::quickInsertImageRequested, this, &SlideEditorPanel::insertImageOrSvg);
    connect(m_view, &CanvasView::quickInsertMediaRequested, this, &SlideEditorPanel::insertMediaElement);

    connect(m_btnSmartPatch, &QPushButton::toggled, m_view, &CanvasView::setSmartPatchToolActive);
    connect(m_view, &CanvasView::smartPatchFinished, this, [this]() {
        m_btnSmartPatch->setChecked(false);
    });

    connect(btnGroup, &QPushButton::clicked, m_scene, &CanvasScene::groupSelectedWithUndo);
    connect(btnUngroup, &QPushButton::clicked, m_scene, &CanvasScene::ungroupSelectedWithUndo);
    connect(btnCenterH, &QPushButton::clicked, this, [this]() { m_scene->alignSelected(CanvasScene::AlignMode::HCenter); });

    // Zoom & Grid & Notes animasyonlu geçişler
    connect(btnGrid, &QPushButton::toggled, m_scene, &CanvasScene::setShowGrid);
    connect(btnSnap, &QPushButton::toggled, m_scene, &CanvasScene::setSnapEnabled);
    connect(btnFit, &QPushButton::clicked, m_view, &CanvasView::fitPageInView);
    connect(btnZoomOut, &QPushButton::clicked, this, [this]() { m_view->setZoomPercent(m_view->zoomPercent() - 15); });
    connect(btnZoomIn, &QPushButton::clicked, this, [this]() { m_view->setZoomPercent(m_view->zoomPercent() + 15); });
    connect(m_zoomSlider, &QSlider::valueChanged, this, [this](int val) {
        if (!m_syncingZoom) m_view->setZoomPercent(val);
    });
    connect(m_view, &CanvasView::zoomChanged, this, [this](int pct) {
        m_syncingZoom = true;
        m_zoomSlider->setValue(std::clamp(pct, m_zoomSlider->minimum(), m_zoomSlider->maximum()));
        m_zoomLabel->setText(QStringLiteral("%1%").arg(pct));
        m_syncingZoom = false;
    });

    connect(btnNotes, &QPushButton::toggled, this, [this](bool on) {
        UiAnimations::animateDrawer(m_notesCard, on, 128, 185);
    });

    // Hızlı Biçim Çubuğu bağlantıları
    connect(m_scene, &CanvasScene::primarySelectionChanged, this, &SlideEditorPanel::onPrimarySelectionChangedForQuickBar);
    auto applyQuickFormat = [this]() {
        if (m_syncingQuickBar || !m_scene) return;
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            d.fontFamily = m_qfFont->currentFont().family();
            d.fontSize = m_qfSize->value();
            d.bold = m_qfBold->isChecked();
            d.italic = m_qfItalic->isChecked();
            d.underline = m_qfUnderline->isChecked();
            m_scene->updateElementWithUndo(d, QStringLiteral("Hızlı Biçim"));
        }
    };
    connect(m_qfFont, &QFontComboBox::currentFontChanged, this, [applyQuickFormat]() { applyQuickFormat(); });
    connect(m_qfSize, &QDoubleSpinBox::editingFinished, this, applyQuickFormat);
    connect(m_qfBold, &QPushButton::toggled, this, [applyQuickFormat]() { applyQuickFormat(); });
    connect(m_qfItalic, &QPushButton::toggled, this, [applyQuickFormat]() { applyQuickFormat(); });
    connect(m_qfUnderline, &QPushButton::toggled, this, [applyQuickFormat]() { applyQuickFormat(); });

    connect(btnQfTextCol, &QPushButton::clicked, this, [this]() {
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            const QColor c = QColorDialog::getColor(d.textColor, this, QStringLiteral("Yazı Rengi"));
            if (c.isValid()) {
                d.textColor = c;
                m_scene->updateElementWithUndo(d, QStringLiteral("Yazı Rengi"));
            }
        }
    });
    connect(btnQfFillCol, &QPushButton::clicked, this, [this]() {
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            const QColor init = (d.fillColor.alpha() == 0) ? QColor("#2563EB") : d.fillColor;
            const QColor c = QColorDialog::getColor(init, this, QStringLiteral("Dolgu Rengi"), QColorDialog::ShowAlphaChannel);
            if (c.isValid()) {
                d.fillColor = c;
                m_scene->updateElementWithUndo(d, QStringLiteral("Dolgu Rengi"));
            }
        }
    });

    connect(m_inspector, &InspectorWidget::applyBackgroundToAllRequested,
            this, &SlideEditorPanel::applyBackgroundToAllSlides);

    // Sayfalar listesi sağ tık menüsü
    connect(m_slideList, &QListWidget::customContextMenuRequested, this, [this](const QPoint& pos) {
        if (QListWidgetItem* item = m_slideList->itemAt(pos)) {
            m_slideList->setCurrentItem(item);
        }
        QMenu menu(this);
        menu.addAction(QStringLiteral("+ Yeni Sayfa Ekle"), this, &SlideEditorPanel::addNewSlide);
        menu.addAction(QStringLiteral("Sayfayı Çoğalt"), this, &SlideEditorPanel::duplicateCurrentSlide);
        menu.addSeparator();
        menu.addAction(QStringLiteral("Yukarı Taşı"), this, [this]() { moveCurrentSlide(-1); });
        menu.addAction(QStringLiteral("Aşağı Taşı"), this, [this]() { moveCurrentSlide(1); });
        menu.addSeparator();
        menu.addAction(QStringLiteral("Arka Planı Tüm Sayfalara Uygula"), this, [this]() {
            applyBackgroundToAllSlides(m_scene->backgroundStyle());
        });
        menu.addSeparator();
        menu.addAction(QStringLiteral("Sayfayı Sil"), this, &SlideEditorPanel::deleteCurrentSlide);
        menu.exec(m_slideList->viewport()->mapToGlobal(pos));
    });

    connect(btnStartShow, &QPushButton::clicked, this, [this]() {
        syncActiveSceneToSlideModel();
        emit startPresentationRequested(m_currentIndex);
    });

    connect(m_slideList, &QListWidget::currentRowChanged, this, &SlideEditorPanel::onSlideListRowChanged);

    connect(m_scene, &CanvasScene::documentModified, this, [this]() {
        if (m_switchingSlide) return;
        syncActiveSceneToSlideModel();
        refreshCurrentThumbnail();
        setModified(true);
        emit slidesChanged();
    });

    connect(m_notesEdit, &QPlainTextEdit::textChanged, this, [this]() {
        if (m_switchingSlide) return;
        if (m_currentIndex >= 0 && m_currentIndex < m_slides.size()) {
            m_slides[m_currentIndex].speakerNotes = m_notesEdit->toPlainText();
            setModified(true);
        }
    });

    connect(m_transitionPicker, &QComboBox::currentIndexChanged, this, [this](int idx) {
        if (m_switchingSlide) return;
        if (m_currentIndex >= 0 && m_currentIndex < m_slides.size()) {
            m_slides[m_currentIndex].transition = static_cast<SlideTransitionType>(idx);
            setModified(true);
        }
    });

    setSlides({SlideData::createBlank(QStringLiteral("Sayfa 1"), initialPreset)});
}

PagePreset SlideEditorPanel::currentPagePreset() const {
    return m_pagePresetCombo
        ? static_cast<PagePreset>(m_pagePresetCombo->currentIndex())
        : PagePreset::Presentation_16_9;
}

void SlideEditorPanel::setModified(bool dirty) {
    if (m_dirty == dirty) return;
    m_dirty = dirty;
    emit modifiedChanged(m_dirty);
}

void SlideEditorPanel::onPrimarySelectionChangedForQuickBar(const CanvasElementData* elem) {
    if (!elem) {
        UiAnimations::animateDrawer(m_quickFormatBar, false, 48, 160);
        return;
    }
    m_syncingQuickBar = true;
    m_qfFont->setCurrentFont(QFont(elem->fontFamily));
    m_qfSize->setValue(elem->fontSize);
    m_qfBold->setChecked(elem->bold);
    m_qfItalic->setChecked(elem->italic);
    m_qfUnderline->setChecked(elem->underline);
    m_syncingQuickBar = false;

    UiAnimations::animateDrawer(m_quickFormatBar, true, 48, 170);
}

void SlideEditorPanel::applySlideLayout(int layoutKind) {
    const QSizeF sz = m_scene->pageSize();
    const double w = sz.width();
    const double h = sz.height();
    const bool darkBg = m_scene->backgroundStyle().color1.lightness() < 128;
    const QColor ink = darkBg ? Qt::white : QColor("#0F172A");
    const QColor muted = darkBg ? QColor("#CBD5E1") : QColor("#475569");

    QVector<CanvasElementData> elems;
    auto makeText = [&](const QString& name, const QRectF& r, const QString& text,
                        double fontSize, bool bold, const QColor& color, Qt::Alignment align) {
        CanvasElementData el;
        el.id = CanvasElementData::createId();
        el.name = name;
        el.type = ElementType::Text;
        el.rect = r;
        el.text = text;
        el.fontSize = fontSize;
        el.bold = bold;
        el.textColor = color;
        el.textAlignment = align;
        el.zValue = elems.size() + 1.0;
        elems.append(el);
    };
    auto makeCard = [&](const QString& name, const QRectF& r, const QColor& fill) {
        CanvasElementData el;
        el.id = CanvasElementData::createId();
        el.name = name;
        el.type = ElementType::Shape;
        el.shapeKind = ShapeKind::RoundedRect;
        el.rect = r;
        el.fillColor = fill;
        el.strokeColor = QColor(148, 163, 184, 110);
        el.strokeWidth = 2.0;
        el.cornerRadius = 18.0;
        el.zValue = elems.size() + 1.0;
        elems.append(el);
    };

    if (layoutKind == 1) { // Kapak Slaytı
        makeText(QStringLiteral("Ana Başlık"), QRectF(w * 0.10, h * 0.30, w * 0.80, h * 0.18),
                 QStringLiteral("Sunum Başlığı"), 72.0, true, ink, Qt::AlignCenter);
        makeText(QStringLiteral("Alt Başlık"), QRectF(w * 0.16, h * 0.52, w * 0.68, h * 0.12),
                 QStringLiteral("Alt başlık, tarih veya konuşmacı bilgisi"), 34.0, false, muted, Qt::AlignCenter);
    } else if (layoutKind == 2) { // Başlık ve İçerik
        makeText(QStringLiteral("Başlık"), QRectF(w * 0.06, h * 0.07, w * 0.88, h * 0.12),
                 QStringLiteral("Slayt Başlığı"), 54.0, true, ink, Qt::AlignLeft | Qt::AlignVCenter);
        makeText(QStringLiteral("İçerik"), QRectF(w * 0.06, h * 0.23, w * 0.88, h * 0.68),
                 QStringLiteral("• Birinci maddeyi buraya yazın\n• İkinci maddeyi buraya yazın\n• Üçüncü maddeyi buraya yazın"),
                 32.0, false, muted, Qt::AlignLeft | Qt::AlignTop);
    } else if (layoutKind == 3) { // İki Sütun
        makeText(QStringLiteral("Başlık"), QRectF(w * 0.06, h * 0.07, w * 0.88, h * 0.12),
                 QStringLiteral("İki Sütunlu Karşılaştırma"), 52.0, true, ink, Qt::AlignLeft | Qt::AlignVCenter);
        makeCard(QStringLiteral("Sol Kart"), QRectF(w * 0.06, h * 0.23, w * 0.42, h * 0.68),
                 darkBg ? QColor(255, 255, 255, 18) : QColor("#F1F5F9"));
        makeCard(QStringLiteral("Sağ Kart"), QRectF(w * 0.52, h * 0.23, w * 0.42, h * 0.68),
                 darkBg ? QColor(255, 255, 255, 18) : QColor("#F1F5F9"));
        makeText(QStringLiteral("Sol Metin"), QRectF(w * 0.09, h * 0.27, w * 0.36, h * 0.60),
                 QStringLiteral("Birinci Bölüm\n\nAçıklama metnini buraya girin."), 30.0, false, ink, Qt::AlignLeft | Qt::AlignTop);
        makeText(QStringLiteral("Sağ Metin"), QRectF(w * 0.55, h * 0.27, w * 0.36, h * 0.60),
                 QStringLiteral("İkinci Bölüm\n\nAçıklama metnini buraya girin."), 30.0, false, ink, Qt::AlignLeft | Qt::AlignTop);
    } else if (layoutKind == 4) { // Görsel ve Metin
        makeCard(QStringLiteral("Görsel Alanı"), QRectF(w * 0.06, h * 0.12, w * 0.44, h * 0.76),
                 darkBg ? QColor(37, 99, 235, 80) : QColor("#DBEAFE"));
        makeText(QStringLiteral("Görsel İpucu"), QRectF(w * 0.08, h * 0.44, w * 0.40, h * 0.12),
                 QStringLiteral("Görsel / Fotoğraf Alanı"), 28.0, true, ink, Qt::AlignCenter);
        makeText(QStringLiteral("Başlık"), QRectF(w * 0.54, h * 0.16, w * 0.40, h * 0.14),
                 QStringLiteral("Başlık"), 50.0, true, ink, Qt::AlignLeft | Qt::AlignVCenter);
        makeText(QStringLiteral("Açıklama"), QRectF(w * 0.54, h * 0.34, w * 0.40, h * 0.50),
                 QStringLiteral("Görsel ile ilgili açıklamaları bu alana ekleyebilirsiniz."), 30.0, false, muted, Qt::AlignLeft | Qt::AlignTop);
    } else if (layoutKind == 5) { // Büyük Vurgu / Alıntı
        makeText(QStringLiteral("Vurgu"), QRectF(w * 0.12, h * 0.28, w * 0.76, h * 0.34),
                 QStringLiteral("“Önemli bir söz, mesaj veya ana başlığı burada öne çıkarın.”"),
                 56.0, true, ink, Qt::AlignCenter);
        makeText(QStringLiteral("Kaynak"), QRectF(w * 0.20, h * 0.66, w * 0.60, h * 0.10),
                 QStringLiteral("— Kaynak / Yazar"), 28.0, false, muted, Qt::AlignCenter);
    }

    m_scene->replaceAllElementsDirect(elems);
    syncActiveSceneToSlideModel();
    refreshCurrentThumbnail();
    setModified(true);
    emit slidesChanged();
}

void SlideEditorPanel::applyBackgroundToAllSlides(const BackgroundStyle& bg) {
    syncActiveSceneToSlideModel();
    for (auto& s : m_slides) {
        s.background = bg;
    }
    m_scene->applyBackgroundDirect(bg);
    rebuildThumbnailList();
    if (m_currentIndex >= 0 && m_currentIndex < m_slideList->count()) {
        m_switchingSlide = true;
        m_slideList->setCurrentRow(m_currentIndex);
        m_switchingSlide = false;
    }
    setModified(true);
    emit slidesChanged();
}

void SlideEditorPanel::refreshCanvasTheme() {
    if (m_scene) m_scene->update();
    if (m_view && m_view->viewport()) m_view->viewport()->update();
}

void SlideEditorPanel::setSlides(const QVector<SlideData>& slides) {
    m_switchingSlide = true;
    m_slides = slides.isEmpty() ? QVector<SlideData>{SlideData::createBlank()} : slides;
    m_currentIndex = 0;
    rebuildThumbnailList();
    m_switchingSlide = false;
    selectSlide(0);
    setModified(false);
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
    setModified(true);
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
    setModified(true);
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
    setModified(true);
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
    setModified(true);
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
    setModified(true);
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

void SlideEditorPanel::insertShape(ShapeKind kind) {
    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.shapeKind = kind;
    el.name = shapeKindDisplayName(kind);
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

void SlideEditorPanel::insertQrCode() {
    bool ok = false;
    const QString text = QInputDialog::getText(
        this, QStringLiteral("QR Kod Ekle"),
        QStringLiteral("QR koda dönüştürülecek web adresi veya metin:"),
        QLineEdit::Normal, QStringLiteral("https://www.meb.gov.tr"), &ok);
    if (!ok || text.trimmed().isEmpty()) return;

    const QrMatrix qr = QrCodeEncoder::encodeText(text.trimmed());
    if (!qr.isValid()) {
        QMessageBox::warning(this, QStringLiteral("QR Kod Hatası"),
                             QStringLiteral("Metin QR kod kapasitesini aşıyor (en fazla ~200 bayt)."));
        return;
    }

    CanvasElementData el;
    el.id = CanvasElementData::createId();
    el.name = QStringLiteral("QR Kod");
    el.type = ElementType::SvgVector;
    el.svgData = QrCodeEncoder::renderToSvg(qr, 4, QColor("#0F172A"), Qt::white);
    const double side = std::min(m_scene->pageSize().width(), m_scene->pageSize().height()) * 0.28;
    el.rect = QRectF((m_scene->pageSize().width() - side) * 0.5,
                     (m_scene->pageSize().height() - side) * 0.5,
                     side, side);
    m_scene->addElementWithUndo(el);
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
                       "PowerPoint ve Impress (*.pptx *.ppt *.odp);;"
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
