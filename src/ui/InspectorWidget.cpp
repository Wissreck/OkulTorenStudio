#include "ui/InspectorWidget.hpp"

#include <QColorDialog>
#include <QFile>
#include <QFileDialog>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QLabel>
#include <QScrollArea>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

InspectorWidget::InspectorWidget(CanvasScene* scene, bool showAnimationSection, QWidget* parent)
    : QWidget(parent), m_scene(scene), m_showAnimations(showAnimationSection) {
    auto* outerLayout = new QVBoxLayout(this);
    outerLayout->setContentsMargins(0, 0, 0, 0);

    auto* scroll = new QScrollArea(this);
    scroll->setWidgetResizable(true);
    scroll->setFrameShape(QFrame::NoFrame);
    outerLayout->addWidget(scroll);

    auto* content = new QWidget(scroll);
    auto* mainLayout = new QVBoxLayout(content);
    mainLayout->setContentsMargins(8, 8, 8, 8);
    mainLayout->setSpacing(10);

    // 1. Katmanlar (Layers)
    auto* layerGroup = new QGroupBox(QStringLiteral("Katmanlar ve Sıralama"), content);
    auto* layerLayout = new QVBoxLayout(layerGroup);
    m_layerList = new QListWidget(layerGroup);
    m_layerList->setMaximumHeight(140);
    layerLayout->addWidget(m_layerList);

    auto* zBtnRow = new QHBoxLayout();
    auto* btnFront = new QPushButton(QStringLiteral("En Öne"), layerGroup);
    auto* btnBack = new QPushButton(QStringLiteral("En Arkaya"), layerGroup);
    auto* btnDel = new QPushButton(QStringLiteral("Sil"), layerGroup);
    zBtnRow->addWidget(btnFront);
    zBtnRow->addWidget(btnBack);
    zBtnRow->addWidget(btnDel);
    layerLayout->addLayout(zBtnRow);
    mainLayout->addWidget(layerGroup);

    connect(btnFront, &QPushButton::clicked, this, [this]() { if (m_scene) m_scene->bringSelectedForward(true); });
    connect(btnBack, &QPushButton::clicked, this, [this]() { if (m_scene) m_scene->sendSelectedBackward(true); });
    connect(btnDel, &QPushButton::clicked, this, [this]() { if (m_scene) m_scene->deleteSelectedWithUndo(); });

    connect(m_layerList, &QListWidget::itemClicked, this, [this](QListWidgetItem* item) {
        if (!m_scene || !item) return;
        const QString id = item->data(Qt::UserRole).toString();
        if (auto* ci = m_scene->findItemById(id)) {
            m_scene->clearSelection();
            ci->setSelected(true);
        }
    });

    // 2. Konum & Boyut
    auto* geomGroup = new QGroupBox(QStringLiteral("Konum, Boyut ve Görünüm"), content);
    auto* geomForm = new QFormLayout(geomGroup);

    auto makeCoordSpin = [&](double minV, double maxV) {
        auto* sp = new QDoubleSpinBox(geomGroup);
        sp->setRange(minV, maxV);
        sp->setDecimals(0);
        return sp;
    };
    m_spinX = makeCoordSpin(-2000.0, 5000.0);
    m_spinY = makeCoordSpin(-2000.0, 5000.0);
    m_spinW = makeCoordSpin(16.0, 5000.0);
    m_spinH = makeCoordSpin(16.0, 5000.0);
    m_spinRot = makeCoordSpin(-360.0, 360.0);
    m_spinRot->setSuffix(QStringLiteral(" °"));

    m_spinOpacity = new QSpinBox(geomGroup);
    m_spinOpacity->setRange(5, 100);
    m_spinOpacity->setSuffix(QStringLiteral(" %"));
    m_spinOpacity->setValue(100);

    m_chkLocked = new QCheckBox(QStringLiteral("Katmanı Kilitle (Taşınamaz)"), geomGroup);

    auto* xyRow = new QHBoxLayout();
    xyRow->addWidget(m_spinX);
    xyRow->addWidget(m_spinY);
    geomForm->addRow(QStringLiteral("Konum (X / Y):"), xyRow);

    auto* whRow = new QHBoxLayout();
    whRow->addWidget(m_spinW);
    whRow->addWidget(m_spinH);
    geomForm->addRow(QStringLiteral("Boyut (G / Y):"), whRow);

    geomForm->addRow(QStringLiteral("Döndürme:"), m_spinRot);
    geomForm->addRow(QStringLiteral("Opaklık:"), m_spinOpacity);
    geomForm->addRow(m_chkLocked);
    mainLayout->addWidget(geomGroup);

    // 3. Metin ve Yazı Tipi
    auto* textGroup = new QGroupBox(QStringLiteral("Metin ve Yazı Biçimi"), content);
    auto* textLayout = new QVBoxLayout(textGroup);
    m_txtContent = new QPlainTextEdit(textGroup);
    m_txtContent->setPlaceholderText(QStringLiteral("Seçili nesnenin metni..."));
    m_txtContent->setMaximumHeight(85);
    textLayout->addWidget(m_txtContent);

    auto* fontRow = new QHBoxLayout();
    m_fontCombo = new QFontComboBox(textGroup);
    m_spinFontSize = new QDoubleSpinBox(textGroup);
    m_spinFontSize->setRange(6.0, 300.0);
    m_spinFontSize->setDecimals(0);
    m_spinFontSize->setValue(28.0);
    fontRow->addWidget(m_fontCombo, 1);
    fontRow->addWidget(m_spinFontSize);
    textLayout->addLayout(fontRow);

    auto* styleRow = new QHBoxLayout();
    m_chkBold = new QCheckBox(QStringLiteral("Kalın"), textGroup);
    m_chkItalic = new QCheckBox(QStringLiteral("İtalik"), textGroup);
    m_chkUnderline = new QCheckBox(QStringLiteral("Altı Çizili"), textGroup);
    m_chkShadow = new QCheckBox(QStringLiteral("Gölge"), textGroup);
    styleRow->addWidget(m_chkBold);
    styleRow->addWidget(m_chkItalic);
    styleRow->addWidget(m_chkUnderline);
    styleRow->addWidget(m_chkShadow);
    textLayout->addLayout(styleRow);

    auto* alignColorRow = new QHBoxLayout();
    m_comboAlign = new QComboBox(textGroup);
    m_comboAlign->addItems({QStringLiteral("Sola Yasla"), QStringLiteral("Ortala"), QStringLiteral("Sağa Yasla")});
    m_btnTextColor = new QPushButton(QStringLiteral("Yazı Rengi"), textGroup);
    alignColorRow->addWidget(m_comboAlign, 1);
    alignColorRow->addWidget(m_btnTextColor);
    textLayout->addLayout(alignColorRow);
    mainLayout->addWidget(textGroup);

    // 4. Dolgu ve Kenarlık
    auto* fillGroup = new QGroupBox(QStringLiteral("Dolgu ve Kenarlık"), content);
    auto* fillForm = new QFormLayout(fillGroup);
    m_chkGradFill = new QCheckBox(QStringLiteral("Gradyan Dolgu Kullan"), fillGroup);
    m_btnFill1 = new QPushButton(QStringLiteral("Dolgu Rengi 1"), fillGroup);
    m_btnFill2 = new QPushButton(QStringLiteral("Dolgu Rengi 2"), fillGroup);
    m_btnStrokeColor = new QPushButton(QStringLiteral("Kenarlık Rengi"), fillGroup);
    m_spinStrokeWidth = new QDoubleSpinBox(fillGroup);
    m_spinStrokeWidth->setRange(0.0, 40.0);
    m_spinStrokeWidth->setDecimals(1);
    m_spinCornerRadius = new QDoubleSpinBox(fillGroup);
    m_spinCornerRadius->setRange(0.0, 200.0);
    m_spinCornerRadius->setDecimals(0);

    fillForm->addRow(m_chkGradFill);
    auto* fillBtns = new QHBoxLayout();
    fillBtns->addWidget(m_btnFill1);
    fillBtns->addWidget(m_btnFill2);
    fillForm->addRow(QStringLiteral("Dolgu:"), fillBtns);
    fillForm->addRow(QStringLiteral("Kenarlık:"), m_btnStrokeColor);
    fillForm->addRow(QStringLiteral("Çizgi Kalınlığı:"), m_spinStrokeWidth);
    fillForm->addRow(QStringLiteral("Köşe Yuvarlama:"), m_spinCornerRadius);
    mainLayout->addWidget(fillGroup);

    // 5. Tablo Düzenleme Bölümü
    m_tableBox = new QGroupBox(QStringLiteral("Tablo Satır / Sütun İşlemleri"), content);
    auto* tblLayout = new QHBoxLayout(m_tableBox);
    m_btnAddRow = new QPushButton(QStringLiteral("+ Satır"), m_tableBox);
    m_btnDelRow = new QPushButton(QStringLiteral("- Satır"), m_tableBox);
    m_btnAddCol = new QPushButton(QStringLiteral("+ Sütun"), m_tableBox);
    m_btnDelCol = new QPushButton(QStringLiteral("- Sütun"), m_tableBox);
    tblLayout->addWidget(m_btnAddRow);
    tblLayout->addWidget(m_btnDelRow);
    tblLayout->addWidget(m_btnAddCol);
    tblLayout->addWidget(m_btnDelCol);
    m_tableBox->setVisible(false);
    mainLayout->addWidget(m_tableBox);

    connect(m_btnAddRow, &QPushButton::clicked, this, [this]() {
        if (!m_scene) return;
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            if (d.type != ElementType::Table) return;
            d.rows += 1;
            d.ensureValidTable();
            m_scene->updateElementWithUndo(d, QStringLiteral("Tablo Satırı Ekle"));
        }
    });
    connect(m_btnDelRow, &QPushButton::clicked, this, [this]() {
        if (!m_scene) return;
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            if (d.type != ElementType::Table || d.rows <= 1) return;
            d.rows -= 1;
            d.ensureValidTable();
            m_scene->updateElementWithUndo(d, QStringLiteral("Tablo Satırı Sil"));
        }
    });
    connect(m_btnAddCol, &QPushButton::clicked, this, [this]() {
        if (!m_scene) return;
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            if (d.type != ElementType::Table) return;
            d.cols += 1;
            d.ensureValidTable();
            m_scene->updateElementWithUndo(d, QStringLiteral("Tablo Sütunu Ekle"));
        }
    });
    connect(m_btnDelCol, &QPushButton::clicked, this, [this]() {
        if (!m_scene) return;
        if (auto* item = m_scene->primarySelectedItem()) {
            CanvasElementData d = item->elementData();
            if (d.type != ElementType::Table || d.cols <= 1) return;
            d.cols -= 1;
            d.ensureValidTable();
            m_scene->updateElementWithUndo(d, QStringLiteral("Tablo Sütunu Sil"));
        }
    });

    // 6. Nesne Animasyonu (Slayt Editörü İçin)
    m_animBox = new QGroupBox(QStringLiteral("Nesne Animasyonu (PowerPoint)"), content);
    auto* animForm = new QFormLayout(m_animBox);
    m_comboAnimType = new QComboBox(m_animBox);
    m_comboAnimType->addItems({
        QStringLiteral("Animasyon Yok"),
        QStringLiteral("Anında Belirme (Appear)"),
        QStringLiteral("Yumuşak Belirme (Fade In)"),
        QStringLiteral("Soldan Kayarak Giriş"),
        QStringLiteral("Alttan Yükselerek Giriş"),
        QStringLiteral("Büyüyerek Giriş (Zoom In)")
    });
    m_comboAnimTrigger = new QComboBox(m_animBox);
    m_comboAnimTrigger->addItems({
        QStringLiteral("Tıklamayla Başlat"),
        QStringLiteral("Öncekiyle Birlikte"),
        QStringLiteral("Öncekinden Sonra")
    });
    m_spinAnimDuration = new QSpinBox(m_animBox);
    m_spinAnimDuration->setRange(100, 5000);
    m_spinAnimDuration->setSingleStep(100);
    m_spinAnimDuration->setSuffix(QStringLiteral(" ms"));
    m_spinAnimDuration->setValue(500);

    animForm->addRow(QStringLiteral("Efekt:"), m_comboAnimType);
    animForm->addRow(QStringLiteral("Tetikleme:"), m_comboAnimTrigger);
    animForm->addRow(QStringLiteral("Süre:"), m_spinAnimDuration);
    m_animBox->setVisible(m_showAnimations);
    mainLayout->addWidget(m_animBox);

    // 7. Sayfa / Slayt Arka Planı
    auto* bgGroup = new QGroupBox(QStringLiteral("Sayfa / Slayt Arka Planı"), content);
    auto* bgForm = new QFormLayout(bgGroup);
    m_comboBgMode = new QComboBox(bgGroup);
    m_comboBgMode->addItems({
        QStringLiteral("Düz Renk"),
        QStringLiteral("Doğrusal Gradyan"),
        QStringLiteral("Dairesel Gradyan"),
        QStringLiteral("Arka Plan Görseli")
    });
    m_btnBg1 = new QPushButton(QStringLiteral("Arka Plan 1"), bgGroup);
    m_btnBg2 = new QPushButton(QStringLiteral("Arka Plan 2"), bgGroup);
    m_btnBgImage = new QPushButton(QStringLiteral("Görsel Seç..."), bgGroup);

    bgForm->addRow(QStringLiteral("Tür:"), m_comboBgMode);
    auto* bgColorRow = new QHBoxLayout();
    bgColorRow->addWidget(m_btnBg1);
    bgColorRow->addWidget(m_btnBg2);
    bgForm->addRow(QStringLiteral("Renkler:"), bgColorRow);
    bgForm->addRow(QStringLiteral("Resim:"), m_btnBgImage);
    mainLayout->addWidget(bgGroup);

    mainLayout->addStretch(1);
    scroll->setWidget(content);

    // Wire signals
    auto wireSpinD = [this](QDoubleSpinBox* sp) {
        connect(sp, &QDoubleSpinBox::editingFinished, this, &InspectorWidget::applyChangesFromUi);
    };
    wireSpinD(m_spinX);
    wireSpinD(m_spinY);
    wireSpinD(m_spinW);
    wireSpinD(m_spinH);
    wireSpinD(m_spinRot);
    wireSpinD(m_spinFontSize);
    wireSpinD(m_spinStrokeWidth);
    wireSpinD(m_spinCornerRadius);

    connect(m_spinOpacity, &QSpinBox::editingFinished, this, &InspectorWidget::applyChangesFromUi);
    connect(m_spinAnimDuration, &QSpinBox::editingFinished, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkLocked, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkBold, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkItalic, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkUnderline, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkShadow, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_chkGradFill, &QCheckBox::toggled, this, &InspectorWidget::applyChangesFromUi);
    connect(m_fontCombo, &QFontComboBox::currentFontChanged, this, &InspectorWidget::applyChangesFromUi);
    connect(m_comboAlign, &QComboBox::currentIndexChanged, this, &InspectorWidget::applyChangesFromUi);
    connect(m_comboAnimType, &QComboBox::currentIndexChanged, this, &InspectorWidget::applyChangesFromUi);
    connect(m_comboAnimTrigger, &QComboBox::currentIndexChanged, this, &InspectorWidget::applyChangesFromUi);
    connect(m_txtContent, &QPlainTextEdit::textChanged, this, &InspectorWidget::applyChangesFromUi);

    connect(m_btnTextColor, &QPushButton::clicked, this, [this]() { pickColorAndApply(0); });
    connect(m_btnFill1, &QPushButton::clicked, this, [this]() { pickColorAndApply(1); });
    connect(m_btnFill2, &QPushButton::clicked, this, [this]() { pickColorAndApply(2); });
    connect(m_btnStrokeColor, &QPushButton::clicked, this, [this]() { pickColorAndApply(3); });
    connect(m_btnBg1, &QPushButton::clicked, this, [this]() { pickColorAndApply(4); });
    connect(m_btnBg2, &QPushButton::clicked, this, [this]() { pickColorAndApply(5); });

    connect(m_comboBgMode, &QComboBox::currentIndexChanged, this, [this](int idx) {
        if (m_updatingUi || !m_scene) return;
        BackgroundStyle bg = m_scene->backgroundStyle();
        bg.mode = static_cast<BackgroundFillMode>(idx);
        m_scene->changeBackgroundWithUndo(bg);
    });

    connect(m_btnBgImage, &QPushButton::clicked, this, [this]() {
        if (!m_scene) return;
        const QString path = QFileDialog::getOpenFileName(
            this, QStringLiteral("Arka Plan Görseli Seç"), QString(),
            QStringLiteral("Görseller (*.png *.jpg *.jpeg *.bmp *.webp)"));
        if (path.isEmpty()) return;
        QFile f(path);
        if (f.open(QIODevice::ReadOnly)) {
            BackgroundStyle bg = m_scene->backgroundStyle();
            bg.mode = BackgroundFillMode::Image;
            bg.imageData = f.readAll();
            m_scene->changeBackgroundWithUndo(bg);
            refreshLayerList();
        }
    });

    if (m_scene) {
        connect(m_scene, &CanvasScene::primarySelectionChanged, this, &InspectorWidget::onPrimarySelectionChanged);
        connect(m_scene, &CanvasScene::documentModified, this, &InspectorWidget::refreshLayerList);
    }

    onPrimarySelectionChanged(nullptr);
    refreshLayerList();
}

