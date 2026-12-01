#include "ui/DutyRosterPanel.hpp"
#include "models/DocumentModels.hpp"

#include <QFileDialog>
#include <QFrame>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QMenu>
#include <QMessageBox>
#include <QPageLayout>
#include <QPageSize>
#include <QPainter>
#include <QPdfWriter>
#include <QPrintDialog>
#include <QPrinter>
#include <QPushButton>
#include <QSplitter>
#include <QTabWidget>
#include <QToolButton>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

DutyRosterPanel::DutyRosterPanel(QWidget* parent)
    : QWidget(parent) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // 1. Sade Tek Satır Üst Bar
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLay = new QHBoxLayout(topBar);
    topLay->setContentsMargins(10, 7, 10, 7);
    topLay->setSpacing(8);

    m_titleEdit = new QLineEdit(QStringLiteral("Okul Haftalık Nöbet Çizelgesi"), topBar);
    m_titleEdit->setMinimumWidth(200);
    m_titleEdit->setMaximumWidth(270);

    m_daysCombo = new QComboBox(topBar);
    m_daysCombo->addItem(QStringLiteral("5 Gün (Pzt - Cum)"), 5);
    m_daysCombo->addItem(QStringLiteral("6 Gün (Pzt - Cmt)"), 6);

    auto* btnSolve = new QPushButton(QStringLiteral("⚡ Nöbet Dağıt"), topBar);
    btnSolve->setProperty("variant", QStringLiteral("success"));

    m_statusLabel = new QLabel(QStringLiteral("Hazır"), topBar);
    m_statusLabel->setProperty("muted", true);

    auto* btnPdf = new QPushButton(QStringLiteral("PDF Kaydet"), topBar);
    btnPdf->setProperty("variant", QStringLiteral("primary"));

    auto* btnFile = new QToolButton(topBar);
    btnFile->setText(QStringLiteral("Dosya ve Çıktı ▾"));
    btnFile->setPopupMode(QToolButton::InstantPopup);
    auto* fileMenu = new QMenu(btnFile);
    fileMenu->addAction(QStringLiteral("Nöbet Planı Aç (.nobet)"), this, &DutyRosterPanel::openProjectDialog);
    fileMenu->addAction(QStringLiteral("Nöbet Planını Kaydet (.nobet)"), this, &DutyRosterPanel::saveProjectDialog);
    fileMenu->addSeparator();
    fileMenu->addAction(QStringLiteral("PDF Olarak Kaydet (A4)"), this, &DutyRosterPanel::exportPdfDialog);
    fileMenu->addAction(QStringLiteral("Yazdır..."), this, &DutyRosterPanel::printRosterDialog);
    btnFile->setMenu(fileMenu);

    topLay->addWidget(m_titleEdit);
    topLay->addWidget(m_daysCombo);
    topLay->addWidget(btnSolve);
    topLay->addWidget(m_statusLabel, 1);
    topLay->addWidget(btnPdf);
    topLay->addWidget(btnFile);
    root->addWidget(topBar);

    // 2. Ana Bölücü: Sol Nöbet Yerleri & Öğretmenler | Sağ Haftalık Nöbet Matrisi
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    auto* leftCard = new QFrame(split);
    leftCard->setProperty("card", true);
    leftCard->setMinimumWidth(385);
    auto* leftLay = new QVBoxLayout(leftCard);
    leftLay->setContentsMargins(8, 8, 8, 8);

    auto* setupTabs = new QTabWidget(leftCard);
    setupTabs->setDocumentMode(true);
    leftLay->addWidget(setupTabs, 1);

    // Sekme 1: Nöbet Yerleri
    auto* locPage = new QWidget(setupTabs);
    auto* locV = new QVBoxLayout(locPage);
    locV->setContentsMargins(6, 10, 6, 6);
    locV->setSpacing(8);

    auto* lblLoc = new QLabel(QStringLiteral("NÖBET YERLERİ"), locPage);
    lblLoc->setProperty("sectionTitle", true);
    locV->addWidget(lblLoc);

    auto* locRow = new QHBoxLayout();
    locRow->setSpacing(6);
    m_locNameEdit = new QLineEdit(locPage);
    m_locNameEdit->setPlaceholderText(QStringLiteral("Örn: Bahçe, 3. Kat, Kantin..."));
    auto* btnAddLoc = new QPushButton(QStringLiteral("+ Ekle"), locPage);
    btnAddLoc->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelLoc = new QPushButton(QStringLiteral("Sil"), locPage);
    btnDelLoc->setProperty("variant", QStringLiteral("danger"));
    locRow->addWidget(m_locNameEdit, 1);
    locRow->addWidget(btnAddLoc);
    locRow->addWidget(btnDelLoc);
    locV->addLayout(locRow);

    m_locList = new QListWidget(locPage);
    locV->addWidget(m_locList, 1);
    setupTabs->addTab(locPage, QStringLiteral("1. Nöbet Yerleri"));

    // Sekme 2: Öğretmenler ve Kapalı Günler
    auto* tchPage = new QWidget(setupTabs);
    auto* tchV = new QVBoxLayout(tchPage);
    tchV->setContentsMargins(6, 10, 6, 6);
    tchV->setSpacing(8);

    auto* lblTch = new QLabel(QStringLiteral("ÖĞRETMENLER"), tchPage);
    lblTch->setProperty("sectionTitle", true);
    tchV->addWidget(lblTch);

    auto* tchRow = new QHBoxLayout();
    tchRow->setSpacing(5);
    m_tchNameEdit = new QLineEdit(tchPage);
    m_tchNameEdit->setPlaceholderText(QStringLiteral("Ad Soyad"));
    m_tchBranchEdit = new QLineEdit(tchPage);
    m_tchBranchEdit->setPlaceholderText(QStringLiteral("Branş"));
    auto* btnAddTch = new QPushButton(QStringLiteral("+ Ekle"), tchPage);
    btnAddTch->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelTch = new QPushButton(QStringLiteral("Sil"), tchPage);
    btnDelTch->setProperty("variant", QStringLiteral("danger"));
    tchRow->addWidget(m_tchNameEdit, 1);
    tchRow->addWidget(m_tchBranchEdit, 1);
    tchRow->addWidget(btnAddTch);
    tchRow->addWidget(btnDelTch);
    tchV->addLayout(tchRow);

    m_tchList = new QListWidget(tchPage);
    tchV->addWidget(m_tchList, 1);

    auto* lblCons = new QLabel(QStringLiteral("SEÇİLİ ÖĞRETMENİN KISITLARI (NÖBET YAZILMAYACAK GÜNLER)"), tchPage);
    lblCons->setProperty("sectionTitle", true);
    tchV->addWidget(lblCons);

    auto* quotaRow = new QHBoxLayout();
    m_weeklyDutySpin = new QSpinBox(tchPage);
    m_weeklyDutySpin->setRange(1, 5);
    m_weeklyDutySpin->setValue(1);
    m_weeklyDutySpin->setSuffix(QStringLiteral(" Nöbet/Hafta"));
    quotaRow->addWidget(new QLabel(QStringLiteral("Haftalık Nöbet:"), tchPage));
    quotaRow->addWidget(m_weeklyDutySpin);
    quotaRow->addStretch(1);
    tchV->addLayout(quotaRow);

    auto* closedDaysRow = new QHBoxLayout();
    closedDaysRow->setSpacing(8);
    const QStringList dLabels = {
        QStringLiteral("Pzt"), QStringLiteral("Sal"), QStringLiteral("Çar"),
        QStringLiteral("Per"), QStringLiteral("Cum"), QStringLiteral("Cmt")
    };
    for (int i = 0; i < 6; ++i) {
        m_closedDayChecks[static_cast<size_t>(i)] = new QCheckBox(dLabels[i], tchPage);
        closedDaysRow->addWidget(m_closedDayChecks[static_cast<size_t>(i)]);
        connect(m_closedDayChecks[static_cast<size_t>(i)], &QCheckBox::toggled,
                this, &DutyRosterPanel::syncSelectedTeacherConstraints);
    }
    tchV->addLayout(closedDaysRow);
    setupTabs->addTab(tchPage, QStringLiteral("2. Öğretmenler"));

    // Sağ Kart: Haftalık Nöbet Çizelgesi Tablosu
    auto* rightCard = new QFrame(split);
    rightCard->setProperty("card", true);
    auto* rightV = new QVBoxLayout(rightCard);
    rightV->setContentsMargins(12, 10, 12, 12);
    rightV->setSpacing(8);

    auto* lblGrid = new QLabel(QStringLiteral("HAFTALIK NÖBET ÇİZELGESİ"), rightCard);
    lblGrid->setProperty("sectionTitle", true);
    rightV->addWidget(lblGrid);

    m_rosterGrid = new QTableWidget(0, 0, rightCard);
    m_rosterGrid->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_rosterGrid->horizontalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    m_rosterGrid->verticalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    rightV->addWidget(m_rosterGrid, 1);

    split->setStretchFactor(0, 2);
    split->setStretchFactor(1, 3);

    // Bağlantılar
    connect(m_titleEdit, &QLineEdit::editingFinished, this, [this]() {
        m_data.schoolTitle = m_titleEdit->text().trimmed();
    });
    connect(m_daysCombo, &QComboBox::currentIndexChanged, this, [this]() {
        if (m_updatingUi) return;
        m_data.numDays = m_daysCombo->currentData().toInt();
        refreshRosterGrid();
    });
    connect(btnSolve, &QPushButton::clicked, this, &DutyRosterPanel::runDutySolver);
    connect(btnPdf, &QPushButton::clicked, this, &DutyRosterPanel::exportPdfDialog);
    connect(btnAddLoc, &QPushButton::clicked, this, &DutyRosterPanel::addLocation);
    connect(btnDelLoc, &QPushButton::clicked, this, &DutyRosterPanel::removeSelectedLocation);
    connect(btnAddTch, &QPushButton::clicked, this, &DutyRosterPanel::addTeacher);
    connect(btnDelTch, &QPushButton::clicked, this, &DutyRosterPanel::removeSelectedTeacher);
    connect(m_tchList, &QListWidget::currentRowChanged, this, &DutyRosterPanel::onTeacherSelected);
    connect(m_weeklyDutySpin, &QSpinBox::valueChanged, this, &DutyRosterPanel::syncSelectedTeacherConstraints);

    populateSampleSchoolIfEmpty();
    setDataset(m_data);
    runDutySolver();
}

