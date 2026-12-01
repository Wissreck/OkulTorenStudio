#include "ui/TimetablePanel.hpp"
#include "models/DocumentModels.hpp"

#include <QFileDialog>
#include <QFormLayout>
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

namespace {

QColor subjectColorFromIndex(int idx) {
    static const QVector<QColor> palette = {
        QColor("#2563EB"), QColor("#059669"), QColor("#D97706"), QColor("#7C3AED"),
        QColor("#DB2777"), QColor("#0284C7"), QColor("#DC2626"), QColor("#4F46E5"),
        QColor("#0D9488"), QColor("#B45309")
    };
    return palette[idx % palette.size()];
}

} // namespace

TimetablePanel::TimetablePanel(QWidget* parent)
    : QWidget(parent) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // =========================================================================
    // 1. SADE TEK SATIR ÜST ARAÇ ÇUBUĞU
    // =========================================================================
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topH = new QHBoxLayout(topBar);
    topH->setContentsMargins(10, 7, 10, 7);
    topH->setSpacing(8);

    m_daysCombo = new QComboBox(topBar);
    m_daysCombo->addItem(QStringLiteral("5 Gün (Pzt - Cum)"), 5);
    m_daysCombo->addItem(QStringLiteral("6 Gün (Pzt - Cmt)"), 6);
    m_daysCombo->addItem(QStringLiteral("7 Gün (Pzt - Paz)"), 7);

    m_periodsSpin = new QSpinBox(topBar);
    m_periodsSpin->setRange(4, 14);
    m_periodsSpin->setValue(8);
    m_periodsSpin->setSuffix(QStringLiteral(" Ders/Gün"));

    auto* btnSolve = new QPushButton(QStringLiteral("⚡ Programı Oluştur"), topBar);
    btnSolve->setProperty("variant", QStringLiteral("success"));
    btnSolve->setToolTip(QStringLiteral("CSP + Benzetilmiş Tavlama algoritmasıyla çakışmasız dağıtım yap"));

    m_solverStatusLabel = new QLabel(QStringLiteral("Hazır"), topBar);
    m_solverStatusLabel->setProperty("muted", true);

    auto* btnFileMenu = new QToolButton(topBar);
    btnFileMenu->setText(QStringLiteral("Dosya ve Çıktı ▾"));
    btnFileMenu->setPopupMode(QToolButton::InstantPopup);
    auto* fileMenu = new QMenu(btnFileMenu);
    fileMenu->addAction(QStringLiteral("Proje Aç (.dersprog)"), this, &TimetablePanel::openProjectDialog);
    fileMenu->addAction(QStringLiteral("Projeyi Kaydet (.dersprog)"), this, &TimetablePanel::saveProjectDialog);
    fileMenu->addSeparator();
    fileMenu->addAction(QStringLiteral("Tüm Programları PDF Kaydet"), this, &TimetablePanel::exportAllToPdfDialog);
    fileMenu->addAction(QStringLiteral("Seçili Programı Yazdır..."), this, &TimetablePanel::printCurrentTimetableDialog);
    btnFileMenu->setMenu(fileMenu);

    auto* btnPdfQuick = new QPushButton(QStringLiteral("PDF Kaydet"), topBar);
    btnPdfQuick->setProperty("variant", QStringLiteral("primary"));

    topH->addWidget(m_daysCombo);
    topH->addWidget(m_periodsSpin);
    topH->addSpacing(4);
    topH->addWidget(btnSolve);
    topH->addWidget(m_solverStatusLabel, 1);
    topH->addWidget(btnPdfQuick);
    topH->addWidget(btnFileMenu);
    root->addWidget(topBar);

    // =========================================================================
    // 2. ANA BÖLÜCÜ: SOL 3 ADIMLI KURULUM KARTI | SAĞ HAFTALIK TABLO KARTI
    // =========================================================================
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    auto* leftCard = new QFrame(split);
    leftCard->setProperty("card", true);
    leftCard->setMinimumWidth(410);
    auto* leftCardLay = new QVBoxLayout(leftCard);
    leftCardLay->setContentsMargins(8, 8, 8, 8);

    auto* setupTabs = new QTabWidget(leftCard);
    setupTabs->setDocumentMode(true);
    leftCardLay->addWidget(setupTabs, 1);

    // Sekme 1: Sınıflar ve Derslikler
    auto* clsRoomPage = new QWidget(setupTabs);
    auto* clsRoomV = new QVBoxLayout(clsRoomPage);
    clsRoomV->setContentsMargins(6, 10, 6, 6);
    clsRoomV->setSpacing(10);

    auto* lblCls = new QLabel(QStringLiteral("SINIFLAR / ŞUBELER"), clsRoomPage);
    lblCls->setProperty("sectionTitle", true);
    clsRoomV->addWidget(lblCls);

    auto* clsAddRow = new QHBoxLayout();
    clsAddRow->setSpacing(6);
    m_newClassNameEdit = new QLineEdit(clsRoomPage);
    m_newClassNameEdit->setPlaceholderText(QStringLiteral("Sınıf adı (Örn: 11-A)"));
    auto* btnAddCls = new QPushButton(QStringLiteral("+ Ekle"), clsRoomPage);
    btnAddCls->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelCls = new QPushButton(QStringLiteral("Sil"), clsRoomPage);
    btnDelCls->setProperty("variant", QStringLiteral("danger"));
    clsAddRow->addWidget(m_newClassNameEdit, 1);
    clsAddRow->addWidget(btnAddCls);
    clsAddRow->addWidget(btnDelCls);
    clsRoomV->addLayout(clsAddRow);

    m_classList = new QListWidget(clsRoomPage);
    clsRoomV->addWidget(m_classList, 1);

    auto* lblRoom = new QLabel(QStringLiteral("ÖZEL DERSLİKLER / LABORATUVARLAR"), clsRoomPage);
    lblRoom->setProperty("sectionTitle", true);
    clsRoomV->addWidget(lblRoom);

    auto* roomAddRow = new QHBoxLayout();
    roomAddRow->setSpacing(6);
    m_newRoomNameEdit = new QLineEdit(clsRoomPage);
    m_newRoomNameEdit->setPlaceholderText(QStringLiteral("Derslik adı (Örn: Fizik Lab)"));
    auto* btnAddRoom = new QPushButton(QStringLiteral("+ Ekle"), clsRoomPage);
    btnAddRoom->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelRoom = new QPushButton(QStringLiteral("Sil"), clsRoomPage);
    btnDelRoom->setProperty("variant", QStringLiteral("danger"));
    roomAddRow->addWidget(m_newRoomNameEdit, 1);
    roomAddRow->addWidget(btnAddRoom);
    roomAddRow->addWidget(btnDelRoom);
    clsRoomV->addLayout(roomAddRow);

    m_roomList = new QListWidget(clsRoomPage);
    clsRoomV->addWidget(m_roomList, 1);

    setupTabs->addTab(clsRoomPage, QStringLiteral("1. Sınıflar"));

    // Sekme 2: Öğretmenler ve Kapalı Saatler
    auto* teacherPage = new QWidget(setupTabs);
    auto* tchV = new QVBoxLayout(teacherPage);
    tchV->setContentsMargins(6, 10, 6, 6);
    tchV->setSpacing(8);

    auto* lblTch = new QLabel(QStringLiteral("ÖĞRETMENLER"), teacherPage);
    lblTch->setProperty("sectionTitle", true);
    tchV->addWidget(lblTch);

    auto* tchAddRow = new QHBoxLayout();
    tchAddRow->setSpacing(6);
    m_newTeacherNameEdit = new QLineEdit(teacherPage);
    m_newTeacherNameEdit->setPlaceholderText(QStringLiteral("Ad Soyad"));
    m_newTeacherBranchEdit = new QLineEdit(teacherPage);
    m_newTeacherBranchEdit->setPlaceholderText(QStringLiteral("Branş"));
    auto* btnAddTch = new QPushButton(QStringLiteral("+ Ekle"), teacherPage);
    btnAddTch->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelTch = new QPushButton(QStringLiteral("Sil"), teacherPage);
    btnDelTch->setProperty("variant", QStringLiteral("danger"));
    tchAddRow->addWidget(m_newTeacherNameEdit, 1);
    tchAddRow->addWidget(m_newTeacherBranchEdit, 1);
    tchAddRow->addWidget(btnAddTch);
    tchAddRow->addWidget(btnDelTch);
    tchV->addLayout(tchAddRow);

    m_teacherList = new QListWidget(teacherPage);
    m_teacherList->setMaximumHeight(128);
    tchV->addWidget(m_teacherList);

    auto* lblAvail = new QLabel(QStringLiteral("MÜSAİTLİK TABLOSU (TIKLAYARAK AÇ / KAPAT)"), teacherPage);
    lblAvail->setProperty("sectionTitle", true);
    tchV->addWidget(lblAvail);

    auto* maxDailyRow = new QHBoxLayout();
    maxDailyRow->setSpacing(6);
    m_teacherMaxDailySpin = new QSpinBox(teacherPage);
    m_teacherMaxDailySpin->setRange(1, 14);
    m_teacherMaxDailySpin->setValue(7);
    auto* btnCloseDay = new QPushButton(QStringLiteral("Günü Kapat/Aç"), teacherPage);
    btnCloseDay->setProperty("variant", QStringLiteral("ghost"));
    maxDailyRow->addWidget(new QLabel(QStringLiteral("Günlük Maks:"), teacherPage));
    maxDailyRow->addWidget(m_teacherMaxDailySpin);
    maxDailyRow->addStretch(1);
    maxDailyRow->addWidget(btnCloseDay);
    tchV->addLayout(maxDailyRow);

    m_availabilityTable = new QTableWidget(0, 0, teacherPage);
    m_availabilityTable->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_availabilityTable->setSelectionMode(QAbstractItemView::SingleSelection);
    tchV->addWidget(m_availabilityTable, 1);

    setupTabs->addTab(teacherPage, QStringLiteral("2. Öğretmenler"));

    // Sekme 3: Ders Atamaları
    auto* assignPage = new QWidget(setupTabs);
    auto* asgV = new QVBoxLayout(assignPage);
    asgV->setContentsMargins(6, 10, 6, 6);
    asgV->setSpacing(8);

    auto* lblAsg = new QLabel(QStringLiteral("YENİ DERS ATAMASI"), assignPage);
    lblAsg->setProperty("sectionTitle", true);
    asgV->addWidget(lblAsg);

    auto* asgForm = new QFormLayout();
    asgForm->setSpacing(6);
    m_assignClassCombo = new QComboBox(assignPage);
    m_assignSubjectEdit = new QLineEdit(assignPage);
    m_assignSubjectEdit->setPlaceholderText(QStringLiteral("Örn: Matematik, Fizik, Edebiyat"));
    m_assignTeacherCombo = new QComboBox(assignPage);
    m_assignRoomCombo = new QComboBox(assignPage);

    auto* hoursBlockRow = new QHBoxLayout();
    hoursBlockRow->setSpacing(6);
    m_assignHoursSpin = new QSpinBox(assignPage);
    m_assignHoursSpin->setRange(1, 16);
    m_assignHoursSpin->setValue(4);
    m_assignHoursSpin->setSuffix(QStringLiteral(" Saat"));

    m_assignPatternCombo = new QComboBox(assignPage);
    m_assignPatternCombo->setEditable(true);
    m_assignPatternCombo->addItems({
        QStringLiteral("2+2"), QStringLiteral("2+2+2"), QStringLiteral("2+2+1"),
        QStringLiteral("2+1+1"), QStringLiteral("2+1"), QStringLiteral("2"),
        QStringLiteral("1+1"), QStringLiteral("1")
    });
    hoursBlockRow->addWidget(m_assignHoursSpin);
    hoursBlockRow->addWidget(new QLabel(QStringLiteral("Blok:"), assignPage));
    hoursBlockRow->addWidget(m_assignPatternCombo, 1);

    auto* asgBtnRow = new QHBoxLayout();
    asgBtnRow->setSpacing(6);
    auto* btnAddAssign = new QPushButton(QStringLiteral("+ Atama Ekle"), assignPage);
    btnAddAssign->setProperty("variant", QStringLiteral("primary"));
    auto* btnDelAssign = new QPushButton(QStringLiteral("Seçiliyi Sil"), assignPage);
    btnDelAssign->setProperty("variant", QStringLiteral("danger"));
    asgBtnRow->addWidget(btnAddAssign, 1);
    asgBtnRow->addWidget(btnDelAssign);

    asgForm->addRow(QStringLiteral("Sınıf:"), m_assignClassCombo);
    asgForm->addRow(QStringLiteral("Ders:"), m_assignSubjectEdit);
    asgForm->addRow(QStringLiteral("Öğretmen:"), m_assignTeacherCombo);
    asgForm->addRow(QStringLiteral("Derslik:"), m_assignRoomCombo);
    asgForm->addRow(QStringLiteral("Saat / Blok:"), hoursBlockRow);
    asgForm->addRow(asgBtnRow);
    asgV->addLayout(asgForm);

    m_assignmentsTable = new QTableWidget(0, 5, assignPage);
    m_assignmentsTable->setHorizontalHeaderLabels({
        QStringLiteral("Sınıf"), QStringLiteral("Ders"), QStringLiteral("Öğretmen"),
        QStringLiteral("Saat"), QStringLiteral("Blok")
    });
    m_assignmentsTable->verticalHeader()->setVisible(false);
    m_assignmentsTable->horizontalHeader()->setSectionResizeMode(1, QHeaderView::Stretch);
    m_assignmentsTable->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_assignmentsTable->setEditTriggers(QAbstractItemView::NoEditTriggers);
    asgV->addWidget(m_assignmentsTable, 1);

    setupTabs->addTab(assignPage, QStringLiteral("3. Ders Atamaları"));

    // =========================================================================
    // SAĞ: HAFTALIK DERS PROGRAMI KARTI
    // =========================================================================
    auto* rightCard = new QFrame(split);
    rightCard->setProperty("card", true);
    auto* rightV = new QVBoxLayout(rightCard);
    rightV->setContentsMargins(12, 10, 12, 12);
    rightV->setSpacing(8);

    auto* filterRow = new QHBoxLayout();
    filterRow->setSpacing(8);
    m_viewModeCombo = new QComboBox(rightCard);
    m_viewModeCombo->addItems({
        QStringLiteral("Sınıf Programı"),
        QStringLiteral("Öğretmen Programı"),
        QStringLiteral("Derslik Programı")
    });
    m_viewEntityCombo = new QComboBox(rightCard);
    m_swapHintLabel = new QLabel(
        QStringLiteral("Yer değiştirmek için önce bir derse, ardından hedef saate tıklayın."), rightCard);
    m_swapHintLabel->setProperty("muted", true);

    filterRow->addWidget(m_viewModeCombo);
    filterRow->addWidget(m_viewEntityCombo, 1);
    rightV->addLayout(filterRow);
    rightV->addWidget(m_swapHintLabel);

    m_timetableGrid = new QTableWidget(0, 0, rightCard);
    m_timetableGrid->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_timetableGrid->setSelectionMode(QAbstractItemView::SingleSelection);
    m_timetableGrid->horizontalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    m_timetableGrid->verticalHeader()->setSectionResizeMode(QHeaderView::Stretch);
    rightV->addWidget(m_timetableGrid, 1);

    split->setStretchFactor(0, 2);
    split->setStretchFactor(1, 3);

    // =========================================================================
    // BAĞLANTILAR
    // =========================================================================
    connect(m_daysCombo, &QComboBox::currentIndexChanged, this, &TimetablePanel::onGridDimensionsChanged);
    connect(m_periodsSpin, &QSpinBox::valueChanged, this, &TimetablePanel::onGridDimensionsChanged);
    connect(btnSolve, &QPushButton::clicked, this, &TimetablePanel::runAutoSolver);
    connect(btnPdfQuick, &QPushButton::clicked, this, &TimetablePanel::exportAllToPdfDialog);

    connect(btnAddCls, &QPushButton::clicked, this, &TimetablePanel::addClassGroup);
    connect(btnDelCls, &QPushButton::clicked, this, &TimetablePanel::removeSelectedClassGroup);
    connect(btnAddRoom, &QPushButton::clicked, this, &TimetablePanel::addRoom);
    connect(btnDelRoom, &QPushButton::clicked, this, &TimetablePanel::removeSelectedRoom);

    connect(btnAddTch, &QPushButton::clicked, this, &TimetablePanel::addTeacher);
    connect(btnDelTch, &QPushButton::clicked, this, &TimetablePanel::removeSelectedTeacher);
    connect(m_teacherList, &QListWidget::currentRowChanged, this, &TimetablePanel::onTeacherRowSelected);
    connect(m_availabilityTable, &QTableWidget::cellClicked, this, &TimetablePanel::onAvailabilityCellClicked);
    connect(m_teacherMaxDailySpin, &QSpinBox::valueChanged, this, [this](int val) {
        if (m_updatingUi) return;
        const int r = m_teacherList->currentRow();
        if (r >= 0 && r < m_data.teachers.size()) {
            m_data.teachers[r].maxDailyHours = val;
        }
    });
    connect(btnCloseDay, &QPushButton::clicked, this, [this]() {
        const int tRow = m_teacherList->currentRow();
        const int dCol = m_availabilityTable->currentColumn();
        if (tRow < 0 || tRow >= m_data.teachers.size() || dCol < 0 || dCol >= m_data.numDays) return;
        auto& t = m_data.teachers[tRow];
        t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);
        const bool makeClosed = !t.isSlotClosed(dCol, 0);
        for (int p = 0; p < m_data.periodsPerDay; ++p) {
            t.setSlotClosed(dCol, p, makeClosed);
        }
        rebuildAvailabilityTable();
    });

    connect(m_assignHoursSpin, &QSpinBox::valueChanged, this, [this](int h) {
        if (h == 1) m_assignPatternCombo->setCurrentText(QStringLiteral("1"));
        else if (h == 2) m_assignPatternCombo->setCurrentText(QStringLiteral("2"));
        else if (h == 3) m_assignPatternCombo->setCurrentText(QStringLiteral("2+1"));
        else if (h == 4) m_assignPatternCombo->setCurrentText(QStringLiteral("2+2"));
        else if (h == 5) m_assignPatternCombo->setCurrentText(QStringLiteral("2+2+1"));
        else if (h == 6) m_assignPatternCombo->setCurrentText(QStringLiteral("2+2+2"));
    });
    connect(btnAddAssign, &QPushButton::clicked, this, &TimetablePanel::addCourseAssignment);
    connect(btnDelAssign, &QPushButton::clicked, this, &TimetablePanel::removeSelectedAssignment);

    connect(m_viewModeCombo, &QComboBox::currentIndexChanged, this, &TimetablePanel::refreshViewEntityCombo);
    connect(m_viewEntityCombo, &QComboBox::currentIndexChanged, this, &TimetablePanel::refreshTimetableGrid);
    connect(m_timetableGrid, &QTableWidget::cellClicked, this, &TimetablePanel::onTimetableGridCellClicked);

    populateSampleEditableSchoolIfEmpty();
    setDataset(m_data);
    runAutoSolver();
}

