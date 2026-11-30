#include "ui/PhotoEditorPanel.hpp"

#include <QColorDialog>
#include <QFileDialog>
#include <QFileInfo>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QMessageBox>
#include <QMouseEvent>
#include <QPainter>
#include <QScrollArea>
#include <QSplitter>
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
    const double pad = 16.0;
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
    p.fillRect(rect(), palette().window().color().darker(106));

    if (m_image.isNull()) {
        p.setPen(palette().text().color());
        p.drawText(rect(), Qt::AlignCenter,
                   QStringLiteral("Düzenlemek için yukarıdan 'Fotoğraf Aç' butonuna tıklayın\n(PNG, JPG, WebP, BMP)"));
        return;
    }

    const QRectF target = fittedImageRect();

    // Draw subtle checkerboard behind image so removed backgrounds are clearly visible
    p.save();
    p.setClipRect(target);
    const int sq = 12;
    for (int y = static_cast<int>(target.top()); y < static_cast<int>(target.bottom()); y += sq) {
        for (int x = static_cast<int>(target.left()); x < static_cast<int>(target.right()); x += sq) {
            const bool dark = (((x / sq) + (y / sq)) % 2) == 0;
            p.fillRect(x, y, sq, sq, dark ? QColor(220, 224, 230) : QColor(248, 250, 252));
        }
    }
    p.drawImage(target, m_image);
    p.restore();

    p.setPen(QPen(QColor(148, 163, 184), 1.0));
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
    root->setContentsMargins(8, 8, 8, 8);
    root->setSpacing(8);

    // Top compact toolbar
    auto* topBar = new QHBoxLayout();
    auto* btnOpen = new QPushButton(QStringLiteral("Fotoğraf Aç..."), this);
    btnOpen->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: 600;"));
    auto* btnSave = new QPushButton(QStringLiteral("Kaydet (PNG / JPG)..."), this);
    auto* btnSendToDesign = new QPushButton(QStringLiteral("Aktif Tasarıma Ekle"), this);
    btnSendToDesign->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-weight: 600;"));

    auto* btnUndo = new QPushButton(QStringLiteral("Geri Al"), this);
    auto* btnRotL = new QPushButton(QStringLiteral("Sola 90°"), this);
    auto* btnRotR = new QPushButton(QStringLiteral("Sağa 90°"), this);
    auto* btnFlipH = new QPushButton(QStringLiteral("Yatay Çevir"), this);
    auto* btnFlipV = new QPushButton(QStringLiteral("Dikey Çevir"), this);
    m_btnCrop = new QPushButton(QStringLiteral("Kırp (Sürükle)"), this);
    m_btnCrop->setCheckable(true);

    m_infoLabel = new QLabel(QStringLiteral("Görsel yok"), this);

    topBar->addWidget(btnOpen);
    topBar->addWidget(btnSave);
    topBar->addWidget(btnSendToDesign);
    topBar->addSpacing(8);
    topBar->addWidget(btnUndo);
    topBar->addWidget(btnRotL);
    topBar->addWidget(btnRotR);
    topBar->addWidget(btnFlipH);
    topBar->addWidget(btnFlipV);
    topBar->addWidget(m_btnCrop);
    topBar->addStretch(1);
    topBar->addWidget(m_infoLabel);
    root->addLayout(topBar);

    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    m_canvas = new PhotoPreviewCanvas(split);

    auto* scroll = new QScrollArea(split);
    scroll->setWidgetResizable(true);
    scroll->setMinimumWidth(300);
    scroll->setMaximumWidth(350);

    auto* side = new QWidget(scroll);
    auto* sideV = new QVBoxLayout(side);
    sideV->setSpacing(10);

    // 1. Filters & Adjustments
    auto* adjGroup = new QGroupBox(QStringLiteral("Renk, Işık ve Filtreler"), side);
    auto* adjForm = new QFormLayout(adjGroup);

    m_filterCombo = new QComboBox(adjGroup);
    m_filterCombo->addItems({
        QStringLiteral("Doğal (Filtre Yok)"),
        QStringLiteral("Siyah - Beyaz"),
        QStringLiteral("Sepya (Nostaljik)"),
        QStringLiteral("Canlı Renkler"),
        QStringLiteral("Soğuk Ton"),
        QStringLiteral("Sıcak Ton"),
        QStringLiteral("Yüksek Kontrast")
    });
    adjForm->addRow(QStringLiteral("Filtre:"), m_filterCombo);

    auto makeSlider = [&](int minV, int maxV, int initV) {
        auto* sl = new QSlider(Qt::Horizontal, adjGroup);
        sl->setRange(minV, maxV);
        sl->setValue(initV);
        connect(sl, &QSlider::valueChanged, this, &PhotoEditorPanel::recomputePreview);
        return sl;
    };

    m_slBrightness = makeSlider(-80, 80, 0);
    m_slContrast   = makeSlider(-70, 70, 0);
    m_slSaturation = makeSlider(-100, 100, 0);
    m_slWarmth     = makeSlider(-80, 80, 0);
    m_slSharpness  = makeSlider(0, 100, 0);
    m_slBlur       = makeSlider(0, 12, 0);
    m_slVignette   = makeSlider(0, 100, 0);

    adjForm->addRow(QStringLiteral("Parlaklık:"), m_slBrightness);
    adjForm->addRow(QStringLiteral("Kontrast:"), m_slContrast);
    adjForm->addRow(QStringLiteral("Doygunluk:"), m_slSaturation);
    adjForm->addRow(QStringLiteral("Sıcaklık:"), m_slWarmth);
    adjForm->addRow(QStringLiteral("Keskinlik:"), m_slSharpness);
    adjForm->addRow(QStringLiteral("Bulanıklık:"), m_slBlur);
    adjForm->addRow(QStringLiteral("Vinyet:"), m_slVignette);

    auto* btnResetAdj = new QPushButton(QStringLiteral("Ayarları Sıfırla"), adjGroup);
    auto* btnBakeAdj = new QPushButton(QStringLiteral("Değişiklikleri Uygula"), adjGroup);
    auto* adjBtns = new QHBoxLayout();
    adjBtns->addWidget(btnResetAdj);
    adjBtns->addWidget(btnBakeAdj);
    adjForm->addRow(adjBtns);
    sideV->addWidget(adjGroup);

    // 2. Magic Background Remover
    auto* bgGroup = new QGroupBox(QStringLiteral("Tek Tıkla Arka Plan Silme (Şeffaf PNG)"), side);
    auto* bgForm = new QFormLayout(bgGroup);
    m_btnKeyColor = new QPushButton(QStringLiteral("Hedef Renk Seç (Alt+Tık)"), bgGroup);
    m_slBgTolerance = new QSlider(Qt::Horizontal, bgGroup);
    m_slBgTolerance->setRange(8, 120);
    m_slBgTolerance->setValue(38);
    m_chkContiguousBg = new QCheckBox(QStringLiteral("Sadece dış kenarlardan sil (İçeriyi koru)"), bgGroup);
    m_chkContiguousBg->setChecked(true);
    auto* btnRemoveBg = new QPushButton(QStringLiteral("Arka Planı Sil"), bgGroup);
    btnRemoveBg->setStyleSheet(QStringLiteral("background-color: #0284C7; color: white; font-weight: 600;"));

    bgForm->addRow(QStringLiteral("Silinecek Renk:"), m_btnKeyColor);
    bgForm->addRow(QStringLiteral("Hassasiyet:"), m_slBgTolerance);
    bgForm->addRow(m_chkContiguousBg);
    bgForm->addRow(btnRemoveBg);
    sideV->addWidget(bgGroup);
    sideV->addStretch(1);

    scroll->setWidget(side);
    split->setStretchFactor(0, 1);
    split->setStretchFactor(1, 0);

    // Wire signals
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

    connect(btnRotL, &QPushButton::clicked, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::rotate90(m_baseImage, false);
        recomputePreview();
    });
    connect(btnRotR, &QPushButton::clicked, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::rotate90(m_baseImage, true);
        recomputePreview();
    });
    connect(btnFlipH, &QPushButton::clicked, this, [this]() {
        if (m_baseImage.isNull()) return;
        pushUndoSnapshot();
        m_baseImage = ImageProcessor::flip(m_baseImage, true, false);
        recomputePreview();
    });
    connect(btnFlipV, &QPushButton::clicked, this, [this]() {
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

    connect(m_canvas, &PhotoPreviewCanvas::colorPicked, this, [this](const QColor& c) {
        m_keyColor = c;
        m_btnKeyColor->setStyleSheet(QStringLiteral("background-color: %1;").arg(c.name()));
    });
    connect(m_btnKeyColor, &QPushButton::clicked, this, [this]() {
        const QColor c = QColorDialog::getColor(m_keyColor, this, QStringLiteral("Silinecek Arka Plan Rengi"));
        if (c.isValid()) {
            m_keyColor = c;
            m_btnKeyColor->setStyleSheet(QStringLiteral("background-color: %1;").arg(c.name()));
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
    m_btnKeyColor->setStyleSheet(QStringLiteral("background-color: %1;").arg(m_keyColor.name()));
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
