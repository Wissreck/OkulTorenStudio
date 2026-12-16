using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.Timetable;

public class SlotSetJsonConverter : JsonConverter<HashSet<(int Day, int Hour)>>
{
    public override HashSet<(int Day, int Hour)> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var set = new HashSet<(int Day, int Hour)>();
        if (reader.TokenType != JsonTokenType.StartArray) return set;

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                int day = 0, hour = 0;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    if (reader.TokenType == JsonTokenType.PropertyName)
                    {
                        var prop = reader.GetString();
                        reader.Read();
                        if (string.Equals(prop, "Day", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(prop, "Item1", StringComparison.OrdinalIgnoreCase))
                        {
                            day = reader.GetInt32();
                        }
                        else if (string.Equals(prop, "Hour", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(prop, "Item2", StringComparison.OrdinalIgnoreCase))
                        {
                            hour = reader.GetInt32();
                        }
                    }
                }
                set.Add((day, hour));
            }
            else if (reader.TokenType == JsonTokenType.String)
            {
                var raw = reader.GetString() ?? string.Empty;
                var parts = raw.Split(',', ':', ';');
                if (parts.Length == 2 &&
                    int.TryParse(parts[0].Trim(), out int d) &&
                    int.TryParse(parts[1].Trim(), out int h))
                {
                    set.Add((d, h));
                }
            }
        }
        return set;
    }

    public override void Write(Utf8JsonWriter writer, HashSet<(int Day, int Hour)> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var (d, h) in value.OrderBy(x => x.Day).ThenBy(x => x.Hour))
        {
            writer.WriteStartObject();
            writer.WriteNumber("Day", d);
            writer.WriteNumber("Hour", h);
            writer.WriteEndObject();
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

    public int MaxDailyHours { get; set; } = 8;

    /// <summary>
    /// Minimum number of completely empty days per week (algorithm chooses which day(s) when not explicitly closed).
    /// </summary>
    public int MinEmptyDays { get; set; } = 0;

    public bool IsDayClosed(int day, int hoursPerDay)
    {
        if (hoursPerDay <= 0) return false;
        for (int h = 0; h < hoursPerDay; h++)
        {
            if (!ClosedSlots.Contains((day, h))) return false;
        }
        return true;
    }

    public void SetDayClosed(int day, int hoursPerDay, bool closed)
    {
        for (int h = 0; h < hoursPerDay; h++)
        {
            if (closed) ClosedSlots.Add((day, h));
            else ClosedSlots.Remove((day, h));
        }
    }
}

public class TimetableCourse
{
    public string ClassName { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string TeacherId { get; set; } = string.Empty;
    public string RoomName { get; set; } = string.Empty;
    public int WeeklyHours { get; set; } = 2;
    public int BlockSize { get; set; } = 2;
    public string BlockPattern { get; set; } = string.Empty;
    public string ColorHex { get; set; } = string.Empty;

    [JsonConverter(typeof(SlotSetJsonConverter))]
    public HashSet<(int Day, int Hour)> PinnedSlots { get; set; } = new();

    private static readonly char[] BlockPatternSeparators = { '+', ',', '-', ';', ' ', '/' };

    public List<int> ResolveBlockLengths(int maxHoursPerDay)
    {
        int cap = Math.Clamp(maxHoursPerDay, 1, 14);
        int targetTotal = Math.Max(1, WeeklyHours);
        var lengths = new List<int>();

        if (!string.IsNullOrWhiteSpace(BlockPattern))
        {
            var tokens = BlockPattern.Split(BlockPatternSeparators, StringSplitOptions.RemoveEmptyEntries);
            foreach (var tok in tokens)
            {
                if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int len) && len >= 1)
                {
                    lengths.Add(Math.Min(len, cap));
                }
            }
        }

        if (lengths.Count == 0)
        {
            int blk = Math.Clamp(BlockSize <= 0 ? 1 : BlockSize, 1, cap);
            int rem = targetTotal;
            while (rem > 0)
            {
                int take = Math.Min(blk, rem);
                lengths.Add(take);
                rem -= take;
            }
            return lengths;
        }

        int currentSum = lengths.Sum();
        while (currentSum > targetTotal && lengths.Count > 0)
        {
            int over = currentSum - targetTotal;
            int lastIdx = lengths.Count - 1;
            if (lengths[lastIdx] <= over)
            {
                currentSum -= lengths[lastIdx];
                lengths.RemoveAt(lastIdx);
            }
            else
            {
                lengths[lastIdx] -= over;
                currentSum -= over;
            }
        }

        while (currentSum < targetTotal)
        {
            int need = targetTotal - currentSum;
            int step = Math.Min(Math.Clamp(BlockSize <= 0 ? 2 : BlockSize, 1, cap), need);
            lengths.Add(step);
            currentSum += step;
        }

        return lengths.OrderByDescending(l => l).ToList();
    }

    public static (string BgHex, string AccentHex) ResolveSubjectColors(string subjectName, string? explicitHex = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitHex) && explicitHex.StartsWith('#'))
        {
            return (explicitHex.Trim(), "#1E293B");
        }

        var lower = (subjectName ?? string.Empty).ToLower(TurkishTextHelper.TrCulture);
        if (lower.Contains("türkçe") || lower.Contains("türk dili") || lower.Contains("edebiyat") || lower.Contains("okuma") || lower.Contains("osmanlı"))
            return ("#DBEAFE", "#1D4ED8");
        if (lower.Contains("mat"))
            return ("#FCE7F3", "#BE185D");
        if (lower.Contains("fen") || lower.Contains("fizik") || lower.Contains("kimya") || lower.Contains("biyoloji") || lower.Contains("bilim"))
            return ("#DCFCE7", "#15803D");
        if (lower.Contains("sosyal") || lower.Contains("tarih") || lower.Contains("coğrafya") || lower.Contains("inkılap") || lower.Contains("felsefe") || lower.Contains("demokrasi")
            || lower.Contains("psikoloji") || lower.Contains("sosyoloji") || lower.Contains("mantık") || lower.Contains("sanat tarihi"))
            return ("#FEF3C7", "#B45309");
        if (lower.Contains("ingilizce") || lower.Contains("yabancı") || lower.Contains("almanca") || lower.Contains("main course") || lower.Contains("skill"))
            return ("#E0E7FF", "#4338CA");
        if (lower.Contains("din") || lower.Contains("siyer") || lower.Contains("peygamber") || lower.Contains("kur'an") || lower.Contains("kuran"))
            return ("#D1FAE5", "#047857");
        if (lower.Contains("beden") || lower.Contains("spor") || lower.Contains("müzik") || lower.Contains("görsel") || lower.Contains("resim") || lower.Contains("sanat eğitimi"))
            return ("#FFEDD5", "#C2410C");
        if (lower.Contains("bilişim") || lower.Contains("teknoloji") || lower.Contains("tasarım"))
            return ("#CFFAFE", "#0E7490");
        if (lower.Contains("rehber"))
            return ("#F1F5F9", "#475569");

        (string Bg, string Acc)[] fallback =
        {
            ("#E0F2FE", "#0369A1"),
            ("#FEF9C3", "#A16207"),
            ("#E2E8F0", "#334155"),
            ("#DCFCE7", "#166534"),
            ("#FEE2E2", "#B91C1C")
        };
        uint h = (uint)(subjectName ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase);
        return fallback[h % (uint)fallback.Length];
    }
}

public class TimetableGuidanceRule
{
    public bool Enabled { get; set; } = true;
    public string SubjectKeyword { get; set; } = "Rehberlik";
    public int Day { get; set; } = 1; // 0=Pzt, 1=Salı
    public int Hour { get; set; } = 5; // 0-tabanlı (6. Ders)
    public List<int> ExcludedGrades { get; set; } = new() { 11 };

    public bool MatchesCourse(TimetableCourse course)
    {
        if (!Enabled || string.IsNullOrWhiteSpace(SubjectKeyword)) return false;
        var keyword = SubjectKeyword.Trim();
        var subj = (course.SubjectName ?? string.Empty).Trim();
        if (TurkishTextHelper.TrCulture.CompareInfo.IndexOf(subj, keyword, CompareOptions.IgnoreCase) < 0)
        {
            return false;
        }

        int grade = School.ExamSeatingSolver.ExtractGradeLevel(course.ClassName);
        if (ExcludedGrades is not null && ExcludedGrades.Contains(grade))
            return false;

        return true;
    }
}

public class TimetableDataset
{
    public string Title { get; set; } = "Haftalık Ders Programı";
    public int NumDays { get; set; } = 5;
    public int HoursPerDay { get; set; } = 8;
    public List<string> Classes { get; set; } = new();
    public Dictionary<string, string> ClassHomeroomTeachers { get; set; } = new();
    public List<string> Rooms { get; set; } = new();
    public List<TimetableTeacher> Teachers { get; set; } = new();
    public List<TimetableCourse> Courses { get; set; } = new();
    public TimetableGuidanceRule GuidanceRule { get; set; } = new();
    public List<TimetablePlacement> PinnedPlacements { get; set; } = new();

    public string GetHomeroomTeacher(string? className)
    {
        if (string.IsNullOrWhiteSpace(className) || ClassHomeroomTeachers.Count == 0)
            return string.Empty;

        var key = className.Trim();
        if (ClassHomeroomTeachers.TryGetValue(key, out var exact))
            return exact ?? string.Empty;

        foreach (var kv in ClassHomeroomTeachers)
        {
            if (TurkishTextHelper.TrIgnoreCase.Equals(kv.Key.Trim(), key))
                return kv.Value ?? string.Empty;
        }
        return string.Empty;
    }

    public void SetHomeroomTeacher(string? className, string? teacherName)
    {
        if (string.IsNullOrWhiteSpace(className)) return;
        var key = className.Trim();
        foreach (var existingKey in ClassHomeroomTeachers.Keys.Where(k => TurkishTextHelper.TrIgnoreCase.Equals(k.Trim(), key)).ToList())
        {
            ClassHomeroomTeachers.Remove(existingKey);
        }

        if (!string.IsNullOrWhiteSpace(teacherName))
        {
            ClassHomeroomTeachers[key] = teacherName.Trim();
        }
    }

