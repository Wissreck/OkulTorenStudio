#include "ui/ExamSeatingPanel.hpp"
#include "models/DocumentModels.hpp"

#include <QDate>
#include <QFile>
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

ExamSeatingPanel::ExamSeatingPanel(QWidget* parent)
    : QWidget(parent) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // 1. Sade Üst Araç Çubuğu
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLay = new QHBoxLayout(topBar);
    topLay->setContentsMargins(10, 7, 10, 7);
    topLay->setSpacing(8);

    m_examTitleEdit = new QLineEdit(QStringLiteral("1. Dönem 1. Ortak Yazılı Sınavı"), topBar);
    m_examTitleEdit->setMinimumWidth(210);
    m_examTitleEdit->setMaximumWidth(280);

    auto* btnSolve = new QPushButton(QStringLiteral("⚡ Kelebek Dağıt"), topBar);
    btnSolve->setProperty("variant", QStringLiteral("success"));

    m_statusLabel = new QLabel(QStringLiteral("Hazır"), topBar);
    m_statusLabel->setProperty("muted", true);

    auto* btnPdf = new QPushButton(QStringLiteral("PDF Kaydet"), topBar);
    btnPdf->setProperty("variant", QStringLiteral("primary"));

    auto* btnFile = new QToolButton(topBar);
    btnFile->setText(QStringLiteral("Dosya ve Çıktı ▾"));
    btnFile->setPopupMode(QToolButton::InstantPopup);
    auto* fileMenu = new QMenu(btnFile);
    fileMenu->addAction(QStringLiteral("CSV / Metin Öğrenci Listesi Yükle..."), this, &ExamSeatingPanel::importStudentsCsvDialog);
    fileMenu->addSeparator();
    fileMenu->addAction(QStringLiteral("Proje Aç (.kelebek)"), this, &ExamSeatingPanel::openProjectDialog);
    fileMenu->addAction(QStringLiteral("Projeyi Kaydet (.kelebek)"), this, &ExamSeatingPanel::saveProjectDialog);
    fileMenu->addSeparator();
    fileMenu->addAction(QStringLiteral("Tüm Salonları PDF Kaydet"), this, &ExamSeatingPanel::exportAllPdfDialog);
    fileMenu->addAction(QStringLiteral("Seçili Salonu Yazdır..."), this, &ExamSeatingPanel::printCurrentHallDialog);
    btnFile->setMenu(fileMenu);

    topLay->addWidget(m_examTitleEdit);
    topLay->addWidget(btnSolve);
    topLay->addWidget(m_statusLabel, 1);
    topLay->addWidget(btnPdf);
    topLay->addWidget(btnFile);
    root->addWidget(topBar);

    // 2. Ana Bölücü: Sol Kurulum Kartı | Sağ Oturma Planı & Kapı Listesi
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    auto* leftCard = new QFrame(split);
    leftCard->setProperty("card", true);
    leftCard->setMinimumWidth(390);
    auto* leftLay = new QVBoxLayout(leftCard);
    leftLay->setContentsMargins(8, 8, 8, 8);

    auto* setupTabs = new QTabWidget(leftCard);
    setupTabs->setDocumentMode(true);
    leftLay->addWidget(setupTabs, 1);

    // Sekme 1: Salonlar
    auto* hallsPage = new QWidget(setupTabs);
    auto* hallsV = new QVBoxLayout(hallsPage);
    hallsV->setContentsMargins(6, 10, 6, 6);
    hallsV->setSpacing(8);

    auto* lblHalls = new QLabel(QStringLiteral("SINAV SALONLARI"), hallsPage);
    lblHalls->setProperty("sectionTitle", true);
    hallsV->addWidget(lblHalls);

    auto* hRow1 = new QHBoxLayout();
    hRow1->setSpacing(6);
    m_hallNameEdit = new QLineEdit(hallsPage);
    m_hallNameEdit->setPlaceholderText(QStringLiteral("Salon adı (Örn: Salon 3)"));
    m_hallRowsSpin = new QSpinBox(hallsPage);
    m_hallRowsSpin->setRange(2, 12);
    m_hallRowsSpin->setValue(5);
    m_hallRowsSpin->setSuffix(QStringLiteral(" Satır"));
    m_hallColsSpin = new QSpinBox(hallsPage);
    m_hallColsSpin->setRange(2, 12);
    m_hallColsSpin->setValue(6);
    m_hallColsSpin->setSuffix(QStringLiteral(" Koltuk"));
    hRow1->addWidget(m_hallNameEdit, 1);
    hRow1->addWidget(m_hallRowsSpin);
    hRow1->addWidget(m_hallColsSpin);
    hallsV->addLayout(hRow1);

    auto* hRow2 = new QHBoxLayout();
    hRow2->setSpacing(6);
    auto* btnAddHall = new QPushButton(QStringLiteral("+ Salon Ekle"), hallsPage);
    btnAddHall->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelHall = new QPushButton(QStringLiteral("Seçiliyi Sil"), hallsPage);
    btnDelHall->setProperty("variant", QStringLiteral("danger"));
    hRow2->addWidget(btnAddHall, 1);
    hRow2->addWidget(btnDelHall);
    hallsV->addLayout(hRow2);

    m_hallList = new QListWidget(hallsPage);
    hallsV->addWidget(m_hallList, 1);
    setupTabs->addTab(hallsPage, QStringLiteral("1. Salonlar"));

    // Sekme 2: Öğrenciler
    auto* studPage = new QWidget(setupTabs);
    auto* studV = new QVBoxLayout(studPage);
    studV->setContentsMargins(6, 10, 6, 6);
    studV->setSpacing(8);

    auto* lblAddStud = new QLabel(QStringLiteral("TEK ÖĞRENCİ EKLE"), studPage);
    lblAddStud->setProperty("sectionTitle", true);
    studV->addWidget(lblAddStud);

    auto* sRow = new QHBoxLayout();
    sRow->setSpacing(5);
    m_studClassEdit = new QLineEdit(studPage);
    m_studClassEdit->setPlaceholderText(QStringLiteral("Sınıf (9-A)"));
    m_studClassEdit->setMaximumWidth(82);
    m_studNoEdit = new QLineEdit(studPage);
    m_studNoEdit->setPlaceholderText(QStringLiteral("No"));
    m_studNoEdit->setMaximumWidth(64);
    m_studNameEdit = new QLineEdit(studPage);
    m_studNameEdit->setPlaceholderText(QStringLiteral("Ad Soyad"));
    auto* btnAddStud = new QPushButton(QStringLiteral("+ Ekle"), studPage);
    btnAddStud->setProperty("variant", QStringLiteral("primary"));
    sRow->addWidget(m_studClassEdit);
    sRow->addWidget(m_studNoEdit);
    sRow->addWidget(m_studNameEdit, 1);
    sRow->addWidget(btnAddStud);
    studV->addLayout(sRow);

    auto* lblBulk = new QLabel(QStringLiteral("TOPLU YAPIŞTIR (SINIF;NO;AD SOYAD)"), studPage);
    lblBulk->setProperty("sectionTitle", true);
    studV->addWidget(lblBulk);

    m_bulkPasteEdit = new QPlainTextEdit(studPage);
    m_bulkPasteEdit->setPlaceholderText(QStringLiteral("9-A;101;Ahmet Yılmaz\n10-B;204;Zeynep Kaya"));
    m_bulkPasteEdit->setMaximumHeight(74);
    studV->addWidget(m_bulkPasteEdit);

    auto* bulkBtns = new QHBoxLayout();
    bulkBtns->setSpacing(6);
    auto* btnPasteAdd = new QPushButton(QStringLiteral("Listeden Ekle"), studPage);
    auto* btnCsvLoad = new QPushButton(QStringLiteral("CSV Yükle..."), studPage);
    auto* btnClearStuds = new QPushButton(QStringLiteral("Tümünü Temizle"), studPage);
    btnClearStuds->setProperty("variant", QStringLiteral("danger"));
    bulkBtns->addWidget(btnPasteAdd);
    bulkBtns->addWidget(btnCsvLoad);
    bulkBtns->addStretch(1);
    bulkBtns->addWidget(btnClearStuds);
    studV->addLayout(bulkBtns);

    m_studentsTable = new QTableWidget(0, 3, studPage);
    m_studentsTable->setHorizontalHeaderLabels({QStringLiteral("Sınıf"), QStringLiteral("No"), QStringLiteral("Ad Soyad")});
    m_studentsTable->verticalHeader()->setVisible(false);
    m_studentsTable->horizontalHeader()->setSectionResizeMode(2, QHeaderView::Stretch);
    m_studentsTable->setColumnWidth(0, 72);
    m_studentsTable->setColumnWidth(1, 64);
    m_studentsTable->setEditTriggers(QAbstractItemView::NoEditTriggers);
    studV->addWidget(m_studentsTable, 1);
    setupTabs->addTab(studPage, QStringLiteral("2. Öğrenciler"));

    // Sağ Kart: Salon Oturma Planı & Kapı Listesi
    auto* rightCard = new QFrame(split);
    rightCard->setProperty("card", true);
    auto* rightV = new QVBoxLayout(rightCard);
    rightV->setContentsMargins(12, 10, 12, 12);
    rightV->setSpacing(8);

    auto* hallBar = new QHBoxLayout();
    auto* lblSelHall = new QLabel(QStringLiteral("Salon:"), rightCard);
    lblSelHall->setProperty("muted", true);
    m_hallViewCombo = new QComboBox(rightCard);
    hallBar->addWidget(lblSelHall);
    hallBar->addWidget(m_hallViewCombo, 1);
    rightV->addLayout(hallBar);

    auto* viewTabs = new QTabWidget(rightCard);
    viewTabs->setDocumentMode(true);

    m_seatGrid = new QTableWidget(0, 0, viewTabs);
    m_seatGrid->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_seatGrid->horizontalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    m_seatGrid->verticalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    viewTabs->addTab(m_seatGrid, QStringLiteral("Oturma Planı Haritası"));

    m_doorListTable = new QTableWidget(0, 4, viewTabs);
    m_doorListTable->setHorizontalHeaderLabels({
        QStringLiteral("Sıra No"), QStringLiteral("Sınıf"), QStringLiteral("Okul No"), QStringLiteral("Ad Soyad")
    });
    m_doorListTable->verticalHeader()->setVisible(false);
    m_doorListTable->horizontalHeader()->setSectionResizeMode(3, QHeaderView::Stretch);
    m_doorListTable->setEditTriggers(QAbstractItemView::NoEditTriggers);
    viewTabs->addTab(m_doorListTable, QStringLiteral("Salon Kapı Listesi"));

    rightV->addWidget(viewTabs, 1);

    split->setStretchFactor(0, 2);
    split->setStretchFactor(1, 3);

    // Bağlantılar
    connect(m_examTitleEdit, &QLineEdit::editingFinished, this, [this]() {
        m_data.examTitle = m_examTitleEdit->text().trimmed();
    });
    connect(btnSolve, &QPushButton::clicked, this, &ExamSeatingPanel::runKelebekSolver);
    connect(btnPdf, &QPushButton::clicked, this, &ExamSeatingPanel::exportAllPdfDialog);
    connect(btnAddHall, &QPushButton::clicked, this, &ExamSeatingPanel::addHall);
    connect(btnDelHall, &QPushButton::clicked, this, &ExamSeatingPanel::removeSelectedHall);
    connect(btnAddStud, &QPushButton::clicked, this, &ExamSeatingPanel::addSingleStudent);
    connect(btnPasteAdd, &QPushButton::clicked, this, &ExamSeatingPanel::importBulkStudentsFromText);
    connect(btnCsvLoad, &QPushButton::clicked, this, &ExamSeatingPanel::importStudentsCsvDialog);
    connect(btnClearStuds, &QPushButton::clicked, this, &ExamSeatingPanel::clearAllStudents);
    connect(m_hallViewCombo, &QComboBox::currentIndexChanged, this, &ExamSeatingPanel::refreshSeatingViews);

    populateSampleExamIfEmpty();
    setDataset(m_data);
    runKelebekSolver();
}

