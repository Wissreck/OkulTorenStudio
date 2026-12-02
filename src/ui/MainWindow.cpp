#include "ui/MainWindow.hpp"
#include "io/ProjectSerializer.hpp"
#include "ui/UiAnimations.hpp"

#include <QAction>
#include <QActionGroup>
#include <QApplication>
#include <QCloseEvent>
#include <QComboBox>
#include <QDir>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QIcon>
#include <QKeySequence>
#include <QMenu>
#include <QMenuBar>
#include <QMessageBox>
#include <QSettings>
#include <QStandardPaths>
#include <QStatusBar>
#include <QTabBar>
#include <QTime>
#include <QToolButton>

namespace OkulToren {

MainWindow::MainWindow(QWidget* parent)
    : QMainWindow(parent) {
    setWindowTitle(QStringLiteral("OkulTorenStudio v2.4.4"));
    setWindowIcon(QIcon(QStringLiteral(":/icons/app_icon.png")));
    resize(1500, 910);

    m_audioEngine = new AudioEngine(this);
    m_bellEngine = new BellScheduleEngine(this);
    m_bellEngine->startMonitoring();

    connect(m_bellEngine, &BellScheduleEngine::bellTriggered, this,
            [this](const QString& lessonTitle, bool isEntry, const QString& audioPath) {
                const QString kind = isEntry ? QStringLiteral("Giriş Zili") : QStringLiteral("Çıkış Zili");
                if (!audioPath.isEmpty()) {
                    m_audioEngine->playFile(audioPath, QStringLiteral("%1 — %2").arg(lessonTitle, kind));
                } else {
                    statusBar()->showMessage(QStringLiteral("%1 (%2) saati geldi ancak zil ses dosyası seçilmemiş.").arg(lessonTitle, kind));
                }
            });

    // =========================================================================
    // Menu Bar
    // =========================================================================
    auto* fileMenu = menuBar()->addMenu(QStringLiteral("&Dosya"));
    auto* newSubMenu = fileMenu->addMenu(QStringLiteral("Yeni"));
    auto* actNewDesign = newSubMenu->addAction(QStringLiteral("Sunum / Tasarım Sekmesi"));
    actNewDesign->setShortcut(QKeySequence(Qt::CTRL | Qt::Key_T));
    auto* actNewPosterA4 = newSubMenu->addAction(QStringLiteral("A4 Afiş / Belge Sekmesi"));
    auto* actNewPhoto = newSubMenu->addAction(QStringLiteral("Fotoğraf Editörü Sekmesi"));
    auto* actNewMediaDl = newSubMenu->addAction(QStringLiteral("Video ve Ses İndirici Sekmesi"));
    newSubMenu->addSeparator();
    auto* actNewBell = newSubMenu->addAction(QStringLiteral("Ders ve Zil Planı Sekmesi"));
    auto* actNewTimetable = newSubMenu->addAction(QStringLiteral("Sınıf Ders Programı Sekmesi"));
    auto* actNewPetition = newSubMenu->addAction(QStringLiteral("Dilekçe Taslağı Sekmesi"));
    auto* actNewExam = newSubMenu->addAction(QStringLiteral("Kelebek Sınav Oturma Planı Sekmesi"));
    auto* actNewDuty = newSubMenu->addAction(QStringLiteral("Nöbet Çizelgesi Sekmesi"));
    auto* actNewQr = newSubMenu->addAction(QStringLiteral("QR Kod Oluşturucu Sekmesi"));

    fileMenu->addSeparator();
    auto* actOpenDoc = fileMenu->addAction(QStringLiteral("Dosya Aç (PPTX / PDF / SVG / PNG)..."));
    actOpenDoc->setShortcut(QKeySequence::Open);
    auto* actOpenProj = fileMenu->addAction(QStringLiteral("Proje Aç (.toren)..."));
    auto* actSaveProj = fileMenu->addAction(QStringLiteral("Projeyi Kaydet (.toren)"));
    actSaveProj->setShortcut(QKeySequence::Save);
    auto* actSaveAsProj = fileMenu->addAction(QStringLiteral("Projeyi Farklı Kaydet (.toren)..."));
    actSaveAsProj->setShortcut(QKeySequence::SaveAs);
    fileMenu->addSeparator();
    auto* actQuit = fileMenu->addAction(QStringLiteral("Tamamen Çıkış"));

    auto* viewMenu = menuBar()->addMenu(QStringLiteral("&Tema"));
    auto* themeGroup = new QActionGroup(this);
    themeGroup->setExclusive(true);

    auto addThemeAction = [&](AppTheme theme, bool checked) {
        auto* act = viewMenu->addAction(ThemeManager::themeDisplayName(theme));
        act->setCheckable(true);
        act->setChecked(checked);
        themeGroup->addAction(act);
        m_themeActions[static_cast<size_t>(theme)] = act;
        connect(act, &QAction::triggered, this, [this, theme]() { applyAppTheme(theme); });
    };
    addThemeAction(AppTheme::CleanLight, true);
    addThemeAction(AppTheme::DarkStudio, false);
    addThemeAction(AppTheme::OceanSlate, false);
    addThemeAction(AppTheme::WarmPaper, false);

    auto* stageMenu = menuBar()->addMenu(QStringLiteral("&Sunum"));
    auto* actStartF5 = stageMenu->addAction(QStringLiteral("Sunumu Başlat (F5)"));
    actStartF5->setShortcut(QKeySequence(Qt::Key_F5));

    // =========================================================================
    // Browser-Style Closable Tab Widget + Dedicated "+" Menu + Theme Combo
    // =========================================================================
    m_tabs = new QTabWidget(this);
    m_tabs->setTabsClosable(true);
    m_tabs->setMovable(true);
    m_tabs->setDocumentMode(true);
    setCentralWidget(m_tabs);

    auto* cornerPlus = new QToolButton(m_tabs);
    cornerPlus->setText(QStringLiteral(" + Yeni Sekme ▾ "));
    cornerPlus->setProperty("variant", QStringLiteral("primary"));
    cornerPlus->setPopupMode(QToolButton::InstantPopup);
    auto* cornerMenu = new QMenu(cornerPlus);
    cornerMenu->addAction(actNewDesign);
    cornerMenu->addAction(actNewPosterA4);
    cornerMenu->addAction(actNewPhoto);
    cornerMenu->addAction(actNewMediaDl);
    cornerMenu->addSeparator();
    cornerMenu->addAction(actNewBell);
    cornerMenu->addAction(actNewTimetable);
    cornerMenu->addAction(actNewPetition);
    cornerMenu->addAction(actNewExam);
    cornerMenu->addAction(actNewDuty);
    cornerMenu->addAction(actNewQr);
    cornerMenu->addSeparator();
    cornerMenu->addAction(actOpenDoc);
    cornerPlus->setMenu(cornerMenu);
    m_tabs->setCornerWidget(cornerPlus, Qt::TopLeftCorner);

    m_themeCombo = new QComboBox(m_tabs);
    for (int i = 0; i <= static_cast<int>(AppTheme::WarmPaper); ++i) {
        m_themeCombo->addItem(ThemeManager::themeDisplayName(static_cast<AppTheme>(i)), i);
    }
    m_themeCombo->setMinimumWidth(148);
    m_tabs->setCornerWidget(m_themeCombo, Qt::TopRightCorner);
    connect(m_themeCombo, &QComboBox::currentIndexChanged, this, [this](int idx) {
        if (!m_syncingTheme) {
            applyAppTheme(static_cast<AppTheme>(idx));
        }
    });

    connect(m_tabs, &QTabWidget::tabCloseRequested, this, &MainWindow::onTabCloseRequested);
    connect(m_tabs, &QTabWidget::currentChanged, this, [this](int idx) {
        if (QWidget* w = m_tabs->widget(idx)) {
            UiAnimations::fadeIn(w, 165);
        }
    });

    // =========================================================================
    // Permanent Tab 0: Ana Menü (HomePanel)
    // =========================================================================
    m_homePanel = new HomePanel(m_tabs);
    m_tabs->addTab(m_homePanel, QStringLiteral("Ana Menü"));
    if (m_tabs->tabBar()) {
        m_tabs->tabBar()->setTabButton(0, QTabBar::RightSide, nullptr);
        m_tabs->tabBar()->setTabButton(0, QTabBar::LeftSide, nullptr);
    }

    connect(m_homePanel, &HomePanel::openExternalFileRequested, this, &MainWindow::openExternalFileDialog);
    connect(m_homePanel, &HomePanel::openProjectRequested, this, &MainWindow::onOpenProjectDialog);
    connect(m_homePanel, &HomePanel::openRecentFileRequested, this, &MainWindow::openFileByPath);
    connect(m_homePanel, &HomePanel::clearRecentFilesRequested, this, &MainWindow::clearRecentFiles);
    connect(m_homePanel, &HomePanel::newPresentationRequested, this, [this]() { openNewDesignTab(PagePreset::Presentation_16_9); });
    connect(m_homePanel, &HomePanel::newPosterA4Requested, this, [this]() { openNewDesignTab(PagePreset::Poster_A4_Portrait, QStringLiteral("A4 Afiş")); });
    connect(m_homePanel, &HomePanel::newPhotoEditorRequested, this, [this]() { openNewPhotoEditorTab(); });
    connect(m_homePanel, &HomePanel::newMediaDownloaderRequested, this, [this]() { openNewMediaDownloaderTab(); });
    connect(m_homePanel, &HomePanel::newBellScheduleRequested, this, [this]() { openNewBellScheduleTab(); });
    connect(m_homePanel, &HomePanel::newTimetableRequested, this, [this]() { openNewTimetableTab(); });
    connect(m_homePanel, &HomePanel::newPetitionRequested, this, [this]() { openNewPetitionTab(); });
    connect(m_homePanel, &HomePanel::newExamSeatingRequested, this, [this]() { openNewExamSeatingTab(); });
    connect(m_homePanel, &HomePanel::newDutyRosterRequested, this, [this]() { openNewDutyRosterTab(); });
    connect(m_homePanel, &HomePanel::newQrCodeRequested, this, [this]() { openNewQrCodeTab(); });

    // Wire menu actions
    connect(actNewDesign, &QAction::triggered, this, [this]() { openNewDesignTab(PagePreset::Presentation_16_9); });
    connect(actNewPosterA4, &QAction::triggered, this, [this]() { openNewDesignTab(PagePreset::Poster_A4_Portrait, QStringLiteral("A4 Afiş")); });
    connect(actNewPhoto, &QAction::triggered, this, [this]() { openNewPhotoEditorTab(); });
    connect(actNewMediaDl, &QAction::triggered, this, [this]() { openNewMediaDownloaderTab(); });
    connect(actNewBell, &QAction::triggered, this, [this]() { openNewBellScheduleTab(); });
    connect(actNewTimetable, &QAction::triggered, this, [this]() { openNewTimetableTab(); });
    connect(actNewPetition, &QAction::triggered, this, [this]() { openNewPetitionTab(); });
    connect(actNewExam, &QAction::triggered, this, [this]() { openNewExamSeatingTab(); });
    connect(actNewDuty, &QAction::triggered, this, [this]() { openNewDutyRosterTab(); });
    connect(actNewQr, &QAction::triggered, this, [this]() { openNewQrCodeTab(); });

    connect(actOpenDoc, &QAction::triggered, this, &MainWindow::openExternalFileDialog);
    connect(actOpenProj, &QAction::triggered, this, &MainWindow::onOpenProjectDialog);
    connect(actSaveProj, &QAction::triggered, this, &MainWindow::onSaveProject);
    connect(actSaveAsProj, &QAction::triggered, this, &MainWindow::onSaveProjectAs);
    connect(actQuit, &QAction::triggered, this, [this]() {
        m_forceQuit = true;
        close();
    });
    connect(actStartF5, &QAction::triggered, this, [this]() {
        if (auto* ed = activeDesignPanel()) {
            launchDualScreenStage(ed, ed->currentSlideIndex());
        }
    });

    connect(m_audioEngine, &AudioEngine::statusChanged, this, [this](const QString& st, bool) {
        statusBar()->showMessage(st);
    });

    m_autoSaveTimer = new QTimer(this);
    m_autoSaveTimer->setInterval(60000); // Her 60 saniyede bir otomatik kurtarma yedeği
    connect(m_autoSaveTimer, &QTimer::timeout, this, &MainWindow::performAutoSaveBackup);
    m_autoSaveTimer->start();

    setupSystemTray();
    loadRecentFiles();
    statusBar()->showMessage(QStringLiteral("Hazır — Otomatik yedekleme etkin"));
}

MainWindow::~MainWindow() {
    if (m_presenterWindow) {
        m_presenterWindow->close();
        delete m_presenterWindow;
    }
    if (m_presentationWindow) {
        m_presentationWindow->close();
        delete m_presentationWindow;
    }
}

void MainWindow::applyAppTheme(AppTheme theme) {
    m_syncingTheme = true;
    ThemeManager::applyTheme(qobject_cast<QApplication*>(QApplication::instance()), theme);
    const int idx = static_cast<int>(theme);
    if (m_themeCombo && m_themeCombo->currentIndex() != idx) {
        m_themeCombo->setCurrentIndex(idx);
    }
    if (idx >= 0 && idx < 4 && m_themeActions[static_cast<size_t>(idx)]) {
        m_themeActions[static_cast<size_t>(idx)]->setChecked(true);
    }
    if (m_tabs) {
        for (int i = 0; i < m_tabs->count(); ++i) {
            if (auto* ed = qobject_cast<SlideEditorPanel*>(m_tabs->widget(i))) {
                ed->refreshCanvasTheme();
            } else if (QWidget* w = m_tabs->widget(i)) {
                w->update();
            }
        }
    }
    m_syncingTheme = false;
}

void MainWindow::loadRecentFiles() {
    QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
    const QStringList stored = settings.value(QStringLiteral("recentFiles")).toStringList();
    m_recentFiles.clear();
    for (const QString& p : stored) {
        if (QFileInfo::exists(p) && !m_recentFiles.contains(p)) {
            m_recentFiles.append(p);
        }
    }
    if (m_homePanel) {
        m_homePanel->setRecentFiles(m_recentFiles);
    }
}

void MainWindow::recordRecentFile(const QString& filePath) {
    if (filePath.isEmpty()) return;
    m_recentFiles.removeAll(filePath);
    m_recentFiles.prepend(filePath);
    while (m_recentFiles.size() > 10) {
        m_recentFiles.removeLast();
    }
    QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
    settings.setValue(QStringLiteral("recentFiles"), m_recentFiles);
    if (m_homePanel) {
        m_homePanel->setRecentFiles(m_recentFiles);
    }
}

void MainWindow::clearRecentFiles() {
    m_recentFiles.clear();
    QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
    settings.remove(QStringLiteral("recentFiles"));
    if (m_homePanel) {
        m_homePanel->setRecentFiles(m_recentFiles);
    }
}

void MainWindow::openExternalFileDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Dosya Aç (Sunum, PDF, SVG, Görsel veya Proje)"), QString(),
        QStringLiteral("Tüm Desteklenenler (*.pptx *.ppt *.odp *.pdf *.svg *.odg *.png *.jpg *.jpeg *.webp *.bmp *.toren);;"
                       "PowerPoint ve Impress (*.pptx *.ppt *.odp);;"
                       "PDF Belgesi (*.pdf);;"
                       "SVG Vektör / Çizim (*.svg *.odg);;"
                       "Görseller (*.png *.jpg *.jpeg *.webp *.bmp);;"
                       "OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;
    openFileByPath(path);
}

void MainWindow::openFileByPath(const QString& filePath) {
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        QMessageBox::warning(this, QStringLiteral("Dosya Bulunamadı"),
                             QStringLiteral("Dosya bulunamadı:\n") + filePath);
        return;
    }

