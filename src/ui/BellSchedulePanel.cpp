#include "ui/BellSchedulePanel.hpp"
#include "models/DocumentModels.hpp"

#include <QFileDialog>
#include <QFileInfo>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QMessageBox>
#include <QPushButton>
#include <QSplitter>
#include <QTimeEdit>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

BellSchedulePanel::BellSchedulePanel(
    AudioEngine* audioEngine,
    BellScheduleEngine* bellEngine,
    QWidget* parent)
    : QWidget(parent), m_audio(audioEngine), m_bellEngine(bellEngine) {
    auto* root = new QHBoxLayout(this);
    root->setContentsMargins(10, 10, 10, 10);
    root->setSpacing(10);

    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split);

    // =========================================================================
    // LEFT: Manual Lesson & Bell Schedule Table (7 / 8 / 10+ Periods)
    // =========================================================================
    auto* leftPane = new QWidget(split);
    auto* leftV = new QVBoxLayout(leftPane);
    leftV->setContentsMargins(0, 0, 0, 0);
    leftV->setSpacing(8);

    // Plan header + quick period count buttons
    auto* topCard = new QGroupBox(QStringLiteral("Ders Programı ve Zil Ayarları"), leftPane);
    auto* topV = new QVBoxLayout(topCard);

    auto* row1 = new QHBoxLayout();
    m_planNameEdit = new QLineEdit(QStringLiteral("Okul Zil Programı"), topCard);
    m_chkPlanActive = new QCheckBox(QStringLiteral("Zil Planı Aktif"), topCard);
    m_chkPlanActive->setStyleSheet(QStringLiteral("font-weight: 700; color: #16A34A;"));

    auto* btnSavePlan = new QPushButton(QStringLiteral("Planı Kaydet (.zil)"), topCard);
    auto* btnLoadPlan = new QPushButton(QStringLiteral("Plan Aç..."), topCard);

    row1->addWidget(new QLabel(QStringLiteral("Plan Adı:"), topCard));
    row1->addWidget(m_planNameEdit, 1);
    row1->addWidget(m_chkPlanActive);
    row1->addWidget(btnSavePlan);
    row1->addWidget(btnLoadPlan);
    topV->addLayout(row1);

    // Day selection row
    auto* daysRow = new QHBoxLayout();
    m_chkEveryDay = new QCheckBox(QStringLiteral("Her Gün"), topCard);
    m_chkEveryDay->setStyleSheet(QStringLiteral("font-weight: 600;"));
    daysRow->addWidget(new QLabel(QStringLiteral("Çalacağı Günler:"), topCard));
    daysRow->addWidget(m_chkEveryDay);

    const QStringList dayLabels = {
        QStringLiteral("Pzt"), QStringLiteral("Sal"), QStringLiteral("Çar"),
        QStringLiteral("Per"), QStringLiteral("Cum"), QStringLiteral("Cmt"), QStringLiteral("Paz")
    };
    for (int i = 0; i < 7; ++i) {
        m_dayChecks[static_cast<size_t>(i)] = new QCheckBox(dayLabels[i], topCard);
        daysRow->addWidget(m_dayChecks[static_cast<size_t>(i)]);
        connect(m_dayChecks[static_cast<size_t>(i)], &QCheckBox::toggled, this, &BellSchedulePanel::syncPlanFromUi);
    }
    daysRow->addStretch(1);
    topV->addLayout(daysRow);

    // Global Entry & Exit Bell Sounds
    auto* bellSoundForm = new QFormLayout();
    auto* entryRow = new QHBoxLayout();
    m_entryBellEdit = new QLineEdit(topCard);
    m_entryBellEdit->setPlaceholderText(QStringLiteral("Ders giriş zili ses dosyası seçin (MP3 / WAV / OGG)..."));
    auto* btnPickEntry = new QPushButton(QStringLiteral("Seç..."), topCard);
    auto* btnTestEntry = new QPushButton(QStringLiteral("Dene"), topCard);
    entryRow->addWidget(m_entryBellEdit, 1);
    entryRow->addWidget(btnPickEntry);
    entryRow->addWidget(btnTestEntry);

    auto* exitRow = new QHBoxLayout();
    m_exitBellEdit = new QLineEdit(topCard);
    m_exitBellEdit->setPlaceholderText(QStringLiteral("Teneffüs / çıkış zili ses dosyası seçin (MP3 / WAV / OGG)..."));
    auto* btnPickExit = new QPushButton(QStringLiteral("Seç..."), topCard);
    auto* btnTestExit = new QPushButton(QStringLiteral("Dene"), topCard);
    exitRow->addWidget(m_exitBellEdit, 1);
    exitRow->addWidget(btnPickExit);
    exitRow->addWidget(btnTestExit);

    bellSoundForm->addRow(QStringLiteral("Genel Giriş Zili:"), entryRow);
    bellSoundForm->addRow(QStringLiteral("Genel Çıkış Zili:"), exitRow);
    topV->addLayout(bellSoundForm);
    leftV->addWidget(topCard);

    // Period count presets + table
    auto* tableCard = new QGroupBox(QStringLiteral("Ders Saatleri (Giriş ve Çıkış Saatlerini Elle Düzenleyin)"), leftPane);
    auto* tblV = new QVBoxLayout(tableCard);

    auto* countRow = new QHBoxLayout();
    auto* btn7 = new QPushButton(QStringLiteral("7 Ders"), tableCard);
    auto* btn8 = new QPushButton(QStringLiteral("8 Ders"), tableCard);
    auto* btn10 = new QPushButton(QStringLiteral("10 Ders"), tableCard);
    auto* btn12 = new QPushButton(QStringLiteral("12 Ders"), tableCard);
    auto* btnAddRow = new QPushButton(QStringLiteral("+ Ders Ekle"), tableCard);
    auto* btnDelRow = new QPushButton(QStringLiteral("Seçili Dersi Sil"), tableCard);
    countRow->addWidget(new QLabel(QStringLiteral("Hızlı Ders Sayısı:"), tableCard));
    countRow->addWidget(btn7);
    countRow->addWidget(btn8);
    countRow->addWidget(btn10);
    countRow->addWidget(btn12);
    countRow->addStretch(1);
    countRow->addWidget(btnAddRow);
    countRow->addWidget(btnDelRow);
    tblV->addLayout(countRow);

    m_table = new QTableWidget(0, 6, tableCard);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("Aktif"),
        QStringLiteral("Ders Adı"),
        QStringLiteral("Giriş Saati"),
        QStringLiteral("Çıkış Saati"),
        QStringLiteral("Özel Giriş Zili"),
        QStringLiteral("Özel Çıkış Zili")
    });
    m_table->horizontalHeader()->setSectionResizeMode(1, QHeaderView::Stretch);
    m_table->setColumnWidth(0, 56);
    m_table->setColumnWidth(2, 110);
    m_table->setColumnWidth(3, 110);
    m_table->setColumnWidth(4, 150);
    m_table->setColumnWidth(5, 150);
    tblV->addWidget(m_table, 1);
    leftV->addWidget(tableCard, 1);

    // =========================================================================
    // RIGHT: Live Clock Status + Imported Audio & Saygı Duruşu Player
    // =========================================================================
    auto* rightPane = new QWidget(split);
    rightPane->setMinimumWidth(340);
    rightPane->setMaximumWidth(420);
    auto* rightV = new QVBoxLayout(rightPane);
    rightV->setContentsMargins(0, 0, 0, 0);
    rightV->setSpacing(10);

    auto* clockGroup = new QGroupBox(QStringLiteral("Canlı Saat ve Sıradaki Zil"), rightPane);
    auto* clockV = new QVBoxLayout(clockGroup);
    m_clockLabel = new QLabel(QTime::currentTime().toString(QStringLiteral("HH:mm:ss")), clockGroup);
    m_clockLabel->setAlignment(Qt::AlignCenter);
    m_clockLabel->setStyleSheet(QStringLiteral("font-size: 34px; font-weight: 700; padding: 8px; border-radius: 6px;"));
    m_nextBellLabel = new QLabel(QStringLiteral("Zil planı pasif"), clockGroup);
    m_nextBellLabel->setWordWrap(true);
    m_nextBellLabel->setAlignment(Qt::AlignCenter);
    clockV->addWidget(m_clockLabel);
    clockV->addWidget(m_nextBellLabel);
    rightV->addWidget(clockGroup);

    // Imported-Audio Saygı Duruşu & İstiklal Marşı Player (no hardcoded tones!)
    auto* audioGroup = new QGroupBox(QStringLiteral("İçe Aktarılan Saygı Duruşu ve Ses Oynatıcı"), rightPane);
    auto* audioV = new QVBoxLayout(audioGroup);

    auto* silAudioRow = new QHBoxLayout();
    m_silenceAudioEdit = new QLineEdit(audioGroup);
    m_silenceAudioEdit->setPlaceholderText(QStringLiteral("Saygı duruşu / siren ses dosyası (isteğe bağlı)..."));
    auto* btnPickSil = new QPushButton(QStringLiteral("Seç..."), audioGroup);
    silAudioRow->addWidget(m_silenceAudioEdit, 1);
    silAudioRow->addWidget(btnPickSil);

    auto* antAudioRow = new QHBoxLayout();
    m_anthemAudioEdit = new QLineEdit(audioGroup);
    m_anthemAudioEdit->setPlaceholderText(QStringLiteral("İstiklal Marşı / ses dosyası seçin..."));
    auto* btnPickAnt = new QPushButton(QStringLiteral("Seç..."), audioGroup);
    antAudioRow->addWidget(m_anthemAudioEdit, 1);
    antAudioRow->addWidget(btnPickAnt);

    auto* durRow = new QHBoxLayout();
    m_silenceSecSpin = new QSpinBox(audioGroup);
    m_silenceSecSpin->setRange(5, 600);
    m_silenceSecSpin->setValue(60);
    m_silenceSecSpin->setSuffix(QStringLiteral(" sn"));
    m_chkAnthemAfterSilence = new QCheckBox(QStringLiteral("Bitince İstiklal Marşı'nı çal"), audioGroup);
    m_chkAnthemAfterSilence->setChecked(true);
    durRow->addWidget(new QLabel(QStringLiteral("Süre:"), audioGroup));
    durRow->addWidget(m_silenceSecSpin);
    durRow->addWidget(m_chkAnthemAfterSilence, 1);

    m_silenceStatusLabel = new QLabel(QStringLiteral("HAZIR"), audioGroup);
    m_silenceStatusLabel->setAlignment(Qt::AlignCenter);
    m_silenceStatusLabel->setStyleSheet(QStringLiteral("font-size: 20px; font-weight: 700; padding: 6px;"));
    m_silenceProgress = new QProgressBar(audioGroup);
    m_silenceProgress->setValue(0);

    auto* actionRow1 = new QHBoxLayout();
    auto* btnStartSil = new QPushButton(QStringLiteral("Saygı Duruşu Başlat"), audioGroup);
    btnStartSil->setStyleSheet(QStringLiteral("background-color: #DC2626; color: white; font-weight: 600;"));
    auto* btnPlayAnt = new QPushButton(QStringLiteral("Marşı / Sesi Çal"), audioGroup);
    btnPlayAnt->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: 600;"));
    auto* btnStopAudio = new QPushButton(QStringLiteral("Sesi Durdur"), audioGroup);
    actionRow1->addWidget(btnStartSil, 1);
    actionRow1->addWidget(btnPlayAnt, 1);

    m_audioStatusLabel = new QLabel(QStringLiteral("Ses durumu: Hazır"), audioGroup);
    m_audioStatusLabel->setWordWrap(true);

    audioV->addWidget(new QLabel(QStringLiteral("Saygı Duruşu / Siren Dosyası:"), audioGroup));
    audioV->addLayout(silAudioRow);
    audioV->addWidget(new QLabel(QStringLiteral("İstiklal Marşı / Ana Ses Dosyası:"), audioGroup));
    audioV->addLayout(antAudioRow);
    audioV->addLayout(durRow);
    audioV->addWidget(m_silenceStatusLabel);
    audioV->addWidget(m_silenceProgress);
    audioV->addLayout(actionRow1);
    audioV->addWidget(btnStopAudio);
    audioV->addWidget(m_audioStatusLabel);
    rightV->addWidget(audioGroup);
    rightV->addStretch(1);

    split->setStretchFactor(0, 3);
    split->setStretchFactor(1, 1);

    // =========================================================================
    // Connections
    // =========================================================================
    connect(m_planNameEdit, &QLineEdit::editingFinished, this, &BellSchedulePanel::syncPlanFromUi);
    connect(m_chkPlanActive, &QCheckBox::toggled, this, &BellSchedulePanel::syncPlanFromUi);
    connect(m_chkEveryDay, &QCheckBox::toggled, this, [this](bool everyDay) {
        for (auto* chk : m_dayChecks) chk->setEnabled(!everyDay);
        syncPlanFromUi();
    });

    connect(btnPickEntry, &QPushButton::clicked, this, [this]() {
        const QString p = QFileDialog::getOpenFileName(this, QStringLiteral("Giriş Zili Ses Dosyası"), QString(),
                                                       QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        if (!p.isEmpty()) {
            m_entryBellEdit->setText(p);
            syncPlanFromUi();
        }
    });
    connect(btnTestEntry, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playFile(m_entryBellEdit->text().trimmed(), QStringLiteral("Giriş Zili"));
    });

    connect(btnPickExit, &QPushButton::clicked, this, [this]() {
        const QString p = QFileDialog::getOpenFileName(this, QStringLiteral("Çıkış Zili Ses Dosyası"), QString(),
                                                       QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        if (!p.isEmpty()) {
            m_exitBellEdit->setText(p);
            syncPlanFromUi();
        }
    });
    connect(btnTestExit, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playFile(m_exitBellEdit->text().trimmed(), QStringLiteral("Çıkış Zili"));
    });

    connect(btn7, &QPushButton::clicked, this, [this]() { setPeriodCount(7); });
    connect(btn8, &QPushButton::clicked, this, [this]() { setPeriodCount(8); });
    connect(btn10, &QPushButton::clicked, this, [this]() { setPeriodCount(10); });
    connect(btn12, &QPushButton::clicked, this, [this]() { setPeriodCount(12); });
    connect(btnAddRow, &QPushButton::clicked, this, &BellSchedulePanel::addSinglePeriod);
    connect(btnDelRow, &QPushButton::clicked, this, &BellSchedulePanel::removeSelectedPeriod);

    connect(btnSavePlan, &QPushButton::clicked, this, [this]() {
        syncPlanFromUi();
        QString path = QFileDialog::getSaveFileName(this, QStringLiteral("Zil Planını Kaydet"),
                                                  QStringLiteral("OkulZilPlani.zil"),
                                                  QStringLiteral("Zil Planı (*.zil)"));
        if (path.isEmpty()) return;
        if (!path.endsWith(QStringLiteral(".zil"), Qt::CaseInsensitive)) path += QStringLiteral(".zil");
        QString err;
        if (!BellScheduleEngine::savePlanToFile(m_plan, path, &err)) {
            QMessageBox::warning(this, QStringLiteral("Hata"), err);
        }
    });

    connect(btnLoadPlan, &QPushButton::clicked, this, [this]() {
        const QString path = QFileDialog::getOpenFileName(this, QStringLiteral("Zil Planı Aç"), QString(),
                                                          QStringLiteral("Zil Planı (*.zil)"));
        if (path.isEmpty()) return;
        BellSchedulePlan loaded;
        QString err;
        if (BellScheduleEngine::loadPlanFromFile(path, loaded, &err)) {
            setPlan(loaded);
        } else {
            QMessageBox::warning(this, QStringLiteral("Hata"), err);
        }
    });

    // Imported audio Silence & Anthem controls
    connect(btnPickSil, &QPushButton::clicked, this, [this]() {
        const QString p = QFileDialog::getOpenFileName(this, QStringLiteral("Saygı Duruşu / Siren Sesi Seç"), QString(),
                                                       QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        if (!p.isEmpty()) m_silenceAudioEdit->setText(p);
    });
    connect(btnPickAnt, &QPushButton::clicked, this, [this]() {
        const QString p = QFileDialog::getOpenFileName(this, QStringLiteral("İstiklal Marşı / Ses Dosyası Seç"), QString(),
                                                       QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        if (!p.isEmpty()) m_anthemAudioEdit->setText(p);
    });
    connect(btnStartSil, &QPushButton::clicked, this, [this]() {
        if (!m_audio) return;
        m_audio->startMomentOfSilence(
            m_silenceSecSpin->value(),
            m_silenceAudioEdit->text().trimmed(),
            m_chkAnthemAfterSilence->isChecked() ? m_anthemAudioEdit->text().trimmed() : QString());
    });
    connect(btnPlayAnt, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playFile(m_anthemAudioEdit->text().trimmed(), QStringLiteral("İstiklal Marşı"));
    });
    connect(btnStopAudio, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->stopAll();
        m_silenceStatusLabel->setText(QStringLiteral("HAZIR"));
        m_silenceProgress->setValue(0);
    });

    if (m_audio) {
        connect(m_audio, &AudioEngine::statusChanged, this, [this](const QString& st, bool) {
            m_audioStatusLabel->setText(QStringLiteral("Ses durumu: ") + st);
        });
        connect(m_audio, &AudioEngine::silenceTick, this, [this](int rem, int total) {
            m_silenceStatusLabel->setText(QStringLiteral("SAYGI DURUŞU  %1:%2")
                                              .arg(rem / 60, 2, 10, QLatin1Char('0'))
                                              .arg(rem % 60, 2, 10, QLatin1Char('0')));
            m_silenceProgress->setMaximum(std::max(1, total));
            m_silenceProgress->setValue(total - rem);
        });
        connect(m_audio, &AudioEngine::silenceFinished, this, [this](bool launchingAnthem) {
            m_silenceStatusLabel->setText(launchingAnthem ? QStringLiteral("İSTİKLAL MARŞI") : QStringLiteral("TAMAMLANDI"));
            m_silenceProgress->setValue(m_silenceProgress->maximum());
        });
    }

    if (m_bellEngine) {
        setPlan(m_bellEngine->plan());
        connect(m_bellEngine, &BellScheduleEngine::clockTick, this,
                [this](const QDate&, const QTime& t, const QString& summary) {
                    m_clockLabel->setText(t.toString(QStringLiteral("HH:mm:ss")));
                    m_nextBellLabel->setText(summary);
                });
    } else {
        setPlan(BellSchedulePlan::createWithPeriodCount(8));
    }
}

