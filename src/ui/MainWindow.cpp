#include "ui/MainWindow.hpp"
#include "io/ProjectSerializer.hpp"

#include <QAction>
#include <QActionGroup>
#include <QApplication>
#include <QComboBox>
#include <QFileDialog>
#include <QKeySequence>
#include <QMenu>
#include <QMenuBar>
#include <QMessageBox>
#include <QStatusBar>
#include <QToolButton>

namespace OkulToren {

MainWindow::MainWindow(QWidget* parent)
    : QMainWindow(parent) {
    setWindowTitle(QStringLiteral("OkulTorenStudio v2.2.0"));
    resize(1500, 910);

    m_audioEngine = new AudioEngine(this);
    m_bellEngine = new BellScheduleEngine(this);
    m_bellEngine->startMonitoring();

    m_presentationWindow = new PresentationWindow(m_audioEngine);
    m_presenterWindow = new PresenterWindow(m_audioEngine, m_presentationWindow);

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
    auto* actNewBell = newSubMenu->addAction(QStringLiteral("Ders ve Zil Planı Sekmesi"));
    auto* actNewTimetable = newSubMenu->addAction(QStringLiteral("Sınıf Ders Programı Sekmesi"));
    auto* actNewPetition = newSubMenu->addAction(QStringLiteral("Dilekçe Taslağı Sekmesi"));

    fileMenu->addSeparator();
    auto* actOpenDoc = fileMenu->addAction(QStringLiteral("Dosya Aç (PPTX / PDF / SVG / PNG)..."));
    auto* actOpenProj = fileMenu->addAction(QStringLiteral("Proje Aç (.toren)..."));
    auto* actSaveProj = fileMenu->addAction(QStringLiteral("Proje Kaydet (.toren)..."));
    fileMenu->addSeparator();
    auto* actQuit = fileMenu->addAction(QStringLiteral("Çıkış"));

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
    // Browser-Style Closable Tab Widget + "+" New Tab Menu Button + Theme Combo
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
    cornerPlus->setMenu(newSubMenu);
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

    // Wire menu actions
    connect(actNewDesign, &QAction::triggered, this, [this]() { openNewDesignTab(PagePreset::Presentation_16_9); });
    connect(actNewPosterA4, &QAction::triggered, this, [this]() { openNewDesignTab(PagePreset::Poster_A4_Portrait, QStringLiteral("A4 Afiş")); });
    connect(actNewPhoto, &QAction::triggered, this, [this]() { openNewPhotoEditorTab(); });
    connect(actNewBell, &QAction::triggered, this, [this]() { openNewBellScheduleTab(); });
    connect(actNewTimetable, &QAction::triggered, this, [this]() { openNewTimetableTab(); });
    connect(actNewPetition, &QAction::triggered, this, [this]() { openNewPetitionTab(); });

    connect(actOpenDoc, &QAction::triggered, this, [this]() {
        SlideEditorPanel* ed = activeDesignPanel();
        if (!ed) ed = openNewDesignTab(PagePreset::Presentation_16_9);
        ed->openAnyFileDialog();
    });
    connect(actOpenProj, &QAction::triggered, this, &MainWindow::onOpenProjectDialog);
    connect(actSaveProj, &QAction::triggered, this, &MainWindow::onSaveProjectDialog);
    connect(actQuit, &QAction::triggered, this, &QWidget::close);
    connect(actStartF5, &QAction::triggered, this, [this]() {
        if (auto* ed = activeDesignPanel()) {
            launchDualScreenStage(ed, ed->currentSlideIndex());
        }
    });

    connect(m_audioEngine, &AudioEngine::statusChanged, this, [this](const QString& st, bool) {
        statusBar()->showMessage(st);
    });

    statusBar()->showMessage(QStringLiteral("Hazır"));

    openNewDesignTab(PagePreset::Presentation_16_9, QStringLiteral("Tasarım 1"));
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

void MainWindow::onTabCloseRequested(int index) {
    if (m_tabs->count() <= 1) {
        QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("En az bir açık sekme bulunmalıdır."));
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
    m_presenterWindow->launchSession(editor->exportSlides(), startSlideIndex, QString());
}

void MainWindow::onOpenProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Proje Aç"), QString(),
        QStringLiteral("OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;

    ProjectData loaded;
    QString err;
    if (!ProjectSerializer::loadProject(path, loaded, &err)) {
        QMessageBox::warning(this, QStringLiteral("Proje Açılamadı"), err);
        return;
    }
    m_currentProjectPath = path;
    SlideEditorPanel* ed = openNewDesignTab(loaded.pagePreset, loaded.projectTitle);
    ed->setSlides(loaded.slides);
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
    }
}

} // namespace OkulToren