void TimetablePanel::populateSampleEditableSchoolIfEmpty() {
    m_data.numDays = 5;
    m_data.periodsPerDay = 8;

    auto addCls = [&](const QString& id, const QString& name) {
        ClassGroupSpec c; c.id = id; c.name = name;
        m_data.classes.append(c);
    };
    addCls(QStringLiteral("cls_9a"), QStringLiteral("9-A"));
    addCls(QStringLiteral("cls_9b"), QStringLiteral("9-B"));
    addCls(QStringLiteral("cls_10a"), QStringLiteral("10-A"));

    auto addRoom = [&](const QString& id, const QString& name) {
        RoomSpec r; r.id = id; r.name = name;
        m_data.rooms.append(r);
    };
    addRoom(QStringLiteral("room_fenlab"), QStringLiteral("Fen Laboratuvarı"));
    addRoom(QStringLiteral("room_spor"), QStringLiteral("Spor Salonu"));

    auto addTch = [&](const QString& id, const QString& name, const QString& branch, int closedDay = -1) {
        TeacherSpec t;
        t.id = id;
        t.name = name;
        t.branch = branch;
        t.maxDailyHours = 6;
        t.ensureMatrixSize(5, 8);
        if (closedDay >= 0) {
            for (int p = 0; p < 8; ++p) t.setSlotClosed(closedDay, p, true);
        }
        m_data.teachers.append(t);
    };
    addTch(QStringLiteral("tch_mat"), QStringLiteral("Ahmet Yılmaz"), QStringLiteral("Matematik"), 4); // Cuma kapalı örnek kısıt!
    addTch(QStringLiteral("tch_edb"), QStringLiteral("Ayşe Kaya"), QStringLiteral("Türk Dili ve Edebiyatı"));
    addTch(QStringLiteral("tch_fiz"), QStringLiteral("Mehmet Demir"), QStringLiteral("Fizik"));
    addTch(QStringLiteral("tch_kim"), QStringLiteral("Zeynep Çelik"), QStringLiteral("Kimya"));
    addTch(QStringLiteral("tch_tar"), QStringLiteral("Mustafa Şahin"), QStringLiteral("Tarih"));
    addTch(QStringLiteral("tch_ing"), QStringLiteral("Elif Yıldız"), QStringLiteral("İngilizce"));
    addTch(QStringLiteral("tch_bed"), QStringLiteral("Burak Özkan"), QStringLiteral("Beden Eğitimi"));

    int colorIdx = 0;
    auto addAsg = [&](const QString& clsId, const QString& subj, const QString& tchId, int hrs, const QString& pat, const QString& roomId = QString()) {
        CourseAssignment a;
        a.id = CanvasElementData::createId();
        a.classId = clsId;
        a.subjectName = subj;
        a.teacherId = tchId;
        a.roomId = roomId;
        a.weeklyHours = hrs;
        a.blockPattern = pat;
        a.displayColor = subjectColorFromIndex(colorIdx++);
        m_data.assignments.append(a);
    };

    for (const auto& cls : m_data.classes) {
        addAsg(cls.id, QStringLiteral("Matematik"), QStringLiteral("tch_mat"), 6, QStringLiteral("2+2+2"));
        addAsg(cls.id, QStringLiteral("Edebiyat"), QStringLiteral("tch_edb"), 5, QStringLiteral("2+2+1"));
        addAsg(cls.id, QStringLiteral("Fizik"), QStringLiteral("tch_fiz"), 2, QStringLiteral("2"), QStringLiteral("room_fenlab"));
        addAsg(cls.id, QStringLiteral("Kimya"), QStringLiteral("tch_kim"), 2, QStringLiteral("2"), QStringLiteral("room_fenlab"));
        addAsg(cls.id, QStringLiteral("Tarih"), QStringLiteral("tch_tar"), 2, QStringLiteral("2"));
        addAsg(cls.id, QStringLiteral("İngilizce"), QStringLiteral("tch_ing"), 4, QStringLiteral("2+2"));
        addAsg(cls.id, QStringLiteral("Beden Eğitimi"), QStringLiteral("tch_bed"), 2, QStringLiteral("2"), QStringLiteral("room_spor"));
    }
}

