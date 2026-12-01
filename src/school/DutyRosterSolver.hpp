#pragma once

#include <QString>
#include <QVector>
#include <array>

namespace OkulToren {

struct DutyLocationSpec {
    QString id;
    QString name; // e.g. "Bahçe", "Zemin Kat", "1. Kat"
};

struct DutyTeacherSpec {
    QString id;
    QString name;
    QString branch;
    int weeklyDuties = 1; // Haftalık nöbet sayısı (genellikle 1)
    std::array<bool, 6> closedDays{false, false, false, false, false, false}; // Pzt..Cmt
};

struct DutyAssignment {
    int day = 0; // 0=Pzt .. 5=Cmt
    QString locationId;
    QString teacherId;
};

struct DutyRosterDataset {
    QString schoolTitle = QStringLiteral("Okul Haftalık Nöbet Çizelgesi");
    int numDays = 5; // 5 (Pzt-Cum) or 6 (Pzt-Cmt)
    QVector<DutyLocationSpec> locations;
    QVector<DutyTeacherSpec> teachers;
    QVector<DutyAssignment> assignments;

    const DutyTeacherSpec* findTeacher(const QString& id) const;
    const DutyLocationSpec* findLocation(const QString& id) const;
    static QString dayName(int day);

    static bool saveToFile(const DutyRosterDataset& data, const QString& path, QString* errorMessage = nullptr);
    static bool loadFromFile(const QString& path, DutyRosterDataset& outData, QString* errorMessage = nullptr);
};

struct DutyRosterResult {
    bool success = false;
    int filledSlots = 0;
    int totalSlots = 0;
    QString summaryMessage;
    QVector<DutyAssignment> assignments;
};

class DutyRosterSolver {
public:
    static DutyRosterResult solve(const DutyRosterDataset& dataset, unsigned int seed = 42);
};

} // namespace OkulToren