    const QString ext = fi.suffix().toLower();
    if (ext == QStringLiteral("toren")) {
        ProjectData loaded;
        QString err;
        if (!ProjectSerializer::loadProject(filePath, loaded, &err)) {
            QMessageBox::warning(this, QStringLiteral("Proje Açılamadı"), err);
            return;
        }
        m_currentProjectPath = filePath;
        const QString title = loaded.projectTitle.trimmed().isEmpty() ? fi.baseName() : loaded.projectTitle.trimmed();
        SlideEditorPanel* ed = openNewDesignTab(loaded.pagePreset, title);
        ed->setSlides(loaded.slides);
        ed->setProjectFilePath(filePath);
        ed->setModified(false);
        updateDesignTabTitle(ed);
        recordRecentFile(filePath);
        statusBar()->showMessage(QStringLiteral("Proje açıldı: %1").arg(fi.fileName()), 4000);
        return;
    }

    SlideEditorPanel* ed = openNewDesignTab(PagePreset::Presentation_16_9, fi.baseName());
    QString err;
    if (!ed->loadFromFile(filePath, &err)) {
        const int idx = m_tabs->indexOf(ed);
        if (idx > 0) {
            m_tabs->removeTab(idx);
            ed->deleteLater();
        }
        QMessageBox::warning(this, QStringLiteral("Dosya Açılamadı"), err);
        return;
    }
    ed->setModified(false);
    updateDesignTabTitle(ed);
    recordRecentFile(filePath);
}