void ExamSeatingPanel::populateSampleExamIfEmpty() {
    m_data.examTitle = QStringLiteral("1. Dönem 1. Ortak Yazılı Sınavı");
    m_data.examDateText = QDate::currentDate().toString(QStringLiteral("dd.MM.yyyy"));

    ExamHallSpec h1; h1.id = QStringLiteral("hall_1"); h1.name = QStringLiteral("Salon 1 (Zemin Kat)"); h1.rows = 5; h1.cols = 6;
    ExamHallSpec h2; h2.id = QStringLiteral("hall_2"); h2.name = QStringLiteral("Salon 2 (1. Kat)"); h2.rows = 5; h2.cols = 6;
    m_data.halls = {h1, h2};

    const QStringList classes = {QStringLiteral("9-A"), QStringLiteral("9-B"), QStringLiteral("10-A"), QStringLiteral("10-B")};
    const QStringList firstNames = {
        QStringLiteral("Ahmet"), QStringLiteral("Ayşe"), QStringLiteral("Mehmet"), QStringLiteral("Zeynep"),
        QStringLiteral("Mustafa"), QStringLiteral("Elif"), QStringLiteral("Emre"), QStringLiteral("Selin"),
        QStringLiteral("Burak"), QStringLiteral("Merve"), QStringLiteral("Yusuf"), QStringLiteral("Defne"),
        QStringLiteral("Kerem"), QStringLiteral("Ece"), QStringLiteral("Can"), QStringLiteral("Beren")
    };
    const QStringList lastNames = {
        QStringLiteral("Yılmaz"), QStringLiteral("Kaya"), QStringLiteral("Demir"), QStringLiteral("Çelik"),
        QStringLiteral("Şahin"), QStringLiteral("Yıldız"), QStringLiteral("Öztürk"), QStringLiteral("Aydın")
    };

    int no = 100;
    for (int ci = 0; ci < classes.size(); ++ci) {
        for (int i = 0; i < 14; ++i) {
            ExamStudent s;
            s.id = CanvasElementData::createId();
            s.className = classes[ci];
            s.studentNo = QString::number(++no);
            s.fullName = firstNames[(ci * 4 + i) % firstNames.size()] + QLatin1Char(' ') + lastNames[(ci + i) % lastNames.size()];
            m_data.students.append(s);
        }
    }
}

