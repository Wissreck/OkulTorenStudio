#pragma once

#include <QDate>
#include <QHash>
#include <QJsonArray>
#include <QJsonObject>
#include <QObject>
#include <QString>
#include <QTime>
#include <QTimer>
#include <QVector>
#include <array>

namespace OkulToren {

struct LessonBellSlot {
    QString id;
    QString name;               // e.g. "1. Ders"
    bool enabled = true;
    QTime entryTime = QTime(8, 30, 0);
    QTime exitTime = QTime(9, 10, 0);
    QString customEntryBellPath; // optional override; falls back to plan.defaultEntryBellPath
    QString customExitBellPath;  // optional override; falls back to plan.defaultExitBellPath

    QJsonObject toJson() const;
    static LessonBellSlot fromJson(const QJsonObject& obj);
};

struct BellSchedulePlan {
    QString id;
    QString planName = QStringLiteral("Okul Zil Programı");
    bool active = false;
    bool everyDay = false;
    // Qt::dayOfWeek() is 1 (Mon) .. 7 (Sun) -> stored at index 0..6
    std::array<bool, 7> activeWeekdays = {true, true, true, true, true, false, false};

    QString defaultEntryBellPath;
    QString defaultExitBellPath;
    QVector<LessonBellSlot> lessons;

    bool isActiveOnDate(const QDate& date) const;
    static BellSchedulePlan createWithPeriodCount(int count = 8);

    QJsonObject toJson() const;
    static BellSchedulePlan fromJson(const QJsonObject& obj);
};

class BellScheduleEngine : public QObject {
    Q_OBJECT
public:
    explicit BellScheduleEngine(QObject* parent = nullptr);

    void setPlan(const BellSchedulePlan& plan);
    const BellSchedulePlan& plan() const { return m_plan; }

    void startMonitoring();
    void stopMonitoring();
    void resetFiredState();

    // Deterministic evaluation for unit tests and live clock ticks
    void evaluateAt(const QDate& date, const QTime& time);

    static bool savePlanToFile(const BellSchedulePlan& plan, const QString& filePath, QString* errorMessage = nullptr);
    static bool loadPlanFromFile(const QString& filePath, BellSchedulePlan& outPlan, QString* errorMessage = nullptr);

signals:
    void clockTick(const QDate& date, const QTime& time, const QString& nextBellSummary);
    void bellTriggered(const QString& lessonTitle, bool isEntryBell, const QString& audioFilePath);

private:
    BellSchedulePlan m_plan;
    QHash<QString, QString> m_lastFiredKey; // "slotId:entry|exit" -> "yyyy-MM-dd HH:mm"
    QTimer* m_timer = nullptr;
};

} // namespace OkulToren
