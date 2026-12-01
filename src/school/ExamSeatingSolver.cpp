#include "school/ExamSeatingSolver.hpp"
#include "models/DocumentModels.hpp"

#include <QFile>
#include <QHash>
#include <QJsonArray>
#include <QJsonDocument>
#include <QRegularExpression>
#include <algorithm>
#include <random>

namespace OkulToren {

QColor ExamSeatingDataset::colorForClass(const QString& className) {
    static const QVector<QColor> palette = {
        QColor("#2563EB"), QColor("#059669"), QColor("#D97706"), QColor("#7C3AED"),
        QColor("#DB2777"), QColor("#0284C7"), QColor("#DC2626"), QColor("#0D9488"),
        QColor("#4F46E5"), QColor("#B45309")
    };
    uint h = 0;
    for (QChar ch : className) {
        h = h * 31u + ch.unicode();
    }
    return palette[static_cast<int>(h % static_cast<uint>(palette.size()))];
}

QVector<ExamStudent> ExamSeatingDataset::parseStudentsFromText(const QString& text) {
    QVector<ExamStudent> out;
    const QStringList lines = text.split(QRegularExpression(QStringLiteral("[\r\n]+")), Qt::SkipEmptyParts);
    int autoNo = 100;
    for (const QString& raw : lines) {
        const QString line = raw.trimmed();
        if (line.isEmpty() || line.startsWith(QLatin1Char('#'))) continue;

        QStringList parts;
        if (line.contains(QLatin1Char(';'))) parts = line.split(QLatin1Char(';'));
        else if (line.contains(QLatin1Char('\t'))) parts = line.split(QLatin1Char('\t'));
        else parts = line.split(QLatin1Char(','));

        for (auto& p : parts) p = p.trimmed();
        if (parts.isEmpty()) continue;

        ExamStudent s;
        s.id = CanvasElementData::createId();
        if (parts.size() >= 3) {
            s.className = parts[0];
            s.studentNo = parts[1];
            s.fullName = parts[2];
        } else if (parts.size() == 2) {
            s.className = parts[0];
            s.studentNo = QString::number(++autoNo);
            s.fullName = parts[1];
        } else {
            s.className = QStringLiteral("9-A");
            s.studentNo = QString::number(++autoNo);
            s.fullName = parts[0];
        }
        if (!s.fullName.isEmpty()) {
            out.append(s);
        }
    }
    return out;
}

bool ExamSeatingDataset::saveToFile(const ExamSeatingDataset& data, const QString& path, QString* errorMessage) {
    QJsonObject root;
    root["examTitle"] = data.examTitle;
    root["examDateText"] = data.examDateText;

    QJsonArray hallsArr;
    for (const auto& h : data.halls) {
        QJsonObject o;
        o["id"] = h.id;
        o["name"] = h.name;
        o["rows"] = h.rows;
        o["cols"] = h.cols;
        o["pairedDesks"] = h.pairedDesks;
        hallsArr.append(o);
    }
    root["halls"] = hallsArr;

    QJsonArray studArr;
    for (const auto& s : data.students) {
        QJsonObject o;
        o["id"] = s.id;
        o["studentNo"] = s.studentNo;
        o["fullName"] = s.fullName;
        o["className"] = s.className;
        studArr.append(o);
    }
    root["students"] = studArr;

    QJsonArray plcArr;
    for (const auto& p : data.placements) {
        QJsonObject o;
        o["hallId"] = p.hallId;
        o["row"] = p.row;
        o["col"] = p.col;
        o["studentId"] = p.student.id;
        o["studentNo"] = p.student.studentNo;
        o["fullName"] = p.student.fullName;
        o["className"] = p.student.className;
        plcArr.append(o);
    }
    root["placements"] = plcArr;

    QFile f(path);
    if (!f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya kaydedilemedi: ") + f.errorString();
        return false;
    }
    const QByteArray bytes = QJsonDocument(root).toJson(QJsonDocument::Indented);
    return f.write(bytes) == bytes.size();
}

bool ExamSeatingDataset::loadFromFile(const QString& path, ExamSeatingDataset& outData, QString* errorMessage) {
    QFile f(path);
    if (!f.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya açılamadı: ") + f.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(f.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz kelebek sınav dosyası.");
        return false;
    }

