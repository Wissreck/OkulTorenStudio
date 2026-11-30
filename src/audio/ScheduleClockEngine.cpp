#include "audio/ScheduleClockEngine.hpp"

#include <limits>

namespace OkulToren {

ScheduleClockEngine::ScheduleClockEngine(QObject* parent)
    : QObject(parent) {
    m_pollTimer = new QTimer(this);
    m_pollTimer->setInterval(250);
    connect(m_pollTimer, &QTimer::timeout, this, [this]() {
        evaluateAtTime(QTime::currentTime());
    });
}

void ScheduleClockEngine::setTriggers(const QVector<ScheduledTrigger>& triggers) {
    m_triggers = triggers;
}

void ScheduleClockEngine::startMonitoring() {
    if (!m_pollTimer->isActive()) {
        m_pollTimer->start();
    }
}

void ScheduleClockEngine::stopMonitoring() {
    m_pollTimer->stop();
}

void ScheduleClockEngine::resetFiredState() {
    m_lastFiredStamp.clear();
}

void ScheduleClockEngine::evaluateAtTime(const QTime& currentTime) {
    if (!currentTime.isValid()) {
        return;
    }

    const QString nowSecondStamp = currentTime.toString(QStringLiteral("HH:mm:ss"));
    int nearestSeconds = std::numeric_limits<int>::max();
    QString nearestTitle;

    for (const auto& tr : m_triggers) {
        if (!tr.enabled || !tr.targetTime.isValid()) {
            continue;
        }

        const QString targetStamp = tr.targetTime.toString(QStringLiteral("HH:mm:ss"));
        if (nowSecondStamp == targetStamp && m_lastFiredStamp.value(tr.id) != nowSecondStamp) {
            m_lastFiredStamp.insert(tr.id, nowSecondStamp);
            emit triggerFired(tr);
        }

        int diffSec = currentTime.secsTo(tr.targetTime);
        if (diffSec < 0) {
            diffSec += 86400; // tomorrow
        }
        if (diffSec < nearestSeconds) {
            nearestSeconds = diffSec;
            nearestTitle = tr.title;
        }
    }

    QString summary;
    if (nearestSeconds != std::numeric_limits<int>::max()) {
        const int hrs = nearestSeconds / 3600;
        const int mins = (nearestSeconds % 3600) / 60;
        const int secs = nearestSeconds % 60;
        summary = QStringLiteral("%1 -> Kalan: %2:%3:%4")
                      .arg(nearestTitle)
                      .arg(hrs, 2, 10, QLatin1Char('0'))
                      .arg(mins, 2, 10, QLatin1Char('0'))
                      .arg(secs, 2, 10, QLatin1Char('0'));
    } else {
        summary = QStringLiteral("Aktif saat tetikleyicisi yok");
    }

    emit clockTick(currentTime, summary);
}

} // namespace OkulToren