void DutyRosterPanel::populateSampleSchoolIfEmpty() {
    m_data.schoolTitle = QStringLiteral("Okul Haftalık Nöbet Çizelgesi");
    m_data.numDays = 5;

    const QStringList locs = {
        QStringLiteral("Bahçe"), QStringLiteral("Zemin Kat"),
        QStringLiteral("1. Kat"), QStringLiteral("2. Kat")
    };
    for (const QString& name : locs) {
        m_data.locations.append({CanvasElementData::createId(), name});
    }

    struct SampleT { QString name; QString branch; int closedDay; };
    const QVector<SampleT> samples = {
        {QStringLiteral("Ahmet Yılmaz"), QStringLiteral("Matematik"), 4},
        {QStringLiteral("Ayşe Kaya"), QStringLiteral("Edebiyat"), -1},
        {QStringLiteral("Mehmet Demir"), QStringLiteral("Fizik"), 0},
        {QStringLiteral("Zeynep Çelik"), QStringLiteral("Kimya"), -1},
        {QStringLiteral("Mustafa Şahin"), QStringLiteral("Tarih"), -1},
        {QStringLiteral("Elif Yıldız"), QStringLiteral("İngilizce"), 2},
        {QStringLiteral("Burak Özkan"), QStringLiteral("Beden Eğitimi"), -1},
        {QStringLiteral("Fatma Arslan"), QStringLiteral("Biyoloji"), -1},
        {QStringLiteral("Emre Koç"), QStringLiteral("Coğrafya"), -1},
        {QStringLiteral("Merve Aydın"), QStringLiteral("Felsefe"), -1},
        {QStringLiteral("Yusuf Polat"), QStringLiteral("Bilişim"), -1},
        {QStringLiteral("Selin Aksoy"), QStringLiteral("Müzik"), -1}
    };
    for (const auto& s : samples) {
        DutyTeacherSpec t;
        t.id = CanvasElementData::createId();
        t.name = s.name;
        t.branch = s.branch;
        t.weeklyDuties = 2;
        if (s.closedDay >= 0 && s.closedDay < 6) {
            t.closedDays[static_cast<size_t>(s.closedDay)] = true;
        }
        m_data.teachers.append(t);
    }
}