    const QJsonObject root = doc.object();
    ExamSeatingDataset d;
    d.examTitle = root["examTitle"].toString(QStringLiteral("Ortak Yazılı Sınavı"));
    d.examDateText = root["examDateText"].toString();

    for (const auto& v : root["halls"].toArray()) {
        const auto o = v.toObject();
        ExamHallSpec h;
        h.id = o["id"].toString();
        if (h.id.isEmpty()) h.id = CanvasElementData::createId();
        h.name = o["name"].toString();
        h.rows = std::clamp(o["rows"].toInt(5), 1, 20);
        h.cols = std::clamp(o["cols"].toInt(6), 1, 16);
        h.pairedDesks = o["pairedDesks"].toBool(true);
        d.halls.append(h);
    }

    for (const auto& v : root["students"].toArray()) {
        const auto o = v.toObject();
        ExamStudent s;
        s.id = o["id"].toString();
        if (s.id.isEmpty()) s.id = CanvasElementData::createId();
        s.studentNo = o["studentNo"].toString();
        s.fullName = o["fullName"].toString();
        s.className = o["className"].toString();
        d.students.append(s);
    }

    for (const auto& v : root["placements"].toArray()) {
        const auto o = v.toObject();
        ExamSeatPlacement p;
        p.hallId = o["hallId"].toString();
        p.row = o["row"].toInt();
        p.col = o["col"].toInt();
        p.student.id = o["studentId"].toString();
        p.student.studentNo = o["studentNo"].toString();
        p.student.fullName = o["fullName"].toString();
        p.student.className = o["className"].toString();
        d.placements.append(p);
    }

    outData = d;
    return true;
}