void InspectorWidget::updateButtonColorSwatch(QPushButton* btn, const QColor& color) {
    const QColor display = (color.alpha() == 0) ? QColor(80, 85, 95) : color;
    const int luma = (display.red() * 299 + display.green() * 587 + display.blue() * 114) / 1000;
    const QString fg = (luma > 140) ? QStringLiteral("#11151C") : QStringLiteral("#FFFFFF");
    btn->setStyleSheet(QStringLiteral("background-color: %1; color: %2; font-weight: bold; padding: 4px 8px; border-radius: 4px;")
                           .arg(display.name(), fg));
}

void InspectorWidget::refreshLayerList() {
    if (!m_scene) return;
    m_updatingUi = true;

    m_layerList->clear();
    const auto elems = m_scene->exportElements();
    for (int i = elems.size() - 1; i >= 0; --i) {
        const auto& el = elems[i];
        const QString title = el.name.isEmpty() ? elementTypeDisplayName(el.type) : el.name;
        const QString label = QStringLiteral("[%1] %2%3")
                                  .arg(elementTypeDisplayName(el.type), title, el.locked ? QStringLiteral(" (Kilitli)") : QString());
        auto* item = new QListWidgetItem(label, m_layerList);
        item->setData(Qt::UserRole, el.id);
        if (el.id == m_boundElementId) {
            item->setSelected(true);
        }
    }

    const BackgroundStyle& bg = m_scene->backgroundStyle();
    m_comboBgMode->setCurrentIndex(static_cast<int>(bg.mode));
    updateButtonColorSwatch(m_btnBg1, bg.color1);
    updateButtonColorSwatch(m_btnBg2, bg.color2);

    m_updatingUi = false;
}

