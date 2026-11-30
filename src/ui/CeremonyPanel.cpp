#include "ui/CeremonyPanel.hpp"
#include "templates/TemplateFactory.hpp"

#include <QFileDialog>
#include <QFileInfo>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QMessageBox>
#include <QSplitter>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

CeremonyPanel::CeremonyPanel(
    AudioEngine* audioEngine,
    ScheduleClockEngine* clockEngine,
    QWidget* parent)
    : QWidget(parent), m_audio(audioEngine), m_clock(clockEngine) {
    auto* mainLayout = new QHBoxLayout(this);
    mainLayout->setContentsMargins(10, 10, 10, 10);
    mainLayout->setSpacing(12);

    auto* splitter = new QSplitter(Qt::Horizontal, this);
    mainLayout->addWidget(splitter);

    // =========================================================================
    // LEFT: Ceremony Flow Scenario + Step Prompter + Audio Library
    // =========================================================================
    auto* leftContainer = new QWidget(splitter);
    auto* leftLayout = new QVBoxLayout(leftContainer);
    leftLayout->setContentsMargins(0, 0, 0, 0);
    leftLayout->setSpacing(10);

    // Preset bar
    auto* presetGroup = new QGroupBox(QStringLiteral("Hazır Tören Şablonu ve Okul Bilgisi"), leftContainer);
    auto* presetRow = new QHBoxLayout(presetGroup);
    m_schoolNameEdit = new QLineEdit(QStringLiteral("Cumhuriyet Anadolu Lisesi"), presetGroup);
    m_schoolNameEdit->setPlaceholderText(QStringLiteral("Okul Adı..."));
    m_comboPreset = new QComboBox(presetGroup);
    m_comboPreset->addItems(TemplateFactory::ceremonyPresetNames());
    auto* btnLoadPreset = new QPushButton(QStringLiteral("Şablonu Yükle (Akış + Sunum + Afiş)"), presetGroup);
    btnLoadPreset->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: bold; padding: 6px 12px; border-radius: 5px;"));
    presetRow->addWidget(new QLabel(QStringLiteral("Okul:"), presetGroup));
    presetRow->addWidget(m_schoolNameEdit, 1);
    presetRow->addWidget(new QLabel(QStringLiteral("Tören Türü:"), presetGroup));
    presetRow->addWidget(m_comboPreset, 1);
    presetRow->addWidget(btnLoadPreset);
    leftLayout->addWidget(presetGroup);

    connect(btnLoadPreset, &QPushButton::clicked, this, [this]() {
        emit presetSelected(m_comboPreset->currentIndex(), m_schoolNameEdit->text().trimmed());
    });

    // Ceremony steps table
    auto* stepsGroup = new QGroupBox(QStringLiteral("Adım Adım Tören Program Akışı"), leftContainer);
    auto* stepsV = new QVBoxLayout(stepsGroup);

    m_stepsTable = new QTableWidget(0, 4, stepsGroup);
    m_stepsTable->setHorizontalHeaderLabels({
        QStringLiteral("Tören Adımı"),
        QStringLiteral("Tür"),
        QStringLiteral("Süre (sn)"),
        QStringLiteral("Bağlı Slayt")
    });
    m_stepsTable->horizontalHeader()->setSectionResizeMode(0, QHeaderView::Stretch);
    m_stepsTable->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_stepsTable->setSelectionMode(QAbstractItemView::SingleSelection);
    m_stepsTable->setEditTriggers(QAbstractItemView::NoEditTriggers);
    stepsV->addWidget(m_stepsTable, 1);

    auto* stepBtns = new QHBoxLayout();
    auto* btnRunStep = new QPushButton(QStringLiteral("▶ Seçili Adımı Şimdi Başlat"), stepsGroup);
    btnRunStep->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-weight: bold; padding: 6px 14px; border-radius: 5px;"));
    auto* btnAddStep = new QPushButton(QStringLiteral("+ Adım Ekle"), stepsGroup);
    auto* btnDelStep = new QPushButton(QStringLiteral("Sil"), stepsGroup);
    auto* btnUpStep = new QPushButton(QStringLiteral("▲ Yukarı"), stepsGroup);
    auto* btnDownStep = new QPushButton(QStringLiteral("▼ Aşağı"), stepsGroup);
    stepBtns->addWidget(btnRunStep);
    stepBtns->addStretch(1);
    stepBtns->addWidget(btnAddStep);
    stepBtns->addWidget(btnDelStep);
    stepBtns->addWidget(btnUpStep);
    stepBtns->addWidget(btnDownStep);
    stepsV->addLayout(stepBtns);

    // Selected step editor
    auto* stepEditForm = new QFormLayout();
    m_stepTitleEdit = new QLineEdit(stepsGroup);
    m_stepTypeCombo = new QComboBox(stepsGroup);
    m_stepTypeCombo->addItems({
        QStringLiteral("Sunucu Anonsu"),
        QStringLiteral("Saygı Duruşu"),
        QStringLiteral("İstiklal Marşı"),
        QStringLiteral("Siren / Uyarı Sesi"),
        QStringLiteral("Müzik / Ses Kaydı"),
        QStringLiteral("Günün Konuşması / Şiir"),
        QStringLiteral("Sunum / Slayt Gösterimi")
    });
    m_stepDurationSpin = new QSpinBox(stepsGroup);
    m_stepDurationSpin->setRange(3, 3600);
    m_stepDurationSpin->setSuffix(QStringLiteral(" sn"));

    m_stepToneCombo = new QComboBox(stepsGroup);
    m_stepToneCombo->addItems({
        QStringLiteral("Yerleşik Ton Yok"),
        QStringLiteral("10 Kasım Anma Sireni"),
        QStringLiteral("Saygı Duruşu Ti Borusu"),
        QStringLiteral("Tören Uyarı Zili")
    });

    m_stepSlideSpin = new QSpinBox(stepsGroup);
    m_stepSlideSpin->setRange(0, 200);
    m_stepSlideSpin->setSpecialValueText(QStringLiteral("Slayt Yok"));

    m_stepLowerThirdEdit = new QLineEdit(stepsGroup);
    m_stepLowerThirdEdit->setPlaceholderText(QStringLiteral("Sunum ekranı alt bant duyuru yazısı..."));

    m_stepPrompterEdit = new QPlainTextEdit(stepsGroup);
    m_stepPrompterEdit->setMaximumHeight(72);
    m_stepPrompterEdit->setPlaceholderText(QStringLiteral("Sunucunun okuyacağı anons / şiir metni (Sunucu ekranında büyük harfle görünür)..."));

    auto* rowMeta = new QHBoxLayout();
    rowMeta->addWidget(m_stepTypeCombo, 1);
    rowMeta->addWidget(m_stepDurationSpin);
    rowMeta->addWidget(m_stepToneCombo, 1);
    rowMeta->addWidget(new QLabel(QStringLiteral("Slayt No:"), stepsGroup));
    rowMeta->addWidget(m_stepSlideSpin);

    stepEditForm->addRow(QStringLiteral("Adım Başlığı:"), m_stepTitleEdit);
    stepEditForm->addRow(QStringLiteral("Ayarlar:"), rowMeta);
    stepEditForm->addRow(QStringLiteral("Alt Bant Duyuru:"), m_stepLowerThirdEdit);
    stepEditForm->addRow(QStringLiteral("Sunucu Prompter:"), m_stepPrompterEdit);
    stepsV->addLayout(stepEditForm);
    leftLayout->addWidget(stepsGroup, 2);

    // Audio Library Group
    auto* libGroup = new QGroupBox(QStringLiteral("İstiklal Marşı ve Ses Kütüphanesi (MP3 / WAV / OGG / Offline Tonlar)"), leftContainer);
    auto* libLayout = new QVBoxLayout(libGroup);
    auto* anthemRow = new QHBoxLayout();
    m_anthemPathEdit = new QLineEdit(libGroup);
    m_anthemPathEdit->setPlaceholderText(QStringLiteral("İstiklal Marşı MP3/WAV/OGG dosya yolu (veya sağdan seçin)..."));
    auto* btnPickAnthem = new QPushButton(QStringLiteral("İstiklal Marşı Dosyası Seç..."), libGroup);
    anthemRow->addWidget(new QLabel(QStringLiteral("İstiklal Marşı:"), libGroup));
    anthemRow->addWidget(m_anthemPathEdit, 1);
    anthemRow->addWidget(btnPickAnthem);
    libLayout->addLayout(anthemRow);

    auto* libMid = new QHBoxLayout();
    m_audioList = new QListWidget(libGroup);
    m_audioList->setMaximumHeight(110);
    libMid->addWidget(m_audioList, 1);

    auto* libBtns = new QVBoxLayout();
    auto* btnAddAudio = new QPushButton(QStringLiteral("+ Ses Dosyası Ekle"), libGroup);
    auto* btnPlayLib = new QPushButton(QStringLiteral("▶ Seçiliyi Çal"), libGroup);
    auto* btnBgLib = new QPushButton(QStringLiteral("♫ Fon Müziği Yap"), libGroup);
    libBtns->addWidget(btnAddAudio);
    libBtns->addWidget(btnPlayLib);
    libBtns->addWidget(btnBgLib);
    libBtns->addStretch(1);
    libMid->addLayout(libBtns);
    libLayout->addLayout(libMid);
    leftLayout->addWidget(libGroup);

    // =========================================================================
    // RIGHT: Live Ceremony Deck & 09:05 Scheduled Clock Trigger
    // =========================================================================
    auto* rightContainer = new QWidget(splitter);
    rightContainer->setMinimumWidth(400);
    auto* rightLayout = new QVBoxLayout(rightContainer);
    rightLayout->setContentsMargins(0, 0, 0, 0);
    rightLayout->setSpacing(10);

    // 1. Live System Clock & 09:05 Scheduled Trigger
    auto* clockGroup = new QGroupBox(QStringLiteral("Canlı Sistem Saati ve Otomatik Tören Tetikleyicisi (09:05 vb.)"), rightContainer);
    auto* clockV = new QVBoxLayout(clockGroup);
    m_liveClockLabel = new QLabel(QTime::currentTime().toString(QStringLiteral("HH:mm:ss")), clockGroup);
    m_liveClockLabel->setAlignment(Qt::AlignCenter);
    m_liveClockLabel->setStyleSheet(QStringLiteral("font-size: 36px; font-weight: bold; color: #FBBF24; background-color: #111827; padding: 8px; border-radius: 8px;"));
    clockV->addWidget(m_liveClockLabel);

    m_chkScheduleEnable = new QCheckBox(QStringLiteral("Belirtilen Saatte Otomatik Başlat"), clockGroup);
    m_chkScheduleEnable->setStyleSheet(QStringLiteral("font-weight: bold; color: #F87171;"));
    auto* schedRow = new QHBoxLayout();
    m_timeScheduleEdit = new QTimeEdit(QTime(9, 5, 0), clockGroup);
    m_timeScheduleEdit->setDisplayFormat(QStringLiteral("HH:mm:ss"));
    m_comboScheduleAction = new QComboBox(clockGroup);
    m_comboScheduleAction->addItems({
        QStringLiteral("10 Kasım Zinciri (Siren + 2dk Saygı Duruşu + İstiklal Marşı)"),
        QStringLiteral("Saygı Duruşu (Ti Borusu + 1dk + İstiklal Marşı)"),
        QStringLiteral("Tören Akışının İlk Adımını Başlat"),
        QStringLiteral("Sadece 10 Kasım Sireni Çal")
    });
    schedRow->addWidget(new QLabel(QStringLiteral("Hedef Saat:"), clockGroup));
    schedRow->addWidget(m_timeScheduleEdit);
    schedRow->addWidget(m_comboScheduleAction, 1);

    m_triggerCountdownLabel = new QLabel(QStringLiteral("Aktif saat tetikleyicisi yok"), clockGroup);
    m_triggerCountdownLabel->setStyleSheet(QStringLiteral("color: #93C5FD; font-weight: bold;"));

    clockV->addWidget(m_chkScheduleEnable);
    clockV->addLayout(schedRow);
    clockV->addWidget(m_triggerCountdownLabel);
    rightLayout->addWidget(clockGroup);

    // 2. Moment of Silence (Saygı Duruşu) & National Anthem Quick Console
    auto* silenceGroup = new QGroupBox(QStringLiteral("Saygı Duruşu ve İstiklal Marşı Hızlı Kumandası"), rightContainer);
    auto* silV = new QVBoxLayout(silenceGroup);

    auto* silOptRow = new QHBoxLayout();
    m_silenceDurationSpin = new QSpinBox(silenceGroup);
    m_silenceDurationSpin->setRange(5, 600);
    m_silenceDurationSpin->setValue(60);
    m_silenceDurationSpin->setSuffix(QStringLiteral(" sn"));

    auto* btn1Min = new QPushButton(QStringLiteral("1 Dk"), silenceGroup);
    auto* btn2Min = new QPushButton(QStringLiteral("2 Dk (10 Kasım)"), silenceGroup);
    connect(btn1Min, &QPushButton::clicked, this, [this]() { m_silenceDurationSpin->setValue(60); m_silenceToneCombo->setCurrentIndex(1); });
    connect(btn2Min, &QPushButton::clicked, this, [this]() { m_silenceDurationSpin->setValue(120); m_silenceToneCombo->setCurrentIndex(2); });

    m_silenceToneCombo = new QComboBox(silenceGroup);
    m_silenceToneCombo->addItems({
        QStringLiteral("Sessiz Başlat"),
        QStringLiteral("Ti Borusu ile Başlat/Bitir"),
        QStringLiteral("10 Kasım Sireni Eşliğinde")
    });
    m_silenceToneCombo->setCurrentIndex(1);

    silOptRow->addWidget(m_silenceDurationSpin);
    silOptRow->addWidget(btn1Min);
    silOptRow->addWidget(btn2Min);
    silOptRow->addWidget(m_silenceToneCombo, 1);
    silV->addLayout(silOptRow);

    m_chkAutoAnthemAfterSilence = new QCheckBox(QStringLiteral("Saygı duruşu biter bitmez İstiklal Marşı'nı otomatik başlat"), silenceGroup);
    m_chkAutoAnthemAfterSilence->setChecked(true);
    silV->addWidget(m_chkAutoAnthemAfterSilence);

    m_silenceCountdownBig = new QLabel(QStringLiteral("HAZIR"), silenceGroup);
    m_silenceCountdownBig->setAlignment(Qt::AlignCenter);
    m_silenceCountdownBig->setStyleSheet(QStringLiteral("font-size: 30px; font-weight: bold; color: #FFFFFF; background-color: #1F2937; padding: 8px; border-radius: 6px;"));
    silV->addWidget(m_silenceCountdownBig);

    m_silenceProgressBar = new QProgressBar(silenceGroup);
    m_silenceProgressBar->setRange(0, 100);
    m_silenceProgressBar->setValue(0);
    silV->addWidget(m_silenceProgressBar);

    auto* bigBtnGrid = new QGridLayout();
    auto* btnStartSilence = new QPushButton(QStringLiteral("SAYGI DURUŞU BAŞLAT"), silenceGroup);
    btnStartSilence->setMinimumHeight(46);
    btnStartSilence->setStyleSheet(QStringLiteral("background-color: #B91C1C; color: white; font-size: 15px; font-weight: bold; border-radius: 6px;"));

    auto* btnPlayAnthem = new QPushButton(QStringLiteral("İSTİKLAL MARŞI ÇAL"), silenceGroup);
    btnPlayAnthem->setMinimumHeight(46);
    btnPlayAnthem->setStyleSheet(QStringLiteral("background-color: #DC2626; color: white; font-size: 15px; font-weight: bold; border-radius: 6px;"));

    auto* btnSirenNow = new QPushButton(QStringLiteral("10 Kasım Sireni (Offline)"), silenceGroup);
    btnSirenNow->setMinimumHeight(40);
    auto* btnTiNow = new QPushButton(QStringLiteral("Ti Borusu Çal (Offline)"), silenceGroup);
    btnTiNow->setMinimumHeight(40);
    auto* btnBellNow = new QPushButton(QStringLiteral("Toplanma Zili Çal"), silenceGroup);
    btnBellNow->setMinimumHeight(40);
    auto* btnStopAll = new QPushButton(QStringLiteral("■ TÜM SESLERİ DURDUR"), silenceGroup);
    btnStopAll->setMinimumHeight(40);
    btnStopAll->setStyleSheet(QStringLiteral("background-color: #374151; color: #FCA5A5; font-weight: bold; border-radius: 6px;"));

    bigBtnGrid->addWidget(btnStartSilence, 0, 0);
    bigBtnGrid->addWidget(btnPlayAnthem, 0, 1);
    bigBtnGrid->addWidget(btnSirenNow, 1, 0);
    bigBtnGrid->addWidget(btnTiNow, 1, 1);
    bigBtnGrid->addWidget(btnBellNow, 2, 0);
    bigBtnGrid->addWidget(btnStopAll, 2, 1);
    silV->addLayout(bigBtnGrid);
    rightLayout->addWidget(silenceGroup);

    // 3. Master Volume, Ducking & Presenter Launch
    auto* mixerGroup = new QGroupBox(QStringLiteral("Ses Mikseri ve Sahne Ekranı"), rightContainer);
    auto* mixForm = new QFormLayout(mixerGroup);
    m_audioStatusLabel = new QLabel(QStringLiteral("Hazır"), mixerGroup);
    m_seekSlider = new QSlider(Qt::Horizontal, mixerGroup);
    m_seekSlider->setRange(0, 1000);
    m_volMainSlider = new QSlider(Qt::Horizontal, mixerGroup);
    m_volMainSlider->setRange(0, 100);
    m_volMainSlider->setValue(90);
    m_volBgSlider = new QSlider(Qt::Horizontal, mixerGroup);
    m_volBgSlider->setRange(0, 100);
    m_volBgSlider->setValue(45);

    auto* btnOpenStage = new QPushButton(QStringLiteral("🖥 Çift Ekran Sunucu ve Sunum Kontrolünü Aç (F5)"), mixerGroup);
    btnOpenStage->setMinimumHeight(44);
    btnOpenStage->setStyleSheet(QStringLiteral("background-color: #059669; color: white; font-size: 14px; font-weight: bold; border-radius: 6px;"));

    mixForm->addRow(QStringLiteral("Durum:"), m_audioStatusLabel);
    mixForm->addRow(QStringLiteral("Konum:"), m_seekSlider);
    mixForm->addRow(QStringLiteral("Ana Ses %:"), m_volMainSlider);
    mixForm->addRow(QStringLiteral("Fon Müziği %:"), m_volBgSlider);
    mixForm->addRow(btnOpenStage);
    rightLayout->addWidget(mixerGroup);
    rightLayout->addStretch(1);

    splitter->setStretchFactor(0, 3);
    splitter->setStretchFactor(1, 2);

    // =========================================================================
    // Connections
    // =========================================================================
    connect(m_stepsTable, &QTableWidget::currentCellChanged, this,
            [this](int currentRow, int, int, int) { onStepRowSelected(currentRow); });
    connect(m_stepTitleEdit, &QLineEdit::editingFinished, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepTypeCombo, &QComboBox::currentIndexChanged, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepDurationSpin, &QSpinBox::editingFinished, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepToneCombo, &QComboBox::currentIndexChanged, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepSlideSpin, &QSpinBox::editingFinished, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepLowerThirdEdit, &QLineEdit::editingFinished, this, &CeremonyPanel::applyCurrentStepEdits);
    connect(m_stepPrompterEdit, &QPlainTextEdit::textChanged, this, &CeremonyPanel::applyCurrentStepEdits);

    connect(btnRunStep, &QPushButton::clicked, this, &CeremonyPanel::executeSelectedStep);
    connect(btnAddStep, &QPushButton::clicked, this, &CeremonyPanel::addNewStep);
    connect(btnDelStep, &QPushButton::clicked, this, &CeremonyPanel::removeSelectedStep);
    connect(btnUpStep, &QPushButton::clicked, this, [this]() { moveSelectedStep(-1); });
    connect(btnDownStep, &QPushButton::clicked, this, [this]() { moveSelectedStep(1); });

    connect(btnPickAnthem, &QPushButton::clicked, this, [this]() {
        const QString path = QFileDialog::getOpenFileName(
            this, QStringLiteral("İstiklal Marşı Ses Dosyası Seç"), QString(),
            QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        if (!path.isEmpty()) {
            m_anthemPathEdit->setText(path);
            AudioLibraryItem item;
            item.id = CanvasElementData::createId();
            item.title = QStringLiteral("İstiklal Marşı (") + QFileInfo(path).fileName() + QLatin1Char(')');
            item.category = QStringLiteral("Marş");
            item.filePath = path;
            m_audioItems.prepend(item);
            refreshAudioLibraryList();
            syncScheduleTriggerFromUi();
        }
    });

    connect(btnAddAudio, &QPushButton::clicked, this, [this]() {
        const QStringList paths = QFileDialog::getOpenFileNames(
            this, QStringLiteral("Ses Dosyaları Ekle"), QString(),
            QStringLiteral("Ses Dosyaları (*.mp3 *.wav *.ogg *.flac *.m4a)"));
        for (const QString& p : paths) {
            AudioLibraryItem item;
            item.id = CanvasElementData::createId();
            item.title = QFileInfo(p).fileName();
            item.category = QStringLiteral("Müzik / Ses");
            item.filePath = p;
            m_audioItems.append(item);
        }
        refreshAudioLibraryList();
    });

    connect(btnPlayLib, &QPushButton::clicked, this, [this]() {
        if (!m_audio) return;
        const int row = m_audioList->currentRow();
        if (row < 0 || row >= m_audioItems.size()) return;
        const auto& it = m_audioItems[row];
        if (it.isBuiltIn) {
            m_audio->playBuiltInTone(it.builtInTone, it.builtInDurationSec);
        } else {
            m_audio->playFile(it.filePath, it.title);
        }
    });

    connect(btnBgLib, &QPushButton::clicked, this, [this]() {
        if (!m_audio) return;
        const int row = m_audioList->currentRow();
        if (row < 0 || row >= m_audioItems.size()) return;
        const auto& it = m_audioItems[row];
        if (!it.isBuiltIn && !it.filePath.isEmpty()) {
            m_audio->playBackgroundMusic(it.filePath, true);
        }
    });

    connect(btnStartSilence, &QPushButton::clicked, this, [this]() {
        if (!m_audio) return;
        BuiltInToneKind tone = BuiltInToneKind::None;
        if (m_silenceToneCombo->currentIndex() == 1) tone = BuiltInToneKind::TiTone;
        else if (m_silenceToneCombo->currentIndex() == 2) tone = BuiltInToneKind::Siren10Kasim;

        m_audio->startMomentOfSilence(
            m_silenceDurationSpin->value(),
            tone,
            m_chkAutoAnthemAfterSilence->isChecked(),
            m_anthemPathEdit->text().trimmed());
    });

    connect(btnPlayAnthem, &QPushButton::clicked, this, [this]() {
        if (!m_audio) return;
        const QString path = m_anthemPathEdit->text().trimmed();
        if (path.isEmpty()) {
            QMessageBox::information(
                this, QStringLiteral("İstiklal Marşı Ses Dosyası"),
                QStringLiteral("Lütfen sol alttaki 'İstiklal Marşı Dosyası Seç...' butonundan okulunuzda kullandığınız İstiklal Marşı MP3/WAV/OGG kaydını seçin."));
            return;
        }
        m_audio->playFile(path, QStringLiteral("İstiklal Marşı"));
    });

    connect(btnSirenNow, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playBuiltInTone(BuiltInToneKind::Siren10Kasim, 30.0);
    });
    connect(btnTiNow, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playBuiltInTone(BuiltInToneKind::TiTone, 4.0);
    });
    connect(btnBellNow, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playBuiltInTone(BuiltInToneKind::CeremonyBell, 2.5);
    });
    connect(btnStopAll, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->stopAll();
        m_silenceCountdownBig->setText(QStringLiteral("HAZIR"));
        m_silenceProgressBar->setValue(0);
    });

    connect(m_volMainSlider, &QSlider::valueChanged, this, [this](int v) { if (m_audio) m_audio->setMainVolume(v); });
    connect(m_volBgSlider, &QSlider::valueChanged, this, [this](int v) { if (m_audio) m_audio->setBackgroundVolume(v); });
    connect(m_seekSlider, &QSlider::sliderMoved, this, [this](int val) {
        if (m_audio && m_audio->mainDurationMs() > 0) {
            m_audio->seekMainMs((m_audio->mainDurationMs() * val) / 1000);
        }
    });

    connect(btnOpenStage, &QPushButton::clicked, this, &CeremonyPanel::openPresenterConsoleRequested);

    if (m_audio) {
        connect(m_audio, &AudioEngine::statusChanged, this, [this](const QString& txt, bool) {
            m_audioStatusLabel->setText(txt);
        });
        connect(m_audio, &AudioEngine::positionChanged, this, [this](qint64 pos, qint64 dur) {
            if (dur > 0 && !m_seekSlider->isSliderDown()) {
                m_seekSlider->setValue(static_cast<int>((pos * 1000) / dur));
            }
        });
        connect(m_audio, &AudioEngine::silenceTick, this, [this](int rem, int total) {
            const int mm = rem / 60;
            const int ss = rem % 60;
            m_silenceCountdownBig->setText(QStringLiteral("SAYGI DURUŞU  %1:%2")
                                               .arg(mm, 2, 10, QLatin1Char('0'))
                                               .arg(ss, 2, 10, QLatin1Char('0')));
            m_silenceProgressBar->setMaximum(std::max(1, total));
            m_silenceProgressBar->setValue(total - rem);
        });
        connect(m_audio, &AudioEngine::silenceFinished, this, [this](bool launchingAnthem) {
            m_silenceCountdownBig->setText(launchingAnthem ? QStringLiteral("İSTİKLAL MARŞI") : QStringLiteral("TAMAMLANDI"));
            m_silenceProgressBar->setValue(m_silenceProgressBar->maximum());
        });
    }

    connect(m_chkScheduleEnable, &QCheckBox::toggled, this, &CeremonyPanel::syncScheduleTriggerFromUi);
    connect(m_timeScheduleEdit, &QTimeEdit::timeChanged, this, &CeremonyPanel::syncScheduleTriggerFromUi);
    connect(m_comboScheduleAction, &QComboBox::currentIndexChanged, this, &CeremonyPanel::syncScheduleTriggerFromUi);

    if (m_clock) {
        connect(m_clock, &ScheduleClockEngine::clockTick, this, [this](const QTime& now, const QString& summary) {
            m_liveClockLabel->setText(now.toString(QStringLiteral("HH:mm:ss")));
            m_triggerCountdownLabel->setText(summary);
        });
        connect(m_clock, &ScheduleClockEngine::triggerFired, this, &CeremonyPanel::onScheduledTriggerFired);
    }
}

