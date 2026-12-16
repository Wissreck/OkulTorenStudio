using OkulTorenStudio.Core.Timetable;
using Xunit;

namespace OkulTorenStudio.Tests;

public class TimetableSolverTests
{
    private static readonly string[] ExpectedGuidedClasses = { "9-A", "10-A", "12-A" };

    [Fact]
    public void TimetableSolver_ZeroConflictsAndRespectsClosedSlots()
    {
        var ds = TimetableDataset.CreateSample();
        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);
        Assert.True(sol.Placements.Count > 0);

        var teacherSlots = new HashSet<(string, int, int)>();
        var classSlots = new HashSet<(string, int, int)>();
        var teacherMap = ds.Teachers.ToDictionary(t => t.Id);
        foreach (var p in sol.Placements)
        {
            Assert.True(teacherSlots.Add((p.TeacherId, p.Day, p.Hour)));
            Assert.True(classSlots.Add((p.ClassName, p.Day, p.Hour)));
            Assert.DoesNotContain((p.Day, p.Hour), teacherMap[p.TeacherId].ClosedSlots);
        }
    }

    [Fact]
    public void TimetableSolver_RoomConstraints_JsonSerialization_AndInteractiveSwap()
    {
        var ds = new TimetableDataset
        {
            Title = "Test Ders Programı",
            NumDays = 5,
            HoursPerDay = 4,
            Classes = new List<string> { "9-A", "9-B" },
            Rooms = new List<string> { "Fizik Lab" },
            Teachers = new List<TimetableTeacher>
            {
                new() { Id = "t1", Name = "Ahmet Hoca", Branch = "Fizik", ClosedSlots = { (0, 0) }, MaxDailyHours = 4 },
                new() { Id = "t2", Name = "Ayşe Hoca", Branch = "Kimya", MaxDailyHours = 4 }
            },
            Courses = new List<TimetableCourse>
            {
                new() { ClassName = "9-A", SubjectName = "Fizik", TeacherId = "t1", RoomName = "Fizik Lab", WeeklyHours = 2, BlockSize = 1 },
                new() { ClassName = "9-B", SubjectName = "Kimya", TeacherId = "t2", RoomName = "Fizik Lab", WeeklyHours = 2, BlockSize = 1 }
            }
        };

        using var scope = new TempDirectoryScope("okul_tt_");
        var ttPath = scope.Combine("test.ttproj");
        Assert.True(TimetableDataset.SaveToFile(ds, ttPath, out _));
        Assert.True(TimetableDataset.LoadFromFile(ttPath, out var loaded, out _));
        Assert.Contains((0, 0), loaded.Teachers[0].ClosedSlots);
        Assert.Contains("Fizik Lab", loaded.Rooms);

        var sol = TimetableSolver.Solve(loaded);
        Assert.True(sol.Success);

        var roomCollisions = sol.Placements
            .Where(p => !string.IsNullOrWhiteSpace(p.RoomName))
            .GroupBy(p => (p.RoomName, p.Day, p.Hour))
            .Any(g => g.Count() > 1);
        Assert.False(roomCollisions);

        var p9A = sol.Placements.First(p => p.ClassName == "9-A");
        Assert.False(TimetableSolver.TrySwapOrMoveSlot(
            loaded, sol, "9-A", p9A.Day, p9A.Hour, 0, 0, out _));

        var validTarget = Enumerable.Range(0, loaded.NumDays)
            .SelectMany(d => Enumerable.Range(0, loaded.HoursPerDay).Select(h => (d, h)))
            .First(s => (s.d, s.h) != (0, 0)
                     && !sol.Placements.Any(p => p.Day == s.d && p.Hour == s.h));

        Assert.True(TimetableSolver.TrySwapOrMoveSlot(
            loaded, sol, "9-A", p9A.Day, p9A.Hour, validTarget.d, validTarget.h, out _));
        Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.Day == validTarget.d && p.Hour == validTarget.h);
    }

    [Fact]
    public void TimetableSolver_HybridEngine_Solves40HourMebMiddleAndHighSchoolWithLocking()
    {
        TimetableDataset[] samples =
        {
            TimetableDataset.CreateMebMiddleSchoolSample(),
            TimetableDataset.CreateMebHighSchoolSample()
        };

        foreach (var ds in samples)
        {
            var sol = TimetableSolver.Solve(ds, 42);
            Assert.True(sol.Success, $"{ds.Title}: {sol.Message}");
            Assert.Equal(160, sol.PlacedHours);
            Assert.Equal(160, sol.TotalRequestedHours);
            Assert.InRange(sol.SoftScore, 60, 100);
            Assert.Empty(sol.UnplacedCourses);

            var teacherSlots = new HashSet<(string, int, int)>();
            var classSlots = new HashSet<(string, int, int)>();
            var roomSlots = new HashSet<(string, int, int)>();
            var tMap = ds.Teachers.ToDictionary(t => t.Id);

            foreach (var p in sol.Placements)
            {
                Assert.True(teacherSlots.Add((p.TeacherId, p.Day, p.Hour)));
                Assert.True(classSlots.Add((p.ClassName, p.Day, p.Hour)));
                if (!string.IsNullOrWhiteSpace(p.RoomName))
                    Assert.True(roomSlots.Add((p.RoomName, p.Day, p.Hour)));
                Assert.DoesNotContain((p.Day, p.Hour), tMap[p.TeacherId].ClosedSlots);
            }
        }

        var middle = TimetableDataset.CreateMebMiddleSchoolSample();
        var baseSol = TimetableSolver.Solve(middle, 99);
        var lockedTarget = baseSol.Placements[0] with { Locked = true };
        var lockedList = new[] { lockedTarget };

        var lockedSol = TimetableSolver.Solve(middle, 123, lockedList);
        Assert.True(lockedSol.Success, lockedSol.Message);
        Assert.Contains(lockedSol.Placements, p =>
            p.Locked
            && p.ClassName == lockedTarget.ClassName
            && p.SubjectName == lockedTarget.SubjectName
            && p.TeacherId == lockedTarget.TeacherId
            && p.Day == lockedTarget.Day
            && p.Hour == lockedTarget.Hour);

        int otherHour = (lockedTarget.Hour + 1) % middle.HoursPerDay;
        Assert.False(TimetableSolver.TrySwapOrMoveSlot(middle, lockedSol, lockedTarget.ClassName, lockedTarget.Day, lockedTarget.Hour, lockedTarget.Day, otherHour, out var lockMsg));
        Assert.Contains("Kilitli", lockMsg);
    }

    [Fact]
    public void TimetableSolver_InfeasibleDatasetTerminatesQuickly()
    {
        var ds = new TimetableDataset
        {
            NumDays = 2,
            HoursPerDay = 2,
            Classes = new List<string> { "9-A" },
            Teachers = new List<TimetableTeacher> { new() { Id = "t1", Name = "Ali", MaxDailyHours = 2 } },
            Courses = new List<TimetableCourse>
            {
                new() { ClassName = "9-A", SubjectName = "Matematik", TeacherId = "t1", WeeklyHours = 8, BlockSize = 2 }
            }
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sol = TimetableSolver.Solve(ds);
        sw.Stop();

        Assert.False(sol.Success);
        Assert.True(sw.ElapsedMilliseconds < 4000, $"Infeasible solve took too long: {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void TimetableSolver_TeacherMinEmptyDays_LeavesRequestedEmptyDays()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        var teacher = ds.Teachers.First(t => t.Id == "h6");
        teacher.MinEmptyDays = 2;

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);

        int activeDays = sol.Placements
            .Where(p => p.TeacherId == "h6")
            .Select(p => p.Day)
            .Distinct()
            .Count();
        Assert.True(activeDays <= 3, $"Expected at most 3 active days for h6, got {activeDays}");
    }

    [Fact]
    public void TimetableSolver_PinnedSlotsAndGuidanceRule_PlacesTuesday6thExceptGrade11()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        var math9A = ds.Courses.First(c => c.ClassName == "9-A" && c.SubjectName == "Matematik");
        math9A.PinnedSlots.Add((0, 0));
        math9A.PinnedSlots.Add((0, 1));

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);

        Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.SubjectName == "Matematik" && p.Day == 0 && p.Hour == 0 && p.Locked);
        Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.SubjectName == "Matematik" && p.Day == 0 && p.Hour == 1 && p.Locked);

        foreach (var cls in ExpectedGuidedClasses)
        {
            Assert.Contains(sol.Placements, p => p.ClassName == cls && p.SubjectName == "Rehberlik" && p.Day == 1 && p.Hour == 5 && p.Locked);
        }

        var g11 = sol.Placements.Single(p => p.ClassName == "11-A" && p.SubjectName == "Rehberlik");
        Assert.False(g11.Locked);
    }

    [Fact]
    public void TimetableSolver_GuidanceRuleTeacherConflict_EmitsWarningWithoutDoubleBooking()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        ds.Courses.First(c => c.ClassName == "10-A" && c.SubjectName == "Rehberlik").TeacherId = "h1";

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.NotEmpty(sol.Warnings);
        int h1AtTue6 = sol.Placements.Count(p => p.TeacherId == "h1" && p.Day == 1 && p.Hour == 5);
        Assert.True(h1AtTue6 <= 1, "Teacher must never be double-booked at Tuesday 6th hour");
    }

    [Fact]
    public void TimetableSolver_DeterministicSeededSaRefinement_PreservesHardInvariantsAndScore()
    {
        var ds = TimetableDataset.CreateMebMiddleSchoolSample();
        var sol1 = TimetableSolver.Solve(ds, seed: 777);
        var sol2 = TimetableSolver.Solve(ds, seed: 777);

        Assert.True(sol1.Success);
        Assert.Equal(sol1.SoftScore, sol2.SoftScore);
        Assert.Equal(sol1.Placements.Count, sol2.Placements.Count);

        for (int i = 0; i < sol1.Placements.Count; i++)
        {
            Assert.Equal(sol1.Placements[i], sol2.Placements[i]);
        }
    }

    [Fact]
    public void TimetableSolver_EmptyAndExtremeConstraints_HandleGracefullyWithoutCrash()
    {
        var emptyDs = new TimetableDataset { NumDays = 5, HoursPerDay = 8 };
        var emptySol = TimetableSolver.Solve(emptyDs, 1);
        Assert.True(emptySol.Success);
        Assert.Empty(emptySol.Placements);

        var singleDay = new TimetableDataset
        {
            NumDays = 1,
            HoursPerDay = 3,
            Classes = new List<string> { "9-A" },
            Teachers = new List<TimetableTeacher> { new() { Id = "t1", Name = "Ali", MinEmptyDays = 5, MaxDailyHours = 3 } },
            Courses = new List<TimetableCourse> { new() { ClassName = "9-A", SubjectName = "Türkçe", TeacherId = "t1", WeeklyHours = 2, BlockSize = 1 } }
        };
        var singleSol = TimetableSolver.Solve(singleDay, 1);
        Assert.Equal(2, singleSol.PlacedHours);
    }
}
