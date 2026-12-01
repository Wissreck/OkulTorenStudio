#include "audio/BellScheduleEngine.hpp"
#include "models/DocumentModels.hpp"

#include <QFile>
#include <QJsonDocument>
#include <algorithm>
#include <limits>

namespace OkulToren {

QJsonObject LessonBellSlot::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["name"] = name;
    obj["enabled"] = enabled;
    obj["entryTime"] = entryTime.toString(QStringLiteral("HH:mm:ss"));
    obj["exitTime"] = exitTime.toString(QStringLiteral("HH:mm:ss"));
    obj["customEntryBellPath"] = customEntryBellPath;
    obj["customExitBellPath"] = customExitBellPath;
    return obj;
}

LessonBellSlot LessonBellSlot::fromJson(const QJsonObject& obj) {
    LessonBellSlot s;
    s.id = obj["id"].toString();
    if (s.id.isEmpty()) s.id = CanvasElementData::createId();
    s.name = obj["name"].toString(QStringLiteral("Ders"));
    s.enabled = obj["enabled"].toBool(true);
    s.entryTime = QTime::fromString(obj["entryTime"].toString(QStringLiteral("08:30:00")), QStringLiteral("HH:mm:ss"));
    if (!s.entryTime.isValid()) s.entryTime = QTime(8, 30, 0);
    s.exitTime = QTime::fromString(obj["exitTime"].toString(QStringLiteral("09:10:00")), QStringLiteral("HH:mm:ss"));
    if (!s.exitTime.isValid()) s.exitTime = QTime(9, 10, 0);
    s.customEntryBellPath = obj["customEntryBellPath"].toString();
    s.customExitBellPath = obj["customExitBellPath"].toString();
    return s;
}

bool BellSchedulePlan::isActiveOnDate(const QDate& date) const {
    if (!active || !date.isValid()) return false;
    if (everyDay) return true;
    const int idx = date.dayOfWeek() - 1; // 0=Mon .. 6=Sun
    return (idx >= 0 && idx < 7) ? activeWeekdays[static_cast<size_t>(idx)] : false;
}

BellSchedulePlan BellSchedulePlan::createWithPeriodCount(int count) {
    BellSchedulePlan p;
    p.id = CanvasElementData::createId();
    p.planName = QStringLiteral("%1 Derslik Zil Programı").arg(count);
    p.active = false;
    p.everyDay = false;
    p.activeWeekdays = {true, true, true, true, true, false, false};

    QTime cursor(8, 30, 0);
    const int n = std::clamp(count, 1, 24);
    for (int i = 0; i < n; ++i) {
        LessonBellSlot slot;
        slot.id = CanvasElementData::createId();
        slot.name = QStringLiteral("%1. Ders").arg(i + 1);
        slot.entryTime = cursor;
        slot.exitTime = cursor.addSecs(40 * 60);
        p.lessons.append(slot);
        // Default spacing 50 min (40 min lesson + 10 min break) so initial rows are cleanly ordered, fully editable manually
        cursor = cursor.addSecs(50 * 60);
    }
    return p;
}

QJsonObject BellSchedulePlan::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["planName"] = planName;
    obj["active"] = active;
    obj["everyDay"] = everyDay;

    QJsonArray daysArr;
    for (bool b : activeWeekdays) daysArr.append(b);
    obj["activeWeekdays"] = daysArr;

    obj["defaultEntryBellPath"] = defaultEntryBellPath;
    obj["defaultExitBellPath"] = defaultExitBellPath;

    QJsonArray lessonsArr;
    for (const auto& l : lessons) lessonsArr.append(l.toJson());
    obj["lessons"] = lessonsArr;
    return obj;
}

BellSchedulePlan BellSchedulePlan::fromJson(const QJsonObject& obj) {
    BellSchedulePlan p;
    p.id = obj["id"].toString();
    if (p.id.isEmpty()) p.id = CanvasElementData::createId();
    p.planName = obj["planName"].toString(QStringLiteral("Okul Zil Programı"));
    p.active = obj["active"].toBool(false);
    p.everyDay = obj["everyDay"].toBool(false);

    const QJsonArray daysArr = obj["activeWeekdays"].toArray();
    for (int i = 0; i < 7 && i < daysArr.size(); ++i) {
        p.activeWeekdays[static_cast<size_t>(i)] = daysArr[i].toBool(false);
    }

    p.defaultEntryBellPath = obj["defaultEntryBellPath"].toString();
    p.defaultExitBellPath = obj["defaultExitBellPath"].toString();

    for (const auto& v : obj["lessons"].toArray()) {
        p.lessons.append(LessonBellSlot::fromJson(v.toObject()));
    }
    return p;
}

