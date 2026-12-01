#include "ui/PhotoEditorPanel.hpp"
#include "ui/ThemeManager.hpp"

#include <QColorDialog>
#include <QFileDialog>
#include <QFileInfo>
#include <QFrame>
#include <QHBoxLayout>
#include <QMenu>
#include <QMessageBox>
#include <QMouseEvent>
#include <QPainter>
#include <QScrollArea>
#include <QSplitter>
#include <QTabWidget>
#include <QToolButton>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

// ============================================================================
// PhotoPreviewCanvas
// ============================================================================

PhotoPreviewCanvas::PhotoPreviewCanvas(QWidget* parent)
    : QWidget(parent) {
    setMinimumSize(420, 320);
}

void PhotoPreviewCanvas::setDisplayImage(const QImage& img) {
    m_image = img;
    update();
}

void PhotoPreviewCanvas::setCropMode(bool active) {
    m_cropMode = active;
    m_draggingCrop = false;
    setCursor(active ? Qt::CrossCursor : Qt::ArrowCursor);
    update();
}

QRectF PhotoPreviewCanvas::fittedImageRect() const {
    if (m_image.isNull() || m_image.width() <= 0 || m_image.height() <= 0) {
        return rect();
    }
    const double pad = 20.0;
    const QRectF avail = QRectF(rect()).adjusted(pad, pad, -pad, -pad);
    const double aspect = double(m_image.width()) / m_image.height();
    double w = avail.width();
    double h = w / aspect;
    if (h > avail.height()) {
        h = avail.height();
        w = h * aspect;
    }
    return QRectF(avail.x() + (avail.width() - w) * 0.5,
                  avail.y() + (avail.height() - h) * 0.5,
                  w, h);
}

void PhotoPreviewCanvas::paintEvent(QPaintEvent* /*event*/) {
    QPainter p(this);
    p.setRenderHint(QPainter::SmoothPixmapTransform, true);
    const QColor surround = ThemeManager::canvasSurroundColor();
    p.fillRect(rect(), surround);

    if (m_image.isNull()) {
        const bool dark = surround.lightness() < 128;
        p.setPen(dark ? QColor(148, 163, 184) : QColor(100, 116, 139));
        p.drawText(rect(), Qt::AlignCenter,
                   QStringLiteral("Düzenlemek için yukarıdan 'Fotoğraf Aç' butonuna tıklayın\nPNG, JPG, WebP veya BMP"));
        return;
    }

    const QRectF target = fittedImageRect();

    // Soft shadow behind photo
    p.fillRect(target.translated(0.0, 6.0).adjusted(-2.0, 0.0, 2.0, 2.0), QColor(0, 0, 0, 32));

    // Checkerboard behind transparent areas
    p.save();
    p.setClipRect(target);
    const int sq = 12;
    for (int y = static_cast<int>(target.top()); y < static_cast<int>(target.bottom()); y += sq) {
        for (int x = static_cast<int>(target.left()); x < static_cast<int>(target.right()); x += sq) {
            const bool dark = (((x / sq) + (y / sq)) % 2) == 0;
            p.fillRect(x, y, sq, sq, dark ? QColor(224, 228, 234) : QColor(248, 250, 252));
        }
    }
    p.drawImage(target, m_image);
    p.restore();

    p.setPen(QPen(QColor(148, 163, 184, 140), 1.0));
    p.drawRect(target);

    if (m_cropMode && m_draggingCrop) {
        const QRectF sel = QRectF(m_cropStart, m_cropCurrent).normalized().intersected(target);
        p.setPen(QPen(QColor(37, 99, 235), 2.0, Qt::DashLine));
        p.setBrush(QColor(37, 99, 235, 45));
        p.drawRect(sel);
    }
}

void PhotoPreviewCanvas::mousePressEvent(QMouseEvent* event) {
    if (m_image.isNull()) return;
    const QRectF target = fittedImageRect();

    if (m_cropMode && event->button() == Qt::LeftButton && target.contains(event->position())) {
        m_draggingCrop = true;
        m_cropStart = event->position();
        m_cropCurrent = event->position();
        update();
        return;
    }

    if (!m_cropMode && (event->modifiers() & Qt::AltModifier) && target.contains(event->position())) {
        const double nx = (event->position().x() - target.x()) / target.width();
        const double ny = (event->position().y() - target.y()) / target.height();
        const int px = std::clamp(static_cast<int>(nx * m_image.width()), 0, m_image.width() - 1);
        const int py = std::clamp(static_cast<int>(ny * m_image.height()), 0, m_image.height() - 1);
        emit colorPicked(m_image.pixelColor(px, py));
    }
}

