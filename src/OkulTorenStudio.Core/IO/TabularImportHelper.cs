using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OkulTorenStudio.Core.IO;

public static class TabularImportHelper
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly HashSet<string> HeaderKeywords = new(StringComparer.Create(TrCulture, true))
    {
        "sınıf", "sınıfı", "sinif", "şube", "şubesi", "sube", "sınıf/şube", "sınıf / şube",
        "no", "okul no", "numara", "numarası", "öğrenci no", "ogrenci no", "sıra", "sıra no", "s.no", "s no", "sıra nu",
        "tc", "t.c.", "t.c. kimlik", "tc kimlik", "t.c. kimlik no", "kimlik no",
        "cinsiyet", "cinsiyeti",
        "ad", "adı", "soyad", "soyadı", "ad soyad", "adı soyadı", "ad-soyad", "adı ve soyadı",
        "öğrenci", "öğrenci adı", "öğrenci adı soyadı", "ogrenci",
        "öğretmen", "öğretmen adı", "öğretmen adı soyadı", "ogretmen", "personel", "personel adı",
        "branş", "branşı", "brans", "alan", "alanı", "görevi", "unvan", "unvanı",
        "haftalık", "haftalık nöbet", "nöbet", "nöbet sayısı", "günlük maks", "ders saati",
        "ders kodu", "dersin adı", "ders adı", "ders", "dersin öğretmeni", "ders öğretmeni",
        "haftalık saat", "saat", "derslik", "oda", "sınıf öğretmeni",
        "class", "grade", "number", "name", "teacher", "branch"
    };

    // Windows-1254 (Turkish ANSI) mapping for 0x80..0x9F; 0xA0..0xFF matches ISO-8859-9 with 6 Turkish overrides.
    private static readonly char[] Cp1254_80_9F =
    {
        '\u20AC', '\u0081', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
        '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\u008D', '\u008E', '\u008F',
        '\u0090', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
        '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\u009D', '\u009E', '\u0178'
    };

    private static string DecodeWindows1254(byte[] bytes)
    {
        var chars = new char[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            chars[i] = b switch
            {
                < 0x80 => (char)b,
                <= 0x9F => Cp1254_80_9F[b - 0x80],
                0xD0 => 'Ğ',
                0xDD => 'İ',
                0xDE => 'Ş',
                0xF0 => 'ğ',
                0xFD => 'ı',
                0xFE => 'ş',
                _ => (char)b
            };
        }
        return new string(chars);
    }

    private const long MaxTabularFileBytes = 32L * 1024 * 1024;

    public static List<string[]> ReadRowsFromFile(string filePath)
    {
        return ReadRowsFromFile(filePath, out _);
    }

    public static List<string[]> ReadRowsFromFile(string filePath, out string? errorOrWarning)
    {
        errorOrWarning = null;
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            errorOrWarning = "Dosya bulunamadı.";
            return new List<string[]>();
        }

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".pdf")
        {
            var pdfRows = PdfTableExtractor.ExtractRows(filePath, out _, out var pdfErr);
            if (!string.IsNullOrWhiteSpace(pdfErr)) errorOrWarning = pdfErr;
            return pdfRows;
        }

        try
        {
            if (new FileInfo(filePath).Length > MaxTabularFileBytes)
            {
                errorOrWarning = "Dosya boyutu çok büyük (32 MB üstü).";
                return new List<string[]>();
            }
        }
        catch (Exception ex)
        {
            errorOrWarning = "Dosya bilgileri okunamadı: " + ex.Message;
            return new List<string[]>();
        }

        if (ext == ".xlsx")
        {
            try
            {
                return ReadXlsxRows(filePath);
            }
            catch (Exception ex)
            {
                errorOrWarning = "Excel (.xlsx) dosyası okunamadı (bozuk, şifreli veya eski .xls biçiminde olabilir): " + ex.Message;
                return new List<string[]>();
            }
        }

        try
        {
            byte[] bytes;
            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var ms = new MemoryStream())
            {
                fs.CopyTo(ms);
                bytes = ms.ToArray();
            }

            string text;
            try
            {
                text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch
            {
                text = DecodeWindows1254(bytes);
            }
            if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
            return ParseDelimitedText(text);
        }
        catch (Exception ex)
        {
            errorOrWarning = "Dosya okunamadı: " + ex.Message;
            return new List<string[]>();
        }
    }

    public static List<string[]> ParseDelimitedText(string? text)
    {
        var result = new List<string[]>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var rawLine in lines)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) continue;
            char delim = DetectDelimiter(rawLine);
            var fields = SplitDelimitedLine(rawLine, delim);
            if (fields.Length > 0 && fields.Any(f => !string.IsNullOrWhiteSpace(f)))
            {
                result.Add(fields);
            }
        }
        return result;
    }

    public static bool LooksLikeHeaderRow(string[] row)
    {
        if (row.Length == 0) return false;
        int matches = 0;
        foreach (var cell in row)
        {
            var norm = (cell ?? string.Empty).Trim();
            if (norm.Length == 0) continue;
            if (HeaderKeywords.Contains(norm)) matches++;
        }
        return matches >= 2 || (row.Length == 1 && matches == 1);
    }

    private static char DetectDelimiter(string line)
    {
        int tabs = 0, semis = 0, commas = 0;
        bool inQuotes = false;
        foreach (char ch in line)
        {
            if (ch == '"') inQuotes = !inQuotes;
            else if (!inQuotes)
            {
                if (ch == '\t') tabs++;
                else if (ch == ';') semis++;
                else if (ch == ',') commas++;
            }
        }
        if (tabs > 0) return '\t';
        if (semis > 0) return ';';
        if (commas > 0) return ',';
        return '\t';
    }

    private static string[] SplitDelimitedLine(string line, char delimiter)
    {
        var fields = new List<string>();
        var cur = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        cur.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    cur.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == delimiter)
                {
                    fields.Add(cur.ToString().Trim());
                    cur.Clear();
                }
                else
                {
                    cur.Append(ch);
                }
            }
        }
        fields.Add(cur.ToString().Trim());
        return fields.ToArray();
    }

    private static XDocument LoadSafeXml(Stream stream)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        };
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader);
    }

    private static List<string[]> ReadXlsxRows(string filePath)
    {
        var rows = new List<string[]>();
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

        var sharedStrings = new List<string>();
        var ssEntry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName, "xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase));
        if (ssEntry is not null)
        {
            using var s = ssEntry.Open();
            var doc = LoadSafeXml(s);
            foreach (var si in doc.Descendants().Where(x => x.Name.LocalName == "si"))
            {
                var sb = new StringBuilder();
                foreach (var child in si.Elements())
                {
                    if (child.Name.LocalName == "t") sb.Append(child.Value);
                    else if (child.Name.LocalName == "r")
                    {
                        foreach (var t in child.Elements().Where(x => x.Name.LocalName == "t"))
                            sb.Append(t.Value);
                    }
                }
                sharedStrings.Add(sb.ToString());
            }
        }

        var sheetEntry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName, "xl/worksheets/sheet1.xml", StringComparison.OrdinalIgnoreCase))
            ?? zip.Entries
                .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                         && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

        if (sheetEntry is null) return rows;

        using var wsStream = sheetEntry.Open();
        var wsDoc = LoadSafeXml(wsStream);

        foreach (var rowEl in wsDoc.Descendants().Where(x => x.Name.LocalName == "row"))
        {
            var dict = new SortedDictionary<int, string>();
            int nextCol = 0;

            foreach (var cell in rowEl.Elements().Where(x => x.Name.LocalName == "c"))
            {
                var rAttr = cell.Attribute("r")?.Value;
                int colIdx = TryParseColumnIndex(rAttr, out int parsedCol) ? parsedCol : nextCol;
                if (colIdx < 0 || colIdx >= 16384) continue;
                nextCol = colIdx + 1;

                var typeAttr = cell.Attribute("t")?.Value;
                string value = string.Empty;

                if (string.Equals(typeAttr, "s", StringComparison.OrdinalIgnoreCase))
                {
                    var v = cell.Elements().FirstOrDefault(x => x.Name.LocalName == "v")?.Value;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ssIdx)
                        && ssIdx >= 0 && ssIdx < sharedStrings.Count)
                    {
                        value = sharedStrings[ssIdx];
                    }
                }
                else if (string.Equals(typeAttr, "inlineStr", StringComparison.OrdinalIgnoreCase))
                {
                    value = string.Concat(cell.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
                }
                else
                {
                    value = cell.Elements().FirstOrDefault(x => x.Name.LocalName == "v")?.Value ?? string.Empty;
                }

                dict[colIdx] = value.Trim();
            }

            if (dict.Count == 0) continue;
            int maxCol = dict.Keys.Max();
            var arr = new string[maxCol + 1];
            Array.Fill(arr, string.Empty);
            foreach (var kv in dict)
            {
                arr[kv.Key] = kv.Value;
            }
            if (arr.Any(c => !string.IsNullOrWhiteSpace(c)))
            {
                rows.Add(arr);
            }
        }

        return rows;
    }

    private static bool TryParseColumnIndex(string? cellRef, out int colIndex)
    {
        colIndex = 0;
        if (string.IsNullOrWhiteSpace(cellRef)) return false;

        int acc = 0;
        bool hasLetter = false;
        foreach (char ch in cellRef)
        {
            if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
            {
                hasLetter = true;
                int letterVal = (ch >= 'a' ? ch - 'a' : ch - 'A') + 1;
                acc = acc * 26 + letterVal;
                if (acc > 16384) return false;
            }
            else
            {
                break;
            }
        }

        if (!hasLetter || acc <= 0) return false;
        colIndex = acc - 1;
        return true;
    }
}