void ExamSeatingPanel::setDataset(const ExamSeatingDataset& data) {
    m_updatingUi = true;
    m_data = data;
    m_examTitleEdit->setText(m_data.examTitle);
    m_updatingUi = false;

    rebuildHallsList();
    rebuildStudentsTable();
    refreshHallSelector();
    refreshSeatingViews();
}

void ExamSeatingPanel::rebuildHallsList() {
    m_hallList->clear();
    for (const auto& h : m_data.halls) {
        m_hallList->addItem(QStringLiteral("%1  (%2×%3 = %4 koltuk)").arg(h.name).arg(h.rows).arg(h.cols).arg(h.capacity()));
    }
}

void ExamSeatingPanel::rebuildStudentsTable() {
    m_studentsTable->setRowCount(m_data.students.size());
    for (int r = 0; r < m_data.students.size(); ++r) {
        const auto& s = m_data.students[r];
        m_studentsTable->setItem(r, 0, new QTableWidgetItem(s.className));
        m_studentsTable->setItem(r, 1, new QTableWidgetItem(s.studentNo));
        m_studentsTable->setItem(r, 2, new QTableWidgetItem(s.fullName));
    }
}

void ExamSeatingPanel::refreshHallSelector() {
    m_updatingUi = true;
    m_hallViewCombo->clear();
    for (const auto& h : m_data.halls) {
        m_hallViewCombo->addItem(h.name, h.id);
    }
    m_updatingUi = false;
}