void PhotoPreviewCanvas::mouseMoveEvent(QMouseEvent* event) {
    if (m_cropMode && m_draggingCrop) {
        m_cropCurrent = event->position();
        update();
    }
}

void PhotoPreviewCanvas::mouseReleaseEvent(QMouseEvent* event) {
    if (m_cropMode && m_draggingCrop) {
        m_draggingCrop = false;
        const QRectF target = fittedImageRect();
        const QRectF sel = QRectF(m_cropStart, event->position()).normalized().intersected(target);
        setCropMode(false);
        if (sel.width() >= 12.0 && sel.height() >= 12.0 && target.width() > 1.0 && target.height() > 1.0) {
            const QRectF norm(
                (sel.x() - target.x()) / target.width(),
                (sel.y() - target.y()) / target.height(),
                sel.width() / target.width(),
                sel.height() / target.height());
            emit cropRegionSelected(norm);
        }
    }
}

// ============================================================================
// PhotoEditorPanel
// ============================================================================

PhotoEditorPanel::PhotoEditorPanel(QWidget* parent)
    : QWidget(parent) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // 1. Sade Tek Satır Üst Araç Çubuğu
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLayout = new QHBoxLayout(topBar);
    topLayout->setContentsMargins(10, 7, 10, 7);
    topLayout->setSpacing(6);

    auto* btnOpen = new QPushButton(QStringLiteral("Fotoğraf Aç"), topBar);
    btnOpen->setProperty("variant", QStringLiteral("primary"));
    auto* btnSave = new QPushButton(QStringLiteral("Kaydet"), topBar);
    auto* btnSendToDesign = new QPushButton(QStringLiteral("Aktif Tasarıma Ekle"), topBar);
    btnSendToDesign->setProperty("variant", QStringLiteral("success"));

    auto* btnUndo = new QPushButton(QStringLiteral("Geri Al"), topBar);
    btnUndo->setProperty("variant", QStringLiteral("ghost"));

    m_btnCrop = new QPushButton(QStringLiteral("Kırp"), topBar);
    m_btnCrop->setCheckable(true);
    m_btnCrop->setToolTip(QStringLiteral("Kırpmak için fotoğraf üzerinde sürükleyin"));

    auto* btnTransform = new QToolButton(topBar);
    btnTransform->setText(QStringLiteral("Döndür / Çevir ▾"));
    btnTransform->setPopupMode(QToolButton::InstantPopup);
    auto* transformMenu = new QMenu(btnTransform);
    auto* actRotL = transformMenu->addAction(QStringLiteral("Sola 90° Döndür"));
    auto* actRotR = transformMenu->addAction(QStringLiteral("Sağa 90° Döndür"));
    transformMenu->addSeparator();
    auto* actFlipH = transformMenu->addAction(QStringLiteral("Yatay Çevir"));
    auto* actFlipV = transformMenu->addAction(QStringLiteral("Dikey Çevir"));
    btnTransform->setMenu(transformMenu);

    m_infoLabel = new QLabel(QStringLiteral("Görsel yok"), topBar);
    m_infoLabel->setProperty("muted", true);

    topLayout->addWidget(btnOpen);
    topLayout->addWidget(btnSave);
    topLayout->addWidget(btnSendToDesign);
    topLayout->addSpacing(8);
    topLayout->addWidget(btnUndo);
    topLayout->addWidget(m_btnCrop);
    topLayout->addWidget(btnTransform);
    topLayout->addStretch(1);
    topLayout->addWidget(m_infoLabel);
    root->addWidget(topBar);

    // 2. Çalışma Alanı: Önizleme | 2 Sekmeli Kart
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    auto* canvasCard = new QFrame(split);
    canvasCard->setProperty("card", true);
    auto* canvasLay = new QVBoxLayout(canvasCard);
    canvasLay->setContentsMargins(6, 6, 6, 6);
    m_canvas = new PhotoPreviewCanvas(canvasCard);
    canvasLay->addWidget(m_canvas);

    auto* sideCard = new QFrame(split);
    sideCard->setProperty("card", true);
    sideCard->setMinimumWidth(295);
    sideCard->setMaximumWidth(350);
    auto* sideCardLay = new QVBoxLayout(sideCard);
    sideCardLay->setContentsMargins(8, 8, 8, 8);

    auto* tabs = new QTabWidget(sideCard);
    tabs->setDocumentMode(true);
    sideCardLay->addWidget(tabs, 1);

    // Sekme 1: Renk ve Filtre
    auto* adjScroll = new QScrollArea(tabs);
    adjScroll->setWidgetResizable(true);
    adjScroll->setFrameShape(QFrame::NoFrame);
    auto* adjPage = new QWidget(adjScroll);
    auto* adjV = new QVBoxLayout(adjPage);
    adjV->setContentsMargins(6, 10, 6, 10);
    adjV->setSpacing(10);

    auto* lblFilter = new QLabel(QStringLiteral("FİLTRE"), adjPage);
    lblFilter->setProperty("sectionTitle", true);
    adjV->addWidget(lblFilter);

    m_filterCombo = new QComboBox(adjPage);
    m_filterCombo->addItems({
        QStringLiteral("Doğal (Filtre Yok)"),
        QStringLiteral("Siyah - Beyaz"),
        QStringLiteral("Sepya"),
        QStringLiteral("Canlı Renkler"),
        QStringLiteral("Soğuk Ton"),
        QStringLiteral("Sıcak Ton"),
        QStringLiteral("Yüksek Kontrast")
    });
    adjV->addWidget(m_filterCombo);

    auto* lblLight = new QLabel(QStringLiteral("IŞIK VE RENK AYARLARI"), adjPage);
    lblLight->setProperty("sectionTitle", true);
    adjV->addWidget(lblLight);

    auto addSliderRow = [&](const QString& title, int minV, int maxV, int initV) {
        auto* rowHdr = new QHBoxLayout();
        auto* lbl = new QLabel(title, adjPage);
        auto* valLbl = new QLabel(QString::number(initV), adjPage);
        valLbl->setProperty("muted", true);
        rowHdr->addWidget(lbl);
        rowHdr->addStretch(1);
        rowHdr->addWidget(valLbl);
        adjV->addLayout(rowHdr);

        auto* sl = new QSlider(Qt::Horizontal, adjPage);
        sl->setRange(minV, maxV);
        sl->setValue(initV);
        connect(sl, &QSlider::valueChanged, this, [this, valLbl](int v) {
            valLbl->setText(QString::number(v));
            recomputePreview();
        });
        adjV->addWidget(sl);
        return sl;
    };

    m_slBrightness = addSliderRow(QStringLiteral("Parlaklık"), -80, 80, 0);
    m_slContrast   = addSliderRow(QStringLiteral("Kontrast"), -70, 70, 0);
    m_slSaturation = addSliderRow(QStringLiteral("Doygunluk"), -100, 100, 0);
    m_slWarmth     = addSliderRow(QStringLiteral("Sıcaklık"), -80, 80, 0);
    m_slSharpness  = addSliderRow(QStringLiteral("Keskinlik"), 0, 100, 0);
    m_slBlur       = addSliderRow(QStringLiteral("Bulanıklık"), 0, 12, 0);
    m_slVignette   = addSliderRow(QStringLiteral("Vinyet"), 0, 100, 0);

    auto* adjBtns = new QHBoxLayout();
    adjBtns->setSpacing(6);
    auto* btnResetAdj = new QPushButton(QStringLiteral("Sıfırla"), adjPage);
    btnResetAdj->setProperty("variant", QStringLiteral("ghost"));
    auto* btnBakeAdj = new QPushButton(QStringLiteral("Uygula"), adjPage);
    btnBakeAdj->setProperty("variant", QStringLiteral("primary"));
    adjBtns->addWidget(btnResetAdj, 1);
    adjBtns->addWidget(btnBakeAdj, 1);
    adjV->addSpacing(6);
    adjV->addLayout(adjBtns);
    adjV->addStretch(1);

    adjScroll->setWidget(adjPage);
    tabs->addTab(adjScroll, QStringLiteral("Renk ve Filtre"));

    // Sekme 2: Arka Plan Sil
    auto* bgPage = new QWidget(tabs);
    auto* bgV = new QVBoxLayout(bgPage);
    bgV->setContentsMargins(6, 10, 6, 10);
    bgV->setSpacing(10);

    auto* lblBg = new QLabel(QStringLiteral("ŞEFFAF PNG ARKA PLAN SİLME"), bgPage);
    lblBg->setProperty("sectionTitle", true);
    bgV->addWidget(lblBg);

    auto* lblBgHint = new QLabel(
        QStringLiteral("Silinecek rengi aşağıdan seçin veya fotoğraf üzerinde Alt+Tık ile örnekleyin."), bgPage);
    lblBgHint->setProperty("muted", true);
    lblBgHint->setWordWrap(true);
    bgV->addWidget(lblBgHint);

    m_btnKeyColor = new QPushButton(QStringLiteral("Hedef Renk Seç"), bgPage);
    bgV->addWidget(m_btnKeyColor);

    auto* tolHdr = new QHBoxLayout();
    auto* tolTitle = new QLabel(QStringLiteral("Hassasiyet"), bgPage);
    auto* tolVal = new QLabel(QStringLiteral("38"), bgPage);
    tolVal->setProperty("muted", true);
    tolHdr->addWidget(tolTitle);
    tolHdr->addStretch(1);
    tolHdr->addWidget(tolVal);
    bgV->addLayout(tolHdr);

    m_slBgTolerance = new QSlider(Qt::Horizontal, bgPage);
    m_slBgTolerance->setRange(8, 120);
    m_slBgTolerance->setValue(38);
    connect(m_slBgTolerance, &QSlider::valueChanged, this, [tolVal](int v) {
        tolVal->setText(QString::number(v));
    });
    bgV->addWidget(m_slBgTolerance);

    m_chkContiguousBg = new QCheckBox(QStringLiteral("Sadece dış kenarlardan sil"), bgPage);
    m_chkContiguousBg->setChecked(true);
    bgV->addWidget(m_chkContiguousBg);

    auto* btnRemoveBg = new QPushButton(QStringLiteral("Arka Planı Sil"), bgPage);
    btnRemoveBg->setProperty("variant", QStringLiteral("primary"));
    bgV->addWidget(btnRemoveBg);
    bgV->addStretch(1);

    tabs->addTab(bgPage, QStringLiteral("Arka Plan Sil"));

    split->setStretchFactor(0, 1);
    split->setStretchFactor(1, 0);

    // =========================================================================
    // BAĞLANTILAR
    // =========================================================================
    connect(btnOpen, &QPushButton::clicked, this, &PhotoEditorPanel::openImageDialog);
    connect(btnSave, &QPushButton::clicked, this, &PhotoEditorPanel::saveImageDialog);
    connect(btnSendToDesign, &QPushButton::clicked, this, [this]() {
        if (m_processedImage.isNull()) {
            QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("Önce bir fotoğraf açın."));
            return;
        }
        emit sendImageToActiveDesign(m_processedImage, m_currentFileName);
    });

    connect(btnUndo, &QPushButton::clicked, this, &PhotoEditorPanel::undoEdit);
    connect(m_filterCombo, &QComboBox::currentIndexChanged, this, &PhotoEditorPanel::recomputePreview);
    connect(btnResetAdj, &QPushButton::clicked, this, &PhotoEditorPanel::resetAdjustments);
    connect(btnBakeAdj, &QPushButton::clicked, this, [this]() {
        if (m_processedImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = m_processedImage;
        resetAdjustments();
    });

    connect(actRotL, &QAction::triggered, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::rotate90(m_baseImage, false);
        recomputePreview();
    });
    connect(actRotR, &QAction::triggered, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::rotate90(m_baseImage, true);
        recomputePreview();
    });
    connect(actFlipH, &QAction::triggered, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::flip(m_baseImage, true, false);
        recomputePreview();
    });
    connect(actFlipV, &QAction::triggered, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::flip(m_baseImage, false, true);
        recomputePreview();
    });

    connect(m_btnCrop, &QPushButton::toggled, m_canvas, &PhotoPreviewCanvas::setCropMode);
    connect(m_canvas, &PhotoPreviewCanvas::cropRegionSelected, this, [this](const QRectF& norm) {
        m_btnCrop->setChecked(false);
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::cropNormalized(m_baseImage, norm);
        recomputePreview();
    });

    auto applySwatch = [this](const QColor& c) {
        const int luma = (c.red() * 299 + c.green() * 587 + c.blue() * 114) / 1000;
        const QString fg = (luma > 145) ? QStringLiteral("#0F172A") : QStringLiteral("#FFFFFF");
        m_btnKeyColor->setStyleSheet(QStringLiteral(
            "QPushButton { background-color: %1; color: %2; font-weight: 600; "
            "border: 1px solid rgba(0,0,0,0.18); border-radius: 7px; padding: 6px 10px; }")
                                         .arg(c.name(), fg));
    };

    connect(m_canvas, &PhotoPreviewCanvas::colorPicked, this, [this, applySwatch](const QColor& c) {
        m_keyColor = c;
        applySwatch(c);
    });
    connect(m_btnKeyColor, &QPushButton::clicked, this, [this, applySwatch]() {
        const QColor c = QColorDialog::getColor(m_keyColor, this, QStringLiteral("Silinecek Arka Plan Rengi"));
        if (c.isValid()) {
            m_keyColor = c;
            applySwatch(c);
        }
    });
    connect(btnRemoveBg, &QPushButton::clicked, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::removeBackground(
            m_baseImage, m_keyColor, m_slBgTolerance->value(), m_chkContiguousBg->isChecked());
        recomputePreview();
    });
}

