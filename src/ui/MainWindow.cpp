#include "ui/MainWindow.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/ProjectSerializer.hpp"
#include "templates/TemplateFactory.hpp"

#include <QAction>
#include <QFileDialog>
#include <QKeySequence>
#include <QLabel>
#include <QMenuBar>
#include <QMessageBox>
#include <QShortcut>
#include <QStatusBar>
#include <QToolBar>

namespace OkulToren {

MainWindow::MainWindow(QWidget* parent)
    : QMainWindow(parent) {
    setWindowTitle(QStringLiteral("OkulTorenStudio — Okul Tören, İstiklal Marşı, Sunum (PPTX/PDF) ve Afiş Stüdyosu"));
    resize(1540, 920);

    m_audioEngine = new AudioEngine(this);
    m_clockEngine = new ScheduleClockEngine(this);

    m_presentationWindow = new PresentationWindow(m_audioEngine);
    m_presenterWindow = new PresenterWindow(m_audioEngine, m_presentationWindow);

    // Top Menu & Quick Action Toolbar
    auto* fileMenu = menuBar()->addMenu(QStringLiteral("&Dosya"));
    auto* actNew = fileMenu->addAction(QStringLiteral("Yeni Tören Projesi"));
    auto* actOpen = fileMenu->addAction(QStringLiteral("Tören Projesi Aç (.toren)..."));
    auto* actSave = fileMenu->addAction(QStringLiteral("Tören Projesini Kaydet (.toren)..."));
    fileMenu->addSeparator();
    auto* actOpenPptx = fileMenu->addAction(QStringLiteral("Sunum Aç (PPTX / PPT / ODP / PDF)..."));
    auto* actOpenPoster = fileMenu->addAction(QStringLiteral("Afiş Aç (PDF / SVG / PPTX / PNG)..."));
    fileMenu->addSeparator();
    auto* actQuit = fileMenu->addAction(QStringLiteral("Çıkış"));

    auto* stageMenu = menuBar()->addMenu(QStringLiteral("&Sahne ve Sunum"));
    auto* actStartF5 = stageMenu->addAction(QStringLiteral("Sunucu ve Sunum Ekranını Başlat (F5)"));
    actStartF5->setShortcut(QKeySequence(Qt::Key_F5));
    auto* actStartCurrent = stageMenu->addAction(QStringLiteral("Aktif Slayttan Başlat (Shift+F5)"));
    actStartCurrent->setShortcut(QKeySequence(Qt::SHIFT | Qt::Key_F5));

    auto* topBar = addToolBar(QStringLiteral("Ana Araç Çubuğu"));
    topBar->setMovable(false);
    topBar->addAction(actNew);
    topBar->addAction(actOpen);
    topBar->addAction(actSave);
    topBar->addSeparator();
    topBar->addAction(actOpenPptx);
    topBar->addAction(actOpenPoster);
    topBar->addSeparator();
    topBar->addAction(actStartF5);

    // Central Workspace Tabs
    m_tabs = new QTabWidget(this);
    m_tabs->setDocumentMode(true);
    m_tabs->setStyleSheet(QStringLiteral(
        "QTabBar::tab { font-size: 14px; font-weight: bold; padding: 10px 22px; background: #1E293B; color: #CBD5E1; border-top-left-radius: 6px; border-top-right-radius: 6px; margin-right: 4px; }"
        "QTabBar::tab:selected { background: #2563EB; color: #FFFFFF; }"));

    m_ceremonyPanel = new CeremonyPanel(m_audioEngine, m_clockEngine, this);
    m_slideEditor = new SlideEditorPanel(this);
    m_posterEditor = new PosterEditorPanel(this);

    m_tabs->addTab(m_ceremonyPanel, QStringLiteral("1. Tören Akışı, Saygı Duruşu ve Ses Kumandası"));
    m_tabs->addTab(m_slideEditor, QStringLiteral("2. Sunum Stüdyosu (PPTX / PPT / ODP / PDF)"));
    m_tabs->addTab(m_posterEditor, QStringLiteral("3. Afiş Stüdyosu (PDF / SVG / PPTX / PNG / Şablonlar)"));
    setCentralWidget(m_tabs);

    // Status Bar
    const QString loStatus = LibreOfficeBridge::isAvailable()
        ? QStringLiteral("Aktif (Tam PPT/ODP/SmartArt Köprüsü Hazır)")
        : QStringLiteral("Yerleşik C++ OpenXML + Poppler Motoru Aktif");
    statusBar()->showMessage(QStringLiteral("OkulTorenStudio Hazır  |  Belge Motoru: ") + loStatus);

    connect(m_audioEngine, &AudioEngine::statusChanged, this, [this](const QString& st, bool) {
        statusBar()->showMessage(QStringLiteral("Ses & Tören Durumu: ") + st);
    });

    // Wire signals
    connect(actNew, &QAction::triggered, this, &MainWindow::onNewProjectDialog);
    connect(actOpen, &QAction::triggered, this, &MainWindow::onOpenProjectDialog);
    connect(actSave, &QAction::triggered, this, &MainWindow::onSaveProjectDialog);
    connect(actQuit, &QAction::triggered, this, &QWidget::close);

    connect(actOpenPptx, &QAction::triggered, this, [this]() {
        m_tabs->setCurrentWidget(m_slideEditor);
        m_slideEditor->openPresentationFileDialog();
    });
    connect(actOpenPoster, &QAction::triggered, this, [this]() {
        m_tabs->setCurrentWidget(m_posterEditor);
        m_posterEditor->openPosterFileDialog();
    });

    connect(actStartF5, &QAction::triggered, this, [this]() { launchDualScreenStage(0); });
    connect(actStartCurrent, &QAction::triggered, this, [this]() {
        launchDualScreenStage(m_slideEditor->currentSlideIndex());
    });

    connect(m_ceremonyPanel, &CeremonyPanel::presetSelected, this, &MainWindow::onPresetSelected);
    connect(m_ceremonyPanel, &CeremonyPanel::openPresenterConsoleRequested, this, [this]() {
        launchDualScreenStage(0);
    });
    connect(m_ceremonyPanel, &CeremonyPanel::stepLaunchSlideRequested, this,
            [this](int slideIndex, const QString& lowerThird, const QString& prompterText) {
                if (!m_presenterWindow->isVisible()) {
                    launchDualScreenStage(std::max(0, slideIndex));
                }
                m_presenterWindow->applyExternalCue(slideIndex, lowerThird, prompterText);
            });

    connect(m_slideEditor, &SlideEditorPanel::startPresentationRequested, this, &MainWindow::launchDualScreenStage);

    // Load default 29 Ekim Ceremony + Deck + Poster project out of the box
    loadProjectData(TemplateFactory::createProjectFromPreset(2, QStringLiteral("Cumhuriyet Anadolu Lisesi")));
    m_clockEngine->startMonitoring();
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

void MainWindow::loadProjectData(const ProjectData& project) {
    m_project = project;
    m_ceremonyPanel->loadFromProject(project);
    m_slideEditor->setSlides(project.slides);
    m_posterEditor->setSchoolNameHint(project.schoolName);
    if (!project.posters.isEmpty()) {
        m_posterEditor->setPosterDocument(project.posters.first());
    }
}

ProjectData MainWindow::collectProjectData() {
    ProjectData out = m_project;
    m_ceremonyPanel->saveIntoProject(out);
    out.slides = m_slideEditor->exportSlides();
    out.posters = {m_posterEditor->exportPosterDocument()};
    out.activePosterIndex = 0;
    return out;
}

void MainWindow::switchActiveTab(int index) {
    if (index >= 0 && index < m_tabs->count()) {
        m_tabs->setCurrentIndex(index);
    }
}

void MainWindow::launchDualScreenStage(int startSlideIndex) {
    const QVector<SlideData> slides = m_slideEditor->exportSlides();
    m_presenterWindow->launchSession(slides, startSlideIndex, m_ceremonyPanel->anthemFilePath());
}

void MainWindow::onPresetSelected(int presetIndex, const QString& schoolName) {
    const QString name = schoolName.isEmpty() ? QStringLiteral("Okulumuz") : schoolName;
    loadProjectData(TemplateFactory::createProjectFromPreset(presetIndex, name));
    statusBar()->showMessage(QStringLiteral("Tören şablonu, sunum slaytları ve afiş yüklendi: ")
                             + TemplateFactory::ceremonyPresetNames().value(presetIndex));
}

void MainWindow::onNewProjectDialog() {
    loadProjectData(TemplateFactory::createProjectFromPreset(0, QStringLiteral("Cumhuriyet Anadolu Lisesi")));
    m_currentProjectPath.clear();
}

void MainWindow::onOpenProjectDialog() {
    const QString path = QFileDialog::getOpenFileName(
        this, QStringLiteral("Tören Projesi Aç"), QString(),
        QStringLiteral("OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;

    ProjectData loaded;
    QString err;
    if (!ProjectSerializer::loadProject(path, loaded, &err)) {
        QMessageBox::warning(this, QStringLiteral("Proje Açılamadı"), err);
        return;
    }
    m_currentProjectPath = path;
    loadProjectData(loaded);
}

void MainWindow::onSaveProjectDialog() {
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("Tören Projesini Kaydet"),
        m_currentProjectPath.isEmpty() ? QStringLiteral("OkulToreni.toren") : m_currentProjectPath,
        QStringLiteral("OkulToren Projesi (*.toren)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".toren"), Qt::CaseInsensitive)) {
        path += QStringLiteral(".toren");
    }

    QString err;
    if (!ProjectSerializer::saveProject(collectProjectData(), path, &err)) {
        QMessageBox::warning(this, QStringLiteral("Kaydetme Hatası"), err);
        return;
    }
    m_currentProjectPath = path;
    QMessageBox::information(this, QStringLiteral("Proje Kaydedildi"),
                             QStringLiteral("Tüm tören akışı, slaytlar ve afiş kaydedildi:\n") + path);
}

} // namespace OkulToren
