using System.IO.Compression;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;
using SkiaSharp;
using Xunit;

namespace OkulTorenStudio.Tests;

public class ImportParsersTests
{
    private static readonly string[] ExpectedTwoClasses = { "9-A", "10-B" };
    private static readonly string[] ExpectedThreeClasses = { "Hazırlık-A", "9-A", "11-B" };
    private static readonly string[] ExpectedTeacherGroupClasses = { "9-A", "10-A" };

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
        var teachers = TimetableDataset.ParseTeachersFromRows(teacherRows);
        Assert.Equal(2, teachers.Count);
        Assert.Equal("Matematik", teachers[0].Branch);
        Assert.Equal(5, teachers[1].MaxDailyHours);

        using var scope = new TempDirectoryScope("okul_xlsx_");
        var xlsxPath = scope.Combine("import.xlsx");
        using (var fs = new FileStream(xlsxPath, FileMode.Create, FileAccess.Write))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(zip, "[Content_Types].xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
            TestHelpers.WriteZipTextEntry(zip, "xl/sharedStrings.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
                "<si><t>Sınıf</t></si><si><t>No</t></si><si><t>Ad Soyad</t></si><si><t>11-A</t></si><si><t>Ali Öztürk</t></si></sst>");
            TestHelpers.WriteZipTextEntry(zip, "xl/worksheets/sheet1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                "<row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c></row>" +
                "<row r=\"2\"><c r=\"A2\" t=\"s\"><v>3</v></c><c r=\"C2\" t=\"inlineStr\"><is><t>Ali Öztürk</t></is></c></row>" +
                "<row r=\"3\"><c r=\"A3\" t=\"inlineStr\"><is><t>12-A</t></is></c><c r=\"B3\"><v>305</v></c><c r=\"C3\" t=\"s\"><v>4</v></c></row>" +
                "</sheetData></worksheet>");
        }

        var xlsxRows = TabularImportHelper.ReadRowsFromFile(xlsxPath);
        Assert.Equal(3, xlsxRows.Count);
        Assert.Equal(3, xlsxRows[1].Length);
        Assert.Equal(string.Empty, xlsxRows[1][1]);
        Assert.Equal("Ali Öztürk", xlsxRows[1][2]);
        Assert.Equal("305", xlsxRows[2][1]);