void TimetablePanel::setDataset(const TimetableDataset& data) {
    m_updatingUi = true;
    m_data = data;
    m_daysCombo->setCurrentIndex(std::clamp(m_data.numDays - 5, 0, 2));
    m_periodsSpin->setValue(m_data.periodsPerDay);
    for (auto& t : m_data.teachers) {
        t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);
    }
    m_updatingUi = false;

    rebuildClassesList();
    rebuildRoomsList();
    rebuildTeachersList();
    rebuildAssignmentsTable();
    refreshViewEntityCombo();
    refreshTimetableGrid();
}

void TimetablePanel::onGridDimensionsChanged() {
    if (m_updatingUi) return;
    m_data.numDays = m_daysCombo->currentData().toInt();
    m_data.periodsPerDay = m_periodsSpin->value();
    for (auto& t : m_data.teachers) {
        t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);
    }
    rebuildAvailabilityTable();
    refreshTimetableGrid();
}

void TimetablePanel::rebuildClassesList() {
    m_classList->clear();
    m_assignClassCombo->clear();
    for (const auto& c : m_data.classes) {
        m_classList->addItem(c.name);
        m_assignClassCombo->addItem(c.name, c.id);
    }
}

void TimetablePanel::rebuildRoomsList() {
    m_roomList->clear();
    m_assignRoomCombo->clear();
    m_assignRoomCombo->addItem(QStringLiteral("(Sınıfın Kendi Dersliği)"), QString());
    for (const auto& r : m_data.rooms) {
        m_roomList->addItem(r.name);
        m_assignRoomCombo->addItem(r.name, r.id);
    }
}

