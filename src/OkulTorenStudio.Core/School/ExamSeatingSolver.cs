using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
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
    public string Name { get; set; } = "Derslik 1";
    public string TeacherName { get; set; } = string.Empty;
    public int Rows { get; set; } = 5;
    public int Cols { get; set; } = 3;

    /// <summary>
    /// Optional per-column desk row counts (e.g. [5, 4, 5]). When empty, falls back to Cols columns of Rows desks.
    /// </summary>
    public List<int> ColumnRowCounts { get; set; } = new();

    /// <summary>
    /// Number of students seated per desk: 1 = Tekli Sıra, 2 = Çiftli Sıra.
    /// </summary>
    public int SeatsPerDesk { get; set; } = 1;

    /// <summary>
    /// Disabled/non-existent seat coordinates serialized as "col,row,seatIdx" (0-indexed).
    /// </summary>
    public List<string> DisabledSeats { get; set; } = new();

    [JsonIgnore]
    public int EffectiveSeatsPerDesk => Math.Clamp(SeatsPerDesk <= 0 ? 1 : SeatsPerDesk, 1, 2);

    [JsonIgnore]
    public List<int> EffectiveColumnRows
    {
        get
        {
            if (ColumnRowCounts is { Count: > 0 })
            {
                var cleaned = ColumnRowCounts.Where(r => r > 0).Select(r => Math.Clamp(r, 1, 25)).ToList();
                if (cleaned.Count > 0) return cleaned;
            }
            int c = Math.Clamp(Cols <= 0 ? 1 : Cols, 1, 16);
            int rDef = Math.Clamp(Rows <= 0 ? 1 : Rows, 1, 25);
            return Enumerable.Repeat(rDef, c).ToList();
        }
    }

    [JsonIgnore]
    public int EffectiveCols => EffectiveColumnRows.Count;

    [JsonIgnore]
    public int MaxRows => EffectiveColumnRows.Count > 0 ? EffectiveColumnRows.Max() : Math.Max(0, Rows);

    [JsonIgnore]
    public int ActiveCapacity
    {
        get
        {
            var colRows = EffectiveColumnRows;
            int spd = EffectiveSeatsPerDesk;
            int count = 0;
            for (int c = 0; c < colRows.Count; c++)
            {
                for (int r = 0; r < colRows[c]; r++)
                {
                    for (int s = 0; s < spd; s++)
                    {
                        if (!IsSeatDisabled(c, r, s)) count++;
                    }
                }
            }
            return count;
        }
    }

    [JsonIgnore]
    public int Capacity => ActiveCapacity;

    [JsonIgnore]
    public string DisplayTitle =>
        string.IsNullOrWhiteSpace(TeacherName) ? Name : $"{Name} — {TeacherName}";

    [JsonIgnore]
    public string ColumnPatternText => string.Join("-", EffectiveColumnRows);

    [JsonIgnore]
    public string LayoutSummary =>
        $"{ColumnPatternText} • {(EffectiveSeatsPerDesk == 2 ? "Çiftli" : "Tekli")} ({ActiveCapacity} koltuk)";

    public static string MakeSeatKey(int col, int row, int seatIndex) => $"{col},{row},{seatIndex}";

    public bool IsSeatDisabled(int col, int row, int seatIndex = 0)
    {
        if (DisabledSeats is null || DisabledSeats.Count == 0) return false;
        var key = MakeSeatKey(col, row, seatIndex);
        return DisabledSeats.Contains(key, StringComparer.Ordinal);
    }

    public void SetSeatDisabled(int col, int row, int seatIndex, bool disabled)
    {
        DisabledSeats ??= new List<string>();
        var key = MakeSeatKey(col, row, seatIndex);
        if (disabled)
        {
            if (!DisabledSeats.Contains(key, StringComparer.Ordinal))
                DisabledSeats.Add(key);
        }
        else
        {
            DisabledSeats.RemoveAll(k => string.Equals(k, key, StringComparison.Ordinal));
        }
    }

    public bool ToggleSeatDisabled(int col, int row, int seatIndex = 0)
    {
        bool next = !IsSeatDisabled(col, row, seatIndex);
        SetSeatDisabled(col, row, seatIndex, next);
        return next;
    }

    public string FormatDeskLabel(int col, int row, int seatIndex = 0)
    {
        string baseLbl = $"Sütun {col + 1} • Sıra {row + 1}";
        if (EffectiveSeatsPerDesk == 2)
            baseLbl += seatIndex == 0 ? " (Sol)" : " (Sağ)";
        return baseLbl;
    }

    public void ApplyColumnPattern(string? pattern)
    {
        var parsed = ParseColumnPattern(pattern);
        if (parsed.Count == 0) return;
        ColumnRowCounts = parsed;
        Cols = parsed.Count;
        Rows = parsed.Max();
    }

    public static List<int> ParseColumnPattern(string? pattern)
    {
        var result = new List<int>();
        if (string.IsNullOrWhiteSpace(pattern)) return result;

        var trimmed = pattern.Trim().ToLowerInvariant();
        // Handle "5x4" or "5×4" (rows x cols)
        var xParts = trimmed.Split(new[] { 'x', '×', '*' }, StringSplitOptions.RemoveEmptyEntries);
        if (xParts.Length == 2 &&
            int.TryParse(xParts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p1) &&
            int.TryParse(xParts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p2) &&
            p1 is >= 1 and <= 25 && p2 is >= 1 and <= 16)
        {
            return Enumerable.Repeat(p1, p2).ToList();
        }

        var tokens = trimmed.Split(new[] { '-', ',', ';', ' ', '+', '/' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var tok in tokens)
        {
            if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val is >= 1 and <= 25)
            {
                result.Add(val);
            }
        }
        return result.Take(16).ToList();
    }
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

