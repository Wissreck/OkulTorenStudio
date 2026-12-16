using OkulTorenStudio.Core.School;
using Xunit;

namespace OkulTorenStudio.Tests;

public class DutyRosterSolverTests
{
    [Fact]
    public void DutyRosterSolver_RespectsClosedDaysAndFillsAllSlots()
    {
        var ds = DutyRosterDataset.CreateSample();
        var res = DutyRosterSolver.Solve(ds, 42);
        Assert.True(res.Success);
        Assert.Equal(20, res.FilledSlots);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "t1" && a.Day == 4);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "t4" && a.Day == 0);
    }

    [Fact]
    public void DutyRosterSolver_ManualSwap_EnforcesClosedDaysAndDoubleDuty()
    {
        var ds = DutyRosterDataset.CreateSample();
        using var scope = new TempDirectoryScope("okul_duty_");
        var path = scope.Combine("test.nobetproj");

        Assert.True(DutyRosterDataset.SaveToFile(ds, path, out _));
        Assert.True(DutyRosterDataset.LoadFromFile(path, out var loaded, out _));

        var res = DutyRosterSolver.Solve(loaded);
        Assert.True(res.Success);

        var t1Assign = res.Assignments.First(a => a.TeacherId == "t1");
        Assert.NotEqual(4, t1Assign.Day);

        Assert.False(DutyRosterSolver.TrySwapOrMove(loaded, res, t1Assign.Day, t1Assign.Location, 4, loaded.Locations[0], out var closedErr));
        Assert.Contains("kapalı", closedErr, StringComparison.OrdinalIgnoreCase);

        var secondAssign = res.Assignments.FirstOrDefault(a =>
            a.Day != t1Assign.Day
            && !loaded.Teachers.First(t => t.Id == a.TeacherId).ClosedDays[t1Assign.Day % 7]
            && !loaded.Teachers.First(t => t.Id == t1Assign.TeacherId).ClosedDays[a.Day % 7]
            && !res.Assignments.Any(x => x.TeacherId == a.TeacherId && x.Day == t1Assign.Day)
            && !res.Assignments.Any(x => x.TeacherId == t1Assign.TeacherId && x.Day == a.Day));
        Assert.NotNull(secondAssign);

        Assert.True(DutyRosterSolver.TrySwapOrMove(loaded, res, t1Assign.Day, t1Assign.Location, secondAssign.Day, secondAssign.Location, out _));
    }

    [Fact]
    public void DutyRosterSolver_RespectsExemptTeachersAndNullClosedDays()
    {
        var ds = new DutyRosterDataset
        {
            NumDays = 2,
            Locations = new List<string> { "Bahçe" },
            Teachers = new List<DutyTeacherSpec>
            {
                new() { Id = "exempt", Name = "Muaf Öğretmen", WeeklyDuties = 0, ClosedDays = null! },
                new() { Id = "active", Name = "Görevli Öğretmen", WeeklyDuties = 2, ClosedDays = new bool[7] }
            }
        };

        var res = DutyRosterSolver.Solve(ds);
        Assert.True(res.Success);
        Assert.Equal(2, res.Assignments.Count);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "exempt");
    }

    [Fact]
    public void DutyRosterSolver_ZeroTeachersAndDoubleDutyInvariant_HoldAcrossSeeds()
    {
        var empty = new DutyRosterDataset
        {
            NumDays = 5,
            Locations = new List<string> { "Bahçe", "Kat 1" },
            Teachers = new List<DutyTeacherSpec>()
        };
        var emptyRes = DutyRosterSolver.Solve(empty, 1);
        Assert.False(emptyRes.Success);
        Assert.Empty(emptyRes.Assignments);

        var sample = DutyRosterDataset.CreateSample();
        var solved = DutyRosterSolver.Solve(sample, 123);
        var perTeacherDay = solved.Assignments
            .GroupBy(a => (a.TeacherId, a.Day))
            .Where(g => g.Count() > 1)
            .ToList();
        Assert.Empty(perTeacherDay);
    }
}