void TimetablePanel::rebuildTeachersList() {
    m_teacherList->clear();
    m_assignTeacherCombo->clear();
    for (const auto& t : m_data.teachers) {
        const QString label = t.branch.isEmpty() ? t.name : QStringLiteral("%1 (%2)").arg(t.name, t.branch);
        m_teacherList->addItem(label);
        m_assignTeacherCombo->addItem(label, t.id);
    }
    if (!m_data.teachers.isEmpty() && m_teacherList->currentRow() < 0) {
        m_teacherList->setCurrentRow(0);
    }
    rebuildAvailabilityTable();
}

void TimetablePanel::onTeacherRowSelected(int row) {
    if (row < 0 || row >= m_data.teachers.size()) return;
    m_updatingUi = true;
    m_teacherMaxDailySpin->setValue(m_data.teachers[row].maxDailyHours);
    m_updatingUi = false;
    rebuildAvailabilityTable();
}

void TimetablePanel::rebuildAvailabilityTable() {
    m_availabilityTable->clear();
    m_availabilityTable->setRowCount(m_data.periodsPerDay);
    m_availabilityTable->setColumnCount(m_data.numDays);

    QStringList hHeaders;
    for (int d = 0; d < m_data.numDays; ++d) hHeaders << TimetableDataset::dayName(d);
    m_availabilityTable->setHorizontalHeaderLabels(hHeaders);

    QStringList vHeaders;
    for (int p = 0; p < m_data.periodsPerDay; ++p) vHeaders << QStringLiteral("%1. Saat").arg(p + 1);
    m_availabilityTable->setVerticalHeaderLabels(vHeaders);
    m_availabilityTable->horizontalHeader()->setSectionResizeMode(QHeaderView::Stretch);

    const int tRow = m_teacherList->currentRow();
    if (tRow < 0 || tRow >= m_data.teachers.size()) return;
    TeacherSpec& t = m_data.teachers[tRow];
    t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);

    for (int d = 0; d < m_data.numDays; ++d) {
        for (int p = 0; p < m_data.periodsPerDay; ++p) {
            const bool closed = t.isSlotClosed(d, p);
            auto* item = new QTableWidgetItem(closed ? QStringLiteral("KAPALI") : QStringLiteral("Açık"));
            item->setTextAlignment(Qt::AlignCenter);
            item->setBackground(closed ? QColor("#DC2626") : QColor("#16A34A"));
            item->setForeground(Qt::white);
            m_availabilityTable->setItem(p, d, item);
        }
    }
}