    public static TimetableDataset CreateSample() => CreateMebMiddleSchoolSample();

    public static TimetableDataset CreateMebMiddleSchoolSample()
    {
        var ds = new TimetableDataset
        {
            Title = "MEB Ortaokul Haftalık Ders Programı (40 Saat)",
            NumDays = 5,
            HoursPerDay = 8,
            Classes = new List<string> { "5-A", "6-A", "7-A", "8-A" },
            Rooms = new List<string> { "Fen Lab", "BT Sınıfı", "Spor Salonu", "Tek.Tas Atölyesi" },
            Teachers = new List<TimetableTeacher>
            {
                new() { Id = "t1", Name = "Ayşe Kaya", Branch = "Türkçe", MaxDailyHours = 6, ClosedSlots = new() { (0, 6), (0, 7) } },
                new() { Id = "t2", Name = "Fatma Öztürk", Branch = "Türkçe", MaxDailyHours = 6, ClosedSlots = new() { (4, 6), (4, 7) } },
                new() { Id = "t3", Name = "Mehmet Demir", Branch = "Matematik", MaxDailyHours = 6 },
                new() { Id = "t4", Name = "Mustafa Koç", Branch = "Matematik / Seçmeli", MaxDailyHours = 6 },
                new() { Id = "t5", Name = "Zeynep Arslan", Branch = "Fen Bilimleri", MaxDailyHours = 6 },
                new() { Id = "t6", Name = "Hasan Çelik", Branch = "Sosyal Bilgiler", MaxDailyHours = 6, ClosedSlots = new() { (2, 0), (2, 1) } },
                new() { Id = "t7", Name = "Elif Yıldız", Branch = "İngilizce", MaxDailyHours = 6, ClosedSlots = new() { (1, 6), (1, 7) } },
                new() { Id = "t8", Name = "Ahmet Şahin", Branch = "Din Kültürü", MaxDailyHours = 6 },
                new() { Id = "t9", Name = "Ali Korkmaz", Branch = "Beden Eğitimi", MaxDailyHours = 6 },
                new() { Id = "t10", Name = "Merve Aydın", Branch = "Bilişim / Teknoloji", MaxDailyHours = 6 },
                new() { Id = "t11", Name = "Selin Yüksel", Branch = "Görsel / Müzik", MaxDailyHours = 6 },
                new() { Id = "t12", Name = "Emine Aksoy", Branch = "Değerler Eğitimi", MaxDailyHours = 6 }
            },
            Courses = new List<TimetableCourse>
            {
                // 5-A (Total: 40h)
                new() { ClassName = "5-A", SubjectName = "Türkçe", TeacherId = "t1", WeeklyHours = 6, BlockSize = 2, BlockPattern = "2+2+2" },
                new() { ClassName = "5-A", SubjectName = "Matematik", TeacherId = "t3", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "5-A", SubjectName = "Fen Bilimleri", TeacherId = "t5", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "5-A", SubjectName = "Sosyal Bilgiler", TeacherId = "t6", WeeklyHours = 3, BlockSize = 2, BlockPattern = "2+1" },
                new() { ClassName = "5-A", SubjectName = "İngilizce", TeacherId = "t7", WeeklyHours = 3, BlockSize = 2, BlockPattern = "2+1" },
                new() { ClassName = "5-A", SubjectName = "Din Kültürü", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Görsel Sanatlar", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "5-A", SubjectName = "Müzik", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "5-A", SubjectName = "Beden Eğitimi", TeacherId = "t9", RoomName = "Spor Salonu", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Bilişim Teknolojileri", TeacherId = "t10", RoomName = "BT Sınıfı", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Okuma Becerileri", TeacherId = "t1", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Matematik Uygulamaları", TeacherId = "t4", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Seçmeli İngilizce", TeacherId = "t7", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Peygamberimizin Hayatı", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Kur'an-ı Kerim", TeacherId = "t12", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "5-A", SubjectName = "Rehberlik", TeacherId = "t1", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },

                // 6-A (Total: 40h)
                new() { ClassName = "6-A", SubjectName = "Türkçe", TeacherId = "t1", WeeklyHours = 6, BlockSize = 2, BlockPattern = "2+2+2" },
                new() { ClassName = "6-A", SubjectName = "Matematik", TeacherId = "t3", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "6-A", SubjectName = "Fen Bilimleri", TeacherId = "t5", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "6-A", SubjectName = "Sosyal Bilgiler", TeacherId = "t6", WeeklyHours = 3, BlockSize = 2, BlockPattern = "2+1" },
                new() { ClassName = "6-A", SubjectName = "İngilizce", TeacherId = "t7", WeeklyHours = 3, BlockSize = 2, BlockPattern = "2+1" },
                new() { ClassName = "6-A", SubjectName = "Din Kültürü", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Görsel Sanatlar", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "6-A", SubjectName = "Müzik", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "6-A", SubjectName = "Beden Eğitimi", TeacherId = "t9", RoomName = "Spor Salonu", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Bilişim Teknolojileri", TeacherId = "t10", RoomName = "BT Sınıfı", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Okuma Becerileri", TeacherId = "t1", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Matematik Uygulamaları", TeacherId = "t4", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Seçmeli İngilizce", TeacherId = "t7", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Peygamberimizin Hayatı", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Kur'an-ı Kerim", TeacherId = "t12", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "6-A", SubjectName = "Rehberlik", TeacherId = "t4", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },

                // 7-A (Total: 40h)
                new() { ClassName = "7-A", SubjectName = "Türkçe", TeacherId = "t2", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "7-A", SubjectName = "Matematik", TeacherId = "t3", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "7-A", SubjectName = "Fen Bilimleri", TeacherId = "t5", RoomName = "Fen Lab", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "7-A", SubjectName = "Sosyal Bilgiler", TeacherId = "t6", WeeklyHours = 3, BlockSize = 2, BlockPattern = "2+1" },
                new() { ClassName = "7-A", SubjectName = "İngilizce", TeacherId = "t7", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "7-A", SubjectName = "Din Kültürü", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Görsel Sanatlar", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "7-A", SubjectName = "Müzik", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "7-A", SubjectName = "Beden Eğitimi", TeacherId = "t9", RoomName = "Spor Salonu", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Teknoloji ve Tasarım", TeacherId = "t10", RoomName = "Tek.Tas Atölyesi", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Okuma Becerileri", TeacherId = "t2", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Bilim Uygulamaları", TeacherId = "t5", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Matematik Uygulamaları", TeacherId = "t4", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Peygamberimizin Hayatı", TeacherId = "t12", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Seçmeli İngilizce", TeacherId = "t7", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "7-A", SubjectName = "Rehberlik", TeacherId = "t2", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },

                // 8-A (Total: 40h)
                new() { ClassName = "8-A", SubjectName = "Türkçe", TeacherId = "t2", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "8-A", SubjectName = "Matematik", TeacherId = "t3", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new() { ClassName = "8-A", SubjectName = "Fen Bilimleri", TeacherId = "t5", RoomName = "Fen Lab", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "8-A", SubjectName = "T.C. İnkılap Tarihi", TeacherId = "t6", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "İngilizce", TeacherId = "t7", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new() { ClassName = "8-A", SubjectName = "Din Kültürü", TeacherId = "t8", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Görsel Sanatlar", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "8-A", SubjectName = "Müzik", TeacherId = "t11", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "8-A", SubjectName = "Beden Eğitimi", TeacherId = "t9", RoomName = "Spor Salonu", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Teknoloji ve Tasarım", TeacherId = "t10", RoomName = "Tek.Tas Atölyesi", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Okuma Becerileri", TeacherId = "t2", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Bilim Uygulamaları", TeacherId = "t5", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Matematik Uygulamaları", TeacherId = "t4", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Peygamberimizin Hayatı", TeacherId = "t12", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Kur'an-ı Kerim", TeacherId = "t12", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new() { ClassName = "8-A", SubjectName = "Medya Okuryazarlığı", TeacherId = "t6", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" },
                new() { ClassName = "8-A", SubjectName = "Rehberlik", TeacherId = "t12", WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" }
            }
        };
        return ds;
    }

    public static TimetableDataset CreateMebHighSchoolSample()
    {
        var ds = new TimetableDataset
        {
            Title = "MEB Anadolu Lisesi Haftalık Ders Programı (40 Saat)",
            NumDays = 5,
            HoursPerDay = 8,
            Classes = new List<string> { "9-A", "10-A", "11-A", "12-A" },
            Rooms = new List<string> { "Fizik Lab", "Kimya Lab", "BT Sınıfı", "Spor Salonu" },
            Teachers = new List<TimetableTeacher>
            {
                new() { Id = "h1", Name = "Kemal Aydın", Branch = "Türk Dili ve Edebiyatı", MaxDailyHours = 6, ClosedSlots = new() { (0, 6), (0, 7) } },
                new() { Id = "h2", Name = "Gülşen Demir", Branch = "Matematik", MaxDailyHours = 6 },
                new() { Id = "h3", Name = "Serkan Yılmaz", Branch = "Matematik / Seçmeli", MaxDailyHours = 6 },
                new() { Id = "h4", Name = "Burak Kaya", Branch = "Fizik", MaxDailyHours = 6 },
                new() { Id = "h5", Name = "Pınar Çelik", Branch = "Kimya", MaxDailyHours = 6 },
                new() { Id = "h6", Name = "Deniz Arslan", Branch = "Biyoloji", MaxDailyHours = 6 },
                new() { Id = "h7", Name = "Orhan Öztürk", Branch = "Tarih / Coğrafya", MaxDailyHours = 6, ClosedSlots = new() { (4, 6), (4, 7) } },
                new() { Id = "h8", Name = "Ceren Yıldız", Branch = "İngilizce", MaxDailyHours = 6, ClosedSlots = new() { (1, 0), (1, 1) } },
                new() { Id = "h9", Name = "Murat Şahin", Branch = "Din Kültürü / Felsefe", MaxDailyHours = 6 },
                new() { Id = "h10", Name = "Tuncay Korkmaz", Branch = "Beden Eğitimi", MaxDailyHours = 6 },
                new() { Id = "h11", Name = "Seda Yüksel", Branch = "Görsel / Müzik", MaxDailyHours = 6 },
                new() { Id = "h12", Name = "Emre Aksoy", Branch = "Bilişim Teknolojileri", MaxDailyHours = 6 }
            }
        };

        string[] guidanceTeachers = { "h1", "h4", "h3", "h5" };
        for (int ci = 0; ci < ds.Classes.Count; ci++)
        {
            var cls = ds.Classes[ci];
            ds.Courses.AddRange(new[]
            {
                new TimetableCourse { ClassName = cls, SubjectName = "Türk Dili ve Edebiyatı", TeacherId = "h1", WeeklyHours = 5, BlockSize = 2, BlockPattern = "2+2+1" },
                new TimetableCourse { ClassName = cls, SubjectName = "Matematik", TeacherId = "h2", WeeklyHours = 6, BlockSize = 2, BlockPattern = "2+2+2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Fizik", TeacherId = "h4", RoomName = "Fizik Lab", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Kimya", TeacherId = "h5", RoomName = "Kimya Lab", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Biyoloji", TeacherId = "h6", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Tarih", TeacherId = "h7", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Coğrafya", TeacherId = "h7", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "İngilizce", TeacherId = "h8", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Din Kültürü", TeacherId = "h9", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Felsefe / Sosyoloji", TeacherId = "h9", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Beden Eğitimi", TeacherId = "h10", RoomName = "Spor Salonu", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Görsel / Müzik", TeacherId = "h11", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Bilişim Teknolojileri", TeacherId = "h12", RoomName = "BT Sınıfı", WeeklyHours = 2, BlockSize = 2, BlockPattern = "2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Seçmeli Matematik", TeacherId = "h3", WeeklyHours = 4, BlockSize = 2, BlockPattern = "2+2" },
                new TimetableCourse { ClassName = cls, SubjectName = "Rehberlik", TeacherId = guidanceTeachers[ci % guidanceTeachers.Length], WeeklyHours = 1, BlockSize = 1, BlockPattern = "1" }
            });
        }

        return ds;
    }

    public static bool SaveToFile(TimetableDataset ds, string filePath, out string errorMessage) =>
        IO.JsonDatasetHelper.SaveToFile(ds, filePath, "Ders programı kaydedilemedi", out errorMessage);

    public static bool LoadFromFile(string filePath, out TimetableDataset dataset, out string errorMessage) =>
        IO.JsonDatasetHelper.LoadFromFile(filePath, () => new TimetableDataset(), "Ders programı açılamadı", out dataset, out errorMessage);

    public static List<TimetableTeacher> ParseTeachersFromRows(IReadOnlyList<string[]> rows)
    {
        var records = IO.SchoolListImportParser.ParseTeachers(rows);
        return records.Select(r => new TimetableTeacher
        {
            Id = "t_" + Guid.NewGuid().ToString("N")[..6],
            Name = r.Name,
            Branch = r.Branch,
            MaxDailyHours = r.NumericHint is >= 1 and <= 12 ? r.NumericHint.Value : 6
        }).ToList();
    }
}

public record TimetablePlacement(string ClassName, string SubjectName, string TeacherId, int Day, int Hour)
{
    public string RoomName { get; init; } = string.Empty;
    public bool Locked { get; init; }
    public string BlockId { get; init; } = string.Empty;
    public string ColorHex { get; init; } = string.Empty;
}

public class TimetableSolution
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public int PlacedHours { get; set; }
    public int TotalRequestedHours { get; set; }
    public int TeacherGapCount { get; set; }
    public int ClassGapCount { get; set; }
    public int SameDayViolations { get; set; }
    public int SoftScore { get; set; }
    public List<string> Warnings { get; set; } = new();
    public List<string> UnplacedCourses { get; set; } = new();
    public List<TimetablePlacement> Placements { get; set; } = new();
}

public static class TimetableSolver
{
    private static readonly string[] DayNamesTr = IO.TurkishTextHelper.DayNames;

    private sealed class BlockTask
    {
        public int Index;
        public string BlockId = string.Empty;
        public int ClassIdx;
        public int TeacherIdx;
        public int RoomIdx; // -1 if none
        public int SubjectId;
        public string ClassName = string.Empty;
        public string SubjectName = string.Empty;
        public string TeacherId = string.Empty;
        public string RoomName = string.Empty;
        public string ColorHex = string.Empty;
        public int Length;
        public bool Placed;
        public int Day = -1;
        public int StartHour = -1;
    }

    private sealed class ScheduleState
    {
        public readonly int NumDays;
        public readonly int HoursPerDay;
        public readonly int ClassCount;
        public readonly int TeacherCount;
        public readonly int SubjectCount;
        public readonly bool[,,] ClassBusy;
        public readonly bool[,,] TeacherBusy;
        public readonly bool[,,] RoomBusy;
        public readonly int[,] TeacherDayLoad;
        public readonly int[] TeacherActiveDays;
        public readonly int[,] ClassDayLoad;
        public readonly int[,,] ClassDaySubjectCount;
        public readonly bool[,,] TeacherClosed;
        public readonly int[] TeacherMaxDaily;
        public readonly int[] TeacherMaxActiveDays;
        public readonly int[] TeacherDesiredMinEmptyDays;
        public readonly BlockTask[] Tasks;
        public readonly BlockTask?[,,] BlockAtClassSlot;
        public readonly BlockTask?[,,] BlockAtTeacherSlot;
        public readonly BlockTask?[,,] BlockAtRoomSlot;

        public ScheduleState(
            int days, int hours, int classCount, int teacherCount, int roomCount, int subjectCount,
            bool[,,] teacherClosed, int[] teacherMaxDaily, int[] teacherMaxActiveDays, int[] teacherDesiredMinEmptyDays, BlockTask[] tasks)
        {
            NumDays = days;
            HoursPerDay = hours;
            ClassCount = classCount;
            TeacherCount = teacherCount;
            SubjectCount = Math.Max(1, subjectCount);
            ClassBusy = new bool[classCount, days, hours];
            TeacherBusy = new bool[teacherCount, days, hours];
            RoomBusy = new bool[Math.Max(1, roomCount), days, hours];
            TeacherDayLoad = new int[teacherCount, days];
            TeacherActiveDays = new int[teacherCount];
            ClassDayLoad = new int[classCount, days];
            ClassDaySubjectCount = new int[classCount, days, SubjectCount];
            TeacherClosed = teacherClosed;
            TeacherMaxDaily = teacherMaxDaily;
            TeacherMaxActiveDays = teacherMaxActiveDays;
            TeacherDesiredMinEmptyDays = teacherDesiredMinEmptyDays;
            Tasks = tasks;
            BlockAtClassSlot = new BlockTask[classCount, days, hours];
            BlockAtTeacherSlot = new BlockTask[teacherCount, days, hours];
            BlockAtRoomSlot = new BlockTask[Math.Max(1, roomCount), days, hours];
        }

        public bool CanPlace(BlockTask t, int d, int h)
        {
            if (d < 0 || d >= NumDays || h < 0 || h + t.Length > HoursPerDay) return false;
            if (TeacherDayLoad[t.TeacherIdx, d] + t.Length > TeacherMaxDaily[t.TeacherIdx]) return false;
            if (TeacherDayLoad[t.TeacherIdx, d] == 0 && TeacherActiveDays[t.TeacherIdx] >= TeacherMaxActiveDays[t.TeacherIdx])
                return false;

            for (int k = 0; k < t.Length; k++)
            {
                int hh = h + k;
                if (TeacherClosed[t.TeacherIdx, d, hh]) return false;
                if (ClassBusy[t.ClassIdx, d, hh]) return false;
                if (TeacherBusy[t.TeacherIdx, d, hh]) return false;
                if (t.RoomIdx >= 0 && RoomBusy[t.RoomIdx, d, hh]) return false;
            }
            return true;
        }

        public bool TryGetBlockersIgnoringExisting(BlockTask t, int d, int h, List<BlockTask> blockers)
        {
            blockers.Clear();
            if (d < 0 || d >= NumDays || h < 0 || h + t.Length > HoursPerDay) return false;

            for (int k = 0; k < t.Length; k++)
            {
                int hh = h + k;
                if (TeacherClosed[t.TeacherIdx, d, hh]) return false;
            }

            // Collect conflicting placed tasks across class/teacher/room in [d, h..h+Length-1] in O(1)
            for (int k = 0; k < t.Length; k++)
            {
                int hh = h + k;
                if (ClassBusy[t.ClassIdx, d, hh])
                {
                    var blk = BlockAtClassSlot[t.ClassIdx, d, hh];
                    if (blk is null) return false; // locked placement
                    if (!ContainsRef(blockers, blk))
                    {
                        if (blockers.Count >= 2) return false;
                        blockers.Add(blk);
                    }
                }

                if (TeacherBusy[t.TeacherIdx, d, hh])
                {
                    var blk = BlockAtTeacherSlot[t.TeacherIdx, d, hh];
                    if (blk is null) return false; // locked placement
                    if (!ContainsRef(blockers, blk))
                    {
                        if (blockers.Count >= 2) return false;
                        blockers.Add(blk);
                    }
                }

                if (t.RoomIdx >= 0 && RoomBusy[t.RoomIdx, d, hh])
                {
                    var blk = BlockAtRoomSlot[t.RoomIdx, d, hh];
                    if (blk is null) return false; // locked placement
                    if (!ContainsRef(blockers, blk))
                    {
                        if (blockers.Count >= 2) return false;
                        blockers.Add(blk);
                    }
                }
            }

            if (blockers.Count == 0) return false;

            int evictedSameTeacherLoad = 0;
            for (int i = 0; i < blockers.Count; i++)
            {
                var b = blockers[i];
                if (b.TeacherIdx == t.TeacherIdx && b.Day == d)
                    evictedSameTeacherLoad += b.Length;
            }
            if (TeacherDayLoad[t.TeacherIdx, d] - evictedSameTeacherLoad + t.Length > TeacherMaxDaily[t.TeacherIdx])
                return false;

            if (TeacherMaxActiveDays[t.TeacherIdx] < NumDays)
            {
                int activeDaysAfter = 0;
                for (int day = 0; day < NumDays; day++)
                {
                    int evictedOnDay = 0;
                    for (int i = 0; i < blockers.Count; i++)
                    {
                        var b = blockers[i];
                        if (b.TeacherIdx == t.TeacherIdx && b.Day == day)
                            evictedOnDay += b.Length;
                    }
                    int loadAfter = TeacherDayLoad[t.TeacherIdx, day] - evictedOnDay + (day == d ? t.Length : 0);
                    if (loadAfter > 0) activeDaysAfter++;
                }
                if (activeDaysAfter > TeacherMaxActiveDays[t.TeacherIdx])
                    return false;
            }

            return true;
        }

        private static bool ContainsRef(List<BlockTask> list, BlockTask item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], item)) return true;
            }
            return false;
        }

        public void Place(BlockTask t, int d, int h)
        {
            t.Placed = true;
            t.Day = d;
            t.StartHour = h;
            if (TeacherDayLoad[t.TeacherIdx, d] == 0)
                TeacherActiveDays[t.TeacherIdx]++;
            TeacherDayLoad[t.TeacherIdx, d] += t.Length;
            ClassDayLoad[t.ClassIdx, d] += t.Length;
            ClassDaySubjectCount[t.ClassIdx, d, t.SubjectId]++;
            for (int k = 0; k < t.Length; k++)
            {
                int hh = h + k;
                ClassBusy[t.ClassIdx, d, hh] = true;
                TeacherBusy[t.TeacherIdx, d, hh] = true;
                if (t.RoomIdx >= 0)
                {
                    RoomBusy[t.RoomIdx, d, hh] = true;
                    BlockAtRoomSlot[t.RoomIdx, d, hh] = t;
                }
                BlockAtClassSlot[t.ClassIdx, d, hh] = t;
                BlockAtTeacherSlot[t.TeacherIdx, d, hh] = t;
            }
        }

        public void Unplace(BlockTask t)
        {
            if (!t.Placed) return;
            int d = t.Day;
            int h = t.StartHour;
            TeacherDayLoad[t.TeacherIdx, d] -= t.Length;
            if (TeacherDayLoad[t.TeacherIdx, d] == 0)
                TeacherActiveDays[t.TeacherIdx]--;
            ClassDayLoad[t.ClassIdx, d] -= t.Length;
            ClassDaySubjectCount[t.ClassIdx, d, t.SubjectId]--;
            for (int k = 0; k < t.Length; k++)
            {
                int hh = h + k;
                ClassBusy[t.ClassIdx, d, hh] = false;
                TeacherBusy[t.TeacherIdx, d, hh] = false;
                if (t.RoomIdx >= 0)
                {
                    RoomBusy[t.RoomIdx, d, hh] = false;
                    BlockAtRoomSlot[t.RoomIdx, d, hh] = null;
                }
                BlockAtClassSlot[t.ClassIdx, d, hh] = null;
                BlockAtTeacherSlot[t.TeacherIdx, d, hh] = null;
            }
            t.Placed = false;
            t.Day = -1;
            t.StartHour = -1;
        }
    }

    public static TimetableSolution Solve(TimetableDataset ds, int seed = 42) =>
        Solve(ds, seed, null);

    public static TimetableSolution Solve(
        TimetableDataset ds,
        int seed,
        IReadOnlyList<TimetablePlacement>? lockedPlacements)
    {
        int days = Math.Clamp(ds.NumDays, 1, 7);
        int hours = Math.Clamp(ds.HoursPerDay, 1, 14);
        var warnings = new List<string>();

        var classList = ds.Classes
            .Concat(ds.Courses.Select(c => c.ClassName))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var teacherList = ds.Teachers.ToList();
        var teacherIdxMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < teacherList.Count; i++) teacherIdxMap[teacherList[i].Id] = i;

        var classIdxMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < classList.Count; i++) classIdxMap[classList[i]] = i;

        var roomList = ds.Rooms
            .Concat(ds.Courses.Select(c => c.RoomName))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var roomIdxMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < roomList.Count; i++) roomIdxMap[roomList[i]] = i;

        var teacherClosed = new bool[Math.Max(1, teacherList.Count), days, hours];
        var teacherMaxDaily = new int[Math.Max(1, teacherList.Count)];
        var teacherDesiredMinEmpty = new int[Math.Max(1, teacherList.Count)];
        for (int ti = 0; ti < teacherList.Count; ti++)
        {
            teacherMaxDaily[ti] = Math.Clamp(teacherList[ti].MaxDailyHours, 1, hours);
            teacherDesiredMinEmpty[ti] = Math.Clamp(teacherList[ti].MinEmptyDays, 0, Math.Max(0, days - 1));
            foreach (var (d, h) in teacherList[ti].ClosedSlots)
            {
                if (d >= 0 && d < days && h >= 0 && h < hours)
                    teacherClosed[ti, d, h] = true;
            }
        }

        // Collect all locked/pinned placements with conflict validation:
        // 1. Runtime lockedPlacements (or persisted ds.PinnedPlacements)
        // 2. Course-level PinnedSlots
        // 3. GuidanceRule (e.g. Salı 6. ders Rehberlik, 11. sınıflar hariç)
        var trCulture = IO.TurkishTextHelper.TrCulture;
        string MakeLockedKey(string? cls, string? subj, string? tid) =>
            $"{(cls ?? string.Empty).Trim().ToLower(trCulture)}\x1f{(subj ?? string.Empty).Trim().ToLower(trCulture)}\x1f{(tid ?? string.Empty).Trim().ToLowerInvariant()}";

        var activeLocked = new List<TimetablePlacement>();
        var usedClassSlots = new HashSet<(int C, int D, int H)>();
        var usedTeacherSlots = new HashSet<(int T, int D, int H)>();
        var usedRoomSlots = new HashSet<(int R, int D, int H)>();
        var lockedHourCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        bool TryAddLocked(TimetablePlacement lp, string? conflictContext)
        {
            if (lp.Day < 0 || lp.Day >= days || lp.Hour < 0 || lp.Hour >= hours) return false;
            if (!classIdxMap.TryGetValue(lp.ClassName, out int cIdx) || !teacherIdxMap.TryGetValue(lp.TeacherId, out int tIdx))
                return false;
            int rIdx = !string.IsNullOrWhiteSpace(lp.RoomName) && roomIdxMap.TryGetValue(lp.RoomName, out int ri) ? ri : -1;

            if (teacherClosed[tIdx, lp.Day, lp.Hour])
            {
                if (!string.IsNullOrWhiteSpace(conflictContext))
                    warnings.Add($"{conflictContext}: {teacherList[tIdx].Name} öğretmeninin {DayNamesTr[lp.Day % DayNamesTr.Length]} {lp.Hour + 1}. dersi kapalı.");
                return false;
            }
            if (usedClassSlots.Contains((cIdx, lp.Day, lp.Hour)))
            {
                if (!string.IsNullOrWhiteSpace(conflictContext))
                    warnings.Add($"{conflictContext}: {lp.ClassName} şubesinde {DayNamesTr[lp.Day % DayNamesTr.Length]} {lp.Hour + 1}. ders zaten sabitlenmiş.");
                return false;
            }
            if (usedTeacherSlots.Contains((tIdx, lp.Day, lp.Hour)))
            {
                if (!string.IsNullOrWhiteSpace(conflictContext))
                    warnings.Add($"{conflictContext}: {teacherList[tIdx].Name} öğretmeni {DayNamesTr[lp.Day % DayNamesTr.Length]} {lp.Hour + 1}. derste başka şubeye sabitli.");
                return false;
            }
            if (rIdx >= 0 && usedRoomSlots.Contains((rIdx, lp.Day, lp.Hour)))
            {
                if (!string.IsNullOrWhiteSpace(conflictContext))
                    warnings.Add($"{conflictContext}: {lp.RoomName} dersliği {DayNamesTr[lp.Day % DayNamesTr.Length]} {lp.Hour + 1}. derste dolu.");
                return false;
            }

            usedClassSlots.Add((cIdx, lp.Day, lp.Hour));
            usedTeacherSlots.Add((tIdx, lp.Day, lp.Hour));
            if (rIdx >= 0) usedRoomSlots.Add((rIdx, lp.Day, lp.Hour));
            activeLocked.Add(lp with { Locked = true });

            var key = MakeLockedKey(lp.ClassName, lp.SubjectName, lp.TeacherId);
            lockedHourCounts[key] = lockedHourCounts.GetValueOrDefault(key) + 1;
            return true;
        }

        // Priority 1: GuidanceRule (e.g., Salı 6. ders Rehberlik, 11. sınıflar hariç)
        var gRule = ds.GuidanceRule;
        if (gRule is { Enabled: true } && gRule.Day >= 0 && gRule.Day < days && gRule.Hour >= 0 && gRule.Hour < hours)
        {
            foreach (var course in ds.Courses)
            {
                if (course.WeeklyHours <= 0 || !gRule.MatchesCourse(course)) continue;
                if (string.IsNullOrWhiteSpace(course.ClassName) || string.IsNullOrWhiteSpace(course.TeacherId)) continue;
                var (bgHex, _) = TimetableCourse.ResolveSubjectColors(course.SubjectName, course.ColorHex);
                var lp = new TimetablePlacement(course.ClassName, course.SubjectName, course.TeacherId, gRule.Day, gRule.Hour)
                {
                    RoomName = course.RoomName ?? string.Empty,
                    Locked = true,
                    BlockId = "rule_guidance",
                    ColorHex = bgHex
                };
                TryAddLocked(lp, $"Rehberlik Kuralı ({course.ClassName})");
            }
        }

        // Priority 2: Course-level PinnedSlots
        foreach (var course in ds.Courses)
        {
            if (course.WeeklyHours <= 0 || course.PinnedSlots.Count == 0) continue;
            if (string.IsNullOrWhiteSpace(course.ClassName) || string.IsNullOrWhiteSpace(course.TeacherId)) continue;
            var (bgHex, _) = TimetableCourse.ResolveSubjectColors(course.SubjectName, course.ColorHex);
            var key = MakeLockedKey(course.ClassName, course.SubjectName, course.TeacherId);
            foreach (var (pd, ph) in course.PinnedSlots.OrderBy(s => s.Day).ThenBy(s => s.Hour))
            {
                if (lockedHourCounts.GetValueOrDefault(key) >= course.WeeklyHours) break;
                var lp = new TimetablePlacement(course.ClassName, course.SubjectName, course.TeacherId, pd, ph)
                {
                    RoomName = course.RoomName ?? string.Empty,
                    Locked = true,
                    BlockId = "pin_course",
                    ColorHex = bgHex
                };
                TryAddLocked(lp, $"Sabit Ders ({course.ClassName} • {course.SubjectName})");
            }
        }

        // Priority 3: Runtime locked placements (or persisted dataset PinnedPlacements)
        var manualLockedSource = lockedPlacements ?? ds.PinnedPlacements;
        if (manualLockedSource is not null)
        {
            foreach (var lp in manualLockedSource.Where(p => p.Locked))
            {
                TryAddLocked(lp, null);
            }
        }

        // Build BlockTasks for remaining unlocked hours and intern subject IDs once
        var subjectIdMap = new Dictionary<string, int>(IO.TurkishTextHelper.TrIgnoreCase);
        var taskList = new List<BlockTask>();
        int blockSeq = 0;
        int totalRequestedHours = 0;
        var teacherWeeklyRequested = new int[Math.Max(1, teacherList.Count)];
        var lockedCountsRemaining = new Dictionary<string, int>(lockedHourCounts, StringComparer.Ordinal);

        foreach (var course in ds.Courses)
        {
            if (course.WeeklyHours <= 0 ||
                string.IsNullOrWhiteSpace(course.ClassName) ||
                string.IsNullOrWhiteSpace(course.TeacherId) ||
                !classIdxMap.TryGetValue(course.ClassName, out int cIdx) ||
                !teacherIdxMap.TryGetValue(course.TeacherId, out int tIdx))
            {
                continue;
            }

            totalRequestedHours += course.WeeklyHours;
            teacherWeeklyRequested[tIdx] += course.WeeklyHours;

            var lKey = MakeLockedKey(course.ClassName, course.SubjectName, course.TeacherId);
            int alreadyLocked = lockedCountsRemaining.GetValueOrDefault(lKey);
            int remainingHours = Math.Max(0, course.WeeklyHours - alreadyLocked);
            if (alreadyLocked > 0)
            {
                lockedCountsRemaining[lKey] = Math.Max(0, alreadyLocked - course.WeeklyHours);
            }
            if (remainingHours == 0) continue;

            var subjClean = (course.SubjectName ?? string.Empty).Trim();
            if (!subjectIdMap.TryGetValue(subjClean, out int subjId))
            {
                subjId = subjectIdMap.Count;
                subjectIdMap[subjClean] = subjId;
            }

            var clone = new TimetableCourse
            {
                ClassName = course.ClassName ?? string.Empty,
                SubjectName = course.SubjectName ?? string.Empty,
                TeacherId = course.TeacherId ?? string.Empty,
                RoomName = course.RoomName ?? string.Empty,
                WeeklyHours = remainingHours,
                BlockSize = course.BlockSize,
                BlockPattern = alreadyLocked > 0 ? string.Empty : (course.BlockPattern ?? string.Empty),
                ColorHex = course.ColorHex ?? string.Empty
            };

            var (bgHex, _) = TimetableCourse.ResolveSubjectColors(clone.SubjectName, clone.ColorHex);
            int rIdx = !string.IsNullOrWhiteSpace(clone.RoomName) && roomIdxMap.TryGetValue(clone.RoomName, out int ri) ? ri : -1;

            foreach (int len in clone.ResolveBlockLengths(hours))
            {
                taskList.Add(new BlockTask
                {
                    Index = blockSeq,
                    BlockId = $"blk_{++blockSeq}",
                    ClassIdx = cIdx,
                    TeacherIdx = tIdx,
                    RoomIdx = rIdx,
                    SubjectId = subjId,
                    ClassName = clone.ClassName,
                    SubjectName = clone.SubjectName,
                    TeacherId = clone.TeacherId,
                    RoomName = clone.RoomName,
                    ColorHex = bgHex,
                    Length = len
                });
            }
        }

        int subjectCount = Math.Max(1, subjectIdMap.Count);

        // Compute effective hard TeacherMaxActiveDays for MinEmptyDays feasibility
        var teacherMaxActiveDays = new int[Math.Max(1, teacherList.Count)];
        for (int ti = 0; ti < teacherList.Count; ti++)
        {
            int minEmpty = teacherDesiredMinEmpty[ti];
            if (minEmpty <= 0)
            {
                teacherMaxActiveDays[ti] = days;
                continue;
            }

            int desiredMaxActive = Math.Max(1, days - minEmpty);
            int lockedActiveDays = activeLocked
                .Where(lp => teacherIdxMap.TryGetValue(lp.TeacherId, out int idx) && idx == ti)
                .Select(lp => lp.Day)
                .Distinct()
                .Count();

            int maxPossibleHoursInActiveDays = desiredMaxActive * teacherMaxDaily[ti];
            if (teacherWeeklyRequested[ti] > maxPossibleHoursInActiveDays || lockedActiveDays > desiredMaxActive)
            {
                warnings.Add($"{teacherList[ti].Name} öğretmeni için {minEmpty} boş gün kuralı haftalık ders yükü ({teacherWeeklyRequested[ti]} saat) veya sabit dersler nedeniyle tam sağlanamıyor; esnek modda dağıtıldı.");
                teacherMaxActiveDays[ti] = days;
            }
            else
            {
                teacherMaxActiveDays[ti] = desiredMaxActive;
            }
        }

        if (taskList.Count == 0 && activeLocked.Count == 0)
        {
            return new TimetableSolution
            {
                Success = true,
                Message = "Yerleştirilecek ders bulunamadı.",
                Warnings = warnings
            };
        }

        // Compute best seed via Stage 1 (Multi-Restart MRV CSP) + Stage 2 (Ejection Chain)
        int bestPlacedCount = -1;
        int bestPenalty = int.MaxValue;
        var bestSnapshot = taskList.Count > 0 ? new (int Day, int Hour)[taskList.Count] : Array.Empty<(int Day, int Hour)>();

        var sw = Stopwatch.StartNew();
        const int maxRestarts = 24;
        for (int r = 0; r < maxRestarts; r++)
        {
            if (r >= 6 && sw.ElapsedMilliseconds > 220 && bestPlacedCount == taskList.Count) break;
            if (r >= 2 && sw.ElapsedMilliseconds > 2500) break;

            var tasksCopy = CloneTasks(taskList);
            var state = new ScheduleState(days, hours, Math.Max(1, classList.Count), Math.Max(1, teacherList.Count), roomList.Count, subjectCount,
                teacherClosed, teacherMaxDaily, teacherMaxActiveDays, teacherDesiredMinEmpty, tasksCopy);
            SeedLockedPlacements(state, activeLocked, classIdxMap, teacherIdxMap, roomIdxMap);

            var rng = new Random(seed + r * 997);
            RunMrvAndEjectionConstruction(state, rng, randomize: r > 0);

            int placed = 0;
            for (int i = 0; i < tasksCopy.Length; i++)
                if (tasksCopy[i].Placed) placed++;

            int pen = ComputePenalty(state, out _, out _, out _);

            if (placed > bestPlacedCount || (placed == bestPlacedCount && pen < bestPenalty))
            {
                bestPlacedCount = placed;
                bestPenalty = pen;
                for (int i = 0; i < tasksCopy.Length; i++)
                    bestSnapshot[i] = (tasksCopy[i].Day, tasksCopy[i].StartHour);
                if (placed == taskList.Count && pen == 0) break;
            }
        }

        // Restore best Stage 1/2 result into working state and run Stage 3 Simulated Annealing
        var saTasks = CloneTasks(taskList);
        var saState = new ScheduleState(days, hours, Math.Max(1, classList.Count), Math.Max(1, teacherList.Count), roomList.Count, subjectCount,
            teacherClosed, teacherMaxDaily, teacherMaxActiveDays, teacherDesiredMinEmpty, saTasks);
        SeedLockedPlacements(saState, activeLocked, classIdxMap, teacherIdxMap, roomIdxMap);
        if (bestPlacedCount >= 0)
        {
            for (int i = 0; i < saTasks.Length; i++)
            {
                var (d, h) = bestSnapshot[i];
                if (d >= 0 && h >= 0 && saState.CanPlace(saTasks[i], d, h))
                    saState.Place(saTasks[i], d, h);
            }
        }

        // Stage 3: 3,500-iteration Simulated Annealing soft-constraint optimizer (delta-penalty evaluated)
        var saRng = new Random(seed + 1337);
        OptimizeWithSimulatedAnnealing(saState, saRng, iterations: 3500);

        int finalPenalty = ComputePenalty(saState, out int tGaps, out int cGaps, out int sameDayViol);
        int requestedTaskHours = 0;
        for (int i = 0; i < saTasks.Length; i++) requestedTaskHours += saTasks[i].Length;

        var placements = new List<TimetablePlacement>(activeLocked.Count + requestedTaskHours);
        placements.AddRange(activeLocked);

        var unplaced = new List<string>();
        int placedHours = activeLocked.Count;
        int placedBlocks = 0;

        foreach (var t in saTasks)
        {
            if (t.Placed)
            {
                placedBlocks++;
                placedHours += t.Length;
                for (int k = 0; k < t.Length; k++)
                {
                    placements.Add(new TimetablePlacement(t.ClassName, t.SubjectName, t.TeacherId, t.Day, t.StartHour + k)
                    {
                        RoomName = t.RoomName,
                        Locked = false,
                        BlockId = t.BlockId,
                        ColorHex = t.ColorHex
                    });
                }
            }
            else
            {
                unplaced.Add($"{t.ClassName} • {t.SubjectName} ({t.Length} saat)");
            }
        }

        bool success = unplaced.Count == 0;
        int totalBlocks = saTasks.Length;
        int maxRoughPen = Math.Max(1, totalBlocks * 180);
        int softScore = Math.Clamp((int)Math.Round(100.0 - Math.Min(95.0, (finalPenalty * 100.0) / maxRoughPen)), 5, 100);
        if (finalPenalty == 0) softScore = 100;

        string summaryMsg = success
            ? $"Tüm dersler ({placedHours}/{Math.Max(placedHours, totalRequestedHours)} saat) çakışmasız yerleştirildi • Kalite: %{softScore} • Öğretmen Boş: {tGaps} • Sınıf Boş: {cGaps} • Aynı Gün: {sameDayViol}"
            : $"Kısmi yerleştirme ({placedBlocks}/{totalBlocks} blok, {unplaced.Count} blok açıkta). Öğretmen kapalı saatlerini veya günlük max ders limitlerini kontrol edin.";

        return new TimetableSolution
        {
            Success = success,
            Message = summaryMsg,
            PlacedHours = placedHours,
            TotalRequestedHours = Math.Max(placedHours, totalRequestedHours),
            TeacherGapCount = tGaps,
            ClassGapCount = cGaps,
            SameDayViolations = sameDayViol,
            SoftScore = softScore,
            Warnings = warnings,
            UnplacedCourses = unplaced,
            Placements = placements.OrderBy(p => p.ClassName).ThenBy(p => p.Day).ThenBy(p => p.Hour).ToList()
        };
    }

