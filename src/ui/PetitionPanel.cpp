#include "ui/PetitionPanel.hpp"
#include "models/DocumentModels.hpp"
#include "ui/ThemeManager.hpp"

#include <QDate>
#include <QFileDialog>
#include <QFrame>
#include <QHBoxLayout>
#include <QLabel>
#include <QMenu>
#include <QMessageBox>
#include <QPainter>
#include <QPrintDialog>
#include <QPrinter>
#include <QPushButton>
#include <QScrollArea>
#include <QSplitter>
#include <QToolButton>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

// ============================================================================
// PetitionPreviewWidget
// ============================================================================

PetitionPreviewWidget::PetitionPreviewWidget(QWidget* parent)
    : QWidget(parent) {
    setMinimumSize(320, 420);
}

void PetitionPreviewWidget::setResolvedPetition(const PetitionTemplate& petition) {
    m_petition = petition;
    update();
}

void PetitionPreviewWidget::paintEvent(QPaintEvent* /*event*/) {
    QPainter p(this);
    p.setRenderHint(QPainter::Antialiasing, true);
    p.fillRect(rect(), ThemeManager::canvasSurroundColor());

    const double pad = 16.0;
    const QRectF avail = QRectF(rect()).adjusted(pad, pad, -pad, -pad);
    const double aspect = 210.0 / 297.0; // Exact A4 Portrait
    double w = avail.width();
    double h = w / aspect;
    if (h > avail.height()) {
        h = avail.height();
        w = h * aspect;
    }
    const QRectF pageRect(avail.x() + (avail.width() - w) * 0.5,
                          avail.y() + (avail.height() - h) * 0.5,
                          w, h);

    // Soft shadow
    p.fillRect(pageRect.translated(0.0, 6.0).adjusted(-2.0, 0.0, 2.0, 2.0), QColor(0, 0, 0, 32));
    PetitionStorage::paintFormalA4Petition(&p, pageRect, m_petition);
    p.setPen(QPen(QColor(148, 163, 184, 150), 1.0));
    p.drawRect(pageRect);
}

// ============================================================================
// PetitionPanel
// ============================================================================