void TimetablePanel::onAvailabilityCellClicked(int row, int col) {
    const int tRow = m_teacherList->currentRow();
    if (tRow < 0 || tRow >= m_data.teachers.size()) return;
    TeacherSpec& t = m_data.teachers[tRow];
    t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);
    t.setSlotClosed(col, row, !t.isSlotClosed(col, row));
    rebuildAvailabilityTable();
}

void TimetablePanel::addClassGroup() {
    const QString name = m_newClassNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    ClassGroupSpec c;
    c.id = CanvasElementData::createId();
    c.name = name;
    m_data.classes.append(c);
    m_newClassNameEdit->clear();
    rebuildClassesList();
    refreshViewEntityCombo();
}

void TimetablePanel::removeSelectedClassGroup() {
    const int row = m_classList->currentRow();
    if (row < 0 || row >= m_data.classes.size()) return;
    const QString id = m_data.classes[row].id;
    m_data.classes.removeAt(row);
    m_data.assignments.erase(
        std::remove_if(m_data.assignments.begin(), m_data.assignments.end(),
                       [&](const CourseAssignment& a) { return a.classId == id; }),
        m_data.assignments.end());
    rebuildClassesList();
    rebuildAssignmentsTable();
    refreshViewEntityCombo();
}

void TimetablePanel::addRoom() {
    const QString name = m_newRoomNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    RoomSpec r;
    r.id = CanvasElementData::createId();
    r.name = name;
    m_data.rooms.append(r);
    m_newRoomNameEdit->clear();
    rebuildRoomsList();
    refreshViewEntityCombo();
}

void TimetablePanel::removeSelectedRoom() {
    const int row = m_roomList->currentRow();
    if (row < 0 || row >= m_data.rooms.size()) return;
    m_data.rooms.removeAt(row);
    rebuildRoomsList();
    refreshViewEntityCombo();
}

void TimetablePanel::addTeacher() {
    const QString name = m_newTeacherNameEdit->text().trimmed();
    if (name.isEmpty()) return;
    TeacherSpec t;
    t.id = CanvasElementData::createId();
    t.name = name;
    t.branch = m_newTeacherBranchEdit->text().trimmed();
    t.maxDailyHours = m_teacherMaxDailySpin->value();
    t.ensureMatrixSize(m_data.numDays, m_data.periodsPerDay);
    m_data.teachers.append(t);
    m_newTeacherNameEdit->clear();
    m_newTeacherBranchEdit->clear();
    rebuildTeachersList();
    m_teacherList->setCurrentRow(m_data.teachers.size() - 1);
    refreshViewEntityCombo();
}

