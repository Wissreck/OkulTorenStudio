#pragma once

#include "audio/AudioEngine.hpp"
#include "audio/BellScheduleEngine.hpp"
#include "models/DocumentModels.hpp"
#include "ui/BellSchedulePanel.hpp"
#include "ui/DutyRosterPanel.hpp"
#include "ui/ExamSeatingPanel.hpp"
#include "ui/HomePanel.hpp"
#include "ui/PetitionPanel.hpp"
#include "ui/PhotoEditorPanel.hpp"
#include "ui/PresentationWindow.hpp"
#include "ui/PresenterWindow.hpp"
#include "ui/QrCodePanel.hpp"
#include "ui/SlideEditorPanel.hpp"
#include "ui/ThemeManager.hpp"
#include "ui/TimetablePanel.hpp"

#include <QAction>
#include <QComboBox>
#include <QMainWindow>
#include <QStringList>
#include <QSystemTrayIcon>
#include <QTabWidget>
#include <array>

namespace OkulToren {

class MainWindow : public QMainWindow {
    Q_OBJECT
public:
    explicit MainWindow(QWidget* parent = nullptr);
    ~MainWindow() override;

    SlideEditorPanel* openNewDesignTab(PagePreset preset = PagePreset::Presentation_16_9, const QString& title = QString());
    PhotoEditorPanel* openNewPhotoEditorTab(const QString& title = QString());
    BellSchedulePanel* openNewBellScheduleTab();
    TimetablePanel* openNewTimetableTab(const QString& title = QString());
    PetitionPanel* openNewPetitionTab(const QString& title = QString());
    ExamSeatingPanel* openNewExamSeatingTab(const QString& title = QString());
    DutyRosterPanel* openNewDutyRosterTab(const QString& title = QString());
    QrCodePanel* openNewQrCodeTab(const QString& title = QString());

    void openExternalFileDialog();
    void openFileByPath(const QString& filePath);
    void launchDualScreenStage(SlideEditorPanel* editor, int startSlideIndex = 0);
    void applyAppTheme(AppTheme theme);

protected:
    void closeEvent(QCloseEvent* event) override;

private slots:
    void onTabCloseRequested(int index);
    void onOpenProjectDialog();
    void onSaveProjectDialog();

private:
    SlideEditorPanel* activeDesignPanel() const;
    void setupSystemTray();
    void loadRecentFiles();
    void recordRecentFile(const QString& filePath);
    void clearRecentFiles();

    AudioEngine* m_audioEngine = nullptr;
    BellScheduleEngine* m_bellEngine = nullptr;
    QSystemTrayIcon* m_trayIcon = nullptr;
    bool m_forceQuit = false;

    QTabWidget* m_tabs = nullptr;
    HomePanel* m_homePanel = nullptr;
    QComboBox* m_themeCombo = nullptr;
    std::array<QAction*, 4> m_themeActions{};
    bool m_syncingTheme = false;

    PresentationWindow* m_presentationWindow = nullptr;
    PresenterWindow* m_presenterWindow = nullptr;
    int m_designTabCounter = 0;
    int m_photoTabCounter = 0;
    int m_timetableTabCounter = 0;
    int m_petitionTabCounter = 0;
    int m_examTabCounter = 0;
    int m_dutyTabCounter = 0;
    int m_qrTabCounter = 0;
    QString m_currentProjectPath;
    QStringList m_recentFiles;
};

} // namespace OkulToren