void BellSchedulePanel::setPlan(const BellSchedulePlan& plan) {
    m_updatingUi = true;
    m_plan = plan;
    m_planNameEdit->setText(m_plan.planName);
    m_chkPlanActive->setChecked(m_plan.active);
    m_chkEveryDay->setChecked(m_plan.everyDay);
    for (int i = 0; i < 7; ++i) {
        m_dayChecks[static_cast<size_t>(i)]->setChecked(m_plan.activeWeekdays[static_cast<size_t>(i)]);
        m_dayChecks[static_cast<size_t>(i)]->setEnabled(!m_plan.everyDay);
    }
    m_entryBellEdit->setText(m_plan.defaultEntryBellPath);
    m_exitBellEdit->setText(m_plan.defaultExitBellPath);
    m_updatingUi = false;

    rebuildLessonsTable();
    if (m_bellEngine) {
        m_bellEngine->setPlan(m_plan);
    }
}

void BellSchedulePanel::setPeriodCount(int count) {
    BellSchedulePlan fresh = BellSchedulePlan::createWithPeriodCount(count);
    fresh.planName = m_planNameEdit->text().trimmed().isEmpty()
        ? QStringLiteral("%1 Derslik Zil Programı").arg(count)
        : m_planNameEdit->text().trimmed();
    fresh.active = m_chkPlanActive->isChecked();
    fresh.everyDay = m_chkEveryDay->isChecked();
    for (int i = 0; i < 7; ++i) {
        fresh.activeWeekdays[static_cast<size_t>(i)] = m_dayChecks[static_cast<size_t>(i)]->isChecked();
    }
    fresh.defaultEntryBellPath = m_entryBellEdit->text().trimmed();
    fresh.defaultExitBellPath = m_exitBellEdit->text().trimmed();
    setPlan(fresh);
}

