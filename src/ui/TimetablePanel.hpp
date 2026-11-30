#pragma once

#include "timetable/TimetableModels.hpp"
#include "timetable/TimetableSolver.hpp"

#include <QComboBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QSpinBox>
#include <QTableWidget>
#include <QWidget>

namespace OkulToren {

class TimetablePanel : public QWidget {
    Q_OBJECT
public:
    explicit TimetablePanel(QWidget* parent = nullptr);

    void setDataset(const TimetableDataset& data);
    const TimetableDataset& dataset() const { return m_data; }

public slots:
    void runAutoSolver();

private slots:
    void onGridDimensionsChanged();
    void addClassGroup();
    void removeSelectedClassGroup();
    void addTeacher();
    void removeSelectedTeacher();
    void onTeacherRowSelected(int row);
    void onAvailabilityCellClicked(int row, int col);
    void addRoom();
    void removeSelectedRoom();
    void addCourseAssignment();
    void removeSelectedAssignment();

    void refreshViewEntityCombo();
    void refreshTimetableGrid();
    void onTimetableGridCellClicked(int row, int col);

    void saveProjectDialog();
    void openProjectDialog();
    void exportAllToPdfDialog();
    void printCurrentTimetableDialog();

private:
    void populateSampleEditableSchoolIfEmpty();
    void rebuildClassesList();
    void rebuildTeachersList();
    void rebuildAvailabilityTable();
    void rebuildRoomsList();
    void rebuildAssignmentsTable();
    void paintEntityTimetablePage(QPainter* painter, const QRectF& pageRect, int viewMode, const QString& entityId, const QString& entityTitle) const;

    TimetableDataset m_data;
    bool m_updatingUi = false;

    // Top controls
    QComboBox* m_daysCombo = nullptr;
    QSpinBox* m_periodsSpin = nullptr;
    QLabel* m_solverStatusLabel = nullptr;

    // Left Data Setup Tabs
    QListWidget* m_classList = nullptr;
    QLineEdit* m_newClassNameEdit = nullptr;

    QListWidget* m_teacherList = nullptr;
    QLineEdit* m_newTeacherNameEdit = nullptr;
    QLineEdit* m_newTeacherBranchEdit = nullptr;
    QSpinBox* m_teacherMaxDailySpin = nullptr;
    QTableWidget* m_availabilityTable = nullptr;

    QListWidget* m_roomList = nullptr;
    QLineEdit* m_newRoomNameEdit = nullptr;

    QComboBox* m_assignClassCombo = nullptr;
    QComboBox* m_assignTeacherCombo = nullptr;
    QComboBox* m_assignRoomCombo = nullptr;
    QLineEdit* m_assignSubjectEdit = nullptr;
    QSpinBox* m_assignHoursSpin = nullptr;
    QComboBox* m_assignPatternCombo = nullptr;
    QTableWidget* m_assignmentsTable = nullptr;

    // Right Timetable Grid View & Interactive Swap
    QComboBox* m_viewModeCombo = nullptr; // 0=Class, 1=Teacher, 2=Room
    QComboBox* m_viewEntityCombo = nullptr;
    QTableWidget* m_timetableGrid = nullptr;
    QString m_selectedSwapBlockId;
    QLabel* m_swapHintLabel = nullptr;
};

} // namespace OkulToren
