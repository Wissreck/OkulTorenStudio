using System.Globalization;
using System.Text;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class OfficialDocumentPdfRenderer
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly string[] DayNames = { "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar" };

    private static SKTypeface ResolveUnicodeTypeface(bool bold = false, bool italic = false)
    {
        var style = new SKFontStyle(
            bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
            SKFontStyleWidth.Normal,
            italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);

        var fm = SKFontManager.Default;
        foreach (var family in new[] { "DejaVu Sans", "Liberation Sans", "Noto Sans", "Segoe UI", "Arial", "Ubuntu", "Inter" })
        {
            var tf = fm.MatchFamily(family, style);
            if (tf is not null) return tf;
        }
        return SKTypeface.Default;
    }

    private static void DrawOfficialHeader(
        SKCanvas canvas,
        float pageW,
        float margin,
        SchoolProfile profile,
        string title,
        string subtitle)
    {
        float y = margin;
        float textLeft = margin;
        float rightEdge = pageW - margin;

        // Optional school logo on top-left
        if (!string.IsNullOrWhiteSpace(profile.LogoBase64))
        {
            try
            {
                var bytes = Convert.FromBase64String(profile.LogoBase64);
                using var logoBmp = SKBitmap.Decode(bytes);
                if (logoBmp is not null)
                {
                    const float box = 42f;
                    float scale = Math.Min(box / Math.Max(1, logoBmp.Width), box / Math.Max(1, logoBmp.Height));
                    float dw = logoBmp.Width * scale;
                    float dh = logoBmp.Height * scale;
                    using var lp = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                    canvas.DrawBitmap(logoBmp, new SKRect(margin, y - 4f, margin + dw, y - 4f + dh), lp);
                    textLeft = margin + dw + 12f;
                }
            }
            catch { }
        }

        using var tfRegular = ResolveUnicodeTypeface(bold: false);
        using var tfBold = ResolveUnicodeTypeface(bold: true);
        using var schoolPaint = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 9.5f, Color = new SKColor(0x47, 0x55, 0x69) };
        using var titlePaint = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 13.5f, Color = new SKColor(0x0F, 0x17, 0x2A) };
        using var subPaint = new SKPaint { IsAntialias = true, Typeface = tfRegular, TextSize = 9f, Color = new SKColor(0x47, 0x55, 0x69) };

        var schoolLine = profile.IsConfigured
            ? $"{profile.SchoolName.ToUpper(TrCulture)}{(string.IsNullOrWhiteSpace(profile.District) ? "" : $"  •  {profile.District}/{profile.Province}")}"
            : "T.C. MİLLÎ EĞİTİM BAKANLIĞI";

        canvas.DrawText(schoolLine, textLeft, y + 8f, schoolPaint);
        canvas.DrawText(title, textLeft, y + 24f, titlePaint);
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            canvas.DrawText(subtitle, textLeft, y + 37f, subPaint);
        }

        // Right-aligned date & academic year
        var yearText = string.IsNullOrWhiteSpace(profile.AcademicYear)
            ? SchoolProfile.GetDefaultAcademicYear()
            : profile.AcademicYear;
        var right1 = $"{yearText} Eğitim Yılı";
        var right2 = $"Tarih: {DateTime.Now:dd.MM.yyyy}";
        canvas.DrawText(right1, rightEdge - subPaint.MeasureText(right1), y + 10f, subPaint);
        canvas.DrawText(right2, rightEdge - subPaint.MeasureText(right2), y + 23f, subPaint);

        using var rulePaint = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), StrokeWidth = 1.4f };
        canvas.DrawLine(margin, y + 45f, rightEdge, y + 45f, rulePaint);
    }

    private static void DrawApprovalSignature(
        SKCanvas canvas,
        float pageW,
        float y,
        float margin,
        SchoolProfile profile,
        string? leftNote = null)
    {
        using var tfRegular = ResolveUnicodeTypeface(bold: false);
        using var tfBold = ResolveUnicodeTypeface(bold: true);
        using var pReg = new SKPaint { IsAntialias = true, Typeface = tfRegular, TextSize = 9.5f, Color = new SKColor(0x33, 0x41, 0x55) };
        using var pBold = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 10f, Color = new SKColor(0x0F, 0x17, 0x2A) };

        if (!string.IsNullOrWhiteSpace(leftNote))
        {
            canvas.DrawText(leftNote, margin, y + 14f, pReg);
        }

        float centerX = pageW - margin - 88f;
        var approval = "Uygundur";
        var dateLine = $"{DateTime.Now:dd.MM.yyyy}";
        var principalName = string.IsNullOrWhiteSpace(profile.PrincipalName) ? "........................" : profile.PrincipalName.Trim();
        var principalTitle = string.IsNullOrWhiteSpace(profile.PrincipalTitle) ? "Okul Müdürü" : profile.PrincipalTitle.Trim();

        canvas.DrawText(approval, centerX - pReg.MeasureText(approval) / 2f, y + 10f, pReg);
        canvas.DrawText(dateLine, centerX - pReg.MeasureText(dateLine) / 2f, y + 23f, pReg);
        canvas.DrawText(principalName, centerX - pBold.MeasureText(principalName) / 2f, y + 42f, pBold);
        canvas.DrawText(principalTitle, centerX - pReg.MeasureText(principalTitle) / 2f, y + 54f, pReg);
    }

    private static void DrawFooter(SKCanvas canvas, float pageW, float pageH, float margin, SchoolProfile profile, int pageNum)
    {
        using var tf = ResolveUnicodeTypeface();
        using var p = new SKPaint { IsAntialias = true, Typeface = tf, TextSize = 8f, Color = new SKColor(0x64, 0x74, 0x8B) };
        float y = pageH - 18f;

        var leftParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(profile.Phone)) leftParts.Add($"Tel: {profile.Phone}");
        if (!string.IsNullOrWhiteSpace(profile.Email)) leftParts.Add(profile.Email);
        if (!string.IsNullOrWhiteSpace(profile.Website)) leftParts.Add(profile.Website);
        var leftText = leftParts.Count > 0 ? string.Join("  •  ", leftParts) : "OkulTorenStudio Resmî Çıktı";
        canvas.DrawText(leftText, margin, y, p);

        var pg = $"Sayfa {pageNum}";
        canvas.DrawText(pg, pageW - margin - p.MeasureText(pg), y, p);
    }

    public static bool ExportOfficialPetitionPdf(
        SchoolProfile profile,
        string docTitle,
        string renderedHeader,
        string renderedBody,
        string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        using var fs = new FileStream(full, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);

        const float pageW = 595f;
        const float pageH = 842f;
        const float margin = 52f;
        float maxW = pageW - margin * 2;

        using var tfReg = ResolveUnicodeTypeface(bold: false);
        using var tfBold = ResolveUnicodeTypeface(bold: true);
        using var hdrPaint = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 12f, Color = new SKColor(0x0F, 0x17, 0x2A) };
        using var bodyPaint = new SKPaint { IsAntialias = true, Typeface = tfReg, TextSize = 10.5f, Color = new SKColor(0x1E, 0x29, 0x3B) };

        var bodyLines = WrapLines(renderedBody ?? string.Empty, bodyPaint, maxW);
        int idx = 0;
        int pageNum = 0;
        bool firstPage = true;

        while (idx < bodyLines.Count || firstPage)
        {
            pageNum++;
            using var canvas = doc.BeginPage(pageW, pageH);
            canvas.Clear(SKColors.White);

            float y = margin;
            if (firstPage)
            {
                if (!string.IsNullOrWhiteSpace(profile.LogoBase64))
                {
                    try
                    {
                        var bytes = Convert.FromBase64String(profile.LogoBase64);
                        using var logoBmp = SKBitmap.Decode(bytes);
                        if (logoBmp is not null)
                        {
                            float scale = Math.Min(44f / logoBmp.Width, 44f / logoBmp.Height);
                            float dw = logoBmp.Width * scale;
                            float dh = logoBmp.Height * scale;
                            using var lp = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                            canvas.DrawBitmap(logoBmp, new SKRect(margin, y, margin + dw, y + dh), lp);
                        }
                    }
                    catch { }
                }

                var hdrLines = (renderedHeader ?? string.Empty).Replace("\r\n", "\n").Split('\n');
                foreach (var hl in hdrLines)
                {
                    var t = hl.Trim();
                    if (t.Length == 0) continue;
                    float tw = hdrPaint.MeasureText(t);
                    canvas.DrawText(t, (pageW - tw) / 2f, y + 14f, hdrPaint);
                    y += 17f;
                }

                y = Math.Max(y + 8f, margin + 52f);
                using var rule = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), StrokeWidth = 1f };
                canvas.DrawLine(margin, y, pageW - margin, y, rule);
                y += 22f;
                firstPage = false;
            }

            while (idx < bodyLines.Count && y < pageH - margin - 26f)
            {
                canvas.DrawText(bodyLines[idx], margin, y, bodyPaint);
                y += 15.5f;
                idx++;
            }

            DrawFooter(canvas, pageW, pageH, margin, profile, pageNum);
            doc.EndPage();
        }

        doc.Close();
        return true;
    }

    public static bool ExportTimetablePdf(
        SchoolProfile profile,
        TimetableDataset ds,
        TimetableSolution sol,
        string scopeMode,
        string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        using var fs = new FileStream(full, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);
        const float pageW = 842f;
        const float pageH = 595f;
        const float margin = 36f;

        var teacherMap = ds.Teachers.ToDictionary(t => t.Id, t => t.Name);
        int pageNum = 0;

        bool includeClasses = !string.Equals(scopeMode, "Teachers", StringComparison.OrdinalIgnoreCase);
        bool includeTeachers = string.Equals(scopeMode, "Teachers", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(scopeMode, "All", StringComparison.OrdinalIgnoreCase);

        if (includeClasses)
        {
            foreach (var cls in ds.Classes)
            {
                pageNum++;
                int totalHrs = sol.Placements.Count(p => p.ClassName == cls);
                DrawTimetableMatrixPage(doc, pageW, pageH, margin, profile, ds,
                    $"{ds.Title} — {cls} Sınıfı",
                    $"Sınıf Ders Programı  •  Haftalık Toplam: {totalHrs} saat",
                    (d, h) =>
                    {
                        var p = sol.Placements.FirstOrDefault(x => x.ClassName == cls && x.Day == d && x.Hour == h);
                        if (p is null) return ("—", string.Empty);
                        var tName = teacherMap.TryGetValue(p.TeacherId, out var n) ? n : p.TeacherId;
                        var l2 = string.IsNullOrWhiteSpace(p.RoomName) ? tName : $"{tName} [{p.RoomName}]";
                        return (p.SubjectName, l2);
                    },
                    $"Sınıf: {cls}  •  Haftalık Ders Yükü: {totalHrs} saat",
                    pageNum);
            }
        }

        if (includeTeachers)
        {
            foreach (var t in ds.Teachers)
            {
                pageNum++;
                int totalHrs = sol.Placements.Count(p => p.TeacherId == t.Id);
                DrawTimetableMatrixPage(doc, pageW, pageH, margin, profile, ds,
                    $"{ds.Title} — {t.Name}",
                    $"Öğretmen Ders Programı{(string.IsNullOrWhiteSpace(t.Branch) ? "" : $" ({t.Branch})")}  •  Haftalık: {totalHrs} saat",
                    (d, h) =>
                    {
                        var p = sol.Placements.FirstOrDefault(x => x.TeacherId == t.Id && x.Day == d && x.Hour == h);
                        if (p is null) return ("—", string.Empty);
                        var l2 = string.IsNullOrWhiteSpace(p.RoomName) ? p.SubjectName : $"{p.SubjectName} [{p.RoomName}]";
                        return (p.ClassName, l2);
                    },
                    $"Öğretmen: {t.Name}  •  Haftalık Ders: {totalHrs} saat",
                    pageNum);
            }
        }

        if (pageNum == 0)
        {
            using var canvas = doc.BeginPage(pageW, pageH);
            canvas.Clear(SKColors.White);
            doc.EndPage();
        }

        doc.Close();
        return true;
    }

    private static void DrawTimetableMatrixPage(
        SKDocument doc,
        float pageW,
        float pageH,
        float margin,
        SchoolProfile profile,
        TimetableDataset ds,
        string pageTitle,
        string subtitle,
        Func<int, int, (string Line1, string Line2)> cellSelector,
        string leftNote,
        int pageNum)
    {
        using var canvas = doc.BeginPage(pageW, pageH);
        canvas.Clear(SKColors.White);
        DrawOfficialHeader(canvas, pageW, margin, profile, pageTitle, subtitle);

        using var tfReg = ResolveUnicodeTypeface(false);
        using var tfBold = ResolveUnicodeTypeface(true);
        using var thPaint = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 9.5f, Color = SKColors.White };
        using var c1Paint = new SKPaint { IsAntialias = true, Typeface = tfBold, TextSize = 9f, Color = new SKColor(0x0F, 0x17, 0x2A) };
        using var c2Paint = new SKPaint { IsAntialias = true, Typeface = tfReg, TextSize = 7.8f, Color = new SKColor(0x47, 0x55, 0x69) };
        using var borderPaint = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        using var hdrFill = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), Style = SKPaintStyle.Fill };
        using var zebraFill = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };

        float topY = margin + 56f;
        float tableW = pageW - margin * 2;
        int days = Math.Clamp(ds.NumDays, 1, 7);
        int hours = Math.Clamp(ds.HoursPerDay, 1, 14);
        float firstColW = 58f;
        float dayColW = (tableW - firstColW) / days;
        float hdrH = 26f;
        float availH = pageH - topY - 96f;
        float rowH = Math.Clamp((availH - hdrH) / hours, 24f, 44f);

        // Header Row
        canvas.DrawRect(margin, topY, tableW, hdrH, hdrFill);
        canvas.DrawRect(margin, topY, tableW, hdrH, borderPaint);
        canvas.DrawText("Saat", margin + 12f, topY + 17f, thPaint);
        for (int d = 0; d < days; d++)
        {
            float cx = margin + firstColW + d * dayColW;
            canvas.DrawLine(cx, topY, cx, topY + hdrH, borderPaint);
            var dn = DayNames[d % 7];
            canvas.DrawText(dn, cx + (dayColW - thPaint.MeasureText(dn)) / 2f, topY + 17f, thPaint);
        }

        // Body Rows
        float y = topY + hdrH;
        for (int h = 0; h < hours; h++)
        {
            if (h % 2 == 1) canvas.DrawRect(margin, y, tableW, rowH, zebraFill);
            canvas.DrawRect(margin, y, tableW, rowH, borderPaint);

            var hourLabel = $"{h + 1}. Ders";
            canvas.DrawText(hourLabel, margin + 8f, y + rowH * 0.58f, c1Paint);

            for (int d = 0; d < days; d++)
            {
                float cx = margin + firstColW + d * dayColW;
                canvas.DrawLine(cx, y, cx, y + rowH, borderPaint);
                var (l1, l2) = cellSelector(d, h);
                var fit1 = FitText(l1, c1Paint, dayColW - 10f);
                var fit2 = FitText(l2, c2Paint, dayColW - 10f);

                if (string.IsNullOrEmpty(fit2))
                {
                    canvas.DrawText(fit1, cx + 6f, y + rowH * 0.58f, c1Paint);
                }
                else
                {
                    canvas.DrawText(fit1, cx + 6f, y + rowH * 0.44f, c1Paint);
                    canvas.DrawText(fit2, cx + 6f, y + rowH * 0.78f, c2Paint);
                }
            }

            y += rowH;
        }

        DrawApprovalSignature(canvas, pageW, y + 12f, margin, profile, leftNote);
        DrawFooter(canvas, pageW, pageH, margin, profile, pageNum);
        doc.EndPage();
    }

    public static bool ExportExamSeatingPdf(
        SchoolProfile profile,
        ExamSeatingDataset ds,
        ExamSeatingResult res,
        string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        using var fs = new FileStream(full, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);
        using var tfReg = ResolveUnicodeTypeface(false);
        using var tfBold = ResolveUnicodeTypeface(true);

        int pageNum = 0;
        foreach (var hall in ds.Halls)
        {
            // PAGE 1: Visual Seating Chart (Landscape)
            pageNum++;
            const float lW = 842f, lH = 595f, lMargin = 34f;
            var seats = res.Assignments.Where(a => a.HallName == hall.Name).ToList();

            using (var canvas = doc.BeginPage(lW, lH))
            {
                canvas.Clear(SKColors.White);
                var sub = $"{ds.ExamDate}  {ds.SessionTime}  {(string.IsNullOrWhiteSpace(ds.SubjectName) ? "" : $"•  {ds.SubjectName}  ")}•  Doluluk: {seats.Count}/{hall.Capacity}";
                DrawOfficialHeader(canvas, lW, lMargin, profile, $"{ds.ExamTitle} — {hall.Name} Oturma Planı", sub);

                // Board bar
                float boardY = lMargin + 54f;
                using var boardFill = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };
                using var boardTxt = new SKPaint { Color = SKColors.White, Typeface = tfBold, TextSize = 9.5f, IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(lW * 0.28f, boardY, lW * 0.72f, boardY + 20f), 4f, 4f, boardFill);
                const string boardLbl = "TAHTA / ÖĞRETMEN / GÖZETMEN MASASI";
                canvas.DrawText(boardLbl, (lW - boardTxt.MeasureText(boardLbl)) / 2f, boardY + 13.5f, boardTxt);

                float gridTop = boardY + 30f;
                float gridW = lW - lMargin * 2;
                float gridH = lH - gridTop - 88f;
                int rows = Math.Max(1, hall.Rows);
                int cols = Math.Max(1, hall.Cols);
                const float gap = 8f;
                float cellW = (gridW - gap * (cols - 1)) / cols;
                float cellH = Math.Min(78f, (gridH - gap * (rows - 1)) / rows);

                using var cardBorder = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 1f, IsAntialias = true };
                using var cardBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill, IsAntialias = true };
                using var pCls = new SKPaint { Typeface = tfBold, TextSize = 8.5f, Color = new SKColor(0x1D, 0x4E, 0xD8), IsAntialias = true };
                using var pName = new SKPaint { Typeface = tfBold, TextSize = 9f, Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };
                using var pNo = new SKPaint { Typeface = tfReg, TextSize = 8f, Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };

                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        float x = lMargin + c * (cellW + gap);
                        float y = gridTop + r * (cellH + gap);
                        var rect = new SKRect(x, y, x + cellW, y + cellH);
                        canvas.DrawRoundRect(rect, 5f, 5f, cardBg);
                        canvas.DrawRoundRect(rect, 5f, 5f, cardBorder);

                        int order = r * cols + c + 1;
                        var seat = seats.FirstOrDefault(a => a.Row == r && a.Col == c);
                        if (seat is null)
                        {
                            var empty = $"#{order} (Boş)";
                            canvas.DrawText(empty, x + 8f, y + cellH * 0.55f, pNo);
                        }
                        else
                        {
                            using var strip = new SKPaint { Color = GradeColor(seat.Student.GradeLevel), IsAntialias = true };
                            canvas.DrawRoundRect(new SKRect(x, y, x + 4.5f, y + cellH), 2f, 2f, strip);

                            var topText = $"#{order} • {seat.Student.ClassName}";
                            var midText = FitText(seat.Student.Name, pName, cellW - 14f);
                            var botText = $"No: {seat.Student.Number}";
                            canvas.DrawText(FitText(topText, pCls, cellW - 14f), x + 9f, y + 14f, pCls);
                            canvas.DrawText(midText, x + 9f, y + cellH * 0.56f, pName);
                            canvas.DrawText(FitText(botText, pNo, cellW - 14f), x + 9f, y + cellH - 7f, pNo);
                        }
                    }
                }

                DrawApprovalSignature(canvas, lW, lH - 80f, lMargin, profile,
                    $"Salon Gözetmeni Ad Soyad / İmza: ..............................................   ({hall.Name})");
                DrawFooter(canvas, lW, lH, lMargin, profile, pageNum);
                doc.EndPage();
            }

            // PAGE 2+: Door Roster & Signature Sheet (Portrait)
            const float pW = 595f, pH = 842f, pMargin = 40f;
            var doorList = res.GetDoorList(hall);
            int idx = 0;

            while (idx < doorList.Count || doorList.Count == 0)
            {
                pageNum++;
                using var canvas = doc.BeginPage(pW, pH);
                canvas.Clear(SKColors.White);
                DrawOfficialHeader(canvas, pW, pMargin, profile,
                    $"{hall.Name} — Kapı ve Yoklama Listesi",
                    $"{ds.ExamTitle}  •  {ds.ExamDate} {ds.SessionTime}  •  Öğrenci: {doorList.Count}");

                float y = pMargin + 56f;
                float tableW = pW - pMargin * 2;
                float[] colWidths = { 34f, 92f, 64f, 185f, 58f, 82f };
                string[] headers = { "Sıra", "Koltuk", "Okul No", "Adı Soyadı", "Sınıf", "İmza" };

                using var hdrFill = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A) };
                using var zebra = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC) };
                using var border = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f };
                using var thP = new SKPaint { Typeface = tfBold, TextSize = 9f, Color = SKColors.White, IsAntialias = true };
                using var tdP = new SKPaint { Typeface = tfReg, TextSize = 9f, Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };

                const float hdrH = 22f;
                const float rowH = 20f;

                canvas.DrawRect(pMargin, y, tableW, hdrH, hdrFill);
                canvas.DrawRect(pMargin, y, tableW, hdrH, border);
                float hx = pMargin;
                for (int c = 0; c < headers.Length; c++)
                {
                    if (c > 0) canvas.DrawLine(hx, y, hx, y + hdrH, border);
                    canvas.DrawText(headers[c], hx + 5f, y + 14.5f, thP);
                    hx += colWidths[c];
                }
                y += hdrH;

                int rowNum = 0;
                while (idx < doorList.Count && y + rowH < pH - 92f)
                {
                    var item = doorList[idx];
                    if (rowNum % 2 == 1) canvas.DrawRect(pMargin, y, tableW, rowH, zebra);
                    canvas.DrawRect(pMargin, y, tableW, rowH, border);

                    string[] vals =
                    {
                        item.SeatOrder.ToString(),
                        item.SeatLabel,
                        item.Student.Number,
                        item.Student.Name,
                        item.Student.ClassName,
                        string.Empty
                    };

                    float cx = pMargin;
                    for (int c = 0; c < vals.Length; c++)
                    {
                        if (c > 0) canvas.DrawLine(cx, y, cx, y + rowH, border);
                        canvas.DrawText(FitText(vals[c], tdP, colWidths[c] - 8f), cx + 4f, y + 13.5f, tdP);
                        cx += colWidths[c];
                    }

                    y += rowH;
                    idx++;
                    rowNum++;
                }

                if (idx >= doorList.Count)
                {
                    DrawApprovalSignature(canvas, pW, Math.Min(y + 16f, pH - 84f), pMargin, profile,
                        $"Toplam Öğrenci: {doorList.Count}  •  Salon Gözetmeni İmza: ........................");
                }

                DrawFooter(canvas, pW, pH, pMargin, profile, pageNum);
                doc.EndPage();
                if (doorList.Count == 0) break;
            }
        }

        doc.Close();
        return true;
    }

    public static bool ExportDutyRosterPdf(
        SchoolProfile profile,
        DutyRosterDataset ds,
        DutyRosterResult res,
        string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var parent = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        using var fs = new FileStream(full, FileMode.Create, FileAccess.Write);
        using var doc = SKDocument.CreatePdf(fs);
        const float pageW = 842f;
        const float pageH = 595f;
        const float margin = 36f;

        using var tfReg = ResolveUnicodeTypeface(false);
        using var tfBold = ResolveUnicodeTypeface(true);

        using var canvas = doc.BeginPage(pageW, pageH);
        canvas.Clear(SKColors.White);
        DrawOfficialHeader(canvas, pageW, margin, profile, ds.Title,
            $"Yürürlük Tarihi: {ds.EffectiveDate}  •  {res.Message}");

        int days = Math.Clamp(ds.NumDays, 1, 7);
        int locs = Math.Max(1, ds.Locations.Count);
        float topY = margin + 56f;
        float tableW = pageW - margin * 2;
        float firstColW = 138f;
        float dayColW = (tableW - firstColW) / days;
        const float hdrH = 26f;
        float availH = pageH - topY - 128f;
        float rowH = Math.Clamp((availH - hdrH) / locs, 24f, 44f);

        using var hdrFill = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A) };
        using var zebraFill = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC) };
        using var border = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        using var thP = new SKPaint { Typeface = tfBold, TextSize = 9.5f, Color = SKColors.White, IsAntialias = true };
        using var tdBold = new SKPaint { Typeface = tfBold, TextSize = 9f, Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true };
        using var tdSub = new SKPaint { Typeface = tfReg, TextSize = 7.8f, Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true };

        canvas.DrawRect(margin, topY, tableW, hdrH, hdrFill);
        canvas.DrawRect(margin, topY, tableW, hdrH, border);
        canvas.DrawText("Nöbet Yeri", margin + 8f, topY + 17f, thP);
        for (int d = 0; d < days; d++)
        {
            float cx = margin + firstColW + d * dayColW;
            canvas.DrawLine(cx, topY, cx, topY + hdrH, border);
            var dn = DayNames[d % 7];
            canvas.DrawText(dn, cx + (dayColW - thP.MeasureText(dn)) / 2f, topY + 17f, thP);
        }

        var teacherBranches = ds.Teachers.ToDictionary(t => t.Id, t => t.Branch);
        float y = topY + hdrH;
        for (int r = 0; r < ds.Locations.Count; r++)
        {
            var loc = ds.Locations[r];
            if (r % 2 == 1) canvas.DrawRect(margin, y, tableW, rowH, zebraFill);
            canvas.DrawRect(margin, y, tableW, rowH, border);
            canvas.DrawText(FitText(loc, tdBold, firstColW - 12f), margin + 8f, y + rowH * 0.58f, tdBold);

            for (int d = 0; d < days; d++)
            {
                float cx = margin + firstColW + d * dayColW;
                canvas.DrawLine(cx, y, cx, y + rowH, border);
                var assign = res.Assignments.FirstOrDefault(a => a.Day == d && a.Location == loc);
                if (assign is null)
                {
                    canvas.DrawText("(Atanmadı)", cx + 6f, y + rowH * 0.58f, tdSub);
                }
                else
                {
                    teacherBranches.TryGetValue(assign.TeacherId, out var branch);
                    var fitName = FitText(assign.TeacherName, tdBold, dayColW - 10f);
                    if (string.IsNullOrWhiteSpace(branch))
                    {
                        canvas.DrawText(fitName, cx + 6f, y + rowH * 0.58f, tdBold);
                    }
                    else
                    {
                        canvas.DrawText(fitName, cx + 6f, y + rowH * 0.44f, tdBold);
                        canvas.DrawText(FitText(branch, tdSub, dayColW - 10f), cx + 6f, y + rowH * 0.78f, tdSub);
                    }
                }
            }
            y += rowH;
        }

        // Teacher counts summary line
        var counts = ds.Teachers
            .Select(t => $"{t.Name}: {res.Assignments.Count(a => a.TeacherId == t.Id)}")
            .ToList();
        var summaryLine = "Haftalık Nöbet Dağılımı: " + string.Join("  •  ", counts);
        var summaryWrapped = WrapLines(summaryLine, tdSub, tableW - 190f);
        float sy = y + 14f;
        foreach (var sl in summaryWrapped.Take(3))
        {
            canvas.DrawText(sl, margin, sy, tdSub);
            sy += 11f;
        }

        DrawApprovalSignature(canvas, pageW, Math.Min(y + 12f, pageH - 80f), margin, profile, null);
        DrawFooter(canvas, pageW, pageH, margin, profile, 1);
        doc.EndPage();
        doc.Close();
        return true;
    }

    private static SKColor GradeColor(int grade) => (grade % 4) switch
    {
        0 => new SKColor(0x02, 0x84, 0xC7),
        1 => new SKColor(0x25, 0x63, 0xEB),
        2 => new SKColor(0x05, 0x96, 0x69),
        _ => new SKColor(0x7C, 0x3A, 0xED)
    };

    private static string FitText(string text, SKPaint paint, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 8f) return string.Empty;
        if (paint.MeasureText(text) <= maxWidth) return text;
        var sb = new StringBuilder(text);
        while (sb.Length > 1 && paint.MeasureText(sb + "…") > maxWidth)
        {
            sb.Length--;
        }
        return sb.Length > 0 ? sb + "…" : string.Empty;
    }

    private static List<string> WrapLines(string text, SKPaint paint, float maxWidth)
    {
        var result = new List<string>();
        foreach (var rawPara in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrEmpty(rawPara))
            {
                result.Add(string.Empty);
                continue;
            }
            var words = rawPara.Split(' ');
            var current = new StringBuilder();
            foreach (var word in words)
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (paint.MeasureText(candidate) <= maxWidth || current.Length == 0)
                {
                    current.Clear();
                    current.Append(candidate);
                }
                else
                {
                    result.Add(current.ToString());
                    current.Clear();
                    current.Append(word);
                }
            }
            if (current.Length > 0) result.Add(current.ToString());
        }
        return result;
    }
}