SlideEditorPanel* MainWindow::openNewDesignTab(PagePreset preset, const QString& title) {
    ++m_designTabCounter;
    auto* editor = new SlideEditorPanel(preset, m_tabs);
    const QString tabTitle = title.isEmpty() ? QStringLiteral("Tasarım %1").arg(m_designTabCounter) : title;
    editor->setProperty("baseTabTitle", tabTitle);
    const int idx = m_tabs->addTab(editor, tabTitle);
    m_tabs->setCurrentIndex(idx);

    connect(editor, &SlideEditorPanel::startPresentationRequested, this, [this, editor](int startSlide) {
        launchDualScreenStage(editor, startSlide);
    });
    connect(editor, &SlideEditorPanel::modifiedChanged, this, [this, editor](bool) {
        updateDesignTabTitle(editor);
    });
    connect(editor, &SlideEditorPanel::saveProjectRequested, this, [this, editor]() {
        saveDesignPanel(editor, false);
    });
    connect(editor, &SlideEditorPanel::saveProjectAsRequested, this, [this, editor]() {
        saveDesignPanel(editor, true);
    });
    return editor;
}

PhotoEditorPanel* MainWindow::openNewPhotoEditorTab(const QString& title) {
    ++m_photoTabCounter;
    auto* photo = new PhotoEditorPanel(m_tabs);
    const QString tabTitle = title.isEmpty() ? QStringLiteral("Fotoğraf Editörü %1").arg(m_photoTabCounter) : title;
    const int idx = m_tabs->addTab(photo, tabTitle);
    m_tabs->setCurrentIndex(idx);

    connect(photo, &PhotoEditorPanel::sendImageToActiveDesign, this, [this](const QImage& img, const QString& name) {
        SlideEditorPanel* target = activeDesignPanel();
        if (!target) target = openNewDesignTab(PagePreset::Presentation_16_9);
        target->insertEditedPhoto(img, name);
        m_tabs->setCurrentWidget(target);
    });
    return photo;
}

