#pragma once

#include <QColor>
#include <QJsonObject>
#include <QString>
#include <QVector>

namespace OkulToren {

struct ExamStudent {
    QString id;
    QString studentNo;
    QString fullName;
    QString className; // e.g. "9-A", "10-B"
};

struct ExamHallSpec {
    QString id;
    QString name;   // e.g. "Salon 1 (9-A Dersliği)"
    int rows = 5;   // Sıra satırı (önden arkaya)
    int cols = 6;   // Yan yana koltuk sayısı (çiftli sıralarda 6 = 3 çift sıra)
    bool pairedDesks = true; // true: (0,1), (2,3), (4,5) aynı sırada oturan çiftler

    int capacity() const { return rows * cols; }
};

struct ExamSeatPlacement {
    QString hallId;
    int row = 0;
    int col = 0;
    ExamStudent student;
};

struct ExamSeatingDataset {
    QString examTitle = QStringLiteral("Ortak Yazılı Sınavı");
    QString examDateText;
    QVector<ExamHallSpec> halls;
    QVector<ExamStudent> students;
    QVector<ExamSeatPlacement> placements;

    static QColor colorForClass(const QString& className);
    static QVector<ExamStudent> parseStudentsFromText(const QString& text);
    static bool saveToFile(const ExamSeatingDataset& data, const QString& path, QString* errorMessage = nullptr);
    static bool loadFromFile(const QString& path, ExamSeatingDataset& outData, QString* errorMessage = nullptr);
};

struct ExamSeatingResult {
    bool success = false;
    int placedCount = 0;
    int totalStudents = 0;
    int sameClassSideConflicts = 0;
    int sameClassFrontBackConflicts = 0;
    QString summaryMessage;
    QVector<ExamSeatPlacement> placements;
};

class ExamSeatingSolver {
public:
    static ExamSeatingResult solve(const ExamSeatingDataset& dataset, unsigned int seed = 42);
};

} // namespace OkulToren