void DutyRosterPanel::setDataset(const DutyRosterDataset& data) {
    m_updatingUi = true;
    m_data = data;
    m_titleEdit->setText(m_data.schoolTitle);
    m_daysCombo->setCurrentIndex(m_data.numDays == 6 ? 1 : 0);
    m_updatingUi = false;

    rebuildLocationsList();
    rebuildTeachersList();
    refreshRosterGrid();
}

void DutyRosterPanel::rebuildLocationsList() {
    m_locList->clear();
    for (const auto& l : m_data.locations) m_locList->addItem(l.name);
}

void DutyRosterPanel::rebuildTeachersList() {
    m_tchList->clear();
    for (const auto& t : m_data.teachers) {
        m_tchList->addItem(t.branch.isEmpty() ? t.name : QStringLiteral("%1 (%2)").arg(t.name, t.branch));
    }
    if (!m_data.teachers.isEmpty() && m_tchList->currentRow() < 0) {
        m_tchList->setCurrentRow(0);
    }
}

void DutyRosterPanel::addLocation() {
    const QString name = m_locNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    m_data.locations.append({CanvasElementData::createId(), name});
    m_locNameEdit->clear();
    rebuildLocationsList();
    refreshRosterGrid();
}

void DutyRosterPanel::removeSelectedLocation() {
    const int row = m_locList->currentRow();
    if (row < 0 || row >= m_data.locations.size()) return;
    m_data.locations.removeAt(row);
    rebuildLocationsList();
    refreshRosterGrid();
}

