#pragma once

#include "audio/AudioEngine.hpp"
#include "audio/ScheduleClockEngine.hpp"
#include "models/DocumentModels.hpp"
#include "ui/CeremonyPanel.hpp"
#include "ui/PosterEditorPanel.hpp"
#include "ui/PresentationWindow.hpp"
#include "ui/PresenterWindow.hpp"
#include "ui/SlideEditorPanel.hpp"

#include <QMainWindow>
#include <QTabWidget>

namespace OkulToren {

class MainWindow : public QMainWindow {
    Q_OBJECT
public:
    explicit MainWindow(QWidget* parent = nullptr);
    ~MainWindow() override;

    void loadProjectData(const ProjectData& project);
    ProjectData collectProjectData();

    void switchActiveTab(int index);
    void launchDualScreenStage(int startSlideIndex = 0);

    CeremonyPanel* ceremonyPanel() const { return m_ceremonyPanel; }
    SlideEditorPanel* slideEditorPanel() const { return m_slideEditor; }
    PosterEditorPanel* posterEditorPanel() const { return m_posterEditor; }
    PresenterWindow* presenterWindow() const { return m_presenterWindow; }
    PresentationWindow* presentationWindow() const { return m_presentationWindow; }

private slots:
    void onNewProjectDialog();
    void onOpenProjectDialog();
    void onSaveProjectDialog();
    void onPresetSelected(int presetIndex, const QString& schoolName);

private:
    ProjectData m_project;
    QString m_currentProjectPath;

    AudioEngine* m_audioEngine = nullptr;
    ScheduleClockEngine* m_clockEngine = nullptr;

    QTabWidget* m_tabs = nullptr;
    CeremonyPanel* m_ceremonyPanel = nullptr;
    SlideEditorPanel* m_slideEditor = nullptr;
    PosterEditorPanel* m_posterEditor = nullptr;

    PresentationWindow* m_presentationWindow = nullptr;
    PresenterWindow* m_presenterWindow = nullptr;
};

} // namespace OkulToren