bool PhotoEditorPanel::loadImageFromFile(const QString& filePath) {
    QImage loaded(filePath);
    if (loaded.isNull()) return false;
    m_undoStack.clear();
    m_currentFileName = QFileInfo(filePath).baseName();
    m_baseImage = loaded.convertToFormat(QImage::Format_ARGB32);
    m_keyColor = ImageProcessor::detectCornerKeyColor(m_baseImage);
    const int luma = (m_keyColor.red() * 299 + m_keyColor.green() * 587 + m_keyColor.blue() * 114) / 1000;
    const QString fg = (luma > 145) ? QStringLiteral("#0F172A") : QStringLiteral("#FFFFFF");
    m_btnKeyColor->setStyleSheet(QStringLiteral(
        "QPushButton { background-color: %1; color: %2; font-weight: 600; "
        "border: 1px solid rgba(0,0,0,0.18); border-radius: 7px; padding: 6px 10px; }")
                                     .arg(m_keyColor.name(), fg));
    resetAdjustments();
    return true;
}

void PhotoEditorPanel::openImageDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Fotoğraf Aç"), QString(),
        QStringLiteral("Görseller (*.png *.jpg *.jpeg *.webp *.bmp)"));
    if (!path.isEmpty() && !loadImageFromFile(path)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), QStringLiteral("Görsel yüklenemedi."));
    }
}