PetitionPanel::PetitionPanel(QWidget* parent)
    : QWidget(parent) {
    m_placeholderValues.insert(QStringLiteral("TARIH"), QDate::currentDate().toString(QStringLiteral("dd.MM.yyyy")));

    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // 1. Sade Tek Satır Üst Araç Çubuğu
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topH = new QHBoxLayout(topBar);
    topH->setContentsMargins(10, 7, 10, 7);
    topH->setSpacing(6);

    auto* btnNew = new QPushButton(QStringLiteral("+ Yeni"), topBar);
    auto* lblName = new QLabel(QStringLiteral("Taslak:"), topBar);
    lblName->setProperty("muted", true);
    m_templateNameEdit = new QLineEdit(QStringLiteral("Görev / İzin Dilekçesi Taslağı"), topBar);
    m_templateNameEdit->setPlaceholderText(QStringLiteral("Kaydedilecek taslak adı..."));

    auto* btnSaveNamed = new QPushButton(QStringLiteral("Taslağı Kaydet"), topBar);
    btnSaveNamed->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelSaved = new QPushButton(QStringLiteral("Sil"), topBar);
    btnDelSaved->setProperty("variant", QStringLiteral("danger"));

    auto* btnPdf = new QPushButton(QStringLiteral("PDF Kaydet"), topBar);
    auto* btnPrint = new QPushButton(QStringLiteral("Yazdır"), topBar);
    btnPrint->setProperty("variant", QStringLiteral("success"));

    topH->addWidget(btnNew);
    topH->addSpacing(4);
    topH->addWidget(lblName);
    topH->addWidget(m_templateNameEdit, 1);
    topH->addWidget(btnSaveNamed);
    topH->addWidget(btnDelSaved);
    topH->addSpacing(10);
    topH->addWidget(btnPdf);
    topH->addWidget(btnPrint);
    root->addWidget(topBar);

    // 2. 3 Sütunlu Kart Düzeni: Kayıtlı Taslaklar | Taslak Editörü | Doldur + A4 Önizleme
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    // Sütun 1: Kayıtlı Taslaklarım
    auto* leftCard = new QFrame(split);
    leftCard->setProperty("card", true);
    leftCard->setMinimumWidth(205);
    leftCard->setMaximumWidth(255);
    auto* leftV = new QVBoxLayout(leftCard);
    leftV->setContentsMargins(10, 10, 10, 10);
    leftV->setSpacing(6);

    auto* lblSaved = new QLabel(QStringLiteral("KAYITLI TASLAKLAR"), leftCard);
    lblSaved->setProperty("sectionTitle", true);
    auto* leftHint = new QLabel(QStringLiteral("Tekrar kullanmak için bir taslak seçin."), leftCard);
    leftHint->setProperty("muted", true);
    leftHint->setWordWrap(true);
    m_savedList = new QListWidget(leftCard);
    leftV->addWidget(lblSaved);
    leftV->addWidget(leftHint);
    leftV->addWidget(m_savedList, 1);

    // Sütun 2: Dilekçe Taslak Editörü
    auto* editorCard = new QFrame(split);
    editorCard->setProperty("card", true);
    auto* edV = new QVBoxLayout(editorCard);
    edV->setContentsMargins(12, 10, 12, 10);
    edV->setSpacing(8);

    auto* edHdr = new QHBoxLayout();
    auto* lblEd = new QLabel(QStringLiteral("DİLEKÇE METNİ"), editorCard);
    lblEd->setProperty("sectionTitle", true);

    auto* btnInsertTag = new QToolButton(editorCard);
    btnInsertTag->setText(QStringLiteral("+ Alan Ekle ▾"));
    btnInsertTag->setPopupMode(QToolButton::InstantPopup);
    auto* tagMenu = new QMenu(btnInsertTag);
    const QStringList commonTags = {
        QStringLiteral("AD_SOYAD"), QStringLiteral("TC_NO"), QStringLiteral("TARIH"),
        QStringLiteral("OKUL_ADI"), QStringLiteral("KONU"), QStringLiteral("GOREV_UNVAN"),
        QStringLiteral("ACIKLAMA")
    };
    for (const QString& tag : commonTags) {
        tagMenu->addAction(QStringLiteral("{{%1}}").arg(tag), this, [this, tag]() {
            insertPlaceholderTag(tag);
        });
    }
    btnInsertTag->setMenu(tagMenu);

    edHdr->addWidget(lblEd);
    edHdr->addStretch(1);
    edHdr->addWidget(btnInsertTag);
    edV->addLayout(edHdr);

    auto* edForm = new QFormLayout();
    edForm->setSpacing(6);

    m_headerEdit = new QPlainTextEdit(editorCard);
    m_headerEdit->setMaximumHeight(64);

    auto* subjDateRow = new QHBoxLayout();
    subjDateRow->setSpacing(6);
    m_subjectEdit = new QLineEdit(editorCard);
    m_dateEdit = new QLineEdit(editorCard);
    m_dateEdit->setMaximumWidth(120);
    subjDateRow->addWidget(m_subjectEdit, 1);
    subjDateRow->addWidget(new QLabel(QStringLiteral("Tarih:"), editorCard));
    subjDateRow->addWidget(m_dateEdit);

    m_bodyEdit = new QPlainTextEdit(editorCard);
    m_bodyEdit->setMinimumHeight(140);

    auto* sigRow = new QHBoxLayout();
    sigRow->setSpacing(6);
    m_signerNameEdit = new QLineEdit(editorCard);
    m_signerNameEdit->setPlaceholderText(QStringLiteral("Ad Soyad"));
    m_signerTitleEdit = new QLineEdit(editorCard);
    m_signerTitleEdit->setPlaceholderText(QStringLiteral("Ünvan"));
    sigRow->addWidget(m_signerNameEdit, 1);
    sigRow->addWidget(m_signerTitleEdit, 1);

    m_footerEdit = new QPlainTextEdit(editorCard);
    m_footerEdit->setMaximumHeight(62);

    auto* fontMarginRow = new QHBoxLayout();
    fontMarginRow->setSpacing(6);
    m_fontCombo = new QFontComboBox(editorCard);
    m_fontSizeSpin = new QSpinBox(editorCard);
    m_fontSizeSpin->setRange(9, 18);
    m_fontSizeSpin->setValue(12);
    m_fontSizeSpin->setSuffix(QStringLiteral(" pt"));
    m_marginSpin = new QDoubleSpinBox(editorCard);
    m_marginSpin->setRange(12.0, 40.0);
    m_marginSpin->setValue(22.0);
    m_marginSpin->setSuffix(QStringLiteral(" mm"));
    fontMarginRow->addWidget(m_fontCombo, 1);
    fontMarginRow->addWidget(m_fontSizeSpin);
    fontMarginRow->addWidget(m_marginSpin);

    edForm->addRow(QStringLiteral("Makam:"), m_headerEdit);
    edForm->addRow(QStringLiteral("Konu:"), subjDateRow);
    edForm->addRow(QStringLiteral("Metin:"), m_bodyEdit);
    edForm->addRow(QStringLiteral("İmza:"), sigRow);
    edForm->addRow(QStringLiteral("Ek / Adres:"), m_footerEdit);
    edForm->addRow(QStringLiteral("Biçim:"), fontMarginRow);
    edV->addLayout(edForm, 1);

    // Sütun 3: Alanları Doldur + Canlı A4 Önizleme
    auto* rightSplit = new QSplitter(Qt::Vertical, split);

    auto* fillCard = new QFrame(rightSplit);
    fillCard->setProperty("card", true);
    fillCard->setMinimumHeight(185);
    auto* fillV = new QVBoxLayout(fillCard);
    fillV->setContentsMargins(10, 10, 10, 10);
    fillV->setSpacing(6);
    auto* lblFill = new QLabel(QStringLiteral("ALANLARI DOLDUR"), fillCard);
    lblFill->setProperty("sectionTitle", true);
    fillV->addWidget(lblFill);

    auto* fillScroll = new QScrollArea(fillCard);
    fillScroll->setWidgetResizable(true);
    fillScroll->setFrameShape(QFrame::NoFrame);
    m_dynamicFormContainer = new QWidget(fillScroll);
    m_dynamicFormLayout = new QFormLayout(m_dynamicFormContainer);
    m_dynamicFormLayout->setContentsMargins(2, 2, 2, 2);
    m_dynamicFormLayout->setSpacing(6);
    fillScroll->setWidget(m_dynamicFormContainer);
    fillV->addWidget(fillScroll, 1);

    auto* previewCard = new QFrame(rightSplit);
    previewCard->setProperty("card", true);
    auto* prevV = new QVBoxLayout(previewCard);
    prevV->setContentsMargins(8, 8, 8, 8);
    prevV->setSpacing(6);
    auto* lblPrev = new QLabel(QStringLiteral("CANLI A4 ÖNİZLEME"), previewCard);
    lblPrev->setProperty("sectionTitle", true);
    m_previewWidget = new PetitionPreviewWidget(previewCard);
    prevV->addWidget(lblPrev);
    prevV->addWidget(m_previewWidget, 1);

    rightSplit->setStretchFactor(0, 2);
    rightSplit->setStretchFactor(1, 3);
    rightSplit->setSizes({250, 520});

    split->setStretchFactor(0, 0);
    split->setStretchFactor(1, 2);
    split->setStretchFactor(2, 2);

    // =========================================================================
    // BAĞLANTILAR
    // =========================================================================
    connect(btnNew, &QPushButton::clicked, this, &PetitionPanel::createNewBlankTemplate);
    connect(btnSaveNamed, &QPushButton::clicked, this, &PetitionPanel::saveCurrentTemplateWithName);
    connect(btnDelSaved, &QPushButton::clicked, this, &PetitionPanel::deleteSelectedSavedTemplate);
    connect(m_savedList, &QListWidget::currentRowChanged, this, &PetitionPanel::onSavedTemplateSelected);

    connect(m_templateNameEdit, &QLineEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_headerEdit, &QPlainTextEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_subjectEdit, &QLineEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_dateEdit, &QLineEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_bodyEdit, &QPlainTextEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_signerNameEdit, &QLineEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_signerTitleEdit, &QLineEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_footerEdit, &QPlainTextEdit::textChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_fontCombo, &QFontComboBox::currentFontChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_fontSizeSpin, &QSpinBox::valueChanged, this, &PetitionPanel::onTemplateFieldsEdited);
    connect(m_marginSpin, &QDoubleSpinBox::valueChanged, this, &PetitionPanel::onTemplateFieldsEdited);

    connect(btnPdf, &QPushButton::clicked, this, &PetitionPanel::exportPdfDialog);
    connect(btnPrint, &QPushButton::clicked, this, &PetitionPanel::printPetitionDialog);

    reloadSavedTemplatesList();
    if (!m_savedTemplates.isEmpty()) {
        m_savedList->setCurrentRow(0);
    } else {
        createNewBlankTemplate();
    }
}