void ExamSeatingPanel::addHall() {
    QString name = m_hallNameEdit->text().trimmed();
    if (name.isEmpty()) name = QStringLiteral("Salon %1").arg(m_data.halls.size() + 1);
    ExamHallSpec h;
    h.id = CanvasElementData::createId();
    h.name = name;
    h.rows = m_hallRowsSpin->value();
    h.cols = m_hallColsSpin->value();
    m_data.halls.append(h);
    m_hallNameEdit->clear();
    rebuildHallsList();
    refreshHallSelector();
}

void ExamSeatingPanel::removeSelectedHall() {
    const int row = m_hallList->currentRow();
    if (row < 0 || row >= m_data.halls.size()) return;
    m_data.halls.removeAt(row);
    rebuildHallsList();
    refreshHallSelector();
    refreshSeatingViews();
}

void ExamSeatingPanel::addSingleStudent() {
    const QString name = m_studNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    ExamStudent s;
    s.id = CanvasElementData::createId();
    s.className = m_studClassEdit->text().trimmed().isEmpty() ? QStringLiteral("9-A") : m_studClassEdit->text().trimmed();
    s.studentNo = m_studNoEdit->text().trimmed();
    s.fullName = name;
    m_data.students.append(s);
    m_studNameEdit->clear();
    m_studNoEdit->clear();
    rebuildStudentsTable();
}

