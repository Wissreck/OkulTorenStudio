#pragma once

#include "timetable/TimetableModels.hpp"

#include <QString>
#include <QStringList>
#include <QVector>

namespace OkulToren {

struct TimetableSolveResult {
    bool success = false;
    int placedBlockCount = 0;
    int totalBlockCount = 0;
    int hardConflictCount = 0;
    int teacherGapPenalty = 0;
    int softCostScore = 0;
    QVector<PlacedLessonBlock> placedBlocks;
    QStringList unplacedDescriptions;
    QString summaryMessage;
};

class TimetableSolver {
public:
    // Runs Phase 1 (MRV + Backtracking CSP) followed by Phase 2 (Simulated Annealing soft-constraint optimization)
    static TimetableSolveResult solve(
        const TimetableDataset& dataset,
        int annealingIterations = 3500,
        uint32_t randomSeed = 42);

    // Checks if moving or placing a block at (targetDay, targetStartPeriod) violates any hard constraint.
    // ignoreBlockId is excluded when testing an in-place move.
    static bool canPlaceBlock(
        const TimetableDataset& dataset,
        const QVector<PlacedLessonBlock>& currentBlocks,
        const PlacedLessonBlock& candidate,
        int targetDay,
        int targetStartPeriod,
        const QString& ignoreBlockId = QString(),
        QString* outReason = nullptr);

    // Computes total teacher idle window gaps and daily overload soft penalty
    static int computeSoftPenalty(
        const TimetableDataset& dataset,
        const QVector<PlacedLessonBlock>& blocks,
        int* outTeacherGaps = nullptr);

    // Counts any hard conflicts in an arbitrary block list
    static int countHardConflicts(
        const TimetableDataset& dataset,
        const QVector<PlacedLessonBlock>& blocks);
};

} // namespace OkulToren
