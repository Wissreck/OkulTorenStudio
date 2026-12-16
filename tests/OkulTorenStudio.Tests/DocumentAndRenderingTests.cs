using System.Globalization;
using System.IO.Compression;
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

public class DocumentAndRenderingTests
{
    private static readonly string[] ExpectedIndigoStops = { "#23284F", "#403D6E", "#826897", "#DBA29E", "#F4C99E" };
    private static readonly string[] ExpectedKyotoStops = { "#0A1432", "#1D3C78", "#6E89AE", "#E59862", "#E6631C" };
    private static readonly string[] ExpectedAuroraStops = { "#7594D6", "#8FC59B", "#4C915B", "#1C4828", "#0E2816" };
    private static readonly string[] ExpectedFujiStops = { "#F4EAE2", "#ECC8B8", "#C0B7BE", "#7989A7", "#3E5079" };
    private static readonly string[] ExpectedShrineStops = { "#10121E", "#2D1827", "#7C2D32", "#C57B71", "#E2D3CE" };
    private static readonly string[] ExpectedDocxHeaders = { "Nöbet Yeri", "Pazartesi" };
    private static readonly string[] ExpectedDocxRow = { "Bahçe", "Ahmet Yılmaz\n(Matematik)" };

    [Fact]
    public void ProjectSerializer_AtomicSaveAndReload_PreservesAllFields()
    {
        using var scope = new TempDirectoryScope("okul_proj_");
        var path = scope.Combine("nested", "TorenProjesi.toren");
        var proj = ProjectData.CreateBlank(PagePreset.Poster_A4_Portrait, "Okul Töreni");
        proj.Slides[0].SpeakerNotes = "Açılış konuşması";
        proj.Slides[0].Transition = SlideTransitionType.Fade;
        proj.Slides[0].Elements.Add(new CanvasElementData
        {
            Name = "Başlık",
            Type = ElementType.Text,
            Text = "Hoş Geldiniz",
            X = 100,
            Y = 120,
            Width = 600,
            Height = 120,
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

        loaded.Slides[0].Elements[0].Text = "Güncellendi";
        Assert.True(ProjectSerializer.SaveProject(loaded, path, out err), err);
        Assert.True(ProjectSerializer.LoadProject(path, out var reloaded, out err), err);
        Assert.Equal("Güncellendi", reloaded.Slides[0].Elements[0].Text);
    }

    [Fact]
    public void PptxHandler_ExportAndImport_RoundTripsSlidesAndText()
    {
        using var scope = new TempDirectoryScope("okul_pptx_");
        var path = scope.Combine("roundtrip.pptx");

        var s1 = SlideData.CreateBlank("Kapak", PagePreset.Presentation_16_9);
        s1.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "Okul Stüdyo .NET", X = 120, Y = 200, Width = 900, Height = 140, Bold = true });
        var s2 = SlideData.CreateBlank("İçerik", PagePreset.Presentation_16_9);
        s2.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "İkinci Slayt", X = 120, Y = 180, Width = 700, Height = 120 });

        var list = new List<SlideData> { s1, s2 };
        Assert.True(PptxHandler.ExportPptx(list, path, out var err), err);
        Assert.True(PptxHandler.ImportPptx(path, out var imported, out err), err);
        Assert.Equal(2, imported.Count);
        Assert.Contains(imported[0].Elements, e => e.Text.Contains("Okul Stüdyo .NET"));
        Assert.Contains(imported[1].Elements, e => e.Text.Contains("İkinci Slayt"));
    }

    [Fact]
    public void PptxHandler_ImportPptx_RejectsXxeDtdXmlPayloads()
    {
        using var scope = new TempDirectoryScope("okul_pptx_xxe_");
        var path = scope.Combine("xxe.pptx");

        using (var fs = new FileStream(path, FileMode.Create))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(zip, "ppt/presentation.xml",
                "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
            TestHelpers.WriteZipTextEntry(zip, "ppt/slides/slide1.xml",
                "<?xml version=\"1.0\"?><!DOCTYPE bar [<!ENTITY xxe \"secret\">]><p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld><p:spTree><p:sp><p:txBody><p:p><p:r><p:t>&xxe;</p:t></p:r></p:p></p:txBody></p:sp></p:spTree></p:cSld></p:sld>");
        }

        bool ok = PptxHandler.ImportPptx(path, out _, out var err);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(err));
    }

    [Fact]
    public void SlideRenderer_ExportsPngAndMultiPagePdf()
    {
        using var scope = new TempDirectoryScope("okul_render_");
        var s = SlideData.CreateBlank("Sayfa 1");
        s.Background.Mode = BackgroundFillMode.LinearGradient;
        s.Background.PrimaryColor = "#1E3A8A";
        s.Background.SecondaryColor = "#2563EB";
        s.Elements.Add(new CanvasElementData { Type = ElementType.Text, Text = "Merhaba Dünya", TextColor = "#FFFFFF", X = 100, Y = 100, Width = 800, Height = 150 });

        var pngPath = scope.Combine("slide.png");
        var pdfPath = scope.Combine("slides.pdf");
        Assert.True(SlideRenderer.ExportSlideToPng(s, pngPath, 640, 360, out var pngErr), pngErr);
        Assert.True(new FileInfo(pngPath).Length > 500);

        var deck = new List<SlideData> { s };
        Assert.True(SlideRenderer.ExportSlidesToPdf(deck, pdfPath, out var pdfErr), pdfErr);
        Assert.True(new FileInfo(pdfPath).Length > 500);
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
        Assert.Equal(0, outBmp.GetPixel(0, 0).Alpha);
        Assert.Equal(255, outBmp.GetPixel(20, 20).Alpha);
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
    public void ImageProcessor_AllFiltersAndFastPath_BehaveAsExpected()
    {
        using var src = new SKBitmap(16, 16, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        src.Erase(new SKColor(120, 80, 40, 255));

        using var unchanged = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments());
        Assert.Equal(src.GetPixel(8, 8), unchanged.GetPixel(8, 8));

        using var bright = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Brightness = 40 });
        Assert.True(bright.GetPixel(8, 8).Red > src.GetPixel(8, 8).Red);

        using var contrast = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Contrast = 50 });
        Assert.NotEqual(src.GetPixel(8, 8), contrast.GetPixel(8, 8));

        using var sat = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Saturation = -80 });
        Assert.NotEqual(src.GetPixel(8, 8), sat.GetPixel(8, 8));

        using var warm = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Warmth = 50 });
        Assert.True(warm.GetPixel(8, 8).Red >= src.GetPixel(8, 8).Red);

        using var gray = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Grayscale = true });
        var gp = gray.GetPixel(8, 8);
        Assert.Equal(gp.Red, gp.Green);
        Assert.Equal(gp.Green, gp.Blue);

        using var sepia = ImageProcessor.ApplyAdjustments(src, new PhotoAdjustments { Sepia = true });
        var sp = sepia.GetPixel(8, 8);
        Assert.True(sp.Red >= sp.Green && sp.Green >= sp.Blue);
    }

    [Fact]
    public void PetitionTemplates_ExtractPlaceholdersAndRenderPdf()
    {
        var tpl = PetitionStore.CreateBuiltInTemplates()[0];
        var ph = tpl.ExtractPlaceholders();
        Assert.Contains("OKUL_ADI", ph);
        Assert.Contains("AD_SOYAD", ph);

        var rendered = tpl.RenderStructured(new Dictionary<string, string>
        {
            ["OKUL_ADI"] = "Atatürk Anadolu Lisesi",
            ["AD_SOYAD"] = "Ahmet Yılmaz"
        });
        Assert.Contains("Atatürk Anadolu Lisesi", rendered.InstitutionHeader);
        Assert.Equal("Ahmet Yılmaz", rendered.SignerName);

        using var scope = new TempDirectoryScope("okul_pet_");
        var pdfPath = scope.Combine("pet.pdf");
        var profile = new SchoolProfile { SchoolName = "Atatürk Anadolu Lisesi" };
        Assert.True(OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, rendered, pdfPath, showLogo: false, out var err), err);
        Assert.True(new FileInfo(pdfPath).Length > 400);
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

        using var scope = new TempDirectoryScope("okul_qr_");
        var pngPath = scope.Combine("qr.png");
        Assert.True(QrCodeEncoder.SavePng(qrUrl, pngPath, 256, 4, "#0F172A", "#FFFFFF", "Okul", null, 0.2, out var saveErr), saveErr);
        var pngBytes = File.ReadAllBytes(pngPath);
        Assert.Equal(0x89, pngBytes[0]);
        Assert.Equal((byte)'P', pngBytes[1]);
    }

    [Fact]
    public void QrCodeEncoder_SvgIsValidXml_AndWifiEscapingWorks()
    {
        var qr = QrCodeEncoder.EncodeText("https://www.meb.gov.tr/okul");
        Assert.True(qr.IsValid);

        var svg = QrCodeEncoder.RenderToSvg(qr, "#0F172A", "#FFFFFF");
        var doc = System.Xml.Linq.XDocument.Parse(svg);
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
    public void OfficialPdfAndDocxExporters_GenerateValidPdfAndOpenXmlDocx()
    {
        var profile = new SchoolProfile
        {
            SchoolName = "Atatürk Anadolu Lisesi",
            Province = "Ankara",
            District = "Çankaya",
            PrincipalName = "Ahmet Yılmaz",
            PrincipalTitle = "Okul Müdürü",
            AcademicYear = "2026-2027",
            LogoBase64 = TestHelpers.CreateSampleLogoBase64()
        };

        var builtIns = PetitionStore.CreateBuiltInTemplates();
        Assert.True(builtIns.Count >= 10);
        var doc = builtIns[0].RenderStructured(profile.BuildDefaultPetitionValues());
        Assert.Contains("Atatürk Anadolu Lisesi", doc.InstitutionHeader);

        using var scope = new TempDirectoryScope("ot_phase3_exp_");
        var pdf1 = scope.Combine("dilekce.pdf");
        var pdf2 = scope.Combine("ders.pdf");
        var pdf3 = scope.Combine("sinav.pdf");
        var pdf4 = scope.Combine("nobet.pdf");
        var docx1 = scope.Combine("dilekce.docx");
        var docx2 = scope.Combine("nobet.docx");

        var ttDs = TimetableDataset.CreateSample();
        var ttSol = TimetableSolver.Solve(ttDs);
        var exDs = ExamSeatingDataset.CreateSample();
        var exSol = ExamSeatingSolver.Solve(exDs.Halls, exDs.Students);
        var duDs = DutyRosterDataset.CreateSample();
        var duSol = DutyRosterSolver.Solve(duDs);

        Assert.True(OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, doc, pdf1, showLogo: true, out var err1), err1);
        Assert.True(OfficialDocumentPdfRenderer.ExportTimetablePdf(profile, ttDs, ttSol, "All", pdf2, out var err2), err2);
        Assert.True(OfficialDocumentPdfRenderer.ExportTeacherClassroomPlansPdf(profile, exDs, exSol, pdf3, out var err3), err3);
        Assert.True(OfficialDocumentPdfRenderer.ExportDutyRosterPdf(profile, duDs, duSol, pdf4, out var err4), err4);

        string[] pdfs = { pdf1, pdf2, pdf3, pdf4 };
        foreach (var p in pdfs)
        {
            var bytes = File.ReadAllBytes(p);
            Assert.True(bytes.Length > 800);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }

        Assert.True(DocxExporter.ExportStructuredPetitionDocx(profile, doc, docx1, out var docxErr1), docxErr1);
        var docxSections = new List<DocxTableSection>
        {
            new("Nöbet Çizelgesi", "Haftalık Dağılım", ExpectedDocxHeaders, new[] { (IReadOnlyList<string>)ExpectedDocxRow })
        };
        Assert.True(DocxExporter.ExportTabularDocumentDocx(
            profile,
            duDs.Title,
            duDs.EffectiveDate,
            docxSections,
            landscape: true,
            docx2,
            out var docxErr2), docxErr2);

        string[] docxFiles = { docx1, docx2 };
        foreach (var dx in docxFiles)
        {
            using var zip = ZipFile.OpenRead(dx);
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
            X = 80,
            Y = 560,
            Width = 800,
            Height = 120,
            Rotation = -5,
            Text = "Cumhuriyet Bayramı Kutlu Olsun",
            FontSize = 42,
            Bold = true,
            Underline = true,
            TextColor = "#FFFFFF",
            TextAlignment = "Center",
            ZIndex = 20
        });

        slide.Elements.Add(new CanvasElementData
        {
            Name = "Tablo",
            Type = ElementType.Table,
            X = 80,
            Y = 700,
            Width = 1760,
            Height = 300,
            FillColor = "#991B1B",
            StrokeColor = "#CBD5E1",
            StrokeWidth = 2,
            FontSize = 24,
            ZIndex = 21,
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

        var trCompare = CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
        foreach (var tpl in list)
        {
            var wDeck = SlideTemplateLibrary.BuildTemplate(tpl.Id, PagePreset.Presentation_16_9, profile);
            Assert.NotEmpty(wDeck);
            Assert.Equal(1920, wDeck[0].Width);
            Assert.Contains(wDeck[0].Elements, e => trCompare.IndexOf(e.Text ?? string.Empty, "Cumhuriyet Anadolu Lisesi", CompareOptions.IgnoreCase) >= 0);

            var a4Deck = SlideTemplateLibrary.BuildTemplate(tpl.Id, PagePreset.Poster_A4_Portrait, profile);
            Assert.Equal(1240, a4Deck[0].Width);
            Assert.Equal(1754, a4Deck[0].Height);
        }
    }

    [Fact]
    public void PptxHandler_FullOfficePackage_RoundTripsNotesRotationShapesTablesAndMimeTypes()
    {
        using var scope = new TempDirectoryScope("office_pptx_");
        var path = scope.Combine("office.pptx");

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
            X = 120,
            Y = 100,
            Width = 240,
            Height = 240,
            Rotation = 22.5,
            FillColor = "#F59E0B",
            StrokeColor = "#FFFFFF",
            StrokeWidth = 4,
            Text = "100. Yıl",
            FontSize = 32,
            Bold = true,
            Italic = true,
            Underline = true,
            TextAlignment = "Center",
            ZIndex = 1
        });
        s.Elements.Add(new CanvasElementData
        {
            Name = "Tablo",
            Type = ElementType.Table,
            X = 420,
            Y = 120,
            Width = 900,
            Height = 360,
            FillColor = "#0F172A",
            StrokeColor = "#CBD5E1",
            StrokeWidth = 2,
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
            X = 1400,
            Y = 120,
            Width = 320,
            Height = 320,
            ImageBase64 = Convert.ToBase64String(jpgData.ToArray()),
            ZIndex = 3
        });

        var deck = new List<SlideData> { s };
        Assert.True(PptxHandler.ExportPptx(deck, path, out var err), err);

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

        using var scope = new TempDirectoryScope("ot_v27_pet_");
        var pdfPath = scope.Combine("resmi.pdf");
        var docxPath = scope.Combine("resmi.docx");
        Assert.True(OfficialDocumentPdfRenderer.ExportOfficialPetitionPdf(profile, doc, pdfPath, showLogo: true, out var pdfErr), pdfErr);
        Assert.True(DocxExporter.ExportStructuredPetitionDocx(profile, doc, docxPath, out var err), err);

        using var zip = ZipFile.OpenRead(docxPath);
        using var sr = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
        var xml = sr.ReadToEnd();
        Assert.Contains("ATATÜRK ANADOLU LİSESİ MÜDÜRLÜĞÜNE", xml);
        Assert.Contains("Mehmet Demir", xml);
        Assert.Contains("12345678901", xml);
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
    public void OfficialDocumentPdfRenderer_ExportsBothTeacherPlansAndClassRoutingPdfs()
    {
        var ds = ExamSeatingDataset.CreateSample();
        var res = ExamSeatingSolver.Solve(ds.Halls, ds.Students, 42);
        Assert.True(res.Success);

        using var scope = new TempDirectoryScope("okul_kelebek_pdf_");
        var profile = new SchoolProfile { SchoolName = "Örnek Anadolu Lisesi", PrincipalName = "Müdür Adı" };
        var teacherPdf = scope.Combine("ogretmen_duzenleri.pdf");
        var classPdf = scope.Combine("sube_yonlendirme.pdf");

        Assert.True(OfficialDocumentPdfRenderer.ExportTeacherClassroomPlansPdf(profile, ds, res, teacherPdf, out var teacherErr), teacherErr);
        Assert.True(new FileInfo(teacherPdf).Length > 1000);

        Assert.True(OfficialDocumentPdfRenderer.ExportClassRoutingListsPdf(profile, ds, res, classPdf, out var routingErr), routingErr);
        Assert.True(new FileInfo(classPdf).Length > 1000);

        using var bmp1 = OfficialDocumentPdfRenderer.RenderExamHallPreviewBitmap(profile, ds, res, 0, false, 640);
        Assert.Equal(640, bmp1.Width);
        using var bmp2 = OfficialDocumentPdfRenderer.RenderExamClassRoutingPreviewBitmap(profile, ds, res, "9-A", 640);
        Assert.Equal(640, bmp2.Width);
    }

    [Fact]
    public void PetitionTemplate_TurkishPlaceholdersSinglePassAndCorruptStoreProtection()
    {
        var tpl = new PetitionTemplate
        {
            Name = "Test",
            BodyTemplate = "Sayın {{ÖĞRENCİ_ADI}}, not: {{ACIKLAMA}}, kurum: {{OKUL_ADI}}"
        };
        var keys = tpl.ExtractPlaceholders();
        Assert.Contains("ÖĞRENCİ_ADI", keys);
        Assert.Contains("ACIKLAMA", keys);
        Assert.Contains("OKUL_ADI", keys);

        var rendered = tpl.RenderStructured(new Dictionary<string, string>
        {
            ["ÖĞRENCİ_ADI"] = "{{ACIKLAMA}}",
            ["ACIKLAMA"] = "BİLİNMEMELİ",
            ["OKUL_ADI"] = "İzmir Fen Lisesi"
        });
        Assert.Equal("Sayın {{ACIKLAMA}}, not: BİLİNMEMELİ, kurum: İzmir Fen Lisesi", rendered.BodyText);

        using var scope = new TempDirectoryScope("okultoren_pet_");
        var storePath = scope.Combine("petitions.json");
        File.WriteAllText(storePath, "{ corrupt json !!!");
        var loaded = PetitionStore.LoadAll(scope.Path);
        Assert.NotEmpty(loaded);
        Assert.Equal("{ corrupt json !!!", File.ReadAllText(storePath));
    }

    [Fact]
    public void GradientThemePalettes_AllFivePresetsHaveExactFiveStopsAndCssNames()
    {
        Assert.Equal(5, GradientThemePalettes.All.Count);

        Assert.Equal("--gradient-indigo-hour", GradientThemePalettes.IndigoHour.CssVariableName);
        Assert.Equal(ExpectedIndigoStops, GradientThemePalettes.IndigoHour.Stops);

        Assert.Equal("--gradient-kyoto-dusk", GradientThemePalettes.KyotoDusk.CssVariableName);
        Assert.Equal(ExpectedKyotoStops, GradientThemePalettes.KyotoDusk.Stops);

        Assert.Equal("--gradient-aurora-field", GradientThemePalettes.AuroraField.CssVariableName);
        Assert.Equal(ExpectedAuroraStops, GradientThemePalettes.AuroraField.Stops);

        Assert.Equal("--gradient-fuji-morning", GradientThemePalettes.FujiMorning.CssVariableName);
        Assert.Equal(ExpectedFujiStops, GradientThemePalettes.FujiMorning.Stops);

        Assert.Equal("--gradient-shrine-gate", GradientThemePalettes.ShrineGate.CssVariableName);
        Assert.Equal(ExpectedShrineStops, GradientThemePalettes.ShrineGate.Stops);

        Assert.Equal("#FFF5EB", LoaderColorPalette.WarmEmber.PeakHex);
        Assert.Equal("#F4B886", LoaderColorPalette.WarmEmber.MidHex);
        Assert.Equal("#E86F3A", LoaderColorPalette.WarmEmber.TrailHex);
        Assert.Equal("#0A0A0A", LoaderColorPalette.WarmEmber.DefaultBackdropHex);
    }

    [Fact]
    public void TexturedGradientRenderer_RendersAllFivePresetsWithGradientAndTextureOverlay()
    {
        static int ColorDiff(SKColor a, SKColor b) =>
            Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

        foreach (var def in GradientThemePalettes.All)
        {
            using var textured = TexturedGradientRenderer.RenderToBitmap(def.Preset, 240, 320, textureOpacity: 1.0f, scale: 1.0f);
            using var plain = TexturedGradientRenderer.RenderToBitmap(def.Preset, 240, 320, textureOpacity: 0.0f, scale: 1.0f);

            Assert.Equal(240, textured.Width);
            Assert.Equal(320, textured.Height);

            var topStop = SKColor.Parse(def.Stops[0]);
            var midStop = SKColor.Parse(def.Stops[2]);
            var botStop = SKColor.Parse(def.Stops[4]);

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
        using var scope = new TempDirectoryScope("okul_texgrad_");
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

        var projPath = scope.Combine("tex.toren");
        var proj = new ProjectData { ProjectTitle = "TexTest", Slides = new List<SlideData> { slide } };
        Assert.True(ProjectSerializer.SaveProject(proj, projPath, out var saveErr), saveErr);
        Assert.True(ProjectSerializer.LoadProject(projPath, out var loaded, out var loadErr), loadErr);
        Assert.Equal(BackgroundFillMode.TexturedGradient, loaded.Slides[0].Background.Mode);
        Assert.Equal(TexturedGradientPreset.KyotoDusk, loaded.Slides[0].Background.GradientPreset);

        var pptxPath = scope.Combine("tex.pptx");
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

        foreach (var def in GradientThemePalettes.All)
        {
            var themeBeads = HarmonicLoaderMath.ComputeBeads(0.4, dots, radius, cycle, def.LoaderPalette);
            Assert.Equal(dots, themeBeads.Length);
        }
        var customPal = HarmonicLoaderMath.CreateCustomPalette(0x3B, 0x82, 0xF6, onDarkSurface: true);
        var customBeads = HarmonicLoaderMath.ComputeBeads(0.4, dots, radius, cycle, customPal);
        Assert.Equal(dots, customBeads.Length);
    }
}
