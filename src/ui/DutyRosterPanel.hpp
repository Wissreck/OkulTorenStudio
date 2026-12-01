#pragma once

#include "school/DutyRosterSolver.hpp"

#include <QCheckBox>
#include <QComboBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QSpinBox>
#include <QTableWidget>
#include <QWidget>
#include <array>

namespace OkulToren {

class DutyRosterPanel : public QWidget {
    Q_OBJECT
public:
    explicit DutyRosterPanel(QWidget* parent = nullptr);

    void setDataset(const DutyRosterDataset& data);
    const DutyRosterDataset& dataset() const { return m_data; }

public slots:
    void runDutySolver();

private slots:
    void addLocation();
    void removeSelectedLocation();
    void addTeacher();
    void removeSelectedTeacher();
    void onTeacherSelected(int row);
    void syncSelectedTeacherConstraints();

    void refreshRosterGrid();
    void saveProjectDialog();
    void openProjectDialog();
    void exportPdfDialog();
    void printRosterDialog();

private:
    void populateSampleSchoolIfEmpty();
    void rebuildLocationsList();
    void rebuildTeachersList();
    void paintRosterPage(QPainter* painter, const QRectF& pageRect) const;

    DutyRosterDataset m_data;
    unsigned int m_seedCounter = 42;
    bool m_updatingUi = false;

    QLineEdit* m_titleEdit = nullptr;
    QComboBox* m_daysCombo = nullptr;
    QLabel* m_statusLabel = nullptr;

    QLineEdit* m_locNameEdit = nullptr;
    QListWidget* m_locList = nullptr;

    QLineEdit* m_tchNameEdit = nullptr;
    QLineEdit* m_tchBranchEdit = nullptr;
    QListWidget* m_tchList = nullptr;
    QSpinBox* m_weeklyDutySpin = nullptr;
    std::array<QCheckBox*, 6> m_closedDayChecks{};

    QTableWidget* m_rosterGrid = nullptr;
};

} // namespace OkulToren