void BellSchedulePanel::addSinglePeriod() {
    LessonBellSlot slot;
    slot.id = CanvasElementData::createId();
    slot.name = QStringLiteral("%1. Ders").arg(m_plan.lessons.size() + 1);
    if (!m_plan.lessons.isEmpty()) {
        const QTime lastExit = m_plan.lessons.last().exitTime;
        slot.entryTime = lastExit.addSecs(10 * 60);
        slot.exitTime = slot.entryTime.addSecs(40 * 60);
    }
    m_plan.lessons.append(slot);
    rebuildLessonsTable();
    syncPlanFromUi();
}

void BellSchedulePanel::removeSelectedPeriod() {
    const int row = m_table->currentRow();
    if (row < 0 || row >= m_plan.lessons.size()) return;
    m_plan.lessons.removeAt(row);
    rebuildLessonsTable();
    syncPlanFromUi();
}

void BellSchedulePanel::rebuildLessonsTable() {
    m_updatingUi = true;
    m_table->setRowCount(m_plan.lessons.size());

    for (int r = 0; r < m_plan.lessons.size(); ++r) {
        const LessonBellSlot& slot = m_plan.lessons[r];

        auto* chkActive = new QCheckBox(m_table);
        chkActive->setChecked(slot.enabled);
        auto* chkWrap = new QWidget(m_table);
        auto* chkLay = new QHBoxLayout(chkWrap);
        chkLay->setContentsMargins(0, 0, 0, 0);
        chkLay->setAlignment(Qt::AlignCenter);
        chkLay->addWidget(chkActive);
        m_table->setCellWidget(r, 0, chkWrap);
        connect(chkActive, &QCheckBox::toggled, this, [this, r](bool on) {
            if (m_updatingUi || r >= m_plan.lessons.size()) return;
            m_plan.lessons[r].enabled = on;
            syncPlanFromUi();
        });

        auto* nameEdit = new QLineEdit(slot.name, m_table);
        m_table->setCellWidget(r, 1, nameEdit);
        connect(nameEdit, &QLineEdit::editingFinished, this, [this, r, nameEdit]() {
            if (m_updatingUi || r >= m_plan.lessons.size()) return;
            m_plan.lessons[r].name = nameEdit->text();
            syncPlanFromUi();
        });

        auto* entryEdit = new QTimeEdit(slot.entryTime, m_table);
        entryEdit->setDisplayFormat(QStringLiteral("HH:mm"));
        m_table->setCellWidget(r, 2, entryEdit);
        connect(entryEdit, &QTimeEdit::timeChanged, this, [this, r](const QTime& t) {
            if (m_updatingUi || r >= m_plan.lessons.size()) return;
            m_plan.lessons[r].entryTime = t;
            syncPlanFromUi();
        });

        auto* exitEdit = new QTimeEdit(slot.exitTime, m_table);
        exitEdit->setDisplayFormat(QStringLiteral("HH:mm"));
        m_table->setCellWidget(r, 3, exitEdit);
        connect(exitEdit, &QTimeEdit::timeChanged, this, [this, r](const QTime& t) {
            if (m_updatingUi || r >= m_plan.lessons.size()) return;
            m_plan.lessons[r].exitTime = t;
            syncPlanFromUi();
        });

        auto makeCustomBtn = [&](bool isEntry) {
            const QString curPath = isEntry ? slot.customEntryBellPath : slot.customExitBellPath;
            const QString label = curPath.isEmpty() ? QStringLiteral("Genel Zil") : QFileInfo(curPath).fileName();
            auto* btn = new QPushButton(label, m_table);
            connect(btn, &QPushButton::clicked, this, [this, r, isEntry, btn]() {
                if (r >= m_plan.lessons.size()) return;
                const QString p = QFileDialog::getOpenFileName(
                    this, QStringLiteral("Bu Ders İçin Özel Zil Sesi Seç (İptal = Genel Zil)"), QString(),
                    QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
                if (isEntry) m_plan.lessons[r].customEntryBellPath = p;
                else m_plan.lessons[r].customExitBellPath = p;
                btn->setText(p.isEmpty() ? QStringLiteral("Genel Zil") : QFileInfo(p).fileName());
                syncPlanFromUi();
            });
            return btn;
        };

        m_table->setCellWidget(r, 4, makeCustomBtn(true));
        m_table->setCellWidget(r, 5, makeCustomBtn(false));
    }

    m_updatingUi = false;
}

void BellSchedulePanel::syncPlanFromUi() {
    if (m_updatingUi) return;
    m_plan.planName = m_planNameEdit->text().trimmed();
    m_plan.active = m_chkPlanActive->isChecked();
    m_plan.everyDay = m_chkEveryDay->isChecked();
    for (int i = 0; i < 7; ++i) {
        m_plan.activeWeekdays[static_cast<size_t>(i)] = m_dayChecks[static_cast<size_t>(i)]->isChecked();
    }
    m_plan.defaultEntryBellPath = m_entryBellEdit->text().trimmed();
    m_plan.defaultExitBellPath = m_exitBellEdit->text().trimmed();

    if (m_bellEngine) {
        m_bellEngine->resetFiredState();
        m_bellEngine->setPlan(m_plan);
    }
}

} // namespace OkulToren