    private static BlockTask[] CloneTasks(List<BlockTask> source)
    {
        var arr = new BlockTask[source.Count];
        for (int i = 0; i < source.Count; i++)
        {
            var t = source[i];
            arr[i] = new BlockTask
            {
                Index = t.Index,
                BlockId = t.BlockId,
                ClassIdx = t.ClassIdx,
                TeacherIdx = t.TeacherIdx,
                RoomIdx = t.RoomIdx,
                SubjectId = t.SubjectId,
                ClassName = t.ClassName,
                SubjectName = t.SubjectName,
                TeacherId = t.TeacherId,
                RoomName = t.RoomName,
                ColorHex = t.ColorHex,
                Length = t.Length
            };
        }
        return arr;
    }

    private static void SeedLockedPlacements(
        ScheduleState state,
        IReadOnlyList<TimetablePlacement> activeLocked,
        Dictionary<string, int> classIdxMap,
        Dictionary<string, int> teacherIdxMap,
        Dictionary<string, int> roomIdxMap)
    {
        foreach (var lp in activeLocked)
        {
            int c = classIdxMap[lp.ClassName];
            int t = teacherIdxMap[lp.TeacherId];
            int r = !string.IsNullOrWhiteSpace(lp.RoomName) && roomIdxMap.TryGetValue(lp.RoomName, out int ri) ? ri : -1;
            state.ClassBusy[c, lp.Day, lp.Hour] = true;
            state.TeacherBusy[t, lp.Day, lp.Hour] = true;
            if (r >= 0) state.RoomBusy[r, lp.Day, lp.Hour] = true;
            if (state.TeacherDayLoad[t, lp.Day] == 0)
                state.TeacherActiveDays[t]++;
            state.TeacherDayLoad[t, lp.Day]++;
            state.ClassDayLoad[c, lp.Day]++;
        }
    }

