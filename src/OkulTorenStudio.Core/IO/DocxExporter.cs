using System.Globalization;
using System.IO.Compression;
using System.Text;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.Core.IO;

public record DocxTableSection(
    string Heading,
    string Subheading,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows);

public static class DocxExporter
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    public static bool ExportPetitionDocx(
        SchoolProfile profile,
        string title,
        string renderedHeader,
        string renderedBody,
        string filePath,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var bodyXml = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(profile.SchoolName))
            {
                var meta = $"{profile.SchoolName}{(string.IsNullOrWhiteSpace(profile.District) ? "" : $" — {profile.District}/{profile.Province}")}";
                bodyXml.Append(BuildParagraph(meta, bold: true, sizeHalfPt: 18, align: "right", colorHex: "64748B", spaceAfter: 120));
            }

            foreach (var hLine in (renderedHeader ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                bodyXml.Append(BuildParagraph(hLine.Trim(), bold: true, sizeHalfPt: 24, align: "center", colorHex: "0F172A", spaceAfter: 60));
            }

            bodyXml.Append(BuildParagraph(string.Empty, spaceAfter: 160));

            foreach (var line in (renderedBody ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                bodyXml.Append(BuildParagraph(line, bold: false, sizeHalfPt: 22, align: "left", colorHex: "1E293B", spaceAfter: 100));
            }

            WriteDocxPackage(filePath, bodyXml.ToString(), landscape: false);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Word (.docx) dışa aktarılamadı: " + ex.Message;
            return false;
        }
    }

    public static bool ExportTabularDocumentDocx(
        SchoolProfile profile,
        string docTitle,
        string subtitle,
        IReadOnlyList<DocxTableSection> sections,
        bool landscape,
        string filePath,
        out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var bodyXml = new StringBuilder();
            var schoolBanner = profile.IsConfigured
                ? $"{profile.SchoolName.ToUpper(TrCulture)}  •  {(string.IsNullOrWhiteSpace(profile.AcademicYear) ? SchoolProfile.GetDefaultAcademicYear() : profile.AcademicYear)} Eğitim-Öğretim Yılı"
                : "T.C. MİLLÎ EĞİTİM BAKANLIĞI";

            for (int i = 0; i < sections.Count; i++)
            {
                if (i > 0)
                {
                    bodyXml.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
                }

                var sec = sections[i];
                bodyXml.Append(BuildParagraph(schoolBanner, bold: true, sizeHalfPt: 18, align: "left", colorHex: "475569", spaceAfter: 40));
                bodyXml.Append(BuildParagraph(string.IsNullOrWhiteSpace(sec.Heading) ? docTitle : sec.Heading, bold: true, sizeHalfPt: 28, align: "left", colorHex: "0F172A", spaceAfter: 60));

                var sub = !string.IsNullOrWhiteSpace(sec.Subheading) ? sec.Subheading : subtitle;
                if (!string.IsNullOrWhiteSpace(sub))
                {
                    bodyXml.Append(BuildParagraph(sub, bold: false, sizeHalfPt: 20, align: "left", colorHex: "475569", spaceAfter: 140));
                }

                bodyXml.Append(BuildTable(sec.Headers, sec.Rows));

                if (!string.IsNullOrWhiteSpace(profile.PrincipalName))
                {
                    bodyXml.Append(BuildParagraph(string.Empty, spaceAfter: 180));
                    bodyXml.Append(BuildParagraph("Uygundur", bold: false, sizeHalfPt: 20, align: "right", colorHex: "334155", spaceAfter: 40));
                    bodyXml.Append(BuildParagraph(profile.PrincipalName, bold: true, sizeHalfPt: 22, align: "right", colorHex: "0F172A", spaceAfter: 20));
                    bodyXml.Append(BuildParagraph(string.IsNullOrWhiteSpace(profile.PrincipalTitle) ? "Okul Müdürü" : profile.PrincipalTitle, bold: false, sizeHalfPt: 20, align: "right", colorHex: "475569", spaceAfter: 80));
                }
            }

            if (sections.Count == 0)
            {
                bodyXml.Append(BuildParagraph(docTitle, bold: true, sizeHalfPt: 26, align: "left", colorHex: "0F172A", spaceAfter: 120));
            }

            WriteDocxPackage(filePath, bodyXml.ToString(), landscape);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Word (.docx) dışa aktarılamadı: " + ex.Message;
            return false;
        }
    }

    private static string BuildParagraph(
        string text,
        bool bold = false,
        int sizeHalfPt = 22,
        string align = "left",
        string colorHex = "0F172A",
        int spaceAfter = 100)
    {
        var bXml = bold ? "<w:b/>" : string.Empty;
        return
            $"<w:p><w:pPr><w:jc w:val=\"{align}\"/><w:spacing w:after=\"{spaceAfter}\"/></w:pPr>" +
            $"<w:r><w:rPr>{bXml}<w:color w:val=\"{colorHex}\"/><w:sz w:val=\"{sizeHalfPt}\"/></w:rPr>" +
            $"<w:t xml:space=\"preserve\">{EscapeXml(text)}</w:t></w:r></w:p>";
    }

    private static string BuildTable(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var sb = new StringBuilder();
        sb.Append(
            "<w:tbl><w:tblPr>" +
            "<w:tblW w:w=\"5000\" w:type=\"pct\"/>" +
            "<w:tblBorders>" +
            "<w:top w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "<w:left w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "<w:bottom w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "<w:right w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "<w:insideH w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "<w:insideV w:val=\"single\" w:sz=\"4\" w:space=\"0\" w:color=\"CBD5E1\"/>" +
            "</w:tblBorders></w:tblPr>");

        if (headers.Count > 0)
        {
            sb.Append("<w:tr>");
            foreach (var h in headers)
            {
                sb.Append(
                    "<w:tc><w:tcPr><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"1E3A8A\"/>" +
                    "<w:tcMar><w:top w:w=\"80\" w:type=\"dxa\"/><w:bottom w:w=\"80\" w:type=\"dxa\"/><w:left w:w=\"100\" w:type=\"dxa\"/><w:right w:w=\"100\" w:type=\"dxa\"/></w:tcMar></w:tcPr>" +
                    $"<w:p><w:pPr><w:spacing w:after=\"0\"/></w:pPr><w:r><w:rPr><w:b/><w:color w:val=\"FFFFFF\"/><w:sz w:val=\"19\"/></w:rPr><w:t xml:space=\"preserve\">{EscapeXml(h)}</w:t></w:r></w:p></w:tc>");
            }
            sb.Append("</w:tr>");
        }

        for (int r = 0; r < rows.Count; r++)
        {
            var fill = r % 2 == 1 ? "F8FAFC" : "FFFFFF";
            sb.Append("<w:tr>");
            foreach (var cell in rows[r])
            {
                sb.Append(
                    $"<w:tc><w:tcPr><w:shd w:val=\"clear\" w:color=\"auto\" w:fill=\"{fill}\"/>" +
                    "<w:tcMar><w:top w:w=\"70\" w:type=\"dxa\"/><w:bottom w:w=\"70\" w:type=\"dxa\"/><w:left w:w=\"100\" w:type=\"dxa\"/><w:right w:w=\"100\" w:type=\"dxa\"/></w:tcMar></w:tcPr>");

                var lines = (cell ?? string.Empty).Replace("\r\n", "\n").Split('\n');
                foreach (var line in lines)
                {
                    sb.Append(
                        $"<w:p><w:pPr><w:spacing w:after=\"0\"/></w:pPr><w:r><w:rPr><w:color w:val=\"0F172A\"/><w:sz w:val=\"18\"/></w:rPr><w:t xml:space=\"preserve\">{EscapeXml(line)}</w:t></w:r></w:p>");
                }

                sb.Append("</w:tc>");
            }
            sb.Append("</w:tr>");
        }

        sb.Append("</w:tbl>");
        return sb.ToString();
    }

    private static void WriteDocxPackage(string filePath, string bodyInnerXml, bool landscape)
    {
        var full = Path.GetFullPath(filePath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var sectPr = landscape
            ? "<w:sectPr><w:pgSz w:w=\"16838\" w:h=\"11906\" w:orient=\"landscape\"/><w:pgMar w:top=\"720\" w:right=\"720\" w:bottom=\"720\" w:left=\"720\"/></w:sectPr>"
            : "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\"/></w:sectPr>";

        var docXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
            "<w:body>" + bodyInnerXml + sectPr + "</w:body></w:document>";

        const string contentTypesXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
            "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>" +
            "</Types>";

        const string rootRelsXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
            "</Relationships>";

        const string docRelsXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
            "</Relationships>";

        const string stylesXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
            "<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Calibri\" w:hAnsi=\"Calibri\" w:cs=\"Calibri\"/><w:lang w:val=\"tr-TR\"/></w:rPr></w:rPrDefault></w:docDefaults>" +
            "</w:styles>";

        var temp = full + ".tmp." + Guid.NewGuid().ToString("N")[..8];
        using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            WriteTextEntry(zip, "[Content_Types].xml", contentTypesXml);
            WriteTextEntry(zip, "_rels/.rels", rootRelsXml);
            WriteTextEntry(zip, "word/_rels/document.xml.rels", docRelsXml);
            WriteTextEntry(zip, "word/styles.xml", stylesXml);
            WriteTextEntry(zip, "word/document.xml", docXml);
        }
        File.Move(temp, full, overwrite: true);
    }

    private static void WriteTextEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        sw.Write(content);
    }

    private static string EscapeXml(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
    }
}
