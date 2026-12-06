using System.Text;

namespace OkulTorenStudio.Core.Timetable;

public class TimetableTeacher
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public HashSet<(int Day, int Hour)> ClosedSlots { get; set; } = new();
    public int MaxDailyHours { get; set; } = 6;
}

public class TimetableCourse
{
    public string ClassName { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string TeacherId { get; set; } = string.Empty;
    public int WeeklyHours { get; set; } = 2;
    public int BlockSize { get; set; } = 2; // e.g. 2-hour contiguous block
}

public class TimetableDataset
{
    public int NumDays { get; set; } = 5;
    public int HoursPerDay { get; set; } = 7;
    public List<string> Classes { get; set; } = new();
    public List<TimetableTeacher> Teachers { get; set; } = new();
    public List<TimetableCourse> Courses { get; set; } = new();

    public static TimetableDataset CreateSample()
    {
        var ds = new TimetableDataset
        {
            NumDays = 5,
            HoursPerDay = 7,
            Classes = new List<string> { "9-A", "9-B", "10-A" },
            Teachers = new List<TimetableTeacher>
            {
                new() { Id = "t1", Name = "Ahmet Yılmaz (Matematik)", ClosedSlots = { (4, 5), (4, 6) } },
                new() { Id = "t2", Name = "Ayşe Demir (Türkçe)" },
                new() { Id = "t3", Name = "Mehmet Kaya (Fizik)", ClosedSlots = { (0, 0) } },
                new() { Id = "t4", Name = "Fatma Şahin (İngilizce)" },
                new() { Id = "t5", Name = "Ali Çelik (Tarih)" }
            }
        };

        foreach (var cls in ds.Classes)
        {
            ds.Courses.Add(new() { ClassName = cls, SubjectName = "Matematik", TeacherId = "t1", WeeklyHours = 6, BlockSize = 2 });
            ds.Courses.Add(new() { ClassName = cls, SubjectName = "Türkçe", TeacherId = "t2", WeeklyHours = 5, BlockSize = 2 });
            ds.Courses.Add(new() { ClassName = cls, SubjectName = "Fizik", TeacherId = "t3", WeeklyHours = 4, BlockSize = 2 });
            ds.Courses.Add(new() { ClassName = cls, SubjectName = "İngilizce", TeacherId = "t4", WeeklyHours = 4, BlockSize = 2 });
            ds.Courses.Add(new() { ClassName = cls, SubjectName = "Tarih", TeacherId = "t5", WeeklyHours = 2, BlockSize = 2 });
        }
        return ds;
    }
}

public record TimetablePlacement(string ClassName, string SubjectName, string TeacherId, int Day, int Hour);

public class TimetableSolution
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<TimetablePlacement> Placements { get; set; } = new();

    public string FormatForClass(string className, TimetableDataset ds)
    {
        string[] dayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
        var teacherMap = ds.Teachers.ToDictionary(t => t.Id, t => t.Name);
        var sb = new StringBuilder();
        sb.AppendLine($"SINIF HAFTALIK DERS PROGRAMI: {className}");
        sb.AppendLine(new string('-', 64));
        for (int d = 0; d < ds.NumDays; d++)
        {
            sb.AppendLine($"\n[{dayNames[d % 7]}]");
            for (int h = 0; h < ds.HoursPerDay; h++)
            {
                var p = Placements.FirstOrDefault(x => x.ClassName == className && x.Day == d && x.Hour == h);
                if (p is not null)
                {
                    var tName = teacherMap.TryGetValue(p.TeacherId, out var n) ? n : p.TeacherId;
                    sb.AppendLine($"  {h + 1}. Ders: {p.SubjectName,-18} — {tName}");
                }
                else
                {
                    sb.AppendLine($"  {h + 1}. Ders: (Boş)");
                }
            }
        }
        return sb.ToString();
    }
}

public static class TimetableSolver
{
    private record BlockTask(string ClassName, string SubjectName, string TeacherId, int Length);