void PetitionPanel::reloadSavedTemplatesList() {
    m_updatingUi = true;
    m_savedTemplates = PetitionStorage::loadAllTemplates();
    m_savedList->clear();
    for (const auto& tpl : m_savedTemplates) {
        m_savedList->addItem(tpl.templateName);
    }
    m_updatingUi = false;
}

void PetitionPanel::loadTemplateIntoEditors(const PetitionTemplate& tpl) {
    m_updatingUi = true;
    m_activeTemplate = tpl;
    m_templateNameEdit->setText(tpl.templateName);
    m_headerEdit->setPlainText(tpl.authorityHeader);
    m_subjectEdit->setText(tpl.subjectLine);
    m_dateEdit->setText(tpl.dateText);
    m_bodyEdit->setPlainText(tpl.bodyText);
    m_signerNameEdit->setText(tpl.petitionerName);
    m_signerTitleEdit->setText(tpl.petitionerTitle);
    m_footerEdit->setPlainText(tpl.footerAttachmentAndAddress);
    m_fontCombo->setCurrentFont(QFont(tpl.fontFamily));
    m_fontSizeSpin->setValue(tpl.fontSizePt);
    m_marginSpin->setValue(tpl.marginMm);
    m_updatingUi = false;

    rebuildDynamicPlaceholdersForm();
    refreshLivePreview();
}

