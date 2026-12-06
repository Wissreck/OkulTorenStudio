using OkulTorenStudio.Core.Audio;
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
        var engine = new BellScheduleEngine();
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
}
