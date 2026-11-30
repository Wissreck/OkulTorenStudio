#include "ui/PetitionPanel.hpp"
#include "models/DocumentModels.hpp"

#include <QDate>
#include <QFileDialog>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QLabel>
#include <QMessageBox>
#include <QPainter>
#include <QPrintDialog>
#include <QPrinter>
#include <QPushButton>
#include <QScrollArea>
#include <QSplitter>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

// ============================================================================
// PetitionPreviewWidget
// ============================================================================

PetitionPreviewWidget::PetitionPreviewWidget(QWidget* parent)
    : QWidget(parent) {
    setMinimumSize(340, 460);
}

void PetitionPreviewWidget::setResolvedPetition(const PetitionTemplate& petition) {
    m_petition = petition;
    update();
}

void PetitionPreviewWidget::paintEvent(QPaintEvent* /*event*/) {
    QPainter p(this);
    p.setRenderHint(QPainter::Antialiasing, true);
    p.fillRect(rect(), palette().window().color().darker(108));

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

    // Subtle page shadow
    p.fillRect(pageRect.translated(5.0, 6.0), QColor(0, 0, 0, 65));
    PetitionStorage::paintFormalA4Petition(&p, pageRect, m_petition);
    p.setPen(QPen(QColor(148, 163, 184), 1.0));
    p.drawRect(pageRect);
}

// ============================================================================
// PetitionPanel
// ============================================================================