void InspectorWidget::onPrimarySelectionChanged(const CanvasElementData* elem) {
    m_updatingUi = true;
    if (!elem) {
        m_boundElementId.clear();
        m_tableBox->setVisible(false);
        m_updatingUi = false;
        return;
    }

    m_boundElementId = elem->id;
    m_spinX->setValue(elem->rect.x());
    m_spinY->setValue(elem->rect.y());
    m_spinW->setValue(elem->rect.width());
    m_spinH->setValue(elem->rect.height());
    m_spinRot->setValue(elem->rotation);
    m_spinOpacity->setValue(static_cast<int>(std::round(elem->opacity * 100.0)));
    m_chkLocked->setChecked(elem->locked);

    if (m_txtContent->toPlainText() != elem->text) {
        m_txtContent->setPlainText(elem->text);
    }
    m_fontCombo->setCurrentFont(QFont(elem->fontFamily));
    m_spinFontSize->setValue(elem->fontSize);
    m_chkBold->setChecked(elem->bold);
    m_chkItalic->setChecked(elem->italic);
    m_chkUnderline->setChecked(elem->underline);
    m_chkShadow->setChecked(elem->textShadow);

    if (elem->textAlignment & Qt::AlignHCenter) m_comboAlign->setCurrentIndex(1);
    else if (elem->textAlignment & Qt::AlignRight) m_comboAlign->setCurrentIndex(2);
    else m_comboAlign->setCurrentIndex(0);

    updateButtonColorSwatch(m_btnTextColor, elem->textColor);
    m_chkGradFill->setChecked(elem->useGradientFill);
    updateButtonColorSwatch(m_btnFill1, elem->fillColor);
    updateButtonColorSwatch(m_btnFill2, elem->fillColor2);
    updateButtonColorSwatch(m_btnStrokeColor, elem->strokeColor);
    m_spinStrokeWidth->setValue(elem->strokeWidth);
    m_spinCornerRadius->setValue(elem->cornerRadius);

    m_tableBox->setVisible(elem->type == ElementType::Table);

    m_comboAnimType->setCurrentIndex(static_cast<int>(elem->animation.type));
    m_comboAnimTrigger->setCurrentIndex(static_cast<int>(elem->animation.trigger));
    m_spinAnimDuration->setValue(elem->animation.durationMs);

    m_updatingUi = false;
    refreshLayerList();
}

