#pragma once

#include "audio/AudioEngine.hpp"
#include "audio/BellScheduleEngine.hpp"

#include <QCheckBox>
#include <QLabel>
#include <QLineEdit>
#include <QProgressBar>
#include <QSpinBox>
#include <QTableWidget>
#include <QWidget>
#include <array>

namespace OkulToren {

class BellSchedulePanel : public QWidget {
    Q_OBJECT
public:
    explicit BellSchedulePanel(
        AudioEngine* audioEngine,
        BellScheduleEngine* bellEngine,
        QWidget* parent = nullptr);

    void setPlan(const BellSchedulePlan& plan);
    BellSchedulePlan currentPlan() const { return m_plan; }

private slots:
    void syncPlanFromUi();
    void rebuildLessonsTable();
    void setPeriodCount(int count);
    void addSinglePeriod();
    void removeSelectedPeriod();

private:
    AudioEngine* m_audio = nullptr;
    BellScheduleEngine* m_bellEngine = nullptr;
    BellSchedulePlan m_plan;
    bool m_updatingUi = false;

    // Top live clock & status
    QLabel* m_clockLabel = nullptr;
    QLabel* m_nextBellLabel = nullptr;
    QCheckBox* m_chkPlanActive = nullptr;
    QLineEdit* m_planNameEdit = nullptr;

    // Day selection
    QCheckBox* m_chkEveryDay = nullptr;
    std::array<QCheckBox*, 7> m_dayChecks{};

    // Global bell sounds
    QLineEdit* m_entryBellEdit = nullptr;
    QLineEdit* m_exitBellEdit = nullptr;

    // Manual lessons table
    QTableWidget* m_table = nullptr;

    // Imported Saygı Duruşu & İstiklal Marşı / Ses Player
    QLineEdit* m_silenceAudioEdit = nullptr;
    QLineEdit* m_anthemAudioEdit = nullptr;
    QSpinBox* m_silenceSecSpin = nullptr;
    QCheckBox* m_chkAnthemAfterSilence = nullptr;
    QLabel* m_silenceStatusLabel = nullptr;
    QProgressBar* m_silenceProgress = nullptr;
    QLabel* m_audioStatusLabel = nullptr;
};

} // namespace OkulToren
