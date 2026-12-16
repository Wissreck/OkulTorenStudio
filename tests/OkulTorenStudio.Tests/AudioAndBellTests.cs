using System.IO.Compression;
using System.Text;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Tools;
using Xunit;

namespace OkulTorenStudio.Tests;

public class AudioAndBellTests
{
    private static readonly bool[] MonFri = { true, true, true, true, true, false, false };
    private static readonly bool[] MonThu = { true, true, true, true, false, false, false };
    private static readonly bool[] FriOnly = { false, false, false, false, true, false, false };
    private static readonly bool[] MonOnly = { true, false, false, false, false, false, false };
    private static readonly int[] ExpectedSilenceTicks = { 5, 4, 3, 2, 1, 0 };

    [Fact]
    public void BellScheduleEngine_10PeriodsAndWeekdayFilter_TriggerCorrectly()
    {
        using var scope = new TempDirectoryScope("okultoren_bell_");
        var tmpCfg = scope.Combine("bell.json");
        using var engine = new BellScheduleEngine(tmpCfg);
        var plan = BellPlan.CreateDefault(10);
        plan.Active = true;
        plan.ActiveWeekdays = MonFri;
        plan.Periods[0].EntryTime = "08:30";
        engine.SetPlan(plan, persist: false);

        string? triggered = null;
        engine.BellEventTriggered += ev => triggered = $"{ev.Title}:{(ev.Kind == BellKind.Exit ? "X" : "E")}";

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 8, 30, 0)));
        Assert.Equal("1. Ders:E", triggered);

        Assert.False(engine.CheckNow(new DateTime(2026, 12, 7, 8, 30, 30)));
        Assert.False(engine.CheckNow(new DateTime(2026, 12, 5, 8, 30, 0)));
    }

    [Fact]
    public void BellScheduleEngine_NormalizesTimes_SupportsTeacherBellProfilesAndNextBell()
    {
        Assert.True(BellTimeHelper.TryNormalizeHHmm("8:30", out var n1, out _));
        Assert.Equal("08:30", n1);
        Assert.True(BellTimeHelper.TryNormalizeHHmm("8.05", out var n2, out _));
        Assert.Equal("08:05", n2);
        Assert.False(BellTimeHelper.TryNormalizeHHmm("25:00", out _, out _));
        Assert.False(BellTimeHelper.TryNormalizeHHmm("08:3", out _, out _));

        using var scope = new TempDirectoryScope("okul_bell_");
        var cfgPath = scope.Combine("bell_schedule.json");
        using var engine = new BellScheduleEngine(cfgPath);

        var normal = new BellProfile
        {
            Id = "normal",
            Name = "Normal Gün",
            ActiveWeekdays = MonThu,
            UseTeacherBell = true,
            Periods = new List<BellPeriod>
            {
                new() { Number = 1, Title = "1. Ders", EntryTime = "8:30", TeacherEntryTime = "08:32", ExitTime = "9:10", Enabled = true }
            }
        };
        var friday = new BellProfile
        {
            Id = "cuma",
            Name = "Cuma",
            ActiveWeekdays = FriOnly,
            UseTeacherBell = false,
            Periods = new List<BellPeriod>
            {
                new() { Number = 1, Title = "1. Ders", EntryTime = "08:45", TeacherEntryTime = "08:47", ExitTime = "09:25", Enabled = true }
            }
        };

        var plan = new BellPlan
        {
            Active = true,
            AutoSwitchProfileByWeekday = true,
            ActiveProfileId = "normal",
            EntryAudioPath = "sounds/klasik_okul_zili.wav",
            TeacherAudioPath = "sounds/ogretmen_zili.wav",
            ExitAudioPath = "sounds/cikis_zili.wav",
            Profiles = new List<BellProfile> { normal, friday },
            SpecialBells = new List<ScheduledSpecialBell>
            {
                new()
                {
                    Id = "sp1",
                    Title = "İstiklal Marşı",
                    Time = "8.25",
                    ActiveWeekdays = MonOnly,
                    AudioPath = "sounds/toren_sinyali.wav",
                    Enabled = true
                }
            }
        };
        engine.SetPlan(plan, persist: true);

        var events = new List<BellTriggerEvent>();
        engine.BellEventTriggered += ev => events.Add(ev);

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 8, 25, 0)));
        Assert.Equal(BellKind.Special, events[^1].Kind);

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 8, 30, 0)));
        Assert.Equal(BellKind.StudentEntry, events[^1].Kind);

        var next = engine.GetNextBell(new DateTime(2026, 12, 7, 8, 31, 0));
        Assert.NotNull(next);
        Assert.Equal(BellKind.TeacherEntry, next!.Kind);
        Assert.Equal("08:32", next.TriggerAt.ToString("HH:mm"));

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 8, 32, 0)));
        Assert.Equal(BellKind.TeacherEntry, events[^1].Kind);
        Assert.False(engine.CheckNow(new DateTime(2026, 12, 7, 8, 32, 45)));

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 9, 10, 0)));
        Assert.Equal(BellKind.Exit, events[^1].Kind);

        Assert.False(engine.CheckNow(new DateTime(2026, 12, 11, 8, 30, 0)));
        Assert.True(engine.CheckNow(new DateTime(2026, 12, 11, 8, 45, 0)));
        Assert.Equal("Cuma", events[^1].ProfileName);

        using var reloaded = new BellScheduleEngine(cfgPath);
        Assert.Equal(2, reloaded.Plan.Profiles.Count);
        Assert.Single(reloaded.Plan.SpecialBells);
    }

    [Fact]
    public void BellScheduleEngine_SimultaneousBells_PrioritizesSpecialOverEntryTeacherAndExit()
    {
        using var scope = new TempDirectoryScope("okul_bell_prio_");
        using var engine = new BellScheduleEngine(scope.Combine("bell.json"));
        var plan = new BellPlan
        {
            Active = true,
            ActiveProfileId = "p",
            Profiles = new List<BellProfile>
            {
                new()
                {
                    Id = "p",
                    Name = "Standart",
                    ActiveWeekdays = MonFri,
                    UseTeacherBell = true,
                    Periods = new List<BellPeriod>
                    {
                        new() { Number = 1, Title = "1. Ders", EntryTime = "09:00", TeacherEntryTime = "09:00", ExitTime = "09:00", Enabled = true }
                    }
                }
            },
            SpecialBells = new List<ScheduledSpecialBell>
            {
                new() { Id = "sp", Title = "Özel Anons", Time = "09:00", ActiveWeekdays = MonFri, Enabled = true }
            }
        };
        engine.SetPlan(plan, persist: false);

        BellTriggerEvent? fired = null;
        engine.BellEventTriggered += ev => fired = ev;

        Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 9, 0, 0)));
        Assert.NotNull(fired);
        Assert.Equal(BellKind.Special, fired!.Kind);
    }

    [Fact]
    public void BellSoundSynthesizer_GeneratesValidWavFiles()
    {
        using var scope = new TempDirectoryScope("okul_wav_");
        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(scope.Path);
        Assert.Equal(4, sounds.Count);
        foreach (var s in sounds)
        {
            Assert.True(File.Exists(s.FilePath));
            Assert.StartsWith("sounds/", s.RelativePath);
            var bytes = File.ReadAllBytes(s.FilePath);
            Assert.True(bytes.Length > 1000);
            Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal("WAVE", Encoding.ASCII.GetString(bytes, 8, 4));
        }
    }

    [Fact]
    public void CeremonyRundown_PresetsAndClone_BuildStructuredCues()
    {
        var profile = new SchoolProfile { SchoolName = "Gazi Lisesi", PrincipalName = "Selim Kaya", PrincipalTitle = "Okul Müdürü" };
        var resmi = CeremonyRundown.CreatePreset("resmi_bayram", profile);
        var kasim = CeremonyRundown.CreatePreset("10_kasim", profile);
        var veli = CeremonyRundown.CreatePreset("veli_konferans", profile);

        Assert.True(resmi.Cues.Count >= 6);
        Assert.Contains(resmi.Cues, c => c.Type == CeremonyCueType.MomentOfSilenceAndAnthem && c.SilenceDurationSeconds == 60);
        Assert.Contains(resmi.Cues, c => c.Type == CeremonyCueType.SlideDeck && c.AutoShowKj && c.SpeakerOrKjTitle == "Selim Kaya");
        Assert.Contains(kasim.Cues, c => c.Type == CeremonyCueType.MomentOfSilenceAndAnthem && c.SilenceDurationSeconds == 120);
        Assert.True(veli.Cues.Count >= 3);

        var cloned = resmi.Clone(newIds: true);
        Assert.Equal(resmi.Cues.Count, cloned.Cues.Count);
        Assert.NotEqual(resmi.Cues[0].Id, cloned.Cues[0].Id);
        Assert.Equal(resmi.Cues[2].Slides.Count, cloned.Cues[2].Slides.Count);
        Assert.NotEqual(resmi.Cues[2].Slides[0].Id, cloned.Cues[2].Slides[0].Id);
    }

    [Fact]
    public void CeremonyPackageSerializer_SaveAndLoadTorenpak_BundlesMediaAndRejectsTraversal()
    {
        using var scope = new TempDirectoryScope("okul_pak_");
        var srcMediaDir = scope.Combine("src_media");
        var sessionsDir = scope.Combine("sessions");
        var pakPath = scope.Combine("CumhuriyetToreni.torenpak");
        var evilPakPath = scope.Combine("evil.torenpak");
        Directory.CreateDirectory(srcMediaDir);

        var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(srcMediaDir);
        var dummyVideo = Path.Combine(srcMediaDir, "okul_tanitim.mp4");
        File.WriteAllBytes(dummyVideo, new byte[] { 0x00, 0x00, 0x00, 0x20, 0x66, 0x74, 0x79, 0x70 });

        var rundown = CeremonyRundown.CreatePreset("bos");
        rundown.Title = "29 Ekim Paketi";
        rundown.DefaultAnthemPath = sounds[0].FilePath;
        rundown.Cues.Add(new CeremonyCue
        {
            Title = "Tören Videosu",
            Type = CeremonyCueType.Video,
            MediaPath = dummyVideo
        });

        Assert.True(CeremonyPackageSerializer.SavePackage(rundown, pakPath, out var err), err);
        Assert.True(File.Exists(pakPath));

        Assert.True(CeremonyPackageSerializer.LoadPackage(pakPath, out var loaded, out var workDir, out err, sessionsDir), err);
        Assert.Equal("29 Ekim Paketi", loaded.Title);
        Assert.Equal(2, loaded.Cues.Count);
        Assert.True(File.Exists(loaded.DefaultAnthemPath));
        Assert.True(File.Exists(loaded.Cues[1].MediaPath));
        Assert.StartsWith(Path.GetFullPath(workDir), Path.GetFullPath(loaded.Cues[1].MediaPath));

        using (var fs = new FileStream(evilPakPath, FileMode.Create))
        using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(za, "manifest.json", "{}");
            TestHelpers.WriteZipTextEntry(za, "media/../../outside.txt", "bad");
        }
        Assert.False(CeremonyPackageSerializer.LoadPackage(evilPakPath, out _, out _, out var secErr, sessionsDir));
        Assert.Contains("Güvenlik", secErr);
        Assert.False(File.Exists(scope.Combine("outside.txt")));
    }

    [Fact]
    public void AudioEngine_MomentOfSilence_CountdownTransitionsToAnthemAndCanCancel()
    {
        var playedFiles = new List<(string Path, string? Title)>();
        using var audio = new AudioEngine
        {
            AutoStartSilenceTimer = false,
            PlayFileOverride = (path, title, _, _) => playedFiles.Add((path, title))
        };

        const string silencePath = "fake_siren.wav";
        const string anthemPath = "fake_anthem.wav";

        int? startedSec = null;
        var ticks = new List<int>();
        bool? finishedLaunchingAnthem = null;

        audio.SilenceStarted += tot => startedSec = tot;
        audio.SilenceTick += (rem, _) => ticks.Add(rem);
        audio.SilenceFinished += launch => finishedLaunchingAnthem = launch;

        audio.StartMomentOfSilence(5, silencePath, anthemPath);
        Assert.True(audio.IsSilenceActive);
        Assert.Equal(5, startedSec);
        Assert.Equal(5, audio.SilenceRemainingSeconds);
        Assert.Single(playedFiles);
        Assert.Equal("Saygı Duruşu", playedFiles[0].Title);

        Assert.True(audio.AdvanceSilenceOneSecond());
        Assert.True(audio.AdvanceSilenceOneSecond());
        Assert.True(audio.AdvanceSilenceOneSecond());
        Assert.True(audio.AdvanceSilenceOneSecond());
        Assert.False(audio.AdvanceSilenceOneSecond());

        Assert.False(audio.IsSilenceActive);
        Assert.True(finishedLaunchingAnthem);
        Assert.Equal(ExpectedSilenceTicks, ticks);
        Assert.Equal(2, playedFiles.Count);
        Assert.Equal("İstiklal Marşı", playedFiles[1].Title);

        audio.StopAll();

        finishedLaunchingAnthem = null;
        audio.StartMomentOfSilence(10, null, anthemPath);
        Assert.True(audio.IsSilenceActive);
        audio.CancelMomentOfSilence();
        Assert.False(audio.IsSilenceActive);
        Assert.False(finishedLaunchingAnthem);
    }

    [Fact]
    public void MediaDownloadEngine_ArgsAndProgressParser_WorkWithJsRuntimeAnd1080pCap()
    {
        var req = new MediaDownloadRequest
        {
            Url = "https://www.youtube.com/watch?v=test123",
            OutputDir = "/tmp/okul_dl",
            Format = MediaDownloadFormat.Mp4Video,
            MaxHeight = 2160
        };

        var args = MediaDownloadEngine.BuildYtDlpArguments(req, "/usr/bin/ffmpeg", "deno", "/usr/bin/deno");
        Assert.Contains("--merge-output-format", args);
        Assert.Contains("mp4", args);
        Assert.Contains("--js-runtimes", args);
        Assert.Contains("deno:/usr/bin/deno", args);
        Assert.Contains("height<=1080", string.Join(' ', args));

        var noJsArgs = MediaDownloadEngine.BuildYtDlpArguments(req, "/usr/bin/ffmpeg");
        Assert.Contains("--extractor-args", noJsArgs);

        Assert.True(MediaDownloadEngine.ParseProgressLine("[download]  64.5% of   48.20MiB at    4.10MiB/s ETA 00:05", out var p1));
        Assert.True(p1.HasPercent);
        Assert.InRange(p1.Percent, 64.0, 65.0);
        Assert.Equal("4.10MiB/s", p1.Speed);
        Assert.Equal("00:05", p1.Eta);

        Assert.True(MediaDownloadEngine.ParseProgressLine("[Merger] Merging formats into \"/tmp/okul_dl/Ders.mp4\"", out var p2));
        Assert.Equal("/tmp/okul_dl/Ders.mp4", p2.DestinationFile);
    }

    [Fact]
    public void MediaDownloadEngine_ClipTrimSectionValidationAndArgs_Work()
    {
        Assert.True(MediaDownloadEngine.TryBuildDownloadSection("00:15", "01:30", out var s1, out _));
        Assert.Equal("*00:15-01:30", s1);

        Assert.True(MediaDownloadEngine.TryBuildDownloadSection("45", string.Empty, out var s2, out _));
        Assert.Equal("*00:45-inf", s2);

        Assert.False(MediaDownloadEngine.TryBuildDownloadSection("02:00", "01:00", out _, out _));
        Assert.False(MediaDownloadEngine.TryBuildDownloadSection("abc", "10", out _, out _));

        var req = new MediaDownloadRequest
        {
            Url = "https://example.com/v",
            Format = MediaDownloadFormat.Mp3Audio,
            ClipStartTime = "00:10",
            ClipEndTime = "00:35"
        };
        var args = MediaDownloadEngine.BuildYtDlpArguments(req, "/usr/bin/ffmpeg");
        int idx = args.IndexOf("--download-sections");
        Assert.True(idx >= 0);
        Assert.Equal("*00:10-00:35", args[idx + 1]);
        Assert.Contains("--force-keyframes-at-cuts", args);
    }

    [Fact]
    public void MediaDownloadEngine_RejectsFlagInjectionUrlsAndIncludesOptionTerminator()
    {
        Assert.False(MediaDownloadEngine.IsValidMediaUrl("--exec whoami"));
        Assert.False(MediaDownloadEngine.IsValidMediaUrl("file:///etc/passwd"));
        Assert.True(MediaDownloadEngine.IsValidMediaUrl("https://www.youtube.com/watch?v=dQw4w9WgXcQ"));

        var args = MediaDownloadEngine.BuildYtDlpArguments(new MediaDownloadRequest
        {
            Url = "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            OutputDir = string.Empty
        }, string.Empty, string.Empty, string.Empty);
        int sepIdx = args.IndexOf("--");
        Assert.True(sepIdx >= 0 && sepIdx == args.Count - 2);
    }
}