MediaDownloaderPanel* MainWindow::openNewMediaDownloaderTab(const QString& title) {
    ++m_mediaTabCounter;
    auto* dl = new MediaDownloaderPanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_mediaTabCounter == 1 ? QStringLiteral("Video / Ses İndirici")
                                  : QStringLiteral("Video / Ses İndirici %1").arg(m_mediaTabCounter))
        : title;
    const int idx = m_tabs->addTab(dl, tabTitle);
    m_tabs->setCurrentIndex(idx);
    return dl;
}

BellSchedulePanel* MainWindow::openNewBellScheduleTab() {
    for (int i = 0; i < m_tabs->count(); ++i) {
        if (auto* existing = qobject_cast<BellSchedulePanel*>(m_tabs->widget(i))) {
            m_tabs->setCurrentIndex(i);
            return existing;
        }
    }
    auto* bell = new BellSchedulePanel(m_audioEngine, m_bellEngine, m_tabs);
    const int idx = m_tabs->addTab(bell, QStringLiteral("Ders ve Zil Planı"));
    m_tabs->setCurrentIndex(idx);
    return bell;
}

TimetablePanel* MainWindow::openNewTimetableTab(const QString& title) {
    ++m_timetableTabCounter;
    auto* tt = new TimetablePanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_timetableTabCounter == 1 ? QStringLiteral("Sınıf Ders Programı")
                                      : QStringLiteral("Sınıf Ders Programı %1").arg(m_timetableTabCounter))
        : title;
    const int idx = m_tabs->addTab(tt, tabTitle);
    m_tabs->setCurrentIndex(idx);
    return tt;
}

