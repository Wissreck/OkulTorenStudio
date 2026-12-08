using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.Timetable;

public sealed class SlotSetJsonConverter : JsonConverter<HashSet<(int Day, int Hour)>>
{
    public override HashSet<(int Day, int Hour)> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var set = new HashSet<(int Day, int Hour)>();
        if (reader.TokenType != JsonTokenType.StartArray) return set;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var s = reader.GetString() ?? string.Empty;
                var parts = s.Split(':', ',', '-');
                if (parts.Length == 2 && int.TryParse(parts[0], out int d) && int.TryParse(parts[1], out int h))
                    set.Add((d, h));
            }
            else if (reader.TokenType == JsonTokenType.StartArray)
            {
                if (reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int d) &&
                    reader.Read() && reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int h))
                {
                    set.Add((d, h));
                }
                while (reader.TokenType != JsonTokenType.EndArray && reader.Read()) { }
            }
        }
        return set;
    }

    public override void Write(Utf8JsonWriter writer, HashSet<(int Day, int Hour)> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var (day, hour) in value.OrderBy(x => x.Day).ThenBy(x => x.Hour))
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(day);
            writer.WriteNumberValue(hour);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();
    }
}

public class TimetableTeacher
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Branch { get; set; } = string.Empty;

    [JsonConverter(typeof(SlotSetJsonConverter))]
    public HashSet<(int Day, int Hour)> ClosedSlots { get; set; } = new();

    public int MaxDailyHours { get; set; } = 6;
}

public class TimetableCourse
{
    public string ClassName { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string TeacherId { get; set; } = string.Empty;
    public string RoomName { get; set; } = string.Empty;
    public int WeeklyHours { get; set; } = 2;
    public int BlockSize { get; set; } = 2; // e.g. 2-hour contiguous block
}

public class TimetableDataset
{
    public string Title { get; set; } = "Haftalık Sınıf Ders Programı";
    public int NumDays { get; set; } = 5;
    public int HoursPerDay { get; set; } = 7;
    public List<string> Classes { get; set; } = new();
    public List<string> Rooms { get; set; } = new();
    public List<TimetableTeacher> Teachers { get; set; } = new();
    public List<TimetableCourse> Courses { get; set; } = new();

    public static TimetableDataset CreateSample()
    {
        var ds = new TimetableDataset
        {
            Title = "Örnek Haftalık Ders Programı",
            NumDays = 5,
            HoursPerDay = 7,
            Classes = new List<string> { "9-A", "9-B", "10-A" },
            Rooms = new List<string> { "Fizik Lab", "Bilgisayar Lab", "Kütüphane" },
            Teachers = new List<TimetableTeacher>
            {
                new() { Id = "t1", Name = "Ahmet Yılmaz", Branch = "Matematik", ClosedSlots = { (4, 5), (4, 6) } },
                new() { Id = "t2", Name = "Ayşe Demir", Branch = "Türkçe" },
                new() { Id = "t3", Name = "Mehmet Kaya", Branch = "Fizik", ClosedSlots = { (0, 0) } },
                new() { Id = "t4", Name = "Fatma Şahin", Branch = "İngilizce" },
                new() { Id = "t5", Name = "Ali Çelik", Branch = "Tarih" }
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

    public static bool SaveToFile(TimetableDataset ds, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            AppStoragePaths.WriteJsonAtomic(filePath, ds);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Ders programı kaydedilemedi: " + ex.Message;
            return false;
        }
    }

    public static bool LoadFromFile(string filePath, out TimetableDataset dataset, out string errorMessage)
    {
        dataset = new TimetableDataset();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var parsed = AppStoragePaths.ReadJsonOrDefault<TimetableDataset?>(filePath, () => null);
            if (parsed is null)
            {
                errorMessage = "Geçersiz ders programı dosyası.";
                return false;
            }
            dataset = parsed;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Ders programı açılamadı: " + ex.Message;
            return false;
        }
    }

    public static List<TimetableTeacher> ParseTeachersFromRows(IReadOnlyList<string[]> rows)
    {
        var list = new List<TimetableTeacher>();
        if (rows.Count == 0) return list;

        int start = TabularImportHelper.LooksLikeHeaderRow(rows[0]) ? 1 : 0;
        for (int i = start; i < rows.Count; i++)
        {
            var r = rows[i];
            var name = r.ElementAtOrDefault(0)?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name)) continue;

            var branch = r.ElementAtOrDefault(1)?.Trim() ?? string.Empty;
            int maxDaily = 6;
            if (int.TryParse(r.ElementAtOrDefault(2)?.Trim(), out int parsedMax) && parsedMax is >= 1 and <= 12)
                maxDaily = parsedMax;

            list.Add(new TimetableTeacher
            {
                Id = "t_" + Guid.NewGuid().ToString("N")[..6],
                Name = name,
                Branch = branch,
                MaxDailyHours = maxDaily
            });
        }
        return list;
    }
}

