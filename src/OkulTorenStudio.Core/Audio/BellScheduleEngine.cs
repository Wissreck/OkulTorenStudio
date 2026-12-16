using System.Globalization;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;

namespace OkulTorenStudio.Core.Audio;

public static class BellTimeHelper
{
    public static bool TryNormalizeHHmm(string? raw, out string normalized, out TimeSpan time)
    {
        normalized = string.Empty;
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        ReadOnlySpan<char> trimmed = raw.AsSpan().Trim();
        int sep = trimmed.IndexOfAny(':', '.');
        if (sep <= 0 || sep >= trimmed.Length - 1) return false;

        ReadOnlySpan<char> hPart = trimmed[..sep];
        ReadOnlySpan<char> mPart = trimmed[(sep + 1)..];
        if (hPart.Length is < 1 or > 2 || mPart.Length != 2) return false;

        if (!int.TryParse(hPart, NumberStyles.None, CultureInfo.InvariantCulture, out int hour) ||
            !int.TryParse(mPart, NumberStyles.None, CultureInfo.InvariantCulture, out int minute))
        {
            return false;
        }

        if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return false;

        time = new TimeSpan(hour, minute, 0);
        normalized = $"{hour:D2}:{minute:D2}";
        return true;
    }

    public static string AddMinutes(string hhmm, int deltaMinutes)
    {
        if (!TryNormalizeHHmm(hhmm, out _, out var ts))
            return hhmm ?? "08:30";

        int total = ((int)ts.TotalMinutes + deltaMinutes) % 1440;
        if (total < 0) total += 1440;
        return $"{total / 60:D2}:{total % 60:D2}";
    }
}

public enum BellKind
{
    StudentEntry = 0,
    TeacherEntry = 1,
    Exit = 2,
    Special = 3
}

public record BellTriggerEvent(
    string Title,
    BellKind Kind,
    string AudioPath,
    string ScheduledTime,
    string ProfileName);

public record NextBellInfo(
    string Title,
    BellKind Kind,
    string KindLabel,
    DateTime TriggerAt,
    TimeSpan Remaining,
    string ProfileName);

public class BellPeriod
{
    public int Number { get; set; }
    public string Title { get; set; } = "1. Ders";
    public string EntryTime { get; set; } = "08:30";
    public string TeacherEntryTime { get; set; } = string.Empty;
    public string ExitTime { get; set; } = "09:10";
    public bool Enabled { get; set; } = true;

    public BellPeriod Clone() => new()
    {
        Number = Number,
        Title = Title,
        EntryTime = EntryTime,
        TeacherEntryTime = TeacherEntryTime,
        ExitTime = ExitTime,
        Enabled = Enabled
    };
}

