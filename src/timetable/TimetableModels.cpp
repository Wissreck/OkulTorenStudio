#include "timetable/TimetableModels.hpp"
#include "models/DocumentModels.hpp"

#include <QFile>
#include <QJsonDocument>
#include <algorithm>

namespace OkulToren {

void TeacherSpec::ensureMatrixSize(int numDays, int periodsPerDay) {
    numDays = std::max(1, numDays);
    periodsPerDay = std::max(1, periodsPerDay);
    if (closedSlots.size() != numDays) {
        closedSlots.resize(numDays);
    }
    for (int d = 0; d < numDays; ++d) {
        if (closedSlots[d].size() != periodsPerDay) {
            closedSlots[d].resize(periodsPerDay);
        }
    }
}

bool TeacherSpec::isSlotClosed(int day, int period) const {
    if (day < 0 || day >= closedSlots.size()) return false;
    if (period < 0 || period >= closedSlots[day].size()) return false;
    return closedSlots[day][period];
}

void TeacherSpec::setSlotClosed(int day, int period, bool closed) {
    if (day < 0 || day >= closedSlots.size()) return;
    if (period < 0 || period >= closedSlots[day].size()) return;
    closedSlots[day][period] = closed;
}

QJsonObject TeacherSpec::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["name"] = name;
    obj["branch"] = branch;
    obj["maxDailyHours"] = maxDailyHours;

    QJsonArray daysArr;
    for (const auto& dayVec : closedSlots) {
        QJsonArray pArr;
        for (bool b : dayVec) pArr.append(b);
        daysArr.append(pArr);
    }
    obj["closedSlots"] = daysArr;
    return obj;
}

TeacherSpec TeacherSpec::fromJson(const QJsonObject& obj) {
    TeacherSpec t;
    t.id = obj["id"].toString();
    if (t.id.isEmpty()) t.id = CanvasElementData::createId();
    t.name = obj["name"].toString();
    t.branch = obj["branch"].toString();
    t.maxDailyHours = obj["maxDailyHours"].toInt(7);

    const QJsonArray daysArr = obj["closedSlots"].toArray();
    for (const auto& dVal : daysArr) {
        QVector<bool> pVec;
        for (const auto& pVal : dVal.toArray()) {
            pVec.append(pVal.toBool(false));
        }
        t.closedSlots.append(pVec);
    }
    return t;
}

QJsonObject ClassGroupSpec::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["name"] = name;
    return obj;
}

ClassGroupSpec ClassGroupSpec::fromJson(const QJsonObject& obj) {
    ClassGroupSpec c;
    c.id = obj["id"].toString();
    if (c.id.isEmpty()) c.id = CanvasElementData::createId();
    c.name = obj["name"].toString();
    return c;
}

QJsonObject RoomSpec::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["name"] = name;
    return obj;
}

RoomSpec RoomSpec::fromJson(const QJsonObject& obj) {
    RoomSpec r;
    r.id = obj["id"].toString();
    if (r.id.isEmpty()) r.id = CanvasElementData::createId();
    r.name = obj["name"].toString();
    return r;
}

QVector<int> CourseAssignment::parsedBlocks() const {
    QVector<int> blocks;
    int sum = 0;
    const QStringList parts = blockPattern.split(QLatin1Char('+'), Qt::SkipEmptyParts);
    for (const QString& p : parts) {
        const int v = p.trimmed().toInt();
        if (v > 0 && sum + v <= weeklyHours) {
            blocks.append(v);
            sum += v;
        }
    }
    // Fill any remainder automatically in 2-hour or 1-hour chunks
    while (sum < weeklyHours) {
        const int rem = weeklyHours - sum;
        const int chunk = (rem >= 2) ? 2 : 1;
        blocks.append(chunk);
        sum += chunk;
    }
    std::sort(blocks.begin(), blocks.end(), std::greater<int>());
    return blocks;
}

QJsonObject CourseAssignment::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["classId"] = classId;
    obj["teacherId"] = teacherId;
    obj["roomId"] = roomId;
    obj["subjectName"] = subjectName;
    obj["weeklyHours"] = weeklyHours;
    obj["blockPattern"] = blockPattern;
    obj["displayColor"] = displayColor.name();
    return obj;
}

CourseAssignment CourseAssignment::fromJson(const QJsonObject& obj) {
    CourseAssignment a;
    a.id = obj["id"].toString();
    if (a.id.isEmpty()) a.id = CanvasElementData::createId();
    a.classId = obj["classId"].toString();
    a.teacherId = obj["teacherId"].toString();
    a.roomId = obj["roomId"].toString();
    a.subjectName = obj["subjectName"].toString();
    a.weeklyHours = std::max(1, obj["weeklyHours"].toInt(2));
    a.blockPattern = obj["blockPattern"].toString(QStringLiteral("2"));
    const QColor c(obj["displayColor"].toString());
    if (c.isValid()) a.displayColor = c;
    return a;
}

QJsonObject PlacedLessonBlock::toJson() const {
    QJsonObject obj;
    obj["blockId"] = blockId.isEmpty() ? CanvasElementData::createId() : blockId;
    obj["assignmentId"] = assignmentId;
    obj["classId"] = classId;
    obj["teacherId"] = teacherId;
    obj["roomId"] = roomId;
    obj["subjectName"] = subjectName;
    obj["displayColor"] = displayColor.name();
    obj["day"] = day;
    obj["startPeriod"] = startPeriod;
    obj["duration"] = duration;
    obj["locked"] = locked;
    return obj;
}