PetitionPanel* MainWindow::openNewPetitionTab(const QString& title) {
    ++m_petitionTabCounter;
    auto* pet = new PetitionPanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_petitionTabCounter == 1 ? QStringLiteral("Dilekçe Taslağı")
                                     : QStringLiteral("Dilekçe Taslağı %1").arg(m_petitionTabCounter))
        : title;
    const int idx = m_tabs->addTab(pet, tabTitle);
    m_tabs->setCurrentIndex(idx);
    return pet;
}

ExamSeatingPanel* MainWindow::openNewExamSeatingTab(const QString& title) {
    ++m_examTabCounter;
    auto* ex = new ExamSeatingPanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_examTabCounter == 1 ? QStringLiteral("Kelebek Sınav Planı")
                                 : QStringLiteral("Kelebek Sınav Planı %1").arg(m_examTabCounter))
        : title;
    const int idx = m_tabs->addTab(ex, tabTitle);
    m_tabs->setCurrentIndex(idx);
    return ex;
}

DutyRosterPanel* MainWindow::openNewDutyRosterTab(const QString& title) {
    ++m_dutyTabCounter;
    auto* dr = new DutyRosterPanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_dutyTabCounter == 1 ? QStringLiteral("Nöbet Çizelgesi")
                                 : QStringLiteral("Nöbet Çizelgesi %1").arg(m_dutyTabCounter))
        : title;
    const int idx = m_tabs->addTab(dr, tabTitle);
    m_tabs->setCurrentIndex(idx);
    return dr;
}