void CeremonyPanel::loadFromProject(const ProjectData& project) {
    m_updatingUi = true;
    m_schoolNameEdit->setText(project.schoolName);
    m_steps = project.ceremonySteps;
    m_audioItems = project.audioLibrary;

    if (!project.triggers.isEmpty()) {
        m_primaryTrigger = project.triggers.first();
    } else {
        m_primaryTrigger = ScheduledTrigger{};
        m_primaryTrigger.id = CanvasElementData::createId();
    }

    m_chkScheduleEnable->setChecked(m_primaryTrigger.enabled);
    m_timeScheduleEdit->setTime(m_primaryTrigger.targetTime);
    m_comboScheduleAction->setCurrentIndex(static_cast<int>(m_primaryTrigger.action));
    if (!m_primaryTrigger.anthemFilePath.isEmpty()) {
        m_anthemPathEdit->setText(m_primaryTrigger.anthemFilePath);
    }

    m_updatingUi = false;
    refreshStepsTable();
    refreshAudioLibraryList();
    syncScheduleTriggerFromUi();
    if (!m_steps.isEmpty()) {
        m_stepsTable->selectRow(0);
    }
}

void CeremonyPanel::saveIntoProject(ProjectData& project) const {
    project.schoolName = m_schoolNameEdit->text().trimmed();
    project.ceremonySteps = m_steps;
    project.audioLibrary = m_audioItems;
    project.triggers = {m_primaryTrigger};
}

