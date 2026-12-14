using System.Text;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.School;

public class DutyTeacherSpec
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Branch { get; set; } = string.Empty;
    public int WeeklyDuties { get; set; } = 1;
    public bool[] ClosedDays { get; set; } = new bool[7]; // Mon=0..Sun=6
}

public class DutyRosterDataset
{
    public string Title { get; set; } = "Haftalık Öğretmen Nöbet Çizelgesi";
    public string EffectiveDate { get; set; } = DateTime.Now.ToString("dd.MM.yyyy");
    public int NumDays { get; set; } = 5;
    public List<string> Locations { get; set; } = new();
    public List<DutyTeacherSpec> Teachers { get; set; } = new();

    public static DutyRosterDataset CreateSample() => new()
    {
        Title = "Haftalık Öğretmen Nöbet Çizelgesi",
        NumDays = 5,
        Locations = new List<string> { "Bahçe", "Zemin Kat", "1. Kat", "2. Kat" },
        Teachers = new List<DutyTeacherSpec>
        {
            new() { Id = "t1", Name = "Ahmet Yılmaz", Branch = "Matematik", WeeklyDuties = 2, ClosedDays = new[] { false, false, false, false, true, false, false } },
            new() { Id = "t2", Name = "Ayşe Demir", Branch = "Türkçe", WeeklyDuties = 2 },
            new() { Id = "t3", Name = "Mehmet Kaya", Branch = "Fizik", WeeklyDuties = 2 },
            new() { Id = "t4", Name = "Fatma Şahin", Branch = "İngilizce", WeeklyDuties = 2, ClosedDays = new[] { true, false, false, false, false, false, false } },
            new() { Id = "t5", Name = "Ali Çelik", Branch = "Tarih", WeeklyDuties = 2 },
            new() { Id = "t6", Name = "Zeynep Arslan", Branch = "Biyoloji", WeeklyDuties = 2 },
            new() { Id = "t7", Name = "Mustafa Aydın", Branch = "Kimya", WeeklyDuties = 2 },
            new() { Id = "t8", Name = "Elif Yıldız", Branch = "Coğrafya", WeeklyDuties = 2 },
            new() { Id = "t9", Name = "Hasan Öztürk", Branch = "Beden Eğt.", WeeklyDuties = 2 },
            new() { Id = "t10", Name = "Merve Koç", Branch = "Rehberlik", WeeklyDuties = 2 }
        }
    };

    public static bool SaveToFile(DutyRosterDataset ds, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            AppStoragePaths.WriteJsonAtomic(filePath, ds);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Nöbet çizelgesi kaydedilemedi: " + ex.Message;
            return false;
        }
    }

    public static bool LoadFromFile(string filePath, out DutyRosterDataset dataset, out string errorMessage)
    {
        dataset = new DutyRosterDataset();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var parsed = AppStoragePaths.ReadJsonOrDefault<DutyRosterDataset?>(filePath, () => null);
            if (parsed is null)
            {
                errorMessage = "Geçersiz nöbet çizelgesi dosyası.";
                return false;
            }
            dataset = parsed;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Nöbet çizelgesi açılamadı: " + ex.Message;
            return false;
        }
    }

    public static List<DutyTeacherSpec> ParseTeachersFromRows(IReadOnlyList<string[]> rows)
    {
        var list = new List<DutyTeacherSpec>();
        if (rows.Count == 0) return list;

        int start = TabularImportHelper.LooksLikeHeaderRow(rows[0]) ? 1 : 0;
        for (int i = start; i < rows.Count; i++)
        {
            var r = rows[i];
            var name = r.ElementAtOrDefault(0)?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var branch = r.ElementAtOrDefault(1)?.Trim() ?? string.Empty;
            int weekly = 1;
            if (int.TryParse(r.ElementAtOrDefault(2)?.Trim(), out int parsedWeekly) && parsedWeekly is >= 1 and <= 6)
                weekly = parsedWeekly;

            list.Add(new DutyTeacherSpec
            {
                Id = "d_" + Guid.NewGuid().ToString("N")[..6],
                Name = name,
                Branch = branch,
                WeeklyDuties = weekly
            });
        }
        return list;
    }
}

public record DutyAssignment(int Day, string Location, string TeacherId, string TeacherName);

public class DutyRosterResult
{
    public bool Success { get; set; }
    public int FilledSlots { get; set; }
    public int TotalSlots { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<DutyAssignment> Assignments { get; set; } = new();

    public string FormatReport(DutyRosterDataset ds)
    {
        string[] dayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
        var sb = new StringBuilder();
        sb.AppendLine("HAFTALIK ÖĞRETMEN NÖBET ÇİZELGESİ");
        sb.AppendLine(Message);
        sb.AppendLine(new string('=', 66));
        for (int d = 0; d < ds.NumDays; d++)
        {
            sb.AppendLine($"\n[{dayNames[d % 7]}]");
            foreach (var loc in ds.Locations)
            {
                var a = Assignments.FirstOrDefault(x => x.Day == d && x.Location == loc);
                sb.AppendLine($"  {loc,-16}: {(a is not null ? a.TeacherName : "(Atanmadı)")}");
            }
        }
        return sb.ToString();
    }
}

public static class DutyRosterSolver
{
    private static bool IsClosed(DutyTeacherSpec? teacher, int day)
    {
        if (teacher?.ClosedDays is null || teacher.ClosedDays.Length == 0) return false;
        return teacher.ClosedDays[Math.Abs(day) % teacher.ClosedDays.Length];
    }