void ExamSeatingPanel::importBulkStudentsFromText() {
    const auto parsed = ExamSeatingDataset::parseStudentsFromText(m_bulkPasteEdit->toPlainText());
    if (parsed.isEmpty()) return;
    for (const auto& s : parsed) m_data.students.append(s);
    m_bulkPasteEdit->clear();
    rebuildStudentsTable();
}

void ExamSeatingPanel::importStudentsCsvDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Öğrenci Listesi (CSV / TXT) Yükle"), QString(),
        QStringLiteral("CSV / Metin (*.csv *.txt)"));
    if (path.isEmpty()) return;
    QFile f(path);
    if (!f.open(QIODevice::ReadOnly | QIODevice::Text)) return;
    const auto parsed = ExamSeatingDataset::parseStudentsFromText(QString::fromUtf8(f.readAll()));
    if (!parsed.isEmpty()) {
        for (const auto& s : parsed) m_data.students.append(s);
        rebuildStudentsTable();
        runKelebekSolver();
    }
}

void ExamSeatingPanel::clearAllStudents() {
    m_data.students.clear();
    m_data.placements.clear();
    rebuildStudentsTable();
    refreshSeatingViews();
}

void ExamSeatingPanel::runKelebekSolver() {
    m_data.examTitle = m_examTitleEdit->text().trimmed();
    const auto res = ExamSeatingSolver::solve(m_data, m_seedCounter++);
    m_data.placements = res.placements;
    m_statusLabel->setText(res.summaryMessage);
    m_statusLabel->setStyleSheet(res.success
        ? QStringLiteral("color: #16A34A; font-weight: 700;")
        : QStringLiteral("color: #D97706; font-weight: 700;"));
    refreshSeatingViews();
}