void InspectorWidget::applyChangesFromUi() {
    if (m_updatingUi || !m_scene || m_boundElementId.isEmpty()) return;
    auto* item = m_scene->findItemById(m_boundElementId);
    if (!item) return;

    CanvasElementData d = item->elementData();
    d.rect = QRectF(m_spinX->value(), m_spinY->value(), m_spinW->value(), m_spinH->value());
    d.rotation = m_spinRot->value();
    d.opacity = m_spinOpacity->value() / 100.0;
    d.locked = m_chkLocked->isChecked();

    d.text = m_txtContent->toPlainText();
    d.fontFamily = m_fontCombo->currentFont().family();
    d.fontSize = m_spinFontSize->value();
    d.bold = m_chkBold->isChecked();
    d.italic = m_chkItalic->isChecked();
    d.underline = m_chkUnderline->isChecked();
    d.textShadow = m_chkShadow->isChecked();

    const int al = m_comboAlign->currentIndex();
    if (al == 1) d.textAlignment = Qt::AlignCenter;
    else if (al == 2) d.textAlignment = Qt::AlignRight | Qt::AlignVCenter;
    else d.textAlignment = Qt::AlignLeft | Qt::AlignVCenter;

    d.useGradientFill = m_chkGradFill->isChecked();
    d.strokeWidth = m_spinStrokeWidth->value();
    d.cornerRadius = m_spinCornerRadius->value();

    d.animation.type = static_cast<ObjectAnimationType>(m_comboAnimType->currentIndex());
    d.animation.trigger = static_cast<AnimationTrigger>(m_comboAnimTrigger->currentIndex());
    d.animation.durationMs = m_spinAnimDuration->value();

    m_scene->updateElementWithUndo(d);
}