void DutyRosterPanel::addTeacher() {
    const QString name = m_tchNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    DutyTeacherSpec t;
    t.id = CanvasElementData::createId();
    t.name = name;
    t.branch = m_tchBranchEdit->text().trimmed();
    t.weeklyDuties = 1;
    m_data.teachers.append(t);
    m_tchNameEdit->clear();
    m_tchBranchEdit->clear();
    rebuildTeachersList();
    m_tchList->setCurrentRow(m_data.teachers.size() - 1);
}

void DutyRosterPanel::removeSelectedTeacher() {
    const int row = m_tchList->currentRow();
    if (row < 0 || row >= m_data.teachers.size()) return;
    m_data.teachers.removeAt(row);
    rebuildTeachersList();
}

void DutyRosterPanel::onTeacherSelected(int row) {
    if (row < 0 || row >= m_data.teachers.size()) return;
    m_updatingUi = true;
    const auto& t = m_data.teachers[row];
    m_weeklyDutySpin->setValue(t.weeklyDuties);
    for (int i = 0; i < 6; ++i) {
        m_closedDayChecks[static_cast<size_t>(i)]->setChecked(t.closedDays[static_cast<size_t>(i)]);
    }
    m_updatingUi = false;
}

void DutyRosterPanel::syncSelectedTeacherConstraints() {
    if (m_updatingUi) return;
    const int row = m_tchList->currentRow();
    if (row < 0 || row >= m_data.teachers.size()) return;
    auto& t = m_data.teachers[row];
    t.weeklyDuties = m_weeklyDutySpin->value();
    for (int i = 0; i < 6; ++i) {
        t.closedDays[static_cast<size_t>(i)] = m_closedDayChecks[static_cast<size_t>(i)]->isChecked();
    }
}

