using System.Text;

namespace OkulTorenStudio.Core.School;

public class ExamStudent
{
    public string Number { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public int GradeLevel { get; set; } = 9;
}

public class ExamHall
{
    public string Name { get; set; } = "Salon 1";
    public int Rows { get; set; } = 5;
    public int Cols { get; set; } = 4;
    public int Capacity => Rows * Cols;
}

public record ExamSeatAssignment(string HallName, int Row, int Col, ExamStudent Student);

public class ExamSeatingResult
{
    public bool Success { get; set; }
    public int AdjacentConflicts { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<ExamSeatAssignment> Assignments { get; set; } = new();

    public string FormatReport(IReadOnlyList<ExamHall> halls)
    {
        var sb = new StringBuilder();
        sb.AppendLine("MEB KELEBEK ORTAK SINAV OTURMA PLANI");
        sb.AppendLine(Message);
        sb.AppendLine(new string('=', 68));
        foreach (var hall in halls)
        {
            var seats = Assignments.Where(a => a.HallName == hall.Name).ToList();
            sb.AppendLine($"\n>>> {hall.Name} ({seats.Count}/{hall.Capacity} öğrenci)");
            sb.AppendLine(new string('-', 60));
            for (int r = 0; r < hall.Rows; r++)
            {
                var rowCells = new List<string>();
                for (int c = 0; c < hall.Cols; c++)
                {
                    var s = seats.FirstOrDefault(x => x.Row == r && x.Col == c);
                    rowCells.Add(s is not null ? $"[{s.Student.ClassName} {s.Student.Name}]" : "[Boş]");
                }
                sb.AppendLine($"Sıra {r + 1}: " + string.Join("  |  ", rowCells));
            }
        }
        return sb.ToString();
    }
}

public static class ExamSeatingSolver
{
    public static (List<ExamHall> Halls, List<ExamStudent> Students) CreateSample()
    {
        var halls = new List<ExamHall>
        {
            new() { Name = "101 Nolu Salon", Rows = 5, Cols = 4 },
            new() { Name = "102 Nolu Salon", Rows = 5, Cols = 4 },
            new() { Name = "103 Nolu Salon", Rows = 5, Cols = 4 }
        };
        var students = new List<ExamStudent>();
        string[] classes = { "9-A", "10-A", "11-A", "12-A" };
        int[] grades = { 9, 10, 11, 12 };
        int no = 100;
        for (int g = 0; g < classes.Length; g++)
        {
            for (int i = 1; i <= 15; i++)
            {
                students.Add(new ExamStudent
                {
                    Number = (++no).ToString(),
                    Name = $"Öğrenci {classes[g]}-{i}",
                    ClassName = classes[g],
                    GradeLevel = grades[g]
                });
            }
        }
        return (halls, students);
    }

    public static ExamSeatingResult Solve(IReadOnlyList<ExamHall> halls, IReadOnlyList<ExamStudent> students, int seed = 42)
    {
        int totalCap = halls.Sum(h => h.Capacity);
        if (students.Count > totalCap)
        {
            return new ExamSeatingResult
            {
                Success = false,
                Message = $"Yetersiz salon kapasitesi: {students.Count} öğrenci, {totalCap} koltuk."
            };
        }

        var rng = new Random(seed);
        // Group students by class and shuffle each group
        var pools = students
            .GroupBy(s => s.ClassName)
            .ToDictionary(g => g.Key, g => new Queue<ExamStudent>(g.OrderBy(_ => rng.Next())));

        var assignments = new List<ExamSeatAssignment>();
        int conflicts = 0;

        foreach (var hall in halls)
        {
            var grid = new ExamStudent?[hall.Rows, hall.Cols];
            for (int r = 0; r < hall.Rows; r++)
            {
                for (int c = 0; c < hall.Cols; c++)
                {
                    if (pools.Values.All(q => q.Count == 0)) break;

                    // Pick from largest pool that does not conflict with left/top neighbors (same class or grade)
                    var nonEmpty = pools.Where(kv => kv.Value.Count > 0)
                        .OrderByDescending(kv => kv.Value.Count)
                        .ToList();

                    string? chosenKey = null;
                    int bestPenalty = int.MaxValue;
                    foreach (var kv in nonEmpty)
                    {
                        var candidate = kv.Value.Peek();
                        int pen = 0;
                        if (c > 0 && grid[r, c - 1] is { } left)
                        {
                            if (left.ClassName == candidate.ClassName) pen += 100;
                            else if (left.GradeLevel == candidate.GradeLevel) pen += 20;
                        }
                        if (r > 0 && grid[r - 1, c] is { } top)
                        {
                            if (top.ClassName == candidate.ClassName) pen += 100;
                            else if (top.GradeLevel == candidate.GradeLevel) pen += 20;
                        }
                        if (pen < bestPenalty)
                        {
                            bestPenalty = pen;
                            chosenKey = kv.Key;
                            if (pen == 0) break;
                        }
                    }

                    if (chosenKey is not null)
                    {
                        var st = pools[chosenKey].Dequeue();
                        grid[r, c] = st;
                        if (bestPenalty >= 100) conflicts++;
                        assignments.Add(new ExamSeatAssignment(hall.Name, r, c, st));
                    }
                }
            }
        }

        return new ExamSeatingResult
        {
            Success = true,
            AdjacentConflicts = conflicts,
            Assignments = assignments,
            Message = conflicts == 0
                ? $"Kelebek dağıtımı sıfır yan-yana çakışma ile tamamlandı ({assignments.Count} öğrenci)."
                : $"Dağıtım tamamlandı ({assignments.Count} öğrenci, {conflicts} yakın sınıf uyarısı)."
        };
    }
}