void PhotoEditorPanel::saveImageDialog() {
    if (m_processedImage.isNull()) return;
    const QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Düzenlenmiş Fotoğrafı Kaydet"),
        m_currentFileName + QStringLiteral("_duzenlenmis.png"),
        QStringLiteral("PNG (Şeffaf Destekli) (*.png);;JPEG (*.jpg)"));
    if (!path.isEmpty()) {
        m_processedImage.save(path);
    }
}

void PhotoEditorPanel::pushUndoSnapshot() {
    if (m_baseImage.isNull()) return;
    m_undoStack.append(m_baseImage);
    if (m_undoStack.size() > 15) {
        m_undoStack.removeFirst();
    }
}

void PhotoEditorPanel::undoEdit() {
    if (m_undoStack.isEmpty()) return;
    m_baseImage = m_undoStack.takeLast();
    recomputePreview();
}

void PhotoEditorPanel::resetAdjustments() {
    m_updatingUi = true;
    m_filterCombo->setCurrentIndex(0);
    m_slBrightness->setValue(0);
    m_slContrast->setValue(0);
    m_slSaturation->setValue(0);
    m_slWarmth->setValue(0);
    m_slSharpness->setValue(0);
    m_slBlur->setValue(0);
    m_slVignette->setValue(0);
    m_updatingUi = false;
    recomputePreview();
}

void PhotoEditorPanel::recomputePreview() {
    if (m_updatingUi || m_baseImage.isNull()) return;

    PhotoAdjustments adj;
    adj.filter = static_cast<PhotoFilterPreset>(m_filterCombo->currentIndex());
    adj.brightness = m_slBrightness->value();
    adj.contrast = m_slContrast->value();
    adj.saturation = m_slSaturation->value();
    adj.warmth = m_slWarmth->value();
    adj.sharpness = m_slSharpness->value();
    adj.blurRadius = m_slBlur->value();
    adj.vignette = m_slVignette->value();

    m_processedImage = ImageProcessor::applyAdjustments(m_baseImage, adj);
    m_canvas->setDisplayImage(m_processedImage);
    m_infoLabel->setText(QStringLiteral("%1 × %2 px").arg(m_processedImage.width()).arg(m_processedImage.height()));
}

} // namespace OkulToren
