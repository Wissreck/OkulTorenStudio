#include "timetable/TimetableSolver.hpp"
#include "models/DocumentModels.hpp"

#include <algorithm>
#include <cmath>
#include <random>

namespace OkulToren {

bool TimetableSolver::canPlaceBlock(
    const TimetableDataset& dataset,
    const QVector<PlacedLessonBlock>& currentBlocks,
    const PlacedLessonBlock& candidate,
    int targetDay,
    int targetStartPeriod,
    const QString& ignoreBlockId,
    QString* outReason) {
    if (targetDay < 0 || targetDay >= dataset.numDays) {
        if (outReason) *outReason = QStringLiteral("Geçersiz gün.");
        return false;
    }
    if (targetStartPeriod < 0 || targetStartPeriod + candidate.duration > dataset.periodsPerDay) {
        if (outReason) *outReason = QStringLiteral("Ders bloğu günlük ders saati sınırını aşıyor.");
        return false;
    }

    const TeacherSpec* teacher = dataset.findTeacher(candidate.teacherId);
    if (teacher) {
        for (int p = targetStartPeriod; p < targetStartPeriod + candidate.duration; ++p) {
            if (teacher->isSlotClosed(targetDay, p)) {
                if (outReason) {
                    *outReason = QStringLiteral("%1 öğretmeni %2 %3. saatte kapalı/müsait değil.")
                                     .arg(teacher->name, TimetableDataset::dayName(targetDay))
                                     .arg(p + 1);
                }
                return false;
            }
        }
    }

    int teacherDailyHours = candidate.duration;

    for (const auto& existing : currentBlocks) {
        if (!ignoreBlockId.isEmpty() && existing.blockId == ignoreBlockId) {
            continue;
        }
        if (existing.day != targetDay) {
            continue;
        }

        if (!candidate.teacherId.isEmpty() && existing.teacherId == candidate.teacherId) {
            teacherDailyHours += existing.duration;
        }

        const int exStart = existing.startPeriod;
        const int exEnd = existing.startPeriod + existing.duration;
        const int candEnd = targetStartPeriod + candidate.duration;
        const bool overlaps = (targetStartPeriod < exEnd && exStart < candEnd);

        if (overlaps) {
            if (!candidate.classId.isEmpty() && existing.classId == candidate.classId) {
                if (outReason) *outReason = QStringLiteral("Sınıfın bu saatte başka dersi var (%1).").arg(existing.subjectName);
                return false;
            }
            if (!candidate.teacherId.isEmpty() && existing.teacherId == candidate.teacherId) {
                if (outReason) *outReason = QStringLiteral("Öğretmenin bu saatte başka sınıfta dersi var (%1).").arg(existing.subjectName);
                return false;
            }
            if (!candidate.roomId.isEmpty() && existing.roomId == candidate.roomId) {
                if (outReason) *outReason = QStringLiteral("Derslik/Lab bu saatte dolu (%1).").arg(existing.subjectName);
                return false;
            }
        }
    }

    if (teacher && teacherDailyHours > teacher->maxDailyHours) {
        if (outReason) {
            *outReason = QStringLiteral("%1 öğretmeninin günlük maksimum ders saati (%2) aşılıyor.")
                             .arg(teacher->name)
                             .arg(teacher->maxDailyHours);
        }
        return false;
    }

    return true;
}

int TimetableSolver::countHardConflicts(
    const TimetableDataset& dataset,
    const QVector<PlacedLessonBlock>& blocks) {
    int conflicts = 0;
    for (int i = 0; i < blocks.size(); ++i) {
        const auto& b = blocks[i];
        if (!canPlaceBlock(dataset, blocks, b, b.day, b.startPeriod, b.blockId)) {
            ++conflicts;
        }
    }
    return conflicts;
}

int TimetableSolver::computeSoftPenalty(
    const TimetableDataset& dataset,
    const QVector<PlacedLessonBlock>& blocks,
    int* outTeacherGaps) {
    int penalty = 0;
    int totalTeacherGaps = 0;

    // 1. Same assignment placed multiple times on the same day -> strongly penalize (spread blocks across different days!)
    for (int i = 0; i < blocks.size(); ++i) {
        for (int j = i + 1; j < blocks.size(); ++j) {
            if (blocks[i].assignmentId == blocks[j].assignmentId && blocks[i].day == blocks[j].day) {
                penalty += 180;
            }
        }
    }

    // 2. Teacher idle gaps ("pencereler") within each day & daily load balance
    for (const auto& t : dataset.teachers) {
        for (int d = 0; d < dataset.numDays; ++d) {
            int firstP = -1;
            int lastP = -1;
            int taughtCount = 0;
            QVector<bool> busy(dataset.periodsPerDay, false);

            for (const auto& b : blocks) {
                if (b.teacherId == t.id && b.day == d) {
                    for (int p = b.startPeriod; p < b.startPeriod + b.duration && p < dataset.periodsPerDay; ++p) {
                        busy[p] = true;
                    }
                }
            }

            for (int p = 0; p < dataset.periodsPerDay; ++p) {
                if (busy[p]) {
                    if (firstP < 0) firstP = p;
                    lastP = p;
                    ++taughtCount;
                }
            }

            if (firstP >= 0 && lastP > firstP) {
                const int span = (lastP - firstP + 1);
                const int gaps = span - taughtCount;
                totalTeacherGaps += gaps;
                penalty += gaps * 25;
            }

            // Slight preference for compact daily load (avoid 6 hours one day and 1 hour another)
            if (taughtCount > 5) {
                penalty += (taughtCount - 5) * 12;
            }
        }
    }

    // 3. Prefer early periods for class compactness (avoid leaving gap at period 0 for classes)
    for (const auto& c : dataset.classes) {
        for (int d = 0; d < dataset.numDays; ++d) {
            int firstP = -1;
            int lastP = -1;
            int count = 0;
            QVector<bool> busy(dataset.periodsPerDay, false);
            for (const auto& b : blocks) {
                if (b.classId == c.id && b.day == d) {
                    for (int p = b.startPeriod; p < b.startPeriod + b.duration && p < dataset.periodsPerDay; ++p) {
                        busy[p] = true;
                    }
                }
            }
            for (int p = 0; p < dataset.periodsPerDay; ++p) {
                if (busy[p]) {
                    if (firstP < 0) firstP = p;
                    lastP = p;
                    ++count;
                }
            }
            if (firstP > 0) {
                penalty += firstP * 18; // Classes should start at 1st period whenever possible
            }
            if (firstP >= 0 && lastP > firstP) {
                const int classGaps = (lastP - firstP + 1) - count;
                penalty += classGaps * 45; // Avoid empty holes in student class day
            }
        }
    }

    if (outTeacherGaps) {
        *outTeacherGaps = totalTeacherGaps;
    }
    return penalty;
}

TimetableSolveResult TimetableSolver::solve(
    const TimetableDataset& dataset,
    int annealingIterations,
    uint32_t randomSeed) {
    TimetableSolveResult res;

    // Expand all CourseAssignments into individual PlacedLessonBlock requests
    QVector<PlacedLessonBlock> pendingBlocks;
    for (const auto& a : dataset.assignments) {
        const QVector<int> chunks = a.parsedBlocks();
        for (int dur : chunks) {
            PlacedLessonBlock b;
            b.blockId = CanvasElementData::createId();
            b.assignmentId = a.id;
            b.classId = a.classId;
            b.teacherId = a.teacherId;
            b.roomId = a.roomId;
            b.subjectName = a.subjectName;
            b.displayColor = a.displayColor;
            b.duration = std::clamp(dur, 1, dataset.periodsPerDay);
            pendingBlocks.append(b);
        }
    }

    res.totalBlockCount = pendingBlocks.size();
    if (pendingBlocks.isEmpty()) {
        res.success = true;
        res.summaryMessage = QStringLiteral("Yerleştirilecek ders ataması bulunmuyor.");
        return res;
    }

    // Compute teacher availability scarcity for MRV (Minimum Remaining Values) ordering
    QHash<QString, int> teacherOpenSlots;
    for (const auto& t : dataset.teachers) {
        int openCount = 0;
        for (int d = 0; d < dataset.numDays; ++d) {
            for (int p = 0; p < dataset.periodsPerDay; ++p) {
                if (!t.isSlotClosed(d, p)) ++openCount;
            }
        }
        teacherOpenSlots.insert(t.id, openCount);
    }

    QHash<QString, int> teacherTotalDemand;
    for (const auto& b : pendingBlocks) {
        teacherTotalDemand[b.teacherId] += b.duration;
    }

    // Sort pending blocks: longest duration first, then most constrained teacher (MRV heuristic)
    std::stable_sort(pendingBlocks.begin(), pendingBlocks.end(),
                     [&](const PlacedLessonBlock& a, const PlacedLessonBlock& b) {
                         if (a.duration != b.duration) return a.duration > b.duration;
                         const int slackA = teacherOpenSlots.value(a.teacherId, 40) - teacherTotalDemand.value(a.teacherId, 0);
                         const int slackB = teacherOpenSlots.value(b.teacherId, 40) - teacherTotalDemand.value(b.teacherId, 0);
                         if (slackA != slackB) return slackA < slackB;
                         return a.roomId.size() > b.roomId.size(); // specialized rooms first
                     });

    std::mt19937 rng(randomSeed);

    // =========================================================================
    // PHASE 1: Multi-Restart MRV + Backtracking CSP Search
    // =========================================================================
    QVector<PlacedLessonBlock> bestPlaced;
    QVector<PlacedLessonBlock> bestUnplaced;

    struct CandidateSlot {
        int day;
        int period;
        int heuristicScore;
    };

    constexpr int kMaxRestarts = 8;
    for (int attempt = 0; attempt < kMaxRestarts; ++attempt) {
        QVector<PlacedLessonBlock> currentPlaced;
        currentPlaced.reserve(pendingBlocks.size());
        int backtrackBudget = 2400;

        auto placeRecursive = [&](auto& self, int idx) -> bool {
            if (idx >= pendingBlocks.size()) {
                return true;
            }

            const PlacedLessonBlock& item = pendingBlocks[idx];
            QVector<CandidateSlot> candidates;

            for (int d = 0; d < dataset.numDays; ++d) {
                bool sameSubjectAlreadyOnDay = false;
                for (const auto& ex : currentPlaced) {
                    if (ex.assignmentId == item.assignmentId && ex.day == d) {
                        sameSubjectAlreadyOnDay = true;
                        break;
                    }
                }

                for (int p = 0; p + item.duration <= dataset.periodsPerDay; ++p) {
                    if (canPlaceBlock(dataset, currentPlaced, item, d, p)) {
                        int score = p * 4; // prefer earlier periods
                        if (sameSubjectAlreadyOnDay) score += 200; // prefer distinct days
                        score += static_cast<int>(rng() % 11);
                        candidates.append({d, p, score});
                    }
                }
            }

            std::sort(candidates.begin(), candidates.end(), [](const CandidateSlot& x, const CandidateSlot& y) {
                return x.heuristicScore < y.heuristicScore;
            });

            for (const auto& slot : candidates) {
                PlacedLessonBlock placed = item;
                placed.day = slot.day;
                placed.startPeriod = slot.period;
                currentPlaced.append(placed);

                if (self(self, idx + 1)) {
                    return true;
                }

                currentPlaced.removeLast();
                if (--backtrackBudget <= 0) {
                    return false;
                }
            }
            return false;
        };

        if (placeRecursive(placeRecursive, 0)) {
            bestPlaced = currentPlaced;
            bestUnplaced.clear();
            break;
        }

        // Greedy fallback if full backtracking budget exhausted on an over-constrained input
        currentPlaced.clear();
        QVector<PlacedLessonBlock> unplacedThisRun;
        for (const auto& item : pendingBlocks) {
            QVector<CandidateSlot> candidates;
            for (int d = 0; d < dataset.numDays; ++d) {
                bool sameDay = false;
                for (const auto& ex : currentPlaced) {
                    if (ex.assignmentId == item.assignmentId && ex.day == d) {
                        sameDay = true;
                        break;
                    }
                }
                for (int p = 0; p + item.duration <= dataset.periodsPerDay; ++p) {
                    if (canPlaceBlock(dataset, currentPlaced, item, d, p)) {
                        candidates.append({d, p, (sameDay ? 200 : 0) + p * 4 + int(rng() % 15)});
                    }
                }
            }
            if (!candidates.isEmpty()) {
                std::sort(candidates.begin(), candidates.end(), [](const CandidateSlot& x, const CandidateSlot& y) {
                    return x.heuristicScore < y.heuristicScore;
                });
                PlacedLessonBlock placed = item;
                placed.day = candidates.first().day;
                placed.startPeriod = candidates.first().period;
                currentPlaced.append(placed);
            } else {
                unplacedThisRun.append(item);
            }
        }

        if (currentPlaced.size() > bestPlaced.size()) {
            bestPlaced = currentPlaced;
            bestUnplaced = unplacedThisRun;
        }
    }

    // =========================================================================
    // PHASE 2: Simulated Annealing Soft-Constraint Optimization
    // =========================================================================
    if (bestPlaced.size() >= 2 && annealingIterations > 0) {
        QVector<PlacedLessonBlock> current = bestPlaced;
        int currentCost = computeSoftPenalty(dataset, current);
        QVector<PlacedLessonBlock> bestAnnealed = current;
        int bestCost = currentCost;

        double temperature = 85.0;
        const double coolingRate = 0.9975;
        std::uniform_real_distribution<double> uni01(0.0, 1.0);

        for (int iter = 0; iter < annealingIterations; ++iter) {
            if (bestCost == 0) break;

            const int bIdx = static_cast<int>(rng() % current.size());
            const PlacedLessonBlock orig = current[bIdx];
            if (orig.locked) continue;

            const int newDay = static_cast<int>(rng() % dataset.numDays);
            const int maxStart = std::max(1, dataset.periodsPerDay - orig.duration + 1);
            const int newPeriod = static_cast<int>(rng() % maxStart);

            if (newDay == orig.day && newPeriod == orig.startPeriod) {
                continue;
            }

            // Operation A: Move block to an empty valid slot
            if (canPlaceBlock(dataset, current, orig, newDay, newPeriod, orig.blockId)) {
                current[bIdx].day = newDay;
                current[bIdx].startPeriod = newPeriod;
                const int newCost = computeSoftPenalty(dataset, current);
                const int delta = newCost - currentCost;

                if (delta <= 0 || uni01(rng) < std::exp(-delta / std::max(0.05, temperature))) {
                    currentCost = newCost;
                    if (newCost < bestCost) {
                        bestCost = newCost;
                        bestAnnealed = current;
                    }
                } else {
                    current[bIdx] = orig;
                }
            } else {
                // Operation B: Same-class swap of two equal-duration blocks
                int partnerIdx = -1;
                for (int k = 0; k < current.size(); ++k) {
                    if (k != bIdx && !current[k].locked &&
                        current[k].classId == orig.classId &&
                        current[k].duration == orig.duration &&
                        current[k].day == newDay &&
                        current[k].startPeriod == newPeriod) {
                        partnerIdx = k;
                        break;
                    }
                }
                if (partnerIdx >= 0) {
                    const PlacedLessonBlock partnerOrig = current[partnerIdx];
                    QVector<PlacedLessonBlock> reduced = current;
                    reduced.removeAt(std::max(bIdx, partnerIdx));
                    reduced.removeAt(std::min(bIdx, partnerIdx));

                    if (canPlaceBlock(dataset, reduced, orig, partnerOrig.day, partnerOrig.startPeriod) &&
                        canPlaceBlock(dataset, reduced, partnerOrig, orig.day, orig.startPeriod)) {
                        current[bIdx].day = partnerOrig.day;
                        current[bIdx].startPeriod = partnerOrig.startPeriod;
                        current[partnerIdx].day = orig.day;
                        current[partnerIdx].startPeriod = orig.startPeriod;

                        const int newCost = computeSoftPenalty(dataset, current);
                        const int delta = newCost - currentCost;
                        if (delta <= 0 || uni01(rng) < std::exp(-delta / std::max(0.05, temperature))) {
                            currentCost = newCost;
                            if (newCost < bestCost) {
                                bestCost = newCost;
                                bestAnnealed = current;
                            }
                        } else {
                            current[bIdx] = orig;
                            current[partnerIdx] = partnerOrig;
                        }
                    }
                }
            }

            temperature *= coolingRate;
        }

        bestPlaced = bestAnnealed;
    }

    res.placedBlocks = bestPlaced;
    res.placedBlockCount = bestPlaced.size();
    res.hardConflictCount = countHardConflicts(dataset, bestPlaced);
    res.softCostScore = computeSoftPenalty(dataset, bestPlaced, &res.teacherGapPenalty);
    res.success = bestUnplaced.isEmpty() && (res.hardConflictCount == 0);

    for (const auto& u : bestUnplaced) {
        const ClassGroupSpec* cls = dataset.findClass(u.classId);
        const TeacherSpec* tch = dataset.findTeacher(u.teacherId);
        res.unplacedDescriptions.append(
            QStringLiteral("%1 - %2 (%3, %4 saat)")
                .arg(cls ? cls->name : u.classId,
                     u.subjectName,
                     tch ? tch->name : u.teacherId)
                .arg(u.duration));
    }

    if (res.success) {
        res.summaryMessage = QStringLiteral("Tüm dersler (%1/%2 blok) sıfır çakışmayla yerleştirildi. (Öğretmen boş saat sayısı: %3)")
                                 .arg(res.placedBlockCount)
                                 .arg(res.totalBlockCount)
                                 .arg(res.teacherGapPenalty);
    } else {
        res.summaryMessage = QStringLiteral("%1/%2 ders bloğu yerleştirildi. Yerleşemeyen: %3 (Lütfen öğretmen kapalı saatlerini kontrol edin).")
                                 .arg(res.placedBlockCount)
                                 .arg(res.totalBlockCount)
                                 .arg(bestUnplaced.size());
    }

    return res;
}

} // namespace OkulToren
