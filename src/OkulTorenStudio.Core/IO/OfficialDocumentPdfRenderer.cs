using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Petition;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;
using SkiaSharp;

namespace OkulTorenStudio.Core.IO;

public static class OfficialDocumentPdfRenderer
{
    private static readonly float[] DisabledDashPattern = { 3f, 3f };
    private static readonly float[] ClassRoutingColWidths = { 30f, 58f, 150f, 145f, 102f, 38f };
    private static readonly string[] ClassRoutingHeaders = { "No", "Okul No", "Adı Soyadı", "Gideceği Derslik / Öğretmen", "Sıra / Konum", "Koltuk" };
    private static readonly float[] DoorListColWidths = { 34f, 118f, 64f, 170f, 68f, 69f };
    private static readonly string[] DoorListHeaders = { "Sıra", "Koltuk Yeri", "Okul No", "Adı Soyadı", "Sınıfı", "İmza" };

    private static SKBitmap RenderPreviewCore(int targetW, float pageW, float pageH, Action<SKCanvas> draw)
    {
        int w = Math.Max(1, targetW);
        int h = Math.Max(1, (int)Math.Round(w * (pageH / pageW)));
        var bmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        try
        {
            using var canvas = new SKCanvas(bmp);
            canvas.Clear(SKColors.White);
            canvas.Save();
            canvas.Scale(w / pageW, h / pageH);
            draw(canvas);
            canvas.Restore();
            return bmp;
        }
        catch
        {
            bmp.Dispose();
            throw;
        }
    }

