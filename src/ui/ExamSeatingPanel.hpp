#pragma once

#include "school/ExamSeatingSolver.hpp"

#include <QComboBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QSpinBox>
#include <QTableWidget>
#include <QWidget>

namespace OkulToren {

class ExamSeatingPanel : public QWidget {
    Q_OBJECT
public:
    explicit ExamSeatingPanel(QWidget* parent = nullptr);

    void setDataset(const ExamSeatingDataset& data);
    const ExamSeatingDataset& dataset() const { return m_data; }

public slots:
    void runKelebekSolver();

private slots:
    void addHall();
    void removeSelectedHall();
    void addSingleStudent();
    void importBulkStudentsFromText();
    void importStudentsCsvDialog();
    void clearAllStudents();

    void refreshHallSelector();
    void refreshSeatingViews();

    void saveProjectDialog();
    void openProjectDialog();
    void exportAllPdfDialog();
    void printCurrentHallDialog();

private:
    void populateSampleExamIfEmpty();
    void rebuildHallsList();
    void rebuildStudentsTable();
    void paintHallSeatingPage(QPainter* painter, const QRectF& pageRect, const ExamHallSpec& hall) const;

    ExamSeatingDataset m_data;
    unsigned int m_seedCounter = 42;
    bool m_updatingUi = false;

    QLineEdit* m_examTitleEdit = nullptr;
    QLabel* m_statusLabel = nullptr;

    // Halls tab
    QLineEdit* m_hallNameEdit = nullptr;
    QSpinBox* m_hallRowsSpin = nullptr;
    QSpinBox* m_hallColsSpin = nullptr;
    QListWidget* m_hallList = nullptr;

    // Students tab
    QLineEdit* m_studClassEdit = nullptr;
    QLineEdit* m_studNoEdit = nullptr;
    QLineEdit* m_studNameEdit = nullptr;
    QPlainTextEdit* m_bulkPasteEdit = nullptr;
    QTableWidget* m_studentsTable = nullptr;

    // Right view
    QComboBox* m_hallViewCombo = nullptr;
    QTableWidget* m_seatGrid = nullptr;
    QTableWidget* m_doorListTable = nullptr;
};

} // namespace OkulToren