void DutyRosterPanel::runDutySolver() {
    m_data.schoolTitle = m_titleEdit->text().trimmed();
    const auto res = DutyRosterSolver::solve(m_data, m_seedCounter++);
    m_data.assignments = res.assignments;
    m_statusLabel->setText(res.summaryMessage);
    m_statusLabel->setStyleSheet(res.success
        ? QStringLiteral("color: #16A34A; font-weight: 700;")
        : QStringLiteral("color: #D97706; font-weight: 700;"));
    refreshRosterGrid();
}

void DutyRosterPanel::refreshRosterGrid() {
    m_rosterGrid->clear();
    m_rosterGrid->setRowCount(m_data.locations.size());
    m_rosterGrid->setColumnCount(m_data.numDays);

    QStringList hHdr, vHdr;
    for (int d = 0; d < m_data.numDays; ++d) hHdr << DutyRosterDataset::dayName(d);
    for (const auto& l : m_data.locations) vHdr << l.name;
    m_rosterGrid->setHorizontalHeaderLabels(hHdr);
    m_rosterGrid->setVerticalHeaderLabels(vHdr);

    static const QVector<QColor> dayColors = {
        QColor("#2563EB"), QColor("#059669"), QColor("#7C3AED"),
        QColor("#D97706"), QColor("#0284C7"), QColor("#DB2777")
    };

    for (const auto& a : m_data.assignments) {
        int r = -1;
        for (int i = 0; i < m_data.locations.size(); ++i) {
            if (m_data.locations[i].id == a.locationId) { r = i; break; }
        }
        if (r < 0 || a.day < 0 || a.day >= m_data.numDays) continue;
        const auto* t = m_data.findTeacher(a.teacherId);
        if (!t) continue;

        auto* item = new QTableWidgetItem(
            t->branch.isEmpty() ? t->name : QStringLiteral("%1\n(%2)").arg(t->name, t->branch));
        item->setTextAlignment(Qt::AlignCenter);
        item->setBackground(dayColors[a.day % dayColors.size()]);
        item->setForeground(Qt::white);
        m_rosterGrid->setItem(r, a.day, item);
    }
}