PlacedLessonBlock PlacedLessonBlock::fromJson(const QJsonObject& obj) {
    PlacedLessonBlock b;
    b.blockId = obj["blockId"].toString();
    if (b.blockId.isEmpty()) b.blockId = CanvasElementData::createId();
    b.assignmentId = obj["assignmentId"].toString();
    b.classId = obj["classId"].toString();
    b.teacherId = obj["teacherId"].toString();
    b.roomId = obj["roomId"].toString();
    b.subjectName = obj["subjectName"].toString();
    const QColor c(obj["displayColor"].toString());
    if (c.isValid()) b.displayColor = c;
    b.day = obj["day"].toInt(0);
    b.startPeriod = obj["startPeriod"].toInt(0);
    b.duration = std::max(1, obj["duration"].toInt(1));
    b.locked = obj["locked"].toBool(false);
    return b;
}

const ClassGroupSpec* TimetableDataset::findClass(const QString& id) const {
    for (const auto& c : classes) {
        if (c.id == id) return &c;
    }
    return nullptr;
}

const TeacherSpec* TimetableDataset::findTeacher(const QString& id) const {
    for (const auto& t : teachers) {
        if (t.id == id) return &t;
    }
    return nullptr;
}

TeacherSpec* TimetableDataset::findTeacherMutable(const QString& id) {
    for (auto& t : teachers) {
        if (t.id == id) return &t;
    }
    return nullptr;
}

const RoomSpec* TimetableDataset::findRoom(const QString& id) const {
    for (const auto& r : rooms) {
        if (r.id == id) return &r;
    }
    return nullptr;
}

const CourseAssignment* TimetableDataset::findAssignment(const QString& id) const {
    for (const auto& a : assignments) {
        if (a.id == id) return &a;
    }
    return nullptr;
}

QString TimetableDataset::dayName(int dayIndex) {
    static const QStringList names = {
        QStringLiteral("Pazartesi"),
        QStringLiteral("Salı"),
        QStringLiteral("Çarşamba"),
        QStringLiteral("Perşembe"),
        QStringLiteral("Cuma"),
        QStringLiteral("Cumartesi"),
        QStringLiteral("Pazar")
    };
    return names.value(dayIndex, QStringLiteral("Gün %1").arg(dayIndex + 1));
}

QJsonObject TimetableDataset::toJson() const {
    QJsonObject obj;
    obj["schoolTitle"] = schoolTitle;
    obj["numDays"] = numDays;
    obj["periodsPerDay"] = periodsPerDay;

    QJsonArray cArr;
    for (const auto& c : classes) cArr.append(c.toJson());
    obj["classes"] = cArr;

    QJsonArray tArr;
    for (const auto& t : teachers) tArr.append(t.toJson());
    obj["teachers"] = tArr;

    QJsonArray rArr;
    for (const auto& r : rooms) rArr.append(r.toJson());
    obj["rooms"] = rArr;

    QJsonArray aArr;
    for (const auto& a : assignments) aArr.append(a.toJson());
    obj["assignments"] = aArr;

    QJsonArray pArr;
    for (const auto& p : placedBlocks) pArr.append(p.toJson());
    obj["placedBlocks"] = pArr;
    return obj;
}

TimetableDataset TimetableDataset::fromJson(const QJsonObject& obj) {
    TimetableDataset d;
    d.schoolTitle = obj["schoolTitle"].toString(QStringLiteral("Haftalık Ders Dağıtım Programı"));
    d.numDays = std::clamp(obj["numDays"].toInt(5), 1, 7);
    d.periodsPerDay = std::clamp(obj["periodsPerDay"].toInt(8), 1, 16);

    for (const auto& v : obj["classes"].toArray()) d.classes.append(ClassGroupSpec::fromJson(v.toObject()));
    for (const auto& v : obj["teachers"].toArray()) {
        TeacherSpec t = TeacherSpec::fromJson(v.toObject());
        t.ensureMatrixSize(d.numDays, d.periodsPerDay);
        d.teachers.append(t);
    }
    for (const auto& v : obj["rooms"].toArray()) d.rooms.append(RoomSpec::fromJson(v.toObject()));
    for (const auto& v : obj["assignments"].toArray()) d.assignments.append(CourseAssignment::fromJson(v.toObject()));
    for (const auto& v : obj["placedBlocks"].toArray()) d.placedBlocks.append(PlacedLessonBlock::fromJson(v.toObject()));
    return d;
}

bool TimetableDataset::saveToFile(const TimetableDataset& data, const QString& filePath, QString* errorMessage) {
    QFile f(filePath);
    if (!f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Ders programı kaydedilemedi: ") + f.errorString();
        return false;
    }
    const QByteArray bytes = QJsonDocument(data.toJson()).toJson(QJsonDocument::Indented);
    return f.write(bytes) == bytes.size();
}

bool TimetableDataset::loadFromFile(const QString& filePath, TimetableDataset& outData, QString* errorMessage) {
    QFile f(filePath);
    if (!f.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Ders programı açılamadı: ") + f.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(f.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz ders programı dosyası.");
        return false;
    }
    outData = fromJson(doc.object());
    return true;
}

} // namespace OkulToren
