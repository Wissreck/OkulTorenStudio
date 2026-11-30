#pragma once

#include <QColor>
#include <QJsonArray>
#include <QJsonObject>
#include <QString>
#include <QStringList>
#include <QVector>

namespace OkulToren {

struct TeacherSpec {
    QString id;
    QString name;
    QString branch;
    int maxDailyHours = 7;
    // closedSlots[day][period] == true means teacher CANNOT teach at that day & period
    QVector<QVector<bool>> closedSlots;

    void ensureMatrixSize(int numDays, int periodsPerDay);
    bool isSlotClosed(int day, int period) const;
    void setSlotClosed(int day, int period, bool closed);

    QJsonObject toJson() const;
    static TeacherSpec fromJson(const QJsonObject& obj);
};

struct ClassGroupSpec {
    QString id;
    QString name; // e.g. "9-A", "10-B"

    QJsonObject toJson() const;
    static ClassGroupSpec fromJson(const QJsonObject& obj);
};

struct RoomSpec {
    QString id;
    QString name; // e.g. "Fizik Lab", "Spor Salonu"

    QJsonObject toJson() const;
    static RoomSpec fromJson(const QJsonObject& obj);
};

struct CourseAssignment {
    QString id;
    QString classId;
    QString teacherId;
    QString roomId;         // Empty if regular home classroom
    QString subjectName;    // e.g. "Matematik"
    int weeklyHours = 4;
    QString blockPattern = QStringLiteral("2+2"); // e.g. "2+2", "2+2+1", "1+1+1"
    QColor displayColor = QColor(59, 130, 246);

    QVector<int> parsedBlocks() const;
    QJsonObject toJson() const;
    static CourseAssignment fromJson(const QJsonObject& obj);
};

struct PlacedLessonBlock {
    QString blockId;
    QString assignmentId;
    QString classId;
    QString teacherId;
    QString roomId;
    QString subjectName;
    QColor displayColor = QColor(59, 130, 246);

    int day = 0;        // 0 .. numDays-1
    int startPeriod = 0;// 0 .. periodsPerDay-1
    int duration = 1;   // 1, 2, or 3 consecutive periods
    bool locked = false;

    QJsonObject toJson() const;
    static PlacedLessonBlock fromJson(const QJsonObject& obj);
};

struct TimetableDataset {
    QString schoolTitle = QStringLiteral("Haftalık Ders Dağıtım Programı");
    int numDays = 5;
    int periodsPerDay = 8;

    QVector<ClassGroupSpec> classes;
    QVector<TeacherSpec> teachers;
    QVector<RoomSpec> rooms;
    QVector<CourseAssignment> assignments;
    QVector<PlacedLessonBlock> placedBlocks;

    const ClassGroupSpec* findClass(const QString& id) const;
    const TeacherSpec* findTeacher(const QString& id) const;
    TeacherSpec* findTeacherMutable(const QString& id);
    const RoomSpec* findRoom(const QString& id) const;
    const CourseAssignment* findAssignment(const QString& id) const;

    static QString dayName(int dayIndex);

    QJsonObject toJson() const;
    static TimetableDataset fromJson(const QJsonObject& obj);
    static bool saveToFile(const TimetableDataset& data, const QString& filePath, QString* errorMessage = nullptr);
    static bool loadFromFile(const QString& filePath, TimetableDataset& outData, QString* errorMessage = nullptr);
};

} // namespace OkulToren
