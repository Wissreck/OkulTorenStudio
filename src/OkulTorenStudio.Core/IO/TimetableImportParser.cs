using System.Globalization;
using System.Text.RegularExpressions;
using OkulTorenStudio.Core.School;
using OkulTorenStudio.Core.Timetable;

namespace OkulTorenStudio.Core.IO;

public sealed record ImportedTimetableCourse(
    string ClassName,
    string CourseCode,
    string SubjectName,
    int WeeklyHours,
    string TeacherName,
    string RoomName);

public sealed record ImportedTimetableTeacher(
    string Name,
    string InferredBranch,
    int TotalWeeklyHours,
    int SuggestedMaxDailyHours);

public sealed class TimetableImportResult
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    public string DetectedTitle { get; set; } = string.Empty;
    public List<string> Classes { get; } = new();
    public Dictionary<string, string> ClassHomeroomTeachers { get; } = new(TrIgnoreCase);
    public List<ImportedTimetableTeacher> Teachers { get; } = new();
    public List<ImportedTimetableCourse> Courses { get; } = new();
    public List<string> Rooms { get; } = new();
    public int SuggestedNumDays { get; set; } = 5;
    public int SuggestedHoursPerDay { get; set; } = 8;
    public int TotalHours => Courses.Sum(c => c.WeeklyHours);
    public int UnassignedTeacherCourseCount => Courses.Count(c => string.IsNullOrWhiteSpace(c.TeacherName));
    public bool HasTimetableData => Courses.Count > 0;

    public TimetableDataset ToDataset(string? fallbackTitle = null)
    {
        var title = !string.IsNullOrWhiteSpace(DetectedTitle)
            ? DetectedTitle.Trim()
            : (!string.IsNullOrWhiteSpace(fallbackTitle) ? fallbackTitle.Trim() : "Haftalık Ders Programı");

        var ds = new TimetableDataset
        {
            Title = title,
            NumDays = Math.Clamp(SuggestedNumDays, 1, 7),
            HoursPerDay = Math.Clamp(SuggestedHoursPerDay, 1, 12),
            Classes = Classes.ToList(),
            Rooms = Rooms.ToList()
        };

        foreach (var kv in ClassHomeroomTeachers)
        {
            ds.SetHomeroomTeacher(kv.Key, kv.Value);
        }

        var teacherIdByName = new Dictionary<string, string>(TrIgnoreCase);
        for (int i = 0; i < Teachers.Count; i++)
        {
            var src = Teachers[i];
            var tid = $"t{i + 1}";
            teacherIdByName[src.Name.Trim()] = tid;
            ds.Teachers.Add(new TimetableTeacher
            {
                Id = tid,
                Name = src.Name.Trim(),
                Branch = src.InferredBranch.Trim(),
                MaxDailyHours = Math.Clamp(src.SuggestedMaxDailyHours, 1, 12)
            });
        }

        foreach (var c in Courses)
        {
            string tid = string.Empty;
            if (!string.IsNullOrWhiteSpace(c.TeacherName))
            {
                teacherIdByName.TryGetValue(c.TeacherName.Trim(), out tid!);
                tid ??= string.Empty;
            }

            ds.Courses.Add(new TimetableCourse
            {
                ClassName = c.ClassName.Trim(),
                CourseCode = c.CourseCode.Trim(),
                SubjectName = c.SubjectName.Trim(),
                TeacherId = tid,
                RoomName = c.RoomName.Trim(),
                WeeklyHours = Math.Clamp(c.WeeklyHours, 1, 20),
                BlockSize = c.WeeklyHours >= 2 ? 2 : 1,
                BlockPattern = string.Empty
            });
        }

        return ds;
    }
}