QrCodePanel* MainWindow::openNewQrCodeTab(const QString& title) {
    ++m_qrTabCounter;
    auto* qr = new QrCodePanel(m_tabs);
    const QString tabTitle = title.isEmpty()
        ? (m_qrTabCounter == 1 ? QStringLiteral("QR Kod Oluşturucu")
                               : QStringLiteral("QR Kod Oluşturucu %1").arg(m_qrTabCounter))
        : title;
    const int idx = m_tabs->addTab(qr, tabTitle);
    m_tabs->setCurrentIndex(idx);

    connect(qr, &QrCodePanel::sendQrToActiveDesign, this, [this](const QImage& img, const QString& name) {
        SlideEditorPanel* target = activeDesignPanel();
        if (!target) target = openNewDesignTab(PagePreset::Presentation_16_9);
        target->insertEditedPhoto(img, name);
        m_tabs->setCurrentWidget(target);
    });
    return qr;
}

void MainWindow::setupSystemTray() {
    if (!QSystemTrayIcon::isSystemTrayAvailable()) return;
    m_trayIcon = new QSystemTrayIcon(QIcon(QStringLiteral(":/icons/app_icon.png")), this);
    m_trayIcon->setToolTip(QStringLiteral("OkulTorenStudio — Zil ve Okul Stüdyosu"));

    auto* trayMenu = new QMenu(this);
    trayMenu->addAction(QStringLiteral("Uygulamayı Göster"), this, [this]() {
        showNormal();
        raise();
        activateWindow();
    });
    trayMenu->addAction(QStringLiteral("Ders ve Zil Planını Aç"), this, [this]() {
        showNormal();
        raise();
        activateWindow();
        openNewBellScheduleTab();
    });
    trayMenu->addAction(QStringLiteral("Sesi Durdur"), this, [this]() {
        if (m_audioEngine) m_audioEngine->stopAll();
    });
    trayMenu->addSeparator();
    trayMenu->addAction(QStringLiteral("Tamamen Çıkış"), this, [this]() {
        m_forceQuit = true;
        close();
    });

    m_trayIcon->setContextMenu(trayMenu);
    connect(m_trayIcon, &QSystemTrayIcon::activated, this, [this](QSystemTrayIcon::ActivationReason reason) {
        if (reason == QSystemTrayIcon::Trigger || reason == QSystemTrayIcon::DoubleClick) {
            showNormal();
            raise();
            activateWindow();
        }
    });
    m_trayIcon->show();
}

void MainWindow::closeEvent(QCloseEvent* event) {
    if (!m_forceQuit && m_trayIcon && m_trayIcon->isVisible() && m_bellEngine && m_bellEngine->plan().active) {
        hide();
        m_trayIcon->showMessage(
            QStringLiteral("OkulTorenStudio Arka Planda Çalışıyor"),
            QStringLiteral("Aktif zil planı sistem tepsisinde takip ediliyor. Tamamen kapatmak için sağ tık > Tamamen Çıkış."),
            QSystemTrayIcon::Information, 3500);
        event->ignore();
        return;
    }

    // Açık tasarım sekmelerinde kaydedilmemiş değişiklik varsa sor
    for (int i = 0; i < m_tabs->count(); ++i) {
        if (auto* ed = qobject_cast<SlideEditorPanel*>(m_tabs->widget(i))) {
            if (!confirmCloseDesignPanel(ed)) {
                m_forceQuit = false;
                event->ignore();
                return;
            }
        }
    }

    // Temiz kapanışta kurtarma yedeklerini kaldır
    for (int i = 0; i < m_tabs->count(); ++i) {
        if (auto* ed = qobject_cast<SlideEditorPanel*>(m_tabs->widget(i))) {
            removeRecoveryFileFor(ed);
        }
    }

    if (m_trayIcon) m_trayIcon->hide();
    QMainWindow::closeEvent(event);
}

void MainWindow::onTabCloseRequested(int index) {
    if (index == 0 && m_tabs->widget(0) == m_homePanel) {
        return; // Ana Menü sekmesi sabit kalır
    }
    if (m_tabs->count() <= 1) {
        return;
    }
    QWidget* w = m_tabs->widget(index);
    if (auto* ed = qobject_cast<SlideEditorPanel*>(w)) {
        if (!confirmCloseDesignPanel(ed)) {
            return;
        }
        removeRecoveryFileFor(ed);
    }
    m_tabs->removeTab(index);
    if (w) w->deleteLater();
}

SlideEditorPanel* MainWindow::activeDesignPanel() const {
    if (auto* cur = qobject_cast<SlideEditorPanel*>(m_tabs->currentWidget())) {
        return cur;
    }
    for (int i = 0; i < m_tabs->count(); ++i) {
        if (auto* ed = qobject_cast<SlideEditorPanel*>(m_tabs->widget(i))) {
            return ed;
        }
    }
    return nullptr;
}