        var parsedXlsxStudents = ExamSeatingSolver.ParseStudentsFromRows(xlsxRows);
        Assert.Equal(2, parsedXlsxStudents.Count);
        Assert.Equal("11-A", parsedXlsxStudents[0].ClassName);
        Assert.Equal(12, parsedXlsxStudents[1].GradeLevel);
    }

    [Fact]
    public void TabularImportHelper_DecodesWindows1254TurkishAnsiCsv()
    {
        using var scope = new TempDirectoryScope("okul_cp1254_");
        var tmp = scope.Combine("cp1254.csv");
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

    [Fact]
    public void TabularImportHelper_HandlesSharedOpenLocksAndCorruptXlsxSafely()
    {
        using var scope = new TempDirectoryScope("okul_safeio_");
        var xlsxPath = scope.Combine("AcikListe.xlsx");
        var pdfPath = scope.Combine("AcikPdf.pdf");
        var corruptXlsxPath = scope.Combine("Bozuk.xlsx");
        var xxeXlsxPath = scope.Combine("Xxe.xlsx");

        using (var fs = new FileStream(xlsxPath, FileMode.Create, FileAccess.ReadWrite))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(zip, "xl/worksheets/sheet1.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
                "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" +
                "<row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>10-A</t></is></c><c r=\"B1\"><v>301</v></c><c r=\"C1\" t=\"inlineStr\"><is><t>Deniz Kaya</t></is></c></row>" +
                "</sheetData></worksheet>");
        }

        using (var doc = SKDocument.CreatePdf(pdfPath))
        using (var tf = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.Default)
        using (var paint = new SKPaint { Typeface = tf, TextSize = 11, Color = SKColors.Black })
        using (var c = doc.BeginPage(595, 842))
        {
            c.DrawText("11-B ; 505 ; Zeynep Arslan", 40, 80, paint);
            doc.EndPage();
            doc.Close();
        }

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

        File.WriteAllBytes(corruptXlsxPath, new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x11 });
        var corruptRows = TabularImportHelper.ReadRowsFromFile(corruptXlsxPath, out var cErr);
        Assert.Empty(corruptRows);
        Assert.False(string.IsNullOrWhiteSpace(cErr));
        Assert.Contains("Excel", cErr, StringComparison.OrdinalIgnoreCase);

        // XXE/DTD rejection regression
        using (var fs = new FileStream(xxeXlsxPath, FileMode.Create))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            TestHelpers.WriteZipTextEntry(zip, "xl/worksheets/sheet1.xml",
                "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY secret SYSTEM \"file:///etc/passwd\">]><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>&secret;</t></is></c></row></sheetData></worksheet>");
        }
        var xxeRows = TabularImportHelper.ReadRowsFromFile(xxeXlsxPath, out var xxeErr);
        Assert.Empty(xxeRows);
        Assert.False(string.IsNullOrWhiteSpace(xxeErr));
    }

    [Fact]
    public void PdfTableExtractor_And_SchoolListImportParser_ExtractEokulStudentsAndClasses()
    {
        using var scope = new TempDirectoryScope("okul_pdf_test_");
        var pdfPath = scope.Combine("Ogrenci_Listesi.pdf");

        using (var doc = SKDocument.CreatePdf(pdfPath))
        using (var typeface = SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.FromFamilyName("Liberation Sans") ?? SKTypeface.Default)
        using (var titlePaint = new SKPaint { Typeface = typeface, TextSize = 13, IsAntialias = true, Color = SKColors.Black })
        using (var cellPaint = new SKPaint { Typeface = typeface, TextSize = 10.5f, IsAntialias = true, Color = SKColors.Black })
        {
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
        Assert.Equal(ExpectedTwoClasses, classes);

        Assert.True(SchoolListImportParser.TryExtractClassFromFileName("11-C_OgrenciListesi.pdf", out var fnClass));
        Assert.Equal("11-C", fnClass);
    }

    [Fact]
    public void PdfTableExtractor_And_SchoolListImportParser_ExtractTeachers_AndDetectScannedPdf()
    {
        using var scope = new TempDirectoryScope("okul_tpdf_");
        var teacherPdf = scope.Combine("OgretmenListesi.pdf");
        var scannedPdf = scope.Combine("Taranmis.pdf");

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

    [Fact]
    public void TimetableImportParser_ParsesSectionedSummaryPdf_WithWrappedHeadersAndPrepClasses()
    {
        using var scope = new TempDirectoryScope("okul_tt_pdf_");
        var pdfPath = scope.Combine("ders_programi_ozeti_test.pdf");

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
        Assert.Equal(ExpectedThreeClasses, res.Classes);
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
        Assert.Equal(ExpectedThreeClasses, parsedClasses);
    }

    [Fact]
    public void TimetableImportParser_ParsesFlatCsvAndTeacherGrouped_AndRejectsStudentOrTeacherRosters()
    {
        var csvRows = TabularImportHelper.ParseDelimitedText(
            "Sınıf ; Ders Kodu ; Dersin Adı ; Haftalık Saat ; Dersin Öğretmeni\n" +
            "9A ; MAT6 ; Matematik ; 6 ; Kübra ERTAŞ\n" +
            "10-B ; TRH2 ; Tarih ; 2 ; Gizem KARABAL\n");
        Assert.True(TimetableImportParser.TryParse(csvRows, out var csvRes));
        Assert.Equal(ExpectedTwoClasses, csvRes.Classes);
        Assert.Equal(2, csvRes.Courses.Count);
        Assert.Equal(8, csvRes.TotalHours);

        var tGroupRows = TabularImportHelper.ParseDelimitedText(
            "Öğretmen: Dilek KAYA\n" +
            "Sınıf ; Ders ; Haftalık Saat\n" +
            "9-A ; Matematik ; 6\n" +
            "10-A ; Fizik ; 2\n");
        Assert.True(TimetableImportParser.TryParse(tGroupRows, out var tgRes));
        Assert.Equal(ExpectedTeacherGroupClasses, tgRes.Classes);
        Assert.Single(tgRes.Teachers);
        Assert.Equal("Dilek KAYA", tgRes.Teachers[0].Name);
        Assert.Equal("Matematik", tgRes.Teachers[0].InferredBranch);
        Assert.Equal(8, tgRes.Teachers[0].TotalWeeklyHours);

        var studentRows = TabularImportHelper.ParseDelimitedText(
            "9 / A Sınıfı Öğrenci Listesi\n" +
            "S.No ; Okul No ; Adı ; Soyadı ; Cinsiyeti\n" +
            "1 ; 1045 ; Çağla ; Öztürk ; K\n" +
            "2 ; 1046 ; İbrahim ; Güngör ; E\n");
        Assert.False(TimetableImportParser.TryParse(studentRows, out var sRes));
        Assert.False(sRes.HasTimetableData);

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
    public void TimetableImportParser_MergeFiles_CombinesMultiFileSchedulesAndInfersHoursPerDay()
    {
        using var scope = new TempDirectoryScope("okul_tt_merge_");
        var f1 = scope.Combine("class9.csv");
        var f2 = scope.Combine("class10.csv");

        File.WriteAllText(f1,
            "Sınıf;Ders Kodu;Dersin Adı;Haftalık Saat;Dersin Öğretmeni\n" +
            "9-A;MAT;Matematik;20;Ali Yılmaz\n" +
            "9-A;EDB;Edebiyat;20;Ayşe Kaya\n");
        File.WriteAllText(f2,
            "Sınıf;Ders Kodu;Dersin Adı;Haftalık Saat;Dersin Öğretmeni\n" +
            "10-A;FZK;Fizik;15;Mehmet Demir\n");

        var merged = TimetableImportParser.MergeFiles(new[] { f1, f2 }, out var warnings);
        Assert.Empty(warnings);
        Assert.True(merged.HasTimetableData);
        Assert.Equal(ExpectedTeacherGroupClasses, merged.Classes);
        Assert.Equal(55, merged.TotalHours);
        Assert.True(merged.SuggestedHoursPerDay >= 8);
    }
}