    private static bool ExportPdfCore(string filePath, Action<SKDocument> renderPages, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            AtomicFileWriter.WriteWithTempFile(filePath, temp =>
            {
                using var fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None);
                using var wstream = new SKManagedWStream(fs, false);
                using var pdf = SKDocument.CreatePdf(wstream);
                if (pdf is null)
                    throw new IOException("PDF belgesi oluşturulamadı.");
                renderPages(pdf);
                pdf.Close();
            });
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "PDF dışa aktarılamadı: " + ex.Message;
            return false;
        }
    }

    // ──────────────────────────────────────────────────────────────
    // 1. RESMİ DİLEKÇE & BELGE (Single-source A4 Canvas + PDF)
    // ──────────────────────────────────────────────────────────────

    public static SKBitmap RenderPetitionA4PreviewBitmap(
        SchoolProfile profile,
        RenderedPetitionDocument doc,
        bool showLogo = true,
        int width = 794)
    {
        const float a4W = 595f;
        const float a4H = 842f;
        return RenderPreviewCore(
            Math.Clamp(width, 320, 1800),
            a4W,
            a4H,
            canvas => DrawFormalA4PetitionPage(canvas, a4W, a4H, profile, doc, showLogo, 0, 0, out _));
    }

    public static bool ExportOfficialPetitionPdf(
        SchoolProfile profile,
        RenderedPetitionDocument doc,
        string filePath,
        bool showLogo,
        out string errorMessage)
    {
        const float pageW = 595f;
        const float pageH = 842f;
        return ExportPdfCore(filePath, pdf =>
        {
            int page = 0;
            int nextLineIndex = 0;
            while (true)
            {
                using var canvas = pdf.BeginPage(pageW, pageH);
                canvas.Clear(SKColors.White);
                bool more = DrawFormalA4PetitionPage(canvas, pageW, pageH, profile, doc, showLogo, page, nextLineIndex, out int consumed);
                pdf.EndPage();
                if (!more || consumed == 0) break;
                nextLineIndex += consumed;
                page++;
                if (page > 20) break;
            }
        }, out errorMessage);
    }

    private static bool DrawFormalA4PetitionPage(
        SKCanvas canvas,
        float pageW,
        float pageH,
        SchoolProfile profile,
        RenderedPetitionDocument doc,
        bool showLogo,
        int pageIndex,
        int startLineIndex,
        out int totalLinesDrawn)
    {
        totalLinesDrawn = 0;
        const float marginX = 56f;
        const float marginTop = 48f;
        const float marginBottom = 46f;
        float contentW = pageW - marginX * 2f;

        using var hdrPaint = new SKPaint
        {
            Color = new SKColor(0x0F, 0x17, 0x2A),
            IsAntialias = true,
            Typeface = SlideRenderer.ResolveTypeface(null, true, false),
            TextSize = 12.2f
        };
        using var boldPaint = new SKPaint
        {
            Color = new SKColor(0x0F, 0x17, 0x2A),
            IsAntialias = true,
            Typeface = SlideRenderer.ResolveTypeface(null, true, false),
            TextSize = 10.6f
        };
        using var bodyPaint = new SKPaint
        {
            Color = new SKColor(0x1E, 0x29, 0x3B),
            IsAntialias = true,
            Typeface = SlideRenderer.ResolveTypeface(null, false, false),
            TextSize = 10.8f
        };
        using var mutedPaint = new SKPaint
        {
            Color = new SKColor(0x47, 0x55, 0x69),
            IsAntialias = true,
            Typeface = SlideRenderer.ResolveTypeface(null, false, false),
            TextSize = 9.5f
        };
        using var rulePaint = new SKPaint
        {
            Color = new SKColor(0xCB, 0xD5, 0xE1),
            StrokeWidth = 0.9f
        };

        float y = marginTop;

        if (pageIndex == 0)
        {
            var logoImg = showLogo ? DecodedImageCache.GetOrDecode(profile.LogoBase64) : null;
            if (logoImg is not null)
            {
                using var logoPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
                const float logoSize = 38f;
                var dest = new SKRect(pageW * 0.5f - logoSize * 0.5f, y, pageW * 0.5f + logoSize * 0.5f, y + logoSize);
                canvas.DrawImage(logoImg, dest, logoPaint);
                y += logoSize + 10f;
            }

            // Centered uppercase Makam Başlığı
            var hdrText = (doc.InstitutionHeader ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(hdrText) && profile.IsConfigured)
            {
                hdrText = $"{profile.SchoolName} MÜDÜRLÜĞÜNE";
            }
            foreach (var rawLine in hdrText.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var wline in WrapParagraph(rawLine.ToUpper(TurkishTextHelper.TrCulture), hdrPaint, contentW))
                {
                    float lw = hdrPaint.MeasureText(wline);
                    canvas.DrawText(wline, (pageW - lw) * 0.5f, y + 12f, hdrPaint);
                    y += 17f;
                }
            }

            y += 14f;
            canvas.DrawLine(marginX, y, pageW - marginX, y, rulePaint);
            y += 20f;

            // Left: Konu | Right: Tarih
            float subjEndY = y;
            if (!string.IsNullOrWhiteSpace(doc.DateLine))
            {
                string dText = doc.DateLine.Trim();
                float dw = bodyPaint.MeasureText(dText);
                canvas.DrawText(dText, pageW - marginX - dw, y, bodyPaint);
            }

            if (!string.IsNullOrWhiteSpace(doc.SubjectLine))
            {
                const string prefix = "Konu: ";
                float pw = boldPaint.MeasureText(prefix);
                canvas.DrawText(prefix, marginX, y, boldPaint);

                float availSubjW = contentW - pw - 105f;
                var subjLines = WrapParagraph(doc.SubjectLine, bodyPaint, Math.Max(180f, availSubjW));
                float sy = y;
                foreach (var sl in subjLines)
                {
                    canvas.DrawText(sl, marginX + pw, sy, bodyPaint);
                    sy += 15f;
                }
                subjEndY = Math.Max(y + 16f, sy);
            }
            else
            {
                subjEndY = y + 16f;
            }

            y = subjEndY + 18f;
        }
        else
        {
            canvas.DrawText($"{doc.DocumentTitle} (Devam - Sayfa {pageIndex + 1})", marginX, y + 10f, mutedPaint);
            y += 24f;
        }

        // Flatten body paragraphs into formatted lines with indent metadata
        var formattedLines = BuildPetitionLines(doc.BodyText, bodyPaint, contentW);
        const float lineStep = 17.2f;
        const float bottomReserveForSignature = 148f;

        int capacity = Math.Max(4, (int)((pageH - marginBottom - bottomReserveForSignature - y) / lineStep));
        int startIdx = Math.Clamp(startLineIndex, 0, formattedLines.Count);
        int endIdx = Math.Min(formattedLines.Count, startIdx + capacity);

        for (int i = startIdx; i < endIdx; i++)
        {
            var (text, indentPx) = formattedLines[i];
            if (!string.IsNullOrEmpty(text))
            {
                canvas.DrawText(text, marginX + indentPx, y, bodyPaint);
            }
            y += lineStep;
            totalLinesDrawn++;
        }

        bool hasMorePages = endIdx < formattedLines.Count;

        if (!hasMorePages)
        {
            float sigStartY = Math.Max(y + 24f, pageH - marginBottom - 122f);
            float sigColLeft = pageW - marginX - 185f;
            const float sigColWidth = 185f;

            if (!string.IsNullOrWhiteSpace(doc.DateLine))
            {
                float dw = mutedPaint.MeasureText(doc.DateLine);
                canvas.DrawText(doc.DateLine, sigColLeft + (sigColWidth - dw) * 0.5f, sigStartY, mutedPaint);
                sigStartY += 18f;
            }

            // İmza space / subtle guide
            const string signWord = "İmza";
            float sw = mutedPaint.MeasureText(signWord);
            canvas.DrawText(signWord, sigColLeft + (sigColWidth - sw) * 0.5f, sigStartY, mutedPaint);
            sigStartY += 26f;

            if (!string.IsNullOrWhiteSpace(doc.SignerName))
            {
                var nameLines = WrapParagraph(doc.SignerName, boldPaint, sigColWidth + 20f);
                foreach (var nl in nameLines)
                {
                    float nw = boldPaint.MeasureText(nl);
                    canvas.DrawText(nl, sigColLeft + (sigColWidth - nw) * 0.5f, sigStartY, boldPaint);
                    sigStartY += 15f;
                }
            }

            if (!string.IsNullOrWhiteSpace(doc.SignerTitle))
            {
                var titleLines = WrapParagraph(doc.SignerTitle, bodyPaint, sigColWidth + 20f);
                foreach (var tl in titleLines)
                {
                    float tw = bodyPaint.MeasureText(tl);
                    canvas.DrawText(tl, sigColLeft + (sigColWidth - tw) * 0.5f, sigStartY, bodyPaint);
                    sigStartY += 14f;
                }
            }

            // Bottom-left Adres / Ekler / İletişim
            if (!string.IsNullOrWhiteSpace(doc.FooterLeftText))
            {
                var footerLines = new List<string>();
                foreach (var raw in doc.FooterLeftText.Replace("\r\n", "\n").Split('\n'))
                {
                    footerLines.AddRange(WrapParagraph(raw, mutedPaint, contentW - 200f));
                }
                float fy = pageH - marginBottom - 18f - (footerLines.Count * 13.5f);
                fy = Math.Max(y + 18f, Math.Min(fy, pageH - marginBottom - 26f));
                foreach (var fl in footerLines.Take(4))
                {
                    canvas.DrawText(fl, marginX, fy, mutedPaint);
                    fy += 13.5f;
                }
            }
        }

        DrawFooter(canvas, pageW, pageH, profile, pageIndex + 1);
        return hasMorePages;
    }

    private static List<(string Line, float IndentPx)> BuildPetitionLines(string? bodyText, SKPaint paint, float maxWidth)
    {
        var result = new List<(string, float)>();
        if (string.IsNullOrWhiteSpace(bodyText)) return result;

        var paragraphs = bodyText.Replace("\r\n", "\n").Split('\n');
        foreach (var rawPara in paragraphs)
        {
            if (string.IsNullOrWhiteSpace(rawPara))
            {
                result.Add((string.Empty, 0f));
                continue;
            }

            bool isFormFieldLine = rawPara.Contains(':') && rawPara.IndexOf(':') < 28;
            float firstIndent = isFormFieldLine ? 0f : 26f;

            var words = rawPara.Split(' ');
            var line = string.Empty;
            bool first = true;

            foreach (var word in words)
            {
                float limit = first ? maxWidth - firstIndent : maxWidth;
                var candidate = string.IsNullOrEmpty(line) ? word : line + " " + word;
                if (paint.MeasureText(candidate) <= limit)
                {
                    line = candidate;
                }
                else
                {
                    result.Add((line, first ? firstIndent : 0f));
                    first = false;
                    line = word;
                }
            }
            if (!string.IsNullOrEmpty(line))
            {
                result.Add((line, first ? firstIndent : 0f));
            }
        }
        return result;
    }

    // ──────────────────────────────────────────────────────────────
    // 2. HAFTALIK DERS PROGRAMI (Single-source Landscape A4 + PDF)
    // ──────────────────────────────────────────────────────────────

    public static List<string> GetTimetablePageTargets(TimetableDataset ds, TimetableSolution sol, string? filterKey)
    {
        if (!string.IsNullOrWhiteSpace(filterKey) &&
            !string.Equals(filterKey, "All", StringComparison.OrdinalIgnoreCase))
        {
            return new List<string> { filterKey };
        }

        var classes = ds.Classes
            .Concat(sol.Placements.Select(p => p.ClassName))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => ExamSeatingSolver.ExtractGradeLevel(s))
            .ThenBy(s => s, TurkishTextHelper.TrIgnoreCase)
            .ToList();
        return classes.Count > 0 ? classes : new List<string> { "Genel" };
    }

    private sealed class TimetableLookup
    {
        public Dictionary<string, string> TeacherNames { get; } = new(StringComparer.Ordinal);
        public Dictionary<(string TeacherId, int Day, int Hour), TimetablePlacement> ByTeacherSlot { get; } = new();
        public Dictionary<(string ClassName, int Day, int Hour), TimetablePlacement> ByClassSlot { get; } = new();

        public TimetableLookup(TimetableDataset ds, TimetableSolution sol)
        {
            foreach (var t in ds.Teachers)
                TeacherNames.TryAdd(t.Id, t.Name);
            foreach (var p in sol.Placements)
            {
                ByTeacherSlot.TryAdd((p.TeacherId, p.Day, p.Hour), p);
                ByClassSlot.TryAdd((p.ClassName, p.Day, p.Hour), p);
            }
        }
    }

    public static SKBitmap RenderTimetablePreviewBitmap(
        SchoolProfile profile,
        TimetableDataset ds,
        TimetableSolution sol,
        string? filterKey = null,
        int pageIndex = 0,
        int width = 1040)
    {
        const float pageW = 842f;
        const float pageH = 595f;
        var targets = GetTimetablePageTargets(ds, sol, filterKey);
        int clamped = Math.Clamp(pageIndex, 0, Math.Max(0, targets.Count - 1));
        var lookup = new TimetableLookup(ds, sol);
        return RenderPreviewCore(
            Math.Clamp(width, 400, 1800),
            pageW,
            pageH,
            canvas => DrawTimetableSinglePage(canvas, pageW, pageH, profile, ds, lookup, targets[clamped], clamped + 1));
    }

    public static bool ExportTimetablePdf(
        SchoolProfile profile,
        TimetableDataset ds,
        TimetableSolution sol,
        string? filterKey,
        string filePath,
        out string errorMessage)
    {
        const float pageW = 842f;
        const float pageH = 595f;
        var targets = GetTimetablePageTargets(ds, sol, filterKey);
        var lookup = new TimetableLookup(ds, sol);
        return ExportPdfCore(filePath, pdf =>
        {
            for (int idx = 0; idx < targets.Count; idx++)
            {
                using var canvas = pdf.BeginPage(pageW, pageH);
                canvas.Clear(SKColors.White);
                DrawTimetableSinglePage(canvas, pageW, pageH, profile, ds, lookup, targets[idx], idx + 1);
                pdf.EndPage();
            }
        }, out errorMessage);
    }

    private static void DrawTimetableSinglePage(
        SKCanvas canvas,
        float pageW,
        float pageH,
        SchoolProfile profile,
        TimetableDataset ds,
        TimetableLookup lookup,
        string target,
        int pageNum)
    {
        bool isTeacherMode = target.StartsWith("Teacher:", StringComparison.OrdinalIgnoreCase);
        string targetId = isTeacherMode ? target["Teacher:".Length..] : target;
        string displayName = isTeacherMode
            ? $"ÖĞRETMEN DERS PROGRAMI — {lookup.TeacherNames.GetValueOrDefault(targetId, targetId).ToUpper(TurkishTextHelper.TrCulture)}"
            : $"SINIF HAFTALIK DERS PROGRAMI — {target.ToUpper(TurkishTextHelper.TrCulture)}";

        var homeroom = !isTeacherMode ? ds.GetHomeroomTeacher(target) : string.Empty;
        var subtitle = string.IsNullOrWhiteSpace(homeroom)
            ? ds.Title
            : (string.IsNullOrWhiteSpace(ds.Title) ? $"Sınıf Öğretmeni: {homeroom}" : $"{ds.Title} • Sınıf Öğretmeni: {homeroom}");
        float y = DrawOfficialHeader(canvas, pageW, profile, displayName, subtitle);

        int days = Math.Clamp(ds.NumDays, 1, 7);
        int hours = Math.Clamp(ds.HoursPerDay, 1, 14);
        const float marginX = 34f;
        float tableW = pageW - marginX * 2f;
        const float hourColW = 58f;
        float dayColW = (tableW - hourColW) / days;
        const float headerH = 26f;
        float availH = pageH - y - 78f;
        float rowH = Math.Clamp(availH / hours, 28f, 52f);

        using var hdrBg = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), Style = SKPaintStyle.Fill };
        using var rowHourBg = new SKPaint { Color = new SKColor(0xF1, 0xF5, 0xF9), Style = SKPaintStyle.Fill };
        using var emptyCellBg = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill };
        using var cellFillP = new SKPaint { Style = SKPaintStyle.Fill };
        using var cellBarP = new SKPaint { Style = SKPaintStyle.Fill };
        using var borderP = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        using var hdrTextP = new SKPaint { Color = SKColors.White, IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.5f };
        using var subjP = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.6f };
        using var subP = new SKPaint { Color = new SKColor(0x33, 0x41, 0x55), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 7.6f };
        using var hourP = new SKPaint { Color = new SKColor(0x33, 0x41, 0x55), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.8f };

        canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + headerH), hdrBg);
        canvas.DrawRect(new SKRect(marginX, y, marginX + hourColW, y + headerH), borderP);
        canvas.DrawText("Saat", marginX + 16f, y + 17f, hdrTextP);

        for (int d = 0; d < days; d++)
        {
            float cx = marginX + hourColW + d * dayColW;
            canvas.DrawRect(new SKRect(cx, y, cx + dayColW, y + headerH), borderP);
            string dName = TurkishTextHelper.DayNames[d % TurkishTextHelper.DayNames.Length];
            float tw = hdrTextP.MeasureText(dName);
            canvas.DrawText(dName, cx + (dayColW - tw) * 0.5f, y + 17f, hdrTextP);
        }
        y += headerH;

        for (int h = 0; h < hours; h++)
        {
            var hRect = new SKRect(marginX, y, marginX + hourColW, y + rowH);
            canvas.DrawRect(hRect, rowHourBg);
            canvas.DrawRect(hRect, borderP);
            string hLabel = $"{h + 1}. Ders";
            float hlw = hourP.MeasureText(hLabel);
            canvas.DrawText(hLabel, hRect.Left + (hourColW - hlw) * 0.5f, hRect.MidY + 3f, hourP);

            for (int d = 0; d < days; d++)
            {
                float cx = marginX + hourColW + d * dayColW;
                var cellRect = new SKRect(cx, y, cx + dayColW, y + rowH);

                TimetablePlacement? placement;
                if (isTeacherMode)
                    lookup.ByTeacherSlot.TryGetValue((targetId, d, h), out placement);
                else
                    lookup.ByClassSlot.TryGetValue((target, d, h), out placement);

                if (placement is not null)
                {
                    var (bgHex, accHex) = TimetableCourse.ResolveSubjectColors(placement.SubjectName, placement.ColorHex);
                    cellFillP.Color = SKColor.TryParse(bgHex, out var c1) ? c1 : new SKColor(0xEB, 0xF5, 0xFF);
                    cellBarP.Color = SKColor.TryParse(accHex, out var c2) ? c2 : new SKColor(0x1D, 0x4E, 0xD8);
                    canvas.DrawRect(cellRect, cellFillP);
                    canvas.DrawRect(new SKRect(cx, y, cx + 3f, y + rowH), cellBarP);

                    string line1 = SkiaTextHelper.FitTextWithEllipsis(placement.SubjectName, subjP, dayColW - 10f);
                    string line2 = isTeacherMode
                        ? SkiaTextHelper.FitTextWithEllipsis(placement.ClassName + (string.IsNullOrWhiteSpace(placement.RoomName) ? "" : $" • {placement.RoomName}"), subP, dayColW - 10f)
                        : SkiaTextHelper.FitTextWithEllipsis(lookup.TeacherNames.GetValueOrDefault(placement.TeacherId, "") + (string.IsNullOrWhiteSpace(placement.RoomName) ? "" : $" • {placement.RoomName}"), subP, dayColW - 10f);

                    canvas.DrawText(line1, cx + 6f, y + rowH * 0.43f, subjP);
                    canvas.DrawText(line2, cx + 6f, y + rowH * 0.78f, subP);
                }
                else
                {
                    canvas.DrawRect(cellRect, emptyCellBg);
                }

                canvas.DrawRect(cellRect, borderP);
            }
            y += rowH;
        }

        DrawApprovalSignature(canvas, pageW, pageH - 64f, profile);
        DrawFooter(canvas, pageW, pageH, profile, pageNum);
    }

    // ──────────────────────────────────────────────────────────────
    // 3. KELEBEK ORTAK SINAV OTURMA PLANI + KAPI LİSTESİ
    // ──────────────────────────────────────────────────────────────

    public static SKBitmap RenderExamHallPreviewBitmap(
        SchoolProfile profile,
        ExamSeatingDataset ds,
        ExamSeatingResult res,
        int hallIndex = 0,
        bool doorListMode = false,
        int width = 1040)
    {
        float pageW = doorListMode ? 595f : 842f;
        float pageH = doorListMode ? 842f : 595f;
        return RenderPreviewCore(Math.Clamp(width, 400, 1800), pageW, pageH, canvas =>
        {
            if (ds.Halls.Count > 0)
            {
                var hall = ds.Halls[Math.Clamp(hallIndex, 0, ds.Halls.Count - 1)];
                if (doorListMode)
                    DrawExamDoorListPage(canvas, pageW, pageH, profile, ds, res, hall, hallIndex + 1, 0, out _);
                else
                    DrawExamSeatingHallPage(canvas, pageW, pageH, profile, ds, res, hall, hallIndex + 1);
            }
        });
    }

    public static SKBitmap RenderExamClassRoutingPreviewBitmap(
        SchoolProfile profile,
        ExamSeatingDataset ds,
        ExamSeatingResult res,
        string className,
        int width = 760)
    {
        const float pageW = 595f;
        const float pageH = 842f;
        return RenderPreviewCore(Math.Clamp(width, 400, 1600), pageW, pageH, canvas =>
        {
            if (!string.IsNullOrWhiteSpace(className))
            {
                var entries = res.GetClassRoutingList(className, ds.Halls);
                DrawClassRoutingListPage(canvas, pageW, pageH, profile, ds, entries, className, 1, 0, out _);
            }
        });
    }

    /// <summary>
    /// Output 1: Öğretmenlere verilecek derslik oturma düzenleri PDF (Her derslik 1 yatay A4).
    /// </summary>
    public static bool ExportTeacherClassroomPlansPdf(
        SchoolProfile profile,
        ExamSeatingDataset ds,
        ExamSeatingResult res,
        string filePath,
        out string errorMessage)
    {
        if (ds.Halls.Count == 0)
        {
            errorMessage = "Dışa aktarılacak derslik bulunamadı.";
            return false;
        }
        return ExportPdfCore(filePath, pdf =>
        {
            int page = 1;
            foreach (var hall in ds.Halls)
            {
                using var canvas = pdf.BeginPage(842f, 595f);
                canvas.Clear(SKColors.White);
                DrawExamSeatingHallPage(canvas, 842f, 595f, profile, ds, res, hall, page++);
                pdf.EndPage();
            }
        }, out errorMessage);
    }

    /// <summary>
    /// Output 2: Şubelere verilecek öğrencilerin gitmeleri gereken derslik listeleri PDF (Her şube ayrı sayfa, dikey A4).
    /// </summary>
    public static bool ExportClassRoutingListsPdf(
        SchoolProfile profile,
        ExamSeatingDataset ds,
        ExamSeatingResult res,
        string filePath,
        out string errorMessage)
    {
        var classes = res.GetDistinctClasses();
        if (classes.Count == 0)
        {
            errorMessage = "Dışa aktarılacak öğrenci listesi bulunamadı.";
            return false;
        }
        return ExportPdfCore(filePath, pdf =>
        {
            int page = 1;
            foreach (var cls in classes)
            {
                var entries = res.GetClassRoutingList(cls, ds.Halls);
                int nextIdx = 0;
                do
                {
                    using var canvas = pdf.BeginPage(595f, 842f);
                    canvas.Clear(SKColors.White);
                    DrawClassRoutingListPage(canvas, 595f, 842f, profile, ds, entries, cls, page++, nextIdx, out int drawn);
                    pdf.EndPage();
                    if (drawn <= 0) break;
                    nextIdx += drawn;
                } while (nextIdx < entries.Count);
            }
        }, out errorMessage);
    }

    private static void DrawExamSeatingHallPage(
        SKCanvas canvas, float pageW, float pageH,
        SchoolProfile profile, ExamSeatingDataset ds, ExamSeatingResult res, ExamHall hall, int pageNum)
    {
        string teacherInfo = string.IsNullOrWhiteSpace(hall.TeacherName) ? string.Empty : $" • Öğretmen: {hall.TeacherName}";
        string subjectInfo = string.IsNullOrWhiteSpace(ds.SubjectName) ? string.Empty : $" • {ds.SubjectName}";
        string subtitle = $"{ds.ExamDate} • Saat: {ds.SessionTime}{subjectInfo} • Derslik: {hall.Name}{teacherInfo} • Düzen: {hall.LayoutSummary}";
        float y = DrawOfficialHeader(canvas, pageW, profile, (ds.ExamTitle + " — ÖĞRETMEN SINIF OTURMA DÜZENİ").ToUpper(TurkishTextHelper.TrCulture), subtitle);

        const float marginX = 32f;
        float boardW = pageW - marginX * 2f;
        using var boardBg = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), Style = SKPaintStyle.Fill };
        using var boardText = new SKPaint { Color = SKColors.White, IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.2f };
        canvas.DrawRoundRect(new SKRect(marginX + boardW * 0.22f, y, marginX + boardW * 0.78f, y + 20f), 5f, 5f, boardBg);
        string lbl = string.IsNullOrWhiteSpace(hall.TeacherName)
            ? "SINAV TAHTASI / ÖĞRETMEN MASASI (ÖN TARAF)"
            : $"SINAV TAHTASI / ÖĞRETMEN MASASI — {hall.TeacherName.ToUpper(TurkishTextHelper.TrCulture)}";
        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(lbl, boardText, boardW * 0.54f), pageW * 0.5f - Math.Min(boardText.MeasureText(lbl), boardW * 0.54f) * 0.5f, y + 13.5f, boardText);
        y += 28f;

        var colRows = hall.EffectiveColumnRows;
        int cols = Math.Max(1, colRows.Count);
        int maxRows = Math.Max(1, hall.MaxRows);
        int spd = hall.EffectiveSeatsPerDesk;

        float aisleGap = cols >= 5 ? 10f : 16f;
        float colW = (boardW - aisleGap * (cols - 1)) / cols;
        const float colHdrH = 16f;
        const float rowGap = 6f;
        float availH = pageH - y - colHdrH - 76f;
        float deskH = Math.Clamp((availH - rowGap * (maxRows - 1)) / maxRows, 24f, 68f);

        using var colHdrBg = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), Style = SKPaintStyle.Fill };
        using var colHdrText = new SKPaint { Color = new SKColor(0x1E, 0x29, 0x3B), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.2f };
        using var deskFrame = new SKPaint { Color = new SKColor(0x64, 0x74, 0x8B), Style = SKPaintStyle.Stroke, StrokeWidth = 1.0f, IsAntialias = true };
        using var cardBorder = new SKPaint { Color = new SKColor(0x94, 0xA3, 0xB8), Style = SKPaintStyle.Stroke, StrokeWidth = 0.75f, IsAntialias = true };
        using var disabledBg = new SKPaint { Color = new SKColor(0xF1, 0xF5, 0xF9), Style = SKPaintStyle.Fill };
        using var disabledDash = SKPathEffect.CreateDash(DisabledDashPattern, 0);
        using var disabledBorder = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f, PathEffect = disabledDash };
        using var seatFillP = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        using var emptySeatP = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };
        using var clsBadge = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = spd == 2 && cols >= 4 ? 7.2f : 8.2f };
        using var nameP = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = spd == 2 && cols >= 4 ? 7.4f : 8.4f };
        using var numP = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = spd == 2 && cols >= 4 ? 6.8f : 7.4f };

        var seats = new Dictionary<(int Col, int Row, int SeatIdx), ExamSeatAssignment>();
        foreach (var a in res.Assignments)
        {
            if (TurkishTextHelper.TrIgnoreCase.Equals(a.HallName, hall.Name))
                seats.TryAdd((a.Col, a.Row, a.SeatIndex), a);
        }
        var disabled = hall.BuildDisabledSeatSet();

        for (int c = 0; c < cols; c++)
        {
            float colX = marginX + c * (colW + aisleGap);
            var hdrRect = new SKRect(colX, y, colX + colW, y + colHdrH);
            canvas.DrawRoundRect(hdrRect, 4f, 4f, colHdrBg);
            string cLbl = $"{c + 1}. Sütun ({colRows[c]} sıra)";
            canvas.DrawText(cLbl, colX + (colW - colHdrText.MeasureText(cLbl)) * 0.5f, y + 11.2f, colHdrText);

            float startY = y + colHdrH + 4f;
            for (int r = 0; r < colRows[c]; r++)
            {
                float cy = startY + r * (deskH + rowGap);
                float innerGap = spd == 2 ? 3f : 0f;
                float seatW = (colW - innerGap * (spd - 1)) / spd;

                if (spd == 2)
                {
                    canvas.DrawRoundRect(new SKRect(colX - 1f, cy - 1f, colX + colW + 1f, cy + deskH + 1f), 5f, 5f, deskFrame);
                }

                for (int s = 0; s < spd; s++)
                {
                    float sx = colX + s * (seatW + innerGap);
                    var rect = new SKRect(sx, cy, sx + seatW, cy + deskH);

                    if (disabled.Contains((c, r, s)))
                    {
                        canvas.DrawRoundRect(rect, 4f, 4f, disabledBg);
                        canvas.DrawRoundRect(rect, 4f, 4f, disabledBorder);
                        const string disLbl = "—";
                        canvas.DrawText(disLbl, sx + (seatW - numP.MeasureText(disLbl)) * 0.5f, cy + deskH * 0.56f, numP);
                    }
                    else if (seats.TryGetValue((c, r, s), out var assign))
                    {
                        var (bgHex, _) = TimetableCourse.ResolveSubjectColors(assign.Student.ClassName, null);
                        seatFillP.Color = SKColor.TryParse(bgHex, out var parsed) ? parsed : new SKColor(0xEB, 0xF5, 0xFF);
                        canvas.DrawRoundRect(rect, 4f, 4f, seatFillP);
                        canvas.DrawRoundRect(rect, 4f, 4f, cardBorder);

                        string topTxt = assign.SeatNumber > 0 ? $"#{assign.SeatNumber} • {assign.Student.ClassName}" : assign.Student.ClassName;
                        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(topTxt, clsBadge, seatW - 8f), sx + 4f, cy + Math.Min(11f, deskH * 0.30f), clsBadge);
                        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(assign.Student.Name, nameP, seatW - 8f), sx + 4f, cy + deskH * 0.60f, nameP);
                        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis($"No: {assign.Student.Number}", numP, seatW - 8f), sx + 4f, cy + deskH - 4.5f, numP);
                    }
                    else
                    {
                        canvas.DrawRoundRect(rect, 4f, 4f, emptySeatP);
                        canvas.DrawRoundRect(rect, 4f, 4f, cardBorder);
                        string emptyLbl = spd == 2 ? (s == 0 ? "Boş (Sol)" : "Boş (Sağ)") : $"Sıra {r + 1} (Boş)";
                        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(emptyLbl, numP, seatW - 6f), sx + 4f, cy + deskH * 0.56f, numP);
                    }
                }
            }
        }

        DrawApprovalSignature(canvas, pageW, pageH - 64f, profile);
        DrawFooter(canvas, pageW, pageH, profile, pageNum);
    }

    private static void DrawClassRoutingListPage(
        SKCanvas canvas, float pageW, float pageH,
        SchoolProfile profile, ExamSeatingDataset ds, IReadOnlyList<ExamClassRoutingEntry> entries, string className, int pageNum,
        int startIndex, out int drawnCount)
    {
        drawnCount = 0;
        string contSuffix = startIndex > 0 ? " (Devam)" : string.Empty;
        string subjectInfo = string.IsNullOrWhiteSpace(ds.SubjectName) ? string.Empty : $" • {ds.SubjectName}";
        float y = DrawOfficialHeader(
            canvas, pageW, profile,
            $"SINAV DERSLİĞİ YÖNLENDİRME LİSTESİ — {className.ToUpper(TurkishTextHelper.TrCulture)}{contSuffix}",
            $"{ds.ExamTitle}{subjectInfo} • {ds.ExamDate} • Saat: {ds.SessionTime} ({entries.Count} Öğrenci)");

        const float marginX = 36f;
        float tableW = ClassRoutingColWidths.Sum();

        using var hdrBg = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), Style = SKPaintStyle.Fill };
        using var altBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };
        using var borderP = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f };
        using var hdrText = new SKPaint { Color = SKColors.White, IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.4f };
        using var rowText = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 8.3f };
        using var boldRowText = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.3f };

        const float rowH = 20f;
        canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + 22f), hdrBg);
        float x = marginX;
        for (int c = 0; c < ClassRoutingHeaders.Length; c++)
        {
            canvas.DrawRect(new SKRect(x, y, x + ClassRoutingColWidths[c], y + 22f), borderP);
            canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(ClassRoutingHeaders[c], hdrText, ClassRoutingColWidths[c] - 6f), x + 4f, y + 14.5f, hdrText);
            x += ClassRoutingColWidths[c];
        }
        y += 22f;

        for (int i = Math.Max(0, startIndex); i < entries.Count; i++)
        {
            if (y + rowH > pageH - 72f) break;
            var e = entries[i];
            if (drawnCount % 2 == 1) canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + rowH), altBg);

            string roomDisplay = string.IsNullOrWhiteSpace(e.TeacherName)
                ? e.HallName
                : $"{e.HallName} ({e.TeacherName})";
            string seatNo = e.SeatNumber > 0 ? $"#{e.SeatNumber}" : "-";
            string seqStr = (i + 1).ToString();

            x = marginX;
            for (int c = 0; c < 6; c++)
            {
                string val = c switch
                {
                    0 => seqStr,
                    1 => e.Student.Number,
                    2 => e.Student.Name,
                    3 => roomDisplay,
                    4 => e.DeskLabel,
                    _ => seatNo
                };
                canvas.DrawRect(new SKRect(x, y, x + ClassRoutingColWidths[c], y + rowH), borderP);
                var paint = c == 3 ? boldRowText : rowText;
                canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(val, paint, ClassRoutingColWidths[c] - 7f), x + 4f, y + 13.5f, paint);
                x += ClassRoutingColWidths[c];
            }
            y += rowH;
            drawnCount++;
        }

        DrawApprovalSignature(canvas, pageW, pageH - 64f, profile);
        DrawFooter(canvas, pageW, pageH, profile, pageNum);
    }

    private static void DrawExamDoorListPage(
        SKCanvas canvas, float pageW, float pageH,
        SchoolProfile profile, ExamSeatingDataset ds, ExamSeatingResult res, ExamHall hall, int pageNum,
        int startIndex, out int drawnCount)
    {
        drawnCount = 0;
        var list = res.GetDoorList(hall);
        string contSuffix = startIndex > 0 ? " (Devam)" : string.Empty;
        float y = DrawOfficialHeader(canvas, pageW, profile, $"KAPI ASKI LİSTESİ — {hall.DisplayTitle.ToUpper(TurkishTextHelper.TrCulture)}{contSuffix}",
            $"{ds.ExamTitle} • {ds.ExamDate} • Saat: {ds.SessionTime} ({list.Count} Öğrenci)");

        const float marginX = 36f;
        float tableW = DoorListColWidths.Sum();

        using var hdrBg = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), Style = SKPaintStyle.Fill };
        using var altBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };
        using var borderP = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f };
        using var hdrText = new SKPaint { Color = SKColors.White, IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 8.8f };
        using var rowText = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 8.5f };

        const float rowH = 20f;
        canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + 22f), hdrBg);
        float x = marginX;
        for (int c = 0; c < DoorListHeaders.Length; c++)
        {
            canvas.DrawRect(new SKRect(x, y, x + DoorListColWidths[c], y + 22f), borderP);
            canvas.DrawText(DoorListHeaders[c], x + 5f, y + 14.5f, hdrText);
            x += DoorListColWidths[c];
        }
        y += 22f;

        for (int i = Math.Max(0, startIndex); i < list.Count; i++)
        {
            if (y + rowH > pageH - 72f) break;
            var (order, label, st) = list[i];
            if (drawnCount % 2 == 1) canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + rowH), altBg);

            string orderStr = order.ToString();
            x = marginX;
            for (int c = 0; c < 6; c++)
            {
                string val = c switch
                {
                    0 => orderStr,
                    1 => label,
                    2 => st.Number,
                    3 => st.Name,
                    4 => st.ClassName,
                    _ => string.Empty
                };
                canvas.DrawRect(new SKRect(x, y, x + DoorListColWidths[c], y + rowH), borderP);
                canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(val, rowText, DoorListColWidths[c] - 8f), x + 4f, y + 13.5f, rowText);
                x += DoorListColWidths[c];
            }
            y += rowH;
            drawnCount++;
        }

        DrawApprovalSignature(canvas, pageW, pageH - 64f, profile);
        DrawFooter(canvas, pageW, pageH, profile, pageNum);
    }

    // ──────────────────────────────────────────────────────────────
    // 4. ÖĞRETMEN NÖBET ÇİZELGESİ (Single-source Landscape A4 + PDF)
    // ──────────────────────────────────────────────────────────────

    public static SKBitmap RenderDutyRosterPreviewBitmap(
        SchoolProfile profile,
        DutyRosterDataset ds,
        DutyRosterResult res,
        int width = 1040)
    {
        const float pageW = 842f;
        const float pageH = 595f;
        return RenderPreviewCore(
            Math.Clamp(width, 400, 1800),
            pageW,
            pageH,
            canvas => DrawDutyRosterPage(canvas, pageW, pageH, profile, ds, res));
    }

    public static bool ExportDutyRosterPdf(
        SchoolProfile profile,
        DutyRosterDataset ds,
        DutyRosterResult res,
        string filePath,
        out string errorMessage)
    {
        return ExportPdfCore(filePath, pdf =>
        {
            using var canvas = pdf.BeginPage(842f, 595f);
            canvas.Clear(SKColors.White);
            DrawDutyRosterPage(canvas, 842f, 595f, profile, ds, res);
            pdf.EndPage();
        }, out errorMessage);
    }

    private static void DrawDutyRosterPage(
        SKCanvas canvas, float pageW, float pageH,
        SchoolProfile profile, DutyRosterDataset ds, DutyRosterResult res)
    {
        float y = DrawOfficialHeader(canvas, pageW, profile, ds.Title.ToUpper(TurkishTextHelper.TrCulture),
            $"Yürürlük Tarihi: {ds.EffectiveDate} • Nöbet Dağılımı ({res.FilledSlots}/{res.TotalSlots})");

        int days = Math.Clamp(ds.NumDays, 1, 7);
        const float marginX = 36f;
        float tableW = pageW - marginX * 2f;
        const float locColW = 130f;
        float dayColW = (tableW - locColW) / days;
        const float headerH = 26f;
        int locs = Math.Max(1, ds.Locations.Count);
        float rowH = Math.Clamp((pageH - y - 92f) / locs, 34f, 64f);

        using var hdrBg = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), Style = SKPaintStyle.Fill };
        using var locBg = new SKPaint { Color = new SKColor(0xF1, 0xF5, 0xF9), Style = SKPaintStyle.Fill };
        using var altBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill };
        using var borderP = new SKPaint { Color = new SKColor(0xCB, 0xD5, 0xE1), Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        using var hdrText = new SKPaint { Color = SKColors.White, IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.5f };
        using var boldP = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.0f };
        using var subP = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 7.8f };

        canvas.DrawRect(new SKRect(marginX, y, marginX + tableW, y + headerH), hdrBg);
        canvas.DrawRect(new SKRect(marginX, y, marginX + locColW, y + headerH), borderP);
        canvas.DrawText("Nöbet Bölgesi", marginX + 10f, y + 17f, hdrText);
        for (int d = 0; d < days; d++)
        {
            float cx = marginX + locColW + d * dayColW;
            canvas.DrawRect(new SKRect(cx, y, cx + dayColW, y + headerH), borderP);
            string dName = TurkishTextHelper.DayNames[d % TurkishTextHelper.DayNames.Length];
            canvas.DrawText(dName, cx + (dayColW - hdrText.MeasureText(dName)) * 0.5f, y + 17f, hdrText);
        }
        y += headerH;

        var tBranch = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var t in ds.Teachers)
            tBranch.TryAdd(t.Id, t.Branch);

        var assignMap = new Dictionary<(int Day, string Location), DutyAssignment>();
        foreach (var a in res.Assignments)
            assignMap.TryAdd((a.Day, a.Location), a);

        for (int i = 0; i < ds.Locations.Count; i++)
        {
            var loc = ds.Locations[i];
            var lRect = new SKRect(marginX, y, marginX + locColW, y + rowH);
            canvas.DrawRect(lRect, locBg);
            canvas.DrawRect(lRect, borderP);
            canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(loc, boldP, locColW - 14f), marginX + 8f, lRect.MidY + 3.5f, boldP);

            for (int d = 0; d < days; d++)
            {
                float cx = marginX + locColW + d * dayColW;
                var cell = new SKRect(cx, y, cx + dayColW, y + rowH);
                if (i % 2 == 1) canvas.DrawRect(cell, altBg);

                if (assignMap.TryGetValue((d, loc), out var assign))
                {
                    string br = tBranch.GetValueOrDefault(assign.TeacherId, string.Empty);
                    canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(assign.TeacherName, boldP, dayColW - 12f), cx + 7f, y + rowH * 0.44f, boldP);
                    if (!string.IsNullOrWhiteSpace(br))
                        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis($"({br})", subP, dayColW - 12f), cx + 7f, y + rowH * 0.76f, subP);
                }
                canvas.DrawRect(cell, borderP);
            }
            y += rowH;
        }

        DrawApprovalSignature(canvas, pageW, pageH - 64f, profile);
        DrawFooter(canvas, pageW, pageH, profile, 1);
    }

    // ──────────────────────────────────────────────────────────────
    // Shared Official Header / Signature / Footer / Helpers
    // ──────────────────────────────────────────────────────────────

    private static float DrawOfficialHeader(SKCanvas canvas, float pageW, SchoolProfile profile, string title, string subtitle)
    {
        const float marginX = 34f;
        const float topY = 26f;
        float textX = marginX;

        var logoImg = DecodedImageCache.GetOrDecode(profile.LogoBase64);
        if (logoImg is not null)
        {
            using var logoPaint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
            const float logoSize = 38f;
            canvas.DrawImage(logoImg, new SKRect(marginX, topY, marginX + logoSize, topY + logoSize), logoPaint);
            textX = marginX + logoSize + 10f;
        }

        using var schoolP = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.0f };
        using var titleP = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 13.0f };
        using var subP = new SKPaint { Color = new SKColor(0x33, 0x41, 0x55), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 9.2f };
        using var lineP = new SKPaint { Color = new SKColor(0x1E, 0x3A, 0x8A), StrokeWidth = 1.4f };

        string topOrg;
        if (profile.IsConfigured)
        {
            string schoolUpper = (profile.SchoolName ?? string.Empty).Trim().ToUpper(TurkishTextHelper.TrCulture);
            string provUpper = (profile.Province ?? string.Empty).Trim().ToUpper(TurkishTextHelper.TrCulture);
            topOrg = string.IsNullOrWhiteSpace(provUpper)
                ? $"T.C. {schoolUpper} MÜDÜRLÜĞÜ"
                : $"T.C. {provUpper} VALİLİĞİ • {schoolUpper} MÜDÜRLÜĞÜ";
        }
        else
        {
            topOrg = "T.C. OKUL MÜDÜRLÜĞÜ";
        }
        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(topOrg, schoolP, pageW - textX - marginX), textX, topY + 10f, schoolP);
        canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(title, titleP, pageW - textX - marginX), textX, topY + 26f, titleP);
        if (!string.IsNullOrWhiteSpace(subtitle))
            canvas.DrawText(SkiaTextHelper.FitTextWithEllipsis(subtitle, subP, pageW - textX - marginX), textX, topY + 40f, subP);

        const float sepY = topY + 48f;
        canvas.DrawLine(marginX, sepY, pageW - marginX, sepY, lineP);
        return sepY + 12f;
    }

    private static void DrawApprovalSignature(SKCanvas canvas, float pageW, float topY, SchoolProfile profile)
    {
        float xCenter = pageW - 125f;
        using var nameP = new SKPaint { Color = new SKColor(0x0F, 0x17, 0x2A), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, true, false), TextSize = 9.2f };
        using var titleP = new SKPaint { Color = new SKColor(0x47, 0x55, 0x69), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 8.4f };

        string onay = "Uygundur • " + DateTime.Now.ToString("dd.MM.yyyy");
        canvas.DrawText(onay, xCenter - titleP.MeasureText(onay) * 0.5f, topY + 10f, titleP);
        string name = string.IsNullOrWhiteSpace(profile.PrincipalName) ? "Okul Müdürü" : profile.PrincipalName;
        canvas.DrawText(name, xCenter - nameP.MeasureText(name) * 0.5f, topY + 25f, nameP);
        string title = string.IsNullOrWhiteSpace(profile.PrincipalTitle) ? "Okul Müdürü" : profile.PrincipalTitle;
        canvas.DrawText(title, xCenter - titleP.MeasureText(title) * 0.5f, topY + 37f, titleP);
    }

    private static void DrawFooter(SKCanvas canvas, float pageW, float pageH, SchoolProfile profile, int pageNum)
    {
        const float marginX = 36f;
        using var lineP = new SKPaint { Color = new SKColor(0xE2, 0xE8, 0xF0), StrokeWidth = 0.8f };
        using var footP = new SKPaint { Color = new SKColor(0x64, 0x74, 0x8B), IsAntialias = true, Typeface = SlideRenderer.ResolveTypeface(null, false, false), TextSize = 8.0f };
        float y = pageH - 22f;
        canvas.DrawLine(marginX, y - 10f, pageW - marginX, y - 10f, lineP);
        string left = profile.IsConfigured ? $"{profile.SchoolName} • {profile.AcademicYear}" : "Okul Stüdyo Resmi Çıktı";
        canvas.DrawText(left, marginX, y, footP);
        string right = $"Sayfa {pageNum}";
        canvas.DrawText(right, pageW - marginX - footP.MeasureText(right), y, footP);
    }

    private static List<string> WrapParagraph(string text, SKPaint paint, float maxWidth) =>
        string.IsNullOrWhiteSpace(text) ? new List<string>() : SkiaTextHelper.WrapLines(text, paint, maxWidth);
}