    public static DutyRosterResult Solve(DutyRosterDataset ds, int seed = 42)
    {
        var rng = new Random(seed);
        int numDays = Math.Clamp(ds.NumDays, 1, 7);
        int totalSlots = numDays * ds.Locations.Count;

        var uniqueTeachers = new List<DutyTeacherSpec>();
        var assignedCount = new Dictionary<string, int>(StringComparer.Ordinal);
        var assignedDays = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        var assignedLocs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var t in ds.Teachers)
        {
            if (string.IsNullOrWhiteSpace(t.Id)) continue;
            if (assignedCount.TryAdd(t.Id, 0))
            {
                assignedDays[t.Id] = new HashSet<int>();
                assignedLocs[t.Id] = new HashSet<string>();
                uniqueTeachers.Add(t);
            }
        }

        int CountOpenDays(DutyTeacherSpec t)
        {
            int open = 0;
            for (int d = 0; d < numDays; d++)
                if (!IsClosed(t, d)) open++;
            return open;
        }

        var result = new List<DutyAssignment>();

        for (int d = 0; d < numDays; d++)
        {
            foreach (var loc in ds.Locations)
            {
                var candidates = uniqueTeachers
                    .Where(t => t.WeeklyDuties > 0
                             && !IsClosed(t, d)
                             && !assignedDays[t.Id].Contains(d)
                             && assignedCount[t.Id] < t.WeeklyDuties)
                    .OrderBy(t => assignedCount[t.Id])
                    .ThenBy(t => CountOpenDays(t))
                    .ThenBy(t => assignedLocs[t.Id].Contains(loc) ? 1 : 0)
                    .ThenBy(_ => rng.Next())
                    .ToList();

                if (candidates.Count > 0)
                {
                    var pick = candidates[0];
                    assignedCount[pick.Id]++;
                    assignedDays[pick.Id].Add(d);
                    assignedLocs[pick.Id].Add(loc);
                    result.Add(new DutyAssignment(d, loc, pick.Id, pick.Name));
                }
            }
        }

        return new DutyRosterResult
        {
            Success = result.Count == totalSlots,
            FilledSlots = result.Count,
            TotalSlots = totalSlots,
            Assignments = result,
            Message = result.Count == totalSlots
                ? $"Tüm nöbet yerleri adaletli ve kısıtlara uygun şekilde dağıtıldı ({result.Count}/{totalSlots})."
                : $"Kısmi dağıtım: {result.Count}/{totalSlots} nöbet yeri dolduruldu. Öğretmen sayısını veya haftalık nöbet hakkını artırın."
        };
    }

    public static bool TrySwapOrMove(
        DutyRosterDataset ds,
        DutyRosterResult res,
        int dayA,
        string locA,
        int dayB,
        string locB,
        out string message)
    {
        int numDays = Math.Clamp(ds.NumDays, 1, 7);
        if (dayA < 0 || dayA >= numDays || dayB < 0 || dayB >= numDays)
        {
            message = "Geçersiz nöbet günü.";
            return false;
        }
        if (dayA == dayB && locA == locB)
        {
            message = "Aynı nöbet hücresi seçildi.";
            return false;
        }

        var aA = res.Assignments.FirstOrDefault(x => x.Day == dayA && x.Location == locA);
        var aB = res.Assignments.FirstOrDefault(x => x.Day == dayB && x.Location == locB);

        if (aA is null && aB is null)
        {
            message = "Her iki nöbet hücresi de boş.";
            return false;
        }

        bool CanMoveTo(DutyAssignment item, int targetDay, DutyAssignment? ignoringItem, out string err)
        {
            err = string.Empty;
            var teacher = ds.Teachers.FirstOrDefault(t => t.Id == item.TeacherId);
            if (IsClosed(teacher, targetDay))
            {
                err = $"{item.TeacherName} öğretmenin seçilen günü kapalı.";
                return false;
            }

            if (item.Day != targetDay)
            {
                bool alreadyHasSameDay = res.Assignments.Any(x =>
                    !ReferenceEquals(x, item) &&
                    !ReferenceEquals(x, ignoringItem) &&
                    x.TeacherId == item.TeacherId &&
                    x.Day == targetDay);
                if (alreadyHasSameDay)
                {
                    err = $"{item.TeacherName} öğretmenin o günde zaten nöbeti var.";
                    return false;
                }
            }

            return true;
        }

        if (aA is not null && !CanMoveTo(aA, dayB, aB, out message)) return false;
        if (aB is not null && !CanMoveTo(aB, dayA, aA, out message)) return false;

        if (aA is not null)
        {
            res.Assignments.Remove(aA);
            res.Assignments.Add(aA with { Day = dayB, Location = locB });
        }
        if (aB is not null)
        {
            res.Assignments.Remove(aB);
            res.Assignments.Add(aB with { Day = dayA, Location = locA });
        }

        res.FilledSlots = res.Assignments.Count;
        res.Success = res.FilledSlots == res.TotalSlots;
        message = aA is not null && aB is not null
            ? $"{aA.TeacherName} ve {aB.TeacherName} nöbetleri yer değiştirildi."
            : "Nöbet görevi taşındı.";
        return true;
    }
}
