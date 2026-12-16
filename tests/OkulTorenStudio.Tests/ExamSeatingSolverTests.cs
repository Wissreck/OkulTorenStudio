using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;
using Xunit;

namespace OkulTorenStudio.Tests;

public class ExamSeatingSolverTests
{
    private static readonly int[] ExpectedColRows1 = { 5, 4, 5 };
    private static readonly int[] ExpectedColRows2 = { 4, 5, 4 };

    [Fact]
    public void ExamSeatingSolver_KelebekZeroAdjacentConflicts()
    {
        var (halls, students) = ExamSeatingSolver.CreateSample();
        var res = ExamSeatingSolver.Solve(halls, students, 42);
        Assert.True(res.Success);
        Assert.Equal(students.Count, res.Assignments.Count);
        Assert.Equal(0, res.AdjacentConflicts);
    }

    [Fact]
    public void ExamSeatingSolver_BulkParseAndManualSeatSwap_WorkCorrectly()
    {
        var raw = "Sınıf\tNo\tAd Soyad\n9-A\t101\tAyşe Yılmaz\n102\tMehmet Demir\t10-B\n11-C;103;Zeynep Kaya";
        var students = ExamSeatingSolver.ParseStudentsFromBulkText(raw);
        Assert.Equal(3, students.Count);
        Assert.Equal("9-A", students[0].ClassName);
        Assert.Equal(10, students[1].GradeLevel);
        Assert.Equal("11-C", students[2].ClassName);

        var ds = ExamSeatingDataset.CreateSample();
        var res = ExamSeatingSolver.Solve(ds.Halls, ds.Students);
        Assert.True(res.Success);
        var hall = ds.Halls[0];
        var door = res.GetDoorList(hall);
        Assert.Equal(hall.ActiveCapacity, door.Count);
        Assert.Equal(1, door[0].SeatOrder);

        var firstAssign = res.Assignments.First(a => string.Equals(a.HallName, hall.Name, StringComparison.OrdinalIgnoreCase));
        var secondAssign = res.Assignments.Where(a => string.Equals(a.HallName, hall.Name, StringComparison.OrdinalIgnoreCase)).Skip(1).First();

        Assert.True(ExamSeatingSolver.TrySwapSeats(
            res, hall.Name,
            firstAssign.Row, firstAssign.Col, firstAssign.SeatIndex,
            secondAssign.Row, secondAssign.Col, secondAssign.SeatIndex,
            hall, out _));

        var swappedFirst = res.Assignments.Single(a => a.HallName == hall.Name && a.Row == firstAssign.Row && a.Col == firstAssign.Col && a.SeatIndex == firstAssign.SeatIndex);
        var swappedSecond = res.Assignments.Single(a => a.HallName == hall.Name && a.Row == secondAssign.Row && a.Col == secondAssign.Col && a.SeatIndex == secondAssign.SeatIndex);
        Assert.Equal(secondAssign.Student.Number, swappedFirst.Student.Number);
        Assert.Equal(firstAssign.Student.Number, swappedSecond.Student.Number);
    }

    [Fact]
    public void ExamSeatingSolver_CaseInsensitiveTurkishClassGroupingAndLargeHallDoorListPdf()
    {
        var halls = new List<ExamHall> { new() { Name = "Salon-1", Rows = 8, Cols = 5 } };
        var students = new List<ExamStudent>();
        for (int i = 0; i < 40; i++)
        {
            string cls = (i % 4) switch
            {
                0 => "9-i",
                1 => "9-İ",
                2 => "10-A",
                _ => "10-B"
            };
            students.Add(new ExamStudent { Number = (100 + i).ToString(), Name = $"Öğrenci {i + 1}", ClassName = cls, GradeLevel = i % 4 < 2 ? 9 : 10 });
        }

        var res = ExamSeatingSolver.Solve(halls, students);
        Assert.True(res.Success);
        Assert.Equal(40, res.Assignments.Count);

        var distinctClasses = res.GetDistinctClasses();
        Assert.Equal(3, distinctClasses.Count);

        using var scope = new TempDirectoryScope("okultoren_exam_40_");
        var pdfTeacherPath = scope.Combine("teacher_plans.pdf");
        var pdfRoutingPath = scope.Combine("routing_lists.pdf");
        var profile = new SchoolProfile { SchoolName = "Örnek Lisesi", Province = string.Empty };
        var ds = new ExamSeatingDataset { Halls = halls, Students = students };

        Assert.True(OfficialDocumentPdfRenderer.ExportTeacherClassroomPlansPdf(profile, ds, res, pdfTeacherPath, out var err1), err1);
        Assert.True(OfficialDocumentPdfRenderer.ExportClassRoutingListsPdf(profile, ds, res, pdfRoutingPath, out var err2), err2);

        var routingBytes = File.ReadAllBytes(pdfRoutingPath);
        Assert.True(routingBytes.Length > 2000);
        string pdfAscii = System.Text.Encoding.ASCII.GetString(routingBytes);
        int pageMarkers = System.Text.RegularExpressions.Regex.Count(pdfAscii, @"/Type\s*/Page\b");
        Assert.True(pageMarkers >= 3, $"Expected >=3 pages for 3 distinct classes, got {pageMarkers}");
    }