void CeremonyPanel::refreshStepsTable() {
    m_updatingUi = true;
    m_stepsTable->setRowCount(m_steps.size());
    for (int r = 0; r < m_steps.size(); ++r) {
        const auto& st = m_steps[r];
        m_stepsTable->setItem(r, 0, new QTableWidgetItem(st.title));
        m_stepsTable->setItem(r, 1, new QTableWidgetItem(ceremonyStepTypeDisplayName(st.type)));
        m_stepsTable->setItem(r, 2, new QTableWidgetItem(QString::number(st.durationSec)));
        m_stepsTable->setItem(r, 3, new QTableWidgetItem(
            st.linkedSlideIndex >= 0 ? QStringLiteral("Slayt %1").arg(st.linkedSlideIndex + 1) : QStringLiteral("-")));
    }
    m_updatingUi = false;
}

void CeremonyPanel::refreshAudioLibraryList() {
    m_audioList->clear();
    for (const auto& it : m_audioItems) {
        m_audioList->addItem(QStringLiteral("[%1] %2").arg(it.category, it.title));
    }
}

void CeremonyPanel::onStepRowSelected(int currentRow) {
    if (currentRow < 0 || currentRow >= m_steps.size()) return;
    m_updatingUi = true;
    const auto& st = m_steps[currentRow];
    m_stepTitleEdit->setText(st.title);
    m_stepTypeCombo->setCurrentIndex(static_cast<int>(st.type));
    m_stepDurationSpin->setValue(st.durationSec);
    m_stepToneCombo->setCurrentIndex(static_cast<int>(st.builtInTone));
    m_stepSlideSpin->setValue(st.linkedSlideIndex + 1);
    m_stepLowerThirdEdit->setText(st.lowerThirdText);
    m_stepPrompterEdit->setPlainText(st.speakerPromptText);
    m_updatingUi = false;
}

