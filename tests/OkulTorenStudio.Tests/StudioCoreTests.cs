using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using OkulTorenStudio.Core.Audio;
using OkulTorenStudio.Core.Ceremony;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;
using OkulTorenStudio.Core.Petition;
using OkulTorenStudio.Core.Photo;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;
using OkulTorenStudio.Core.Tools;
using SkiaSharp;
using Xunit;

namespace OkulTorenStudio.Tests;

public class StudioCoreTests
{
    [Fact]
    public void ProjectSerializer_AtomicSaveAndReload_PreservesAllFields()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "nested", "TorenProjesi.toren");
            var proj = ProjectData.CreateBlank(PagePreset.Poster_A4_Portrait, "Okul Töreni");
            proj.Slides[0].SpeakerNotes = "Açılış konuşması";
            proj.Slides[0].Transition = SlideTransitionType.Fade;
            proj.Slides[0].Elements.Add(new CanvasElementData
            {
                Name = "Başlık",
                Type = ElementType.Text,
                Text = "Hoş Geldiniz",
                X = 100, Y = 120, Width = 600, Height = 120,
                Bold = true
            });

            Assert.True(ProjectSerializer.SaveProject(proj, path, out var err), err);
            Assert.True(File.Exists(path));

            Assert.True(ProjectSerializer.LoadProject(path, out var loaded, out err), err);
            Assert.Equal("Okul Töreni", loaded.ProjectTitle);
            Assert.Equal(PagePreset.Poster_A4_Portrait, loaded.PagePreset);
            Assert.Equal("Açılış konuşması", loaded.Slides[0].SpeakerNotes);
            Assert.Single(loaded.Slides[0].Elements);
            Assert.Equal("Hoş Geldiniz", loaded.Slides[0].Elements[0].Text);

            // In-place overwrite
            loaded.Slides[0].Elements[0].Text = "Güncellendi";
            Assert.True(ProjectSerializer.SaveProject(loaded, path, out err), err);
            Assert.True(ProjectSerializer.LoadProject(path, out var reloaded, out err), err);
            Assert.Equal("Güncellendi", reloaded.Slides[0].Elements[0].Text);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void PptxHandler_ExportAndImport_RoundTripsSlidesAndText()
    {
        var path = Path.Combine(Path.GetTempPath(), "okul_pptx_" + Guid.NewGuid().ToString("N")[..8] + ".pptx");
        try
        {
            var s1 = SlideData.CreateBlank("Kapak", PagePreset.Presentation_16_9);
            s1.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "OkulTorenStudio .NET", X = 120, Y = 200, Width = 900, Height = 140, Bold = true });
            var s2 = SlideData.CreateBlank("İçerik", PagePreset.Presentation_16_9);
            s2.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "İkinci Slayt", X = 120, Y = 180, Width = 700, Height = 120 });

            Assert.True(PptxHandler.ExportPptx(new[] { s1, s2 }, path, out var err), err);
            Assert.True(PptxHandler.ImportPptx(path, out var imported, out err), err);
            Assert.Equal(2, imported.Count);
            Assert.Contains(imported[0].Elements, e => e.Text.Contains("OkulTorenStudio .NET"));
            Assert.Contains(imported[1].Elements, e => e.Text.Contains("İkinci Slayt"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void SlideRenderer_ExportsPngAndMultiPagePdf()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_render_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var s = SlideData.CreateBlank("Sayfa 1");
            s.Background.Mode = BackgroundFillMode.LinearGradient;
            s.Background.PrimaryColor = "#1E3A8A";
            s.Background.SecondaryColor = "#2563EB";
            s.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "Merhaba Dünya", TextColor = "#FFFFFF", X = 100, Y = 100, Width = 800, Height = 150 });

            var pngPath = Path.Combine(dir, "slide.png");
            var pdfPath = Path.Combine(dir, "slides.pdf");
            Assert.True(SlideRenderer.ExportSlideToPng(s, pngPath, 640, 360));
            Assert.True(new FileInfo(pngPath).Length > 500);

            Assert.True(SlideRenderer.ExportSlidesToPdf(new[] { s }, pdfPath));
            Assert.True(new FileInfo(pdfPath).Length > 500);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ImageProcessor_AdjustmentsAndBackgroundRemoval_Work()
    {
        using var bmp = new SKBitmap(40, 40, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(SKColors.White);
            using var p = new SKPaint { Color = SKColors.Navy };
            c.DrawRect(10, 10, 20, 20, p);
        }

        using var outBmp = ImageProcessor.ApplyAdjustments(bmp, new PhotoAdjustments
        {
            RotationDegrees = 90,
            RemoveBackground = true,
            BgTolerance = 30
        });
        Assert.Equal(40, outBmp.Width);
        Assert.Equal(0, outBmp.GetPixel(0, 0).Alpha);     // Border removed
        Assert.Equal(255, outBmp.GetPixel(20, 20).Alpha); // Center preserved
    }

    [Fact]
    public void BellScheduleEngine_10PeriodsAndWeekdayFilter_TriggerCorrectly()
    {
        var tmpCfg = Path.Combine(Path.GetTempPath(), $"okultoren_bell_test_{Guid.NewGuid():N}.json");
        try
        {
            using var engine = new BellScheduleEngine(tmpCfg);
            var plan = BellPlan.CreateDefault(10);
            plan.Active = true;
            plan.ActiveWeekdays = new[] { true, true, true, true, true, false, false }; // Mon-Fri
            plan.Periods[0].EntryTime = "08:30";
            engine.SetPlan(plan, persist: false);

            string? triggered = null;
            engine.BellTriggered += (title, isEntry, _) => triggered = $"{title}:{(isEntry ? "E" : "X")}";

            // Monday 08:30 triggers
            Assert.True(engine.CheckNow(new DateTime(2026, 12, 7, 8, 30, 0)));
            Assert.Equal("1. Ders:E", triggered);

            // Duplicate same minute does not double-trigger
            Assert.False(engine.CheckNow(new DateTime(2026, 12, 7, 8, 30, 30)));

            // Saturday 08:30 does not trigger
            Assert.False(engine.CheckNow(new DateTime(2026, 12, 5, 8, 30, 0)));
        }
        finally
        {
            try { File.Delete(tmpCfg); } catch { }
        }
    }

    [Fact]
    public void TimetableSolver_ZeroConflictsAndRespectsClosedSlots()
    {
        var ds = TimetableDataset.CreateSample();
        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);
        Assert.True(sol.Placements.Count > 0);

        // No teacher conflict & no closed slot violation
        var teacherSlots = new HashSet<(string, int, int)>();
        var classSlots = new HashSet<(string, int, int)>();
        var teacherMap = ds.Teachers.ToDictionary(t => t.Id);
        foreach (var p in sol.Placements)
        {
            Assert.True(teacherSlots.Add((p.TeacherId, p.Day, p.Hour)));
            Assert.True(classSlots.Add((p.ClassName, p.Day, p.Hour)));
            Assert.DoesNotContain((p.Day, p.Hour), teacherMap[p.TeacherId].ClosedSlots);
        }
    }

    [Fact]
    public void PetitionTemplates_ExtractPlaceholdersAndRenderPdf()
    {
        var tpl = PetitionStore.CreateBuiltInTemplates()[0];
        var ph = tpl.ExtractPlaceholders();
        Assert.Contains("OKUL_ADI", ph);
        Assert.Contains("AD_SOYAD", ph);

        var rendered = tpl.Render(new Dictionary<string, string>
        {
            ["OKUL_ADI"] = "Atatürk Anadolu Lisesi",
            ["AD_SOYAD"] = "Ahmet Yılmaz"
        });
        Assert.Contains("Atatürk Anadolu Lisesi", rendered);
        Assert.Contains("Ahmet Yılmaz", rendered);

        var pdfPath = Path.Combine(Path.GetTempPath(), "okul_pet_" + Guid.NewGuid().ToString("N")[..8] + ".pdf");
        try
        {
            Assert.True(SlideRenderer.ExportA4TextDocumentToPdf(tpl.Name, "Resmi Belge", rendered, pdfPath));
            Assert.True(new FileInfo(pdfPath).Length > 400);
        }
        finally
        {
            if (File.Exists(pdfPath)) File.Delete(pdfPath);
        }
    }

    [Fact]
    public void ExamSeatingSolver_KelebekZeroAdjacentConflicts()
    {
        var (halls, students) = ExamSeatingSolver.CreateSample();
        var res = ExamSeatingSolver.Solve(halls, students, 42);
        Assert.True(res.Success);
        Assert.Equal(students.Count, res.Assignments.Count);
        Assert.Equal(0, res.AdjacentConflicts);
    }

    [Fact]
    public void DutyRosterSolver_RespectsClosedDaysAndFillsAllSlots()
    {
        var ds = DutyRosterDataset.CreateSample();
        var res = DutyRosterSolver.Solve(ds, 42);
        Assert.True(res.Success);
        Assert.Equal(20, res.FilledSlots);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "t1" && a.Day == 4);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "t4" && a.Day == 0);
    }

    [Fact]
    public void QrCodeEncoder_GeneratesValidVersionsSvgAndBitmap()
    {
        var qr1 = QrCodeEncoder.EncodeText("OKUL");
        Assert.True(qr1.IsValid);
        Assert.Equal(1, qr1.Version);
        Assert.Equal(21, qr1.Size);
        Assert.True(qr1.At(0, 0));
        Assert.True(qr1.At(3, 3));
        Assert.True(qr1.At(4 * qr1.Version + 9, 8));

        var qrUrl = QrCodeEncoder.EncodeText("https://github.com/Wissreck/OkulTorenStudio?lang=tr&okul=AnadoluLisesi");
        Assert.True(qrUrl.IsValid);
        Assert.True(qrUrl.Version >= 4);

        var svg = QrCodeEncoder.RenderToSvg(qrUrl);
        Assert.Contains("<svg", svg);
        Assert.Contains("<path", svg);

        using var bmp = QrCodeEncoder.RenderToBitmap(qrUrl, 256, 4, "#0F172A", "#FFFFFF", "Okul Web");
        Assert.Equal(256, bmp.Width);
        Assert.True(bmp.Height > 256);
    }

    [Fact]
    public void MediaDownloadEngine_ArgsAndProgressParser_WorkWithJsRuntimeAnd1080pCap()
    {
        var req = new MediaDownloadRequest
        {
            Url = "https://www.youtube.com/watch?v=test123",
            OutputDir = "/tmp/okul_dl",
            Format = MediaDownloadFormat.Mp4Video,
            MaxHeight = 2160 // capped at 1080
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
    public void QrCodeEncoder_SvgIsValidXml_AndWifiEscapingWorks()
    {
        var qr = QrCodeEncoder.EncodeText("https://www.meb.gov.tr/okul");
        Assert.True(qr.IsValid);

        var svg = QrCodeEncoder.RenderToSvg(qr, "#0F172A", "#FFFFFF");
        var doc = XDocument.Parse(svg);
        Assert.Equal("svg", doc.Root?.Name.LocalName);
        var pathEl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "path");
        Assert.NotNull(pathEl);
        Assert.False(string.IsNullOrWhiteSpace(pathEl!.Attribute("d")?.Value));

        var wifi = QrCodeEncoder.BuildWifiPayload("Okul;Ag:1", "Sifre\\123,!", "WPA", hidden: true);
        Assert.Equal(@"WIFI:T:WPA;S:Okul\;Ag\:1;P:Sifre\\123\,!;H:true;;", wifi);

        var openWifi = QrCodeEncoder.BuildWifiPayload("Misafir", "ignored", "nopass");
        Assert.Equal("WIFI:T:nopass;S:Misafir;;", openWifi);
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

        var dir = Path.Combine(Path.GetTempPath(), "okul_bell_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var cfgPath = Path.Combine(dir, "bell_schedule.json");
            using var engine = new BellScheduleEngine(cfgPath);

            var normal = new BellProfile
            {
                Id = "normal",
                Name = "Normal Gün",
                ActiveWeekdays = new[] { true, true, true, true, false, false, false },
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
                ActiveWeekdays = new[] { false, false, false, false, true, false, false },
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
                        ActiveWeekdays = new[] { true, false, false, false, false, false, false },
                        AudioPath = "sounds/toren_sinyali.wav",
                        Enabled = true
                    }
                }
            };
            engine.SetPlan(plan, persist: true);

            var events = new List<BellTriggerEvent>();
            engine.BellEventTriggered += ev => events.Add(ev);

            // Monday 2026-12-07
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

            // Friday 2026-12-11 auto-switches to Friday profile
            Assert.False(engine.CheckNow(new DateTime(2026, 12, 11, 8, 30, 0)));
            Assert.True(engine.CheckNow(new DateTime(2026, 12, 11, 8, 45, 0)));
            Assert.Equal("Cuma", events[^1].ProfileName);

            // Reload from disk preserves profiles & special bells
            using var reloaded = new BellScheduleEngine(cfgPath);
            Assert.Equal(2, reloaded.Plan.Profiles.Count);
            Assert.Single(reloaded.Plan.SpecialBells);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void BellSoundSynthesizer_GeneratesValidWavFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_wav_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(dir);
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
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SchoolProfileAndBackup_PortableRelativePathsAndZipRoundTrip()
    {
        var root = Path.Combine(Path.GetTempPath(), "okul_bak_" + Guid.NewGuid().ToString("N")[..8]);
        var srcDir = Path.Combine(root, "src");
        var dstDir = Path.Combine(root, "dst");
        var zipPath = Path.Combine(root, "backup.zip");
        var evilZipPath = Path.Combine(root, "evil.zip");
        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(dstDir);
        try
        {
            var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(srcDir);
            var rel = AppStoragePaths.ToPortablePath(sounds[0].FilePath, srcDir);
            Assert.Equal("sounds/klasik_okul_zili.wav", rel);

            var resolvedInDst = AppStoragePaths.ResolveStoredPath(rel, dstDir);
            Assert.Equal(Path.GetFullPath(Path.Combine(dstDir, "sounds", "klasik_okul_zili.wav")), resolvedInDst);

            var profile = new SchoolProfile
            {
                SchoolName = "Cumhuriyet Fen Lisesi",
                Province = "Ankara",
                District = "Çankaya",
                PrincipalName = "Kemal Aydın",
                AcademicYear = "2026-2027",
                Phone = "0312 111 22 33"
            };
            SchoolProfileStore.Save(profile, srcDir);
            var petitionMap = profile.BuildDefaultPetitionValues();
            Assert.Equal("Cumhuriyet Fen Lisesi", petitionMap["OKUL_ADI"]);
            Assert.Equal("Kemal Aydın", petitionMap["MUDUR_ADI"]);

            AppSettingsStore.Save(new AppSettings { ThemeIndex = 2, RoleFilter = "Auditorium" }, srcDir);

            Assert.True(SchoolProfileStore.ExportBackupZip(zipPath, srcDir, out var err), err);
            Assert.True(File.Exists(zipPath));

            Assert.True(SchoolProfileStore.ImportBackupZip(zipPath, dstDir, out err), err);
            var loadedProfile = SchoolProfileStore.Load(dstDir);
            var loadedSettings = AppSettingsStore.Load(dstDir);
            Assert.Equal("Cumhuriyet Fen Lisesi", loadedProfile.SchoolName);
            Assert.Equal(2, loadedSettings.ThemeIndex);
            Assert.Equal("Auditorium", loadedSettings.RoleFilter);
            Assert.True(File.Exists(resolvedInDst));

            // Path traversal rejection test
            using (var fs = new FileStream(evilZipPath, FileMode.Create))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var entry = za.CreateEntry("../escape.txt");
                using var sw = new StreamWriter(entry.Open());
                sw.Write("malicious");
            }
            Assert.False(SchoolProfileStore.ImportBackupZip(evilZipPath, dstDir, out var secErr));
            Assert.Contains("Güvenlik", secErr);
            Assert.False(File.Exists(Path.Combine(root, "escape.txt")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void SingleInstanceGuard_BlocksSecondInstanceAndReleasesOnDispose()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_lock_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            using (var g1 = SingleInstanceGuard.TryAcquire(dir))
            {
                Assert.True(g1.IsPrimaryInstance);
                using var g2 = SingleInstanceGuard.TryAcquire(dir);
                Assert.False(g2.IsPrimaryInstance);
            }

            using var g3 = SingleInstanceGuard.TryAcquire(dir);
            Assert.True(g3.IsPrimaryInstance);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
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
        var root = Path.Combine(Path.GetTempPath(), "okul_pak_" + Guid.NewGuid().ToString("N")[..8]);
        var srcMediaDir = Path.Combine(root, "src_media");
        var sessionsDir = Path.Combine(root, "sessions");
        var pakPath = Path.Combine(root, "CumhuriyetToreni.torenpak");
        var evilPakPath = Path.Combine(root, "evil.torenpak");
        Directory.CreateDirectory(srcMediaDir);

        try
        {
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

            // Path traversal rejection test
            using (var fs = new FileStream(evilPakPath, FileMode.Create))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var m = za.CreateEntry("manifest.json");
                using (var sw = new StreamWriter(m.Open())) sw.Write("{}");
                var evil = za.CreateEntry("media/../../outside.txt");
                using (var sw = new StreamWriter(evil.Open())) sw.Write("bad");
            }
            Assert.False(CeremonyPackageSerializer.LoadPackage(evilPakPath, out _, out _, out var secErr, sessionsDir));
            Assert.Contains("Güvenlik", secErr);
            Assert.False(File.Exists(Path.Combine(root, "outside.txt")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void AudioEngine_MomentOfSilence_CountdownTransitionsToAnthemAndCanCancel()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_sil_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var sounds = BellSoundSynthesizer.EnsureBuiltInSounds(dir);
            var anthemPath = sounds[0].FilePath;

            using var audio = new AudioEngine();
            int? startedSec = null;
            var ticks = new List<int>();
            bool? finishedLaunchingAnthem = null;

            audio.SilenceStarted += tot => startedSec = tot;
            audio.SilenceTick += (rem, _) => ticks.Add(rem);
            audio.SilenceFinished += launch => finishedLaunchingAnthem = launch;

            audio.StartMomentOfSilence(5, null, anthemPath);
            Assert.True(audio.IsSilenceActive);
            Assert.Equal(5, startedSec);
            Assert.Equal(5, audio.SilenceRemainingSeconds);

            Assert.True(audio.AdvanceSilenceOneSecond());
            Assert.True(audio.AdvanceSilenceOneSecond());
            Assert.True(audio.AdvanceSilenceOneSecond());
            Assert.True(audio.AdvanceSilenceOneSecond());
            Assert.False(audio.AdvanceSilenceOneSecond());

            Assert.False(audio.IsSilenceActive);
            Assert.True(finishedLaunchingAnthem);
            Assert.Equal(new[] { 5, 4, 3, 2, 1, 0 }, ticks);

            audio.StopAll();

            // Cancel path
            finishedLaunchingAnthem = null;
            audio.StartMomentOfSilence(10, null, anthemPath);
            Assert.True(audio.IsSilenceActive);
            audio.CancelMomentOfSilence();
            Assert.False(audio.IsSilenceActive);
            Assert.False(finishedLaunchingAnthem);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void StageRenderer_RendersLogoHoldSilenceAndLowerThirdToBitmap()
    {
        var profile = new SchoolProfile
        {
            SchoolName = "Atatürk Anadolu Lisesi",
            Motto = "Bilim ve Kültürle Geleceğe"
        };

        using var holdBmp = StageRenderer.RenderLogoHoldBitmap(profile, "29 EKİM TÖRENİ", "Hoş Geldiniz", 640, 360);
        Assert.Equal(640, holdBmp.Width);
        Assert.Equal(360, holdBmp.Height);

        using var silBmp = StageRenderer.RenderSilenceOrAnthemBitmap(profile, isAnthemPhase: false, 45, 60, 640, 360);
        Assert.Equal(640, silBmp.Width);

        using var antBmp = StageRenderer.RenderSilenceOrAnthemBitmap(profile, isAnthemPhase: true, 0, 60, 640, 360);
        Assert.Equal(640, antBmp.Width);

        using (var canvas = new SKCanvas(holdBmp))
        {
            StageRenderer.DrawLowerThirdOverlay(canvas, holdBmp.Width, holdBmp.Height, "Ahmet Yılmaz", "Okul Müdürü");
        }
        var png = ImageProcessor.EncodePng(holdBmp);
        Assert.True(png.Length > 2000);
    }

    [Fact]
    public void TabularImportHelper_ParsesCsvTsvAndXlsx_ForStudentsAndTeachers()
    {
        var csv = "Sınıf;No;Ad Soyad\n9-A;101;Zeynep Kaya\n102\tMehmet Demir\t10-B\n";
        var parsedRows = TabularImportHelper.ParseDelimitedText(csv);
        Assert.Equal(3, parsedRows.Count);
        Assert.True(TabularImportHelper.LooksLikeHeaderRow(parsedRows[0]));

        var studentsFromCsv = ExamSeatingSolver.ParseStudentsFromRows(parsedRows);
        Assert.Equal(2, studentsFromCsv.Count);
        Assert.Equal("9-A", studentsFromCsv[0].ClassName);
        Assert.Equal("Zeynep Kaya", studentsFromCsv[0].Name);
        Assert.Equal("10-B", studentsFromCsv[1].ClassName);
        Assert.Equal("102", studentsFromCsv[1].Number);

        var teacherRows = TabularImportHelper.ParseDelimitedText("Öğretmen;Branş;Günlük Maks\nAhmet Yılmaz;Matematik;6\nAyşe Demir;Türkçe;5");
        var teachers = OkulTorenStudio.Core.Timetable.TimetableDataset.ParseTeachersFromRows(teacherRows);
        Assert.Equal(2, teachers.Count);
        Assert.Equal("Matematik", teachers[0].Branch);
        Assert.Equal(5, teachers[1].MaxDailyHours);

        // Build a minimal real .xlsx ZIP testing sharedStrings, inlineStr, numeric <v>, and sparse r="C2"
        var xlsxPath = Path.Combine(Path.GetTempPath(), $"test_import_{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var fs = new FileStream(xlsxPath, FileMode.Create, FileAccess.Write))
            using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                static void WriteXml(System.IO.Compression.ZipArchive z, string entry, string content)
                {
                    var e = z.CreateEntry(entry);
                    using var sw = new StreamWriter(e.Open(), System.Text.Encoding.UTF8);
                    sw.Write(content);
                }

                WriteXml(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
                WriteXml(zip, "xl/sharedStrings.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                    "<si><t>Sınıf</t></si><si><t>No</t></si><si><t>Ad Soyad</t></si><si><t>11-A</t></si><si><t>Ali Öztürk</t></si></sst>");
                WriteXml(zip, "xl/worksheets/sheet1.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                    "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c></row>" +
                    "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>3</v></c><c r=\"C2\" t=\"inlineStr\"><is><t>Ali Öztürk</t></is></c></row>" +
                    "<row r=\"3\"><c r=\"A3\" t=\"inlineStr\"><is><t>12-A</t></is></c><c r=\"B3\"><v>305</v></c><c r=\"C3\" t=\"s\"><v>4</v></c></row>" +
                    "</sheetData></worksheet>");
            }

            var xlsxRows = TabularImportHelper.ReadRowsFromFile(xlsxPath);
            Assert.Equal(3, xlsxRows.Count);
            Assert.Equal(3, xlsxRows[1].Length); // Sparse C2 expands row to index 2
            Assert.Equal(string.Empty, xlsxRows[1][1]);
            Assert.Equal("Ali Öztürk", xlsxRows[1][2]);
            Assert.Equal("305", xlsxRows[2][1]);

            var parsedXlsxStudents = ExamSeatingSolver.ParseStudentsFromRows(xlsxRows);
            Assert.Equal(2, parsedXlsxStudents.Count);
            Assert.Equal("11-A", parsedXlsxStudents[0].ClassName);
            Assert.Equal(12, parsedXlsxStudents[1].GradeLevel);
        }
        finally
        {
            if (File.Exists(xlsxPath)) File.Delete(xlsxPath);
        }
    }

    [Fact]
    public void TimetableSolver_RoomConstraints_JsonSerialization_AndInteractiveSwap()
    {
        var ds = new OkulTorenStudio.Core.Timetable.TimetableDataset
        {
            Title = "Test Ders Programı",
            NumDays = 5,
            HoursPerDay = 4,
            Classes = new List<string> { "9-A", "9-B" },
            Rooms = new List<string> { "Fizik Lab" },
            Teachers = new List<OkulTorenStudio.Core.Timetable.TimetableTeacher>
            {
                new() { Id = "t1", Name = "Ahmet Hoca", Branch = "Fizik", ClosedSlots = { (0, 0) }, MaxDailyHours = 4 },
                new() { Id = "t2", Name = "Ayşe Hoca", Branch = "Kimya", MaxDailyHours = 4 }
            },
            Courses = new List<OkulTorenStudio.Core.Timetable.TimetableCourse>
            {
                new() { ClassName = "9-A", SubjectName = "Fizik", TeacherId = "t1", RoomName = "Fizik Lab", WeeklyHours = 2, BlockSize = 1 },
                new() { ClassName = "9-B", SubjectName = "Kimya", TeacherId = "t2", RoomName = "Fizik Lab", WeeklyHours = 2, BlockSize = 1 }
            }
        };

        var ttPath = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.ttproj");
        try
        {
            Assert.True(OkulTorenStudio.Core.Timetable.TimetableDataset.SaveToFile(ds, ttPath, out _));
            Assert.True(OkulTorenStudio.Core.Timetable.TimetableDataset.LoadFromFile(ttPath, out var loaded, out _));
            Assert.Contains((0, 0), loaded.Teachers[0].ClosedSlots);
            Assert.Contains("Fizik Lab", loaded.Rooms);

            var sol = OkulTorenStudio.Core.Timetable.TimetableSolver.Solve(loaded);
            Assert.True(sol.Success);

            // Same room cannot be occupied simultaneously at any (Day, Hour)
            var roomCollisions = sol.Placements
                .Where(p => !string.IsNullOrWhiteSpace(p.RoomName))
                .GroupBy(p => (p.RoomName, p.Day, p.Hour))
                .Any(g => g.Count() > 1);
            Assert.False(roomCollisions);

            var p9A = sol.Placements.First(p => p.ClassName == "9-A");
            // Moving t1 into closed slot (0,0) must fail
            Assert.False(OkulTorenStudio.Core.Timetable.TimetableSolver.TrySwapOrMoveSlot(
                loaded, sol, "9-A", p9A.Day, p9A.Hour, 0, 0, out _));

            // Find a slot in 9-A that does not collide with room or teacher and isn't (0,0)
            var validTarget = Enumerable.Range(0, loaded.NumDays)
                .SelectMany(d => Enumerable.Range(0, loaded.HoursPerDay).Select(h => (d, h)))
                .First(s => (s.d, s.h) != (0, 0)
                         && !sol.Placements.Any(p => p.Day == s.d && p.Hour == s.h));

            Assert.True(OkulTorenStudio.Core.Timetable.TimetableSolver.TrySwapOrMoveSlot(
                loaded, sol, "9-A", p9A.Day, p9A.Hour, validTarget.d, validTarget.h, out _));
            Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.Day == validTarget.d && p.Hour == validTarget.h);
        }
        finally
        {
            if (File.Exists(ttPath)) File.Delete(ttPath);
        }
    }

    [Fact]
    public void ExamSeatingSolver_BulkParseAndManualSeatSwap_WorkCorrectly()
    {
        var raw = "Sınıf\tNo\tAd Soyad\n9-A\t101\tAyşe Yılmaz\n102\tMehmet Demir\t10-B\n11-C;103;Zeynep Kaya";
        var students = ExamSeatingSolver.ParseStudentsFromBulkText(raw);
        Assert.Equal(3, students.Count);
        Assert.Equal("9-A", students[0].ClassName);
        Assert.Equal(10, students[1].GradeLevel);
        Assert.Equal("11-C", students[2].ClassName);

        var ds = ExamSeatingDataset.CreateSample();
        var res = ExamSeatingSolver.Solve(ds.Halls, ds.Students);
        Assert.True(res.Success);
        var hall = ds.Halls[0];
        var door = res.GetDoorList(hall);
        Assert.Equal(hall.Capacity, door.Count);
        Assert.Equal(1, door[0].SeatOrder);

        var firstBefore = door[0].Student.Number;
        var secondBefore = door[1].Student.Number;
        Assert.True(ExamSeatingSolver.TrySwapSeats(res, hall.Name, 0, 0, 0, 1, out _));

        var doorAfter = res.GetDoorList(hall);
        Assert.Equal(secondBefore, doorAfter[0].Student.Number);
        Assert.Equal(firstBefore, doorAfter[1].Student.Number);
    }

    [Fact]
    public void DutyRosterSolver_ManualSwap_EnforcesClosedDaysAndDoubleDuty()
    {
        var ds = DutyRosterDataset.CreateSample();
        var path = Path.Combine(Path.GetTempPath(), $"test_{Guid.NewGuid():N}.nobetproj");
        try
        {
            Assert.True(DutyRosterDataset.SaveToFile(ds, path, out _));
            Assert.True(DutyRosterDataset.LoadFromFile(path, out var loaded, out _));

            var res = DutyRosterSolver.Solve(loaded);
            Assert.True(res.Success);

            // Pick t1 (Ahmet Yılmaz, closed on Friday Day=4)
            var t1Assign = res.Assignments.First(a => a.TeacherId == "t1");
            Assert.NotEqual(4, t1Assign.Day);

            // Moving t1 to Friday (Day=4) must fail due to ClosedDays
            Assert.False(DutyRosterSolver.TrySwapOrMove(loaded, res, t1Assign.Day, t1Assign.Location, 4, loaded.Locations[0], out var closedErr));
            Assert.Contains("kapalı", closedErr, StringComparison.OrdinalIgnoreCase);

            // Find two teachers on different days where swapping neither violates ClosedDays nor double-duty-on-same-day
            var secondAssign = res.Assignments.FirstOrDefault(a =>
                a.Day != t1Assign.Day
                && !loaded.Teachers.First(t => t.Id == a.TeacherId).ClosedDays[t1Assign.Day % 7]
                && !loaded.Teachers.First(t => t.Id == t1Assign.TeacherId).ClosedDays[a.Day % 7]
                && !res.Assignments.Any(x => x.TeacherId == a.TeacherId && x.Day == t1Assign.Day)
                && !res.Assignments.Any(x => x.TeacherId == t1Assign.TeacherId && x.Day == a.Day));
            Assert.NotNull(secondAssign);

            Assert.True(DutyRosterSolver.TrySwapOrMove(loaded, res, t1Assign.Day, t1Assign.Location, secondAssign.Day, secondAssign.Location, out _));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void OfficialPdfAndDocxExporters_GenerateValidPdfAndOpenXmlDocx()
    {
        var bmp = new SKBitmap(4, 4);
        bmp.Erase(SKColors.Navy);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);

        var profile = new OkulTorenStudio.Core.Config.SchoolProfile
        {
            SchoolName = "Atatürk Anadolu Lisesi",
            Province = "Ankara",
            District = "Çankaya",
            PrincipalName = "Ahmet Yılmaz",
            PrincipalTitle = "Okul Müdürü",
            AcademicYear = "2026-2027",
            LogoBase64 = Convert.ToBase64String(data.ToArray())
        };

        var builtIns = PetitionStore.CreateBuiltInTemplates();
        Assert.True(builtIns.Count >= 10);
        var (hdr, body) = builtIns[0].RenderParts(profile.BuildDefaultPetitionValues());
        Assert.Contains("Atatürk Anadolu Lisesi", hdr);

        var dir = Path.Combine(Path.GetTempPath(), $"ot_phase3_exp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdf1 = Path.Combine(dir, "dilekce.pdf");
            var pdf2 = Path.Combine(dir, "ders.pdf");
            var pdf3 = Path.Combine(dir, "sinav.pdf");
            var pdf4 = Path.Combine(dir, "nobet.pdf");
            var docx1 = Path.Combine(dir, "dilekce.docx");
            var docx2 = Path.Combine(dir, "nobet.docx");

            var ttDs = OkulTorenStudio.Core.Timetable.TimetableDataset.CreateSample();
            var ttSol = OkulTorenStudio.Core.Timetable.TimetableSolver.Solve(ttDs);
            var exDs = ExamSeatingDataset.CreateSample();
            var exSol = ExamSeatingSolver.Solve(exDs.Halls, exDs.Students);
            var duDs = DutyRosterDataset.CreateSample();
            var duSol = DutyRosterSolver.Solve(duDs);

            Assert.True(OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, "İzin Dilekçesi", hdr, body, pdf1));
            Assert.True(OfficialDocumentPdfRenderer.ExportTimetablePdf(profile, ttDs, ttSol, "All", pdf2));
            Assert.True(OfficialDocumentPdfRenderer.ExportExamSeatingPdf(profile, exDs, exSol, pdf3));
            Assert.True(OfficialDocumentPdfRenderer.ExportDutyRosterPdf(profile, duDs, duSol, pdf4));

            foreach (var p in new[] { pdf1, pdf2, pdf3, pdf4 })
            {
                var bytes = File.ReadAllBytes(p);
                Assert.True(bytes.Length > 800);
                Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            }

            Assert.True(DocxExporter.ExportPetitionDocx(profile, "İzin Dilekçesi", hdr, body, docx1, out _));
            Assert.True(DocxExporter.ExportTabularDocumentDocx(
                profile,
                duDs.Title,
                duDs.EffectiveDate,
                new[]
                {
                    new DocxTableSection("Nöbet Çizelgesi", "Haftalık Dağılım", new[] { "Nöbet Yeri", "Pazartesi" },
                        new[] { (IReadOnlyList<string>)new[] { "Bahçe", "Ahmet Yılmaz\n(Matematik)" } })
                },
                landscape: true,
                docx2,
                out _));

            foreach (var dx in new[] { docx1, docx2 })
            {
                using var zip = System.IO.Compression.ZipFile.OpenRead(dx);
                var docEntry = zip.GetEntry("word/document.xml");
                Assert.NotNull(docEntry);
                using var s = docEntry!.Open();
                var xdoc = System.Xml.Linq.XDocument.Load(s);
                Assert.Equal("document", xdoc.Root?.Name.LocalName);
                var xmlText = xdoc.ToString();
                if (dx == docx2)
                {
                    Assert.Contains("ATATÜRK ANADOLU LİSESİ", xmlText);
                    Assert.Contains("(Matematik)", xmlText);
                    var ps = xdoc.Descendants().Where(el => el.Name.LocalName == "p" && el.Value.Contains("Matematik")).ToList();
                    Assert.Single(ps);
                }
                else
                {
                    Assert.Contains("Atatürk Anadolu Lisesi", xmlText);
                }
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SlideRenderer_RendersAllShapesUnderlineGradientAngleAndTable()
    {
        var slide = SlideData.CreateBlank("Test Şekiller", PagePreset.Presentation_16_9);
        slide.Background = new BackgroundStyle
        {
            Mode = BackgroundFillMode.LinearGradient,
            PrimaryColor = "#0F172A",
            SecondaryColor = "#1D4ED8",
            GradientAngle = 45
        };

        int idx = 0;
        foreach (var kind in Enum.GetValues<ShapeKind>())
        {
            int col = idx % 5;
            int row = idx / 5;
            slide.Elements.Add(new CanvasElementData
            {
                Name = kind.ToString(),
                Type = ElementType.Shape,
                ShapeKind = kind,
                X = 60 + col * 360,
                Y = 50 + row * 240,
                Width = 300,
                Height = 180,
                FillColor = "#F59E0B",
                StrokeColor = "#FFFFFF",
                StrokeWidth = 4,
                Text = kind.ToString(),
                FontSize = 24,
                TextColor = "#FFFFFF",
                TextAlignment = "Center",
                ZIndex = idx + 1
            });
            idx++;
        }

        slide.Elements.Add(new CanvasElementData
        {
            Name = "Altı Çizili Metin",
            Type = ElementType.Text,
            X = 80, Y = 560, Width = 800, Height = 120,
            Rotation = -5,
            Text = "Cumhuriyet Bayramı Kutlu Olsun",
            FontSize = 42, Bold = true, Underline = true, TextColor = "#FFFFFF", TextAlignment = "Center", ZIndex = 20
        });

        slide.Elements.Add(new CanvasElementData
        {
            Name = "Tablo",
            Type = ElementType.Table,
            X = 80, Y = 700, Width = 1760, Height = 300,
            FillColor = "#991B1B", StrokeColor = "#CBD5E1", StrokeWidth = 2,
            FontSize = 24, ZIndex = 21,
            TableCells = new List<List<string>>
            {
                new() { "Saat", "Etkinlik", "Görevli" },
                new() { "09:30", "Saygı Duruşu & İstiklal Marşı", "Tüm Okul" }
            }
        });

        using var bmp = SlideRenderer.RenderSlideToBitmap(slide, 960, 540);
        Assert.Equal(960, bmp.Width);
        Assert.Equal(540, bmp.Height);
        var png = ImageProcessor.EncodePng(bmp);
        Assert.True(png.Length > 5000);
    }

    [Fact]
    public void SlideTemplateLibrary_CreatesValidMebCeremonyDecks()
    {
        var profile = new SchoolProfile
        {
            SchoolName = "Cumhuriyet Anadolu Lisesi",
            PrincipalName = "Ayşe Kaya",
            PrincipalTitle = "Okul Müdürü",
            AcademicYear = "2026-2027"
        };

        var list = SlideTemplateLibrary.GetAvailableTemplates();
        Assert.True(list.Count >= 6);

        foreach (var tpl in list)
        {
            var wDeck = SlideTemplateLibrary.BuildTemplate(tpl.Id, PagePreset.Presentation_16_9, profile);
            Assert.NotEmpty(wDeck);
            Assert.Equal(1920, wDeck[0].Width);
            var trCompare = System.Globalization.CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
            Assert.Contains(wDeck[0].Elements, e => trCompare.IndexOf(e.Text ?? string.Empty, "Cumhuriyet Anadolu Lisesi", System.Globalization.CompareOptions.IgnoreCase) >= 0);

            var a4Deck = SlideTemplateLibrary.BuildTemplate(tpl.Id, PagePreset.Poster_A4_Portrait, profile);
            Assert.Equal(1240, a4Deck[0].Width);
            Assert.Equal(1754, a4Deck[0].Height);
        }
    }

    [Fact]
    public void PptxHandler_FullOfficePackage_RoundTripsNotesRotationShapesTablesAndMimeTypes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"office_pptx_{Guid.NewGuid():N}.pptx");
        try
        {
            using var jpgBmp = new SKBitmap(16, 16);
            jpgBmp.Erase(SKColors.Crimson);
            using var jpgImg = SKImage.FromBitmap(jpgBmp);
            using var jpgData = jpgImg.Encode(SKEncodedImageFormat.Jpeg, 90);

            var s = SlideData.CreateBlank("Tören Slaydı", PagePreset.Presentation_16_9);
            s.SpeakerNotes = "Saygı duruşu anonsu yapılacak.";
            s.Background = new BackgroundStyle { Mode = BackgroundFillMode.LinearGradient, PrimaryColor = "#1E3A8A", SecondaryColor = "#3B82F6", GradientAngle = 120 };
            s.Elements.Add(new CanvasElementData
            {
                Name = "Yıldız",
                Type = ElementType.Shape,
                ShapeKind = ShapeKind.Star,
                X = 120, Y = 100, Width = 240, Height = 240, Rotation = 22.5,
                FillColor = "#F59E0B", StrokeColor = "#FFFFFF", StrokeWidth = 4,
                Text = "100. Yıl", FontSize = 32, Bold = true, Italic = true, Underline = true, TextAlignment = "Center", ZIndex = 1
            });
            s.Elements.Add(new CanvasElementData
            {
                Name = "Tablo",
                Type = ElementType.Table,
                X = 420, Y = 120, Width = 900, Height = 360,
                FillColor = "#0F172A", StrokeColor = "#CBD5E1", StrokeWidth = 2,
                ZIndex = 2,
                TableCells = new List<List<string>>
                {
                    new() { "Sıra", "Konu" },
                    new() { "1", "Açılış Konuşması" }
                }
            });
            s.Elements.Add(new CanvasElementData
            {
                Name = "Foto JPEG",
                Type = ElementType.Image,
                X = 1400, Y = 120, Width = 320, Height = 320,
                ImageBase64 = Convert.ToBase64String(jpgData.ToArray()),
                ZIndex = 3
            });

            Assert.True(PptxHandler.ExportPptx(new[] { s }, path, out var err), err);

            using (var zip = ZipFile.OpenRead(path))
            {
                Assert.NotNull(zip.GetEntry("ppt/theme/theme1.xml"));
                Assert.NotNull(zip.GetEntry("ppt/slideMasters/slideMaster1.xml"));
                Assert.NotNull(zip.GetEntry("ppt/slideLayouts/slideLayout1.xml"));
                Assert.NotNull(zip.GetEntry("ppt/notesSlides/notesSlide1.xml"));
                Assert.NotNull(zip.GetEntry("ppt/media/image1.jpg"));
            }

            Assert.True(PptxHandler.ImportPptx(path, out var imported, out err), err);
            Assert.Single(imported);
            var rs = imported[0];
            Assert.Equal("Saygı duruşu anonsu yapılacak.", rs.SpeakerNotes);
            Assert.Equal(BackgroundFillMode.LinearGradient, rs.Background.Mode);

            var star = Assert.Single(rs.Elements, e => e.ShapeKind == ShapeKind.Star);
            Assert.InRange(star.Rotation, 22.0, 23.0);
            Assert.True(star.Italic);
            Assert.True(star.Underline);
            Assert.Equal("Center", star.TextAlignment);

            var tbl = Assert.Single(rs.Elements, e => e.Type == ElementType.Table);
            Assert.Equal(2, tbl.TableCells.Count);
            Assert.Equal("Açılış Konuşması", tbl.TableCells[1][1]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ImageProcessor_CropCustomBgKeyPreviewScaleAndCheckerboard_Work()
    {
        using var bmp = new SKBitmap(200, 100, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(bmp))
        {
            c.Clear(new SKColor(0x00, 0xAA, 0x44));
            using var p = new SKPaint { Color = SKColors.Red };
            c.DrawRect(40, 20, 120, 60, p);
        }

        using var preview = ImageProcessor.CreatePreviewCopy(bmp, 100);
        Assert.Equal(100, preview.Width);
        Assert.Equal(50, preview.Height);

        using var outBmp = ImageProcessor.ApplyAdjustments(bmp, new PhotoAdjustments
        {
            CropLeft = 0.1,
            CropTop = 0.1,
            CropRight = 0.9,
            CropBottom = 0.9,
            RemoveBackground = true,
            CustomBgKeyColorHex = "#00AA44",
            BgTolerance = 25
        });

        Assert.Equal(160, outBmp.Width);
        Assert.Equal(80, outBmp.Height);
        Assert.Equal(0, outBmp.GetPixel(0, 0).Alpha);
        Assert.Equal(255, outBmp.GetPixel(outBmp.Width / 2, outBmp.Height / 2).Alpha);

        using var checker = ImageProcessor.RenderWithCheckerboard(outBmp, 10);
        Assert.Equal(255, checker.GetPixel(0, 0).Alpha);
        Assert.NotEqual(checker.GetPixel(0, 0), checker.GetPixel(12, 0));
    }

    [Fact]
    public void MediaDownloadEngine_ClipTrimSectionValidationAndArgs_Work()
    {
        Assert.True(MediaDownloadEngine.TryBuildDownloadSection("00:15", "01:30", out var s1, out _));
        Assert.Equal("*00:15-01:30", s1);

        Assert.True(MediaDownloadEngine.TryBuildDownloadSection("45", "", out var s2, out _));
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
    public void QrCodeEncoder_CenterLogo_RendersToBitmapAndSvg()
    {
        var qr = QrCodeEncoder.EncodeText("https://www.meb.gov.tr");
        Assert.True(qr.IsValid);

        using var logoBmp = new SKBitmap(24, 24);
        logoBmp.Erase(SKColors.Crimson);
        var logoBytes = ImageProcessor.EncodePng(logoBmp);
        var logoB64 = Convert.ToBase64String(logoBytes);

        using var outBmp = QrCodeEncoder.RenderToBitmap(qr, 400, 4, "#0F172A", "#FFFFFF", "Okul Web", logoBytes, 0.20);
        var centerPx = outBmp.GetPixel(200, 200);
        Assert.Equal(SKColors.Crimson.Red, centerPx.Red);

        var svg = QrCodeEncoder.RenderToSvg(qr, "#0F172A", "#FFFFFF", 4, logoB64, 0.20);
        Assert.Contains("<rect", svg);
        Assert.Contains("data:image/png;base64,", svg);
    }

    [Fact]
    public void TimetableSolver_HybridEngine_Solves40HourMebMiddleAndHighSchoolWithLocking()
    {
        foreach (var ds in new[] { TimetableDataset.CreateMebMiddleSchoolSample(), TimetableDataset.CreateMebHighSchoolSample() })
        {
            var sol = TimetableSolver.Solve(ds, 42);
            Assert.True(sol.Success, $"{ds.Title}: {sol.Message}");
            Assert.Equal(160, sol.PlacedHours);
            Assert.Equal(160, sol.TotalRequestedHours);
            Assert.InRange(sol.SoftScore, 60, 100);
            Assert.Empty(sol.UnplacedCourses);

            var teacherSlots = new HashSet<(string, int, int)>();
            var classSlots = new HashSet<(string, int, int)>();
            var roomSlots = new HashSet<(string, int, int)>();
            var tMap = ds.Teachers.ToDictionary(t => t.Id);

            foreach (var p in sol.Placements)
            {
                Assert.True(teacherSlots.Add((p.TeacherId, p.Day, p.Hour)));
                Assert.True(classSlots.Add((p.ClassName, p.Day, p.Hour)));
                if (!string.IsNullOrWhiteSpace(p.RoomName))
                    Assert.True(roomSlots.Add((p.RoomName, p.Day, p.Hour)));
                Assert.DoesNotContain((p.Day, p.Hour), tMap[p.TeacherId].ClosedSlots);
            }
        }

        var middle = TimetableDataset.CreateMebMiddleSchoolSample();
        var baseSol = TimetableSolver.Solve(middle, 99);
        var lockedTarget = baseSol.Placements[0] with { Locked = true };

        var lockedSol = TimetableSolver.Solve(middle, 123, new[] { lockedTarget });
        Assert.True(lockedSol.Success, lockedSol.Message);
        Assert.Contains(lockedSol.Placements, p =>
            p.Locked
            && p.ClassName == lockedTarget.ClassName
            && p.SubjectName == lockedTarget.SubjectName
            && p.TeacherId == lockedTarget.TeacherId
            && p.Day == lockedTarget.Day
            && p.Hour == lockedTarget.Hour);

        int otherHour = (lockedTarget.Hour + 1) % middle.HoursPerDay;
        Assert.False(TimetableSolver.TrySwapOrMoveSlot(middle, lockedSol, lockedTarget.ClassName, lockedTarget.Day, lockedTarget.Hour, lockedTarget.Day, otherHour, out var lockMsg));
        Assert.Contains("Kilitli", lockMsg);
    }

    [Fact]
    public void PetitionModelsAndRenderer_StructuredA4PreviewAndDocxExport_WorkCorrectly()
    {
        var profile = new SchoolProfile
        {
            SchoolName = "Atatürk Anadolu Lisesi",
            Province = "Ankara",
            District = "Çankaya",
            PrincipalName = "Ahmet Yılmaz",
            PrincipalTitle = "Okul Müdürü",
            Phone = "0312 111 22 33",
            Address = "Atatürk Bulvarı No: 1"
        };

        var tpl = PetitionStore.CreateBuiltInTemplates()[0];
        var vals = profile.BuildDefaultPetitionValues();
        vals["AD_SOYAD"] = "Mehmet Demir";
        vals["BRANS"] = "Fizik";
        vals["MAZERET_SEBEBI"] = "Ailevi mazeret";
        vals["BASLANGIC_TARIHI"] = "09.12.2026";
        vals["BITIS_TARIHI"] = "11.12.2026";
        vals["GUN_SAYISI"] = "3";
        vals["TC_NO"] = "12345678901";

        var doc = tpl.RenderStructured(vals);
        Assert.Contains("Atatürk Anadolu Lisesi", doc.InstitutionHeader);
        Assert.Equal("Mazeret İzni Talebi", doc.SubjectLine);
        Assert.Equal("Mehmet Demir", doc.SignerName);
        Assert.Contains("12345678901", doc.FooterLeftText);

        using var a4Bmp = OfficialDocumentPdfRenderer.RenderPetitionA4PreviewBitmap(profile, doc, showLogo: true, width: 794);
        Assert.Equal(794, a4Bmp.Width);
        Assert.InRange(a4Bmp.Height, 1120, 1126);

        var dir = Path.Combine(Path.GetTempPath(), $"ot_v27_pet_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "resmi.pdf");
            var docxPath = Path.Combine(dir, "resmi.docx");
            Assert.True(OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, doc, pdfPath, showLogo: true));
            Assert.True(DocxExporter.ExportStructuredPetitionDocx(profile, doc, docxPath, out var err), err);

            using var zip = ZipFile.OpenRead(docxPath);
            using var sr = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
            var xml = sr.ReadToEnd();
            Assert.Contains("ATATÜRK ANADOLU LİSESİ MÜDÜRLÜĞÜNE", xml);
            Assert.Contains("Mehmet Demir", xml);
            Assert.Contains("12345678901", xml);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SlideRenderer_DropShadowAndThumbnail_RenderValidBitmaps()
    {
        var slide = SlideData.CreateBlank("Gölge Test", PagePreset.Presentation_16_9);
        slide.Background = new BackgroundStyle { Mode = BackgroundFillMode.LinearGradient, PrimaryColor = "#FFFFFF", SecondaryColor = "#E2E8F0" };

        var el = new CanvasElementData
        {
            Name = "Kart",
            Type = ElementType.Shape,
            ShapeKind = ShapeKind.RoundedRect,
            X = 240,
            Y = 180,
            Width = 800,
            Height = 360,
            FillColor = "#1D4ED8",
            ShadowEnabled = true,
            ShadowBlur = 16,
            ShadowOffsetY = 8,
            LineHeight = 1.45,
            LetterSpacing = 1.5,
            Text = "Cumhuriyet Bayramı\nTören Programı",
            FontSize = 44,
            Bold = true,
            TextColor = "#FFFFFF",
            TextAlignment = "Center"
        };

        var cloned = el.Clone();
        Assert.True(cloned.ShadowEnabled);
        Assert.Equal(1.45, cloned.LineHeight);
        Assert.Equal(1.5, cloned.LetterSpacing);

        slide.Elements.Add(cloned);
        using var full = SlideRenderer.RenderSlideToBitmap(slide, 960, 540);
        using var thumb = SlideRenderer.RenderThumbnail(slide, 220);

        Assert.Equal(960, full.Width);
        Assert.Equal(540, full.Height);
        Assert.Equal(220, thumb.Width);
        Assert.Equal(124, thumb.Height);
        Assert.NotEqual(full.GetPixel(0, 0), full.GetPixel(full.Width / 2, full.Height / 2));
    }

    [Fact]
    public void OfficialDocumentPdfRenderer_LivePreviewBitmaps_RenderForTimetableExamAndDuty()
    {
        var profile = new SchoolProfile { SchoolName = "Örnek Anadolu Lisesi", Province = "İzmir", PrincipalName = "Selim Kaya" };
        var ttDs = TimetableDataset.CreateMebMiddleSchoolSample();
        var ttSol = TimetableSolver.Solve(ttDs, 42);
        using var ttBmp = OfficialDocumentPdfRenderer.RenderTimetablePreviewBitmap(profile, ttDs, ttSol, "All", 0, 842);
        Assert.Equal(842, ttBmp.Width);
        Assert.True(ttBmp.Width > ttBmp.Height);

        var exDs = ExamSeatingDataset.CreateSample();
        var exSol = ExamSeatingSolver.Solve(exDs.Halls, exDs.Students);
        using var exGridBmp = OfficialDocumentPdfRenderer.RenderExamHallPreviewBitmap(profile, exDs, exSol, 0, doorListMode: false, width: 842);
        using var exDoorBmp = OfficialDocumentPdfRenderer.RenderExamHallPreviewBitmap(profile, exDs, exSol, 0, doorListMode: true, width: 595);
        Assert.True(exGridBmp.Width > exGridBmp.Height);
        Assert.True(exDoorBmp.Height > exDoorBmp.Width);

        var duDs = DutyRosterDataset.CreateSample();
        var duSol = DutyRosterSolver.Solve(duDs);
        using var duBmp = OfficialDocumentPdfRenderer.RenderDutyRosterPreviewBitmap(profile, duDs, duSol, 842);
        Assert.Equal(842, duBmp.Width);
        Assert.True(duBmp.Width > duBmp.Height);
    }

    [Fact]
    public void TabularImportHelper_DecodesWindows1254TurkishAnsiCsv()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"okultoren_cp1254_{Guid.NewGuid():N}.csv");
        try
        {
            // "9-A;101;Çağrı Şahin İğde\r\n" encoded in Windows-1254: Ç=0xC7, ğ=0xF0, ı=0xFD, Ş=0xDE, İ=0xDD
            byte[] raw =
            {
                (byte)'9', (byte)'-', (byte)'A', (byte)';',
                (byte)'1', (byte)'0', (byte)'1', (byte)';',
                0xC7, (byte)'a', 0xF0, (byte)'r', 0xFD, (byte)' ',
                0xDE, (byte)'a', (byte)'h', (byte)'i', (byte)'n', (byte)' ',
                0xDD, 0xF0, (byte)'d', (byte)'e', (byte)'\r', (byte)'\n'
            };
            File.WriteAllBytes(tmp, raw);

            var rows = TabularImportHelper.ReadRowsFromFile(tmp);
            Assert.Single(rows);
            Assert.Equal("9-A", rows[0][0]);
            Assert.Equal("101", rows[0][1]);
            Assert.Equal("Çağrı Şahin İğde", rows[0][2]);
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    [Fact]
    public void DutyRosterSolver_RespectsExemptTeachersAndNullClosedDays()
    {
        var ds = new DutyRosterDataset
        {
            NumDays = 2,
            Locations = new List<string> { "Bahçe" },
            Teachers = new List<DutyTeacherSpec>
            {
                new() { Id = "exempt", Name = "Muaf Öğretmen", WeeklyDuties = 0, ClosedDays = null! },
                new() { Id = "active", Name = "Görevli Öğretmen", WeeklyDuties = 2, ClosedDays = new bool[7] }
            }
        };

        var res = DutyRosterSolver.Solve(ds);
        Assert.True(res.Success);
        Assert.Equal(2, res.Assignments.Count);
        Assert.DoesNotContain(res.Assignments, a => a.TeacherId == "exempt");
    }

    [Fact]
    public void ExamSeatingSolver_CaseInsensitiveTurkishClassGroupingAndLargeHallDoorListPdf()
    {
        var halls = new List<ExamHall> { new() { Name = "Salon-1", Rows = 8, Cols = 5 } }; // 40 seats (>32)
        var students = new List<ExamStudent>();
        for (int i = 0; i < 40; i++)
        {
            string cls = (i % 4) switch
            {
                0 => "9-i",
                1 => "9-İ",
                2 => "10-A",
                _ => "10-B"
            };
            students.Add(new ExamStudent { Number = (100 + i).ToString(), Name = $"Öğrenci {i + 1}", ClassName = cls, GradeLevel = i % 4 < 2 ? 9 : 10 });
        }

        var res = ExamSeatingSolver.Solve(halls, students);
        Assert.True(res.Success);
        Assert.Equal(40, res.Assignments.Count);

        var pdfPath = Path.Combine(Path.GetTempPath(), $"okultoren_exam_40_{Guid.NewGuid():N}.pdf");
        try
        {
            var profile = new SchoolProfile { SchoolName = "Örnek Lisesi", Province = "" };
            var ds = new ExamSeatingDataset { Halls = halls, Students = students };
            Assert.True(OfficialDocumentPdfRenderer.ExportExamSeatingPdf(profile, ds, res, pdfPath));
            var pdfBytes = File.ReadAllBytes(pdfPath);
            Assert.True(pdfBytes.Length > 2000);
            // At least 3 pages: 1 seating chart + 2 door list pages for 40 students
            string pdfAscii = System.Text.Encoding.ASCII.GetString(pdfBytes);
            int pageMarkers = System.Text.RegularExpressions.Regex.Matches(pdfAscii, @"/Type\s*/Page\b").Count;
            Assert.True(pageMarkers >= 3, $"Expected >=3 pages for 40-student hall, got {pageMarkers}");
        }
        finally
        {
            try { File.Delete(pdfPath); } catch { }
        }
    }

    [Fact]
    public void PetitionTemplate_TurkishPlaceholdersSinglePassAndCorruptStoreProtection()
    {
        var tpl = new PetitionTemplate
        {
            Name = "Test",
            BodyTemplate = "Sayın {{ÖĞRENCİ_ADI}}, not: {{ACIKLAMA}}"
        };
        var keys = tpl.ExtractPlaceholders();
        Assert.Contains("ÖĞRENCİ_ADI", keys);
        Assert.Contains("ACIKLAMA", keys);

        var rendered = tpl.RenderStructured(new Dictionary<string, string>
        {
            ["ÖĞRENCİ_ADI"] = "{{ACIKLAMA}}",
            ["ACIKLAMA"] = "BİLİNMEMELİ"
        });
        Assert.Equal("Sayın {{ACIKLAMA}}, not: BİLİNMEMELİ", rendered.BodyText);

        var tmpDir = Path.Combine(Path.GetTempPath(), $"okultoren_pet_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var storePath = Path.Combine(tmpDir, "petitions.json");
            File.WriteAllText(storePath, "{ corrupt json !!!");
            var loaded = PetitionStore.LoadAll(tmpDir);
            Assert.NotEmpty(loaded);
            // Must NOT overwrite the existing corrupt file
            Assert.Equal("{ corrupt json !!!", File.ReadAllText(storePath));
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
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
            OutputDir = ""
        }, "", "", "");
        int sepIdx = args.IndexOf("--");
        Assert.True(sepIdx >= 0 && sepIdx == args.Count - 2);
    }

    [Fact]
    public void TimetableSolver_InfeasibleDatasetTerminatesQuickly()
    {
        var ds = new TimetableDataset
        {
            NumDays = 2,
            HoursPerDay = 2,
            Classes = new List<string> { "9-A" },
            Teachers = new List<TimetableTeacher> { new() { Id = "t1", Name = "Ali", MaxDailyHours = 2 } },
            Courses = new List<TimetableCourse>
            {
                // 8 hours requested into only 4 available slots => infeasible
                new() { ClassName = "9-A", SubjectName = "Matematik", TeacherId = "t1", WeeklyHours = 8, BlockSize = 2 }
            }
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var sol = TimetableSolver.Solve(ds);
        sw.Stop();

        Assert.False(sol.Success);
        Assert.True(sw.ElapsedMilliseconds < 4000, $"Infeasible solve took too long: {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public void GradientThemePalettes_AllFivePresetsHaveExactFiveStopsAndCssNames()
    {
        Assert.Equal(5, GradientThemePalettes.All.Count);

        Assert.Equal("--gradient-indigo-hour", GradientThemePalettes.IndigoHour.CssVariableName);
        Assert.Equal(new[] { "#23284F", "#403D6E", "#826897", "#DBA29E", "#F4C99E" }, GradientThemePalettes.IndigoHour.Stops);

        Assert.Equal("--gradient-kyoto-dusk", GradientThemePalettes.KyotoDusk.CssVariableName);
        Assert.Equal(new[] { "#0A1432", "#1D3C78", "#6E89AE", "#E59862", "#E6631C" }, GradientThemePalettes.KyotoDusk.Stops);

        Assert.Equal("--gradient-aurora-field", GradientThemePalettes.AuroraField.CssVariableName);
        Assert.Equal(new[] { "#7594D6", "#8FC59B", "#4C915B", "#1C4828", "#0E2816" }, GradientThemePalettes.AuroraField.Stops);

        Assert.Equal("--gradient-fuji-morning", GradientThemePalettes.FujiMorning.CssVariableName);
        Assert.Equal(new[] { "#F4EAE2", "#ECC8B8", "#C0B7BE", "#7989A7", "#3E5079" }, GradientThemePalettes.FujiMorning.Stops);

        Assert.Equal("--gradient-shrine-gate", GradientThemePalettes.ShrineGate.CssVariableName);
        Assert.Equal(new[] { "#10121E", "#2D1827", "#7C2D32", "#C57B71", "#E2D3CE" }, GradientThemePalettes.ShrineGate.Stops);

        Assert.Equal("#FFF5EB", LoaderColorPalette.WarmEmber.PeakHex);
        Assert.Equal("#F4B886", LoaderColorPalette.WarmEmber.MidHex);
        Assert.Equal("#E86F3A", LoaderColorPalette.WarmEmber.TrailHex);
        Assert.Equal("#0A0A0A", LoaderColorPalette.WarmEmber.DefaultBackdropHex);
    }

    [Fact]
    public void TexturedGradientRenderer_RendersAllFivePresetsWithGradientAndTextureOverlay()
    {
        foreach (var def in GradientThemePalettes.All)
        {
            using var textured = TexturedGradientRenderer.RenderToBitmap(def.Preset, 240, 320, textureOpacity: 1.0f, scale: 1.0f);
            using var plain = TexturedGradientRenderer.RenderToBitmap(def.Preset, 240, 320, textureOpacity: 0.0f, scale: 1.0f);

            Assert.Equal(240, textured.Width);
            Assert.Equal(320, textured.Height);

            var topStop = SKColor.Parse(def.Stops[0]);
            var midStop = SKColor.Parse(def.Stops[2]);
            var botStop = SKColor.Parse(def.Stops[4]);

            static int ColorDiff(SKColor a, SKColor b) =>
                Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

            Assert.True(ColorDiff(textured.GetPixel(120, 0), topStop) <= 12, $"{def.DisplayName} top mismatch");
            Assert.True(ColorDiff(textured.GetPixel(120, 160), midStop) <= 45, $"{def.DisplayName} mid mismatch");
            Assert.True(ColorDiff(textured.GetPixel(120, 319), botStop) <= 12, $"{def.DisplayName} bottom mismatch");

            long midDiffSum = 0;
            for (int y = 110; y < 210; y += 2)
                for (int x = 20; x < 220; x += 2)
                    midDiffSum += ColorDiff(textured.GetPixel(x, y), plain.GetPixel(x, y));

            long edgeDiffSum = 0;
            for (int x = 20; x < 220; x += 2)
            {
                edgeDiffSum += ColorDiff(textured.GetPixel(x, 0), plain.GetPixel(x, 0));
                edgeDiffSum += ColorDiff(textured.GetPixel(x, 319), plain.GetPixel(x, 319));
            }

            Assert.True(midDiffSum > 500, $"{def.DisplayName} texture did not visibly affect center pixels ({midDiffSum})");
            Assert.True(edgeDiffSum < midDiffSum / 10, $"{def.DisplayName} texture did not fade at top/bottom edges");
        }
    }

    [Fact]
    public void SlideRendererAndPptx_TexturedGradientBackgroundRoundTrips()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_texgrad_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var slide = SlideData.CreateBlank("Kyoto Tören", PagePreset.Presentation_16_9);
            slide.Background.Mode = BackgroundFillMode.TexturedGradient;
            slide.Background.GradientPreset = TexturedGradientPreset.KyotoDusk;
            slide.Background.PrimaryColor = GradientThemePalettes.KyotoDusk.Stops[0];
            slide.Background.SecondaryColor = GradientThemePalettes.KyotoDusk.Stops[4];
            slide.Background.GradientAngle = 180;

            using var bmp = SlideRenderer.RenderSlideToBitmap(slide, 640, 360);
            Assert.Equal(640, bmp.Width);
            Assert.Equal(360, bmp.Height);
            Assert.NotEqual(bmp.GetPixel(320, 10), bmp.GetPixel(320, 350));

            var projPath = Path.Combine(dir, "tex.toren");
            var proj = new ProjectData { ProjectTitle = "TexTest", Slides = new List<SlideData> { slide } };
            Assert.True(ProjectSerializer.SaveProject(proj, projPath, out var saveErr), saveErr);
            Assert.True(ProjectSerializer.LoadProject(projPath, out var loaded, out var loadErr), loadErr);
            Assert.Equal(BackgroundFillMode.TexturedGradient, loaded.Slides[0].Background.Mode);
            Assert.Equal(TexturedGradientPreset.KyotoDusk, loaded.Slides[0].Background.GradientPreset);

            var pptxPath = Path.Combine(dir, "tex.pptx");
            Assert.True(PptxHandler.ExportPptx(new List<SlideData> { slide }, pptxPath, out var pptxErr), pptxErr);
            using var zip = ZipFile.OpenRead(pptxPath);
            var slideEntry = zip.GetEntry("ppt/slides/slide1.xml");
            Assert.NotNull(slideEntry);
            using var sr = new StreamReader(slideEntry!.Open());
            var xml = sr.ReadToEnd();
            Assert.Contains("<a:gradFill", xml);
            Assert.Contains("pos=\"50000\"", xml);
            Assert.Contains("0A1432", xml);
            Assert.Contains("E6631C", xml);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void HarmonicLoaderMath_SeamlessPeriodicityMorphingPulseAndNonOverlap()
    {
        const int dots = 20;
        const double radius = 24.0;
        const double cycle = 1.65;

        var b0 = HarmonicLoaderMath.ComputeBeads(0.0, dots, radius, cycle, LoaderColorPalette.WarmEmber);
        var bEnd = HarmonicLoaderMath.ComputeBeads(cycle - 1e-6, dots, radius, cycle, LoaderColorPalette.WarmEmber);
        var bWrap = HarmonicLoaderMath.ComputeBeads(cycle, dots, radius, cycle, LoaderColorPalette.WarmEmber);

        Assert.Equal(dots, b0.Length);

        // Exact periodicity at wrap & smooth continuity just before cycle end (5-slot clockwise shift for 20 dots)
        int shift = dots / 4;
        for (int i = 0; i < dots; i++)
        {
            Assert.InRange(Math.Abs(b0[i].X - bWrap[i].X), 0, 1e-9);
            Assert.InRange(Math.Abs(b0[i].Y - bWrap[i].Y), 0, 1e-9);
            Assert.InRange(Math.Abs(b0[i].Radius - bWrap[i].Radius), 0, 1e-9);
            Assert.InRange(Math.Abs(b0[i].Opacity - bWrap[i].Opacity), 0, 1e-9);

            int mapped = (i + shift) % dots;
            Assert.InRange(Math.Abs(bEnd[i].X - b0[mapped].X), 0, 1e-2);
            Assert.InRange(Math.Abs(bEnd[i].Y - b0[mapped].Y), 0, 1e-2);
            Assert.InRange(Math.Abs(bEnd[i].Radius - b0[mapped].Radius), 0, 1e-2);
            Assert.InRange(Math.Abs(bEnd[i].Opacity - b0[mapped].Opacity), 0, 1e-2);
        }

        // Verify harmonic morphing changes radial spread across phases and beads vary in size & opacity without overlapping
        var radialSpreads = new List<double>();
        for (int step = 0; step < 8; step++)
        {
            double t = cycle * step / 8.0;
            var frame = HarmonicLoaderMath.ComputeBeads(t, dots, radius, cycle, LoaderColorPalette.WarmEmber);
            double minR = frame.Min(b => Math.Sqrt(b.X * b.X + b.Y * b.Y));
            double maxR = frame.Max(b => Math.Sqrt(b.X * b.X + b.Y * b.Y));
            radialSpreads.Add(maxR - minR);

            double minSize = frame.Min(b => b.Radius);
            double maxSize = frame.Max(b => b.Radius);
            double minOp = frame.Min(b => b.Opacity);
            double maxOp = frame.Max(b => b.Opacity);
            Assert.True(maxSize > minSize * 1.25);
            Assert.True(maxOp > minOp * 1.5);

            for (int i = 0; i < dots; i++)
            {
                var a = frame[i];
                var b = frame[(i + 1) % dots];
                double dx = a.X - b.X;
                double dy = a.Y - b.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                Assert.True(dist > a.Radius + b.Radius, $"Adjacent beads overlapped at step {step}: dist={dist}, sum={a.Radius + b.Radius}");
            }
        }
        Assert.True(radialSpreads.Max() > radialSpreads.Min() * 1.35);

        // Verify all 5 theme palettes & custom color palette produce valid beads
        foreach (var def in GradientThemePalettes.All)
        {
            var themeBeads = HarmonicLoaderMath.ComputeBeads(0.4, dots, radius, cycle, def.LoaderPalette);
            Assert.Equal(dots, themeBeads.Length);
        }
        var customPal = HarmonicLoaderMath.CreateCustomPalette(0x3B, 0x82, 0xF6, onDarkSurface: true);
        var customBeads = HarmonicLoaderMath.ComputeBeads(0.4, dots, radius, cycle, customPal);
        Assert.Equal(dots, customBeads.Length);
    }

    [Fact]
    public void PdfTableExtractor_And_SchoolListImportParser_ExtractEokulStudentsAndClasses()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_pdf_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var pdfPath = Path.Combine(dir, "Ogrenci_Listesi.pdf");

        try
        {
            using (var doc = SKDocument.CreatePdf(pdfPath))
            using (var typeface = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.FromFamilyName("Liberation Sans") ?? SKTypeface.Default)
            using (var titlePaint = new SKPaint { Typeface = typeface, TextSize = 13, IsAntialias = true, Color = SKColors.Black })
            using (var cellPaint = new SKPaint { Typeface = typeface, TextSize = 10.5f, IsAntialias = true, Color = SKColors.Black })
            {
                // Page 1: 9-A
                using (var c1 = doc.BeginPage(595, 842))
                {
                    c1.DrawText("T.C. MİLLÎ EĞİTİM BAKANLIĞI", 180, 50, titlePaint);
                    c1.DrawText("9 / A Sınıfı Öğrenci Listesi", 185, 74, titlePaint);

                    c1.DrawText("S.No", 40, 110, cellPaint);
                    c1.DrawText("Okul No", 95, 110, cellPaint);
                    c1.DrawText("Adı", 180, 110, cellPaint);
                    c1.DrawText("Soyadı", 310, 110, cellPaint);
                    c1.DrawText("Cinsiyeti", 440, 110, cellPaint);

                    c1.DrawText("1", 40, 134, cellPaint);
                    c1.DrawText("1045", 95, 134, cellPaint);
                    c1.DrawText("Çağla Şahin", 180, 134, cellPaint);
                    c1.DrawText("Öztürk", 310, 134, cellPaint);
                    c1.DrawText("K", 440, 134, cellPaint);

                    c1.DrawText("2", 40, 156, cellPaint);
                    c1.DrawText("1046", 95, 156, cellPaint);
                    c1.DrawText("İbrahim", 180, 156, cellPaint);
                    c1.DrawText("Güngör", 310, 156, cellPaint);
                    c1.DrawText("E", 440, 156, cellPaint);

                    c1.DrawText("Sayfa 1/2", 480, 800, cellPaint);
                    doc.EndPage();
                }

                // Page 2: 10-B
                using (var c2 = doc.BeginPage(595, 842))
                {
                    c2.DrawText("10. Sınıf / B Şubesi", 200, 70, titlePaint);

                    c2.DrawText("S.No", 40, 110, cellPaint);
                    c2.DrawText("Okul No", 95, 110, cellPaint);
                    c2.DrawText("Adı Soyadı", 180, 110, cellPaint);
                    c2.DrawText("Cinsiyeti", 440, 110, cellPaint);

                    c2.DrawText("1", 40, 134, cellPaint);
                    c2.DrawText("2088", 95, 134, cellPaint);
                    c2.DrawText("Yağmur İpek Çelik", 180, 134, cellPaint);
                    c2.DrawText("Kız", 440, 134, cellPaint);

                    c2.DrawText("TOPLAM ÖĞRENCİ: 3", 40, 790, cellPaint);
                    doc.EndPage();
                }

                doc.Close();
            }

            var rows = TabularImportHelper.ReadRowsFromFile(pdfPath, out var err);
            Assert.True(string.IsNullOrWhiteSpace(err), err);
            Assert.NotEmpty(rows);

            var students = SchoolListImportParser.ParseStudents(rows);
            Assert.Equal(3, students.Count);
            Assert.Equal("9-A", students[0].ClassName);
            Assert.Equal("1045", students[0].Number);
            Assert.Equal("Çağla Şahin Öztürk", students[0].Name);

            Assert.Equal("9-A", students[1].ClassName);
            Assert.Equal("1046", students[1].Number);
            Assert.Equal("İbrahim Güngör", students[1].Name);

            Assert.Equal("10-B", students[2].ClassName);
            Assert.Equal("2088", students[2].Number);
            Assert.Equal("Yağmur İpek Çelik", students[2].Name);
            Assert.Equal(10, students[2].GradeLevel);

            var classes = SchoolListImportParser.ParseClasses(rows);
            Assert.Equal(new[] { "9-A", "10-B" }, classes);

            Assert.True(SchoolListImportParser.TryExtractClassFromFileName("11-C_OgrenciListesi.pdf", out var fnClass));
            Assert.Equal("11-C", fnClass);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void PdfTableExtractor_And_SchoolListImportParser_ExtractTeachers_AndDetectScannedPdf()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_tpdf_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var teacherPdf = Path.Combine(dir, "OgretmenListesi.pdf");
        var scannedPdf = Path.Combine(dir, "Taranmis.pdf");

        try
        {
            using (var doc = SKDocument.CreatePdf(teacherPdf))
            using (var typeface = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.FromFamilyName("Liberation Sans") ?? SKTypeface.Default)
            using (var titlePaint = new SKPaint { Typeface = typeface, TextSize = 13, IsAntialias = true, Color = SKColors.Black })
            using (var cellPaint = new SKPaint { Typeface = typeface, TextSize = 10.5f, IsAntialias = true, Color = SKColors.Black })
            using (var c = doc.BeginPage(595, 842))
            {
                c.DrawText("ATATÜRK ANADOLU LİSESİ ÖĞRETMEN LİSTESİ", 130, 50, titlePaint);
                c.DrawText("S.No", 40, 90, cellPaint);
                c.DrawText("T.C. Kimlik", 90, 90, cellPaint);
                c.DrawText("Adı Soyadı", 200, 90, cellPaint);
                c.DrawText("Branşı", 360, 90, cellPaint);
                c.DrawText("Günlük Maks", 490, 90, cellPaint);

                c.DrawText("1", 40, 114, cellPaint);
                c.DrawText("12345678901", 90, 114, cellPaint);
                c.DrawText("Şule Aydın", 200, 114, cellPaint);
                c.DrawText("Türk Dili ve Edebiyatı", 360, 114, cellPaint);
                c.DrawText("5", 490, 114, cellPaint);

                c.DrawText("2", 40, 138, cellPaint);
                c.DrawText("98765432109", 90, 138, cellPaint);
                c.DrawText("Ömer Faruk Kaya", 200, 138, cellPaint);
                c.DrawText("Matematik", 360, 138, cellPaint);
                c.DrawText("6", 490, 138, cellPaint);

                doc.EndPage();
                doc.Close();
            }

            var tRows = TabularImportHelper.ReadRowsFromFile(teacherPdf, out var tErr);
            Assert.True(string.IsNullOrWhiteSpace(tErr), tErr);
            var parsedTeachers = TimetableDataset.ParseTeachersFromRows(tRows);
            Assert.Equal(2, parsedTeachers.Count);
            Assert.Equal("Şule Aydın", parsedTeachers[0].Name);
            Assert.Equal("Türk Dili ve Edebiyatı", parsedTeachers[0].Branch);
            Assert.Equal(5, parsedTeachers[0].MaxDailyHours);
            Assert.Equal("Ömer Faruk Kaya", parsedTeachers[1].Name);
            Assert.Equal("Matematik", parsedTeachers[1].Branch);

            // Bulk paste formats including merged MEB branches and delimiters
            var pasteRows = TabularImportHelper.ParseDelimitedText(
                "1. Ahmet Yılmaz - Matematik\n" +
                "Ayşe Kaya (Din Kültürü ve Ahlak Bilgisi)\n" +
                "Mehmet Demir / Fizik\n" +
                "Fatma Şahin Bilişim Teknolojileri\n");
            var pasted = DutyRosterDataset.ParseTeachersFromRows(pasteRows);
            Assert.Equal(4, pasted.Count);
            Assert.Equal("Ahmet Yılmaz", pasted[0].Name);
            Assert.Equal("Matematik", pasted[0].Branch);
            Assert.Equal("Ayşe Kaya", pasted[1].Name);
            Assert.Equal("Din Kültürü ve Ahlak Bilgisi", pasted[1].Branch);
            Assert.Equal("Mehmet Demir", pasted[2].Name);
            Assert.Equal("Fizik", pasted[2].Branch);
            Assert.Equal("Fatma Şahin", pasted[3].Name);
            Assert.Equal("Bilişim Teknolojileri", pasted[3].Branch);

            // Image-only / scanned PDF detection
            using (var doc = SKDocument.CreatePdf(scannedPdf))
            using (var c = doc.BeginPage(400, 400))
            using (var fill = new SKPaint { Color = SKColors.Navy })
            {
                c.DrawRect(20, 20, 200, 100, fill);
                doc.EndPage();
                doc.Close();
            }
            var imgRows = PdfTableExtractor.ExtractRows(scannedPdf, out bool hasText, out var scanErr);
            Assert.False(hasText);
            Assert.Empty(imgRows);
            Assert.Contains("seçilebilir metin", scanErr, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TabularImportHelper_HandlesSharedOpenLocksAndCorruptXlsxSafely()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_safeio_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var xlsxPath = Path.Combine(dir, "AcikListe.xlsx");
        var pdfPath = Path.Combine(dir, "AcikPdf.pdf");
        var corruptXlsxPath = Path.Combine(dir, "Bozuk.xlsx");

        try
        {
            // Minimal valid XLSX archive
            using (var fs = new FileStream(xlsxPath, FileMode.Create, FileAccess.ReadWrite))
            using (var zip = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                var e = zip.CreateEntry("xl/worksheets/sheet1.xml");
                using var w = new StreamWriter(e.Open(), System.Text.Encoding.UTF8);
                w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                        "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                        "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>10-A</t></is></c><c r=\"B1\"><v>301</v></c><c r=\"C1\" t=\"inlineStr\"><is><t>Deniz Kaya</t></is></c></row>" +
                        "</sheetData></worksheet>");
            }

            // Valid PDF
            using (var doc = SKDocument.CreatePdf(pdfPath))
            using (var tf = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.Default)
            using (var paint = new SKPaint { Typeface = tf, TextSize = 11, Color = SKColors.Black })
            using (var c = doc.BeginPage(595, 842))
            {
                c.DrawText("11-B ; 505 ; Zeynep Arslan", 40, 80, paint);
                doc.EndPage();
                doc.Close();
            }

            // Hold both files open simultaneously with FileShare.ReadWrite (simulates Excel/Adobe open handles)
            using (var lockXlsx = new FileStream(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var lockPdf = new FileStream(pdfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var xlsxRows = TabularImportHelper.ReadRowsFromFile(xlsxPath, out var xErr);
                Assert.True(string.IsNullOrWhiteSpace(xErr), xErr);
                var xStudents = SchoolListImportParser.ParseStudents(xlsxRows);
                Assert.Single(xStudents);
                Assert.Equal("10-A", xStudents[0].ClassName);
                Assert.Equal("Deniz Kaya", xStudents[0].Name);

                var pdfRows = TabularImportHelper.ReadRowsFromFile(pdfPath, out var pErr);
                Assert.True(string.IsNullOrWhiteSpace(pErr), pErr);
                var pStudents = SchoolListImportParser.ParseStudents(pdfRows);
                Assert.Single(pStudents);
                Assert.Equal("11-B", pStudents[0].ClassName);
            }

            // Corrupt .xlsx should never throw and must emit Turkish warning
            File.WriteAllBytes(corruptXlsxPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x11 });
            var corruptRows = TabularImportHelper.ReadRowsFromFile(corruptXlsxPath, out var cErr);
            Assert.Empty(corruptRows);
            Assert.False(string.IsNullOrWhiteSpace(cErr));
            Assert.Contains("Excel", cErr, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AppModuleCatalog_PresetsAndToggle_WorkWithBackwardCompatibleNullList()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_mods_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var settings = new AppSettings();
            Assert.Null(settings.EnabledModules);
            Assert.Equal(11, AppModuleCatalog.GetEnabledModuleKeys(settings).Count);
            Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.Timetable));

            // Disable 1 module -> materializes list of remaining 10
            AppModuleCatalog.SetEnabled(settings, AppModuleId.MediaDownloader, false);
            Assert.NotNull(settings.EnabledModules);
            Assert.Equal(10, settings.EnabledModules!.Count);
            Assert.False(AppModuleCatalog.IsEnabled(settings, AppModuleId.MediaDownloader));
            Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.ExamSeating));

            // Apply Admin preset -> 6 modules
            AppModuleCatalog.ApplyPreset(settings, "Admin");
            Assert.Equal(6, settings.EnabledModules.Count);
            Assert.True(AppModuleCatalog.IsEnabled(settings, AppModuleId.BellSchedule));
            Assert.False(AppModuleCatalog.IsEnabled(settings, AppModuleId.CeremonyConsole));

            settings.FirstRunCompleted = true;
            settings.AutoSaveIntervalSeconds = 120;
            settings.ShowThemeShowcaseOnHome = false;
            settings.ShowRecentFilesOnHome = false;
            settings.StartupPage = "Timetable";
            settings.CheckUpdatesOnStartup = false;
            AppSettingsStore.Save(settings, dir);

            var reloaded = AppSettingsStore.Load(dir);
            Assert.True(reloaded.FirstRunCompleted);
            Assert.Equal(120, reloaded.AutoSaveIntervalSeconds);
            Assert.False(reloaded.ShowThemeShowcaseOnHome);
            Assert.False(reloaded.ShowRecentFilesOnHome);
            Assert.Equal("Timetable", reloaded.StartupPage);
            Assert.False(reloaded.CheckUpdatesOnStartup);
            Assert.Equal(6, AppModuleCatalog.GetEnabledModuleKeys(reloaded).Count);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AppUpdateService_VersionComparison_AssetSelection_AndZipSlipRejection()
    {
        Assert.True(OkulTorenStudio.Core.Updates.AppUpdateService.CompareVersions("v2.10.0", "2.9.0") > 0);
        Assert.True(OkulTorenStudio.Core.Updates.AppUpdateService.CompareVersions("2.10.0", "2.10.0") == 0);
        Assert.True(OkulTorenStudio.Core.Updates.AppUpdateService.CompareVersions("2.8.9", "v2.10.0") < 0);

        var assets = new List<OkulTorenStudio.Core.Updates.ReleaseAssetInfo>
        {
            new("OkulTorenStudio-Windows-x64-Portable.zip", "https://example.invalid/full.zip", 250_000_000),
            new("OkulTorenStudio-Windows-x64-AppUpdate.zip", "https://example.invalid/lite.zip", 40_000_000),
            new("OkulTorenStudio-Linux-x64-AppUpdate.tar.gz", "https://example.invalid/lite.tar.gz", 38_000_000),
            new("OkulTorenStudio-Linux-Pardus-x64.tar.gz", "https://example.invalid/full.tar.gz", 90_000_000),
            new("OkulTorenStudio-Linux-Pardus-x64.deb", "https://example.invalid/app.deb", 70_000_000),
            new("OkulTorenStudio-Linux-x64.AppImage", "https://example.invalid/app.AppImage", 83_000_000)
        };

        // Windows with existing LibVLC picks lightweight AppUpdate.zip; without LibVLC picks full Portable.zip
        var winLite = OkulTorenStudio.Core.Updates.AppUpdateService.SelectBestAsset(
            assets, OkulTorenStudio.Core.Updates.UpdateInstallMode.WindowsPortableZip, hasExistingLibVlc: true);
        Assert.Equal("OkulTorenStudio-Windows-x64-AppUpdate.zip", winLite?.Name);

        var winFull = OkulTorenStudio.Core.Updates.AppUpdateService.SelectBestAsset(
            assets, OkulTorenStudio.Core.Updates.UpdateInstallMode.WindowsPortableZip, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Windows-x64-Portable.zip", winFull?.Name);

        var linLite = OkulTorenStudio.Core.Updates.AppUpdateService.SelectBestAsset(
            assets, OkulTorenStudio.Core.Updates.UpdateInstallMode.LinuxTarball, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Linux-x64-AppUpdate.tar.gz", linLite?.Name);

        var linDeb = OkulTorenStudio.Core.Updates.AppUpdateService.SelectBestAsset(
            assets, OkulTorenStudio.Core.Updates.UpdateInstallMode.LinuxSystemDeb, hasExistingLibVlc: false);
        Assert.Equal("OkulTorenStudio-Linux-Pardus-x64.deb", linDeb?.Name);

        // Path traversal / Zip-Slip checks
        Assert.True(OkulTorenStudio.Core.Updates.AppUpdateService.ValidateArchiveEntryPaths(new[] { "OkulTorenStudio.exe", "runtimes/win-x64/native/libSkiaSharp.dll" }));
        Assert.False(OkulTorenStudio.Core.Updates.AppUpdateService.ValidateArchiveEntryPaths(new[] { "../../evil.dll" }));
        Assert.False(OkulTorenStudio.Core.Updates.AppUpdateService.ValidateArchiveEntryPaths(new[] { "/etc/passwd" }));
        Assert.False(OkulTorenStudio.Core.Updates.AppUpdateService.ValidateArchiveEntryPaths(new[] { "C:\\Windows\\System32\\x.dll" }));
    }

    [Fact]
    public void TimetableImportParser_ParsesSectionedSummaryPdf_WithWrappedHeadersAndPrepClasses()
    {
        var dir = Path.Combine(Path.GetTempPath(), "okul_tt_pdf_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var pdfPath = Path.Combine(dir, "ders_programi_ozeti_test.pdf");

        try
        {
            using (var doc = SKDocument.CreatePdf(pdfPath))
            using (var typeface = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.FromFamilyName("Liberation Sans") ?? SKTypeface.Default)
            using (var titlePaint = new SKPaint { Typeface = typeface, TextSize = 13.5f, IsAntialias = true, Color = SKColors.Black })
            using (var secPaint = new SKPaint { Typeface = typeface, TextSize = 10.5f, IsAntialias = true, Color = SKColors.Black })
            using (var cellPaint = new SKPaint { Typeface = typeface, TextSize = 9.5f, IsAntialias = true, Color = SKColors.Black })
            {
                void DrawHeaderBar(SKCanvas c, float y)
                {
                    c.DrawText("Haftalık", 345, y - 5, cellPaint);
                    c.DrawText("Ders Kodu", 50, y, cellPaint);
                    c.DrawText("Dersin Adı", 120, y, cellPaint);
                    c.DrawText("Dersin Öğretmeni", 395, y, cellPaint);
                    c.DrawText("Saat", 345, y + 8, cellPaint);
                }

                void DrawRow(SKCanvas c, float y, string code, string subj, string hrs, string teacher)
                {
                    c.DrawText(code, 50, y, cellPaint);
                    c.DrawText(subj, 120, y, cellPaint);
                    c.DrawText(hrs, 350, y, cellPaint);
                    c.DrawText(teacher, 395, y, cellPaint);
                }

                // Page 1: Hazırlık A
                using (var c1 = doc.BeginPage(595, 842))
                {
                    c1.DrawText("Atatürk Sosyal Bilimler Lisesi", 160, 48, titlePaint);
                    c1.DrawText("Güncel Ders Programı Özeti — Sınıflar, Dersler, Haftalık Saatler ve Öğretmenler", 90, 68, cellPaint);
                    c1.DrawText("Sınıf: HAZA (Hazırlık A)", 50, 102, secPaint);
                    c1.DrawText("Sınıf Öğretmeni: Aslı AKOBA", 215, 102, secPaint);
                    c1.DrawText("Toplam Ders Saati: 40", 430, 102, secPaint);

                    DrawHeaderBar(c1, 134);
                    DrawRow(c1, 162, "SEĞT", "Sanat Eğitimi 2", "2", "Funda YAŞAR");
                    DrawRow(c1, 182, "SKıLL", "skills", "4", "Aslı AKOBA");
                    DrawRow(c1, 202, "TDE4", "Türk Dili ve Edebiyatı", "4", "Süheyla KAYA");
                    DrawRow(c1, 222, "MTMK", "Matematik", "6", "Kübra ERTAŞ");
                    doc.EndPage();
                }

                // Page 2: 9A
                using (var c2 = doc.BeginPage(595, 842))
                {
                    c2.DrawText("Sınıf: 9A", 50, 60, secPaint);
                    c2.DrawText("Sınıf Öğretmeni: Sabri ŞAHİN", 215, 60, secPaint);
                    c2.DrawText("Toplam Ders Saati: 12", 430, 60, secPaint);

                    DrawHeaderBar(c2, 92);
                    DrawRow(c2, 120, "ING 11", "İngilizce", "4", "Gamze ONAT");
                    DrawRow(c2, 140, "BGM", "Beden Eğitimi ve Spor/Görsel Sanatlar/Müzik", "4", "Yunus Emre BİNİCİ");
                    DrawRow(c2, 160, "REH", "Rehberlik ve Yönlendirme", "1", "Aslı AKOBA");
                    DrawRow(c2, 180, "ALMN2", "Almanca", "3", "Sabri ŞAHİN");
                    doc.EndPage();
                }

                // Page 3: 11-B with "Belirtilmemiş" homeroom
                using (var c3 = doc.BeginPage(595, 842))
                {
                    c3.DrawText("Sınıf: 11-B", 50, 60, secPaint);
                    c3.DrawText("Sınıf Öğretmeni: Belirtilmemiş", 215, 60, secPaint);
                    c3.DrawText("Toplam Ders Saati: 10", 430, 60, secPaint);

                    DrawHeaderBar(c3, 92);
                    DrawRow(c3, 120, "TDE", "Türk Dili ve Edebiyatı", "5", "Süheyla KAYA");
                    DrawRow(c3, 140, "MTMK6", "Matematik", "5", "Kübra ERTAŞ");
                    doc.EndPage();
                }

                doc.Close();
            }

            var res = TimetableImportParser.ParseFile(pdfPath, out var err);
            Assert.True(string.IsNullOrWhiteSpace(err), err);
            Assert.Equal("Atatürk Sosyal Bilimler Lisesi", res.DetectedTitle);
            Assert.Equal(new[] { "Hazırlık-A", "9-A", "11-B" }, res.Classes);
            Assert.Equal(0, ExamSeatingSolver.ExtractGradeLevel("Hazırlık-A"));

            Assert.Equal("Aslı AKOBA", res.ClassHomeroomTeachers["Hazırlık-A"]);
            Assert.Equal("Sabri ŞAHİN", res.ClassHomeroomTeachers["9-A"]);
            Assert.False(res.ClassHomeroomTeachers.ContainsKey("11-B"));

            Assert.Equal(10, res.Courses.Count);
            Assert.Equal(38, res.TotalHours);

            var segt = res.Courses.Single(c => c.CourseCode == "SEĞT");
            Assert.Equal("Hazırlık-A", segt.ClassName);
            Assert.Equal("Sanat Eğitimi 2", segt.SubjectName);
            Assert.Equal(2, segt.WeeklyHours);
            Assert.Equal("Funda YAŞAR", segt.TeacherName);

            var ing = res.Courses.Single(c => c.ClassName == "9-A" && c.SubjectName == "İngilizce");
            Assert.Equal("ING 11", ing.CourseCode);

            var asli = res.Teachers.Single(t => t.Name == "Aslı AKOBA");
            Assert.Equal("skills", asli.InferredBranch);
            Assert.Equal(5, asli.TotalWeeklyHours);

            var yunus = res.Teachers.Single(t => t.Name == "Yunus Emre BİNİCİ");
            Assert.Equal("Beden Eğitimi ve Spor", yunus.InferredBranch);

            var suheyla = res.Teachers.Single(t => t.Name == "Süheyla KAYA");
            Assert.Equal("Türk Dili ve Edebiyatı", suheyla.InferredBranch);
            Assert.Equal(9, suheyla.TotalWeeklyHours);

            var ds = res.ToDataset();
            Assert.Equal("Aslı AKOBA", ds.GetHomeroomTeacher("hazırlık-a"));
            var sol = TimetableSolver.Solve(ds, 42);
            Assert.True(sol.Success, sol.Message);
            Assert.Equal(sol.TotalRequestedHours, sol.PlacedHours);

            using var bmp = OfficialDocumentPdfRenderer.RenderTimetablePreviewBitmap(new SchoolProfile(), ds, sol, "Hazırlık-A");
            Assert.True(bmp.Width > 0 && bmp.Height > 0);

            var rawRows = TabularImportHelper.ReadRowsFromFile(pdfPath);
            var parsedTeachers = SchoolListImportParser.ParseTeachers(rawRows);
            Assert.Equal(7, parsedTeachers.Count);
            Assert.DoesNotContain(parsedTeachers, t => t.Name.Contains("Ders Kodu", StringComparison.OrdinalIgnoreCase) || t.Name.Contains("Lisesi", StringComparison.OrdinalIgnoreCase));

            var parsedClasses = SchoolListImportParser.ParseClasses(rawRows, pdfPath);
            Assert.Equal(new[] { "Hazırlık-A", "9-A", "11-B" }, parsedClasses);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TimetableImportParser_ParsesFlatCsvAndTeacherGrouped_AndRejectsStudentOrTeacherRosters()
    {
        // A) Flat CSV timetable
        var csvRows = TabularImportHelper.ParseDelimitedText(
            "Sınıf ; Ders Kodu ; Dersin Adı ; Haftalık Saat ; Dersin Öğretmeni\n" +
            "9A ; MAT6 ; Matematik ; 6 ; Kübra ERTAŞ\n" +
            "10-B ; TRH2 ; Tarih ; 2 ; Gizem KARABAL\n");
        Assert.True(TimetableImportParser.TryParse(csvRows, out var csvRes));
        Assert.Equal(new[] { "9-A", "10-B" }, csvRes.Classes);
        Assert.Equal(2, csvRes.Courses.Count);
        Assert.Equal(8, csvRes.TotalHours);

        // B) Teacher-grouped timetable
        var tGroupRows = TabularImportHelper.ParseDelimitedText(
            "Öğretmen: Dilek KAYA\n" +
            "Sınıf ; Ders ; Haftalık Saat\n" +
            "9-A ; Matematik ; 6\n" +
            "10-A ; Fizik ; 2\n");
        Assert.True(TimetableImportParser.TryParse(tGroupRows, out var tgRes));
        Assert.Equal(new[] { "9-A", "10-A" }, tgRes.Classes);
        Assert.Single(tgRes.Teachers);
        Assert.Equal("Dilek KAYA", tgRes.Teachers[0].Name);
        Assert.Equal("Matematik", tgRes.Teachers[0].InferredBranch);
        Assert.Equal(8, tgRes.Teachers[0].TotalWeeklyHours);

        // C) Student roster should NOT parse as timetable
        var studentRows = TabularImportHelper.ParseDelimitedText(
            "9 / A Sınıfı Öğrenci Listesi\n" +
            "S.No ; Okul No ; Adı ; Soyadı ; Cinsiyeti\n" +
            "1 ; 1045 ; Çağla ; Öztürk ; K\n" +
            "2 ; 1046 ; İbrahim ; Güngör ; E\n");
        Assert.False(TimetableImportParser.TryParse(studentRows, out var sRes));
        Assert.False(sRes.HasTimetableData);

        // D) Teacher roster should NOT parse as timetable and still works via ParseTeachers
        var teacherRosterRows = TabularImportHelper.ParseDelimitedText(
            "S.No ; T.C. Kimlik ; Adı Soyadı ; Branşı ; Günlük Maks\n" +
            "1 ; 12345678901 ; Şule Aydın ; Türk Dili ve Edebiyatı ; 5\n");
        Assert.False(TimetableImportParser.TryParse(teacherRosterRows, out var trRes));
        Assert.False(trRes.HasTimetableData);
        var teachers = SchoolListImportParser.ParseTeachers(teacherRosterRows);
        Assert.Single(teachers);
        Assert.Equal("Şule Aydın", teachers[0].Name);
        Assert.Equal("Türk Dili ve Edebiyatı", teachers[0].Branch);
        Assert.Equal(5, teachers[0].NumericHint);
    }

    [Fact]
    public void TimetableSolver_TeacherMinEmptyDays_LeavesRequestedEmptyDays()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        var teacher = ds.Teachers.First(t => t.Id == "h6"); // Biyoloji: 8 hours/week
        teacher.MinEmptyDays = 2; // At most 3 active days out of 5

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);

        int activeDays = sol.Placements
            .Where(p => p.TeacherId == "h6")
            .Select(p => p.Day)
            .Distinct()
            .Count();
        Assert.True(activeDays <= 3, $"Expected at most 3 active days for h6, got {activeDays}");
    }

    [Fact]
    public void TimetableSolver_PinnedSlotsAndGuidanceRule_PlacesTuesday6thExceptGrade11()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        // Pin 9-A Matematik to Monday 1st & 2nd hours
        var math9A = ds.Courses.First(c => c.ClassName == "9-A" && c.SubjectName == "Matematik");
        math9A.PinnedSlots.Add((0, 0));
        math9A.PinnedSlots.Add((0, 1));

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.True(sol.Success, sol.Message);

        // Verify pinned Matematik slots
        Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.SubjectName == "Matematik" && p.Day == 0 && p.Hour == 0 && p.Locked);
        Assert.Contains(sol.Placements, p => p.ClassName == "9-A" && p.SubjectName == "Matematik" && p.Day == 0 && p.Hour == 1 && p.Locked);

        // Verify Tuesday 6th hour (Day=1, Hour=5) Rehberlik for 9-A, 10-A, 12-A
        foreach (var cls in new[] { "9-A", "10-A", "12-A" })
        {
            Assert.Contains(sol.Placements, p => p.ClassName == cls && p.SubjectName == "Rehberlik" && p.Day == 1 && p.Hour == 5 && p.Locked);
        }

        // Verify 11-A Rehberlik is NOT forced/locked by the guidance rule
        var g11 = sol.Placements.Single(p => p.ClassName == "11-A" && p.SubjectName == "Rehberlik");
        Assert.False(g11.Locked);
    }

    [Fact]
    public void TimetableSolver_GuidanceRuleTeacherConflict_EmitsWarningWithoutDoubleBooking()
    {
        var ds = TimetableDataset.CreateMebHighSchoolSample();
        // Assign same teacher h1 to Rehberlik in both 9-A and 10-A
        ds.Courses.First(c => c.ClassName == "10-A" && c.SubjectName == "Rehberlik").TeacherId = "h1";

        var sol = TimetableSolver.Solve(ds, 42);
        Assert.NotEmpty(sol.Warnings);
        int h1AtTue6 = sol.Placements.Count(p => p.TeacherId == "h1" && p.Day == 1 && p.Hour == 5);
        Assert.True(h1AtTue6 <= 1, "Teacher must never be double-booked at Tuesday 6th hour");
    }

    [Fact]
    public void ExamSeatingSolver_IrregularColumnsDoubleDesksAndDisabledSeats_AvoidsConflicts()
    {
        var halls = new List<ExamHall>
        {
            new() { Name = "101 Matematik", TeacherName = "Mehmet Demir", ColumnRowCounts = new() { 5, 4, 5 }, SeatsPerDesk = 2 },
            new() { Name = "102 Fizik", TeacherName = "Burak Kaya", ColumnRowCounts = new() { 4, 3, 4 }, SeatsPerDesk = 2 }
        };
        // Disable two seats in 101 Matematik
        halls[0].SetSeatDisabled(0, 0, 0, true);
        halls[0].SetSeatDisabled(2, 4, 1, true);
        Assert.Equal(26, halls[0].ActiveCapacity);
        Assert.Equal(22, halls[1].ActiveCapacity);

        var students = new List<ExamStudent>();
        string[] classes = { "9-A", "10-A", "11-A", "12-A" };
        int no = 100;
        for (int g = 0; g < classes.Length; g++)
        {
            for (int i = 1; i <= 11; i++)
            {
                students.Add(new ExamStudent
                {
                    Number = (++no).ToString(),
                    Name = $"Öğrenci {classes[g]}-{i}",
                    ClassName = classes[g],
                    GradeLevel = 9 + g
                });
            }
        }

        var res = ExamSeatingSolver.Solve(halls, students, 42);
        Assert.True(res.Success, res.Message);
        Assert.Equal(students.Count, res.Assignments.Count);
        Assert.Equal(0, res.AdjacentConflicts);

        // Disabled seats must remain unassigned
        Assert.DoesNotContain(res.Assignments, a => a.HallName == "101 Matematik" && a.Col == 0 && a.Row == 0 && a.SeatIndex == 0);
        Assert.DoesNotContain(res.Assignments, a => a.HallName == "101 Matematik" && a.Col == 2 && a.Row == 4 && a.SeatIndex == 1);

        // Class routing list must include all 11 students of 9-A with teacher names
        var routing9A = res.GetClassRoutingList("9-A", halls);
        Assert.Equal(11, routing9A.Count);
        Assert.All(routing9A, e => Assert.False(string.IsNullOrWhiteSpace(e.TeacherName)));
    }

    [Fact]
    public void ExamSeatingSolver_ImportHallsFromBulkText_ParsesTeacherAndColumnPattern()
    {
        string raw =
            "Derslik ; Öğretmen ; Düzen ; Oturma Tipi\n" +
            "101 Matematik ; Mehmet Demir ; 5-4-5 ; Çiftli\n" +
            "102 Edebiyat ; Kemal Aydın ; 4-5-4 ; Tekli\n";

        var halls = ExamSeatingSolver.ParseHallsFromBulkText(raw);
        Assert.Equal(2, halls.Count);
        Assert.Equal("101 Matematik", halls[0].Name);
        Assert.Equal("Mehmet Demir", halls[0].TeacherName);
        Assert.Equal(new[] { 5, 4, 5 }, halls[0].EffectiveColumnRows);
        Assert.Equal(2, halls[0].EffectiveSeatsPerDesk);
        Assert.Equal(28, halls[0].ActiveCapacity);

        Assert.Equal("102 Edebiyat", halls[1].Name);
        Assert.Equal("Kemal Aydın", halls[1].TeacherName);
        Assert.Equal(new[] { 4, 5, 4 }, halls[1].EffectiveColumnRows);
        Assert.Equal(1, halls[1].EffectiveSeatsPerDesk);
        Assert.Equal(13, halls[1].ActiveCapacity);
    }

    [Fact]
    public void OfficialDocumentPdfRenderer_ExportsBothTeacherPlansAndClassRoutingPdfs()
    {
        var ds = ExamSeatingDataset.CreateSample();
        var res = ExamSeatingSolver.Solve(ds.Halls, ds.Students, 42);
        Assert.True(res.Success);

        var dir = Path.Combine(Path.GetTempPath(), "okul_kelebek_pdf_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var profile = new SchoolProfile { SchoolName = "Örnek Anadolu Lisesi", PrincipalName = "Müdür Adı" };
            var teacherPdf = Path.Combine(dir, "ogretmen_duzenleri.pdf");
            var classPdf = Path.Combine(dir, "sube_yonlendirme.pdf");

            Assert.True(OfficialDocumentPdfRenderer.ExportTeacherClassroomPlansPdf(profile, ds, res, teacherPdf));
            Assert.True(new FileInfo(teacherPdf).Length > 1000);

            Assert.True(OfficialDocumentPdfRenderer.ExportClassRoutingListsPdf(profile, ds, res, classPdf));
            Assert.True(new FileInfo(classPdf).Length > 1000);

            using var bmp1 = OfficialDocumentPdfRenderer.RenderExamHallPreviewBitmap(profile, ds, res, 0, false, 640);
            Assert.Equal(640, bmp1.Width);
            using var bmp2 = OfficialDocumentPdfRenderer.RenderExamClassRoutingPreviewBitmap(profile, ds, res, "9-A", 640);
            Assert.Equal(640, bmp2.Width);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}