BellScheduleEngine::BellScheduleEngine(QObject* parent)
    : QObject(parent) {
    m_plan = BellSchedulePlan::createWithPeriodCount(8);
    m_timer = new QTimer(this);
    m_timer->setInterval(1000);
    connect(m_timer, &QTimer::timeout, this, [this]() {
        evaluateAt(QDate::currentDate(), QTime::currentTime());
    });
}

void BellScheduleEngine::setPlan(const BellSchedulePlan& plan) {
    m_plan = plan;
}

void BellScheduleEngine::startMonitoring() {
    if (!m_timer->isActive()) {
        m_timer->start();
    }
}

void BellScheduleEngine::stopMonitoring() {
    m_timer->stop();
}

void BellScheduleEngine::resetFiredState() {
    m_lastFiredKey.clear();
}

void BellScheduleEngine::evaluateAt(const QDate& date, const QTime& time) {
    if (!date.isValid() || !time.isValid()) return;

    const bool dayOk = m_plan.isActiveOnDate(date);
    const QString secStamp = time.toString(QStringLiteral("HH:mm:ss"));
    const QString dateMinKey = date.toString(QStringLiteral("yyyy-MM-dd")) + QLatin1Char(' ') + time.toString(QStringLiteral("HH:mm"));

    int nearestDiffSec = std::numeric_limits<int>::max();
    QString nearestDesc;

    for (const auto& slot : m_plan.lessons) {
        if (!slot.enabled) continue;

        auto checkEvent = [&](const QTime& target, bool isEntry, const QString& customPath, const QString& defaultPath) {
            if (!target.isValid()) return;
            const QString targetSec = target.toString(QStringLiteral("HH:mm:ss"));
            const QString fireId = slot.id + (isEntry ? QStringLiteral(":entry") : QStringLiteral(":exit"));

            if (dayOk && secStamp == targetSec && m_lastFiredKey.value(fireId) != dateMinKey) {
                m_lastFiredKey.insert(fireId, dateMinKey);
                const QString audioPath = !customPath.trimmed().isEmpty() ? customPath.trimmed() : defaultPath.trimmed();
                emit bellTriggered(slot.name, isEntry, audioPath);
            }

            if (dayOk) {
                const int diff = time.secsTo(target);
                if (diff >= 0 && diff < nearestDiffSec) {
                    nearestDiffSec = diff;
                    nearestDesc = QStringLiteral("%1 (%2)").arg(slot.name, isEntry ? QStringLiteral("Giriş") : QStringLiteral("Çıkış"));
                }
            }
        };

        checkEvent(slot.entryTime, true, slot.customEntryBellPath, m_plan.defaultEntryBellPath);
        checkEvent(slot.exitTime, false, slot.customExitBellPath, m_plan.defaultExitBellPath);
    }

    QString summary;
    if (!m_plan.active) {
        summary = QStringLiteral("Zil planı pasif (Başlatmak için 'Zil Planı Aktif' kutusunu işaretleyin)");
    } else if (!dayOk) {
        summary = QStringLiteral("Bugün için zil planı kapalı");
    } else if (nearestDiffSec == std::numeric_limits<int>::max()) {
        summary = QStringLiteral("Bugünkü tüm ders zilleri tamamlandı");
    } else {
        const int h = nearestDiffSec / 3600;
        const int m = (nearestDiffSec % 3600) / 60;
        const int s = nearestDiffSec % 60;
        summary = QStringLiteral("Sonraki Zil: %1 -> %2:%3:%4 kaldı")
                      .arg(nearestDesc)
                      .arg(h, 2, 10, QLatin1Char('0'))
                      .arg(m, 2, 10, QLatin1Char('0'))
                      .arg(s, 2, 10, QLatin1Char('0'));
    }

    emit clockTick(date, time, summary);
}

bool BellScheduleEngine::savePlanToFile(const BellSchedulePlan& plan, const QString& filePath, QString* errorMessage) {
    QFile f(filePath);
    if (!f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Zil planı kaydedilemedi: ") + f.errorString();
        return false;
    }
    const QByteArray bytes = QJsonDocument(plan.toJson()).toJson(QJsonDocument::Indented);
    return f.write(bytes) == bytes.size();
}

bool BellScheduleEngine::loadPlanFromFile(const QString& filePath, BellSchedulePlan& outPlan, QString* errorMessage) {
    QFile f(filePath);
    if (!f.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Zil planı açılamadı: ") + f.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(f.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz zil planı dosyası.");
        return false;
    }
    outPlan = BellSchedulePlan::fromJson(doc.object());
    return true;
}

} // namespace OkulToren