void TimetablePanel::removeSelectedTeacher() {
    const int row = m_teacherList->currentRow();
    if (row < 0 || row >= m_data.teachers.size()) return;
    const QString id = m_data.teachers[row].id;
    m_data.teachers.removeAt(row);
    m_data.assignments.erase(
        std::remove_if(m_data.assignments.begin(), m_data.assignments.end(),
                       [&](const CourseAssignment& a) { return a.teacherId == id; }),
        m_data.assignments.end());
    rebuildTeachersList();
    rebuildAssignmentsTable();
    refreshViewEntityCombo();
}

void TimetablePanel::addCourseAssignment() {
    if (m_assignClassCombo->count() == 0 || m_assignTeacherCombo->count() == 0) {
        QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("Önce sınıf ve öğretmen ekleyin."));
        return;
    }
    CourseAssignment a;
    a.id = CanvasElementData::createId();
    a.classId = m_assignClassCombo->currentData().toString();
    a.teacherId = m_assignTeacherCombo->currentData().toString();
    a.roomId = m_assignRoomCombo->currentData().toString();
    a.subjectName = m_assignSubjectEdit->text().trimmed();
    if (a.subjectName.isEmpty()) {
        const TeacherSpec* t = m_data.findTeacher(a.teacherId);
        a.subjectName = (t && !t->branch.isEmpty()) ? t->branch : QStringLiteral("Ders");
    }
    a.weeklyHours = m_assignHoursSpin->value();
    a.blockPattern = m_assignPatternCombo->currentText().trimmed();
    a.displayColor = subjectColorFromIndex(m_data.assignments.size());

    m_data.assignments.append(a);
    rebuildAssignmentsTable();
}

void TimetablePanel::removeSelectedAssignment() {
    const int row = m_assignmentsTable->currentRow();
    if (row < 0 || row >= m_data.assignments.size()) return;
    m_data.assignments.removeAt(row);
    rebuildAssignmentsTable();
}

void TimetablePanel::rebuildAssignmentsTable() {
    m_assignmentsTable->setRowCount(m_data.assignments.size());
    for (int r = 0; r < m_data.assignments.size(); ++r) {
        const auto& a = m_data.assignments[r];
        const auto* cls = m_data.findClass(a.classId);
        const auto* tch = m_data.findTeacher(a.teacherId);
        m_assignmentsTable->setItem(r, 0, new QTableWidgetItem(cls ? cls->name : a.classId));
        m_assignmentsTable->setItem(r, 1, new QTableWidgetItem(a.subjectName));
        m_assignmentsTable->setItem(r, 2, new QTableWidgetItem(tch ? tch->name : a.teacherId));
        m_assignmentsTable->setItem(r, 3, new QTableWidgetItem(QString::number(a.weeklyHours)));
        m_assignmentsTable->setItem(r, 4, new QTableWidgetItem(a.blockPattern));
    }
}

void TimetablePanel::runAutoSolver() {
    const TimetableSolveResult res = TimetableSolver::solve(m_data, 3500, 42);
    m_data.placedBlocks = res.placedBlocks;
    m_selectedSwapBlockId.clear();
    m_solverStatusLabel->setText(res.summaryMessage);
    m_solverStatusLabel->setStyleSheet(res.success
        ? QStringLiteral("color: #16A34A; font-weight: 700;")
        : QStringLiteral("color: #D97706; font-weight: 700;"));
    refreshTimetableGrid();
}

void TimetablePanel::refreshViewEntityCombo() {
    m_updatingUi = true;
    m_viewEntityCombo->clear();
    const int mode = m_viewModeCombo->currentIndex();
    if (mode == 0) {
        for (const auto& c : m_data.classes) m_viewEntityCombo->addItem(c.name, c.id);
    } else if (mode == 1) {
        for (const auto& t : m_data.teachers) m_viewEntityCombo->addItem(t.name, t.id);
    } else {
        for (const auto& r : m_data.rooms) m_viewEntityCombo->addItem(r.name, r.id);
    }
    m_updatingUi = false;
    refreshTimetableGrid();
}

void TimetablePanel::refreshTimetableGrid() {
    if (m_updatingUi) return;

    m_timetableGrid->clear();
    m_timetableGrid->setRowCount(m_data.periodsPerDay);
    m_timetableGrid->setColumnCount(m_data.numDays);

    QStringList hHeaders;
    for (int d = 0; d < m_data.numDays; ++d) hHeaders << TimetableDataset::dayName(d);
    m_timetableGrid->setHorizontalHeaderLabels(hHeaders);

    QStringList vHeaders;
    for (int p = 0; p < m_data.periodsPerDay; ++p) vHeaders << QStringLiteral("%1. Ders").arg(p + 1);
    m_timetableGrid->setVerticalHeaderLabels(vHeaders);

    const int mode = m_viewModeCombo->currentIndex();
    const QString entityId = m_viewEntityCombo->currentData().toString();

    // If Teacher View, mark closed slots first
    if (mode == 1) {
        if (const TeacherSpec* t = m_data.findTeacher(entityId)) {
            for (int d = 0; d < m_data.numDays; ++d) {
                for (int p = 0; p < m_data.periodsPerDay; ++p) {
                    if (t->isSlotClosed(d, p)) {
                        auto* closedItem = new QTableWidgetItem(QStringLiteral("KAPALI"));
                        closedItem->setTextAlignment(Qt::AlignCenter);
                        closedItem->setBackground(QColor(239, 68, 68, 70));
                        m_timetableGrid->setItem(p, d, closedItem);
                    }
                }
            }
        }
    }

    for (const auto& b : m_data.placedBlocks) {
        bool match = false;
        if (mode == 0 && b.classId == entityId) match = true;
        else if (mode == 1 && b.teacherId == entityId) match = true;
        else if (mode == 2 && b.roomId == entityId) match = true;
        if (!match) continue;

        const ClassGroupSpec* cls = m_data.findClass(b.classId);
        const TeacherSpec* tch = m_data.findTeacher(b.teacherId);
        const RoomSpec* rm = m_data.findRoom(b.roomId);

        QString cellText = b.subjectName;
        if (mode == 0 && tch) {
            cellText += QStringLiteral("\n(") + tch->name + QLatin1Char(')');
        } else if (mode == 1 && cls) {
            cellText += QStringLiteral("\n[Sınıf: ") + cls->name + QLatin1Char(']');
        } else if (mode == 2 && cls) {
            cellText += QStringLiteral("\n[") + cls->name + QStringLiteral(" - ") + (tch ? tch->name : QString()) + QLatin1Char(']');
        }
        if (rm && mode != 2) {
            cellText += QStringLiteral("\n{") + rm->name + QLatin1Char('}');
        }

        for (int p = b.startPeriod; p < b.startPeriod + b.duration && p < m_data.periodsPerDay; ++p) {
            auto* item = new QTableWidgetItem(cellText);
            item->setTextAlignment(Qt::AlignCenter);
            item->setData(Qt::UserRole, b.blockId);
            QColor bg = b.displayColor;
            if (b.blockId == m_selectedSwapBlockId) {
                bg = QColor("#F59E0B"); // Highlighted for swap/move
            }
            item->setBackground(bg);
            item->setForeground(Qt::white);
            m_timetableGrid->setItem(p, b.day, item);
        }
    }
}