PetitionPanel::PetitionPanel(QWidget* parent)
    : QWidget(parent) {
    // Default current date for {{TARIH}}
    m_placeholderValues.insert(QStringLiteral("TARIH"), QDate::currentDate().toString(QStringLiteral("dd.MM.yyyy")));

    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(8, 8, 8, 8);
    root->setSpacing(8);

    // Top bar
    auto* topGroup = new QGroupBox(this);
    auto* topH = new QHBoxLayout(topGroup);
    topH->setContentsMargins(8, 6, 8, 6);

    auto* btnNew = new QPushButton(QStringLiteral("+ Yeni Dilekçe Taslağı"), topGroup);
    m_templateNameEdit = new QLineEdit(QStringLiteral("Görev / İzin Dilekçesi Taslağı"), topGroup);
    m_templateNameEdit->setPlaceholderText(QStringLiteral("Kaydedilecek taslak adı..."));
    auto* btnSaveNamed = new QPushButton(QStringLiteral("💾 Bu İsimle Taslaklara Kaydet"), topGroup);
    btnSaveNamed->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: 600; padding: 5px 12px;"));
    auto* btnDelSaved = new QPushButton(QStringLiteral("Taslağı Sil"), topGroup);

    auto* btnPdf = new QPushButton(QStringLiteral("📄 PDF Kaydet (A4)"), topGroup);
    btnPdf->setStyleSheet(QStringLiteral("background-color: #0284C7; color: white; font-weight: 600;"));
    auto* btnPrint = new QPushButton(QStringLiteral("🖨 Yazdır..."), topGroup);
    btnPrint->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-weight: 700; padding: 5px 14px;"));

    topH->addWidget(btnNew);
    topH->addWidget(new QLabel(QStringLiteral("Taslak Adı:"), topGroup));
    topH->addWidget(m_templateNameEdit, 1);
    topH->addWidget(btnSaveNamed);
    topH->addWidget(btnDelSaved);
    topH->addSpacing(12);
    topH->addWidget(btnPdf);
    topH->addWidget(btnPrint);
    root->addWidget(topGroup);

    // 3-Column Splitter: Saved Templates | Template Editor + Quick {{Tag}} Bar | Fill-In Form + A4 Preview
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    // Column 1: Saved Templates Library
    auto* leftGroup = new QGroupBox(QStringLiteral("Kayıtlı Dilekçe Taslaklarım"), split);
    leftGroup->setMinimumWidth(220);
    leftGroup->setMaximumWidth(270);
    auto* leftV = new QVBoxLayout(leftGroup);
    auto* leftHint = new QLabel(QStringLiteral("Kaydettiğiniz taslağa tıklayarak tekrar tekrar doldurup yazdırabilirsiniz:"), leftGroup);
    leftHint->setWordWrap(true);
    leftV->addWidget(leftHint);
    m_savedList = new QListWidget(leftGroup);
    leftV->addWidget(m_savedList, 1);

    // Column 2: Petition Template Structure Editor
    auto* editorGroup = new QGroupBox(QStringLiteral("Dilekçe Taslağı Metni ({{ALAN}} Yer Tutucuları Otomatik Algılanır)"), split);
    auto* edV = new QVBoxLayout(editorGroup);

    // Quick {{TAG}} insertion strip
    auto* tagRow = new QHBoxLayout();
    tagRow->addWidget(new QLabel(QStringLiteral("Hızlı Alan Ekle:"), editorGroup));
    const QStringList commonTags = {
        QStringLiteral("AD_SOYAD"), QStringLiteral("TC_NO"), QStringLiteral("TARIH"),
        QStringLiteral("OKUL_ADI"), QStringLiteral("KONU"), QStringLiteral("GOREV_UNVAN"),
        QStringLiteral("ACIKLAMA")
    };
    for (const QString& tag : commonTags) {
        auto* b = new QPushButton(QStringLiteral("{{%1}}").arg(tag), editorGroup);
        connect(b, &QPushButton::clicked, this, [this, tag]() { insertPlaceholderTag(tag); });
        tagRow->addWidget(b);
    }
    tagRow->addStretch(1);
    edV->addLayout(tagRow);

    auto* edForm = new QFormLayout();
    m_headerEdit = new QPlainTextEdit(editorGroup);
    m_headerEdit->setMaximumHeight(68);

    auto* subjDateRow = new QHBoxLayout();
    m_subjectEdit = new QLineEdit(editorGroup);
    m_dateEdit = new QLineEdit(editorGroup);
    subjDateRow->addWidget(m_subjectEdit, 2);
    subjDateRow->addWidget(new QLabel(QStringLiteral("Tarih:"), editorGroup));
    subjDateRow->addWidget(m_dateEdit, 1);

    m_bodyEdit = new QPlainTextEdit(editorGroup);
    m_bodyEdit->setMinimumHeight(140);

    auto* sigRow = new QHBoxLayout();
    m_signerNameEdit = new QLineEdit(editorGroup);
    m_signerTitleEdit = new QLineEdit(editorGroup);
    sigRow->addWidget(new QLabel(QStringLiteral("Ad Soyad:"), editorGroup));
    sigRow->addWidget(m_signerNameEdit, 1);
    sigRow->addWidget(new QLabel(QStringLiteral("Ünvan:"), editorGroup));
    sigRow->addWidget(m_signerTitleEdit, 1);

    m_footerEdit = new QPlainTextEdit(editorGroup);
    m_footerEdit->setMaximumHeight(68);

    auto* fontMarginRow = new QHBoxLayout();
    m_fontCombo = new QFontComboBox(editorGroup);
    m_fontSizeSpin = new QSpinBox(editorGroup);
    m_fontSizeSpin->setRange(9, 18);
    m_fontSizeSpin->setValue(12);
    m_fontSizeSpin->setSuffix(QStringLiteral(" pt"));
    m_marginSpin = new QDoubleSpinBox(editorGroup);
    m_marginSpin->setRange(12.0, 40.0);
    m_marginSpin->setValue(22.0);
    m_marginSpin->setSuffix(QStringLiteral(" mm"));
    fontMarginRow->addWidget(m_fontCombo, 1);
    fontMarginRow->addWidget(m_fontSizeSpin);
    fontMarginRow->addWidget(new QLabel(QStringLiteral("Kenar:"), editorGroup));
    fontMarginRow->addWidget(m_marginSpin);

    edForm->addRow(QStringLiteral("Makam Başlığı:"), m_headerEdit);
    edForm->addRow(QStringLiteral("Konu / Tarih:"), subjDateRow);
    edForm->addRow(QStringLiteral("Dilekçe Metni:"), m_bodyEdit);
    edForm->addRow(QStringLiteral("İmza Bloğu:"), sigRow);
    edForm->addRow(QStringLiteral("Adres / Ekler:"), m_footerEdit);
    edForm->addRow(QStringLiteral("Yazı Tipi:"), fontMarginRow);
    edV->addLayout(edForm, 1);

    // Column 3: Dynamic Placeholder Fill-in Form + Live A4 Preview
    auto* rightSplit = new QSplitter(Qt::Vertical, split);

    auto* fillGroup = new QGroupBox(QStringLiteral("Dilekçe Alanlarını Doldur (Yazdırmadan Önce)"), rightSplit);
    auto* fillV = new QVBoxLayout(fillGroup);
    auto* fillScroll = new QScrollArea(fillGroup);
    fillScroll->setWidgetResizable(true);
    fillScroll->setFrameShape(QFrame::NoFrame);
    m_dynamicFormContainer = new QWidget(fillScroll);
    m_dynamicFormLayout = new QFormLayout(m_dynamicFormContainer);
    fillScroll->setWidget(m_dynamicFormContainer);
    fillV->addWidget(fillScroll, 1);

    auto* previewGroup = new QGroupBox(QStringLiteral("Canlı Resmi A4 Dilekçe Önizlemesi"), rightSplit);
    auto* prevV = new QVBoxLayout(previewGroup);
    m_previewWidget = new PetitionPreviewWidget(previewGroup);
    prevV->addWidget(m_previewWidget, 1);

    rightSplit->setStretchFactor(0, 2);
    rightSplit->setStretchFactor(1, 3);

    split->setStretchFactor(0, 0);
    split->setStretchFactor(1, 2);
    split->setStretchFactor(2, 2);

    // Wire connections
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
    // Check if saving under a new name -> assign new ID if name differs from existing selected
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
        edit->setPlaceholderText(QStringLiteral("%1 değerini girin...").arg(key));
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
