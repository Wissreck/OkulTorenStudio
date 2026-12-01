#include "school/DutyRosterSolver.hpp"
#include "models/DocumentModels.hpp"

#include <QFile>
#include <QHash>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QSet>
#include <algorithm>
#include <random>

namespace OkulToren {

const DutyTeacherSpec* DutyRosterDataset::findTeacher(const QString& id) const {
    for (const auto& t : teachers) {
        if (t.id == id) return &t;
    }
    return nullptr;
}

const DutyLocationSpec* DutyRosterDataset::findLocation(const QString& id) const {
    for (const auto& l : locations) {
        if (l.id == id) return &l;
    }
    return nullptr;
}

QString DutyRosterDataset::dayName(int day) {
    static const QStringList names = {
        QStringLiteral("Pazartesi"), QStringLiteral("Salı"), QStringLiteral("Çarşamba"),
        QStringLiteral("Perşembe"), QStringLiteral("Cuma"), QStringLiteral("Cumartesi")
    };
    return (day >= 0 && day < names.size()) ? names[day] : QStringLiteral("Gün");
}

bool DutyRosterDataset::saveToFile(const DutyRosterDataset& data, const QString& path, QString* errorMessage) {
    QJsonObject root;
    root["schoolTitle"] = data.schoolTitle;
    root["numDays"] = data.numDays;

    QJsonArray locArr;
    for (const auto& l : data.locations) {
        QJsonObject o;
        o["id"] = l.id;
        o["name"] = l.name;
        locArr.append(o);
    }
    root["locations"] = locArr;

    QJsonArray tchArr;
    for (const auto& t : data.teachers) {
        QJsonObject o;
        o["id"] = t.id;
        o["name"] = t.name;
        o["branch"] = t.branch;
        o["weeklyDuties"] = t.weeklyDuties;
        QJsonArray closed;
        for (bool b : t.closedDays) closed.append(b);
        o["closedDays"] = closed;
        tchArr.append(o);
    }
    root["teachers"] = tchArr;

    QJsonArray asgArr;
    for (const auto& a : data.assignments) {
        QJsonObject o;
        o["day"] = a.day;
        o["locationId"] = a.locationId;
        o["teacherId"] = a.teacherId;
        asgArr.append(o);
    }
    root["assignments"] = asgArr;

    QFile f(path);
    if (!f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya kaydedilemedi: ") + f.errorString();
        return false;
    }
    const QByteArray bytes = QJsonDocument(root).toJson(QJsonDocument::Indented);
    return f.write(bytes) == bytes.size();
}

bool DutyRosterDataset::loadFromFile(const QString& path, DutyRosterDataset& outData, QString* errorMessage) {
    QFile f(path);
    if (!f.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya açılamadı: ") + f.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(f.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz nöbet çizelgesi dosyası.");
        return false;
    }

    const QJsonObject root = doc.object();
    DutyRosterDataset d;
    d.schoolTitle = root["schoolTitle"].toString(QStringLiteral("Okul Haftalık Nöbet Çizelgesi"));
    d.numDays = std::clamp(root["numDays"].toInt(5), 5, 6);

    for (const auto& v : root["locations"].toArray()) {
        const auto o = v.toObject();
        DutyLocationSpec l;
        l.id = o["id"].toString();
        if (l.id.isEmpty()) l.id = CanvasElementData::createId();
        l.name = o["name"].toString();
        d.locations.append(l);
    }

    for (const auto& v : root["teachers"].toArray()) {
        const auto o = v.toObject();
        DutyTeacherSpec t;
        t.id = o["id"].toString();
        if (t.id.isEmpty()) t.id = CanvasElementData::createId();
        t.name = o["name"].toString();
        t.branch = o["branch"].toString();
        t.weeklyDuties = std::clamp(o["weeklyDuties"].toInt(1), 1, 5);
        const auto arr = o["closedDays"].toArray();
        for (int i = 0; i < 6 && i < arr.size(); ++i) {
            t.closedDays[static_cast<size_t>(i)] = arr[i].toBool(false);
        }
        d.teachers.append(t);
    }

    for (const auto& v : root["assignments"].toArray()) {
        const auto o = v.toObject();
        DutyAssignment a;
        a.day = o["day"].toInt();
        a.locationId = o["locationId"].toString();
        a.teacherId = o["teacherId"].toString();
        d.assignments.append(a);
    }

