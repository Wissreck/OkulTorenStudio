using System.Globalization;
using System.IO.Compression;
using System.Text;
using OkulTorenStudio.Core.Config;
using OkulTorenStudio.Core.Petition;

namespace OkulTorenStudio.Core.IO;

public record DocxTableSection(
    string Title,
    string Subtitle,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows);

public static class DocxExporter
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    public static bool ExportPetitionDocx(
        SchoolProfile profile,
        string docTitle,
        string institutionHeader,
        string bodyText,
        string filePath,
        out string errorMessage)
    {
        var doc = new RenderedPetitionDocument(
            DocumentTitle: docTitle,
            InstitutionHeader: institutionHeader,
            SubjectLine: docTitle,
            DateLine: DateTime.Now.ToString("dd.MM.yyyy"),
            BodyText: bodyText,
            SignerName: profile.PrincipalName,
            SignerTitle: profile.PrincipalTitle,
            FooterLeftText: string.IsNullOrWhiteSpace(profile.Phone) ? profile.Address : $"Tel: {profile.Phone}");
        return ExportStructuredPetitionDocx(profile, doc, filePath, out errorMessage);
    }

    public static bool ExportStructuredPetitionDocx(
        SchoolProfile profile,
        RenderedPetitionDocument doc,
        string filePath,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var sb = new StringBuilder();

            var hdrText = string.IsNullOrWhiteSpace(doc.InstitutionHeader) && profile.IsConfigured
                ? $"{profile.SchoolName} MÜDÜRLÜĞÜNE"
                : doc.InstitutionHeader;

            foreach (var line in (hdrText ?? string.Empty).Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                sb.Append(BuildParagraph(line.Trim().ToUpper(TrCulture), bold: true, fontSizeHalfPt: 24, align: "center", spaceAfterTwips: 60));
            }
            sb.Append(BuildParagraph(string.Empty, bold: false, fontSizeHalfPt: 22, align: "left", spaceAfterTwips: 140));

            if (!string.IsNullOrWhiteSpace(doc.SubjectLine))
            {
                sb.Append(BuildParagraph($"Konu: {doc.SubjectLine}", bold: true, fontSizeHalfPt: 22, align: "left", spaceAfterTwips: 60));
            }
            if (!string.IsNullOrWhiteSpace(doc.DateLine))
            {
                sb.Append(BuildParagraph(doc.DateLine, bold: false, fontSizeHalfPt: 22, align: "right", spaceAfterTwips: 160));
            }

            foreach (var line in (doc.BodyText ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                bool indent = !string.IsNullOrWhiteSpace(line) && !(line.Contains(':') && line.IndexOf(':') < 28);
                sb.Append(BuildParagraph(line, bold: false, fontSizeHalfPt: 22, align: "left", spaceAfterTwips: 110, firstLineTwips: indent ? 560 : 0));
            }

            sb.Append(BuildParagraph(string.Empty, bold: false, fontSizeHalfPt: 22, align: "right", spaceAfterTwips: 200));

            if (!string.IsNullOrWhiteSpace(doc.SignerName))
            {
                sb.Append(BuildParagraph(doc.SignerName, bold: true, fontSizeHalfPt: 22, align: "right", spaceAfterTwips: 40));
            }
            if (!string.IsNullOrWhiteSpace(doc.SignerTitle))
            {
                sb.Append(BuildParagraph(doc.SignerTitle, bold: false, fontSizeHalfPt: 20, align: "right", spaceAfterTwips: 140));
            }

            if (!string.IsNullOrWhiteSpace(doc.FooterLeftText))
            {
                foreach (var fl in doc.FooterLeftText.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    sb.Append(BuildParagraph(fl, bold: false, fontSizeHalfPt: 18, align: "left", spaceAfterTwips: 40, colorHex: "475569"));
                }
            }

            if (profile.IsConfigured)
            {
                sb.Append(BuildParagraph($"{profile.SchoolName} • {profile.AcademicYear}", bold: false, fontSizeHalfPt: 16, align: "center", spaceAfterTwips: 20, colorHex: "64748B"));
            }

            return WriteDocxPackage(sb.ToString(), landscape: false, filePath, out errorMessage);
        }
        catch (Exception ex)
        {
            errorMessage = "Word (DOCX) oluşturma hatası: " + ex.Message;
            return false;
        }
    }

    public static bool ExportTabularDocumentDocx(
        SchoolProfile profile,
        string docTitle,
        string docSubtitle,
        IReadOnlyList<DocxTableSection> sections,
        bool landscape,
        string filePath,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var sb = new StringBuilder();
            string orgLine = profile.IsConfigured
                ? $"T.C. {(string.IsNullOrWhiteSpace(profile.Province) ? string.Empty : profile.Province.ToUpper(TrCulture) + " VALİLİĞİ • ")}{profile.SchoolName.ToUpper(TrCulture)}"
                : "T.C. OKUL MÜDÜRLÜĞÜ";

            sb.Append(BuildParagraph(orgLine, bold: true, fontSizeHalfPt: 20, align: "center", spaceAfterTwips: 40, colorHex: "475569"));
            sb.Append(BuildParagraph(docTitle.ToUpper(TrCulture), bold: true, fontSizeHalfPt: 28, align: "center", spaceAfterTwips: 60, colorHex: "0F172A"));
            if (!string.IsNullOrWhiteSpace(docSubtitle))
            {
                sb.Append(BuildParagraph(docSubtitle, bold: false, fontSizeHalfPt: 20, align: "center", spaceAfterTwips: 180, colorHex: "334155"));
            }

            for (int idx = 0; idx < sections.Count; idx++)
            {
                var sec = sections[idx];
                if (idx > 0)
                {
                    sb.Append("""<w:p><w:r><w:br w:type="page"/></w:r></w:p>""");
                }
                if (!string.IsNullOrWhiteSpace(sec.Title))
                {
                    sb.Append(BuildParagraph(sec.Title, bold: true, fontSizeHalfPt: 24, align: "left", spaceAfterTwips: 40, colorHex: "1E3A8A"));
                }
                if (!string.IsNullOrWhiteSpace(sec.Subtitle))
                {
                    sb.Append(BuildParagraph(sec.Subtitle, bold: false, fontSizeHalfPt: 18, align: "left", spaceAfterTwips: 100, colorHex: "64748B"));
                }
                sb.Append(BuildTable(sec.Headers, sec.Rows, landscape));

                if (!string.IsNullOrWhiteSpace(profile.PrincipalName))
                {
                    sb.Append(BuildParagraph(string.Empty, bold: false, fontSizeHalfPt: 18, align: "right", spaceAfterTwips: 120));
                    sb.Append(BuildParagraph("Uygundur", bold: false, fontSizeHalfPt: 20, align: "right", spaceAfterTwips: 40));
                    sb.Append(BuildParagraph(profile.PrincipalName, bold: true, fontSizeHalfPt: 22, align: "right", spaceAfterTwips: 30));
                    sb.Append(BuildParagraph(string.IsNullOrWhiteSpace(profile.PrincipalTitle) ? "Okul Müdürü" : profile.PrincipalTitle, bold: false, fontSizeHalfPt: 18, align: "right", spaceAfterTwips: 80, colorHex: "475569"));
                }
            }

            return WriteDocxPackage(sb.ToString(), landscape, filePath, out errorMessage);
        }
        catch (Exception ex)
        {
            errorMessage = "Word (DOCX) oluşturma hatası: " + ex.Message;
            return false;
        }
    }

    private static string BuildParagraph(
        string text,
        bool bold,
        int fontSizeHalfPt,
        string align,
        int spaceAfterTwips,
        string colorHex = "0F172A",
        int firstLineTwips = 0)
    {
        var jc = align switch
        {
            "center" => "center",
            "right" => "right",
            _ => "left"
        };
        var bTag = bold ? "<w:b/>" : string.Empty;
        var indTag = firstLineTwips > 0 ? $"""<w:ind w:firstLine="{firstLineTwips}"/>""" : string.Empty;
        return
            $"""<w:p><w:pPr><w:jc w:val="{jc}"/>{indTag}<w:spacing w:after="{spaceAfterTwips}" w:line="276" w:lineRule="auto"/></w:pPr>""" +
            $"""<w:r><w:rPr><w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:cs="Calibri"/>{bTag}<w:color w:val="{colorHex}"/><w:sz w:val="{fontSizeHalfPt}"/></w:rPr>""" +
            $"""<w:t xml:space="preserve">{EscapeXml(text)}</w:t></w:r></w:p>""";
    }

    private static string BuildTable(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string>> rows,
        bool landscape)
    {
        int colCount = Math.Max(1, headers.Count);
        int totalTwips = landscape ? 14800 : 9600;
        int colTwips = totalTwips / colCount;

        var sb = new StringBuilder();
        sb.Append("""<w:tbl><w:tblPr><w:tblStyle w:val="TableGrid"/><w:tblW w:w="0" w:type="auto"/>""");
        sb.Append("""<w:tblBorders><w:top w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/><w:left w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/><w:bottom w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/><w:right w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/><w:insideH w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/><w:insideV w:val="single" w:sz="4" w:space="0" w:color="CBD5E1"/></w:tblBorders></w:tblPr>""");

        sb.Append("<w:tblGrid>");
        for (int c = 0; c < colCount; c++) sb.Append($"""<w:gridCol w:w="{colTwips}"/>""");
        sb.Append("</w:tblGrid>");

        sb.Append("<w:tr>");
        if (headers.Count == 0)
        {
            sb.Append($"""<w:tc><w:tcPr><w:tcW w:w="{colTwips}" w:type="dxa"/></w:tcPr><w:p/></w:tc>""");
        }
        else
        {
            foreach (var h in headers)
            {
                sb.Append($"""<w:tc><w:tcPr><w:tcW w:w="{colTwips}" w:type="dxa"/><w:shd w:val="clear" w:color="auto" w:fill="1E3A8A"/><w:vAlign w:val="center"/></w:tcPr>""");
                sb.Append(BuildParagraph(h, bold: true, fontSizeHalfPt: 18, align: "center", spaceAfterTwips: 40, colorHex: "FFFFFF"));
                sb.Append("</w:tc>");
            }
        }
        sb.Append("</w:tr>");

        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            var fill = (r % 2 == 1) ? "F8FAFC" : "FFFFFF";
            sb.Append("<w:tr>");
            for (int c = 0; c < colCount; c++)
            {
                string cell = c < row.Count ? row[c] : string.Empty;
                sb.Append($"""<w:tc><w:tcPr><w:tcW w:w="{colTwips}" w:type="dxa"/><w:shd w:val="clear" w:color="auto" w:fill="{fill}"/><w:vAlign w:val="center"/></w:tcPr>""");
                var lines = (cell ?? string.Empty).Replace("\r\n", "\n").Split('\n');
                for (int li = 0; li < lines.Length; li++)
                {
                    bool isLast = li == lines.Length - 1;
                    sb.Append(BuildParagraph(lines[li], bold: c == 0 && li == 0, fontSizeHalfPt: 18, align: c == 0 ? "center" : "left", spaceAfterTwips: isLast ? 40 : 15));
                }
                sb.Append("</w:tc>");
            }
            sb.Append("</w:tr>");
        }

        sb.Append("</w:tbl>");
        return sb.ToString();
    }

    private static bool WriteDocxPackage(string bodyInnerXml, bool landscape, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        string? temp = null;
        try
        {
            var full = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string pgSz = landscape
                ? """<w:pgSz w:w="16838" w:h="11906" w:orient="landscape"/>"""
                : """<w:pgSz w:w="11906" w:h="16838"/>""";
            string margins = """<w:pgMar w:top="1000" w:right="1000" w:bottom="1000" w:left="1100" w:header="700" w:footer="700"/>""";

            string documentXml =
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                $"""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{bodyInnerXml}""" +
                $"""<w:sectPr>{pgSz}{margins}</w:sectPr></w:body></w:document>""";

            const string contentTypesXml =
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""" +
                """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""" +
                """<Default Extension="xml" ContentType="application/xml"/>""" +
                """<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>""" +
                """</Types>""";

            const string relsXml =
                """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""" +
                """<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>""" +
                """</Relationships>""";

            temp = full + ".tmp." + Guid.NewGuid().ToString("N")[..8];
            using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "[Content_Types].xml", contentTypesXml);
                WriteZipEntry(zip, "_rels/.rels", relsXml);
                WriteZipEntry(zip, "word/document.xml", documentXml);
            }

            File.Move(temp, full, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            if (temp is not null) { try { File.Delete(temp); } catch { } }
            errorMessage = ex.Message;
            return false;
        }
    }

    private static void WriteZipEntry(ZipArchive zip, string path, string content)
    {
        var e = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var sw = new StreamWriter(e.Open(), new UTF8Encoding(false));
        sw.Write(content);
    }

    private static string EscapeXml(string? s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') continue;
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }
}