void TimetablePanel::onTimetableGridCellClicked(int row, int col) {
    QTableWidgetItem* clickedItem = m_timetableGrid->item(row, col);
    const QString clickedBlockId = clickedItem ? clickedItem->data(Qt::UserRole).toString() : QString();

    if (m_selectedSwapBlockId.isEmpty()) {
        if (!clickedBlockId.isEmpty()) {
            m_selectedSwapBlockId = clickedBlockId;
            m_swapHintLabel->setText(QStringLiteral("Taşınacak ders seçildi. Şimdi taşımak veya takas etmek istediğiniz hedef gün/saate tıklayın."));
            refreshTimetableGrid();
        }
        return;
    }

    if (clickedBlockId == m_selectedSwapBlockId) {
        m_selectedSwapBlockId.clear();
        m_swapHintLabel->setText(QStringLiteral("Seçim iptal edildi."));
        refreshTimetableGrid();
        return;
    }

    int srcIdx = -1;
    for (int i = 0; i < m_data.placedBlocks.size(); ++i) {
        if (m_data.placedBlocks[i].blockId == m_selectedSwapBlockId) {
            srcIdx = i;
            break;
        }
    }
    if (srcIdx < 0) {
        m_selectedSwapBlockId.clear();
        refreshTimetableGrid();
        return;
    }

    PlacedLessonBlock srcBlock = m_data.placedBlocks[srcIdx];
    QString errReason;

    if (clickedBlockId.isEmpty()) {
        // Move to empty slot
        if (TimetableSolver::canPlaceBlock(m_data, m_data.placedBlocks, srcBlock, col, row, srcBlock.blockId, &errReason)) {
            m_data.placedBlocks[srcIdx].day = col;
            m_data.placedBlocks[srcIdx].startPeriod = row;
            m_selectedSwapBlockId.clear();
            m_swapHintLabel->setText(QStringLiteral("Ders başarıyla yeni saate taşındı (Sıfır çakışma)."));
            refreshTimetableGrid();
        } else {
            QMessageBox::warning(this, QStringLiteral("Çakışma Uyarısı"),
                                 QStringLiteral("Bu saate taşınamaz:\n") + errReason);
        }
        return;
    }

    // Swap with target block
    int dstIdx = -1;
    for (int i = 0; i < m_data.placedBlocks.size(); ++i) {
        if (m_data.placedBlocks[i].blockId == clickedBlockId) {
            dstIdx = i;
            break;
        }
    }
    if (dstIdx >= 0) {
        PlacedLessonBlock dstBlock = m_data.placedBlocks[dstIdx];
        QVector<PlacedLessonBlock> reduced = m_data.placedBlocks;
        reduced.removeAt(std::max(srcIdx, dstIdx));
        reduced.removeAt(std::min(srcIdx, dstIdx));

        if (TimetableSolver::canPlaceBlock(m_data, reduced, srcBlock, dstBlock.day, dstBlock.startPeriod, QString(), &errReason) &&
            TimetableSolver::canPlaceBlock(m_data, reduced, dstBlock, srcBlock.day, srcBlock.startPeriod, QString(), &errReason)) {
            m_data.placedBlocks[srcIdx].day = dstBlock.day;
            m_data.placedBlocks[srcIdx].startPeriod = dstBlock.startPeriod;
            m_data.placedBlocks[dstIdx].day = srcBlock.day;
            m_data.placedBlocks[dstIdx].startPeriod = srcBlock.startPeriod;
            m_selectedSwapBlockId.clear();
            m_swapHintLabel->setText(QStringLiteral("İki ders bloğu başarıyla yer değiştirdi (Sıfır çakışma)."));
            refreshTimetableGrid();
        } else {
            QMessageBox::warning(this, QStringLiteral("Takas Çakışma Uyarısı"),
                                 QStringLiteral("Bu iki ders yer değiştirilemez:\n") + errReason);
        }
    }
}