void ExamSeatingPanel::refreshSeatingViews() {
    if (m_updatingUi) return;
    const QString hallId = m_hallViewCombo->currentData().toString();
    const ExamHallSpec* hall = nullptr;
    for (const auto& h : m_data.halls) {
        if (h.id == hallId) { hall = &h; break; }
    }
    if (!hall) {
        m_seatGrid->clear();
        m_seatGrid->setRowCount(0);
        m_seatGrid->setColumnCount(0);
        m_doorListTable->setRowCount(0);
        return;
    }

    m_seatGrid->clear();
    m_seatGrid->setRowCount(hall->rows);
    m_seatGrid->setColumnCount(hall->cols);
    QStringList hHdr, vHdr;
    for (int c = 0; c < hall->cols; ++c) hHdr << QStringLiteral("Koltuk %1").arg(c + 1);
    for (int r = 0; r < hall->rows; ++r) vHdr << QStringLiteral("%1. Sıra").arg(r + 1);
    m_seatGrid->setHorizontalHeaderLabels(hHdr);
    m_seatGrid->setVerticalHeaderLabels(vHdr);

    QVector<ExamSeatPlacement> hallPlacements;
    for (const auto& p : m_data.placements) {
        if (p.hallId != hall->id) continue;
        hallPlacements.append(p);
        if (p.row >= 0 && p.row < hall->rows && p.col >= 0 && p.col < hall->cols) {
            const int seatNum = p.row * hall->cols + p.col + 1;
            auto* item = new QTableWidgetItem(
                QStringLiteral("#%1  [%2]\n%3\n(%4)").arg(seatNum).arg(p.student.className, p.student.fullName, p.student.studentNo));
            item->setTextAlignment(Qt::AlignCenter);
            item->setBackground(ExamSeatingDataset::colorForClass(p.student.className));
            item->setForeground(Qt::white);
            m_seatGrid->setItem(p.row, p.col, item);
        }
    }

    // Door list sorted by className then fullName
    std::stable_sort(hallPlacements.begin(), hallPlacements.end(), [](const ExamSeatPlacement& a, const ExamSeatPlacement& b) {
        if (a.student.className != b.student.className) return a.student.className < b.student.className;
        return a.student.fullName < b.student.fullName;
    });

    m_doorListTable->setRowCount(hallPlacements.size());
    for (int i = 0; i < hallPlacements.size(); ++i) {
        const auto& p = hallPlacements[i];
        const int seatNum = p.row * hall->cols + p.col + 1;
        m_doorListTable->setItem(i, 0, new QTableWidgetItem(QStringLiteral("Sıra %1").arg(seatNum)));
        m_doorListTable->setItem(i, 1, new QTableWidgetItem(p.student.className));
        m_doorListTable->setItem(i, 2, new QTableWidgetItem(p.student.studentNo));
        m_doorListTable->setItem(i, 3, new QTableWidgetItem(p.student.fullName));
    }
}

void ExamSeatingPanel::paintHallSeatingPage(QPainter* painter, const QRectF& pageRect, const ExamHallSpec& hall) const {
    painter->save();
    painter->fillRect(pageRect, Qt::white);

    const double pad = pageRect.width() * 0.04;
    const QRectF content = pageRect.adjusted(pad, pad, -pad, -pad);

    QFont titleF(QStringLiteral("DejaVu Sans"));
    titleF.setPixelSize(std::max(18, static_cast<int>(content.height() * 0.032)));
    titleF.setBold(true);
    painter->setFont(titleF);
    painter->setPen(QColor(15, 23, 42));
    painter->drawText(QRectF(content.left(), content.top(), content.width(), content.height() * 0.07),
                      Qt::AlignCenter, QStringLiteral("%1 — %2 (Kelebek Oturma Planı)").arg(m_data.examTitle, hall.name));

    const QRectF boardRect(content.left() + content.width() * 0.30, content.top() + content.height() * 0.08,
                           content.width() * 0.40, content.height() * 0.045);
    painter->fillRect(boardRect, QColor(30, 41, 59));
    QFont subF(QStringLiteral("DejaVu Sans"));
    subF.setPixelSize(std::max(12, static_cast<int>(boardRect.height() * 0.55)));
    subF.setBold(true);
    painter->setFont(subF);
    painter->setPen(Qt::white);
    painter->drawText(boardRect, Qt::AlignCenter, QStringLiteral("TAHTA / ÖĞRETMEN MASASI"));

    const QRectF gridRect(content.left(), content.top() + content.height() * 0.14,
                          content.width(), content.height() * 0.82);
    const double cellW = gridRect.width() / std::max(1, hall.cols);
    const double cellH = gridRect.height() / std::max(1, hall.rows);

    QFont cellF(QStringLiteral("DejaVu Sans"));
    cellF.setPixelSize(std::max(9, static_cast<int>(cellH * 0.16)));

    for (int r = 0; r < hall.rows; ++r) {
        for (int c = 0; c < hall.cols; ++c) {
            const QRectF cr(gridRect.left() + c * cellW, gridRect.top() + r * cellH, cellW, cellH);
            painter->setPen(QPen(QColor(148, 163, 184), 1.5));
            painter->setBrush(QColor(248, 250, 252));
            painter->drawRect(cr.adjusted(3, 3, -3, -3));
        }
    }

    painter->setFont(cellF);
    for (const auto& p : m_data.placements) {
        if (p.hallId != hall.id) continue;
        const QRectF cr(gridRect.left() + p.col * cellW, gridRect.top() + p.row * cellH, cellW, cellH);
        const QColor bg = ExamSeatingDataset::colorForClass(p.student.className).lighter(168);
        painter->fillRect(cr.adjusted(4, 4, -4, -4), bg);
        painter->setPen(QColor(15, 23, 42));
        const int seatNum = p.row * hall.cols + p.col + 1;
        painter->drawText(cr.adjusted(6, 4, -6, -4), Qt::AlignCenter | Qt::TextWordWrap,
                          QStringLiteral("#%1  %2\n%3\nNo: %4").arg(seatNum).arg(p.student.className, p.student.fullName, p.student.studentNo));
    }

    painter->restore();
}

