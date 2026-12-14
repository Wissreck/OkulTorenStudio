using System.Globalization;
using System.Text;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;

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

public class ExamSeatingDataset
{
    public string ExamTitle { get; set; } = "Ortak Sınav Oturma Planı";
    public string ExamDate { get; set; } = DateTime.Now.ToString("dd.MM.yyyy");
    public string SessionTime { get; set; } = "10:00";
    public string SubjectName { get; set; } = string.Empty;
    public List<ExamHall> Halls { get; set; } = new();
    public List<ExamStudent> Students { get; set; } = new();

    public static ExamSeatingDataset CreateSample()
    {
        var (halls, students) = ExamSeatingSolver.CreateSample();
        return new ExamSeatingDataset
        {
            ExamTitle = "1. Dönem Ortak Sınav Oturma Planı",
            Halls = halls,
            Students = students
        };
    }

    public static bool SaveToFile(ExamSeatingDataset ds, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            AppStoragePaths.WriteJsonAtomic(filePath, ds);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Sınav projesi kaydedilemedi: " + ex.Message;
            return false;
        }
    }

    public static bool LoadFromFile(string filePath, out ExamSeatingDataset dataset, out string errorMessage)
    {
        dataset = new ExamSeatingDataset();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var parsed = AppStoragePaths.ReadJsonOrDefault<ExamSeatingDataset?>(filePath, () => null);
            if (parsed is null)
            {
                errorMessage = "Geçersiz sınav projesi dosyası.";
                return false;
            }
            dataset = parsed;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Sınav projesi açılamadı: " + ex.Message;
            return false;
        }
    }
}

public record ExamSeatAssignment(string HallName, int Row, int Col, ExamStudent Student);