void PetitionPanel::onSavedTemplateSelected(int row) {
    if (m_updatingUi || row < 0 || row >= m_savedTemplates.size()) return;
    loadTemplateIntoEditors(m_savedTemplates[row]);
}

void PetitionPanel::createNewBlankTemplate() {
    PetitionTemplate blank;
    blank.id = CanvasElementData::createId();
    blank.templateName = QStringLiteral("Yeni Dilekçe Taslağı");
    loadTemplateIntoEditors(blank);
}

void PetitionPanel::saveCurrentTemplateWithName() {
    onTemplateFieldsEdited();
    if (m_activeTemplate.templateName.trimmed().isEmpty()) {
        m_activeTemplate.templateName = QStringLiteral("Adsız Dilekçe");
    }
    bool foundExistingName = false;
    for (const auto& existing : m_savedTemplates) {
        if (existing.templateName.compare(m_activeTemplate.templateName, Qt::CaseInsensitive) == 0) {
            m_activeTemplate.id = existing.id;
            foundExistingName = true;
            break;
        }
    }
    if (!foundExistingName || m_activeTemplate.id.isEmpty()) {
        m_activeTemplate.id = CanvasElementData::createId();
    }

    QString err;
    if (!PetitionStorage::saveTemplate(m_activeTemplate, QString(), &err)) {
        QMessageBox::warning(this, QStringLiteral("Kaydetme Hatası"), err);
        return;
    }

    reloadSavedTemplatesList();
    for (int i = 0; i < m_savedTemplates.size(); ++i) {
        if (m_savedTemplates[i].id == m_activeTemplate.id) {
            m_savedList->setCurrentRow(i);
            break;
        }
    }
}