public class BellProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Normal Gün";
    public bool[] ActiveWeekdays { get; set; } = { true, true, true, true, true, false, false };
    public bool UseTeacherBell { get; set; } = false;
    public int TeacherBellOffsetMinutes { get; set; } = 2;
    public string FirstLessonStart { get; set; } = "08:30";
    public int LessonDurationMinutes { get; set; } = 40;
    public int BreakDurationMinutes { get; set; } = 10;
    public int LunchAfterPeriod { get; set; } = 4;
    public int LunchDurationMinutes { get; set; } = 45;
    public List<BellPeriod> Periods { get; set; } = new();

    public void GeneratePeriods(int count)
    {
        int clamped = Math.Clamp(count, 1, 16);
        int lessonMin = Math.Clamp(LessonDurationMinutes, 10, 120);
        int breakMin = Math.Clamp(BreakDurationMinutes, 1, 60);
        int lunchMin = Math.Clamp(LunchDurationMinutes, 10, 180);
        int teacherOff = Math.Clamp(TeacherBellOffsetMinutes, 1, 15);

        if (!BellTimeHelper.TryNormalizeHHmm(FirstLessonStart, out var normStart, out var start))
        {
            normStart = "08:30";
            start = new TimeSpan(8, 30, 0);
        }
        FirstLessonStart = normStart;

        Periods.Clear();
        for (int i = 1; i <= clamped; i++)
        {
            var entryStr = $"{start.Hours:D2}:{start.Minutes:D2}";
            var end = start.Add(TimeSpan.FromMinutes(lessonMin));
            if (end.Days > 0) end = new TimeSpan(end.Hours, end.Minutes, 0);
            var exitStr = $"{end.Hours:D2}:{end.Minutes:D2}";

            Periods.Add(new BellPeriod
            {
                Number = i,
                Title = $"{i}. Ders",
                EntryTime = entryStr,
                TeacherEntryTime = BellTimeHelper.AddMinutes(entryStr, teacherOff),
                ExitTime = exitStr,
                Enabled = true
            });

            int gap = (LunchAfterPeriod > 0 && i == LunchAfterPeriod) ? lunchMin : breakMin;
            start = end.Add(TimeSpan.FromMinutes(gap));
            if (start.Days > 0) start = new TimeSpan(start.Hours, start.Minutes, 0);
        }
    }

    public static BellProfile CreateNormalDay(int count = 8)
    {
        var p = new BellProfile
        {
            Id = "normal",
            Name = "Normal Gün",
            ActiveWeekdays = new[] { true, true, true, true, true, false, false },
            FirstLessonStart = "08:30",
            LessonDurationMinutes = 40,
            BreakDurationMinutes = 10,
            LunchAfterPeriod = 4,
            LunchDurationMinutes = 45
        };
        p.GeneratePeriods(count);
        return p;
    }

    public static BellProfile CreateFridaySchedule(int count = 8)
    {
        var p = new BellProfile
        {
            Id = "cuma",
            Name = "Cuma (Uzun Öğle Arası)",
            ActiveWeekdays = new[] { false, false, false, false, false, false, false },
            FirstLessonStart = "08:30",
            LessonDurationMinutes = 40,
            BreakDurationMinutes = 10,
            LunchAfterPeriod = 4,
            LunchDurationMinutes = 75
        };
        p.GeneratePeriods(count);
        return p;
    }

    public static BellProfile CreateExamDay(int count = 4)
    {
        var p = new BellProfile
        {
            Id = "sinav",
            Name = "Sınav Günü",
            ActiveWeekdays = new bool[7],
            FirstLessonStart = "09:00",
            LessonDurationMinutes = 45,
            BreakDurationMinutes = 20,
            LunchAfterPeriod = 2,
            LunchDurationMinutes = 50
        };
        p.GeneratePeriods(count);
        for (int i = 0; i < p.Periods.Count; i++)
        {
            p.Periods[i].Title = $"{i + 1}. Sınav Oturumu";
        }
        return p;
    }

    public static BellProfile CreateDoubleShift()
    {
        var p = new BellProfile
        {
            Id = "ikili",
            Name = "İkili Öğretim (Sabah + Öğle)",
            ActiveWeekdays = new bool[7],
            FirstLessonStart = "07:30",
            LessonDurationMinutes = 35,
            BreakDurationMinutes = 10,
            LunchAfterPeriod = 0,
            LunchDurationMinutes = 30
        };
        p.GeneratePeriods(6);
        foreach (var m in p.Periods) m.Title = $"Sabah {m.Number}. Ders";

        var afternoon = new TimeSpan(13, 0, 0);
        for (int i = 1; i <= 6; i++)
        {
            var entry = $"{afternoon.Hours:D2}:{afternoon.Minutes:D2}";
            var end = afternoon.Add(TimeSpan.FromMinutes(35));
            p.Periods.Add(new BellPeriod
            {
                Number = 6 + i,
                Title = $"Öğle {i}. Ders",
                EntryTime = entry,
                TeacherEntryTime = BellTimeHelper.AddMinutes(entry, p.TeacherBellOffsetMinutes),
                ExitTime = $"{end.Hours:D2}:{end.Minutes:D2}",
                Enabled = true
            });
            afternoon = end.Add(TimeSpan.FromMinutes(10));
        }
        return p;
    }
}