void InspectorWidget::pickColorAndApply(int role) {
    if (!m_scene) return;

    if (role == 4 || role == 5) {
        BackgroundStyle bg = m_scene->backgroundStyle();
        const QColor initial = (role == 4) ? bg.color1 : bg.color2;
        const QColor chosen = QColorDialog::getColor(initial, this, QStringLiteral("Arka Plan Rengi Seç"));
        if (!chosen.isValid()) return;
        if (role == 4) bg.color1 = chosen;
        else bg.color2 = chosen;
        m_scene->changeBackgroundWithUndo(bg);
        refreshLayerList();
        return;
    }

    if (m_boundElementId.isEmpty()) return;
    auto* item = m_scene->findItemById(m_boundElementId);
    if (!item) return;

    CanvasElementData d = item->elementData();
    QColor initial = Qt::white;
    if (role == 0) initial = d.textColor;
    else if (role == 1) initial = (d.fillColor.alpha() == 0) ? QColor(180, 24, 38) : d.fillColor;
    else if (role == 2) initial = d.fillColor2;
    else if (role == 3) initial = (d.strokeColor.alpha() == 0) ? Qt::white : d.strokeColor;

    const QColor chosen = QColorDialog::getColor(initial, this, QStringLiteral("Renk Seç"), QColorDialog::ShowAlphaChannel);
    if (!chosen.isValid()) return;

    if (role == 0) d.textColor = chosen;
    else if (role == 1) d.fillColor = chosen;
    else if (role == 2) d.fillColor2 = chosen;
    else if (role == 3) {
        d.strokeColor = chosen;
        if (d.strokeWidth < 1.0) d.strokeWidth = 2.0;
    }

    m_scene->updateElementWithUndo(d, QStringLiteral("Renk Değiştir"));
    onPrimarySelectionChanged(&item->elementData());
}

} // namespace OkulToren