void CeremonyPanel::applyCurrentStepEdits() {
    if (m_updatingUi) return;
    const int row = m_stepsTable->currentRow();
    if (row < 0 || row >= m_steps.size()) return;

    auto& st = m_steps[row];
    st.title = m_stepTitleEdit->text();
    st.type = static_cast<CeremonyStepType>(m_stepTypeCombo->currentIndex());
    st.durationSec = m_stepDurationSpin->value();
    st.builtInTone = static_cast<BuiltInToneKind>(m_stepToneCombo->currentIndex());
    st.linkedSlideIndex = m_stepSlideSpin->value() - 1;
    st.lowerThirdText = m_stepLowerThirdEdit->text();
    st.speakerPromptText = m_stepPrompterEdit->toPlainText();

    refreshStepsTable();
    m_stepsTable->selectRow(row);
}

void CeremonyPanel::executeSelectedStep() {
    const int row = m_stepsTable->currentRow();
    if (row < 0 || row >= m_steps.size()) return;
    const auto& st = m_steps[row];

    emit stepLaunchSlideRequested(st.linkedSlideIndex, st.lowerThirdText, st.speakerPromptText);

    if (!m_audio) return;
    if (st.type == CeremonyStepType::MomentOfSilence) {
        const BuiltInToneKind tone = (st.builtInTone == BuiltInToneKind::None) ? BuiltInToneKind::TiTone : st.builtInTone;
        m_audio->startMomentOfSilence(st.durationSec, tone, false, m_anthemPathEdit->text().trimmed());
    } else if (st.type == CeremonyStepType::NationalAnthem) {
        const QString path = !st.audioFilePath.isEmpty() ? st.audioFilePath : m_anthemPathEdit->text().trimmed();
        m_audio->playFile(path, QStringLiteral("İstiklal Marşı"));
    } else if (st.builtInTone != BuiltInToneKind::None) {
        m_audio->playBuiltInTone(st.builtInTone, st.durationSec);
    } else if (!st.audioFilePath.isEmpty()) {
        m_audio->playFile(st.audioFilePath, st.title);
    }
}