void ExamSeatingPanel::exportAllPdfDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Kelebek Oturma Planlarını PDF Kaydet"),
        QStringLiteral("Kelebek_Sinav_Plani.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QPdfWriter writer(path);
    writer.setResolution(300);
    writer.setPageLayout(QPageLayout(QPageSize(QPageSize::A4), QPageLayout::Landscape, QMarginsF(0, 0, 0, 0)));
    QPainter painter(&writer);
    if (!painter.isActive()) return;

    for (int i = 0; i < m_data.halls.size(); ++i) {
        if (i > 0) writer.newPage();
        paintHallSeatingPage(&painter, QRectF(0, 0, writer.width(), writer.height()), m_data.halls[i]);
    }
    painter.end();
    QMessageBox::information(this, QStringLiteral("PDF Hazır"),
                             QStringLiteral("Tüm salonların Kelebek oturma planı PDF olarak kaydedildi:\n") + path);
}

void ExamSeatingPanel::printCurrentHallDialog() {
    const QString hallId = m_hallViewCombo->currentData().toString();
    const ExamHallSpec* hall = nullptr;
    for (const auto& h : m_data.halls) {
        if (h.id == hallId) { hall = &h; break; }
    }
    if (!hall) return;

    QPrinter printer(QPrinter::HighResolution);
    printer.setPageOrientation(QPageLayout::Landscape);
    QPrintDialog dlg(&printer, this);
    dlg.setWindowTitle(QStringLiteral("Salon Oturma Planını Yazdır"));
    if (dlg.exec() == QDialog::Accepted) {
        QPainter painter(&printer);
        if (painter.isActive()) {
            paintHallSeatingPage(&painter, QRectF(0, 0, printer.width(), printer.height()), *hall);
        }
    }
}

void ExamSeatingPanel::saveProjectDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Kelebek Sınav Planını Kaydet"),
        QStringLiteral("KelebekSinav.kelebek"),
        QStringLiteral("Kelebek Sınav Planı (*.kelebek)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".kelebek"), Qt::CaseInsensitive)) path += QStringLiteral(".kelebek");
    QString err;
    if (!ExamSeatingDataset::saveToFile(m_data, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

void ExamSeatingPanel::openProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Kelebek Sınav Planı Aç"), QString(),
        QStringLiteral("Kelebek Sınav Planı (*.kelebek)"));
    if (path.isEmpty()) return;
    ExamSeatingDataset loaded;
    QString err;
    if (ExamSeatingDataset::loadFromFile(path, loaded, &err)) {
        setDataset(loaded);
    } else {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

} // namespace OkulToren
