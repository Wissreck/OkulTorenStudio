#pragma once

#include "models/DocumentModels.hpp"

#include <QHash>
#include <QObject>
#include <QTime>
#include <QTimer>
#include <QVector>

namespace OkulToren {

class ScheduleClockEngine : public QObject {
    Q_OBJECT
public:
    explicit ScheduleClockEngine(QObject* parent = nullptr);

    void setTriggers(const QVector<ScheduledTrigger>& triggers);
    const QVector<ScheduledTrigger>& triggers() const { return m_triggers; }

    void startMonitoring();
    void stopMonitoring();
    void resetFiredState();

    // Public for deterministic testing and live clock ticks
    void evaluateAtTime(const QTime& currentTime);

signals:
    void clockTick(const QTime& currentTime, const QString& nextTriggerSummary);
    void triggerFired(const ScheduledTrigger& trigger);

private:
    QVector<ScheduledTrigger> m_triggers;
    QHash<QString, QString> m_lastFiredStamp; // triggerId -> "HH:mm:ss"
    QTimer* m_pollTimer = nullptr;
};

} // namespace OkulToren