public class ExamSeatingResult
{
    public bool Success { get; set; }
    public int AdjacentConflicts { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<ExamSeatAssignment> Assignments { get; set; } = new();

    public List<(int SeatOrder, string SeatLabel, ExamStudent Student)> GetDoorList(ExamHall hall)
    {
        return Assignments
            .Where(a => a.HallName == hall.Name)
            .OrderBy(a => a.Row)
            .ThenBy(a => a.Col)
            .Select(a =>
            {
                int order = a.Row * hall.Cols + a.Col + 1;
                string label = $"Sıra {a.Row + 1} - Koltuk {a.Col + 1}";
                return (order, label, a.Student);
            })
            .ToList();
    }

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

    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    public static ExamSeatingResult Solve(IReadOnlyList<ExamHall> halls, IReadOnlyList<ExamStudent> students, int seed = 42)
    {
        var validHalls = halls.Where(h => h.Rows > 0 && h.Cols > 0).ToList();
        int totalCap = validHalls.Sum(h => h.Rows * h.Cols);
        if (students.Count > totalCap)
        {
            return new ExamSeatingResult
            {
                Success = false,
                Message = $"Yetersiz salon kapasitesi: {students.Count} öğrenci, {totalCap} koltuk."
            };
        }

        var rng = new Random(seed);
        var pools = students
            .GroupBy(s => (s.ClassName ?? string.Empty).Trim(), TrIgnoreCase)
            .ToDictionary(g => g.Key, g => new Queue<ExamStudent>(g.OrderBy(_ => rng.Next())), TrIgnoreCase);

        var assignments = new List<ExamSeatAssignment>();
        int conflicts = 0;

        foreach (var hall in validHalls)
        {
            var grid = new ExamStudent?[hall.Rows, hall.Cols];
            for (int r = 0; r < hall.Rows; r++)
            {
                for (int c = 0; c < hall.Cols; c++)
                {
                    if (pools.Values.All(q => q.Count == 0)) break;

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
                            if (TrIgnoreCase.Equals(left.ClassName?.Trim(), candidate.ClassName?.Trim())) pen += 100;
                            else if (left.GradeLevel == candidate.GradeLevel) pen += 20;
                        }
                        if (r > 0 && grid[r - 1, c] is { } top)
                        {
                            if (TrIgnoreCase.Equals(top.ClassName?.Trim(), candidate.ClassName?.Trim())) pen += 100;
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

    public static bool TrySwapSeats(
        ExamSeatingResult result,
        string hallName,
        int r1,
        int c1,
        int r2,
        int c2,
        out string message)
    {
        if (r1 < 0 || c1 < 0 || r2 < 0 || c2 < 0)
        {
            message = "Geçersiz koltuk konumu.";
            return false;
        }
        if (r1 == r2 && c1 == c2)
        {
            message = "Aynı koltuk seçildi.";
            return false;
        }

        var a1 = result.Assignments.FirstOrDefault(a => a.HallName == hallName && a.Row == r1 && a.Col == c1);
        var a2 = result.Assignments.FirstOrDefault(a => a.HallName == hallName && a.Row == r2 && a.Col == c2);

        if (a1 is null && a2 is null)
        {
            message = "Her iki koltuk da boş.";
            return false;
        }

        if (a1 is not null)
        {
            result.Assignments.Remove(a1);
            result.Assignments.Add(a1 with { Row = r2, Col = c2 });
        }
        if (a2 is not null)
        {
            result.Assignments.Remove(a2);
            result.Assignments.Add(a2 with { Row = r1, Col = c1 });
        }

        result.AdjacentConflicts = CountAdjacentConflicts(result.Assignments);
        result.Message = result.AdjacentConflicts == 0
            ? $"Koltuk güncellendi • Sıfır yan-yana çakışma ({result.Assignments.Count} öğrenci)."
            : $"Koltuk güncellendi • {result.AdjacentConflicts} yakın sınıf uyarısı ({result.Assignments.Count} öğrenci).";
        message = result.Message;
        return true;
    }

    private static int CountAdjacentConflicts(IReadOnlyList<ExamSeatAssignment> assignments)
    {
        int conflicts = 0;
        foreach (var grp in assignments.GroupBy(a => a.HallName))
        {
            var map = new Dictionary<(int Row, int Col), ExamStudent>();
            foreach (var a in grp)
                map.TryAdd((a.Row, a.Col), a.Student);
            foreach (var a in grp)
            {
                bool clash = false;
                if (map.TryGetValue((a.Row, a.Col - 1), out var left) && TrIgnoreCase.Equals(left.ClassName?.Trim(), a.Student.ClassName?.Trim()))
                    clash = true;
                if (map.TryGetValue((a.Row - 1, a.Col), out var top) && TrIgnoreCase.Equals(top.ClassName?.Trim(), a.Student.ClassName?.Trim()))
                    clash = true;
                if (clash) conflicts++;
            }
        }
        return conflicts;
    }

    public static List<ExamStudent> ParseStudentsFromBulkText(string rawText)
    {
        var rows = TabularImportHelper.ParseDelimitedText(rawText);
        return ParseStudentsFromRows(rows);
    }

    public static bool ImportStudentsFromFile(string filePath, out List<ExamStudent> students, out string errorMessage)
    {
        students = new List<ExamStudent>();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var rows = TabularImportHelper.ReadRowsFromFile(filePath);
            students = ParseStudentsFromRows(rows);
            if (students.Count == 0)
            {
                errorMessage = "Dosyada geçerli öğrenci satırı bulunamadı.";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Öğrenci listesi okunamadı: " + ex.Message;
            return false;
        }
    }

    public static List<ExamStudent> ParseStudentsFromRows(IReadOnlyList<string[]> rows)
    {
        var list = new List<ExamStudent>();
        if (rows.Count == 0) return list;

        int start = TabularImportHelper.LooksLikeHeaderRow(rows[0]) ? 1 : 0;
        int autoNo = 100;

        for (int i = start; i < rows.Count; i++)
        {
            var cells = rows[i].Select(c => (c ?? string.Empty).Trim()).Where(c => c.Length > 0).ToArray();
            if (cells.Length == 0) continue;

            string cls = "Genel";
            string num = (++autoNo).ToString(CultureInfo.InvariantCulture);
            string name = string.Empty;

            if (cells.Length >= 4)
            {
                if (LooksLikeClassName(cells[0]))
                {
                    cls = cells[0];
                    num = cells[1];
                    name = string.Join(" ", cells.Skip(2));
                }
                else if (IsAllDigits(cells[0]) && LooksLikeClassName(cells[^1]))
                {
                    num = cells[0];
                    cls = cells[^1];
                    name = string.Join(" ", cells[1..^1]);
                }
                else if (IsAllDigits(cells[0]) && LooksLikeClassName(cells[1]))
                {
                    num = cells[0];
                    cls = cells[1];
                    name = string.Join(" ", cells.Skip(2));
                }
                else
                {
                    cls = cells[0];
                    num = cells[1];
                    name = string.Join(" ", cells.Skip(2));
                }
            }
            else if (cells.Length == 3)
            {
                if (LooksLikeClassName(cells[0]) && IsAllDigits(cells[1]))
                {
                    cls = cells[0]; num = cells[1]; name = cells[2];
                }
                else if (IsAllDigits(cells[0]) && LooksLikeClassName(cells[2]))
                {
                    num = cells[0]; name = cells[1]; cls = cells[2];
                }
                else if (IsAllDigits(cells[0]) && LooksLikeClassName(cells[1]))
                {
                    num = cells[0]; cls = cells[1]; name = cells[2];
                }
                else
                {
                    cls = cells[0]; num = cells[1]; name = cells[2];
                }
            }
            else if (cells.Length == 2)
            {
                if (LooksLikeClassName(cells[0]))
                {
                    cls = cells[0]; name = cells[1];
                }
                else if (IsAllDigits(cells[0]))
                {
                    num = cells[0]; name = cells[1];
                }
                else if (LooksLikeClassName(cells[1]))
                {
                    name = cells[0]; cls = cells[1];
                }
                else
                {
                    cls = cells[0]; name = cells[1];
                }
            }
            else
            {
                name = cells[0];
            }

            if (string.IsNullOrWhiteSpace(name)) continue;

            list.Add(new ExamStudent
            {
                Number = num,
                Name = name.Trim(),
                ClassName = string.IsNullOrWhiteSpace(cls) ? "Genel" : cls.Trim().ToUpper(TrCulture),
                GradeLevel = ExtractGradeLevel(cls)
            });
        }

        return list;
    }

    public static int ExtractGradeLevel(string? className)
    {
        if (string.IsNullOrWhiteSpace(className)) return 9;
        var digits = new string(className.Trim().TakeWhile(char.IsDigit).ToArray());
        if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) && g is >= 1 and <= 12)
            return g;
        return 9;
    }

    private static bool IsAllDigits(string s) => s.Length > 0 && s.All(char.IsDigit);

    private static bool LooksLikeClassName(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > 14) return false;
        bool startsWithDigit = char.IsDigit(s[0]);
        bool hasLetter = s.Any(char.IsLetter);
        bool hasSep = s.Contains('-') || s.Contains('/');
        return startsWithDigit && (hasLetter || hasSep);
    }
}