void PetitionPanel::deleteSelectedSavedTemplate() {
    const int row = m_savedList->currentRow();
    if (row < 0 || row >= m_savedTemplates.size()) return;
    const QString id = m_savedTemplates[row].id;
    PetitionStorage::deleteTemplate(id);
    reloadSavedTemplatesList();
    if (!m_savedTemplates.isEmpty()) {
        m_savedList->setCurrentRow(0);
    } else {
        createNewBlankTemplate();
    }
}

void PetitionPanel::onTemplateFieldsEdited() {
    if (m_updatingUi) return;
    m_activeTemplate.templateName = m_templateNameEdit->text().trimmed();
    m_activeTemplate.authorityHeader = m_headerEdit->toPlainText();
    m_activeTemplate.subjectLine = m_subjectEdit->text();
    m_activeTemplate.dateText = m_dateEdit->text();
    m_activeTemplate.bodyText = m_bodyEdit->toPlainText();
    m_activeTemplate.petitionerName = m_signerNameEdit->text();
    m_activeTemplate.petitionerTitle = m_signerTitleEdit->text();
    m_activeTemplate.footerAttachmentAndAddress = m_footerEdit->toPlainText();
    m_activeTemplate.fontFamily = m_fontCombo->currentFont().family();
    m_activeTemplate.fontSizePt = m_fontSizeSpin->value();
    m_activeTemplate.marginMm = m_marginSpin->value();

    rebuildDynamicPlaceholdersForm();
    refreshLivePreview();
}

void PetitionPanel::rebuildDynamicPlaceholdersForm() {
    const QStringList keys = m_activeTemplate.extractPlaceholders();

    while (m_dynamicFormLayout->rowCount() > 0) {
        m_dynamicFormLayout->removeRow(0);
    }

    for (const QString& key : keys) {
        auto* edit = new QLineEdit(m_placeholderValues.value(key), m_dynamicFormContainer);
        edit->setPlaceholderText(QStringLiteral("%1...").arg(key));
        connect(edit, &QLineEdit::textChanged, this, [this, key](const QString& val) {
            m_placeholderValues.insert(key, val);
            refreshLivePreview();
        });
        m_dynamicFormLayout->addRow(QStringLiteral("%1:").arg(key), edit);
    }
}

PetitionTemplate PetitionPanel::currentResolvedPetition() const {
    return m_activeTemplate.resolvedWith(m_placeholderValues);
}

void PetitionPanel::refreshLivePreview() {
    if (m_previewWidget) {
        m_previewWidget->setResolvedPetition(currentResolvedPetition());
    }
}

void PetitionPanel::insertPlaceholderTag(const QString& tagName) {
    const QString token = QStringLiteral("{{%1}}").arg(tagName);
    if (m_headerEdit->hasFocus()) {
        m_headerEdit->insertPlainText(token);
    } else if (m_footerEdit->hasFocus()) {
        m_footerEdit->insertPlainText(token);
    } else {
        m_bodyEdit->insertPlainText(token);
        m_bodyEdit->setFocus();
    }
}

void PetitionPanel::exportPdfDialog() {
    QString defaultName = m_activeTemplate.templateName.trimmed();
    if (defaultName.isEmpty()) defaultName = QStringLiteral("Dilekce");
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Dilekçeyi PDF Olarak Kaydet"),
        defaultName + QStringLiteral(".pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QString err;
    if (!PetitionStorage::exportPetitionToPdf(currentResolvedPetition(), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    } else {
        QMessageBox::information(this, QStringLiteral("PDF Hazır"),
                                 QStringLiteral("Resmi A4 dilekçe PDF olarak kaydedildi:\n") + path);
    }
}

void PetitionPanel::printPetitionDialog() {
    QPrinter printer(QPrinter::HighResolution);
    printer.setPageOrientation(QPageLayout::Portrait);
    QPrintDialog dlg(&printer, this);
    dlg.setWindowTitle(QStringLiteral("Dilekçeyi Yazdır"));
    if (dlg.exec() == QDialog::Accepted) {
        QPainter painter(&printer);
        if (painter.isActive()) {
            PetitionStorage::paintFormalA4Petition(
                &painter,
                QRectF(0, 0, printer.width(), printer.height()),
                currentResolvedPetition());
        }
    }
}

} // namespace OkulToren
