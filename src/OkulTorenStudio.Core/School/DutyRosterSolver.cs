using System.Text;

namespace OkulTorenStudio.Core.School;

public class DutyTeacherSpec
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int WeeklyDuties { get; set; } = 1;
    public bool[] ClosedDays { get; set; } = new bool[7]; // Mon=0..Sun=6
}

public class DutyRosterDataset
{
    public int NumDays { get; set; } = 5;
    public List<string> Locations { get; set; } = new();
    public List<DutyTeacherSpec> Teachers { get; set; } = new();

    public static DutyRosterDataset CreateSample() => new()
    {
        NumDays = 5,
        Locations = new List<string> { "Bahçe", "Zemin Kat", "1. Kat", "2. Kat" },
        Teachers = new List<DutyTeacherSpec>
        {
            new() { Id = "t1", Name = "Ahmet Yılmaz", WeeklyDuties = 2, ClosedDays = new[] { false, false, false, false, true, false, false } },
            new() { Id = "t2", Name = "Ayşe Demir", WeeklyDuties = 2 },
            new() { Id = "t3", Name = "Mehmet Kaya", WeeklyDuties = 2 },
            new() { Id = "t4", Name = "Fatma Şahin", WeeklyDuties = 2, ClosedDays = new[] { true, false, false, false, false, false, false } },
            new() { Id = "t5", Name = "Ali Çelik", WeeklyDuties = 2 },
            new() { Id = "t6", Name = "Zeynep Arslan", WeeklyDuties = 2 },
            new() { Id = "t7", Name = "Mustafa Aydın", WeeklyDuties = 2 },
            new() { Id = "t8", Name = "Elif Yıldız", WeeklyDuties = 2 },
            new() { Id = "t9", Name = "Hasan Öztürk", WeeklyDuties = 2 },
            new() { Id = "t10", Name = "Merve Koç", WeeklyDuties = 2 }
        }
    };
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
    public static DutyRosterResult Solve(DutyRosterDataset ds, int seed = 42)
    {
        var rng = new Random(seed);
        int totalSlots = ds.NumDays * ds.Locations.Count;
        var assignedCount = ds.Teachers.ToDictionary(t => t.Id, _ => 0);
        var assignedDays = ds.Teachers.ToDictionary(t => t.Id, _ => new HashSet<int>());
        var assignedLocs = ds.Teachers.ToDictionary(t => t.Id, _ => new HashSet<string>());
        var result = new List<DutyAssignment>();

        for (int d = 0; d < ds.NumDays; d++)
        {
            foreach (var loc in ds.Locations)
            {
                var candidates = ds.Teachers
                    .Where(t => !t.ClosedDays[d % 7]
                             && !assignedDays[t.Id].Contains(d)
                             && assignedCount[t.Id] < Math.Max(1, t.WeeklyDuties))
                    .OrderBy(t => assignedCount[t.Id])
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
}