public record ExamSeatAssignment(
    string HallName,
    int Row,
    int Col,
    ExamStudent Student,
    int SeatIndex = 0,
    int SeatNumber = 0);

public record ExamClassRoutingEntry(
    ExamStudent Student,
    string HallName,
    string TeacherName,
    int SeatNumber,
    string DeskLabel);

public class ExamSeatingResult
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    public bool Success { get; set; }
    public int AdjacentConflicts { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<ExamSeatAssignment> Assignments { get; set; } = new();

    public List<(int SeatOrder, string SeatLabel, ExamStudent Student)> GetDoorList(ExamHall hall)
    {
        int seq = 0;
        return Assignments
            .Where(a => TrIgnoreCase.Equals(a.HallName, hall.Name))
            .OrderBy(a => a.SeatNumber > 0 ? a.SeatNumber : int.MaxValue)
            .ThenBy(a => a.Row)
            .ThenBy(a => a.Col)
            .ThenBy(a => a.SeatIndex)
            .Select(a =>
            {
                seq++;
                int order = a.SeatNumber > 0 ? a.SeatNumber : seq;
                string label = hall.FormatDeskLabel(a.Col, a.Row, a.SeatIndex);
                return (order, label, a.Student);
            })
            .ToList();
    }

    public List<string> GetDistinctClasses()
    {
        return Assignments
            .Select(a => (a.Student.ClassName ?? string.Empty).Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(TrIgnoreCase)
            .OrderBy(c => ExamSeatingSolver.ExtractGradeLevel(c))
            .ThenBy(c => c, TrIgnoreCase)
            .ToList();
    }

    public List<ExamClassRoutingEntry> GetClassRoutingList(string className, IReadOnlyList<ExamHall> halls)
    {
        var hallMap = new Dictionary<string, ExamHall>(TrIgnoreCase);
        foreach (var h in halls)
            hallMap.TryAdd(h.Name, h);

        return Assignments
            .Where(a => TrIgnoreCase.Equals((a.Student.ClassName ?? string.Empty).Trim(), (className ?? string.Empty).Trim()))
            .Select(a =>
            {
                hallMap.TryGetValue(a.HallName, out var hall);
                string teacher = hall?.TeacherName ?? string.Empty;
                string deskLabel = hall is not null
                    ? hall.FormatDeskLabel(a.Col, a.Row, a.SeatIndex)
                    : $"Sütun {a.Col + 1} • Sıra {a.Row + 1}";
                return new ExamClassRoutingEntry(a.Student, a.HallName, teacher, a.SeatNumber, deskLabel);
            })
            .OrderBy(e => int.TryParse((e.Student.Number ?? string.Empty).Trim(), out int n) ? n : int.MaxValue)
            .ThenBy(e => e.Student.Number ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Student.Name ?? string.Empty, TrIgnoreCase)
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
            var seats = Assignments.Where(a => TrIgnoreCase.Equals(a.HallName, hall.Name)).ToList();
            sb.AppendLine($"\n>>> {hall.DisplayTitle} — {hall.LayoutSummary} ({seats.Count}/{hall.ActiveCapacity} öğrenci)");
            sb.AppendLine(new string('-', 60));
            var colRows = hall.EffectiveColumnRows;
            int maxR = hall.MaxRows;
            int spd = hall.EffectiveSeatsPerDesk;
            for (int r = 0; r < maxR; r++)
            {
                var rowCells = new List<string>();
                for (int c = 0; c < colRows.Count; c++)
                {
                    if (r >= colRows[c])
                    {
                        rowCells.Add("   ---   ");
                        continue;
                    }
                    var deskParts = new List<string>();
                    for (int s = 0; s < spd; s++)
                    {
                        if (hall.IsSeatDisabled(c, r, s))
                        {
                            deskParts.Add("[Pasif]");
                        }
                        else
                        {
                            var found = seats.FirstOrDefault(x => x.Row == r && x.Col == c && x.SeatIndex == s);
                            deskParts.Add(found is not null ? $"[{found.Student.ClassName} {found.Student.Name}]" : "[Boş]");
                        }
                    }
                    rowCells.Add(string.Join(" / ", deskParts));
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
            new() { Name = "101 Fizik Dersliği", TeacherName = "Burak Kaya", ColumnRowCounts = new() { 5, 4, 5 }, Rows = 5, Cols = 3, SeatsPerDesk = 1 },
            new() { Name = "102 Matematik Dersliği", TeacherName = "Mehmet Demir", ColumnRowCounts = new() { 4, 4, 4 }, Rows = 4, Cols = 3, SeatsPerDesk = 2 },
            new() { Name = "103 Edebiyat Dersliği", TeacherName = "Kemal Aydın", ColumnRowCounts = new() { 4, 3, 4 }, Rows = 4, Cols = 3, SeatsPerDesk = 2 }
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
        var validHalls = halls.Where(h => h.ActiveCapacity > 0).ToList();
        int totalCap = validHalls.Sum(h => h.ActiveCapacity);
        if (students.Count > totalCap)
        {
            return new ExamSeatingResult
            {
                Success = false,
                Message = $"Yetersiz derslik kapasitesi: {students.Count} öğrenci, {totalCap} aktif koltuk."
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
            var colRows = hall.EffectiveColumnRows;
            int maxRows = hall.MaxRows;
            int spd = hall.EffectiveSeatsPerDesk;
            var grid = new Dictionary<(int Col, int Row, int SeatIdx), ExamStudent>();
            int seatNum = 0;

            for (int r = 0; r < maxRows; r++)
            {
                for (int c = 0; c < colRows.Count; c++)
                {
                    if (r >= colRows[c]) continue;
                    for (int s = 0; s < spd; s++)
                    {
                        if (hall.IsSeatDisabled(c, r, s)) continue;
                        seatNum++;
                        if (pools.Values.All(q => q.Count == 0)) continue;

                        var nonEmpty = pools.Where(kv => kv.Value.Count > 0)
                            .OrderByDescending(kv => kv.Value.Count)
                            .ToList();

                        string? chosenKey = null;
                        int bestPenalty = int.MaxValue;
                        bool bestHardConflict = false;

                        foreach (var kv in nonEmpty)
                        {
                            var cand = kv.Value.Peek();
                            int pen = 0;
                            bool hardConflict = false;

                            // 1. Same double desk partner (highest priority to avoid)
                            if (spd == 2 && s == 1 && grid.TryGetValue((c, r, 0), out var deskPartner))
                            {
                                if (TrIgnoreCase.Equals(deskPartner.ClassName?.Trim(), cand.ClassName?.Trim()))
                                {
                                    pen += 250;
                                    hardConflict = true;
                                }
                                else if (deskPartner.GradeLevel == cand.GradeLevel)
                                {
                                    pen += 70;
                                }
                            }

                            // 2. Directly in front (same column, row - 1, same seat side)
                            if (r > 0 && grid.TryGetValue((c, r - 1, s), out var front))
                            {
                                if (TrIgnoreCase.Equals(front.ClassName?.Trim(), cand.ClassName?.Trim()))
                                {
                                    pen += 120;
                                    hardConflict = true;
                                }
                                else if (front.GradeLevel == cand.GradeLevel)
                                {
                                    pen += 30;
                                }
                            }

                            // 3. Diagonal partner in front double desk
                            if (spd == 2 && r > 0 && grid.TryGetValue((c, r - 1, 1 - s), out var frontDiag))
                            {
                                if (TrIgnoreCase.Equals(frontDiag.ClassName?.Trim(), cand.ClassName?.Trim())) pen += 35;
                                else if (frontDiag.GradeLevel == cand.GradeLevel) pen += 10;
                            }

                            // 4. Across aisle (previous column, same row)
                            if (s == 0 && c > 0 && grid.TryGetValue((c - 1, r, spd - 1), out var leftAisle))
                            {
                                if (TrIgnoreCase.Equals(leftAisle.ClassName?.Trim(), cand.ClassName?.Trim())) pen += 40;
                                else if (leftAisle.GradeLevel == cand.GradeLevel) pen += 10;
                            }

                            if (pen < bestPenalty)
                            {
                                bestPenalty = pen;
                                bestHardConflict = hardConflict;
                                chosenKey = kv.Key;
                                if (pen == 0) break;
                            }
                        }

                        if (chosenKey is not null)
                        {
                            var st = pools[chosenKey].Dequeue();
                            grid[(c, r, s)] = st;
                            if (bestHardConflict) conflicts++;
                            assignments.Add(new ExamSeatAssignment(hall.Name, r, c, st, s, seatNum));
                        }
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
                ? $"Kelebek dağıtımı sıfır yan-yana/ön-arka çakışma ile tamamlandı ({assignments.Count} öğrenci)."
                : $"Dağıtım tamamlandı ({assignments.Count} öğrenci, {conflicts} yakın şube uyarısı)."
        };
    }

    public static bool TrySwapSeats(
        ExamSeatingResult result,
        string hallName,
        int r1,
        int c1,
        int r2,
        int c2,
        out string message) =>
        TrySwapSeats(result, hallName, r1, c1, 0, r2, c2, 0, null, out message);

    public static bool TrySwapSeats(
        ExamSeatingResult result,
        string hallName,
        int r1,
        int c1,
        int s1,
        int r2,
        int c2,
        int s2,
        ExamHall? hall,
        out string message)
    {
        if (r1 < 0 || c1 < 0 || s1 < 0 || r2 < 0 || c2 < 0 || s2 < 0)
        {
            message = "Geçersiz koltuk konumu.";
            return false;
        }
        if (r1 == r2 && c1 == c2 && s1 == s2)
        {
            message = "Aynı koltuk seçildi.";
            return false;
        }
        if (hall is not null && (hall.IsSeatDisabled(c1, r1, s1) || hall.IsSeatDisabled(c2, r2, s2)))
        {
            message = "Pasif (kullanılmayan) koltuğa öğrenci taşınamaz.";
            return false;
        }

        var a1 = result.Assignments.FirstOrDefault(a => TrIgnoreCase.Equals(a.HallName, hallName) && a.Row == r1 && a.Col == c1 && a.SeatIndex == s1);
        var a2 = result.Assignments.FirstOrDefault(a => TrIgnoreCase.Equals(a.HallName, hallName) && a.Row == r2 && a.Col == c2 && a.SeatIndex == s2);

        if (a1 is null && a2 is null)
        {
            message = "Her iki koltuk da boş.";
            return false;
        }

        int sn1 = a1?.SeatNumber ?? ComputeSeatNumber(hall, c1, r1, s1);
        int sn2 = a2?.SeatNumber ?? ComputeSeatNumber(hall, c2, r2, s2);

        if (a1 is not null)
        {
            result.Assignments.Remove(a1);
            result.Assignments.Add(a1 with { Row = r2, Col = c2, SeatIndex = s2, SeatNumber = sn2 });
        }
        if (a2 is not null)
        {
            result.Assignments.Remove(a2);
            result.Assignments.Add(a2 with { Row = r1, Col = c1, SeatIndex = s1, SeatNumber = sn1 });
        }

        result.AdjacentConflicts = CountAdjacentConflicts(result.Assignments);
        result.Message = result.AdjacentConflicts == 0
            ? $"Koltuk güncellendi • Sıfır yan-yana çakışma ({result.Assignments.Count} öğrenci)."
            : $"Koltuk güncellendi • {result.AdjacentConflicts} yakın şube uyarısı ({result.Assignments.Count} öğrenci).";
        message = result.Message;
        return true;
    }

    private static int ComputeSeatNumber(ExamHall? hall, int col, int row, int seatIdx)
    {
        if (hall is null) return 0;
        var colRows = hall.EffectiveColumnRows;
        int spd = hall.EffectiveSeatsPerDesk;
        int num = 0;
        for (int r = 0; r < hall.MaxRows; r++)
        {
            for (int c = 0; c < colRows.Count; c++)
            {
                if (r >= colRows[c]) continue;
                for (int s = 0; s < spd; s++)
                {
                    if (hall.IsSeatDisabled(c, r, s)) continue;
                    num++;
                    if (c == col && r == row && s == seatIdx) return num;
                }
            }
        }
        return 0;
    }

    private static int CountAdjacentConflicts(IReadOnlyList<ExamSeatAssignment> assignments)
    {
        int conflicts = 0;
        foreach (var grp in assignments.GroupBy(a => a.HallName, TrIgnoreCase))
        {
            var map = new Dictionary<(int Col, int Row, int SeatIdx), ExamStudent>();
            foreach (var a in grp)
                map.TryAdd((a.Col, a.Row, a.SeatIndex), a.Student);

            foreach (var a in grp)
            {
                bool clash = false;
                if (a.SeatIndex == 1 && map.TryGetValue((a.Col, a.Row, 0), out var partner) &&
                    TrIgnoreCase.Equals(partner.ClassName?.Trim(), a.Student.ClassName?.Trim()))
                {
                    clash = true;
                }
                if (map.TryGetValue((a.Col, a.Row - 1, a.SeatIndex), out var front) &&
                    TrIgnoreCase.Equals(front.ClassName?.Trim(), a.Student.ClassName?.Trim()))
                {
                    clash = true;
                }
                if (clash) conflicts++;
            }
        }
        return conflicts;
    }

    // ─── Classroom Layout List Import (Excel / CSV / PDF / Bulk Paste) ───

    public static List<ExamHall> ParseHallsFromBulkText(string rawText)
    {
        var rows = TabularImportHelper.ParseDelimitedText(rawText);
        return ParseHallsFromRows(rows);
    }

    public static bool ImportHallsFromFile(string filePath, out List<ExamHall> halls, out string errorMessage)
    {
        halls = new List<ExamHall>();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var rows = TabularImportHelper.ReadRowsFromFile(filePath, out var readErr);
            halls = ParseHallsFromRows(rows);
            if (halls.Count == 0)
            {
                errorMessage = !string.IsNullOrWhiteSpace(readErr)
                    ? readErr
                    : "Dosyada geçerli derslik / sınıf düzeni satırı bulunamadı.";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Sınıf düzen listesi okunamadı: " + ex.Message;
            return false;
        }
    }

    public static List<ExamHall> ParseHallsFromRows(IReadOnlyList<string[]> rows)
    {
        var halls = new List<ExamHall>();
        if (rows is null || rows.Count == 0) return halls;

        int nameCol = -1, teacherCol = -1, patternCol = -1, rowsCol = -1, colsCol = -1, seatTypeCol = -1;
        int startIdx = 0;

        // Detect header row if present
        for (int i = 0; i < Math.Min(3, rows.Count); i++)
        {
            var r = rows[i];
            if (r.Length == 0) continue;
            bool looksHeader = false;
            for (int c = 0; c < r.Length; c++)
            {
                var cell = (r[c] ?? string.Empty).Trim().ToLower(TrCulture);
                if (string.IsNullOrWhiteSpace(cell)) continue;
                if (cell.Contains("derslik") || cell.Contains("salon") || cell.Contains("oda") || cell == "sınıf" || cell == "sinif")
                {
                    nameCol = c;
                    looksHeader = true;
                }
                else if (cell.Contains("öğretmen") || cell.Contains("ogretmen") || cell.Contains("hoca"))
                {
                    teacherCol = c;
                    looksHeader = true;
                }
                else if (cell.Contains("düzen") || cell.Contains("duzen") || cell.Contains("sıra sayı") || cell.Contains("sira sayi") || cell.Contains("şablon"))
                {
                    patternCol = c;
                    looksHeader = true;
                }
                else if (cell == "satır" || cell == "satir" || cell == "sıra" || cell == "sira")
                {
                    rowsCol = c;
                    looksHeader = true;
                }
                else if (cell == "sütun" || cell == "sutun" || cell == "grup")
                {
                    colsCol = c;
                    looksHeader = true;
                }
                else if (cell.Contains("tip") || cell.Contains("kişi") || cell.Contains("kisi") || cell.Contains("oturma") || cell.Contains("tekli") || cell.Contains("çiftli"))
                {
                    seatTypeCol = c;
                    looksHeader = true;
                }
            }
            if (looksHeader)
            {
                startIdx = i + 1;
                break;
            }
        }

        int seq = 0;
        for (int i = startIdx; i < rows.Count; i++)
        {
            var cells = rows[i].Select(c => (c ?? string.Empty).Trim()).ToArray();
            if (cells.All(string.IsNullOrWhiteSpace)) continue;

            // Skip pure index/header noise
            string GetAt(int idx) => idx >= 0 && idx < cells.Length ? cells[idx] : string.Empty;

            string name = string.Empty;
            string teacher = string.Empty;
            string patternRaw = string.Empty;
            string seatTypeRaw = string.Empty;
            int? explicitRows = null;
            int? explicitCols = null;

            if (nameCol >= 0 || teacherCol >= 0 || patternCol >= 0)
            {
                name = GetAt(nameCol);
                teacher = GetAt(teacherCol);
                patternRaw = GetAt(patternCol);
                seatTypeRaw = GetAt(seatTypeCol);
                if (int.TryParse(GetAt(rowsCol), out int rr) && rr > 0) explicitRows = rr;
                if (int.TryParse(GetAt(colsCol), out int cc) && cc > 0) explicitCols = cc;
            }
            else
            {
                // Positional fallback:
                // 1 col: "Derslik"
                // 2 cols: "Derslik | Düzen" or "Derslik | Öğretmen"
                // 3 cols: "Derslik | Öğretmen | Düzen"
                // 4+ cols: "Derslik | Öğretmen | Düzen | Tip"
                var nonEmpty = cells.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
                if (nonEmpty.Length == 0) continue;

                // Strip leading numeric sequence column if present (e.g. "1 | 101 Matematik | Mehmet Demir | 5-4-5 | Çiftli")
                int offset = 0;
                if (nonEmpty.Length >= 3 && int.TryParse(nonEmpty[0], out _) && !nonEmpty[0].Contains('-'))
                    offset = 1;

                name = nonEmpty.Length > offset ? nonEmpty[offset] : string.Empty;
                string col1 = nonEmpty.Length > offset + 1 ? nonEmpty[offset + 1] : string.Empty;
                string col2 = nonEmpty.Length > offset + 2 ? nonEmpty[offset + 2] : string.Empty;
                string col3 = nonEmpty.Length > offset + 3 ? nonEmpty[offset + 3] : string.Empty;

                if (nonEmpty.Length - offset == 2)
                {
                    if (LooksLikeLayoutPattern(col1)) patternRaw = col1;
                    else teacher = col1;
                }
                else
                {
                    if (LooksLikeLayoutPattern(col1) && !LooksLikeLayoutPattern(col2))
                    {
                        patternRaw = col1;
                        seatTypeRaw = col2;
                    }
                    else
                    {
                        teacher = col1;
                        patternRaw = col2;
                        seatTypeRaw = col3;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(teacher)) continue;
            seq++;
            if (string.IsNullOrWhiteSpace(name)) name = $"Derslik {seq}";

            var colRows = ExamHall.ParseColumnPattern(patternRaw);
            if (colRows.Count == 0 && explicitRows.HasValue && explicitCols.HasValue)
                colRows = Enumerable.Repeat(Math.Clamp(explicitRows.Value, 1, 25), Math.Clamp(explicitCols.Value, 1, 16)).ToList();
            if (colRows.Count == 0)
                colRows = new List<int> { 5, 5, 5 };

            int spd = ParseSeatsPerDesk(seatTypeRaw);
            halls.Add(new ExamHall
            {
                Name = name,
                TeacherName = teacher,
                ColumnRowCounts = colRows,
                Cols = colRows.Count,
                Rows = colRows.Max(),
                SeatsPerDesk = spd
            });
        }

        return halls;
    }

    private static bool LooksLikeLayoutPattern(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return false;
        var t = s.Trim();
        return t.Any(char.IsDigit) && ExamHall.ParseColumnPattern(t).Count > 0 &&
               t.All(ch => char.IsDigit(ch) || ch is '-' or ',' or ';' or ' ' or '+' or '/' or 'x' or 'X' or '×' or '*');
    }

    private static int ParseSeatsPerDesk(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 1;
        var lower = raw.Trim().ToLower(TrCulture);
        if (lower.Contains("çift") || lower.Contains("cift") || lower.Contains("ikili") || lower == "2")
            return 2;
        return 1;
    }

    // ─── Student List Import ───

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
            var rows = TabularImportHelper.ReadRowsFromFile(filePath, out var readErr);
            SchoolListImportParser.TryExtractClassFromFileName(filePath, out var fallbackClass);
            students = SchoolListImportParser.ParseStudents(rows, string.IsNullOrWhiteSpace(fallbackClass) ? null : fallbackClass);
            if (students.Count == 0)
            {
                errorMessage = !string.IsNullOrWhiteSpace(readErr)
                    ? readErr
                    : "Dosyada geçerli öğrenci satırı bulunamadı.";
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

    public static List<ExamStudent> ParseStudentsFromRows(IReadOnlyList<string[]> rows, string? fallbackClassName = null)
    {
        return SchoolListImportParser.ParseStudents(rows, fallbackClassName);
    }

    public static int ExtractGradeLevel(string? className)
    {
        if (string.IsNullOrWhiteSpace(className)) return 9;
        var s = className.Trim();
        var upper = s.ToUpper(TrCulture);
        if (upper.StartsWith("ANASINIF", StringComparison.Ordinal) ||
            upper.StartsWith("ANA SINIF", StringComparison.Ordinal) ||
            upper.StartsWith("HAZIRLIK", StringComparison.Ordinal) ||
            upper.StartsWith("HAZ-", StringComparison.Ordinal) ||
            upper.StartsWith("HAZ ", StringComparison.Ordinal) ||
            upper.StartsWith("HAZ/", StringComparison.Ordinal) ||
            upper.StartsWith("HZ-", StringComparison.Ordinal) ||
            upper.StartsWith("HZ ", StringComparison.Ordinal) ||
            upper.StartsWith("HZ/", StringComparison.Ordinal) ||
            (upper.Length == 4 && upper.StartsWith("HAZ", StringComparison.Ordinal) && upper[3] is >= 'A' and <= 'H'))
        {
            return 0;
        }

        var digits = new string(s.TakeWhile(char.IsDigit).ToArray());
        if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) && g is >= 1 and <= 12)
            return g;
        return 9;
    }
}
