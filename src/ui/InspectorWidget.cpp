#include "ui/InspectorWidget.hpp"

#include <QColorDialog>
#include <QFile>
#include <QFileDialog>
#include <QFormLayout>
#include <QFrame>
#include <QGridLayout>
#include <QHBoxLayout>
#include <QLabel>
#include <QMenu>
#include <QScrollArea>
#include <QVBoxLayout>
#include <algorithm>
#include <cmath>

namespace OkulToren {

namespace {

QLabel* makeSectionHeading(const QString& text, QWidget* parent) {
    auto* lbl = new QLabel(text, parent);
    lbl->setProperty("sectionTitle", true);
    return lbl;
}

QFrame* makeDivider(QWidget* parent) {
    auto* line = new QFrame(parent);
    line->setFrameShape(QFrame::HLine);
    line->setFixedHeight(1);
    line->setStyleSheet(QStringLiteral("background-color: rgba(128, 128, 128, 0.18); border: none;"));
    return line;
}

} // namespace

InspectorWidget::InspectorWidget(CanvasScene* scene, bool showAnimationSection, QWidget* parent)
    : QWidget(parent), m_scene(scene), m_showAnimations(showAnimationSection) {
    setMinimumWidth(268);

    auto* outerLayout = new QVBoxLayout(this);
    outerLayout->setContentsMargins(0, 0, 0, 0);

    auto* card = new QFrame(this);
    card->setProperty("card", true);
    auto* cardLayout = new QVBoxLayout(card);
    cardLayout->setContentsMargins(8, 8, 8, 8);
    cardLayout->setSpacing(6);

    m_tabs = new QTabWidget(card);
    m_tabs->setDocumentMode(true);
    cardLayout->addWidget(m_tabs, 1);
    outerLayout->addWidget(card);

    // =========================================================================
    // TAB 1: STİL (Seçili Öğe Metin/Renk + Sayfa Arka Planı)
    // =========================================================================
    auto* styleScroll = new QScrollArea(m_tabs);
    styleScroll->setWidgetResizable(true);
    styleScroll->setFrameShape(QFrame::NoFrame);

    auto* styleContent = new QWidget(styleScroll);
    auto* styleLayout = new QVBoxLayout(styleContent);
    styleLayout->setContentsMargins(6, 8, 6, 8);
    styleLayout->setSpacing(10);

    m_selectionHint = new QLabel(QStringLiteral("Bir öğeyi düzenlemek için tuvalden seçin."), styleContent);
    m_selectionHint->setProperty("muted", true);
    m_selectionHint->setWordWrap(true);
    styleLayout->addWidget(m_selectionHint);

    m_styleElementBox = new QWidget(styleContent);
    auto* elStyleLayout = new QVBoxLayout(m_styleElementBox);
    elStyleLayout->setContentsMargins(0, 0, 0, 0);
    elStyleLayout->setSpacing(8);

    // Metin
    elStyleLayout->addWidget(makeSectionHeading(QStringLiteral("METİN"), m_styleElementBox));

    m_txtContent = new QPlainTextEdit(m_styleElementBox);
    m_txtContent->setPlaceholderText(QStringLiteral("Seçili öğe metni..."));
    m_txtContent->setMaximumHeight(72);
    elStyleLayout->addWidget(m_txtContent);

    auto* fontRow = new QHBoxLayout();
    fontRow->setSpacing(6);
    m_fontCombo = new QFontComboBox(m_styleElementBox);
    m_spinFontSize = new QDoubleSpinBox(m_styleElementBox);
    m_spinFontSize->setRange(6.0, 300.0);
    m_spinFontSize->setDecimals(0);
    m_spinFontSize->setValue(28.0);
    m_spinFontSize->setFixedWidth(64);
    fontRow->addWidget(m_fontCombo, 1);
    fontRow->addWidget(m_spinFontSize);
    elStyleLayout->addLayout(fontRow);

    auto* flagsGrid = new QGridLayout();
    flagsGrid->setSpacing(4);
    m_chkBold = new QCheckBox(QStringLiteral("Kalın"), m_styleElementBox);
    m_chkItalic = new QCheckBox(QStringLiteral("İtalik"), m_styleElementBox);
    m_chkUnderline = new QCheckBox(QStringLiteral("Altı Çizili"), m_styleElementBox);
    m_chkShadow = new QCheckBox(QStringLiteral("Gölge"), m_styleElementBox);
    flagsGrid->addWidget(m_chkBold, 0, 0);
    flagsGrid->addWidget(m_chkItalic, 0, 1);
    flagsGrid->addWidget(m_chkUnderline, 1, 0);
    flagsGrid->addWidget(m_chkShadow, 1, 1);
    elStyleLayout->addLayout(flagsGrid);

    auto* alignColorRow = new QHBoxLayout();
    alignColorRow->setSpacing(6);
    m_comboAlign = new QComboBox(m_styleElementBox);
    m_comboAlign->addItems({QStringLiteral("Sola"), QStringLiteral("Ortala"), QStringLiteral("Sağa")});
    m_btnTextColor = new QPushButton(QStringLiteral("Yazı Rengi"), m_styleElementBox);
    alignColorRow->addWidget(m_comboAlign, 1);
    alignColorRow->addWidget(m_btnTextColor, 1);
    elStyleLayout->addLayout(alignColorRow);

    elStyleLayout->addWidget(makeDivider(m_styleElementBox));

    // Dolgu ve Kenarlık
    elStyleLayout->addWidget(makeSectionHeading(QStringLiteral("DOLGU VE KENARLIK"), m_styleElementBox));

    m_chkGradFill = new QCheckBox(QStringLiteral("Gradyan Dolgu"), m_styleElementBox);
    elStyleLayout->addWidget(m_chkGradFill);

    auto* fillBtns = new QHBoxLayout();
    fillBtns->setSpacing(6);
    m_btnFill1 = new QPushButton(QStringLiteral("Dolgu 1"), m_styleElementBox);
    m_btnFill2 = new QPushButton(QStringLiteral("Dolgu 2"), m_styleElementBox);
    fillBtns->addWidget(m_btnFill1);
    fillBtns->addWidget(m_btnFill2);
    elStyleLayout->addLayout(fillBtns);

    auto* strokeRow = new QHBoxLayout();
    strokeRow->setSpacing(6);
    m_btnStrokeColor = new QPushButton(QStringLiteral("Kenarlık"), m_styleElementBox);
    m_spinStrokeWidth = new QDoubleSpinBox(m_styleElementBox);
    m_spinStrokeWidth->setRange(0.0, 40.0);
    m_spinStrokeWidth->setDecimals(1);
    m_spinStrokeWidth->setSuffix(QStringLiteral(" px"));
    m_spinStrokeWidth->setFixedWidth(78);
    strokeRow->addWidget(m_btnStrokeColor, 1);
    strokeRow->addWidget(m_spinStrokeWidth);
    elStyleLayout->addLayout(strokeRow);

    auto* radiusRow = new QHBoxLayout();
    auto* lblRadius = new QLabel(QStringLiteral("Köşe Yuvarlama:"), m_styleElementBox);
    m_spinCornerRadius = new QDoubleSpinBox(m_styleElementBox);
    m_spinCornerRadius->setRange(0.0, 200.0);
    m_spinCornerRadius->setDecimals(0);
    m_spinCornerRadius->setSuffix(QStringLiteral(" px"));
    m_spinCornerRadius->setFixedWidth(78);
    radiusRow->addWidget(lblRadius, 1);
    radiusRow->addWidget(m_spinCornerRadius);
    elStyleLayout->addLayout(radiusRow);

    styleLayout->addWidget(m_styleElementBox);
    styleLayout->addWidget(makeDivider(styleContent));

    // Sayfa Arka Planı (her zaman erişilebilir)
    styleLayout->addWidget(makeSectionHeading(QStringLiteral("SAYFA ARKA PLANI"), styleContent));
    m_comboBgMode = new QComboBox(styleContent);
    m_comboBgMode->addItems({
        QStringLiteral("Düz Renk"),
        QStringLiteral("Doğrusal Gradyan"),
        QStringLiteral("Dairesel Gradyan"),
        QStringLiteral("Arka Plan Görseli")
    });
    styleLayout->addWidget(m_comboBgMode);

    auto* bgColorRow = new QHBoxLayout();
    bgColorRow->setSpacing(6);
    m_btnBg1 = new QPushButton(QStringLiteral("Renk 1"), styleContent);
    m_btnBg2 = new QPushButton(QStringLiteral("Renk 2"), styleContent);
    bgColorRow->addWidget(m_btnBg1);
    bgColorRow->addWidget(m_btnBg2);
    styleLayout->addLayout(bgColorRow);

    m_btnBgImage = new QPushButton(QStringLiteral("Arka Plan Görseli Seç..."), styleContent);
    styleLayout->addWidget(m_btnBgImage);

    // Hazır Renk & Gradyan Paleti
    auto* lblPal = new QLabel(QStringLiteral("HAZIR PALETLER"), styleContent);
    lblPal->setProperty("sectionTitle", true);
    styleLayout->addWidget(lblPal);

    auto* palGrid = new QGridLayout();
    palGrid->setSpacing(5);
    struct BgPreset {
        QString tip;
        BackgroundFillMode mode;
        QColor c1;
        QColor c2;
    };
    const QVector<BgPreset> presets = {
        {QStringLiteral("Saf Beyaz"), BackgroundFillMode::Solid, QColor("#FFFFFF"), QColor("#F8FAFC")},
        {QStringLiteral("Sıcak Krem"), BackgroundFillMode::Solid, QColor("#FAF6F0"), QColor("#F3ECE1")},
        {QStringLiteral("Gece Lacivert"), BackgroundFillMode::LinearGradient, QColor("#0F172A"), QColor("#1E3A8A")},
        {QStringLiteral("Kraliyet Mavi"), BackgroundFillMode::LinearGradient, QColor("#1D4ED8"), QColor("#0EA5E9")},
        {QStringLiteral("Zümrüt"), BackgroundFillMode::LinearGradient, QColor("#065F46"), QColor("#10B981")},
        {QStringLiteral("Mor Stüdyo"), BackgroundFillMode::LinearGradient, QColor("#4C1D95"), QColor("#7C3AED")},
        {QStringLiteral("Gün Batımı"), BackgroundFillMode::LinearGradient, QColor("#9A3412"), QColor("#F59E0B")},
        {QStringLiteral("Antrasit"), BackgroundFillMode::Solid, QColor("#18181B"), QColor("#27272A")}
    };
    for (int i = 0; i < presets.size(); ++i) {
        const auto& pr = presets[i];
        auto* sw = new QPushButton(styleContent);
        sw->setFixedHeight(24);
        sw->setToolTip(pr.tip);
        if (pr.mode == BackgroundFillMode::LinearGradient) {
            sw->setStyleSheet(QStringLiteral(
                "QPushButton { background: qlineargradient(x1:0,y1:0,x2:1,y2:1, stop:0 %1, stop:1 %2); "
                "border: 1px solid rgba(128,128,128,0.35); border-radius: 5px; padding: 0px; }")
                                  .arg(pr.c1.name(), pr.c2.name()));
        } else {
            sw->setStyleSheet(QStringLiteral(
                "QPushButton { background-color: %1; border: 1px solid rgba(128,128,128,0.35); "
                "border-radius: 5px; padding: 0px; }")
                                  .arg(pr.c1.name()));
        }
        connect(sw, &QPushButton::clicked, this, [this, pr]() {
            if (!m_scene) return;
            BackgroundStyle bg;
            bg.mode = pr.mode;
            bg.color1 = pr.c1;
            bg.color2 = pr.c2;
            bg.angleDeg = 135.0;
            m_scene->changeBackgroundWithUndo(bg);
            refreshLayerList();
        });
        palGrid->addWidget(sw, i / 4, i % 4);
    }
    styleLayout->addLayout(palGrid);

    auto* btnApplyAllBg = new QPushButton(QStringLiteral("Arka Planı Tüm Sayfalara Uygula"), styleContent);
    btnApplyAllBg->setProperty("variant", QStringLiteral("ghost"));
    connect(btnApplyAllBg, &QPushButton::clicked, this, [this]() {
        if (m_scene) emit applyBackgroundToAllRequested(m_scene->backgroundStyle());
    });
    styleLayout->addWidget(btnApplyAllBg);

    styleLayout->addStretch(1);
    styleScroll->setWidget(styleContent);
    m_tabs->addTab(styleScroll, QStringLiteral("Stil"));

    // =========================================================================
    // TAB 2: YERLEŞİM (Konum, Boyut, Tablo, Animasyon)
    // =========================================================================
    auto* layoutScroll = new QScrollArea(m_tabs);
    layoutScroll->setWidgetResizable(true);
    layoutScroll->setFrameShape(QFrame::NoFrame);

    auto* layoutContent = new QWidget(layoutScroll);
    auto* layoutVBox = new QVBoxLayout(layoutContent);
    layoutVBox->setContentsMargins(6, 8, 6, 8);
    layoutVBox->setSpacing(10);

    m_layoutElementBox = new QWidget(layoutContent);
    auto* geomVBox = new QVBoxLayout(m_layoutElementBox);
    geomVBox->setContentsMargins(0, 0, 0, 0);
    geomVBox->setSpacing(8);

    geomVBox->addWidget(makeSectionHeading(QStringLiteral("KONUM VE BOYUT"), m_layoutElementBox));

    auto makeCoordSpin = [&](double minV, double maxV) {
        auto* sp = new QDoubleSpinBox(m_layoutElementBox);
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

    m_spinOpacity = new QSpinBox(m_layoutElementBox);
    m_spinOpacity->setRange(5, 100);
    m_spinOpacity->setSuffix(QStringLiteral(" %"));
    m_spinOpacity->setValue(100);

    m_chkLocked = new QCheckBox(QStringLiteral("Öğeyi Kilitle"), m_layoutElementBox);

    auto* coordGrid = new QGridLayout();
    coordGrid->setSpacing(6);
    coordGrid->addWidget(new QLabel(QStringLiteral("X"), m_layoutElementBox), 0, 0);
    coordGrid->addWidget(m_spinX, 0, 1);
    coordGrid->addWidget(new QLabel(QStringLiteral("Y"), m_layoutElementBox), 0, 2);
    coordGrid->addWidget(m_spinY, 0, 3);
    coordGrid->addWidget(new QLabel(QStringLiteral("G"), m_layoutElementBox), 1, 0);
    coordGrid->addWidget(m_spinW, 1, 1);
    coordGrid->addWidget(new QLabel(QStringLiteral("Y"), m_layoutElementBox), 1, 2);
    coordGrid->addWidget(m_spinH, 1, 3);
    coordGrid->addWidget(new QLabel(QStringLiteral("Açı"), m_layoutElementBox), 2, 0);
    coordGrid->addWidget(m_spinRot, 2, 1);
    coordGrid->addWidget(new QLabel(QStringLiteral("Opak"), m_layoutElementBox), 2, 2);
    coordGrid->addWidget(m_spinOpacity, 2, 3);
    geomVBox->addLayout(coordGrid);
    geomVBox->addWidget(m_chkLocked);

    // Tablo Satır / Sütun
    m_tableBox = new QWidget(m_layoutElementBox);
    auto* tblVBox = new QVBoxLayout(m_tableBox);
    tblVBox->setContentsMargins(0, 4, 0, 0);
    tblVBox->setSpacing(6);
    tblVBox->addWidget(makeDivider(m_tableBox));
    tblVBox->addWidget(makeSectionHeading(QStringLiteral("TABLO"), m_tableBox));

    auto* tblGrid = new QGridLayout();
    tblGrid->setSpacing(6);
    m_btnAddRow = new QPushButton(QStringLiteral("+ Satır"), m_tableBox);
    m_btnDelRow = new QPushButton(QStringLiteral("- Satır"), m_tableBox);
    m_btnAddCol = new QPushButton(QStringLiteral("+ Sütun"), m_tableBox);
    m_btnDelCol = new QPushButton(QStringLiteral("- Sütun"), m_tableBox);
    tblGrid->addWidget(m_btnAddRow, 0, 0);
    tblGrid->addWidget(m_btnDelRow, 0, 1);
    tblGrid->addWidget(m_btnAddCol, 1, 0);
    tblGrid->addWidget(m_btnDelCol, 1, 1);
    tblVBox->addLayout(tblGrid);
    m_tableBox->setVisible(false);
    geomVBox->addWidget(m_tableBox);

    // Animasyon
    m_animBox = new QWidget(m_layoutElementBox);
    auto* animVBox = new QVBoxLayout(m_animBox);
    animVBox->setContentsMargins(0, 4, 0, 0);
    animVBox->setSpacing(6);
    animVBox->addWidget(makeDivider(m_animBox));
    animVBox->addWidget(makeSectionHeading(QStringLiteral("ANİMASYON"), m_animBox));

    auto* animForm = new QFormLayout();
    animForm->setSpacing(6);
    m_comboAnimType = new QComboBox(m_animBox);
    m_comboAnimType->addItems({
        QStringLiteral("Yok"),
        QStringLiteral("Anında Belirme"),
        QStringLiteral("Yumuşak Belirme"),
        QStringLiteral("Soldan Kayarak"),
        QStringLiteral("Alttan Yükselerek"),
        QStringLiteral("Büyüyerek")
    });
    m_comboAnimTrigger = new QComboBox(m_animBox);
    m_comboAnimTrigger->addItems({
        QStringLiteral("Tıklamayla"),
        QStringLiteral("Öncekiyle Birlikte"),
        QStringLiteral("Öncekinden Sonra")
    });
    m_spinAnimDuration = new QSpinBox(m_animBox);
    m_spinAnimDuration->setRange(100, 5000);
    m_spinAnimDuration->setSingleStep(100);
    m_spinAnimDuration->setSuffix(QStringLiteral(" ms"));
    m_spinAnimDuration->setValue(500);
    animForm->addRow(QStringLiteral("Efekt:"), m_comboAnimType);
    animForm->addRow(QStringLiteral("Başlat:"), m_comboAnimTrigger);
    animForm->addRow(QStringLiteral("Süre:"), m_spinAnimDuration);
    animVBox->addLayout(animForm);
    m_animBox->setVisible(m_showAnimations);
    geomVBox->addWidget(m_animBox);

    layoutVBox->addWidget(m_layoutElementBox);
    layoutVBox->addStretch(1);
    layoutScroll->setWidget(layoutContent);
    m_tabs->addTab(layoutScroll, QStringLiteral("Yerleşim"));

    // =========================================================================
    // TAB 3: KATMANLAR (Sağ Tık Menülü)
    // =========================================================================
    auto* layersPage = new QWidget(m_tabs);
    auto* layersLayout = new QVBoxLayout(layersPage);
    layersLayout->setContentsMargins(6, 8, 6, 8);
    layersLayout->setSpacing(8);

    layersLayout->addWidget(makeSectionHeading(QStringLiteral("SAYFA KATMANLARI"), layersPage));
    m_layerList = new QListWidget(layersPage);
    m_layerList->setContextMenuPolicy(Qt::CustomContextMenu);
    layersLayout->addWidget(m_layerList, 1);

    auto* zBtnRow = new QHBoxLayout();
    zBtnRow->setSpacing(6);
    auto* btnFront = new QPushButton(QStringLiteral("En Öne"), layersPage);
    auto* btnBack = new QPushButton(QStringLiteral("En Arkaya"), layersPage);
    auto* btnDel = new QPushButton(QStringLiteral("Sil"), layersPage);
    btnDel->setProperty("variant", QStringLiteral("danger"));
    zBtnRow->addWidget(btnFront);
    zBtnRow->addWidget(btnBack);
    zBtnRow->addWidget(btnDel);
    layersLayout->addLayout(zBtnRow);

    m_tabs->addTab(layersPage, QStringLiteral("Katmanlar"));

    // =========================================================================
    // SIGNALS
    // =========================================================================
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

    connect(m_layerList, &QListWidget::customContextMenuRequested, this, [this](const QPoint& pos) {
        if (!m_scene) return;
        QListWidgetItem* item = m_layerList->itemAt(pos);
        if (!item) return;
        const QString id = item->data(Qt::UserRole).toString();
        auto* ci = m_scene->findItemById(id);
        if (!ci) return;
        m_scene->clearSelection();
        ci->setSelected(true);

        QMenu menu(this);
        menu.addAction(QStringLiteral("En Öne Getir"), this, [this]() { m_scene->bringSelectedForward(true); });
        menu.addAction(QStringLiteral("Bir Öne Getir"), this, [this]() { m_scene->bringSelectedForward(false); });
        menu.addAction(QStringLiteral("Bir Arkaya Gönder"), this, [this]() { m_scene->sendSelectedBackward(false); });
        menu.addAction(QStringLiteral("En Arkaya Gönder"), this, [this]() { m_scene->sendSelectedBackward(true); });
        menu.addSeparator();
        menu.addAction(ci->elementData().locked ? QStringLiteral("Kilidi Aç") : QStringLiteral("Kilitle"),
                       m_scene, &CanvasScene::toggleLockSelectedWithUndo);
        menu.addAction(QStringLiteral("Çoğalt"), m_scene, &CanvasScene::duplicateSelectedWithUndo);
        menu.addSeparator();
        menu.addAction(QStringLiteral("Sil"), m_scene, &CanvasScene::deleteSelectedWithUndo);
        menu.exec(m_layerList->viewport()->mapToGlobal(pos));
    });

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
    const QColor display = (color.alpha() == 0) ? QColor(100, 116, 139) : color;
    const int luma = (display.red() * 299 + display.green() * 587 + display.blue() * 114) / 1000;
    const QString fg = (luma > 145) ? QStringLiteral("#0F172A") : QStringLiteral("#FFFFFF");
    btn->setStyleSheet(QStringLiteral(
        "QPushButton { background-color: %1; color: %2; font-weight: 600; "
        "border: 1px solid rgba(0, 0, 0, 0.16); border-radius: 6px; padding: 5px 8px; }")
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
        const QString label = QStringLiteral("%1  ·  %2%3")
                                  .arg(elementTypeDisplayName(el.type), title,
                                       el.locked ? QStringLiteral(" (Kilitli)") : QString());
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
    const bool hasSel = (elem != nullptr);
    m_selectionHint->setVisible(!hasSel);
    m_styleElementBox->setVisible(hasSel);
    m_layoutElementBox->setEnabled(hasSel);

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
    else if (role == 1) initial = (d.fillColor.alpha() == 0) ? QColor(37, 99, 235) : d.fillColor;
    else if (role == 2) initial = d.fillColor2;
    else if (role == 3) initial = (d.strokeColor.alpha() == 0) ? QColor(15, 23, 42) : d.strokeColor;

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
