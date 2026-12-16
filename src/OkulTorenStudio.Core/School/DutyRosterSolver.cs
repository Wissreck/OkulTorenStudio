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

    private static readonly bool[] SampleFridayClosed = { false, false, false, false, true, false, false };
    private static readonly bool[] SampleMondayClosed = { true, false, false, false, false, false, false };

    public static DutyRosterDataset CreateSample() => new()
    {
        Title = "Haftalık Öğretmen Nöbet Çizelgesi",
        NumDays = 5,
        Locations = new List<string> { "Bahçe", "Zemin Kat", "1. Kat", "2. Kat" },
        Teachers = new List<DutyTeacherSpec>
        {
            new() { Id = "t1", Name = "Ahmet Yılmaz", Branch = "Matematik", WeeklyDuties = 2, ClosedDays = (bool[])SampleFridayClosed.Clone() },
            new() { Id = "t2", Name = "Ayşe Demir", Branch = "Türkçe", WeeklyDuties = 2 },
            new() { Id = "t3", Name = "Mehmet Kaya", Branch = "Fizik", WeeklyDuties = 2 },
            new() { Id = "t4", Name = "Fatma Şahin", Branch = "İngilizce", WeeklyDuties = 2, ClosedDays = (bool[])SampleMondayClosed.Clone() },
            new() { Id = "t5", Name = "Ali Çelik", Branch = "Tarih", WeeklyDuties = 2 },
            new() { Id = "t6", Name = "Zeynep Arslan", Branch = "Biyoloji", WeeklyDuties = 2 },
            new() { Id = "t7", Name = "Mustafa Aydın", Branch = "Kimya", WeeklyDuties = 2 },
            new() { Id = "t8", Name = "Elif Yıldız", Branch = "Coğrafya", WeeklyDuties = 2 },
            new() { Id = "t9", Name = "Hasan Öztürk", Branch = "Beden Eğt.", WeeklyDuties = 2 },
            new() { Id = "t10", Name = "Merve Koç", Branch = "Rehberlik", WeeklyDuties = 2 }
        }
    };

    public static bool SaveToFile(DutyRosterDataset ds, string filePath, out string errorMessage) =>
        JsonDatasetHelper.SaveToFile(ds, filePath, "Nöbet çizelgesi kaydedilemedi", out errorMessage);

    public static bool LoadFromFile(string filePath, out DutyRosterDataset dataset, out string errorMessage) =>
        JsonDatasetHelper.LoadFromFile(filePath, () => new DutyRosterDataset(), "Nöbet çizelgesi açılamadı", out dataset, out errorMessage);

    public static List<DutyTeacherSpec> ParseTeachersFromRows(IReadOnlyList<string[]> rows)
    {
        var records = SchoolListImportParser.ParseTeachers(rows);
        return records.Select(r => new DutyTeacherSpec
        {
            Id = "d_" + Guid.NewGuid().ToString("N")[..6],
            Name = r.Name,
            Branch = r.Branch,
            WeeklyDuties = r.NumericHint is >= 1 and <= 6 ? r.NumericHint.Value : 1
        }).ToList();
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
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in ds.Teachers)
        {
            if (!string.IsNullOrWhiteSpace(t.Id) && seenIds.Add(t.Id))
            {
                uniqueTeachers.Add(t);
            }
        }

        int tCount = uniqueTeachers.Count;
        var assignedCount = new int[tCount];
        var openDays = new int[tCount];
        var closed = new bool[tCount, numDays];
        var assignedDay = new bool[tCount, numDays];
        var assignedLocs = new HashSet<string>[tCount];

        for (int i = 0; i < tCount; i++)
        {
            var t = uniqueTeachers[i];
            assignedLocs[i] = new HashSet<string>(StringComparer.Ordinal);
            int open = 0;
            for (int d = 0; d < numDays; d++)
            {
                bool isC = IsClosed(t, d);
                closed[i, d] = isC;
                if (!isC) open++;
            }
            openDays[i] = open;
        }

        var result = new List<DutyAssignment>(totalSlots);

        for (int d = 0; d < numDays; d++)
        {
            foreach (var loc in ds.Locations)
            {
                int bestIdx = -1;
                int bestAssigned = int.MaxValue;
                int bestOpen = int.MaxValue;
                int bestHasLoc = int.MaxValue;
                int bestRand = int.MaxValue;

                for (int i = 0; i < tCount; i++)
                {
                    var t = uniqueTeachers[i];
                    if (t.WeeklyDuties <= 0 || closed[i, d] || assignedDay[i, d] || assignedCount[i] >= t.WeeklyDuties)
                        continue;

                    int curAssigned = assignedCount[i];
                    int curOpen = openDays[i];
                    int curHasLoc = assignedLocs[i].Contains(loc) ? 1 : 0;
                    int curRand = rng.Next();

                    if (curAssigned < bestAssigned
                        || (curAssigned == bestAssigned && (curOpen < bestOpen
                        || (curOpen == bestOpen && (curHasLoc < bestHasLoc
                        || (curHasLoc == bestHasLoc && curRand < bestRand))))))
                    {
                        bestIdx = i;
                        bestAssigned = curAssigned;
                        bestOpen = curOpen;
                        bestHasLoc = curHasLoc;
                        bestRand = curRand;
                    }
                }

                if (bestIdx >= 0)
                {
                    var pick = uniqueTeachers[bestIdx];
                    assignedCount[bestIdx]++;
                    assignedDay[bestIdx, d] = true;
                    assignedLocs[bestIdx].Add(loc);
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