void DutyRosterPanel::paintRosterPage(QPainter* painter, const QRectF& pageRect) const {
    painter->save();
    painter->fillRect(pageRect, Qt::white);

    const double pad = pageRect.width() * 0.04;
    const QRectF content = pageRect.adjusted(pad, pad, -pad, -pad);

    QFont titleF(QStringLiteral("DejaVu Sans"));
    titleF.setPixelSize(std::max(18, static_cast<int>(content.height() * 0.036)));
    titleF.setBold(true);
    painter->setFont(titleF);
    painter->setPen(QColor(15, 23, 42));
    painter->drawText(QRectF(content.left(), content.top(), content.width(), content.height() * 0.09),
                      Qt::AlignCenter, m_data.schoolTitle);

    const QRectF gridRect(content.left(), content.top() + content.height() * 0.11,
                          content.width(), content.height() * 0.85);
    const int cols = m_data.numDays + 1;
    const int rows = m_data.locations.size() + 1;
    const double cellW = gridRect.width() / std::max(1, cols);
    const double cellH = gridRect.height() / std::max(1, rows);

    QFont cellF(QStringLiteral("DejaVu Sans"));
    cellF.setPixelSize(std::max(11, static_cast<int>(cellH * 0.19)));
    QFont boldF = cellF;
    boldF.setBold(true);

    for (int c = 0; c < cols; ++c) {
        const QRectF r(gridRect.left() + c * cellW, gridRect.top(), cellW, cellH);
        painter->fillRect(r, QColor(226, 232, 240));
        painter->setPen(QPen(QColor(100, 116, 139), 1.5));
        painter->drawRect(r);
        painter->setFont(boldF);
        painter->setPen(QColor(15, 23, 42));
        painter->drawText(r, Qt::AlignCenter, c == 0 ? QStringLiteral("Nöbet Yeri") : DutyRosterDataset::dayName(c - 1));
    }

    for (int rIdx = 0; rIdx < m_data.locations.size(); ++rIdx) {
        const QRectF lblR(gridRect.left(), gridRect.top() + (rIdx + 1) * cellH, cellW, cellH);
        painter->fillRect(lblR, QColor(241, 245, 249));
        painter->setPen(QPen(QColor(100, 116, 139), 1.5));
        painter->drawRect(lblR);
        painter->setFont(boldF);
        painter->setPen(QColor(15, 23, 42));
        painter->drawText(lblR, Qt::AlignCenter, m_data.locations[rIdx].name);

        for (int d = 0; d < m_data.numDays; ++d) {
            const QRectF cr(gridRect.left() + (d + 1) * cellW, gridRect.top() + (rIdx + 1) * cellH, cellW, cellH);
            painter->setPen(QPen(QColor(148, 163, 184), 1.0));
            painter->drawRect(cr);
        }
    }

    painter->setFont(cellF);
    for (const auto& a : m_data.assignments) {
        int rIdx = -1;
        for (int i = 0; i < m_data.locations.size(); ++i) {
            if (m_data.locations[i].id == a.locationId) { rIdx = i; break; }
        }
        const auto* t = m_data.findTeacher(a.teacherId);
        if (rIdx < 0 || !t || a.day < 0 || a.day >= m_data.numDays) continue;

        const QRectF cr(gridRect.left() + (a.day + 1) * cellW, gridRect.top() + (rIdx + 1) * cellH, cellW, cellH);
        painter->fillRect(cr.adjusted(2, 2, -2, -2), QColor(239, 246, 255));
        painter->setPen(QColor(15, 23, 42));
        painter->drawText(cr.adjusted(6, 4, -6, -4), Qt::AlignCenter | Qt::TextWordWrap,
                          t->branch.isEmpty() ? t->name : QStringLiteral("%1\n(%2)").arg(t->name, t->branch));
    }

    painter->restore();
}

void DutyRosterPanel::exportPdfDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Nöbet Çizelgesini PDF Kaydet"),
        QStringLiteral("Okul_Nobet_Cizelgesi.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QPdfWriter writer(path);
    writer.setResolution(300);
    writer.setPageLayout(QPageLayout(QPageSize(QPageSize::A4), QPageLayout::Landscape, QMarginsF(0, 0, 0, 0)));
    QPainter painter(&writer);
    if (!painter.isActive()) return;
    paintRosterPage(&painter, QRectF(0, 0, writer.width(), writer.height()));
    painter.end();
    QMessageBox::information(this, QStringLiteral("PDF Hazır"),
                             QStringLiteral("Haftalık nöbet çizelgesi PDF olarak kaydedildi:\n") + path);
}

void DutyRosterPanel::printRosterDialog() {
    QPrinter printer(QPrinter::HighResolution);
    printer.setPageOrientation(QPageLayout::Landscape);
    QPrintDialog dlg(&printer, this);
    dlg.setWindowTitle(QStringLiteral("Nöbet Çizelgesini Yazdır"));
    if (dlg.exec() == QDialog::Accepted) {
        QPainter painter(&printer);
        if (painter.isActive()) {
            paintRosterPage(&painter, QRectF(0, 0, printer.width(), printer.height()));
        }
    }
}

void DutyRosterPanel::saveProjectDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Nöbet Planını Kaydet"),
        QStringLiteral("OkulNobet.nobet"),
        QStringLiteral("Nöbet Planı (*.nobet)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".nobet"), Qt::CaseInsensitive)) path += QStringLiteral(".nobet");
    QString err;
    if (!DutyRosterDataset::saveToFile(m_data, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

void DutyRosterPanel::openProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Nöbet Planı Aç"), QString(),
        QStringLiteral("Nöbet Planı (*.nobet)"));
    if (path.isEmpty()) return;
    DutyRosterDataset loaded;
    QString err;
    if (DutyRosterDataset::loadFromFile(path, loaded, &err)) {
        setDataset(loaded);
    } else {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

} // namespace OkulToren