    [Fact]
    public void ExamSeatingSolver_IrregularColumnsDoubleDesksAndDisabledSeats_AvoidsConflicts()
    {
        var halls = new List<ExamHall>
        {
            new() { Name = "101 Matematik", TeacherName = "Mehmet Demir", ColumnRowCounts = new() { 5, 4, 5 }, SeatsPerDesk = 2 },
            new() { Name = "102 Fizik", TeacherName = "Burak Kaya", ColumnRowCounts = new() { 4, 3, 4 }, SeatsPerDesk = 2 }
        };
        halls[0].SetSeatDisabled(0, 0, 0, true);
        halls[0].SetSeatDisabled(2, 4, 1, true);
        Assert.Equal(26, halls[0].ActiveCapacity);
        Assert.Equal(22, halls[1].ActiveCapacity);

        var students = new List<ExamStudent>();
        string[] classes = { "9-A", "10-A", "11-A", "12-A" };
        int no = 100;
        for (int g = 0; g < classes.Length; g++)
        {
            for (int i = 1; i <= 11; i++)
            {
                students.Add(new ExamStudent
                {
                    Number = (++no).ToString(),
                    Name = $"Öğrenci {classes[g]}-{i}",
                    ClassName = classes[g],
                    GradeLevel = 9 + g
                });
            }
        }

        var res = ExamSeatingSolver.Solve(halls, students, 42);
        Assert.True(res.Success, res.Message);
        Assert.Equal(students.Count, res.Assignments.Count);
        Assert.Equal(0, res.AdjacentConflicts);

        Assert.DoesNotContain(res.Assignments, a => a.HallName == "101 Matematik" && a.Col == 0 && a.Row == 0 && a.SeatIndex == 0);
        Assert.DoesNotContain(res.Assignments, a => a.HallName == "101 Matematik" && a.Col == 2 && a.Row == 4 && a.SeatIndex == 1);

        var routing9A = res.GetClassRoutingList("9-A", halls);
        Assert.Equal(11, routing9A.Count);
        Assert.All(routing9A, e => Assert.False(string.IsNullOrWhiteSpace(e.TeacherName)));
    }

    [Fact]
    public void ExamSeatingSolver_ImportHallsFromBulkText_ParsesTeacherAndColumnPattern()
    {
        string raw =
            "Derslik ; Öğretmen ; Düzen ; Oturma Tipi\n" +
            "101 Matematik ; Mehmet Demir ; 5-4-5 ; Çiftli\n" +
            "102 Edebiyat ; Kemal Aydın ; 4-5-4 ; Tekli\n";

        var halls = ExamSeatingSolver.ParseHallsFromBulkText(raw);
        Assert.Equal(2, halls.Count);
        Assert.Equal("101 Matematik", halls[0].Name);
        Assert.Equal("Mehmet Demir", halls[0].TeacherName);
        Assert.Equal(ExpectedColRows1, halls[0].EffectiveColumnRows);
        Assert.Equal(2, halls[0].EffectiveSeatsPerDesk);
        Assert.Equal(28, halls[0].ActiveCapacity);

        Assert.Equal("102 Edebiyat", halls[1].Name);
        Assert.Equal("Kemal Aydın", halls[1].TeacherName);
        Assert.Equal(ExpectedColRows2, halls[1].EffectiveColumnRows);
        Assert.Equal(1, halls[1].EffectiveSeatsPerDesk);
        Assert.Equal(13, halls[1].ActiveCapacity);
    }

    [Fact]
    public void ExamHall_ExtremeDimensions_ComputeCapacityWithoutOverflow()
    {
        var extreme = new ExamHall { Name = "Büyük", Rows = 50000, Cols = 50000, SeatsPerDesk = 4 };
        Assert.Equal(2, extreme.EffectiveSeatsPerDesk);
        Assert.Equal(800, extreme.ActiveCapacity);
    }
}