void MainWindow::launchDualScreenStage(SlideEditorPanel* editor, int startSlideIndex) {
    if (!editor) return;
    if (!m_presentationWindow) {
        m_presentationWindow = new PresentationWindow(m_audioEngine);
    }
    if (!m_presenterWindow) {
        m_presenterWindow = new PresenterWindow(m_audioEngine, m_presentationWindow);
    }
    m_presenterWindow->launchSession(editor->exportSlides(), startSlideIndex, QString());
}

void MainWindow::onOpenProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Proje Aç"), QString(),
        QStringLiteral("OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;
    openFileByPath(path);
}

void MainWindow::onSaveProject() {
    SlideEditorPanel* ed = activeDesignPanel();
    if (!ed) {
        statusBar()->showMessage(QStringLiteral("Kaydedilecek açık bir Sunum / Afiş sekmesi bulunamadı."), 4000);
        return;
    }
    saveDesignPanel(ed, false);
}

void MainWindow::onSaveProjectAs() {
    SlideEditorPanel* ed = activeDesignPanel();
    if (!ed) {
        statusBar()->showMessage(QStringLiteral("Farklı kaydedilecek açık bir Sunum / Afiş sekmesi bulunamadı."), 4000);
        return;
    }
    saveDesignPanel(ed, true);
}

