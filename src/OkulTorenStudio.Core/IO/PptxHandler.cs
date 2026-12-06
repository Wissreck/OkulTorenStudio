using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.IO;

public static class PptxHandler
{
    private const double EmuPerPixel = 9525.0; // 914400 EMU/inch at 96 DPI -> 12192000 x 6858000 for 16:9

    public static bool ImportPptx(string filePath, out List<SlideData> slides, out string errorMessage)
    {
        slides = new List<SlideData>();
        errorMessage = string.Empty;
        try
        {
            using var zip = ZipFile.OpenRead(filePath);
            var slideEntries = zip.Entries
                .Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)
                         && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => ExtractTrailingNumber(e.Name))
                .ToList();

            if (slideEntries.Count == 0)
            {
                errorMessage = "PPTX dosyasında slayt bulunamadı.";
                return false;
            }

            // Read presentation slide size if present
            double slideW = 1920, slideH = 1080;
            double emuW = 12192000, emuH = 6858000;
            var presEntry = zip.GetEntry("ppt/presentation.xml");
            if (presEntry is not null)
            {
                using var ps = presEntry.Open();
                var pDoc = XDocument.Load(ps);
                var sldSz = pDoc.Descendants().FirstOrDefault(x => x.Name.LocalName == "sldSz");
                if (sldSz is not null)
                {
                    if (double.TryParse(sldSz.Attribute("cx")?.Value, out var cx) && cx > 0) emuW = cx;
                    if (double.TryParse(sldSz.Attribute("cy")?.Value, out var cy) && cy > 0) emuH = cy;
                    if (Math.Abs((emuW / emuH) - (4.0 / 3.0)) < 0.08)
                    {
                        slideW = 1600;
                        slideH = 1200;
                    }
                }
            }

            double scaleX = slideW / emuW;
            double scaleY = slideH / emuH;

