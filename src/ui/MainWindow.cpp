#include "ui/MainWindow.hpp"
#include "io/ProjectSerializer.hpp"
#include "ui/UiAnimations.hpp"

#include <QAction>
#include <QActionGroup>
#include <QApplication>
#include <QCloseEvent>
#include <QComboBox>
#include <QFileDialog>
#include <QFileInfo>
#include <QIcon>
#include <QKeySequence>
#include <QMenu>
#include <QMenuBar>
#include <QMessageBox>
#include <QSettings>
#include <QStatusBar>
#include <QTabBar>
#include <QToolButton>

namespace OkulToren {

MainWindow::MainWindow(QWidget* parent)
    : QMainWindow(parent) {
    setWindowTitle(QStringLiteral("OkulTorenStudio v2.4.1"));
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
    auto* actSaveProj = fileMenu->addAction(QStringLiteral("Proje Kaydet (.toren)..."));
    actSaveProj->setShortcut(QKeySequence::Save);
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
    connect(actNewBell, &QAction::triggered, this, [this]() { openNewBellScheduleTab(); });
    connect(actNewTimetable, &QAction::triggered, this, [this]() { openNewTimetableTab(); });
    connect(actNewPetition, &QAction::triggered, this, [this]() { openNewPetitionTab(); });
    connect(actNewExam, &QAction::triggered, this, [this]() { openNewExamSeatingTab(); });
    connect(actNewDuty, &QAction::triggered, this, [this]() { openNewDutyRosterTab(); });
    connect(actNewQr, &QAction::triggered, this, [this]() { openNewQrCodeTab(); });

    connect(actOpenDoc, &QAction::triggered, this, &MainWindow::openExternalFileDialog);
    connect(actOpenProj, &QAction::triggered, this, &MainWindow::onOpenProjectDialog);
    connect(actSaveProj, &QAction::triggered, this, &MainWindow::onSaveProjectDialog);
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

    setupSystemTray();
    loadRecentFiles();
    statusBar()->showMessage(QStringLiteral("Hazır"));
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
        SlideEditorPanel* ed = openNewDesignTab(loaded.pagePreset, loaded.projectTitle);
        ed->setSlides(loaded.slides);
        recordRecentFile(filePath);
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
    recordRecentFile(filePath);
}

SlideEditorPanel* MainWindow::openNewDesignTab(PagePreset preset, const QString& title) {
    ++m_designTabCounter;
    auto* editor = new SlideEditorPanel(preset, m_tabs);
    const QString tabTitle = title.isEmpty() ? QStringLiteral("Tasarım %1").arg(m_designTabCounter) : title;
    const int idx = m_tabs->addTab(editor, tabTitle);
    m_tabs->setCurrentIndex(idx);

    connect(editor, &SlideEditorPanel::startPresentationRequested, this, [this, editor](int startSlide) {
        launchDualScreenStage(editor, startSlide);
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

void MainWindow::onSaveProjectDialog() {
    SlideEditorPanel* ed = activeDesignPanel();
    if (!ed) return;

    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Projeyi Kaydet"),
        m_currentProjectPath.isEmpty() ? QStringLiteral("Tasarim.toren") : m_currentProjectPath,
        QStringLiteral("OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".toren"), Qt::CaseInsensitive)) path += QStringLiteral(".toren");

    ProjectData data = ProjectData::createBlankProject();
    data.slides = ed->exportSlides();

    QString err;
    if (!ProjectSerializer::saveProject(data, path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Hata"), err);
    } else {
        m_currentProjectPath = path;
        recordRecentFile(path);
    }
}

} // namespace OkulToren