bool MainWindow::saveDesignPanel(SlideEditorPanel* ed, bool forceSaveAs) {
    if (!ed) return false;

    QString path = ed->projectFilePath();
    if (forceSaveAs || path.isEmpty()) {
        const QString baseName = ed->property("baseTabTitle").toString().trimmed();
        QString suggested = path;
        if (suggested.isEmpty()) {
            const QString cleanBase = baseName.isEmpty() ? QStringLiteral("Tasarim") : baseName;
            if (!m_currentProjectPath.isEmpty()) {
                suggested = QFileInfo(m_currentProjectPath).dir().filePath(cleanBase + QStringLiteral(".toren"));
            } else {
                suggested = cleanBase + QStringLiteral(".toren");
            }
        }
        path = QFileDialog::getSaveFileName(
            this,
            forceSaveAs ? QStringLiteral("Projeyi Farklı Kaydet") : QStringLiteral("Projeyi Kaydet"),
            suggested,
            QStringLiteral("OkulToren Projesi (*.toren)"));
        if (path.isEmpty()) return false;
        if (!path.endsWith(QStringLiteral(".toren"), Qt::CaseInsensitive)) {
            path += QStringLiteral(".toren");
        }
    }

    const QFileInfo fi(path);
    ProjectData data = ProjectData::createBlankProject();
    data.projectTitle = fi.baseName();
    data.pagePreset = ed->currentPagePreset();
    data.slides = ed->exportSlides();

    QString err;
    if (!ProjectSerializer::saveProject(data, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Kaydetme Hatası"), err);
        return false;
    }

    ed->setProjectFilePath(path);
    ed->setProperty("baseTabTitle", fi.baseName());
    ed->setModified(false);
    updateDesignTabTitle(ed);
    removeRecoveryFileFor(ed);

    m_currentProjectPath = path;
    recordRecentFile(path);
    statusBar()->showMessage(
        QStringLiteral("Proje kaydedildi: %1 (%2)")
            .arg(fi.fileName(), QTime::currentTime().toString(QStringLiteral("HH:mm:ss"))),
        5000);
    return true;
}

bool MainWindow::confirmCloseDesignPanel(SlideEditorPanel* ed) {
    if (!ed || !ed->isModified()) return true;

    const int tabIdx = m_tabs->indexOf(ed);
    if (tabIdx >= 0) {
        m_tabs->setCurrentIndex(tabIdx);
    }
    const QString name = ed->property("baseTabTitle").toString();

    QMessageBox msg(this);
    msg.setWindowTitle(QStringLiteral("Kaydedilmemiş Değişiklikler"));
    msg.setIcon(QMessageBox::Question);
    msg.setText(QStringLiteral("“%1” projesinde kaydedilmemiş değişiklikler var.").arg(name.isEmpty() ? QStringLiteral("Tasarım") : name));
    msg.setInformativeText(QStringLiteral("Kapatmadan önce projeyi kaydetmek ister misiniz?"));
    auto* btnSave = msg.addButton(QStringLiteral("Kaydet"), QMessageBox::AcceptRole);
    auto* btnDiscard = msg.addButton(QStringLiteral("Kaydetmeden Kapat"), QMessageBox::DestructiveRole);
    auto* btnCancel = msg.addButton(QStringLiteral("İptal"), QMessageBox::RejectRole);
    msg.setDefaultButton(btnSave);
    msg.exec();

    if (msg.clickedButton() == btnCancel) {
        return false;
    }
    if (msg.clickedButton() == btnSave) {
        return saveDesignPanel(ed, false);
    }
    Q_UNUSED(btnDiscard);
    return true;
}

void MainWindow::updateDesignTabTitle(SlideEditorPanel* ed) {
    if (!ed || !m_tabs) return;
    const int idx = m_tabs->indexOf(ed);
    if (idx < 0) return;
    const QString base = ed->property("baseTabTitle").toString();
    const QString label = base.isEmpty() ? QStringLiteral("Tasarım") : base;
    m_tabs->setTabText(idx, ed->isModified() ? (label + QStringLiteral(" *")) : label);
    if (!ed->projectFilePath().isEmpty()) {
        m_tabs->setTabToolTip(idx, ed->projectFilePath());
    }
}

QString MainWindow::autoSaveDirectory() const {
    const QString base = QStandardPaths::writableLocation(QStandardPaths::AppDataLocation);
    return QDir(base).filePath(QStringLiteral("autosave"));
}

QString MainWindow::recoveryFilePathFor(const SlideEditorPanel* ed) const {
    if (!ed) return {};
    return QDir(autoSaveDirectory()).filePath(ed->recoveryId() + QStringLiteral(".toren"));
}

void MainWindow::removeRecoveryFileFor(const SlideEditorPanel* ed) {
    const QString p = recoveryFilePathFor(ed);
    if (!p.isEmpty() && QFile::exists(p)) {
        QFile::remove(p);
    }
}

void MainWindow::performAutoSaveBackup() {
    if (!m_tabs) return;
    int savedCount = 0;
    for (int i = 0; i < m_tabs->count(); ++i) {
        auto* ed = qobject_cast<SlideEditorPanel*>(m_tabs->widget(i));
        if (!ed || !ed->isModified()) continue;

        ProjectData data = ProjectData::createBlankProject();
        data.projectTitle = ed->property("baseTabTitle").toString();
        data.pagePreset = ed->currentPagePreset();
        data.slides = ed->exportSlides();

        if (ProjectSerializer::saveProject(data, recoveryFilePathFor(ed))) {
            ++savedCount;
        }
    }
    if (savedCount > 0) {
        statusBar()->showMessage(
            QStringLiteral("Otomatik kurtarma yedeği alındı (%1 proje — %2)")
                .arg(savedCount)
                .arg(QTime::currentTime().toString(QStringLiteral("HH:mm:ss"))),
            3500);
    }
}

void MainWindow::checkForAutoSaveRecovery() {
    QDir dir(autoSaveDirectory());
    if (!dir.exists()) return;
    const QFileInfoList files = dir.entryInfoList({QStringLiteral("*.toren")}, QDir::Files, QDir::Time);
    if (files.isEmpty()) return;

    const auto reply = QMessageBox::question(
        this,
        QStringLiteral("Otomatik Yedek Kurtarma"),
        QStringLiteral("Önceki oturumdan kurtarılabilecek %1 adet otomatik yedek proje bulundu.\n\n"
                       "Projeleri kurtarmak ister misiniz?").arg(files.size()),
        QMessageBox::Yes | QMessageBox::No,
        QMessageBox::Yes);

    if (reply == QMessageBox::Yes) {
        int recovered = 0;
        for (const QFileInfo& fi : files) {
            ProjectData loaded;
            if (ProjectSerializer::loadProject(fi.absoluteFilePath(), loaded)) {
                const QString title = loaded.projectTitle.trimmed().isEmpty()
                    ? QStringLiteral("Kurtarılan Tasarım")
                    : (loaded.projectTitle.trimmed() + QStringLiteral(" (Kurtarılan)"));
                SlideEditorPanel* ed = openNewDesignTab(loaded.pagePreset, title);
                ed->setSlides(loaded.slides);
                ed->setModified(true);
                updateDesignTabTitle(ed);
                ++recovered;
            }
            QFile::remove(fi.absoluteFilePath());
        }
        if (recovered > 0) {
            statusBar()->showMessage(QStringLiteral("%1 adet proje otomatik yedekten kurtarıldı.").arg(recovered), 6000);
        }
    } else {
        for (const QFileInfo& fi : files) {
            QFile::remove(fi.absoluteFilePath());
        }
    }
}

} // namespace OkulToren