            int slideNum = 0;
            foreach (var entry in slideEntries)
            {
                slideNum++;
                var slide = new SlideData
                {
                    Title = $"Slayt {slideNum}",
                    Width = slideW,
                    Height = slideH,
                    Background = new BackgroundStyle { Mode = BackgroundFillMode.Solid, PrimaryColor = "#FFFFFF" }
                };

                // Load relationships for images
                var relsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var relsPath = $"ppt/slides/_rels/{entry.Name}.rels";
                var relsEntry = zip.GetEntry(relsPath);
                if (relsEntry is not null)
                {
                    using var rs = relsEntry.Open();
                    var rDoc = XDocument.Load(rs);
                    foreach (var rel in rDoc.Descendants().Where(x => x.Name.LocalName == "Relationship"))
                    {
                        var id = rel.Attribute("Id")?.Value;
                        var target = rel.Attribute("Target")?.Value;
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target))
                        {
                            relsMap[id] = target;
                        }
                    }
                }

                using var ss = entry.Open();
                var doc = XDocument.Load(ss);

                // Background solid color if specified
                var bgPr = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "bgPr");
                var bgRgb = bgPr?.Descendants().FirstOrDefault(x => x.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
                if (!string.IsNullOrEmpty(bgRgb) && bgRgb.Length == 6)
                {
                    slide.Background.PrimaryColor = "#" + bgRgb;
                }

                int z = 1;
                var spTree = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "spTree");
                if (spTree is not null)
                {
                    foreach (var node in spTree.Elements())
                    {
                        var local = node.Name.LocalName;
                        if (local == "sp")
                        {
                            var elem = ParseShapeOrText(node, scaleX, scaleY, z++);
                            if (elem is not null) slide.Elements.Add(elem);
                        }
                        else if (local == "pic")
                        {
                            var elem = ParsePicture(node, relsMap, zip, scaleX, scaleY, z++);
                            if (elem is not null) slide.Elements.Add(elem);
                        }
                    }
                }

                slides.Add(slide);
            }

            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "PPTX okuma hatası: " + ex.Message;
            return false;
        }
    }

    public static bool ExportPptx(IReadOnlyList<SlideData> slides, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            if (slides.Count == 0)
            {
                errorMessage = "Dışa aktarılacak slayt yok.";
                return false;
            }

            var fullPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var tempPath = fullPath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                long cx = (long)Math.Round(slides[0].Width * 6350.0);
                long cy = (long)Math.Round(slides[0].Height * 6350.0);
                if (slides[0].Width >= 1900 && slides[0].Height >= 1000)
                {
                    cx = 12192000;
                    cy = 6858000;
                }

                var ct = new StringBuilder();
                ct.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
                ct.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
                ct.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
                ct.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
                ct.Append("""<Default Extension="png" ContentType="image/png"/>""");
                ct.Append("""<Override PartName="/ppt/presentation.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"/>""");
                for (int i = 1; i <= slides.Count; i++)
                {
                    ct.Append($"""<Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>""");
                }
                ct.Append("</Types>");
                WriteZipText(zip, "[Content_Types].xml", ct.ToString());

                WriteZipText(zip, "_rels/.rels",
                    """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml"/></Relationships>""");

                var presRels = new StringBuilder();
                presRels.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
                var sldIdLst = new StringBuilder();
                for (int i = 1; i <= slides.Count; i++)
                {
                    presRels.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide{i}.xml"/>""");
                    sldIdLst.Append($"""<p:sldId id="{255 + i}" r:id="rId{i}"/>""");
                }
                presRels.Append("</Relationships>");
                WriteZipText(zip, "ppt/_rels/presentation.xml.rels", presRels.ToString());

                var presXml = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:presentation xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><p:sldIdLst>{sldIdLst}</p:sldIdLst><p:sldSz cx="{cx}" cy="{cy}"/><p:notesSz cx="{cy}" cy="{cx}"/></p:presentation>""";
                WriteZipText(zip, "ppt/presentation.xml", presXml);

                int imgCounter = 0;
                for (int i = 0; i < slides.Count; i++)
                {
                    var s = slides[i];
                    double sx = cx / Math.Max(1.0, s.Width);
                    double sy = cy / Math.Max(1.0, s.Height);

                    var slideRels = new StringBuilder();
                    slideRels.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");

                    var spTree = new StringBuilder();
                    spTree.Append("""<p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>""");

                    int shapeId = 2;
                    int relId = 1;
                    foreach (var el in s.Elements.OrderBy(e => e.ZIndex))
                    {
                        long x = (long)Math.Round(el.X * sx);
                        long y = (long)Math.Round(el.Y * sy);
                        long w = Math.Max(10000, (long)Math.Round(el.Width * sx));
                        long h = Math.Max(10000, (long)Math.Round(el.Height * sy));

                        if (el.Type == ElementType.Image && !string.IsNullOrEmpty(el.ImageBase64))
                        {
                            try
                            {
                                var bytes = Convert.FromBase64String(el.ImageBase64);
                                imgCounter++;
                                var mediaName = $"image{imgCounter}.png";
                                var entry = zip.CreateEntry($"ppt/media/{mediaName}", CompressionLevel.Fastest);
                                using (var ms = entry.Open()) ms.Write(bytes, 0, bytes.Length);
                                var rId = $"rId{relId++}";
                                slideRels.Append($"""<Relationship Id="{rId}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/{mediaName}"/>""");
                                spTree.Append($"""<p:pic><p:nvPicPr><p:cNvPr id="{shapeId++}" name="{EscapeXml(el.Name)}"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed="{rId}"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr></p:pic>""");
                            }
                            catch { }
                        }
                        else
                        {
                            var prst = el.ShapeKind == ShapeKind.Ellipse ? "ellipse" : (el.ShapeKind == ShapeKind.RoundedRect ? "roundRect" : "rect");
                            var fillHex = HexRgb(el.FillColor);
                            var fillXml = !string.IsNullOrEmpty(fillHex) ? $"""<a:solidFill><a:srgbClr val="{fillHex}"/></a:solidFill>""" : "<a:noFill/>";
                            var textHex = HexRgb(el.TextColor) ?? "0F172A";
                            var fontSz = (int)Math.Round(Math.Clamp(el.FontSize, 8, 200) * 75); // hundredths of pt
                            var boldAttr = el.Bold ? " b=\"1\"" : "";
                            var italAttr = el.Italic ? " i=\"1\"" : "";
                            var alignAttr = el.TextAlignment switch
                            {
                                "Center" => "ctr",
                                "Right" => "r",
                                _ => "l"
                            };

                            var paragraphs = new StringBuilder();
                            var lines = (el.Text ?? string.Empty).Split('\n');
                            foreach (var line in lines)
                            {
                                paragraphs.Append($"""<a:p><a:pPr algn="{alignAttr}"/><a:r><a:rPr lang="tr-TR" sz="{fontSz}"{boldAttr}{italAttr}><a:solidFill><a:srgbClr val="{textHex}"/></a:solidFill></a:rPr><a:t>{EscapeXml(line)}</a:t></a:r></a:p>""");
                            }

                            spTree.Append($"""<p:sp><p:nvSpPr><p:cNvPr id="{shapeId++}" name="{EscapeXml(el.Name)}"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/></a:xfrm><a:prstGeom prst="{prst}"><a:avLst/></a:prstGeom>{fillXml}</p:spPr><p:txBody><a:bodyPr wrap="square"/><a:lstStyle/>{paragraphs}</p:txBody></p:sp>""");
                        }
                    }

                    slideRels.Append("</Relationships>");
                    WriteZipText(zip, $"ppt/slides/_rels/slide{i + 1}.xml.rels", slideRels.ToString());

                    var bgHex = HexRgb(s.Background.PrimaryColor) ?? "FFFFFF";
                    var slideXml = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val="{bgHex}"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>{spTree}</p:spTree></p:cSld></p:sld>""";
                    WriteZipText(zip, $"ppt/slides/slide{i + 1}.xml", slideXml);
                }
            }

            File.Move(tempPath, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "PPTX dışa aktarma hatası: " + ex.Message;
            return false;
        }
    }

    private static CanvasElementData? ParseShapeOrText(XElement sp, double scaleX, double scaleY, int z)
    {
        var xfrm = sp.Descendants().FirstOrDefault(x => x.Name.LocalName == "xfrm");
        double x = 120, y = 120, w = 800, h = 160;
        if (xfrm is not null)
        {
            var off = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "off");
            var ext = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "ext");
            if (double.TryParse(off?.Attribute("x")?.Value, out var ox)) x = ox * scaleX;
            if (double.TryParse(off?.Attribute("y")?.Value, out var oy)) y = oy * scaleY;
            if (double.TryParse(ext?.Attribute("cx")?.Value, out var ecx) && ecx > 0) w = ecx * scaleX;
            if (double.TryParse(ext?.Attribute("cy")?.Value, out var ecy) && ecy > 0) h = ecy * scaleY;
        }

        var paragraphs = sp.Descendants().Where(n => n.Name.LocalName == "p").ToList();
        var sb = new StringBuilder();
        double fontSize = 36;
        bool bold = false;
        string textColor = "#0F172A";
        foreach (var p in paragraphs)
        {
            var texts = p.Descendants().Where(n => n.Name.LocalName == "t").Select(t => t.Value);
            var line = string.Concat(texts);
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(line);

            var rPr = p.Descendants().FirstOrDefault(n => n.Name.LocalName == "rPr");
            if (rPr is not null)
            {
                if (double.TryParse(rPr.Attribute("sz")?.Value, out var sz) && sz > 0)
                    fontSize = Math.Clamp(sz / 75.0, 12, 120);
                if (rPr.Attribute("b")?.Value == "1") bold = true;
                var rgb = rPr.Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
                if (!string.IsNullOrEmpty(rgb) && rgb.Length == 6) textColor = "#" + rgb;
            }
        }

        var fillRgb = sp.Elements().FirstOrDefault(e => e.Name.LocalName == "spPr")?
            .Elements().FirstOrDefault(e => e.Name.LocalName == "solidFill")?
            .Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;

        var text = sb.ToString().Trim();
        if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(fillRgb)) return null;

        return new CanvasElementData
        {
            Name = string.IsNullOrEmpty(text) ? "Şekil" : "Metin",
            Type = string.IsNullOrEmpty(text) ? ElementType.Shape : ElementType.Text,
            X = x,
            Y = y,
            Width = Math.Max(40, w),
            Height = Math.Max(30, h),
            ZIndex = z,
            Text = text,
            FontSize = fontSize,
            Bold = bold,
            TextColor = textColor,
            FillColor = !string.IsNullOrEmpty(fillRgb) ? "#" + fillRgb : "#00000000"
        };
    }

    private static CanvasElementData? ParsePicture(XElement pic, Dictionary<string, string> rels, ZipArchive zip, double scaleX, double scaleY, int z)
    {
        var blip = pic.Descendants().FirstOrDefault(n => n.Name.LocalName == "blip");
        var embedId = blip?.Attributes().FirstOrDefault(a => a.Name.LocalName == "embed")?.Value;
        if (string.IsNullOrEmpty(embedId) || !rels.TryGetValue(embedId, out var target)) return null;

        var normTarget = target.Replace("../", "ppt/", StringComparison.Ordinal).TrimStart('/');
        if (!normTarget.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase))
            normTarget = "ppt/slides/" + normTarget;

        var mediaEntry = zip.GetEntry(normTarget);
        if (mediaEntry is null) return null;

        using var ms = new MemoryStream();
        using (var es = mediaEntry.Open()) es.CopyTo(ms);

        double x = 160, y = 160, w = 640, h = 420;
        var xfrm = pic.Descendants().FirstOrDefault(n => n.Name.LocalName == "xfrm");
        if (xfrm is not null)
        {
            var off = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "off");
            var ext = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "ext");
            if (double.TryParse(off?.Attribute("x")?.Value, out var ox)) x = ox * scaleX;
            if (double.TryParse(off?.Attribute("y")?.Value, out var oy)) y = oy * scaleY;
            if (double.TryParse(ext?.Attribute("cx")?.Value, out var ecx) && ecx > 0) w = ecx * scaleX;
            if (double.TryParse(ext?.Attribute("cy")?.Value, out var ecy) && ecy > 0) h = ecy * scaleY;
        }

        return new CanvasElementData
        {
            Name = Path.GetFileNameWithoutExtension(normTarget),
            Type = ElementType.Image,
            X = x,
            Y = y,
            Width = Math.Max(40, w),
            Height = Math.Max(40, h),
            ZIndex = z,
            ImageBase64 = Convert.ToBase64String(ms.ToArray())
        };
    }

    private static int ExtractTrailingNumber(string name)
    {
        var digits = new string(name.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    private static void WriteZipText(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Fastest);
        using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        sw.Write(content);
    }

    private static string EscapeXml(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty
            : value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    private static string? HexRgb(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var s = hex.Trim().TrimStart('#');
        if (s.Length == 8)
        {
            if (s.StartsWith("00", StringComparison.OrdinalIgnoreCase)) return null;
            return s[2..].ToUpperInvariant();
        }
        return s.Length == 6 ? s.ToUpperInvariant() : null;
    }
}