public record TimetablePlacement(string ClassName, string SubjectName, string TeacherId, int Day, int Hour)
{
    public string RoomName { get; init; } = string.Empty;
}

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
                    var roomTag = string.IsNullOrWhiteSpace(p.RoomName) ? string.Empty : $" [{p.RoomName}]";
                    sb.AppendLine($"  {h + 1}. Ders: {p.SubjectName,-18} — {tName}{roomTag}");
                }
                else
                {
                    sb.AppendLine($"  {h + 1}. Ders: (Boş)");
                }
            }
        }
        return sb.ToString();
    }

    public string FormatForTeacher(string teacherId, TimetableDataset ds)
    {
        string[] dayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
        var tName = ds.Teachers.FirstOrDefault(t => t.Id == teacherId)?.Name ?? teacherId;
        var sb = new StringBuilder();
        sb.AppendLine($"ÖĞRETMEN HAFTALIK DERS PROGRAMI: {tName}");
        sb.AppendLine(new string('-', 64));
        for (int d = 0; d < ds.NumDays; d++)
        {
            sb.AppendLine($"\n[{dayNames[d % 7]}]");
            for (int h = 0; h < ds.HoursPerDay; h++)
            {
                var p = Placements.FirstOrDefault(x => x.TeacherId == teacherId && x.Day == d && x.Hour == h);
                if (p is not null)
                {
                    var roomTag = string.IsNullOrWhiteSpace(p.RoomName) ? string.Empty : $" [{p.RoomName}]";
                    sb.AppendLine($"  {h + 1}. Ders: {p.ClassName,-10} — {p.SubjectName}{roomTag}");
                }
                else
                {
                    sb.AppendLine($"  {h + 1}. Ders: (Boş)");
                }
            }
        }
        return sb.ToString();
    }

    public string FormatForRoom(string roomName, TimetableDataset ds)
    {
        string[] dayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };
        var teacherMap = ds.Teachers.ToDictionary(t => t.Id, t => t.Name);
        var sb = new StringBuilder();
        sb.AppendLine($"DERSLİK HAFTALIK KULLANIM PROGRAMI: {roomName}");
        sb.AppendLine(new string('-', 64));
        for (int d = 0; d < ds.NumDays; d++)
        {
            sb.AppendLine($"\n[{dayNames[d % 7]}]");
            for (int h = 0; h < ds.HoursPerDay; h++)
            {
                var p = Placements.FirstOrDefault(x =>
                    string.Equals(x.RoomName, roomName, StringComparison.OrdinalIgnoreCase) && x.Day == d && x.Hour == h);
                if (p is not null)
                {
                    var tName = teacherMap.TryGetValue(p.TeacherId, out var n) ? n : p.TeacherId;
                    sb.AppendLine($"  {h + 1}. Ders: {p.ClassName,-10} {p.SubjectName,-16} — {tName}");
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
    private record BlockTask(string ClassName, string SubjectName, string TeacherId, string RoomName, int Length);

    public static TimetableSolution Solve(TimetableDataset ds, int seed = 42)
    {
        var tasks = new List<BlockTask>();
        foreach (var c in ds.Courses)
        {
            int rem = c.WeeklyHours;
            int bs = Math.Clamp(c.BlockSize, 1, Math.Max(1, ds.HoursPerDay));
            while (rem > 0)
            {
                int len = Math.Min(bs, rem);
                tasks.Add(new BlockTask(c.ClassName, c.SubjectName, c.TeacherId, c.RoomName?.Trim() ?? string.Empty, len));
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

        var roomBusy = new Dictionary<string, bool[,]>(StringComparer.OrdinalIgnoreCase);

        var placements = new List<TimetablePlacement>();
        var rng = new Random(seed);
        int backtracks = 0;
        const int maxBacktracks = 150000;

        bool Backtrack(int idx)
        {
            if (idx == tasks.Count) return true;
            if (++backtracks > maxBacktracks) return false;

            var task = tasks[idx];
            if (!classBusy.ContainsKey(task.ClassName)) classBusy[task.ClassName] = new bool[ds.NumDays, ds.HoursPerDay];
            if (!teacherBusy.ContainsKey(task.TeacherId)) teacherBusy[task.TeacherId] = new bool[ds.NumDays, ds.HoursPerDay];
            if (!teacherDaily.ContainsKey(task.TeacherId)) teacherDaily[task.TeacherId] = new int[ds.NumDays];

            bool[,]? rGrid = null;
            if (!string.IsNullOrWhiteSpace(task.RoomName))
            {
                if (!roomBusy.TryGetValue(task.RoomName, out rGrid))
                {
                    rGrid = new bool[ds.NumDays, ds.HoursPerDay];
                    roomBusy[task.RoomName] = rGrid;
                }
            }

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
                        if (cGrid[d, h + k] ||
                            tGrid[d, h + k] ||
                            (rGrid is not null && rGrid[d, h + k]) ||
                            (tSpec?.ClosedSlots.Contains((d, h + k)) ?? false))
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok) candidates.Add((d, h));
                }
            }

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
                    if (rGrid is not null) rGrid[d, h + k] = true;
                    placements.Add(new TimetablePlacement(task.ClassName, task.SubjectName, task.TeacherId, d, h + k)
                    {
                        RoomName = task.RoomName
                    });
                }
                tDaily[d] += task.Length;

                if (Backtrack(idx + 1)) return true;

                tDaily[d] -= task.Length;
                for (int k = 0; k < task.Length; k++)
                {
                    cGrid[d, h + k] = false;
                    tGrid[d, h + k] = false;
                    if (rGrid is not null) rGrid[d, h + k] = false;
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

    public static bool TrySwapOrMoveSlot(
        TimetableDataset ds,
        TimetableSolution sol,
        string className,
        int dayA,
        int hourA,
        int dayB,
        int hourB,
        out string message)
    {
        message = string.Empty;
        if (dayA < 0 || dayA >= ds.NumDays || hourA < 0 || hourA >= ds.HoursPerDay ||
            dayB < 0 || dayB >= ds.NumDays || hourB < 0 || hourB >= ds.HoursPerDay)
        {
            message = "Geçersiz gün veya ders saati.";
            return false;
        }
        if (dayA == dayB && hourA == hourB)
        {
            message = "Aynı saat seçildi.";
            return false;
        }

        var pA = sol.Placements.FirstOrDefault(p => p.ClassName == className && p.Day == dayA && p.Hour == hourA);
        var pB = sol.Placements.FirstOrDefault(p => p.ClassName == className && p.Day == dayB && p.Hour == hourB);

        if (pA is null && pB is null)
        {
            message = "Her iki saat de boş.";
            return false;
        }

        bool CanPlace(TimetablePlacement item, int targetDay, int targetHour, TimetablePlacement? ignoringItem, out string reason)
        {
            reason = string.Empty;
            var teacher = ds.Teachers.FirstOrDefault(t => t.Id == item.TeacherId);
            var tName = teacher?.Name ?? item.TeacherId;

            if (teacher is not null && teacher.ClosedSlots.Contains((targetDay, targetHour)))
            {
                reason = $"{tName} öğretmenin bu saati kapalı.";
                return false;
            }

            var conflictTeacher = sol.Placements.FirstOrDefault(p =>
                !ReferenceEquals(p, item) &&
                !ReferenceEquals(p, ignoringItem) &&
                p.TeacherId == item.TeacherId &&
                p.Day == targetDay &&
                p.Hour == targetHour);
            if (conflictTeacher is not null)
            {
                reason = $"{tName} aynı saatte {conflictTeacher.ClassName} sınıfında derste.";
                return false;
            }

            if (teacher is not null && item.Day != targetDay)
            {
                int currentDayHours = sol.Placements.Count(p =>
                    !ReferenceEquals(p, ignoringItem) &&
                    p.TeacherId == item.TeacherId &&
                    p.Day == targetDay);
                if (currentDayHours + 1 > teacher.MaxDailyHours)
                {
                    reason = $"{tName} için günlük en fazla {teacher.MaxDailyHours} ders sınırı aşılır.";
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(item.RoomName))
            {
                var conflictRoom = sol.Placements.FirstOrDefault(p =>
                    !ReferenceEquals(p, item) &&
                    !ReferenceEquals(p, ignoringItem) &&
                    string.Equals(p.RoomName, item.RoomName, StringComparison.OrdinalIgnoreCase) &&
                    p.Day == targetDay &&
                    p.Hour == targetHour);
                if (conflictRoom is not null)
                {
                    reason = $"'{item.RoomName}' dersliği bu saatte {conflictRoom.ClassName} tarafından kullanılıyor.";
                    return false;
                }
            }

            return true;
        }

        if (pA is not null && !CanPlace(pA, dayB, hourB, pB, out message))
            return false;

        if (pB is not null && !CanPlace(pB, dayA, hourA, pA, out message))
            return false;

        if (pA is not null)
        {
            sol.Placements.Remove(pA);
            sol.Placements.Add(pA with { Day = dayB, Hour = hourB });
        }
        if (pB is not null)
        {
            sol.Placements.Remove(pB);
            sol.Placements.Add(pB with { Day = dayA, Hour = hourA });
        }

        message = pA is not null && pB is not null
            ? $"{pA.SubjectName} ve {pB.SubjectName} saatleri yer değiştirildi."
            : "Ders yeni saatine taşındı.";
        return true;
    }
}
