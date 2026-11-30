#pragma once

#include "audio/AudioEngine.hpp"
#include "audio/ScheduleClockEngine.hpp"
#include "models/DocumentModels.hpp"

#include <QCheckBox>
#include <QComboBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QProgressBar>
#include <QPushButton>
#include <QSlider>
#include <QSpinBox>
#include <QTableWidget>
#include <QTimeEdit>
#include <QWidget>

namespace OkulToren {

class CeremonyPanel : public QWidget {
    Q_OBJECT
public:
    explicit CeremonyPanel(
        AudioEngine* audioEngine,
        ScheduleClockEngine* clockEngine,
        QWidget* parent = nullptr);

    void loadFromProject(const ProjectData& project);
    void saveIntoProject(ProjectData& project) const;

    QString anthemFilePath() const { return m_anthemPathEdit->text().trimmed(); }

signals:
    void presetSelected(int presetIndex, const QString& schoolName);
    void stepLaunchSlideRequested(int slideIndex, const QString& lowerThird, const QString& prompterText);
    void openPresenterConsoleRequested();

private slots:
    void onStepRowSelected(int currentRow);
    void applyCurrentStepEdits();
    void executeSelectedStep();
    void addNewStep();
    void removeSelectedStep();
    void moveSelectedStep(int delta);
    void syncScheduleTriggerFromUi();
    void onScheduledTriggerFired(const ScheduledTrigger& trigger);

private:
    void refreshStepsTable();
    void refreshAudioLibraryList();

    AudioEngine* m_audio = nullptr;
    ScheduleClockEngine* m_clock = nullptr;
    bool m_updatingUi = false;

    QVector<CeremonyStep> m_steps;
    QVector<AudioLibraryItem> m_audioItems;
    ScheduledTrigger m_primaryTrigger;

    QComboBox* m_comboPreset = nullptr;
    QLineEdit* m_schoolNameEdit = nullptr;

    QTableWidget* m_stepsTable = nullptr;
    QLineEdit* m_stepTitleEdit = nullptr;
    QComboBox* m_stepTypeCombo = nullptr;
    QSpinBox* m_stepDurationSpin = nullptr;
    QComboBox* m_stepToneCombo = nullptr;
    QSpinBox* m_stepSlideSpin = nullptr;
    QLineEdit* m_stepLowerThirdEdit = nullptr;
    QPlainTextEdit* m_stepPrompterEdit = nullptr;

    // Audio library & Anthem path
    QLineEdit* m_anthemPathEdit = nullptr;
    QListWidget* m_audioList = nullptr;

    // Live Control Deck
    QLabel* m_liveClockLabel = nullptr;
    QLabel* m_triggerCountdownLabel = nullptr;
    QCheckBox* m_chkScheduleEnable = nullptr;
    QTimeEdit* m_timeScheduleEdit = nullptr;
    QComboBox* m_comboScheduleAction = nullptr;

    QSpinBox* m_silenceDurationSpin = nullptr;
    QComboBox* m_silenceToneCombo = nullptr;
    QCheckBox* m_chkAutoAnthemAfterSilence = nullptr;
    QLabel* m_silenceCountdownBig = nullptr;
    QProgressBar* m_silenceProgressBar = nullptr;

    QLabel* m_audioStatusLabel = nullptr;
    QSlider* m_seekSlider = nullptr;
    QSlider* m_volMainSlider = nullptr;
    QSlider* m_volBgSlider = nullptr;
};

} // namespace OkulToren