void TimetablePanel::saveProjectDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Ders Dağıtım Programını Kaydet"),
        QStringLiteral("OkulDersProgrami.dersprog"),
        QStringLiteral("Ders Programı (*.dersprog)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".dersprog"), Qt::CaseInsensitive)) path += QStringLiteral(".dersprog");
    QString err;
    if (!TimetableDataset::saveToFile(m_data, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

void TimetablePanel::openProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Ders Dağıtım Programı Aç"), QString(),
        QStringLiteral("Ders Programı (*.dersprog)"));
    if (path.isEmpty()) return;
    TimetableDataset loaded;
    QString err;
    if (TimetableDataset::loadFromFile(path, loaded, &err)) {
        setDataset(loaded);
    } else {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    }
}

void TimetablePanel::paintEntityTimetablePage(
    QPainter* painter,
    const QRectF& pageRect,
    int viewMode,
    const QString& entityId,
    const QString& entityTitle) const {
    painter->save();
    painter->fillRect(pageRect, Qt::white);

    const double pad = pageRect.width() * 0.04;
    const QRectF content = pageRect.adjusted(pad, pad, -pad, -pad);

    QFont titleFont(QStringLiteral("DejaVu Sans"));
    titleFont.setPixelSize(std::max(18, static_cast<int>(content.height() * 0.032)));
    titleFont.setBold(true);
    painter->setFont(titleFont);
    painter->setPen(QColor(15, 23, 42));

    const QString headerTitle = QStringLiteral("%1 — %2").arg(m_data.schoolTitle, entityTitle);
    painter->drawText(QRectF(content.left(), content.top(), content.width(), content.height() * 0.08),
                      Qt::AlignCenter, headerTitle);

    const QRectF gridRect(content.left(), content.top() + content.height() * 0.10,
                          content.width(), content.height() * 0.86);
    const int cols = m_data.numDays + 1;
    const int rows = m_data.periodsPerDay + 1;
    const double cellW = gridRect.width() / cols;
    const double cellH = gridRect.height() / rows;

    QFont cellFont(QStringLiteral("DejaVu Sans"));
    cellFont.setPixelSize(std::max(10, static_cast<int>(cellH * 0.22)));
    QFont boldCell = cellFont;
    boldCell.setBold(true);

    // Header Row & Period Column
    for (int c = 0; c < cols; ++c) {
        const QRectF r(gridRect.left() + c * cellW, gridRect.top(), cellW, cellH);
        painter->fillRect(r, QColor(226, 232, 240));
        painter->setPen(QPen(QColor(100, 116, 139), 1.5));
        painter->drawRect(r);
        painter->setFont(boldCell);
        painter->setPen(QColor(15, 23, 42));
        painter->drawText(r, Qt::AlignCenter, c == 0 ? QStringLiteral("Saat / Gün") : TimetableDataset::dayName(c - 1));
    }

    for (int p = 0; p < m_data.periodsPerDay; ++p) {
        const QRectF r(gridRect.left(), gridRect.top() + (p + 1) * cellH, cellW, cellH);
        painter->fillRect(r, QColor(241, 245, 249));
        painter->setPen(QPen(QColor(100, 116, 139), 1.5));
        painter->drawRect(r);
        painter->setFont(boldCell);
        painter->setPen(QColor(15, 23, 42));
        painter->drawText(r, Qt::AlignCenter, QStringLiteral("%1. Ders").arg(p + 1));

        for (int d = 0; d < m_data.numDays; ++d) {
            const QRectF cr(gridRect.left() + (d + 1) * cellW, gridRect.top() + (p + 1) * cellH, cellW, cellH);
            painter->setPen(QPen(QColor(148, 163, 184), 1.0));
            painter->drawRect(cr);
        }
    }

    // Populate lesson blocks
    painter->setFont(cellFont);
    for (const auto& b : m_data.placedBlocks) {
        bool match = false;
        if (viewMode == 0 && b.classId == entityId) match = true;
        else if (viewMode == 1 && b.teacherId == entityId) match = true;
        else if (viewMode == 2 && b.roomId == entityId) match = true;
        if (!match) continue;

        const ClassGroupSpec* cls = m_data.findClass(b.classId);
        const TeacherSpec* tch = m_data.findTeacher(b.teacherId);
        const QString subLine = (viewMode == 0 && tch) ? tch->name : (cls ? cls->name : QString());
        const QString text = subLine.isEmpty() ? b.subjectName : (b.subjectName + QLatin1Char('\n') + subLine);

        for (int p = b.startPeriod; p < b.startPeriod + b.duration && p < m_data.periodsPerDay; ++p) {
            const QRectF cr(gridRect.left() + (b.day + 1) * cellW,
                            gridRect.top() + (p + 1) * cellH,
                            cellW, cellH);
            painter->fillRect(cr.adjusted(2, 2, -2, -2), b.displayColor.lighter(165));
            painter->setPen(QColor(15, 23, 42));
            painter->drawText(cr.adjusted(4, 2, -4, -2), Qt::AlignCenter | Qt::TextWordWrap, text);
        }
    }

    painter->restore();
}

void TimetablePanel::exportAllToPdfDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Tüm Sınıf ve Öğretmen Programlarını PDF Kaydet"),
        QStringLiteral("Okul_Ders_Programlari.pdf"),
        QStringLiteral("PDF Belgesi (*.pdf)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".pdf"), Qt::CaseInsensitive)) path += QStringLiteral(".pdf");

    QPdfWriter writer(path);
    writer.setResolution(300);
    writer.setPageLayout(QPageLayout(QPageSize(QPageSize::A4), QPageLayout::Landscape, QMarginsF(0, 0, 0, 0)));

    QPainter painter(&writer);
    if (!painter.isActive()) return;

    bool firstPage = true;
    for (const auto& c : m_data.classes) {
        if (!firstPage) writer.newPage();
        firstPage = false;
        paintEntityTimetablePage(&painter, QRectF(0, 0, writer.width(), writer.height()),
                                 0, c.id, QStringLiteral("Sınıf: ") + c.name);
    }
    for (const auto& t : m_data.teachers) {
        if (!firstPage) writer.newPage();
        firstPage = false;
        paintEntityTimetablePage(&painter, QRectF(0, 0, writer.width(), writer.height()),
                                 1, t.id, QStringLiteral("Öğretmen: ") + t.name);
    }
    painter.end();
    QMessageBox::information(this, QStringLiteral("PDF Hazır"),
                             QStringLiteral("Tüm sınıf ve öğretmen ders programları PDF olarak kaydedildi:\n") + path);
}

void TimetablePanel::printCurrentTimetableDialog() {
    QPrinter printer(QPrinter::HighResolution);
    printer.setPageOrientation(QPageLayout::Landscape);
    QPrintDialog dlg(&printer, this);
    dlg.setWindowTitle(QStringLiteral("Ders Programını Yazdır"));
    if (dlg.exec() == QDialog::Accepted) {
        QPainter painter(&printer);
        if (painter.isActive()) {
            paintEntityTimetablePage(
                &painter,
                QRectF(0, 0, printer.width(), printer.height()),
                m_viewModeCombo->currentIndex(),
                m_viewEntityCombo->currentData().toString(),
                m_viewEntityCombo->currentText());
        }
    }
}

} // namespace OkulToren