public class ScheduledSpecialBell
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Title { get; set; } = "İstiklal Marşı / Tören";
    public string Time { get; set; } = "08:25";
    public bool[] ActiveWeekdays { get; set; } = { true, false, false, false, false, false, false };
    public string AudioPath { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

public class BellPlan
{
    public bool Active { get; set; } = false;
    public int PeriodCount { get; set; } = 8;
    public bool[] ActiveWeekdays { get; set; } = { true, true, true, true, true, false, false }; // Mon..Sun
    public string EntryAudioPath { get; set; } = string.Empty;
    public string TeacherAudioPath { get; set; } = string.Empty;
    public string ExitAudioPath { get; set; } = string.Empty;
    public int VolumePercent { get; set; } = 90;
    public int MaxBellDurationSeconds { get; set; } = 20;
    public bool AutoSwitchProfileByWeekday { get; set; } = false;
    public string ActiveProfileId { get; set; } = string.Empty;
    public List<BellPeriod> Periods { get; set; } = new();
    public List<BellProfile> Profiles { get; set; } = new();
    public List<ScheduledSpecialBell> SpecialBells { get; set; } = new();

    public static BellPlan CreateDefault(int periodCount = 8)
    {
        var plan = new BellPlan { PeriodCount = Math.Clamp(periodCount, 1, 16) };
        var start = new TimeSpan(8, 30, 0);
        for (int i = 1; i <= plan.PeriodCount; i++)
        {
            var end = start.Add(TimeSpan.FromMinutes(40));
            var entryStr = start.ToString(@"hh\:mm");
            plan.Periods.Add(new BellPeriod
            {
                Number = i,
                Title = $"{i}. Ders",
                EntryTime = entryStr,
                TeacherEntryTime = BellTimeHelper.AddMinutes(entryStr, 2),
                ExitTime = end.ToString(@"hh\:mm"),
                Enabled = true
            });
            start = end.Add(TimeSpan.FromMinutes(i == 4 ? 45 : 10)); // Öğle arası 4. dersten sonra
        }
        return plan;
    }

    public void EnsureInitializedWithDefaults(string? dataDir = null)
    {
        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(dataDir);
        if (string.IsNullOrWhiteSpace(EntryAudioPath) && sounds.Count > 0)
            EntryAudioPath = sounds[0].RelativePath;
        if (string.IsNullOrWhiteSpace(TeacherAudioPath) && sounds.Count > 1)
            TeacherAudioPath = sounds[1].RelativePath;
        if (string.IsNullOrWhiteSpace(ExitAudioPath) && sounds.Count > 2)
            ExitAudioPath = sounds[2].RelativePath;

        if (VolumePercent <= 0) VolumePercent = 90;
        if (MaxBellDurationSeconds <= 0) MaxBellDurationSeconds = 20;

        if (Profiles.Count == 0)
        {
            var basePeriods = Periods.Count > 0
                ? Periods.Select(p =>
                {
                    var copy = p.Clone();
                    if (string.IsNullOrWhiteSpace(copy.TeacherEntryTime))
                        copy.TeacherEntryTime = BellTimeHelper.AddMinutes(copy.EntryTime, 2);
                    return copy;
                }).ToList()
                : CreateDefault(Math.Clamp(PeriodCount, 1, 16)).Periods;

            var days = ActiveWeekdays is { Length: 7 }
                ? (bool[])ActiveWeekdays.Clone()
                : new[] { true, true, true, true, true, false, false };

            Profiles.Add(new BellProfile
            {
                Id = "normal",
                Name = "Normal Gün",
                ActiveWeekdays = days,
                FirstLessonStart = basePeriods.FirstOrDefault()?.EntryTime ?? "08:30",
                Periods = basePeriods
            });
            Profiles.Add(BellProfile.CreateFridaySchedule(Math.Clamp(basePeriods.Count, 1, 16)));
            Profiles.Add(BellProfile.CreateExamDay(4));
            Profiles.Add(BellProfile.CreateDoubleShift());

            ActiveProfileId = "normal";
            AutoSwitchProfileByWeekday = true;
        }

        if (string.IsNullOrWhiteSpace(ActiveProfileId) || Profiles.All(p => p.Id != ActiveProfileId))
        {
            ActiveProfileId = Profiles[0].Id;
        }
    }
}

public class BellScheduleEngine : IDisposable
{
    private readonly string _configPath;
    private readonly System.Timers.Timer _timer;
    private readonly object _stateLock = new();
    private readonly HashSet<string> _triggeredKeys = new();
    private string _triggeredDate = string.Empty;
    private bool _disposed;

    public BellPlan Plan { get; private set; } = BellPlan.CreateDefault(8);
    public string LastError { get; private set; } = string.Empty;
    public event Action<BellTriggerEvent>? BellEventTriggered;

    public BellScheduleEngine() : this(null)
    {
    }

    public BellScheduleEngine(string? configPath)
    {
        _configPath = string.IsNullOrWhiteSpace(configPath)
            ? GetConfigPath()
            : Path.GetFullPath(configPath);
        LoadFromDisk();
        _timer = new System.Timers.Timer(1000);
        _timer.Elapsed += (_, _) => CheckNow(DateTime.Now);
    }

    public void StartMonitoring()
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            _timer.Start();
        }
    }

    public void SetPlan(BellPlan plan, bool persist = true)
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            Plan = plan;
            _triggeredKeys.Clear();
        }
        if (persist) SaveToDisk();
    }

    public BellProfile? ResolveProfileForDay(DateTime dt)
    {
        lock (_stateLock)
        {
            return ResolveProfileForDayLocked(dt);
        }
    }

    private BellProfile? ResolveProfileForDayLocked(DateTime dt)
    {
        if (Plan.Profiles.Count == 0) return null;

        int dayIdx = ((int)dt.DayOfWeek + 6) % 7;
        bool IsActiveOnDay(BellProfile p) =>
            dayIdx >= 0 && dayIdx < p.ActiveWeekdays.Length && p.ActiveWeekdays[dayIdx];

        var selected = Plan.Profiles.FirstOrDefault(p => p.Id == Plan.ActiveProfileId) ?? Plan.Profiles[0];

        if (!Plan.AutoSwitchProfileByWeekday)
        {
            return IsActiveOnDay(selected) ? selected : null;
        }

        if (IsActiveOnDay(selected)) return selected;
        return Plan.Profiles.FirstOrDefault(IsActiveOnDay);
    }

    private (List<BellPeriod> Periods, bool UseTeacherBell, string ProfileName) ResolveDayScheduleLocked(DateTime dayDate)
    {
        int dayIdx = ((int)dayDate.DayOfWeek + 6) % 7;
        if (Plan.Profiles.Count == 0)
        {
            bool dayActive = dayIdx >= 0 && dayIdx < Plan.ActiveWeekdays.Length && Plan.ActiveWeekdays[dayIdx];
            return (dayActive ? Plan.Periods : new List<BellPeriod>(), false, "Varsayılan");
        }

        var prof = ResolveProfileForDayLocked(dayDate);
        return (prof?.Periods ?? new List<BellPeriod>(), prof?.UseTeacherBell ?? false, prof?.Name ?? "Varsayılan");
    }

    private static int GetBellPriority(BellKind kind) => kind switch
    {
        BellKind.Special => 0,
        BellKind.StudentEntry => 1,
        BellKind.TeacherEntry => 2,
        BellKind.Exit => 3,
        _ => 4
    };

    public bool CheckNow(DateTime now)
    {
        BellTriggerEvent? toFire = null;
        int bestPriority = int.MaxValue;

        lock (_stateLock)
        {
            if (_disposed || !Plan.Active) return false;

            var dateStr = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            if (_triggeredDate != dateStr)
            {
                _triggeredDate = dateStr;
                _triggeredKeys.Clear();
            }

            int dayIdx = ((int)now.DayOfWeek + 6) % 7; // Mon=0 .. Sun=6
            var hhmm = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            var (periods, useTeacherBell, profileName) = ResolveDayScheduleLocked(now);

            void ConsiderCandidate(string key, string title, BellKind kind, string audioPath, string scheduledTime, string profName)
            {
                if (!_triggeredKeys.Add(key)) return;
                int prio = GetBellPriority(kind);
                if (toFire is null || prio < bestPriority)
                {
                    bestPriority = prio;
                    toFire = new BellTriggerEvent(title, kind, audioPath, scheduledTime, profName);
                }
            }

            foreach (var p in periods)
            {
                if (!p.Enabled) continue;

                if (BellTimeHelper.TryNormalizeHHmm(p.EntryTime, out var normEntry, out var tsE) &&
                    tsE.Hours == now.Hour && tsE.Minutes == now.Minute)
                {
                    ConsiderCandidate($"{dateStr}-{hhmm}-E-{p.Number}", p.Title, BellKind.StudentEntry, Plan.EntryAudioPath, normEntry, profileName);
                }

                if (useTeacherBell &&
                    BellTimeHelper.TryNormalizeHHmm(p.TeacherEntryTime, out var normTeacher, out var tsT) &&
                    tsT.Hours == now.Hour && tsT.Minutes == now.Minute)
                {
                    var audio = !string.IsNullOrWhiteSpace(Plan.TeacherAudioPath) ? Plan.TeacherAudioPath : Plan.EntryAudioPath;
                    ConsiderCandidate($"{dateStr}-{hhmm}-T-{p.Number}", p.Title, BellKind.TeacherEntry, audio, normTeacher, profileName);
                }

                if (BellTimeHelper.TryNormalizeHHmm(p.ExitTime, out var normExit, out var tsX) &&
                    tsX.Hours == now.Hour && tsX.Minutes == now.Minute)
                {
                    ConsiderCandidate($"{dateStr}-{hhmm}-X-{p.Number}", p.Title, BellKind.Exit, Plan.ExitAudioPath, normExit, profileName);
                }
            }

            foreach (var sb in Plan.SpecialBells)
            {
                if (!sb.Enabled) continue;
                if (dayIdx < 0 || dayIdx >= sb.ActiveWeekdays.Length || !sb.ActiveWeekdays[dayIdx]) continue;
                if (BellTimeHelper.TryNormalizeHHmm(sb.Time, out var normSb, out var tsS) &&
                    tsS.Hours == now.Hour && tsS.Minutes == now.Minute)
                {
                    ConsiderCandidate($"{dateStr}-{hhmm}-S-{sb.Id}", sb.Title, BellKind.Special, sb.AudioPath, normSb, "Özel Zil");
                }
            }
        }

        if (toFire is null) return false;

        BellEventTriggered?.Invoke(toFire);
        return true;
    }

    public NextBellInfo? GetNextBell(DateTime now)
    {
        lock (_stateLock)
        {
            if (_disposed || !Plan.Active) return null;

            var candidates = new List<NextBellInfo>();
            for (int offset = 0; offset <= 7; offset++)
            {
                var dayDate = now.Date.AddDays(offset);
                int dayIdx = ((int)dayDate.DayOfWeek + 6) % 7;
                candidates.Clear();

                var (periods, useTeacher, profileName) = ResolveDayScheduleLocked(dayDate);

                foreach (var p in periods)
                {
                    if (!p.Enabled) continue;

                    if (BellTimeHelper.TryNormalizeHHmm(p.EntryTime, out _, out var tsE))
                    {
                        var at = dayDate.Add(tsE);
                        if (at > now)
                            candidates.Add(new NextBellInfo(p.Title, BellKind.StudentEntry, "Öğrenci Giriş", at, at - now, profileName));
                    }

                    if (useTeacher && BellTimeHelper.TryNormalizeHHmm(p.TeacherEntryTime, out _, out var tsT))
                    {
                        var at = dayDate.Add(tsT);
                        if (at > now)
                            candidates.Add(new NextBellInfo(p.Title, BellKind.TeacherEntry, "Öğretmen Giriş", at, at - now, profileName));
                    }

                    if (BellTimeHelper.TryNormalizeHHmm(p.ExitTime, out _, out var tsX))
                    {
                        var at = dayDate.Add(tsX);
                        if (at > now)
                            candidates.Add(new NextBellInfo(p.Title, BellKind.Exit, "Çıkış / Teneffüs", at, at - now, profileName));
                    }
                }

                foreach (var sb in Plan.SpecialBells)
                {
                    if (!sb.Enabled) continue;
                    if (dayIdx < 0 || dayIdx >= sb.ActiveWeekdays.Length || !sb.ActiveWeekdays[dayIdx]) continue;
                    if (BellTimeHelper.TryNormalizeHHmm(sb.Time, out _, out var tsS))
                    {
                        var at = dayDate.Add(tsS);
                        if (at > now)
                            candidates.Add(new NextBellInfo(sb.Title, BellKind.Special, "Özel Zil / Marş", at, at - now, "Özel Zil"));
                    }
                }

                if (candidates.Count > 0)
                {
                    var earliest = candidates[0];
                    for (int i = 1; i < candidates.Count; i++)
                    {
                        if (candidates[i].TriggerAt < earliest.TriggerAt ||
                            (candidates[i].TriggerAt == earliest.TriggerAt &&
                             GetBellPriority(candidates[i].Kind) < GetBellPriority(earliest.Kind)))
                        {
                            earliest = candidates[i];
                        }
                    }
                    return earliest;
                }
            }

            return null;
        }
    }

    public static string GetConfigPath() => Path.Combine(ProjectSerializer.GetAppDataDirectory(), "bell_schedule.json");

    public void SaveToDisk()
    {
        lock (_stateLock)
        {
            try
            {
                AppStoragePaths.WriteJsonAtomic(_configPath, Plan);
                LastError = string.Empty;
            }
            catch (Exception ex)
            {
                LastError = "Zil planı kaydedilemedi: " + ex.Message;
            }
        }
    }

    public void LoadFromDisk()
    {
        lock (_stateLock)
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    var loaded = AppStoragePaths.ReadJsonOrDefault<BellPlan?>(_configPath, () => null);
                    if (loaded is not null && (loaded.Periods.Count > 0 || loaded.Profiles.Count > 0))
                    {
                        Plan = loaded;
                    }
                }
                LastError = string.Empty;
            }
            catch (Exception ex)
            {
                LastError = "Zil planı yüklenemedi: " + ex.Message;
            }
        }
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Stop();
            _timer.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}
