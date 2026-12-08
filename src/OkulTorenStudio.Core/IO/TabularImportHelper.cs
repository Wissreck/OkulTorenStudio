using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace OkulTorenStudio.Core.IO;

public static class TabularImportHelper
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly HashSet<string> HeaderKeywords = new(StringComparer.Create(TrCulture, true))
    {
        "sınıf", "sınıfı", "sinif", "şube", "şubesi", "sube",
        "no", "okul no", "numara", "numarası", "öğrenci no", "ogrenci no", "sıra", "sıra no",
        "ad", "adı", "soyad", "soyadı", "ad soyad", "adı soyadı", "ad-soyad",
        "öğrenci", "öğrenci adı", "öğrenci adı soyadı", "ogrenci",
        "öğretmen", "öğretmen adı", "öğretmen adı soyadı", "ogretmen",
        "branş", "branşı", "brans", "alan", "alanı",
        "haftalık", "haftalık nöbet", "nöbet", "nöbet sayısı", "günlük maks",
        "class", "grade", "number", "name", "teacher", "branch"
    };

    public static List<string[]> ReadRowsFromFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new List<string[]>();

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".xlsx")
        {
            return ReadXlsxRows(filePath);
        }

        var bytes = File.ReadAllBytes(filePath);
        string text;
        try
        {
            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch
        {
            text = Encoding.Latin1.GetString(bytes);
        }
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        return ParseDelimitedText(text);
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

    private static List<string[]> ReadXlsxRows(string filePath)
    {
        var rows = new List<string[]>();
        using var zip = ZipFile.OpenRead(filePath);

        var sharedStrings = new List<string>();
        var ssEntry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName, "xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase));
        if (ssEntry is not null)
        {
            using var s = ssEntry.Open();
            var doc = XDocument.Load(s);
            foreach (var si in doc.Descendants().Where(x => x.Name.LocalName == "si"))
            {
                var txt = string.Concat(si.Descendants().Where(x => x.Name.LocalName == "t").Select(x => x.Value));
                sharedStrings.Add(txt);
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
        var wsDoc = XDocument.Load(wsStream);

        foreach (var rowEl in wsDoc.Descendants().Where(x => x.Name.LocalName == "row"))
        {
            var dict = new SortedDictionary<int, string>();
            int nextCol = 0;

            foreach (var cell in rowEl.Elements().Where(x => x.Name.LocalName == "c"))
            {
                var rAttr = cell.Attribute("r")?.Value;
                int colIdx = TryParseColumnIndex(rAttr, out int parsedCol) ? parsedCol : nextCol;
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
            if (char.IsLetter(ch))
            {
                hasLetter = true;
                acc = acc * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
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
