using System.Globalization;
using System.Text.RegularExpressions;
using OkulTorenStudio.Core.School;

namespace OkulTorenStudio.Core.IO;

public sealed record ImportedTeacherRecord(string Name, string Branch, int? NumericHint);

public static partial class SchoolListImportParser
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly StringComparer TrIgnoreCase = StringComparer.Create(TrCulture, ignoreCase: true);

    private static readonly string[] KnownMebBranches =
    {
        "Rehberlik ve Psikolojik Danışmanlık",
        "Din Kültürü ve Ahlak Bilgisi",
        "Türk Dili ve Edebiyatı",
        "T.C. İnkılap Tarihi ve Atatürkçülük",
        "T.C. İnkılap Tarihi",
        "Beden Eğitimi ve Spor",
        "Bilişim Teknolojileri",
        "Teknoloji ve Tasarım",
        "Peygamberimizin Hayatı",
        "Sınıf Öğretmenliği",
        "Sınıf Öğretmeni",
        "Fen ve Teknoloji",
        "Görsel Sanatlar",
        "Sosyal Bilgiler",
        "Fen Bilimleri",
        "Beden Eğitimi",
        "Beden Eğt.",
        "Sağlık Bilgisi",
        "İnkılap Tarihi",
        "Meslek Dersleri",
        "Çocuk Gelişimi",
        "Yiyecek İçecek",
        "Okul Öncesi",
        "Özel Eğitim",
        "Kur'an-ı Kerim",
        "İmam Hatip",
        "Matematik",
        "İngilizce",
        "Coğrafya",
        "Biyoloji",
        "Bilgisayar",
        "Elektronik",
        "Muhasebe",
        "Rehberlik",
        "Fransızca",
        "Felsefe",
        "Elektrik",
        "Tasarım",
        "Almanca",
        "Türkçe",
        "Arapça",
        "Bilişim",
        "Mobilya",
        "Makine",
        "Adalet",
        "Sağlık",
        "Trafik",
        "Tarih",
        "Fizik",
        "Kimya",
        "Müzik",
        "Resim",
        "Rusça",
        "Fıkıh",
        "Siyer",
        "Genel"
    };

    private static readonly string[] NoiseKeywordsUpper =
    {
        "MİLLÎ EĞİTİM", "MİLLİ EĞİTİM", "KAYMAKAMLIĞI", "VALİLİĞİ", "MÜDÜRLÜĞÜ",
        "ÖĞRENCİ LİSTESİ", "ÖĞRETMEN LİSTESİ", "PERSONEL LİSTESİ", "SINIF LİSTESİ",
        "EĞİTİM ÖĞRETİM", "EĞİTİM-ÖĞRETİM", "TOPLAM ÖĞRENCİ", "ONAYLAYAN",
        "E-OKUL", "MEBBİS", "DÖNEM SONU", "LİSTE SONU"
    };

    private static readonly HashSet<string> GenderTokens = new(TrIgnoreCase)
    {
        "K", "E", "KIZ", "ERKEK", "KADIN", "BAY", "BAYAN"
    };

    private static readonly HashSet<string> NonSectionSuffixes = new(TrIgnoreCase)
    {
        "DK", "SN", "PT", "PX", "KG", "CM", "MM", "GB", "MB", "KB", "TL", "AD", "SA", "ST"
    };

    // Matches tokens like "9-A", "9/A", "9A", "10-MF-A", "11/TM/B", "5.C"
    [GeneratedRegex(@"^(?<grade>1[0-2]|[1-9])\s*(?<sep>[-/.\s]?)\s*(?<sec>[A-Za-zÇĞİÖŞÜçğıöşü]{1,4}(?:\s*[-/]\s*[A-Za-zÇĞİÖŞÜçğıöşü]{1,2})?)$", RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex ClassTokenRegex();

    [GeneratedRegex(@"^(?:HAZIRLIK|HAZ|HZ)\s*[-/.\s]?\s*(?<sec>[A-Ha-h])$", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex PrepClassTokenRegex();

    [GeneratedRegex(@"^(?:ANASINIF[Iİ]?|ANA\s+SINIF[Iİ]?)\s*[-/.\s]?\s*(?<sec>[A-Za-zÇĞİÖŞÜçğıöşü])$", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex KindergartenClassTokenRegex();

    // Matches section headers like "9 / A Sınıfı Öğrenci Listesi", "10. Sınıf B Şubesi", "Şube: 7-A", "8A Sınıfı"
    [GeneratedRegex(@"(?:(?:Sınıf(?:ı)?(?:\s*/\s*Şube(?:si)?)?|Şube(?:si)?)\s*[:\-]?\s*)?(?<grade>1[0-2]|[1-9])\s*(?:\.?\s*Sınıf\s*[/\-:\s]*|\s*[/\-\.]\s*|\s+)(?<sec>[A-Za-zÇĞİÖŞÜçğıöşü]{1,4}(?:\s*[/\-]\s*[A-Za-zÇĞİÖŞÜçğıöşü]{1,2})?)\s*(?:Sınıf(?:ı)?|Şube(?:si)?|Sınıf\s*Listesi)?", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex SectionHeaderRegex();

    [GeneratedRegex(@"(?:(?:Sınıf(?:ı)?(?:\s*/\s*Şube(?:si)?)?|Şube(?:si)?)\s*[:\-]?\s*)?(?:HAZIRLIK|HAZ|HZ)\s*[-/.\s]?\s*(?<sec>[A-Ha-h])\s*(?:Sınıf(?:ı)?|Şube(?:si)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex PrepSectionHeaderRegex();

    [GeneratedRegex(@"^(\d{1,3}\s*[\.\)\-]|[\-\•\*])\s*", RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex LeadingListMarkerRegex();

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}\.\d{2,4}$|^\d{1,2}/\d{1,2}/\d{2,4}$|^\d{1,2}:\d{2}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 250)]
    private static partial Regex DateOrTimeRegex();

    public static bool TryNormalizeClassToken(string? raw, out string normalizedClass)
    {
        normalizedClass = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var trimmed = raw.Trim();
        if (trimmed.Length > 36) return false;

        int openPar = trimmed.IndexOf('(');
        int closePar = trimmed.LastIndexOf(')');
        if (openPar >= 0 && closePar > openPar)
        {
            var inner = trimmed[(openPar + 1)..closePar].Trim();
            if (TryNormalizeSingleClassToken(inner, out normalizedClass))
                return true;
            var outer = trimmed[..openPar].Trim();
            if (TryNormalizeSingleClassToken(outer, out normalizedClass))
                return true;
            return false;
        }

        return TryNormalizeSingleClassToken(trimmed, out normalizedClass);
    }

    private static bool TryNormalizeSingleClassToken(string trimmed, out string normalizedClass)
    {
        normalizedClass = string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 20) return false;
        try
        {
            if (DateOrTimeRegex().IsMatch(trimmed)) return false;

            var prepMatch = PrepClassTokenRegex().Match(trimmed);
            if (prepMatch.Success)
            {
                normalizedClass = "Hazırlık-" + prepMatch.Groups["sec"].Value.ToUpper(TrCulture);
                return true;
            }

            var kgMatch = KindergartenClassTokenRegex().Match(trimmed);
            if (kgMatch.Success)
            {
                normalizedClass = "Anasınıfı-" + kgMatch.Groups["sec"].Value.ToUpper(TrCulture);
                return true;
            }

            if (trimmed.Length > 14) return false;

            var m = ClassTokenRegex().Match(trimmed);
            if (!m.Success) return false;

            var grade = m.Groups["grade"].Value;
            var sep = m.Groups["sep"].Value;
            var secRaw = m.Groups["sec"].Value.Trim();

            // Concatenated forms without separator (e.g. "9A", "12B") are only valid with a single section letter.
            if (string.IsNullOrWhiteSpace(sep) && secRaw.Length > 1) return false;
            if (NonSectionSuffixes.Contains(secRaw)) return false;

            var parts = secRaw
                .Split(new[] { '-', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim().ToUpper(TrCulture))
                .ToArray();

            if (parts.Length == 0 || parts.Any(p => p.Length == 0)) return false;
            normalizedClass = grade + "-" + string.Join("-", parts);
            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    public static bool TryExtractClassFromSectionHeader(string? line, out string normalizedClass)
    {
        normalizedClass = string.Empty;
        if (string.IsNullOrWhiteSpace(line)) return false;

        var s = line.Trim();
        if (s.Length > 200) return false;
        if (TryNormalizeClassToken(s, out normalizedClass)) return true;

        // Priority check for explicit "Sınıf: ..." / "Şube: ..." labels (e.g. "Sınıf: HAZA (Hazırlık A)")
        var labelMatch = Regex.Match(
            s,
            @"^(?:Sınıf(?:ı)?(?:\s*/\s*Şube(?:si)?)?|Şube(?:si)?)\s*:\s*(?<val>.+?)(?=\s*(?:\||$|Sınıf\s*(?:Rehber\s*)?Öğretmen|Şube\s*(?:Rehber\s*)?Öğretmen|Danışman\s*Öğretmen|Toplam))",
            RegexOptions.IgnoreCase,
            TimeSpan.FromMilliseconds(200));
        if (labelMatch.Success && TryNormalizeClassToken(labelMatch.Groups["val"].Value, out normalizedClass))
        {
            return true;
        }

        var upper = s.ToUpper(TrCulture);
        bool hasContextWord = upper.Contains("SINIF") || upper.Contains("ŞUBE") || upper.Contains("SUBE") || upper.Contains("LİSTE") || upper.Contains("LISTE");
        if (!hasContextWord) return false;

        try
        {
            var prepSec = PrepSectionHeaderRegex().Match(s);
            if (prepSec.Success)
            {
                normalizedClass = "Hazırlık-" + prepSec.Groups["sec"].Value.ToUpper(TrCulture);
                return true;
            }

            // Pattern: "10. Sınıf / B Şubesi" or "9 / A Sınıfı Öğrenci Listesi" or "Şube: 7-A"
            var m = SectionHeaderRegex().Match(s);
            if (!m.Success) return false;

            var candidate = m.Groups["grade"].Value + "-" + m.Groups["sec"].Value.Trim();
            return TryNormalizeClassToken(candidate, out normalizedClass);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    public static bool TryExtractClassFromFileName(string? filePath, out string normalizedClass)
    {
        normalizedClass = string.Empty;
        if (string.IsNullOrWhiteSpace(filePath)) return false;

        var baseName = Path.GetFileNameWithoutExtension(filePath);
        if (string.IsNullOrWhiteSpace(baseName)) return false;

        var tokens = baseName.Split(new[] { '_', ' ', ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var tok in tokens)
        {
            if (TryNormalizeClassToken(tok, out normalizedClass)) return true;
        }

        // Handle "9_A_Ogrenci" or "10_B_liste" where grade and section were split by '_'
        for (int i = 0; i < tokens.Length - 1; i++)
        {
            if (int.TryParse(tokens[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int g)
                && g is >= 1 and <= 12
                && tokens[i + 1].Length == 1
                && char.IsLetter(tokens[i + 1][0]))
            {
                normalizedClass = $"{g}-{tokens[i + 1].ToUpper(TrCulture)}";
                return true;
            }
        }

        return false;
    }

    public static List<ExamStudent> ParseStudents(IReadOnlyList<string[]> rows, string? fallbackClassName = null)
    {
        var list = new List<ExamStudent>();
        if (rows.Count == 0) return list;

        string? currentClass = TryNormalizeClassToken(fallbackClassName, out var normFb) ? normFb : fallbackClassName;
        int autoNo = 100;
        var seen = new HashSet<string>(TrIgnoreCase);

        bool hasHeader = false;
        int colSeq = -1, colNo = -1, colClass = -1, colFirst = -1, colLast = -1, colFull = -1;

        for (int rIdx = 0; rIdx < rows.Count; rIdx++)
        {
            var rawRow = rows[rIdx];
            if (rawRow.Length == 0) continue;

            var trimmedRaw = rawRow.Select(c => (c ?? string.Empty).Trim()).ToArray();
            var nonEmpty = trimmedRaw.Where(c => c.Length > 0).ToArray();
            if (nonEmpty.Length == 0) continue;

            var joined = string.Join(" ", nonEmpty);

            // Check section header first (e.g., "9 / A Sınıfı Öğrenci Listesi" or standalone "9-A")
            if (nonEmpty.Length <= 2 && TryExtractClassFromSectionHeader(joined, out var secClass))
            {
                currentClass = secClass;
                continue;
            }
            if (nonEmpty.Length > 2 && joined.Contains("Sınıf", StringComparison.OrdinalIgnoreCase) && joined.Contains("Listesi", StringComparison.OrdinalIgnoreCase) && TryExtractClassFromSectionHeader(joined, out var longSecClass))
            {
                currentClass = longSecClass;
                continue;
            }

            if (TabularImportHelper.LooksLikeHeaderRow(trimmedRaw))
            {
                hasHeader = true;
                DetectStudentHeaderColumns(trimmedRaw, out colSeq, out colNo, out colClass, out colFirst, out colLast, out colFull);
                continue;
            }

            if (IsInstitutionalNoiseRow(nonEmpty, joined)) continue;

            // Try column-mapped extraction first when we have an explicit e-Okul/Excel header AND row aligns well
            if (hasHeader && TryParseStudentByHeader(trimmedRaw, colSeq, colNo, colClass, colFirst, colLast, colFull, currentClass, ref autoNo, out var mappedStudent))
            {
                AddUniqueStudent(list, seen, mappedStudent);
                continue;
            }

            // Heuristic token-based extraction (handles single-cell PDF lines, swapped CSV columns, sparse XLSX rows, etc.)
            var tokens = ExpandRowToTokens(nonEmpty);
            if (tokens.Count == 0) continue;

            string? rowClass = null;
            var numericTokens = new List<string>();
            var textTokens = new List<string>();

            for (int i = 0; i < tokens.Count; i++)
            {
                var tok = tokens[i];
                if (string.IsNullOrWhiteSpace(tok) || tok is "-" or "/" or "|") continue;

                if (IsTcKimlikOrMasked(tok)) continue;

                if (GenderTokens.Contains(tok))
                {
                    // Treat standalone gender markers (or trailing K/E) as gender, not part of name
                    if (nonEmpty.Length > 1 || i == tokens.Count - 1 || tok.Length > 1) continue;
                }

                if (rowClass is null && TryNormalizeClassToken(tok, out var clsNorm))
                {
                    rowClass = clsNorm;
                    continue;
                }

                var cleanNum = tok.TrimEnd('.', ')');
                if (IsAllDigits(cleanNum) && cleanNum.Length <= 6)
                {
                    numericTokens.Add(cleanNum);
                    continue;
                }

                // Skip page indicators like "1/3" or "Sayfa"
                if (TrIgnoreCase.Equals(tok, "Sayfa")) continue;

                textTokens.Add(tok);
            }

            if (textTokens.Count == 0) continue;

            string name = string.Join(" ", textTokens).Trim();
            if (name.Length < 2 || !name.Any(char.IsLetter) || IsInstitutionalNoiseText(name)) continue;

            string number;
            if (numericTokens.Count >= 2)
            {
                // First column is usually S.No (1, 2, 3...) and second is Okul No (1045)
                number = numericTokens[1];
            }
            else if (numericTokens.Count == 1)
            {
                number = numericTokens[0];
            }
            else
            {
                number = (++autoNo).ToString(CultureInfo.InvariantCulture);
            }

            string finalClass = !string.IsNullOrWhiteSpace(rowClass)
                ? rowClass
                : (!string.IsNullOrWhiteSpace(currentClass) ? currentClass : "Genel");

            AddUniqueStudent(list, seen, new ExamStudent
            {
                Number = number,
                Name = name,
                ClassName = finalClass.ToUpper(TrCulture),
                GradeLevel = ExamSeatingSolver.ExtractGradeLevel(finalClass)
            });
        }

        return list;
    }

    public static List<ImportedTeacherRecord> ParseTeachers(IReadOnlyList<string[]> rows)
    {
        var list = new List<ImportedTeacherRecord>();
        if (rows.Count == 0) return list;

        if (TimetableImportParser.TryParse(rows, out var tt) && tt.Teachers.Count > 0)
        {
            var seenNames = new HashSet<string>(TrIgnoreCase);
            foreach (var t in tt.Teachers)
            {
                if (seenNames.Add(t.Name))
                    list.Add(new ImportedTeacherRecord(t.Name, t.InferredBranch, t.SuggestedMaxDailyHours));
            }
            foreach (var ht in tt.ClassHomeroomTeachers.Values)
            {
                var clean = ht?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(clean) && seenNames.Add(clean))
                    list.Add(new ImportedTeacherRecord(clean, "Sınıf Öğretmeni", 6));
            }
            return list;
        }

        var seen = new HashSet<string>(TrIgnoreCase);
        bool hasHeader = false;
        int colSeq = -1, colTc = -1, colFirst = -1, colLast = -1, colFull = -1, colBranch = -1, colNum = -1;

        foreach (var rawRow in rows)
        {
            if (rawRow.Length == 0) continue;
            var trimmed = rawRow.Select(c => (c ?? string.Empty).Trim()).ToArray();
            var nonEmpty = trimmed.Where(c => c.Length > 0).ToArray();
            if (nonEmpty.Length == 0) continue;

            var joined = string.Join(" ", nonEmpty);
            if (TabularImportHelper.LooksLikeHeaderRow(trimmed))
            {
                hasHeader = true;
                DetectTeacherHeaderColumns(trimmed, out colSeq, out colTc, out colFirst, out colLast, out colFull, out colBranch, out colNum);
                continue;
            }

            if (IsInstitutionalNoiseRow(nonEmpty, joined)) continue;

            if (hasHeader && TryParseTeacherByHeader(trimmed, colSeq, colTc, colFirst, colLast, colFull, colBranch, colNum, out var mappedTeacher))
            {
                AddUniqueTeacher(list, seen, mappedTeacher);
                continue;
            }

            // General heuristic extraction for PDFs, CSVs without header, or pasted lists
            var candidates = nonEmpty.Select(c => LeadingListMarkerRegex().Replace(c, string.Empty).Trim())
                .Where(c => c.Length > 0 && !IsTcKimlikOrMasked(c) && !GenderTokens.Contains(c))
                .ToList();

            if (candidates.Count == 0) continue;

            // Remove leading sequence number (e.g. "1", "12") when there are more tokens after it
            while (candidates.Count > 1 && IsAllDigits(candidates[0].TrimEnd('.', ')')))
            {
                candidates.RemoveAt(0);
            }

            // Check trailing numeric hint (1..12) after name/branch
            int? numericHint = null;
            if (candidates.Count > 1 && int.TryParse(candidates[^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int trailingNum) && trailingNum is >= 1 and <= 12)
            {
                numericHint = trailingNum;
                candidates.RemoveAt(candidates.Count - 1);
            }

            string name = string.Empty;
            string branch = string.Empty;

            if (candidates.Count == 1)
            {
                (name, branch, var inlineHint) = SplitTeacherLineAndBranch(candidates[0]);
                numericHint ??= inlineHint;
            }
            else if (candidates.Count == 2)
            {
                // Could be [Name, Branch] or [FirstName, LastName]
                if (LooksLikeKnownBranch(candidates[1]))
                {
                    name = candidates[0];
                    branch = candidates[1];
                }
                else
                {
                    // Check if second cell is branch-like vs surname: in standard 2-col export it's Name;Branch
                    name = candidates[0];
                    branch = candidates[1];
                }
            }
            else
            {
                // 3+ cells: e.g. [First, Last, Branch] or [Name, Branch, Extra]
                int branchIdx = -1;
                for (int i = 1; i < candidates.Count; i++)
                {
                    if (LooksLikeKnownBranch(candidates[i]))
                    {
                        branchIdx = i;
                        break;
                    }
                }

                if (branchIdx >= 1)
                {
                    name = string.Join(" ", candidates.Take(branchIdx));
                    branch = candidates[branchIdx];
                }
                else
                {
                    name = string.Join(" ", candidates.Take(candidates.Count - 1));
                    branch = candidates[^1];
                }
            }

            name = name.Trim();
            branch = branch.Trim();

            if (string.IsNullOrWhiteSpace(name) || name.Length < 2 || !name.Any(char.IsLetter) || IsInstitutionalNoiseText(name))
                continue;
            if (IsAllDigits(name)) continue;

            AddUniqueTeacher(list, seen, new ImportedTeacherRecord(name, branch, numericHint));
        }

        return list;
    }

    public static List<string> ParseClasses(IReadOnlyList<string[]> rows, string? fileNameHint = null)
    {
        if (TimetableImportParser.TryParse(rows, out var tt, fileNameHint) && tt.Classes.Count > 0)
        {
            return tt.Classes;
        }

        var found = new HashSet<string>(TrIgnoreCase);

        foreach (var row in rows)
        {
            var nonEmpty = row.Select(c => (c ?? string.Empty).Trim()).Where(c => c.Length > 0).ToArray();
            if (nonEmpty.Length == 0) continue;

            var joined = string.Join(" ", nonEmpty);
            if (TryExtractClassFromSectionHeader(joined, out var secClass))
            {
                found.Add(secClass);
            }

            foreach (var cell in nonEmpty)
            {
                if (TryExtractClassFromSectionHeader(cell, out var cellSec))
                {
                    found.Add(cellSec);
                    continue;
                }

                foreach (var part in cell.Split(new[] { ',', ';', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (TryNormalizeClassToken(part, out var tokCls))
                    {
                        found.Add(tokCls);
                    }
                }
            }
        }

        if (found.Count == 0 && TryExtractClassFromFileName(fileNameHint, out var fileCls))
        {
            found.Add(fileCls);
        }

        return found
            .OrderBy(c => ExamSeatingSolver.ExtractGradeLevel(c))
            .ThenBy(c => c, TrIgnoreCase)
            .ToList();
    }

    private static void DetectStudentHeaderColumns(
        string[] header,
        out int colSeq,
        out int colNo,
        out int colClass,
        out int colFirst,
        out int colLast,
        out int colFull)
    {
        colSeq = -1; colNo = -1; colClass = -1; colFirst = -1; colLast = -1; colFull = -1;

        for (int i = 0; i < header.Length; i++)
        {
            var h = header[i].Trim().ToUpper(TrCulture);
            if (h.Length == 0) continue;

            if (h is "S.NO" or "S NO" or "SIRA" or "SIRA NO" or "SIRA NU")
                colSeq = i;
            else if (h is "NO" or "OKUL NO" or "NUMARA" or "NUMARASI" or "ÖĞRENCİ NO" or "OGRENCI NO" or "NUMBER")
                colNo = i;
            else if (h is "SINIF" or "SINIFI" or "ŞUBE" or "ŞUBESİ" or "SUBE" or "SINIF/ŞUBE" or "SINIF / ŞUBE" or "CLASS" or "GRADE")
                colClass = i;
            else if (h is "AD" or "ADI")
                colFirst = i;
            else if (h is "SOYAD" or "SOYADI")
                colLast = i;
            else if (h is "AD SOYAD" or "ADI SOYADI" or "AD-SOYAD" or "ADI VE SOYADI" or "ÖĞRENCİ" or "ÖĞRENCİ ADI" or "ÖĞRENCİ ADI SOYADI" or "OGRENCI" or "NAME")
                colFull = i;
        }
    }

    private static bool TryParseStudentByHeader(
        string[] row,
        int colSeq,
        int colNo,
        int colClass,
        int colFirst,
        int colLast,
        int colFull,
        string? currentClass,
        ref int autoNo,
        out ExamStudent student)
    {
        student = new ExamStudent();

        // Check if row has at least as many columns as mapped name column and matches expected cell types
        string name = string.Empty;
        if (colFull >= 0 && colFull < row.Length && !string.IsNullOrWhiteSpace(row[colFull]))
        {
            // Verify it's not a mixed-order CSV row where colFull actually holds a class like "10-B"
            if (TryNormalizeClassToken(row[colFull], out _) || IsAllDigits(row[colFull]))
                return false;
            name = row[colFull];
        }
        else if (colFirst >= 0 && colFirst < row.Length)
        {
            var f = row[colFirst];
            var l = (colLast >= 0 && colLast < row.Length) ? row[colLast] : string.Empty;
            if (TryNormalizeClassToken(f, out _) || IsAllDigits(f))
                return false;
            if (GenderTokens.Contains(l) || IsTcKimlikOrMasked(l) || IsAllDigits(l))
                l = string.Empty;
            name = string.IsNullOrWhiteSpace(l) ? f : $"{f} {l}";
        }
        else
        {
            return false;
        }

        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name) || !name.Any(char.IsLetter) || GenderTokens.Contains(name))
            return false;

        string cls = currentClass ?? "Genel";
        if (colClass >= 0 && colClass < row.Length && !string.IsNullOrWhiteSpace(row[colClass]))
        {
            var rawCls = row[colClass];
            // If colClass contains digits only (mixed-order row!), bail out to heuristic parser
            if (IsAllDigits(rawCls)) return false;
            cls = TryNormalizeClassToken(rawCls, out var norm) ? norm : rawCls.ToUpper(TrCulture);
        }

        string num;
        if (colNo >= 0 && colNo < row.Length && !string.IsNullOrWhiteSpace(row[colNo]))
        {
            var rawNo = row[colNo];
            if (!IsAllDigits(rawNo) && TryNormalizeClassToken(rawNo, out _)) return false;
            num = rawNo;
        }
        else if (colSeq >= 0 && colSeq < row.Length && IsAllDigits(row[colSeq]))
        {
            num = row[colSeq];
        }
        else
        {
            num = (++autoNo).ToString(CultureInfo.InvariantCulture);
        }

        student = new ExamStudent
        {
            Number = num,
            Name = name,
            ClassName = string.IsNullOrWhiteSpace(cls) ? "Genel" : cls.ToUpper(TrCulture),
            GradeLevel = ExamSeatingSolver.ExtractGradeLevel(cls)
        };
        return true;
    }

    private static void DetectTeacherHeaderColumns(
        string[] header,
        out int colSeq,
        out int colTc,
        out int colFirst,
        out int colLast,
        out int colFull,
        out int colBranch,
        out int colNum)
    {
        colSeq = -1; colTc = -1; colFirst = -1; colLast = -1; colFull = -1; colBranch = -1; colNum = -1;

        for (int i = 0; i < header.Length; i++)
        {
            var h = header[i].Trim().ToUpper(TrCulture);
            if (h.Length == 0) continue;

            if (h is "S.NO" or "S NO" or "SIRA" or "SIRA NO") colSeq = i;
            else if (h.Contains("TC") || h.Contains("T.C.")) colTc = i;
            else if (h is "AD" or "ADI") colFirst = i;
            else if (h is "SOYAD" or "SOYADI") colLast = i;
            else if (h is "AD SOYAD" or "ADI SOYADI" or "AD-SOYAD" or "ADI VE SOYADI" or "ÖĞRETMEN" or "ÖĞRETMEN ADI" or "ÖĞRETMEN ADI SOYADI" or "DERSİN ÖĞRETMENİ" or "DERSIN ÖĞRETMENİ" or "DERS ÖĞRETMENİ" or "OGRETMEN" or "PERSONEL" or "PERSONEL ADI" or "NAME" or "TEACHER") colFull = i;
            else if (h is "BRANŞ" or "BRANŞI" or "BRANS" or "ALAN" or "ALANI" or "BRANCH") colBranch = i;
            else if (h.Contains("MAKS") || h.Contains("NÖBET") || h.Contains("SAAT")) colNum = i;
        }
    }

    private static bool TryParseTeacherByHeader(
        string[] row,
        int colSeq,
        int colTc,
        int colFirst,
        int colLast,
        int colFull,
        int colBranch,
        int colNum,
        out ImportedTeacherRecord teacher)
    {
        teacher = new ImportedTeacherRecord(string.Empty, string.Empty, null);

        string name;
        if (colFull >= 0 && colFull < row.Length && !string.IsNullOrWhiteSpace(row[colFull]))
        {
            name = row[colFull];
        }
        else if (colFirst >= 0 && colFirst < row.Length)
        {
            if (colBranch >= 0 && row.Length <= colBranch)
                return false;

            var f = row[colFirst];
            var l = (colLast >= 0 && colLast < row.Length) ? row[colLast] : string.Empty;
            if (GenderTokens.Contains(l) || IsTcKimlikOrMasked(l) || LooksLikeKnownBranch(l))
                l = string.Empty;
            name = string.IsNullOrWhiteSpace(l) ? f : $"{f} {l}";
        }
        else
        {
            return false;
        }

        name = LeadingListMarkerRegex().Replace(name.Trim(), string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || !name.Any(char.IsLetter) || IsTcKimlikOrMasked(name) || IsInstitutionalNoiseText(name))
            return false;

        string branch = (colBranch >= 0 && colBranch < row.Length) ? row[colBranch].Trim() : string.Empty;
        int? numHint = null;
        if (colNum >= 0 && colNum < row.Length && int.TryParse(row[colNum], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 12)
        {
            numHint = n;
        }

        if (string.IsNullOrWhiteSpace(branch))
        {
            (name, branch, var inlineHint) = SplitTeacherLineAndBranch(name);
            numHint ??= inlineHint;
        }

        if (string.IsNullOrWhiteSpace(name)) return false;
        teacher = new ImportedTeacherRecord(name.Trim(), branch.Trim(), numHint);
        return true;
    }

    private static (string Name, string Branch, int? NumericHint) SplitTeacherLineAndBranch(string raw)
    {
        var s = LeadingListMarkerRegex().Replace(raw.Trim(), string.Empty).Trim();
        int? numHint = null;

        // Strip trailing number 1..12 (e.g. "Ahmet Yılmaz - Matematik 6")
        var spaceParts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (spaceParts.Length > 1 && int.TryParse(spaceParts[^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int trailing) && trailing is >= 1 and <= 12)
        {
            numHint = trailing;
            s = string.Join(" ", spaceParts[..^1]).Trim();
        }

        // 1) Parentheses: "Ahmet Yılmaz (Matematik)"
        int openPar = s.LastIndexOf('(');
        int closePar = s.LastIndexOf(')');
        if (openPar > 1 && closePar > openPar + 1)
        {
            var left = s[..openPar].Trim();
            var inner = s[(openPar + 1)..closePar].Trim();
            if (!string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(inner))
                return (left, inner, numHint);
        }

        // 2) Explicit delimiter: "Ahmet Yılmaz - Matematik", "Ahmet Yılmaz / Türkçe", "Ahmet Yılmaz, Fizik"
        foreach (var sep in new[] { " - ", " – ", " — ", " / ", " | ", ", " })
        {
            int idx = s.IndexOf(sep, StringComparison.Ordinal);
            if (idx > 1)
            {
                var left = s[..idx].Trim();
                var right = s[(idx + sep.Length)..].Trim();
                if (!string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right))
                    return (left, right, numHint);
            }
        }

        // 3) Merged PDF text ending with a known MEB branch (e.g. "Ahmet Yılmaz Din Kültürü ve Ahlak Bilgisi")
        foreach (var br in KnownMebBranches)
        {
            if (s.Length > br.Length + 2 && s.EndsWith(br, true, TrCulture))
            {
                char before = s[s.Length - br.Length - 1];
                if (char.IsWhiteSpace(before) || before is '-' or '/' or ':')
                {
                    var namePart = s[..(s.Length - br.Length)].TrimEnd(' ', '-', '/', ':').Trim();
                    var branchPart = s[^br.Length..].Trim();
                    if (!string.IsNullOrWhiteSpace(namePart))
                        return (namePart, branchPart, numHint);
                }
            }
        }

        return (s, string.Empty, numHint);
    }

    private static bool LooksLikeKnownBranch(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var v = value.Trim();
        return KnownMebBranches.Any(b => v.Equals(b, StringComparison.OrdinalIgnoreCase)
            || TrIgnoreCase.Equals(v, b)
            || v.Contains(b, StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> ExpandRowToTokens(string[] nonEmpty)
    {
        if (nonEmpty.Length >= 2)
            return nonEmpty.ToList();

        // Single cell line from PDF or space-delimited paste: split carefully only if it has structured prefix/suffix
        var single = LeadingListMarkerRegex().Replace(nonEmpty[0], string.Empty).Trim();
        var parts = single.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        return parts;
    }

    private static bool IsInstitutionalNoiseRow(string[] nonEmpty, string joined)
    {
        if (IsInstitutionalNoiseText(joined))
        {
            // Keep if the row clearly contains an explicit school number AND 2+ words beyond noise, otherwise skip
            bool hasNo = nonEmpty.Any(c => IsAllDigits(c) && c.Length is >= 2 and <= 6);
            if (!hasNo) return true;
        }

        var upper = joined.ToUpper(TrCulture).Trim();
        if (upper.StartsWith("T.C.", StringComparison.Ordinal) && nonEmpty.Length <= 2) return true;
        if (upper.StartsWith("SAYFA ", StringComparison.Ordinal) || upper.StartsWith("TOPLAM", StringComparison.Ordinal)) return true;
        if (upper is "İMZA" or "ONAY" or "MÜDÜR" or "OKUL MÜDÜRÜ") return true;

        return false;
    }

    private static bool IsInstitutionalNoiseText(string text)
    {
        var upper = text.ToUpper(TrCulture);
        return NoiseKeywordsUpper.Any(k => upper.Contains(k, StringComparison.Ordinal));
    }

    private static bool IsTcKimlikOrMasked(string token)
    {
        var s = token.Trim();
        if (s.Length == 11 && IsAllDigits(s)) return true;
        if (s.Length >= 8 && s.Contains('*') && s.Any(char.IsDigit)) return true;
        return false;
    }

    private static bool IsAllDigits(string s) => s.Length > 0 && s.All(char.IsDigit);

    private static void AddUniqueStudent(List<ExamStudent> list, HashSet<string> seen, ExamStudent st)
    {
        var key = $"{st.ClassName}|{st.Number}|{st.Name}";
        if (seen.Add(key))
            list.Add(st);
    }

    private static void AddUniqueTeacher(List<ImportedTeacherRecord> list, HashSet<string> seen, ImportedTeacherRecord t)
    {
        if (seen.Add(t.Name))
            list.Add(t);
    }
}