    public static TimetableSolution Solve(TimetableDataset ds, int seed = 42)
    {
        var tasks = new List<BlockTask>();
        foreach (var c in ds.Courses)
        {
            int rem = c.WeeklyHours;
            int bs = Math.Clamp(c.BlockSize, 1, ds.HoursPerDay);
            while (rem > 0)
            {
                int len = Math.Min(bs, rem);
                tasks.Add(new BlockTask(c.ClassName, c.SubjectName, c.TeacherId, len));
                rem -= len;
            }
        }

        // Order hardest blocks first (largest block, teacher with most hours)
        var teacherLoad = tasks.GroupBy(t => t.TeacherId).ToDictionary(g => g.Key, g => g.Sum(x => x.Length));
        tasks = tasks
            .OrderByDescending(t => t.Length)
            .ThenByDescending(t => teacherLoad.GetValueOrDefault(t.TeacherId))
            .ToList();

        var teacherMap = ds.Teachers.ToDictionary(t => t.Id);
        var classBusy = new Dictionary<string, bool[,]>();
        foreach (var cls in ds.Classes) classBusy[cls] = new bool[ds.NumDays, ds.HoursPerDay];

        var teacherBusy = new Dictionary<string, bool[,]>();
        foreach (var t in ds.Teachers) teacherBusy[t.Id] = new bool[ds.NumDays, ds.HoursPerDay];

        var teacherDaily = new Dictionary<string, int[]>();
        foreach (var t in ds.Teachers) teacherDaily[t.Id] = new int[ds.NumDays];

        var placements = new List<TimetablePlacement>();
        var rng = new Random(seed);
        int backtracks = 0;
        const int maxBacktracks = 120000;

        bool Backtrack(int idx)
        {
            if (idx == tasks.Count) return true;
            if (++backtracks > maxBacktracks) return false;

            var task = tasks[idx];
            if (!classBusy.ContainsKey(task.ClassName)) classBusy[task.ClassName] = new bool[ds.NumDays, ds.HoursPerDay];
            if (!teacherBusy.ContainsKey(task.TeacherId)) teacherBusy[task.TeacherId] = new bool[ds.NumDays, ds.HoursPerDay];
            if (!teacherDaily.ContainsKey(task.TeacherId)) teacherDaily[task.TeacherId] = new int[ds.NumDays];

            var cGrid = classBusy[task.ClassName];
            var tGrid = teacherBusy[task.TeacherId];
            var tDaily = teacherDaily[task.TeacherId];
            teacherMap.TryGetValue(task.TeacherId, out var tSpec);

            var candidates = new List<(int Day, int Hour)>();
            for (int d = 0; d < ds.NumDays; d++)
            {
                if (tSpec is not null && tDaily[d] + task.Length > tSpec.MaxDailyHours) continue;
                for (int h = 0; h <= ds.HoursPerDay - task.Length; h++)
                {
                    bool ok = true;
                    for (int k = 0; k < task.Length; k++)
                    {
                        if (cGrid[d, h + k] || tGrid[d, h + k] || (tSpec?.ClosedSlots.Contains((d, h + k)) ?? false))
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok) candidates.Add((d, h));
                }
            }

            // Light shuffle for balanced day spread
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            foreach (var (d, h) in candidates)
            {
                for (int k = 0; k < task.Length; k++)
                {
                    cGrid[d, h + k] = true;
                    tGrid[d, h + k] = true;
                    placements.Add(new TimetablePlacement(task.ClassName, task.SubjectName, task.TeacherId, d, h + k));
                }
                tDaily[d] += task.Length;

                if (Backtrack(idx + 1)) return true;

                tDaily[d] -= task.Length;
                for (int k = 0; k < task.Length; k++)
                {
                    cGrid[d, h + k] = false;
                    tGrid[d, h + k] = false;
                    placements.RemoveAt(placements.Count - 1);
                }
            }
            return false;
        }

        bool solved = Backtrack(0);
        return new TimetableSolution
        {
            Success = solved,
            Placements = solved ? placements : new List<TimetablePlacement>(),
            Message = solved
                ? $"Çakışmasız ders programı oluşturuldu ({placements.Count} ders saati yerleştirildi)."
                : "Kısıtlarla tam çözüm bulunamadı. Kapalı saatleri veya günlük ders limitlerini gevşetip tekrar deneyin."
        };
    }
}