public static partial class TimetableImportParser
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    private static readonly HashSet<string> PlaceholderTeachers = new(TrIgnoreCase)
    {
        "-", "—", "–", "Belirtilmemiş", "Atanmamış", "Yok", "Bilinmiyor", "Boş", "N/A", "YOK"
    };

    private static readonly HashSet<string> WrappedHeaderFragments = new(TrIgnoreCase)
    {
        "Haftalık", "Saat", "Haftalık Saat", "Ders", "Ders Kodu", "Dersin Adı", "Ders Adı",
        "Dersin Öğretmeni", "Ders Öğretmeni", "Öğretmeni", "Öğretmen", "Sınıf", "Şube",
        "Derslik", "S.No", "Sıra", "Sıra No", "Ders Saati"
    };

    private static readonly string[] SchoolTitleKeywords =
    {
        "LİSESİ", "LİSE", "ORTAOKULU", "ORTAOKUL", "İLKOKULU", "İLKOKUL",
        "OKULU", "KOLEJİ", "EĞİTİM KURUMU", "MESLEKİ", "ANADOLU", "FEN LİSESİ"
    };

    private static readonly string[] SecondaryBranchSkipSubjects =
    {
        "REHBERLİK VE YÖNLENDİRME", "REHBERLİK VE KARİYER", "REHBERLİK",
        "SOSYAL ETKİNLİK", "SINIF REHBERLİĞİ"
    };

    [GeneratedRegex(@"(?:Sınıf\s*/\s*Şube|Sınıfı?|Şube(?:si)?)\s*:\s*(?<val>.+?)(?=\s*(?:\||$|Sınıf\s*(?:Rehber\s*)?Öğretmen|Şube\s*(?:Rehber\s*)?Öğretmen|Rehber\s*Öğretmen|Danışman\s*Öğretmen|Toplam\s*(?:Ders\s*)?Saat))", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex ClassLabelRegex();

    [GeneratedRegex(@"(?:Sınıf\s*(?:Rehber\s*)?Öğretmen(?:i)?|Şube\s*(?:Rehber\s*)?Öğretmen(?:i)?|Rehber\s*Öğretmen(?:i)?|Danışman\s*Öğretmen(?:i)?)\s*:\s*(?<val>.+?)(?=\s*(?:\||$|Toplam\s*(?:Ders\s*)?Saat))", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex HomeroomLabelRegex();

    [GeneratedRegex(@"^(?:Öğretmen(?:i|\s+Adı(?:\s+Soyadı)?)?|Öğretmenin\s+Adı)\s*:\s*(?<val>.+?)(?=\s*(?:\||$|Branş|Alan|Toplam))", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex TeacherSectionRegex();

    [GeneratedRegex(@"(?:Toplam\s*(?:Ders\s*)?Saat(?:i)?)\s*:\s*(?<val>\d{1,3})", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex DeclaredHoursRegex();

    private sealed class HeaderSchema
    {
        public bool Active;
        public int HeaderColCount;
        public int ColSeq = -1;
        public int ColClass = -1;
        public int ColCode = -1;
        public int ColSubject = -1;
        public int ColHours = -1;
        public int ColTeacher = -1;
        public int ColRoom = -1;
        public bool HasCodeCol => ColCode >= 0;
        public bool HasTeacherCol => ColTeacher >= 0;
    }

    public static bool TryParse(IReadOnlyList<string[]> rows, out TimetableImportResult result, string? fileNameHint = null)
    {
        result = Parse(rows, fileNameHint);
        return result.HasTimetableData;
    }

    public static TimetableImportResult ParseFile(string filePath, out string? errorOrWarning)
    {
        var rows = TabularImportHelper.ReadRowsFromFile(filePath, out errorOrWarning);
        return Parse(rows, filePath);
    }

    public static TimetableImportResult MergeFiles(IEnumerable<string> filePaths, out List<string> warnings)
    {
        warnings = new List<string>();
        var merged = new TimetableImportResult();
        var seenClasses = new HashSet<string>(TrIgnoreCase);
        var seenRooms = new HashSet<string>(TrIgnoreCase);
        var seenCourses = new HashSet<string>(TrIgnoreCase);
        int maxDays = 5;
        int maxHoursPerDay = 8;

        foreach (var path in filePaths)
        {
            var single = ParseFile(path, out var err);
            if (!string.IsNullOrWhiteSpace(err))
                warnings.Add($"{Path.GetFileName(path)}: {err}");

            if (string.IsNullOrWhiteSpace(merged.DetectedTitle) && !string.IsNullOrWhiteSpace(single.DetectedTitle))
                merged.DetectedTitle = single.DetectedTitle;

            foreach (var cls in single.Classes)
            {
                if (seenClasses.Add(cls))
                    merged.Classes.Add(cls);
            }

            foreach (var kv in single.ClassHomeroomTeachers)
            {
                if (!string.IsNullOrWhiteSpace(kv.Value) && !merged.ClassHomeroomTeachers.ContainsKey(kv.Key))
                    merged.ClassHomeroomTeachers[kv.Key] = kv.Value;
            }

            foreach (var room in single.Rooms)
            {
                if (seenRooms.Add(room))
                    merged.Rooms.Add(room);
            }

            foreach (var course in single.Courses)
            {
                if (seenClasses.Add(course.ClassName))
                    merged.Classes.Add(course.ClassName);
                if (!string.IsNullOrWhiteSpace(course.RoomName) && seenRooms.Add(course.RoomName))
                    merged.Rooms.Add(course.RoomName);

                var cKey = $"{course.ClassName}|{course.CourseCode}|{course.SubjectName}|{course.TeacherName}|{course.WeeklyHours}";
                if (seenCourses.Add(cKey))
                    merged.Courses.Add(course);
            }

            if (single.HasTimetableData)
            {
                maxDays = Math.Max(maxDays, single.SuggestedNumDays);
                maxHoursPerDay = Math.Max(maxHoursPerDay, single.SuggestedHoursPerDay);
            }
        }

        FinalizeResult(merged, maxDays, maxHoursPerDay, declaredMaxClassHours: 0);
        return merged;
    }

    public static TimetableImportResult Parse(IReadOnlyList<string[]> rows, string? fileNameHint = null)
    {
        var result = new TimetableImportResult();
        if (rows.Count == 0) return result;

        var schema = new HeaderSchema();
        string? currentClass = null;
        string? currentTeacher = null;
        bool inNonTimetableTable = false;
        bool seenAnySectionOrTable = false;
        int maxDeclaredClassHours = 0;

        SchoolListImportParser.TryExtractClassFromFileName(fileNameHint, out var fileClassFallback);

        foreach (var rawRow in rows)
        {
            if (rawRow.Length == 0) continue;
            var trimmed = rawRow.Select(c => CollapseSpaces(c)).ToArray();
            var nonEmpty = trimmed.Where(c => c.Length > 0).ToArray();
            if (nonEmpty.Length == 0) continue;

            var joined = string.Join(" ", nonEmpty);

            // 1) Institutional title detection before any section or table header
            if (!seenAnySectionOrTable && nonEmpty.Length == 1 && string.IsNullOrWhiteSpace(result.DetectedTitle))
            {
                if (LooksLikeSchoolTitle(joined))
                {
                    result.DetectedTitle = joined;
                    continue;
                }
            }

            // 2) Section header detection (Sınıf / Öğretmen / Declared total hours)
            if (TryHandleSectionHeader(
                nonEmpty,
                joined,
                ref currentClass,
                ref currentTeacher,
                ref inNonTimetableTable,
                ref seenAnySectionOrTable,
                ref maxDeclaredClassHours,
                result))
            {
                continue;
            }

            // 3) Wrapped 1-cell header fragment (e.g. "Haftalık", "Saat")
            if (nonEmpty.Length == 1 && WrappedHeaderFragments.Contains(nonEmpty[0]))
            {
                seenAnySectionOrTable = true;
                continue;
            }

            // 4) Table header detection (supports wrapped headers AND detects non-timetable tables)
            if (TryDetectHeader(trimmed, nonEmpty, out var newSchema, out bool isNonTimetableHeader))
            {
                seenAnySectionOrTable = true;
                if (isNonTimetableHeader)
                {
                    inNonTimetableTable = true;
                    schema = new HeaderSchema();
                }
                else
                {
                    inNonTimetableTable = false;
                    schema = newSchema;
                }
                continue;
            }

            if (inNonTimetableTable) continue;
            if (IsNoiseOrFooterRow(nonEmpty, joined)) continue;

            // 5) Parse course row
            string? fallbackClass = !string.IsNullOrWhiteSpace(currentClass)
                ? currentClass
                : (!string.IsNullOrWhiteSpace(fileClassFallback) ? fileClassFallback : null);

            if (TryParseCourseRow(trimmed, nonEmpty, schema, fallbackClass, currentTeacher, out var course))
            {
                seenAnySectionOrTable = true;
                result.Courses.Add(course);
            }
        }

        FinalizeResult(result, suggestedDays: 5, minSuggestedHoursPerDay: 8, maxDeclaredClassHours);
        return result;
    }

    private static bool TryHandleSectionHeader(
        string[] nonEmpty,
        string joined,
        ref string? currentClass,
        ref string? currentTeacher,
        ref bool inNonTimetableTable,
        ref bool seenAnySectionOrTable,
        ref int maxDeclaredClassHours,
        TimetableImportResult result)
    {
        var joinedUpper = joined.ToUpper(TrCulture);

        // Explicitly treat e-Okul student / butterfly exam sections as non-timetable sections
        if (joinedUpper.Contains("ÖĞRENCİ LİSTESİ") || joinedUpper.Contains("KELEBEK"))
        {
            inNonTimetableTable = true;
            seenAnySectionOrTable = true;
            currentClass = null;
            currentTeacher = null;
            return true;
        }

        bool hasExplicitClassTag = false;
        string? detectedClass = null;
        string? detectedHomeroom = null;
        string? detectedTeacherSection = null;
        int declaredHours = 0;

        foreach (var cell in nonEmpty)
        {
            foreach (var seg in cell.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var cm = ClassLabelRegex().Match(seg);
                if (cm.Success)
                {
                    hasExplicitClassTag = true;
                    var rawCls = cm.Groups["val"].Value.Trim();
                    detectedClass = NormalizeOrKeepClassName(rawCls);
                }

                var hm = HomeroomLabelRegex().Match(seg);
                if (hm.Success)
                {
                    var rawHr = CollapseSpaces(hm.Groups["val"].Value);
                    if (!IsPlaceholderTeacher(rawHr))
                        detectedHomeroom = rawHr;
                }

                if (!cm.Success && !hm.Success)
                {
                    var tm = TeacherSectionRegex().Match(seg);
                    if (tm.Success)
                    {
                        var rawT = CollapseSpaces(tm.Groups["val"].Value);
                        if (!IsPlaceholderTeacher(rawT))
                            detectedTeacherSection = rawT;
                    }
                }

                var dhm = DeclaredHoursRegex().Match(seg);
                if (dhm.Success && int.TryParse(dhm.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dh) && dh is >= 1 and <= 80)
                {
                    declaredHours = Math.Max(declaredHours, dh);
                }
            }
        }

        if (hasExplicitClassTag && !string.IsNullOrWhiteSpace(detectedClass))
        {
            currentClass = detectedClass;
            currentTeacher = null;
            inNonTimetableTable = false;
            seenAnySectionOrTable = true;
            maxDeclaredClassHours = Math.Max(maxDeclaredClassHours, declaredHours);
            EnsureClass(result, detectedClass);
            if (!string.IsNullOrWhiteSpace(detectedHomeroom))
                result.ClassHomeroomTeachers[detectedClass] = detectedHomeroom;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(detectedTeacherSection))
        {
            currentTeacher = detectedTeacherSection;
            currentClass = null;
            inNonTimetableTable = false;
            seenAnySectionOrTable = true;
            return true;
        }

        // Standalone class header like "9 / A Sınıfı" or "10-B Şubesi" (max 2 cells, no lesson header words)
        if (nonEmpty.Length <= 2 &&
            !joinedUpper.Contains("DERS") &&
            !joinedUpper.Contains("ÖĞRENCİ") &&
            !joinedUpper.Contains("LİSTESİ") &&
            SchoolListImportParser.TryExtractClassFromSectionHeader(joined, out var standaloneClass))
        {
            currentClass = standaloneClass;
            currentTeacher = null;
            inNonTimetableTable = false;
            seenAnySectionOrTable = true;
            EnsureClass(result, standaloneClass);
            if (!string.IsNullOrWhiteSpace(detectedHomeroom))
                result.ClassHomeroomTeachers[standaloneClass] = detectedHomeroom;
            return true;
        }

        return false;
    }

    private static bool TryDetectHeader(
        string[] trimmed,
        string[] nonEmpty,
        out HeaderSchema schema,
        out bool isNonTimetableHeader)
    {
        schema = new HeaderSchema();
        isNonTimetableHeader = false;

        int colSeq = -1, colClass = -1, colCode = -1, colSubject = -1, colHours = -1, colTeacher = -1, colRoom = -1;
        bool hasRosterMarkers = false;
        bool hasBranchHeader = false;
        bool hasSplitFirstLast = false;

        for (int i = 0; i < trimmed.Length; i++)
        {
            var h = trimmed[i].Trim().ToUpper(TrCulture);
            if (h.Length == 0) continue;

            if (h is "OKUL NO" or "ÖĞRENCİ NO" or "OGRENCI NO" or "CİNSİYET" or "CİNSİYETİ" or "TC" or "T.C." or "T.C. KİMLİK" or "TC KİMLİK" or "KİMLİK NO")
            {
                hasRosterMarkers = true;
            }
            else if (h is "AD" or "ADI" or "SOYAD" or "SOYADI")
            {
                hasSplitFirstLast = true;
            }
            else if (h is "BRANŞ" or "BRANŞI" or "BRANS" or "ALAN" or "ALANI")
            {
                hasBranchHeader = true;
            }
            else if (h is "S.NO" or "S NO" or "SIRA" or "SIRA NO" or "SIRA NU")
            {
                colSeq = i;
            }
            else if (h is "SINIF" or "SINIFI" or "ŞUBE" or "ŞUBESİ" or "SUBE" or "SINIF/ŞUBE" or "SINIF / ŞUBE" or "CLASS" or "GRADE")
            {
                colClass = i;
            }
            else if (h is "DERS KODU" or "KOD" or "KODU" or "COURSE CODE" or "CODE")
            {
                colCode = i;
            }
            else if (h is "DERSİN ADI" or "DERSIN ADI" or "DERS ADI" or "DERSİ" or "DERS" or "SUBJECT" or "COURSE")
            {
                colSubject = i;
            }
            else if (h is "HAFTALIK SAAT" or "SAAT" or "DERS SAATİ" or "SAATİ" or "SAAT SAYISI" or "HS" or "H.S." or "WEEKLY HOURS" or "HOURS")
            {
                colHours = i;
            }
            else if (h is "DERSİN ÖĞRETMENİ" or "DERSIN ÖĞRETMENİ" or "DERS ÖĞRETMENİ" or "ÖĞRETMEN" or "ÖĞRETMENİ" or "ÖĞRETMEN ADI" or "ÖĞRETMEN ADI SOYADI" or "OGRETMEN" or "TEACHER")
            {
                colTeacher = i;
            }
            else if (h is "DERSLİK" or "DERSLIK" or "ODA" or "SALON" or "LABORATUVAR" or "LAB" or "ATÖLYE" or "ROOM")
            {
                colRoom = i;
            }
        }

        int timetableMatches = 0;
        if (colClass >= 0) timetableMatches++;
        if (colCode >= 0) timetableMatches++;
        if (colSubject >= 0) timetableMatches++;
        if (colHours >= 0) timetableMatches++;
        if (colTeacher >= 0) timetableMatches++;
        if (colRoom >= 0) timetableMatches++;

        bool hasCoreCourseColumn = colSubject >= 0 || colCode >= 0 || colHours >= 0;

        // Detect Student / Teacher rosters unambiguously
        if ((hasRosterMarkers || hasBranchHeader || hasSplitFirstLast) && !hasCoreCourseColumn)
        {
            isNonTimetableHeader = true;
            return true;
        }

        if (timetableMatches >= 2 && (hasCoreCourseColumn || (colClass >= 0 && colTeacher >= 0)))
        {
            schema = new HeaderSchema
            {
                Active = true,
                HeaderColCount = trimmed.Length,
                ColSeq = colSeq,
                ColClass = colClass,
                ColCode = colCode,
                ColSubject = colSubject,
                ColHours = colHours,
                ColTeacher = colTeacher,
                ColRoom = colRoom
            };
            return true;
        }

        if (TabularImportHelper.LooksLikeHeaderRow(trimmed) && !hasCoreCourseColumn)
        {
            isNonTimetableHeader = true;
            return true;
        }

        return false;
    }

    private static bool TryParseCourseRow(
        string[] trimmed,
        string[] nonEmpty,
        HeaderSchema schema,
        string? currentClass,
        string? currentTeacher,
        out ImportedTimetableCourse course)
    {
        course = new ImportedTimetableCourse(string.Empty, string.Empty, string.Empty, 0, string.Empty, string.Empty);

        // Path A: Direct column-mapped extraction when header layout matches row width and ColHours is valid
        if (schema.Active &&
            schema.ColSubject >= 0 &&
            schema.ColHours >= 0 &&
            trimmed.Length >= Math.Max(schema.ColSubject, schema.ColHours) + 1 &&
            Math.Abs(trimmed.Length - schema.HeaderColCount) <= 1)
        {
            var rawHours = GetCell(trimmed, schema.ColHours);
            var rawSubj = GetCell(trimmed, schema.ColSubject);
            if (TryParseHours(rawHours, out int mappedHours) && IsValidSubject(rawSubj))
            {
                var rawClass = schema.ColClass >= 0 ? GetCell(trimmed, schema.ColClass) : string.Empty;
                var cls = !string.IsNullOrWhiteSpace(rawClass)
                    ? NormalizeOrKeepClassName(rawClass)
                    : (currentClass ?? string.Empty);

                var code = schema.ColCode >= 0 ? GetCell(trimmed, schema.ColCode) : string.Empty;
                var rawTeacher = schema.ColTeacher >= 0 ? GetCell(trimmed, schema.ColTeacher) : (currentTeacher ?? string.Empty);
                var teacher = NormalizeTeacherName(rawTeacher);
                var room = schema.ColRoom >= 0 ? GetCell(trimmed, schema.ColRoom) : string.Empty;

                if (string.IsNullOrWhiteSpace(cls)) cls = "Genel";

                if (string.IsNullOrWhiteSpace(rawTeacher) || !IsAllDigits(rawTeacher))
                {
                    course = new ImportedTimetableCourse(cls, code, rawSubj, mappedHours, teacher, room);
                    return true;
                }
            }
        }

        // Path B: Structural fallback (handles PDF wrapped headers like [Code | Subject | Teacher] -> 4-col rows, or headerless summaries)
        var cells = nonEmpty.ToList();
        if (cells.Count == 0) return false;

        // Strip leading sequence index when a sequence column exists or 5+ cols start with an integer
        if (cells.Count >= 4 && IsAllDigits(cells[0].TrimEnd('.', ')')))
        {
            if (schema.ColSeq == 0 || cells.Count >= 5)
                cells.RemoveAt(0);
        }

        string cClass = string.Empty;
        string cCode = string.Empty;
        string cSubj = string.Empty;
        int cHours = 0;
        string cTeacher = string.Empty;
        string cRoom = string.Empty;
        bool parsed = false;

        if (cells.Count >= 5)
        {
            if (SchoolListImportParser.TryNormalizeClassToken(cells[0], out var cls0) && TryParseHours(cells[3], out int h3) && !IsAllDigits(cells[4]))
            {
                cClass = cls0; cCode = cells[1]; cSubj = cells[2]; cHours = h3; cTeacher = cells[4];
                cRoom = cells.Count > 5 ? cells[5] : string.Empty;
                parsed = true;
            }
            else if (SchoolListImportParser.TryNormalizeClassToken(cells[0], out cls0) && TryParseHours(cells[4], out int h4) && !IsAllDigits(cells[3]))
            {
                cClass = cls0; cCode = cells[1]; cSubj = cells[2]; cTeacher = cells[3]; cHours = h4;
                cRoom = cells.Count > 5 ? cells[5] : string.Empty;
                parsed = true;
            }
            else if (SchoolListImportParser.TryNormalizeClassToken(cells[0], out cls0) && TryParseHours(cells[2], out int h2) && !IsAllDigits(cells[3]))
            {
                cClass = cls0; cSubj = cells[1]; cHours = h2; cTeacher = cells[3]; cRoom = cells[4];
                parsed = true;
            }
            else if (!string.IsNullOrWhiteSpace(currentClass) && TryParseHours(cells[2], out int h2b) && !IsAllDigits(cells[3]))
            {
                cClass = currentClass; cCode = cells[0]; cSubj = cells[1]; cHours = h2b; cTeacher = cells[3]; cRoom = cells[4];
                parsed = true;
            }
        }
        else if (cells.Count == 4)
        {
            if (TryParseHours(cells[2], out int h2) && !IsAllDigits(cells[3]))
            {
                if (!schema.HasCodeCol && SchoolListImportParser.TryNormalizeClassToken(cells[0], out var cls0))
                {
                    cClass = cls0; cSubj = cells[1]; cHours = h2; cTeacher = cells[3];
                }
                else
                {
                    cClass = currentClass ?? (schema.Active ? "Genel" : string.Empty);
                    cCode = cells[0]; cSubj = cells[1]; cHours = h2; cTeacher = cells[3];
                }
                parsed = true;
            }
            else if (TryParseHours(cells[3], out int h3) && !IsAllDigits(cells[2]))
            {
                if (!schema.HasCodeCol && SchoolListImportParser.TryNormalizeClassToken(cells[0], out var cls0))
                {
                    cClass = cls0; cSubj = cells[1]; cTeacher = cells[2]; cHours = h3;
                }
                else
                {
                    cClass = currentClass ?? (schema.Active ? "Genel" : string.Empty);
                    cCode = cells[0]; cSubj = cells[1]; cTeacher = cells[2]; cHours = h3;
                }
                parsed = true;
            }
            else if (!string.IsNullOrWhiteSpace(currentClass) && TryParseHours(cells[1], out int h1) && !IsAllDigits(cells[0]) && !IsAllDigits(cells[2]))
            {
                cClass = currentClass; cSubj = cells[0]; cHours = h1; cTeacher = cells[2]; cRoom = cells[3];
                parsed = true;
            }
        }
        else if (cells.Count == 3 && (schema.Active || !string.IsNullOrWhiteSpace(currentClass) || !string.IsNullOrWhiteSpace(currentTeacher)))
        {
            if (!string.IsNullOrWhiteSpace(currentTeacher) && SchoolListImportParser.TryNormalizeClassToken(cells[0], out var clsT))
            {
                if (TryParseHours(cells[2], out int h2))
                {
                    cClass = clsT; cSubj = cells[1]; cHours = h2; cTeacher = currentTeacher;
                    parsed = true;
                }
                else if (TryParseHours(cells[1], out int h1))
                {
                    cClass = clsT; cSubj = cells[2]; cHours = h1; cTeacher = currentTeacher;
                    parsed = true;
                }
            }
            else if (TryParseHours(cells[1], out int h1) && !IsAllDigits(cells[0]) && !IsAllDigits(cells[2]))
            {
                cClass = currentClass ?? "Genel";
                cSubj = cells[0]; cHours = h1; cTeacher = cells[2];
                parsed = true;
            }
            else if (TryParseHours(cells[2], out int h2) && !IsAllDigits(cells[0]) && !IsAllDigits(cells[1]))
            {
                if (string.IsNullOrWhiteSpace(currentClass) && SchoolListImportParser.TryNormalizeClassToken(cells[0], out var clsC))
                {
                    cClass = clsC; cSubj = cells[1]; cHours = h2; cTeacher = currentTeacher ?? string.Empty;
                }
                else if (schema.HasCodeCol && !schema.HasTeacherCol)
                {
                    cClass = currentClass ?? "Genel";
                    cCode = cells[0]; cSubj = cells[1]; cHours = h2; cTeacher = currentTeacher ?? string.Empty;
                }
                else
                {
                    cClass = currentClass ?? "Genel";
                    cSubj = cells[0]; cTeacher = cells[1]; cHours = h2;
                }
                parsed = true;
            }
            else if (TryParseHours(cells[0], out int h0) && !IsAllDigits(cells[1]) && !IsAllDigits(cells[2]))
            {
                cClass = currentClass ?? "Genel";
                cHours = h0; cSubj = cells[1]; cTeacher = cells[2];
                parsed = true;
            }
        }
        else if (cells.Count == 2 && !string.IsNullOrWhiteSpace(currentClass))
        {
            if (TryParseHours(cells[1], out int h1) && !IsAllDigits(cells[0]))
            {
                cClass = currentClass; cSubj = cells[0]; cHours = h1; cTeacher = currentTeacher ?? string.Empty;
                parsed = true;
            }
        }
        else if (cells.Count == 1 && (schema.Active || !string.IsNullOrWhiteSpace(currentClass) || !string.IsNullOrWhiteSpace(currentTeacher)))
        {
            if (TryParseSingleCellCourseLine(cells[0], currentClass, currentTeacher, schema, out course))
                return true;
        }

        if (!parsed) return false;

        cClass = string.IsNullOrWhiteSpace(cClass) ? (currentClass ?? string.Empty) : cClass.Trim();
        cSubj = cSubj.Trim();
        cCode = cCode.Trim();
        cTeacher = NormalizeTeacherName(cTeacher);
        cRoom = cRoom.Trim();

        if (string.IsNullOrWhiteSpace(cClass) || cHours is < 1 or > 20 || !IsValidSubject(cSubj))
            return false;

        course = new ImportedTimetableCourse(cClass, cCode, cSubj, cHours, cTeacher, cRoom);
        return true;
    }

    private static bool TryParseSingleCellCourseLine(
        string line,
        string? currentClass,
        string? currentTeacher,
        HeaderSchema schema,
        out ImportedTimetableCourse course)
    {
        course = new ImportedTimetableCourse(string.Empty, string.Empty, string.Empty, 0, string.Empty, string.Empty);
        var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 3) return false;

        // Scan right-to-left so trailing numbers in subject names like "Sanat Eğitimi 2 2 Funda YAŞAR" keep "Sanat Eğitimi 2" intact.
        for (int i = tokens.Length - 1; i >= 1; i--)
        {
            if (!TryParseHours(tokens[i], out int hrs)) continue;

            var rightTokens = tokens[(i + 1)..];
            var teacherCandidate = string.Join(" ", rightTokens).Trim();
            if (rightTokens.Length > 0 && IsAllDigits(teacherCandidate)) continue;

            var leftTokens = tokens[..i];
            if (leftTokens.Length == 0) continue;

            string cls = currentClass ?? (schema.Active ? "Genel" : string.Empty);
            string code = string.Empty;
            int subjStart = 0;

            if (string.IsNullOrWhiteSpace(currentClass) && SchoolListImportParser.TryNormalizeClassToken(leftTokens[0], out var normCls))
            {
                cls = normCls;
                subjStart = 1;
            }
            if (subjStart < leftTokens.Length - 1 && LooksLikeCourseCode(leftTokens[subjStart]))
            {
                code = leftTokens[subjStart];
                subjStart++;
            }

            if (subjStart >= leftTokens.Length) continue;
            var subj = string.Join(" ", leftTokens[subjStart..]).Trim();
            if (!IsValidSubject(subj) || string.IsNullOrWhiteSpace(cls)) continue;

            var teacher = rightTokens.Length > 0
                ? NormalizeTeacherName(teacherCandidate)
                : NormalizeTeacherName(currentTeacher);

            course = new ImportedTimetableCourse(cls, code, subj, hrs, teacher, string.Empty);
            return true;
        }

        return false;
    }

    private static void FinalizeResult(TimetableImportResult result, int suggestedDays, int minSuggestedHoursPerDay, int declaredMaxClassHours)
    {
        // Collect unique classes from both section headers and course rows, ordered cleanly (Hazırlık/0 -> 1..12)
        var uniqueClasses = new HashSet<string>(TrIgnoreCase);
        foreach (var c in result.Classes)
            if (!string.IsNullOrWhiteSpace(c)) uniqueClasses.Add(c.Trim());
        foreach (var course in result.Courses)
            if (!string.IsNullOrWhiteSpace(course.ClassName)) uniqueClasses.Add(course.ClassName.Trim());

        var orderedClasses = uniqueClasses
            .OrderBy(c => ExamSeatingSolver.ExtractGradeLevel(c))
            .ThenBy(c => c, TrIgnoreCase)
            .ToList();
        result.Classes.Clear();
        result.Classes.AddRange(orderedClasses);

        // Collect unique rooms
        var uniqueRooms = new HashSet<string>(TrIgnoreCase);
        foreach (var r in result.Rooms)
            if (!string.IsNullOrWhiteSpace(r)) uniqueRooms.Add(r.Trim());
        foreach (var course in result.Courses)
            if (!string.IsNullOrWhiteSpace(course.RoomName)) uniqueRooms.Add(course.RoomName.Trim());

        var orderedRooms = uniqueRooms.OrderBy(r => r, TrIgnoreCase).ToList();
        result.Rooms.Clear();
        result.Rooms.AddRange(orderedRooms);

        // Compute class weekly hour loads to determine daily hours grid
        int maxClassLoad = declaredMaxClassHours;
        foreach (var grp in result.Courses.GroupBy(c => c.ClassName, TrIgnoreCase))
            maxClassLoad = Math.Max(maxClassLoad, grp.Sum(x => x.WeeklyHours));

        int days = Math.Clamp(suggestedDays, 1, 7);
        int hoursPerDay = maxClassLoad > 0
            ? Math.Clamp((int)Math.Ceiling(maxClassLoad / (double)days), 6, 12)
            : Math.Clamp(minSuggestedHoursPerDay, 6, 12);
        hoursPerDay = Math.Max(hoursPerDay, Math.Clamp(minSuggestedHoursPerDay, 6, 12));
        if (maxClassLoad > 0 && maxClassLoad <= days * 8)
            hoursPerDay = 8;

        result.SuggestedNumDays = days;
        result.SuggestedHoursPerDay = hoursPerDay;

        // Deduplicate teachers and infer primary branch per teacher
        var teacherStats = new Dictionary<string, Dictionary<string, int>>(TrIgnoreCase);
        var teacherTotalHours = new Dictionary<string, int>(TrIgnoreCase);
        var teacherCanonicalName = new Dictionary<string, string>(TrIgnoreCase);

        foreach (var course in result.Courses)
        {
            if (string.IsNullOrWhiteSpace(course.TeacherName)) continue;
            var tName = course.TeacherName.Trim();
            teacherCanonicalName.TryAdd(tName, tName);
            teacherTotalHours[tName] = teacherTotalHours.GetValueOrDefault(tName) + course.WeeklyHours;

            if (!teacherStats.TryGetValue(tName, out var subjDict))
            {
                subjDict = new Dictionary<string, int>(TrIgnoreCase);
                teacherStats[tName] = subjDict;
            }
            subjDict[course.SubjectName] = subjDict.GetValueOrDefault(course.SubjectName) + course.WeeklyHours;
        }

        result.Teachers.Clear();
        foreach (var tKey in teacherCanonicalName.Keys.OrderBy(k => k, TrIgnoreCase))
        {
            var canonical = teacherCanonicalName[tKey];
            int totalH = teacherTotalHours.GetValueOrDefault(tKey);
            var branch = InferTeacherBranch(teacherStats[tKey]);
            int maxDaily = Math.Clamp(Math.Max(6, (int)Math.Ceiling(totalH / (double)days)), 6, hoursPerDay);
            result.Teachers.Add(new ImportedTimetableTeacher(canonical, branch, totalH, maxDaily));
        }
    }

    private static string InferTeacherBranch(Dictionary<string, int> subjectHours)
    {
        if (subjectHours.Count == 0) return string.Empty;

        var primaryCandidates = subjectHours
            .Where(kv => !IsSecondaryBranchSubject(kv.Key))
            .ToList();

        var pool = primaryCandidates.Count > 0 ? primaryCandidates : subjectHours.ToList();
        var best = pool
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, TrIgnoreCase)
            .First()
            .Key
            .Trim();

        if (best.Length > 28 && best.Contains('/'))
        {
            var firstSeg = best.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(firstSeg))
                return firstSeg;
        }

        return best;
    }

    private static bool IsSecondaryBranchSubject(string subject)
    {
        var up = subject.Trim().ToUpper(TrCulture);
        return SecondaryBranchSkipSubjects.Any(s => up.Equals(s, StringComparison.Ordinal) || up.StartsWith(s + " ", StringComparison.Ordinal));
    }

    private static void EnsureClass(TimetableImportResult result, string className)
    {
        if (!result.Classes.Contains(className, TrIgnoreCase))
            result.Classes.Add(className);
    }

    private static string NormalizeOrKeepClassName(string raw)
    {
        var clean = CollapseSpaces(raw);
        if (SchoolListImportParser.TryNormalizeClassToken(clean, out var norm))
            return norm;
        return clean;
    }

    private static string NormalizeTeacherName(string? raw)
    {
        var clean = CollapseSpaces(raw);
        if (string.IsNullOrWhiteSpace(clean) || IsPlaceholderTeacher(clean) || IsAllDigits(clean))
            return string.Empty;
        return clean;
    }

    private static bool IsPlaceholderTeacher(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        return PlaceholderTeachers.Contains(value.Trim());
    }

    private static bool LooksLikeSchoolTitle(string line)
    {
        var up = line.ToUpper(TrCulture);
        if (up.StartsWith("T.C.", StringComparison.Ordinal) ||
            up.Contains("DERS PROGRAMI ÖZETİ", StringComparison.Ordinal) ||
            up.Contains("HAFTALIK DERS PROGRAMI", StringComparison.Ordinal))
        {
            return false;
        }
        return SchoolTitleKeywords.Any(k => up.Contains(k, StringComparison.Ordinal));
    }

    private static bool LooksLikeCourseCode(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length is < 2 or > 10) return false;
        int upperOrDigitOrDot = 0;
        int lower = 0;
        foreach (char ch in token)
        {
            if (char.IsUpper(ch) || char.IsDigit(ch) || ch == '.') upperOrDigitOrDot++;
            else if (char.IsLower(ch)) lower++;
        }
        return (upperOrDigitOrDot >= 2 && lower == 0)
            || (lower == 1 && token.Contains('ı') && upperOrDigitOrDot >= 3);
    }

    private static bool IsValidSubject(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.Length < 2 || !t.Any(char.IsLetter)) return false;
        var up = t.ToUpper(TrCulture);
        if (WrappedHeaderFragments.Contains(t)) return false;
        if (up.StartsWith("TOPLAM", StringComparison.Ordinal) ||
            up.StartsWith("GENEL TOPLAM", StringComparison.Ordinal) ||
            up.StartsWith("SAYFA ", StringComparison.Ordinal) ||
            up.Contains("MİLLÎ EĞİTİM", StringComparison.Ordinal) ||
            up.Contains("MİLLİ EĞİTİM", StringComparison.Ordinal))
        {
            return false;
        }
        return true;
    }

    private static bool IsNoiseOrFooterRow(string[] nonEmpty, string joined)
    {
        var up = joined.ToUpper(TrCulture).Trim();
        if (up.StartsWith("SAYFA ", StringComparison.Ordinal) ||
            up.StartsWith("TOPLAM", StringComparison.Ordinal) ||
            up.StartsWith("GENEL TOPLAM", StringComparison.Ordinal) ||
            up is "İMZA" or "ONAY" or "MÜDÜR" or "OKUL MÜDÜRÜ")
        {
            return true;
        }
        if (up.Contains("GÜNCEL DERS PROGRAMI ÖZETİ", StringComparison.Ordinal)) return true;
        if (up.StartsWith("T.C.", StringComparison.Ordinal) && nonEmpty.Length <= 2) return true;
        return false;
    }

    private static bool TryParseHours(string? raw, out int hours)
    {
        hours = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim();
        if (s.EndsWith("saat", StringComparison.OrdinalIgnoreCase))
            s = s[..^4].Trim();
        else if (s.EndsWith("s", StringComparison.OrdinalIgnoreCase) && s.Length >= 2 && char.IsDigit(s[0]))
            s = s[..^1].Trim();

        return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out hours) && hours is >= 1 and <= 20;
    }

    private static string GetCell(string[] row, int idx) =>
        (idx >= 0 && idx < row.Length) ? row[idx].Trim() : string.Empty;

    private static string CollapseSpaces(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return Regex.Replace(s.Trim(), @"\s+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(150));
    }

    private static bool IsAllDigits(string? s) =>
        !string.IsNullOrEmpty(s) && s.All(char.IsDigit);
}