void CeremonyPanel::addNewStep() {
    CeremonyStep st;
    st.id = CanvasElementData::createId();
    st.title = QStringLiteral("%1. Yeni Tören Maddesi").arg(m_steps.size() + 1);
    st.type = CeremonyStepType::Announcement;
    st.durationSec = 60;
    m_steps.append(st);
    refreshStepsTable();
    m_stepsTable->selectRow(m_steps.size() - 1);
}

void CeremonyPanel::removeSelectedStep() {
    const int row = m_stepsTable->currentRow();
    if (row < 0 || row >= m_steps.size()) return;
    m_steps.removeAt(row);
    refreshStepsTable();
    if (!m_steps.isEmpty()) {
        m_stepsTable->selectRow(std::min(row, static_cast<int>(m_steps.size()) - 1));
    }
}

void CeremonyPanel::moveSelectedStep(int delta) {
    const int row = m_stepsTable->currentRow();
    const int target = row + delta;
    if (row < 0 || row >= m_steps.size() || target < 0 || target >= m_steps.size()) return;
    m_steps.swapItemsAt(row, target);
    refreshStepsTable();
    m_stepsTable->selectRow(target);
}

void CeremonyPanel::syncScheduleTriggerFromUi() {
    if (m_updatingUi) return;
    if (m_primaryTrigger.id.isEmpty()) {
        m_primaryTrigger.id = CanvasElementData::createId();
    }
    m_primaryTrigger.enabled = m_chkScheduleEnable->isChecked();
    m_primaryTrigger.targetTime = m_timeScheduleEdit->time();
    m_primaryTrigger.action = static_cast<TriggerActionKind>(m_comboScheduleAction->currentIndex());
    m_primaryTrigger.anthemFilePath = m_anthemPathEdit->text().trimmed();
    m_primaryTrigger.title = m_comboScheduleAction->currentText();

    if (m_clock) {
        m_clock->resetFiredState();
        m_clock->setTriggers({m_primaryTrigger});
    }
}

void CeremonyPanel::onScheduledTriggerFired(const ScheduledTrigger& trigger) {
    if (!m_audio) return;
    switch (trigger.action) {
        case TriggerActionKind::Chain10Kasim:
            emit stepLaunchSlideRequested(1, QStringLiteral("10 KASIM 09:05 — SAYGI DURUŞU"), QString());
            m_audio->startMomentOfSilence(120, BuiltInToneKind::Siren10Kasim, true, m_anthemPathEdit->text().trimmed());
            break;
        case TriggerActionKind::MomentOfSilenceOnly:
            emit stepLaunchSlideRequested(1, QStringLiteral("SAYGI DURUŞU"), QString());
            m_audio->startMomentOfSilence(60, BuiltInToneKind::TiTone, true, m_anthemPathEdit->text().trimmed());
            break;
        case TriggerActionKind::StartCeremonyFlow:
            if (!m_steps.isEmpty()) {
                m_stepsTable->selectRow(0);
                executeSelectedStep();
            }
            break;
        case TriggerActionKind::SirenOnly:
            m_audio->playBuiltInTone(BuiltInToneKind::Siren10Kasim, 30.0);
            break;
    }
}

} // namespace OkulToren