    outData = d;
    return true;
}

DutyRosterResult DutyRosterSolver::solve(const DutyRosterDataset& dataset, unsigned int seed) {
    DutyRosterResult res;
    res.totalSlots = dataset.numDays * dataset.locations.size();
    if (res.totalSlots == 0 || dataset.teachers.isEmpty()) {
        res.summaryMessage = QStringLiteral("Dağıtım için en az 1 nöbet yeri ve 1 öğretmen gereklidir.");
        return res;
    }

    struct Slot {
        int day = 0;
        QString locationId;
    };
    QVector<Slot> slotsList;
    for (int d = 0; d < dataset.numDays; ++d) {
        for (const auto& loc : dataset.locations) {
            slotsList.append({d, loc.id});
        }
    }

    // Track per-teacher assignment count, used days, and used locations
    QHash<QString, int> assignedCount;
    QHash<QString, QSet<int>> teacherDays;
    QHash<QString, QSet<QString>> teacherLocations;
    std::mt19937 rng(seed);

    // Order slots by most-constrained day first (days with fewest available teachers)
    auto availableCountOnDay = [&](int day) {
        int c = 0;
        for (const auto& t : dataset.teachers) {
            if (day >= 0 && day < 6 && !t.closedDays[static_cast<size_t>(day)]) ++c;
        }
        return c;
    };
    std::stable_sort(slotsList.begin(), slotsList.end(), [&](const Slot& a, const Slot& b) {
        return availableCountOnDay(a.day) < availableCountOnDay(b.day);
    });

    for (const auto& sl : slotsList) {
        // Pick the best eligible teacher for this (day, location)
        QVector<int> candidates;
        for (int i = 0; i < dataset.teachers.size(); ++i) {
            const auto& t = dataset.teachers[i];
            if (sl.day >= 0 && sl.day < 6 && t.closedDays[static_cast<size_t>(sl.day)]) continue;
            if (teacherDays[t.id].contains(sl.day)) continue; // Never 2 duties on same day
            candidates.append(i);
        }
        if (candidates.isEmpty()) continue;

        std::shuffle(candidates.begin(), candidates.end(), rng);

        int bestIdx = -1;
        int bestScore = -1000000;
        for (int idx : candidates) {
            const auto& t = dataset.teachers[idx];
            const int curCount = assignedCount.value(t.id, 0);
            const int remainingQuota = t.weeklyDuties - curCount;

            int openDays = 0;
            for (int d = 0; d < dataset.numDays; ++d) {
                if (!t.closedDays[static_cast<size_t>(d)] && !teacherDays[t.id].contains(d)) ++openDays;
            }

            // Strongly prefer teachers who still have remaining weekly quota & fewer open days (MRV)
            int score = 0;
            if (remainingQuota > 0) {
                score += 1000 + remainingQuota * 120 - openDays * 15;
            } else {
                // Only exceed quota if no under-quota teacher is available, keeping extra load balanced
                score -= (curCount - t.weeklyDuties + 1) * 500;
            }
            if (!teacherLocations[t.id].contains(sl.locationId)) {
                score += 35; // Prefer varied locations if a teacher has >1 duty
            }

            if (score > bestScore) {
                bestScore = score;
                bestIdx = idx;
            }
        }

        if (bestIdx >= 0) {
            const QString tid = dataset.teachers[bestIdx].id;
            DutyAssignment asg;
            asg.day = sl.day;
            asg.locationId = sl.locationId;
            asg.teacherId = tid;
            res.assignments.append(asg);
            assignedCount[tid] = assignedCount.value(tid, 0) + 1;
            teacherDays[tid].insert(sl.day);
            teacherLocations[tid].insert(sl.locationId);
        }
    }

    res.filledSlots = res.assignments.size();
    res.success = (res.filledSlots == res.totalSlots);
    res.summaryMessage = res.success
        ? QStringLiteral("Tüm nöbet yerleri (%1/%2) kısıtlara uygun ve adaletli şekilde dağıtıldı.")
              .arg(res.filledSlots).arg(res.totalSlots)
        : QStringLiteral("%1/%2 nöbet yeri dolduruldu (Bazı günlerde müsait öğretmen sayısı yetersiz).")
              .arg(res.filledSlots).arg(res.totalSlots);
    return res;
}

} // namespace OkulToren