    private static void RunMrvAndEjectionConstruction(ScheduleState state, Random rng, bool randomize)
    {
        var unplaced = new List<BlockTask>(state.Tasks);
        var visited = new HashSet<int>();
        var undoLog = new List<(BlockTask Task, bool PlacedBefore, int DayBefore, int HourBefore)>(16);

        while (unplaced.Count > 0)
        {
            int bestIdx = -1;
            BlockTask? bestTask = null;
            int minOptions = int.MaxValue;

            for (int i = 0; i < unplaced.Count; i++)
            {
                var task = unplaced[i];
                int opts = 0;
                for (int d = 0; d < state.NumDays; d++)
                {
                    for (int h = 0; h <= state.HoursPerDay - task.Length; h++)
                    {
                        if (state.CanPlace(task, d, h)) opts++;
                    }
                }

                if (opts < minOptions || (opts == minOptions && bestTask is not null && task.Length > bestTask.Length))
                {
                    minOptions = opts;
                    bestTask = task;
                    bestIdx = i;
                    if (opts == 0) break;
                }
            }

            if (bestTask is null) break;

            if (minOptions > 0)
            {
                int bestDay = -1;
                int bestHour = -1;
                int bestScore = int.MaxValue;

                for (int d = 0; d < state.NumDays; d++)
                {
                    for (int h = 0; h <= state.HoursPerDay - bestTask.Length; h++)
                    {
                        if (!state.CanPlace(bestTask, d, h)) continue;
                        int score = ScoreLocalPlacement(state, bestTask, d, h);
                        if (randomize) score += rng.Next(0, 28);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestDay = d;
                            bestHour = h;
                        }
                    }
                }

                if (bestDay >= 0)
                {
                    state.Place(bestTask, bestDay, bestHour);
                }
            }
            else
            {
                // Stage 2: FET-style depth-3 recursive ejection chain with incremental undo log
                visited.Clear();
                visited.Add(bestTask.Index);
                undoLog.Clear();
                TryEjectAndPlace(state, bestTask, depth: 3, visited, undoLog, rng);
            }

            // O(1) swap-remove from unplaced
            int last = unplaced.Count - 1;
            unplaced[bestIdx] = unplaced[last];
            unplaced.RemoveAt(last);
        }
    }

    private static int ScoreLocalPlacement(ScheduleState state, BlockTask t, int d, int h)
    {
        int penalty = 0;

        // Heavy penalty for putting the same subject twice on the same day for the class
        if (state.ClassDaySubjectCount[t.ClassIdx, d, t.SubjectId] > 0)
            penalty += 500;

        // Reward period 0 & early filling; avoid isolated late hours if morning slots are open
        if (h > 0 && !state.ClassBusy[t.ClassIdx, d, 0] && state.ClassDayLoad[t.ClassIdx, d] == 0)
        {
            penalty += 35;
        }
        penalty += h * 3;

        // Adjacency bonus within the same class day (reduces gaps)
        bool hasPrev = h > 0 && state.ClassBusy[t.ClassIdx, d, h - 1];
        bool hasNext = h + t.Length < state.HoursPerDay && state.ClassBusy[t.ClassIdx, d, h + t.Length];
        if (hasPrev || hasNext) penalty -= 24;

        // Teacher load & adjacency
        int tLoad = state.TeacherDayLoad[t.TeacherIdx, d];
        if (state.TeacherDesiredMinEmptyDays[t.TeacherIdx] > 0 && tLoad > 0)
        {
            penalty -= 18; // Favor packing lessons into already-working days so other days stay empty
        }
        else
        {
            penalty += tLoad * 10;
        }
        bool tPrev = h > 0 && state.TeacherBusy[t.TeacherIdx, d, h - 1];
        bool tNext = h + t.Length < state.HoursPerDay && state.TeacherBusy[t.TeacherIdx, d, h + t.Length];
        if (tPrev || tNext) penalty -= 14;

        return penalty;
    }

    private static bool TryEjectAndPlace(
        ScheduleState state,
        BlockTask target,
        int depth,
        HashSet<int> visited,
        List<(BlockTask Task, bool PlacedBefore, int DayBefore, int HourBefore)> undoLog,
        Random rng)
    {
        // First check if a direct placement opened up
        var direct = new List<(int D, int H)>(8);
        for (int d = 0; d < state.NumDays; d++)
        {
            for (int h = 0; h <= state.HoursPerDay - target.Length; h++)
            {
                if (state.CanPlace(target, d, h)) direct.Add((d, h));
            }
        }
        if (direct.Count > 0)
        {
            var pick = direct[rng.Next(direct.Count)];
            undoLog.Add((target, false, -1, -1));
            state.Place(target, pick.D, pick.H);
            return true;
        }

        if (depth <= 0) return false;

        var candidateSlots = new List<(int D, int H, BlockTask B0, BlockTask? B1, int Count)>();
        var probeBlockers = new List<BlockTask>(2);

        for (int d = 0; d < state.NumDays; d++)
        {
            for (int h = 0; h <= state.HoursPerDay - target.Length; h++)
            {
                if (!state.TryGetBlockersIgnoringExisting(target, d, h, probeBlockers)) continue;
                bool allUnvisited = true;
                for (int i = 0; i < probeBlockers.Count; i++)
                {
                    if (visited.Contains(probeBlockers[i].Index))
                    {
                        allUnvisited = false;
                        break;
                    }
                }
                if (!allUnvisited) continue;

                candidateSlots.Add((d, h, probeBlockers[0], probeBlockers.Count > 1 ? probeBlockers[1] : null, probeBlockers.Count));
            }
        }

        foreach (var slot in candidateSlots.OrderBy(c => c.Count).ThenBy(_ => rng.Next()).Take(16))
        {
            int mark = undoLog.Count;

            undoLog.Add((slot.B0, true, slot.B0.Day, slot.B0.StartHour));
            state.Unplace(slot.B0);
            visited.Add(slot.B0.Index);

            if (slot.B1 is not null)
            {
                undoLog.Add((slot.B1, true, slot.B1.Day, slot.B1.StartHour));
                state.Unplace(slot.B1);
                visited.Add(slot.B1.Index);
            }

            if (!state.CanPlace(target, slot.D, slot.H))
            {
                RollbackUndoLog(state, undoLog, mark);
                visited.Remove(slot.B0.Index);
                if (slot.B1 is not null) visited.Remove(slot.B1.Index);
                continue;
            }

            undoLog.Add((target, false, -1, -1));
            state.Place(target, slot.D, slot.H);

            bool rescued = TryEjectAndPlace(state, slot.B0, depth - 1, visited, undoLog, rng);
            if (rescued && slot.B1 is not null)
            {
                rescued = TryEjectAndPlace(state, slot.B1, depth - 1, visited, undoLog, rng);
            }

            if (rescued)
            {
                return true;
            }

            RollbackUndoLog(state, undoLog, mark);
            visited.Remove(slot.B0.Index);
            if (slot.B1 is not null) visited.Remove(slot.B1.Index);
        }

        return false;
    }

    private static void RollbackUndoLog(
        ScheduleState state,
        List<(BlockTask Task, bool PlacedBefore, int DayBefore, int HourBefore)> undoLog,
        int targetCount)
    {
        for (int i = undoLog.Count - 1; i >= targetCount; i--)
        {
            var (task, placedBefore, dayBefore, hourBefore) = undoLog[i];
            if (placedBefore)
                state.Place(task, dayBefore, hourBefore);
            else
                state.Unplace(task);
        }
        undoLog.RemoveRange(targetCount, undoLog.Count - targetCount);
    }

    private static void OptimizeWithSimulatedAnnealing(ScheduleState state, Random rng, int iterations)
    {
        int placedCount = 0;
        for (int i = 0; i < state.Tasks.Length; i++)
            if (state.Tasks[i].Placed) placedCount++;
        if (placedCount < 2) return;

        var placedTasks = new BlockTask[placedCount];
        int pi = 0;
        for (int i = 0; i < state.Tasks.Length; i++)
            if (state.Tasks[i].Placed) placedTasks[pi++] = state.Tasks[i];

        int currentPenalty = ComputePenalty(state, out _, out _, out _);
        int bestPenalty = currentPenalty;
        var bestCoords = new (bool Placed, int Day, int StartHour)[state.Tasks.Length];
        for (int i = 0; i < state.Tasks.Length; i++)
            bestCoords[i] = (state.Tasks[i].Placed, state.Tasks[i].Day, state.Tasks[i].StartHour);

        double temp = 80.0;
        const double cooling = 0.9985;

        for (int iter = 0; iter < iterations; iter++)
        {
            if (currentPenalty == 0) break;

            bool doSwap = rng.NextDouble() < 0.45;
            if (!doSwap)
            {
                var t = placedTasks[rng.Next(placedTasks.Length)];
                int oldD = t.Day;
                int oldH = t.StartHour;
                int newD = rng.Next(state.NumDays);
                int maxH = state.HoursPerDay - t.Length;
                if (maxH < 0) continue;
                int newH = rng.Next(maxH + 1);
                if (newD == oldD && newH == oldH) continue;

                int c = t.ClassIdx;
                int ti = t.TeacherIdx;
                int sid = t.SubjectId;

                int beforeLocal = ComputeClassDayPenalty(state, c, oldD, out _)
                    + (newD != oldD ? ComputeClassDayPenalty(state, c, newD, out _) : 0)
                    + ComputeSubjectDayPenalty(state, c, oldD, sid)
                    + (newD != oldD ? ComputeSubjectDayPenalty(state, c, newD, sid) : 0)
                    + ComputeTeacherPenalty(state, ti, out _);

                state.Unplace(t);
                if (!state.CanPlace(t, newD, newH))
                {
                    state.Place(t, oldD, oldH);
                    temp = Math.Max(0.4, temp * cooling);
                    continue;
                }

                state.Place(t, newD, newH);
                int afterLocal = ComputeClassDayPenalty(state, c, oldD, out _)
                    + (newD != oldD ? ComputeClassDayPenalty(state, c, newD, out _) : 0)
                    + ComputeSubjectDayPenalty(state, c, oldD, sid)
                    + (newD != oldD ? ComputeSubjectDayPenalty(state, c, newD, sid) : 0)
                    + ComputeTeacherPenalty(state, ti, out _);

                int delta = afterLocal - beforeLocal;
                if (delta <= 0 || rng.NextDouble() < Math.Exp(-delta / Math.Max(0.4, temp)))
                {
                    currentPenalty += delta;
                    if (currentPenalty < bestPenalty)
                    {
                        bestPenalty = currentPenalty;
                        for (int i = 0; i < state.Tasks.Length; i++)
                            bestCoords[i] = (state.Tasks[i].Placed, state.Tasks[i].Day, state.Tasks[i].StartHour);
                    }
                }
                else
                {
                    state.Unplace(t);
                    state.Place(t, oldD, oldH);
                }
            }
            else
            {
                var a = placedTasks[rng.Next(placedTasks.Length)];
                var b = placedTasks[rng.Next(placedTasks.Length)];
                if (ReferenceEquals(a, b) || a.Length != b.Length)
                {
                    temp = Math.Max(0.4, temp * cooling);
                    continue;
                }

                int d1 = a.Day, h1 = a.StartHour;
                int d2 = b.Day, h2 = b.StartHour;

                int beforeLocal = ComputeSwapLocalPenalty(state, a, d1, d2, b);

                state.Unplace(a);
                state.Unplace(b);

                if (state.CanPlace(a, d2, h2))
                {
                    state.Place(a, d2, h2);
                    if (state.CanPlace(b, d1, h1))
                    {
                        state.Place(b, d1, h1);
                        int afterLocal = ComputeSwapLocalPenalty(state, a, d1, d2, b);
                        int delta = afterLocal - beforeLocal;
                        if (delta <= 0 || rng.NextDouble() < Math.Exp(-delta / Math.Max(0.4, temp)))
                        {
                            currentPenalty += delta;
                            if (currentPenalty < bestPenalty)
                            {
                                bestPenalty = currentPenalty;
                                for (int i = 0; i < state.Tasks.Length; i++)
                                    bestCoords[i] = (state.Tasks[i].Placed, state.Tasks[i].Day, state.Tasks[i].StartHour);
                            }
                        }
                        else
                        {
                            state.Unplace(b);
                            state.Unplace(a);
                            state.Place(a, d1, h1);
                            state.Place(b, d2, h2);
                        }
                    }
                    else
                    {
                        state.Unplace(a);
                        state.Place(a, d1, h1);
                        state.Place(b, d2, h2);
                    }
                }
                else
                {
                    state.Place(a, d1, h1);
                    state.Place(b, d2, h2);
                }
            }

            temp = Math.Max(0.4, temp * cooling);
        }

        // Restore best SA snapshot
        foreach (var t in state.Tasks) state.Unplace(t);
        for (int i = 0; i < state.Tasks.Length; i++)
        {
            var (placed, d, h) = bestCoords[i];
            if (placed && d >= 0 && h >= 0 && state.CanPlace(state.Tasks[i], d, h))
            {
                state.Place(state.Tasks[i], d, h);
            }
        }
    }

    private static int ComputeSwapLocalPenalty(ScheduleState state, BlockTask a, int d1, int d2, BlockTask b)
    {
        int sum = 0;

        // Distinct (class, day) pairs from {(a.ClassIdx, d1), (a.ClassIdx, d2), (b.ClassIdx, d1), (b.ClassIdx, d2)}
        int c0 = a.ClassIdx, cd0 = d1;
        sum += ComputeClassDayPenalty(state, c0, cd0, out _);

        if (a.ClassIdx != c0 || d2 != cd0)
            sum += ComputeClassDayPenalty(state, a.ClassIdx, d2, out _);

        if ((b.ClassIdx != c0 || d1 != cd0) && (b.ClassIdx != a.ClassIdx || d1 != d2))
            sum += ComputeClassDayPenalty(state, b.ClassIdx, d1, out _);

        if (b.ClassIdx != a.ClassIdx && d2 != d1)
            sum += ComputeClassDayPenalty(state, b.ClassIdx, d2, out _);

        // Distinct (class, day, subject) triples
        int sc0 = a.ClassIdx, sd0 = d1, ss0 = a.SubjectId;
        int sc1 = a.ClassIdx, sd1 = d2, ss1 = a.SubjectId;
        int sc2 = b.ClassIdx, sd2 = d1, ss2 = b.SubjectId;
        int sc3 = b.ClassIdx, sd3 = d2, ss3 = b.SubjectId;

        sum += ComputeSubjectDayPenalty(state, sc0, sd0, ss0);
        if (sc1 != sc0 || sd1 != sd0 || ss1 != ss0)
            sum += ComputeSubjectDayPenalty(state, sc1, sd1, ss1);
        if ((sc2 != sc0 || sd2 != sd0 || ss2 != ss0) && (sc2 != sc1 || sd2 != sd1 || ss2 != ss1))
            sum += ComputeSubjectDayPenalty(state, sc2, sd2, ss2);
        if ((sc3 != sc0 || sd3 != sd0 || ss3 != ss0) && (sc3 != sc1 || sd3 != sd1 || ss3 != ss1) && (sc3 != sc2 || sd3 != sd2 || ss3 != ss2))
            sum += ComputeSubjectDayPenalty(state, sc3, sd3, ss3);

        // Distinct teachers
        sum += ComputeTeacherPenalty(state, a.TeacherIdx, out _);
        if (b.TeacherIdx != a.TeacherIdx)
            sum += ComputeTeacherPenalty(state, b.TeacherIdx, out _);

        return sum;
    }

    private static int ComputeSubjectDayPenalty(ScheduleState state, int c, int d, int subjId)
    {
        int cnt = state.ClassDaySubjectCount[c, d, subjId];
        return cnt > 1 ? (cnt - 1) * 180 : 0;
    }

    private static int ComputeClassDayPenalty(ScheduleState state, int c, int d, out int gaps)
    {
        int first = -1, last = -1, active = 0;
        for (int h = 0; h < state.HoursPerDay; h++)
        {
            if (state.ClassBusy[c, d, h])
            {
                if (first < 0) first = h;
                last = h;
                active++;
            }
        }
        if (active == 0)
        {
            gaps = 0;
            return 0;
        }
        gaps = (last - first + 1) - active;
        int pen = gaps * 50;
        if (!state.ClassBusy[c, d, 0]) pen += 25;
        return pen;
    }

    private static int ComputeTeacherPenalty(ScheduleState state, int t, out int teacherGaps)
    {
        int pen = 0;
        teacherGaps = 0;
        int activeDays = 0;
        for (int d = 0; d < state.NumDays; d++)
        {
            int first = -1, last = -1, active = 0;
            for (int h = 0; h < state.HoursPerDay; h++)
            {
                if (state.TeacherBusy[t, d, h])
                {
                    if (first < 0) first = h;
                    last = h;
                    active++;
                }
            }
            if (active == 0) continue;
            activeDays++;
            int gaps = (last - first + 1) - active;
            if (gaps > 0)
            {
                teacherGaps += gaps;
                pen += gaps * 30;
            }
            if (active > 4)
            {
                int over = active - 4;
                pen += 12 * over * over;
            }
        }

        if (state.TeacherDesiredMinEmptyDays[t] > 0)
        {
            int maxDesiredActive = Math.Max(1, state.NumDays - state.TeacherDesiredMinEmptyDays[t]);
            if (activeDays > maxDesiredActive)
            {
                pen += (activeDays - maxDesiredActive) * 400;
            }
        }
        return pen;
    }

    private static int ComputePenalty(ScheduleState state, out int teacherGaps, out int classGaps, out int sameDayViolations)
    {
        int penalty = 0;
        teacherGaps = 0;
        classGaps = 0;
        sameDayViolations = 0;

        // 1. Same-day subject repeat (+180 per extra block of same subject in same class & day)
        for (int c = 0; c < state.ClassCount; c++)
        {
            for (int d = 0; d < state.NumDays; d++)
            {
                for (int s = 0; s < state.SubjectCount; s++)
                {
                    int extra = state.ClassDaySubjectCount[c, d, s] - 1;
                    if (extra > 0)
                    {
                        sameDayViolations += extra;
                        penalty += extra * 180;
                    }
                }
            }
        }

        // 2. Class gaps (+50 per gap slot) & empty period 0 (+25 if class active that day)
        for (int c = 0; c < state.ClassCount; c++)
        {
            for (int d = 0; d < state.NumDays; d++)
            {
                penalty += ComputeClassDayPenalty(state, c, d, out int cg);
                classGaps += cg;
            }
        }

        // 3. Teacher gaps (+30 per idle gap), daily overload (+12 * extra^2 above 4 hours), & MinEmptyDays soft penalty
        for (int t = 0; t < state.TeacherCount; t++)
        {
            penalty += ComputeTeacherPenalty(state, t, out int tg);
            teacherGaps += tg;
        }

        return penalty;
    }

    public static bool TryAssignAndLockSlot(
        TimetableDataset ds,
        TimetableSolution sol,
        TimetableCourse course,
        int day,
        int hour,
        out string message)
    {
        if (day < 0 || day >= ds.NumDays || hour < 0 || hour >= ds.HoursPerDay)
        {
            message = "Geçersiz gün veya ders saati.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(course.ClassName) || string.IsNullOrWhiteSpace(course.TeacherId))
        {
            message = "Dersin şubesi veya öğretmeni eksik.";
            return false;
        }

        var teacher = ds.Teachers.FirstOrDefault(t => string.Equals(t.Id, course.TeacherId, StringComparison.OrdinalIgnoreCase));
        if (teacher is not null && teacher.ClosedSlots.Contains((day, hour)))
        {
            message = $"{teacher.Name} öğretmenin seçilen günü/saati kapalı.";
            return false;
        }

        var existingClassSlot = sol.Placements.FirstOrDefault(p =>
            string.Equals(p.ClassName, course.ClassName, StringComparison.OrdinalIgnoreCase) && p.Day == day && p.Hour == hour);
        if (existingClassSlot is not null)
        {
            message = $"{course.ClassName} şubesinde bu saatte zaten {existingClassSlot.SubjectName} dersi var.";
            return false;
        }

        var existingTeacherSlot = sol.Placements.FirstOrDefault(p =>
            string.Equals(p.TeacherId, course.TeacherId, StringComparison.OrdinalIgnoreCase) && p.Day == day && p.Hour == hour);
        if (existingTeacherSlot is not null)
        {
            var tName = teacher?.Name ?? course.TeacherId;
            message = $"{tName} öğretmeni bu saatte {existingTeacherSlot.ClassName} şubesinde derste.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(course.RoomName))
        {
            var existingRoomSlot = sol.Placements.FirstOrDefault(p =>
                string.Equals(p.RoomName, course.RoomName, StringComparison.OrdinalIgnoreCase) && p.Day == day && p.Hour == hour);
            if (existingRoomSlot is not null)
            {
                message = $"{course.RoomName} dersliği bu saatte dolu ({existingRoomSlot.ClassName}).";
                return false;
            }
        }

        var (bgHex, _) = TimetableCourse.ResolveSubjectColors(course.SubjectName, course.ColorHex);
        var placement = new TimetablePlacement(course.ClassName, course.SubjectName, course.TeacherId, day, hour)
        {
            RoomName = course.RoomName ?? string.Empty,
            Locked = true,
            BlockId = "manual_pin",
            ColorHex = bgHex
        };

        sol.Placements.Add(placement);
        course.PinnedSlots.Add((day, hour));
        message = $"{course.ClassName} • {course.SubjectName} dersi {DayNamesTr[day % DayNamesTr.Length]} {hour + 1}. saate sabitlendi.";
        return true;
    }

    public static bool TrySwapOrMoveSlot(
        TimetableDataset ds,
        TimetableSolution sol,
        string className,
        int day1,
        int hour1,
        int day2,
        int hour2,
        out string message)
    {
        if (day1 == day2 && hour1 == hour2)
        {
            message = "Aynı hücre seçildi.";
            return false;
        }
        if (day1 < 0 || day1 >= ds.NumDays || day2 < 0 || day2 >= ds.NumDays ||
            hour1 < 0 || hour1 >= ds.HoursPerDay || hour2 < 0 || hour2 >= ds.HoursPerDay)
        {
            message = "Geçersiz gün veya ders saati.";
            return false;
        }

        var p1 = sol.Placements.FirstOrDefault(p => string.Equals(p.ClassName, className, StringComparison.OrdinalIgnoreCase) && p.Day == day1 && p.Hour == hour1);
        var p2 = sol.Placements.FirstOrDefault(p => string.Equals(p.ClassName, className, StringComparison.OrdinalIgnoreCase) && p.Day == day2 && p.Hour == hour2);

        if (p1 is null && p2 is null)
        {
            message = "Her iki hücre de boş.";
            return false;
        }
        if ((p1 is not null && p1.Locked) || (p2 is not null && p2.Locked))
        {
            message = "Kilitli ders hücresi taşınamaz. Önce kilidi (🔒) açın.";
            return false;
        }

        var teacherMap = new Dictionary<string, TimetableTeacher>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in ds.Teachers)
            teacherMap.TryAdd(t.Id, t);

        bool CanMoveTo(TimetablePlacement item, int targetDay, int targetHour, TimetablePlacement? ignoringItem, out string err)
        {
            err = string.Empty;
            if (!teacherMap.TryGetValue(item.TeacherId, out var teacher)) return true;

            if (teacher.ClosedSlots.Contains((targetDay, targetHour)))
            {
                err = $"{teacher.Name} öğretmenin seçilen günü/saati kapalı.";
                return false;
            }

            bool teacherBusy = sol.Placements.Any(x =>
                !ReferenceEquals(x, item) &&
                !ReferenceEquals(x, ignoringItem) &&
                string.Equals(x.TeacherId, item.TeacherId, StringComparison.OrdinalIgnoreCase) &&
                x.Day == targetDay &&
                x.Hour == targetHour);
            if (teacherBusy)
            {
                err = $"{teacher.Name} öğretmeni hedef saatte başka bir sınıfta derste.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(item.RoomName))
            {
                bool roomBusy = sol.Placements.Any(x =>
                    !ReferenceEquals(x, item) &&
                    !ReferenceEquals(x, ignoringItem) &&
                    string.Equals(x.RoomName, item.RoomName, StringComparison.OrdinalIgnoreCase) &&
                    x.Day == targetDay &&
                    x.Hour == targetHour);
                if (roomBusy)
                {
                    err = $"{item.RoomName} dersliği hedef saatte dolu.";
                    return false;
                }
            }

            if (item.Day != targetDay)
            {
                int targetDayHours = sol.Placements.Count(x =>
                    !ReferenceEquals(x, item) &&
                    !ReferenceEquals(x, ignoringItem) &&
                    string.Equals(x.TeacherId, item.TeacherId, StringComparison.OrdinalIgnoreCase) &&
                    x.Day == targetDay);
                if (targetDayHours + 1 > Math.Max(1, teacher.MaxDailyHours))
                {
                    err = $"{teacher.Name} günlük maksimum ders limiti ({teacher.MaxDailyHours}) aşılıyor.";
                    return false;
                }
            }

            return true;
        }

        if (p1 is not null && !CanMoveTo(p1, day2, hour2, p2, out message)) return false;
        if (p2 is not null && !CanMoveTo(p2, day1, hour1, p1, out message)) return false;

        if (p1 is not null)
        {
            sol.Placements.Remove(p1);
            sol.Placements.Add(p1 with { Day = day2, Hour = hour2 });
        }
        if (p2 is not null)
        {
            sol.Placements.Remove(p2);
            sol.Placements.Add(p2 with { Day = day1, Hour = hour1 });
        }

        message = p1 is not null && p2 is not null
            ? $"{p1.SubjectName} ve {p2.SubjectName} yer değiştirildi."
            : "Ders slotu taşındı.";
        return true;
    }
}