ExamSeatingResult ExamSeatingSolver::solve(const ExamSeatingDataset& dataset, unsigned int seed) {
    ExamSeatingResult res;
    res.totalStudents = dataset.students.size();

    if (dataset.halls.isEmpty() || dataset.students.isEmpty()) {
        res.summaryMessage = QStringLiteral("Dağıtım için en az 1 salon ve 1 öğrenci gereklidir.");
        return res;
    }

    int totalCap = 0;
    for (const auto& h : dataset.halls) totalCap += h.capacity();
    if (totalCap < dataset.students.size()) {
        res.summaryMessage = QStringLiteral("Yetersiz salon kapasitesi! (%1 öğrenci, toplam %2 koltuk)")
                                 .arg(dataset.students.size())
                                 .arg(totalCap);
        return res;
    }

    // Group students by class and shuffle within each class for fairness
    std::mt19937 rng(seed);
    QHash<QString, QVector<ExamStudent>> buckets;
    QStringList classOrder;
    for (const auto& s : dataset.students) {
        if (!buckets.contains(s.className)) classOrder.append(s.className);
        buckets[s.className].append(s);
    }
    for (const QString& cls : classOrder) {
        std::shuffle(buckets[cls].begin(), buckets[cls].end(), rng);
    }

    // Helper: pick best remaining student for seat (hall, r, c) minimizing conflicts while favoring largest remaining bucket
    struct SeatGrid {
        QString hallId;
        int rows = 0;
        int cols = 0;
        bool paired = true;
        QVector<QVector<int>> placed; // index into res.placements, -1 = empty
    };

    QVector<SeatGrid> grids;
    for (const auto& h : dataset.halls) {
        SeatGrid g;
        g.hallId = h.id;
        g.rows = h.rows;
        g.cols = h.cols;
        g.paired = h.pairedDesks;
        g.placed.resize(h.rows);
        for (int r = 0; r < h.rows; ++r) g.placed[r].fill(-1, h.cols);
        grids.append(g);
    }

    // Spread students evenly across halls: compute target count per hall proportional to capacity
    QVector<int> hallQuota(dataset.halls.size(), 0);
    int remaining = dataset.students.size();
    for (int i = 0; i < dataset.halls.size(); ++i) {
        const double ratio = double(dataset.halls[i].capacity()) / std::max(1, totalCap);
        hallQuota[i] = std::min(dataset.halls[i].capacity(), static_cast<int>(std::floor(ratio * dataset.students.size())));
        remaining -= hallQuota[i];
    }
    for (int i = 0; remaining > 0 && i < dataset.halls.size(); ++i) {
        if (hallQuota[i] < dataset.halls[i].capacity()) {
            hallQuota[i]++;
            remaining--;
        }
    }

    auto classAt = [&](const SeatGrid& g, int r, int c) -> QString {
        if (r < 0 || r >= g.rows || c < 0 || c >= g.cols) return QString();
        const int idx = g.placed[r][c];
        return (idx >= 0) ? res.placements[idx].student.className : QString();
    };

    for (int hi = 0; hi < grids.size(); ++hi) {
        SeatGrid& g = grids[hi];
        int placedInHall = 0;
        const int quota = hallQuota[hi];

        for (int r = 0; r < g.rows && placedInHall < quota; ++r) {
            for (int c = 0; c < g.cols && placedInHall < quota; ++c) {
                const QString leftCls = classAt(g, r, c - 1);
                const QString upCls = classAt(g, r - 1, c);
                const QString diagLCls = classAt(g, r - 1, c - 1);
                const QString diagRCls = classAt(g, r - 1, c + 1);

                QString bestClass;
                int bestScore = -1000000;

                for (const QString& cls : classOrder) {
                    const int remCount = buckets[cls].size();
                    if (remCount <= 0) continue;

                    int score = remCount * 10; // Prefer largest remaining class (prevents leftover crowding)
                    if (!leftCls.isEmpty() && leftCls == cls) {
                        // Heavy penalty if sitting directly next to same class (especially same desk pair)
                        const bool sameDesk = g.paired ? ((c % 2) == 1) : true;
                        score -= sameDesk ? 10000 : 4000;
                    }
                    if (!upCls.isEmpty() && upCls == cls) {
                        score -= 1200; // Penalize same class directly in front/behind
                    }
                    if ((!diagLCls.isEmpty() && diagLCls == cls) || (!diagRCls.isEmpty() && diagRCls == cls)) {
                        score -= 120; // Mild preference against diagonal same class
                    }

                    if (score > bestScore) {
                        bestScore = score;
                        bestClass = cls;
                    }
                }

                if (bestClass.isEmpty()) break;

                ExamSeatPlacement p;
                p.hallId = g.hallId;
                p.row = r;
                p.col = c;
                p.student = buckets[bestClass].takeLast();

                g.placed[r][c] = res.placements.size();
                res.placements.append(p);
                ++placedInHall;
            }
        }
    }

    // Count any remaining conflicts for accurate reporting
    for (const auto& g : grids) {
        for (int r = 0; r < g.rows; ++r) {
            for (int c = 0; c < g.cols; ++c) {
                const QString cur = classAt(g, r, c);
                if (cur.isEmpty()) continue;
                if (c + 1 < g.cols && classAt(g, r, c + 1) == cur) {
                    ++res.sameClassSideConflicts;
                }
                if (r + 1 < g.rows && classAt(g, r + 1, c) == cur) {
                    ++res.sameClassFrontBackConflicts;
                }
            }
        }
    }

    res.placedCount = res.placements.size();
    res.success = (res.placedCount == res.totalStudents && res.sameClassSideConflicts == 0);
    if (res.success) {
        res.summaryMessage = QStringLiteral("%1 öğrenci %2 salona yerleştirildi (Yan yana aynı sınıf: 0, Arka arkaya: %3)")
                                 .arg(res.placedCount)
                                 .arg(dataset.halls.size())
                                 .arg(res.sameClassFrontBackConflicts);
    } else {
        res.summaryMessage = QStringLiteral("%1/%2 öğrenci yerleştirildi (Yan yana aynı sınıf: %3, Arka arkaya: %4)")
                                 .arg(res.placedCount)
                                 .arg(res.totalStudents)
                                 .arg(res.sameClassSideConflicts)
                                 .arg(res.sameClassFrontBackConflicts);
    }
    return res;
}

} // namespace OkulToren
