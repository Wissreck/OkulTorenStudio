using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.IO;

public static class PptxHandler
{
    private record SlideRelInfo(string Type, string Target);

    public static bool ImportPptx(string filePath, out List<SlideData> slides, out string errorMessage)
    {
        slides = new List<SlideData>();
        errorMessage = string.Empty;
        try
        {
            using var zip = ZipFile.OpenRead(filePath);
            var slideEntries = zip.Entries
                .Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.OrdinalIgnoreCase)
                         && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                         && !e.FullName.Contains("/_rels/", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => ExtractTrailingNumber(e.Name))
                .ToList();

            if (slideEntries.Count == 0)
            {
                errorMessage = "PPTX dosyasında slayt bulunamadı.";
                return false;
            }

            // Detect slide size from presentation.xml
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
                    if (double.TryParse(sldSz.Attribute("cx")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cx) && cx > 0) emuW = cx;
                    if (double.TryParse(sldSz.Attribute("cy")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cy) && cy > 0) emuH = cy;
                    double ratio = emuW / emuH;
                    if (ratio < 0.88)
                    {
                        slideW = 1240; slideH = 1754; // A4 Portrait
                    }
                    else if (ratio <= 1.18)
                    {
                        slideW = 1080; slideH = 1080; // 1:1 Square
                    }
                    else if (ratio <= 1.375)
                    {
                        slideW = 1600; slideH = 1200; // 4:3
                    }
                    else if (ratio <= 1.55)
                    {
                        slideW = 1754; slideH = 1240; // A4 Landscape
                    }
                    else
                    {
                        slideW = 1920; slideH = 1080; // 16:9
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

                // Load relationships for images & speaker notes
                var relsMap = new Dictionary<string, SlideRelInfo>(StringComparer.OrdinalIgnoreCase);
                var relsPath = $"ppt/slides/_rels/{entry.Name}.rels";
                var relsEntry = zip.GetEntry(relsPath);
                if (relsEntry is not null)
                {
                    using var rs = relsEntry.Open();
                    var rDoc = XDocument.Load(rs);
                    foreach (var rel in rDoc.Descendants().Where(x => x.Name.LocalName == "Relationship"))
                    {
                        var id = rel.Attribute("Id")?.Value;
                        var type = rel.Attribute("Type")?.Value ?? string.Empty;
                        var target = rel.Attribute("Target")?.Value;
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(target))
                        {
                            relsMap[id] = new SlideRelInfo(type, target);
                        }
                    }
                }

                // Speaker notes from linked notesSlide
                var notesRel = relsMap.Values.FirstOrDefault(r =>
                    r.Type.EndsWith("/notesSlide", StringComparison.OrdinalIgnoreCase) ||
                    r.Target.Contains("notesSlide", StringComparison.OrdinalIgnoreCase));
                if (notesRel is not null)
                {
                    slide.SpeakerNotes = ReadNotesText(zip, notesRel.Target);
                }

                using var ss = entry.Open();
                var doc = XDocument.Load(ss);

                // Background fill (solid or linear gradient)
                var bgPr = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "bgPr");
                if (bgPr is not null)
                {
                    var gradFill = bgPr.Elements().FirstOrDefault(e => e.Name.LocalName == "gradFill");
                    if (gradFill is not null)
                    {
                        var stops = gradFill.Descendants().Where(x => x.Name.LocalName == "gs")
                            .Select(gs => gs.Descendants().FirstOrDefault(x => x.Name.LocalName == "srgbClr")?.Attribute("val")?.Value)
                            .Where(v => !string.IsNullOrEmpty(v) && v.Length == 6)
                            .ToList();
                        if (stops.Count >= 2)
                        {
                            slide.Background.Mode = BackgroundFillMode.LinearGradient;
                            slide.Background.PrimaryColor = "#" + stops[0];
                            slide.Background.SecondaryColor = "#" + stops[^1];
                            var angVal = gradFill.Elements().FirstOrDefault(e => e.Name.LocalName == "lin")?.Attribute("ang")?.Value;
                            if (double.TryParse(angVal, NumberStyles.Float, CultureInfo.InvariantCulture, out var ang))
                                slide.Background.GradientAngle = ang / 60000.0;
                        }
                    }
                    else
                    {
                        var bgRgb = bgPr.Descendants().FirstOrDefault(x => x.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
                        if (!string.IsNullOrEmpty(bgRgb) && bgRgb.Length == 6)
                        {
                            slide.Background.PrimaryColor = "#" + bgRgb;
                        }
                    }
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
                        else if (local == "graphicFrame")
                        {
                            var elem = ParseGraphicTable(node, scaleX, scaleY, z++);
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
                double firstW = Math.Max(1.0, slides[0].Width);
                double firstH = Math.Max(1.0, slides[0].Height);
                long cx, cy;
                if (Math.Abs(firstW / firstH - (16.0 / 9.0)) < 0.05)
                {
                    cx = 12192000; cy = 6858000;
                }
                else if (Math.Abs(firstW / firstH - (4.0 / 3.0)) < 0.03)
                {
                    cx = 9144000; cy = 6858000;
                }
                else
                {
                    cx = (long)Math.Round(firstW * 6350.0);
                    cy = (long)Math.Round(firstH * 6350.0);
                }

                // Base OOXML Theme, SlideMaster, and SlideLayout
                WriteZipText(zip, "ppt/theme/theme1.xml", BuildDefaultThemeXml());
                WriteZipText(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                    """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme" Target="../theme/theme1.xml"/></Relationships>""");
                WriteZipText(zip, "ppt/slideMasters/slideMaster1.xml", BuildDefaultSlideMasterXml());
                WriteZipText(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                    """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="../slideMasters/slideMaster1.xml"/></Relationships>""");
                WriteZipText(zip, "ppt/slideLayouts/slideLayout1.xml", BuildDefaultSlideLayoutXml());

                WriteZipText(zip, "_rels/.rels",
                    """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml"/></Relationships>""");

                var presRels = new StringBuilder();
                presRels.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
                presRels.Append("""<Relationship Id="rIdMaster" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster" Target="slideMasters/slideMaster1.xml"/>""");
                presRels.Append("""<Relationship Id="rIdTheme" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme" Target="theme/theme1.xml"/>""");

                var sldIdLst = new StringBuilder();
                for (int i = 1; i <= slides.Count; i++)
                {
                    presRels.Append($"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide{i}.xml"/>""");
                    sldIdLst.Append($"""<p:sldId id="{255 + i}" r:id="rId{i}"/>""");
                }
                presRels.Append("</Relationships>");
                WriteZipText(zip, "ppt/_rels/presentation.xml.rels", presRels.ToString());

                var presXml =
                    $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
                    $"""<p:presentation xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">""" +
                    $"""<p:sldMasterIdLst><p:sldMasterId id="2147483648" r:id="rIdMaster"/></p:sldMasterIdLst>""" +
                    $"""<p:sldIdLst>{sldIdLst}</p:sldIdLst>""" +
                    $"""<p:sldSz cx="{cx}" cy="{cy}"/><p:notesSz cx="{cy}" cy="{cx}"/></p:presentation>""";
                WriteZipText(zip, "ppt/presentation.xml", presXml);

                var notesOverrides = new StringBuilder();
                int imgCounter = 0;

                for (int i = 0; i < slides.Count; i++)
                {
                    var s = slides[i];
                    double sx = cx / Math.Max(1.0, s.Width);
                    double sy = cy / Math.Max(1.0, s.Height);

                    var slideRels = new StringBuilder();
                    slideRels.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
                    slideRels.Append("""<Relationship Id="rIdLayout" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout" Target="../slideLayouts/slideLayout1.xml"/>""");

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
                        string rotAttr = Math.Abs(el.Rotation) > 0.01
                            ? $" rot=\"{(int)Math.Round(el.Rotation * 60000.0)}\""
                            : string.Empty;

                        if (el.Type == ElementType.Table)
                        {
                            spTree.Append(BuildTableGraphicFrameXml(shapeId++, el, x, y, w, h));
                        }
                        else if (el.Type == ElementType.Image && !string.IsNullOrEmpty(el.ImageBase64))
                        {
                            try
                            {
                                var bytes = Convert.FromBase64String(el.ImageBase64);
                                imgCounter++;
                                var ext = DetectImageExtension(bytes);
                                var mediaName = $"image{imgCounter}{ext}";
                                var entry = zip.CreateEntry($"ppt/media/{mediaName}", CompressionLevel.Fastest);
                                using (var ms = entry.Open()) ms.Write(bytes, 0, bytes.Length);
                                var rId = $"rId{relId++}";
                                slideRels.Append($"""<Relationship Id="{rId}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/image" Target="../media/{mediaName}"/>""");
                                spTree.Append($"""<p:pic><p:nvPicPr><p:cNvPr id="{shapeId++}" name="{EscapeXml(el.Name)}"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed="{rId}"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm{rotAttr}><a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom></p:spPr></p:pic>""");
                            }
                            catch { }
                        }
                        else
                        {
                            var prst = el.Type == ElementType.Shape ? ToOoxmlPreset(el.ShapeKind) : "rect";
                            var fillHex = HexRgb(el.FillColor);
                            var fillXml = el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Line
                                ? "<a:noFill/>"
                                : (!string.IsNullOrEmpty(fillHex) ? $"""<a:solidFill><a:srgbClr val="{fillHex}"/></a:solidFill>""" : "<a:noFill/>");

                            var strokeHex = HexRgb(el.StrokeColor);
                            string lnXml = string.Empty;
                            if (el.Type == ElementType.Shape && el.ShapeKind == ShapeKind.Line)
                            {
                                var lHex = strokeHex ?? fillHex ?? "0F172A";
                                long lw = Math.Max(12700, (long)Math.Round(Math.Max(4.0, el.StrokeWidth) * 12700));
                                lnXml = $"""<a:ln w="{lw}"><a:solidFill><a:srgbClr val="{lHex}"/></a:solidFill></a:ln>""";
                            }
                            else if (el.StrokeWidth > 0 && !string.IsNullOrEmpty(strokeHex))
                            {
                                long lw = Math.Max(6350, (long)Math.Round(el.StrokeWidth * 12700));
                                lnXml = $"""<a:ln w="{lw}"><a:solidFill><a:srgbClr val="{strokeHex}"/></a:solidFill></a:ln>""";
                            }

                            var textHex = HexRgb(el.TextColor) ?? "0F172A";
                            var fontSz = (int)Math.Round(Math.Clamp(el.FontSize, 8, 200) * 50);
                            var boldAttr = el.Bold ? " b=\"1\"" : string.Empty;
                            var italAttr = el.Italic ? " i=\"1\"" : string.Empty;
                            var underAttr = el.Underline ? " u=\"sng\"" : string.Empty;
                            var alignAttr = el.TextAlignment switch
                            {
                                "Center" => "ctr",
                                "Right" => "r",
                                _ => "l"
                            };

                            var paragraphs = new StringBuilder();
                            var lines = (el.Text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
                            foreach (var line in lines)
                            {
                                paragraphs.Append($"""<a:p><a:pPr algn="{alignAttr}"/><a:r><a:rPr lang="tr-TR" sz="{fontSz}"{boldAttr}{italAttr}{underAttr}><a:solidFill><a:srgbClr val="{textHex}"/></a:solidFill></a:rPr><a:t>{EscapeXml(line)}</a:t></a:r></a:p>""");
                            }

                            var anchorAttr = el.Type == ElementType.Shape ? " anchor=\"ctr\"" : string.Empty;
                            spTree.Append($"""<p:sp><p:nvSpPr><p:cNvPr id="{shapeId++}" name="{EscapeXml(el.Name)}"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm{rotAttr}><a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/></a:xfrm><a:prstGeom prst="{prst}"><a:avLst/></a:prstGeom>{fillXml}{lnXml}</p:spPr><p:txBody><a:bodyPr wrap="square"{anchorAttr}/><a:lstStyle/>{paragraphs}</p:txBody></p:sp>""");
                        }
                    }

                    // Speaker Notes
                    if (!string.IsNullOrWhiteSpace(s.SpeakerNotes))
                    {
                        int nNum = i + 1;
                        slideRels.Append($"""<Relationship Id="rIdNotes" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide" Target="../notesSlides/notesSlide{nNum}.xml"/>""");
                        notesOverrides.Append($"""<Override PartName="/ppt/notesSlides/notesSlide{nNum}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.notesSlide+xml"/>""");

                        WriteZipText(zip, $"ppt/notesSlides/_rels/notesSlide{nNum}.xml.rels",
                            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="../slides/slide{nNum}.xml"/></Relationships>""");
                        WriteZipText(zip, $"ppt/notesSlides/notesSlide{nNum}.xml", BuildNotesSlideXml(s.SpeakerNotes));
                    }

                    slideRels.Append("</Relationships>");
                    WriteZipText(zip, $"ppt/slides/_rels/slide{i + 1}.xml.rels", slideRels.ToString());

                    var c1Hex = HexRgb(s.Background.PrimaryColor) ?? "FFFFFF";
                    string bgXml;
                    if (s.Background.Mode == BackgroundFillMode.TexturedGradient && s.Background.GradientPreset != TexturedGradientPreset.None)
                    {
                        var def = GradientThemePalettes.Get(s.Background.GradientPreset);
                        var gsList = new StringBuilder();
                        for (int gi = 0; gi < 5; gi++)
                        {
                            int pos = gi * 25000;
                            var stopHex = HexRgb(def.Stops[gi]) ?? c1Hex;
                            gsList.Append($"""<a:gs pos="{pos}"><a:srgbClr val="{stopHex}"/></a:gs>""");
                        }
                        bgXml = $"""<p:bg><p:bgPr><a:gradFill flip="none" rotWithShape="1"><a:gsLst>{gsList}</a:gsLst><a:lin ang="5400000" scaled="1"/></a:gradFill><a:effectLst/></p:bgPr></p:bg>""";
                    }
                    else if (s.Background.Mode == BackgroundFillMode.LinearGradient)
                    {
                        var c2Hex = HexRgb(s.Background.SecondaryColor) ?? c1Hex;
                        int ang = (int)Math.Round(((s.Background.GradientAngle % 360 + 360) % 360) * 60000.0);
                        bgXml = $"""<p:bg><p:bgPr><a:gradFill flip="none" rotWithShape="1"><a:gsLst><a:gs pos="0"><a:srgbClr val="{c1Hex}"/></a:gs><a:gs pos="100000"><a:srgbClr val="{c2Hex}"/></a:gs></a:gsLst><a:lin ang="{ang}" scaled="1"/></a:gradFill><a:effectLst/></p:bgPr></p:bg>""";
                    }
                    else
                    {
                        bgXml = $"""<p:bg><p:bgPr><a:solidFill><a:srgbClr val="{c1Hex}"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>""";
                    }

                    var slideXml = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><p:cSld>{bgXml}<p:spTree>{spTree}</p:spTree></p:cSld></p:sld>""";
                    WriteZipText(zip, $"ppt/slides/slide{i + 1}.xml", slideXml);
                }

                // Write [Content_Types].xml after knowing which notesSlides exist
                var ct = new StringBuilder();
                ct.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
                ct.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
                ct.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
                ct.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
                ct.Append("""<Default Extension="png" ContentType="image/png"/>""");
                ct.Append("""<Default Extension="jpg" ContentType="image/jpeg"/>""");
                ct.Append("""<Default Extension="jpeg" ContentType="image/jpeg"/>""");
                ct.Append("""<Default Extension="gif" ContentType="image/gif"/>""");
                ct.Append("""<Default Extension="bmp" ContentType="image/bmp"/>""");
                ct.Append("""<Override PartName="/ppt/presentation.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"/>""");
                ct.Append("""<Override PartName="/ppt/theme/theme1.xml" ContentType="application/vnd.openxmlformats-officedocument.theme+xml"/>""");
                ct.Append("""<Override PartName="/ppt/slideMasters/slideMaster1.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml"/>""");
                ct.Append("""<Override PartName="/ppt/slideLayouts/slideLayout1.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml"/>""");
                for (int i = 1; i <= slides.Count; i++)
                {
                    ct.Append($"""<Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>""");
                }
                ct.Append(notesOverrides);
                ct.Append("</Types>");
                WriteZipText(zip, "[Content_Types].xml", ct.ToString());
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

    private static string BuildTableGraphicFrameXml(int shapeId, CanvasElementData el, long x, long y, long w, long h)
    {
        var rows = el.TableCells is { Count: > 0 }
            ? el.TableCells
            : new List<List<string>> { new() { "Başlık 1", "Başlık 2" }, new() { "Veri 1", "Veri 2" } };
        int rowCount = rows.Count;
        int colCount = Math.Max(1, rows.Max(r => r.Count));
        long colW = Math.Max(50000, w / colCount);
        long rowH = Math.Max(50000, h / rowCount);
        var hdrHex = HexRgb(el.FillColor) ?? "1E3A8A";
        int fontSz = (int)Math.Round(Math.Clamp(el.FontSize, 10, 48) * 50);

        var gridCols = new StringBuilder();
        for (int c = 0; c < colCount; c++)
            gridCols.Append($"""<a:gridCol w="{colW}"/>""");

        var trXml = new StringBuilder();
        for (int r = 0; r < rowCount; r++)
        {
            trXml.Append($"""<a:tr h="{rowH}">""");
            var rowBg = r == 0 ? hdrHex : (r % 2 == 1 ? "FFFFFF" : "F8FAFC");
            var textHex = r == 0 ? "FFFFFF" : "0F172A";
            var boldAttr = r == 0 ? " b=\"1\"" : string.Empty;

            for (int c = 0; c < colCount; c++)
            {
                var text = c < rows[r].Count ? rows[r][c] : string.Empty;
                trXml.Append(
                    $"""<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang="tr-TR" sz="{fontSz}"{boldAttr}><a:solidFill><a:srgbClr val="{textHex}"/></a:solidFill></a:rPr><a:t>{EscapeXml(text)}</a:t></a:r></a:p></a:txBody>""" +
                    $"""<a:tcPr anchor="ctr"><a:lnL w="12700"><a:solidFill><a:srgbClr val="CBD5E1"/></a:solidFill></a:lnL><a:lnR w="12700"><a:solidFill><a:srgbClr val="CBD5E1"/></a:solidFill></a:lnR><a:lnT w="12700"><a:solidFill><a:srgbClr val="CBD5E1"/></a:solidFill></a:lnT><a:lnB w="12700"><a:solidFill><a:srgbClr val="CBD5E1"/></a:solidFill></a:lnB><a:solidFill><a:srgbClr val="{rowBg}"/></a:solidFill></a:tcPr></a:tc>""");
            }
            trXml.Append("</a:tr>");
        }

        return
            $"""<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id="{shapeId}" name="{EscapeXml(el.Name)}"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp="1"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>""" +
            $"""<p:xfrm><a:off x="{x}" y="{y}"/><a:ext cx="{w}" cy="{h}"/></p:xfrm>""" +
            $"""<a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table"><a:tbl><a:tblPr firstRow="1" bandRow="1"/><a:tblGrid>{gridCols}</a:tblGrid>{trXml}</a:tbl></a:graphicData></a:graphic></p:graphicFrame>""";
    }

    private static string BuildNotesSlideXml(string notesText)
    {
        var paras = new StringBuilder();
        foreach (var line in notesText.Replace("\r\n", "\n").Split('\n'))
        {
            paras.Append($"""<a:p><a:r><a:rPr lang="tr-TR"/><a:t>{EscapeXml(line)}</a:t></a:r></a:p>""");
        }
        return
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
            $"""<p:notes xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">""" +
            $"""<p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>""" +
            $"""<p:sp><p:nvSpPr><p:cNvPr id="2" name="Notes Placeholder"/><p:cNvSpPr/><p:nvPr><p:ph type="body" idx="1"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>{paras}</p:txBody></p:sp>""" +
            $"""</p:spTree></p:cSld></p:notes>""";
    }

    private static string ReadNotesText(ZipArchive zip, string target)
    {
        try
        {
            var norm = target.Replace("../", "ppt/", StringComparison.Ordinal).TrimStart('/');
            if (!norm.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase))
                norm = "ppt/slides/" + norm;
            var entry = zip.GetEntry(norm);
            if (entry is null) return string.Empty;
            using var s = entry.Open();
            var doc = XDocument.Load(s);
            var sb = new StringBuilder();
            foreach (var p in doc.Descendants().Where(x => x.Name.LocalName == "p"))
            {
                var line = string.Concat(p.Elements().Where(x => x.Name.LocalName == "r")
                    .SelectMany(r => r.Elements().Where(t => t.Name.LocalName == "t"))
                    .Select(t => t.Value));
                if (sb.Length > 0 && line.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            return sb.ToString().Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static CanvasElementData? ParseShapeOrText(XElement sp, double scaleX, double scaleY, int z)
    {
        var xfrm = sp.Descendants().FirstOrDefault(x => x.Name.LocalName == "xfrm");
        double x = 120, y = 120, w = 800, h = 160, rot = 0;
        if (xfrm is not null)
        {
            var off = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "off");
            var ext = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "ext");
            if (double.TryParse(off?.Attribute("x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ox)) x = ox * scaleX;
            if (double.TryParse(off?.Attribute("y")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var oy)) y = oy * scaleY;
            if (double.TryParse(ext?.Attribute("cx")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecx) && ecx > 0) w = ecx * scaleX;
            if (double.TryParse(ext?.Attribute("cy")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecy) && ecy > 0) h = ecy * scaleY;
            if (double.TryParse(xfrm.Attribute("rot")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rVal)) rot = rVal / 60000.0;
        }

        var paragraphs = sp.Descendants().Where(n => n.Name.LocalName == "p").ToList();
        var sb = new StringBuilder();
        double fontSize = 36;
        bool bold = false, italic = false, underline = false;
        string textColor = "#0F172A";
        string textAlignment = "Left";

        foreach (var p in paragraphs)
        {
            var pPr = p.Elements().FirstOrDefault(n => n.Name.LocalName == "pPr");
            var algn = pPr?.Attribute("algn")?.Value;
            if (!string.IsNullOrEmpty(algn))
            {
                textAlignment = algn switch
                {
                    "ctr" => "Center",
                    "r" => "Right",
                    _ => "Left"
                };
            }

            var texts = p.Descendants().Where(n => n.Name.LocalName == "t").Select(t => t.Value);
            var line = string.Concat(texts);
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(line);

            var rPr = p.Descendants().FirstOrDefault(n => n.Name.LocalName == "rPr");
            if (rPr is not null)
            {
                if (double.TryParse(rPr.Attribute("sz")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sz) && sz > 0)
                    fontSize = Math.Clamp(sz / 50.0, 10, 180);
                if (rPr.Attribute("b")?.Value == "1") bold = true;
                if (rPr.Attribute("i")?.Value == "1") italic = true;
                var uAttr = rPr.Attribute("u")?.Value;
                if (!string.IsNullOrEmpty(uAttr) && uAttr != "none") underline = true;
                var rgb = rPr.Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
                if (!string.IsNullOrEmpty(rgb) && rgb.Length == 6) textColor = "#" + rgb;
            }
        }

        var spPr = sp.Elements().FirstOrDefault(e => e.Name.LocalName == "spPr");
        var fillRgb = spPr?.Elements().FirstOrDefault(e => e.Name.LocalName == "solidFill")?
            .Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
        var lnEl = spPr?.Elements().FirstOrDefault(e => e.Name.LocalName == "ln");
        var strokeRgb = lnEl?.Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
        double strokeW = 0;
        if (double.TryParse(lnEl?.Attribute("w")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var wEmu) && wEmu > 0)
            strokeW = Math.Clamp(wEmu / 12700.0, 1, 24);

        var prstStr = spPr?.Elements().FirstOrDefault(e => e.Name.LocalName == "prstGeom")?.Attribute("prst")?.Value;
        var shapeKind = FromOoxmlPreset(prstStr);

        var text = sb.ToString().Trim();
        if (string.IsNullOrEmpty(text) && string.IsNullOrEmpty(fillRgb) && string.IsNullOrEmpty(strokeRgb)) return null;

        bool isShape = !string.IsNullOrEmpty(fillRgb) || !string.IsNullOrEmpty(strokeRgb) || shapeKind != ShapeKind.Rectangle;
        return new CanvasElementData
        {
            Name = string.IsNullOrEmpty(text) ? PagePresetHelper.GetShapeDisplayName(shapeKind) : "Metin",
            Type = isShape && string.IsNullOrEmpty(text) || (!string.IsNullOrEmpty(fillRgb) || shapeKind != ShapeKind.Rectangle) ? ElementType.Shape : ElementType.Text,
            ShapeKind = shapeKind,
            X = x,
            Y = y,
            Width = Math.Max(40, w),
            Height = Math.Max(20, h),
            Rotation = rot,
            ZIndex = z,
            Text = text,
            FontSize = fontSize,
            Bold = bold,
            Italic = italic,
            Underline = underline,
            TextColor = textColor,
            TextAlignment = textAlignment,
            FillColor = !string.IsNullOrEmpty(fillRgb) ? "#" + fillRgb : "#00000000",
            StrokeColor = !string.IsNullOrEmpty(strokeRgb) ? "#" + strokeRgb : "#00000000",
            StrokeWidth = strokeW
        };
    }

    private static CanvasElementData? ParsePicture(XElement pic, Dictionary<string, SlideRelInfo> rels, ZipArchive zip, double scaleX, double scaleY, int z)
    {
        var blip = pic.Descendants().FirstOrDefault(n => n.Name.LocalName == "blip");
        var embedId = blip?.Attributes().FirstOrDefault(a => a.Name.LocalName == "embed")?.Value;
        if (string.IsNullOrEmpty(embedId) || !rels.TryGetValue(embedId, out var relInfo)) return null;

        var normTarget = relInfo.Target.Replace("../", "ppt/", StringComparison.Ordinal).TrimStart('/');
        if (!normTarget.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase))
            normTarget = "ppt/slides/" + normTarget;

        var mediaEntry = zip.GetEntry(normTarget);
        if (mediaEntry is null) return null;

        using var ms = new MemoryStream();
        using (var es = mediaEntry.Open()) es.CopyTo(ms);

        double x = 160, y = 160, w = 640, h = 420, rot = 0;
        var xfrm = pic.Descendants().FirstOrDefault(n => n.Name.LocalName == "xfrm");
        if (xfrm is not null)
        {
            var off = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "off");
            var ext = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "ext");
            if (double.TryParse(off?.Attribute("x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ox)) x = ox * scaleX;
            if (double.TryParse(off?.Attribute("y")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var oy)) y = oy * scaleY;
            if (double.TryParse(ext?.Attribute("cx")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecx) && ecx > 0) w = ecx * scaleX;
            if (double.TryParse(ext?.Attribute("cy")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecy) && ecy > 0) h = ecy * scaleY;
            if (double.TryParse(xfrm.Attribute("rot")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var rVal)) rot = rVal / 60000.0;
        }

        return new CanvasElementData
        {
            Name = Path.GetFileNameWithoutExtension(normTarget),
            Type = ElementType.Image,
            X = x,
            Y = y,
            Width = Math.Max(40, w),
            Height = Math.Max(40, h),
            Rotation = rot,
            ZIndex = z,
            ImageBase64 = Convert.ToBase64String(ms.ToArray())
        };
    }

    private static CanvasElementData? ParseGraphicTable(XElement gf, double scaleX, double scaleY, int z)
    {
        var tbl = gf.Descendants().FirstOrDefault(n => n.Name.LocalName == "tbl");
        if (tbl is null) return null;

        double x = 120, y = 200, w = 1200, h = 500;
        var xfrm = gf.Elements().FirstOrDefault(e => e.Name.LocalName == "xfrm");
        if (xfrm is not null)
        {
            var off = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "off");
            var ext = xfrm.Elements().FirstOrDefault(e => e.Name.LocalName == "ext");
            if (double.TryParse(off?.Attribute("x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ox)) x = ox * scaleX;
            if (double.TryParse(off?.Attribute("y")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var oy)) y = oy * scaleY;
            if (double.TryParse(ext?.Attribute("cx")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecx) && ecx > 0) w = ecx * scaleX;
            if (double.TryParse(ext?.Attribute("cy")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecy) && ecy > 0) h = ecy * scaleY;
        }

        var cells = new List<List<string>>();
        string? hdrHex = null;
        foreach (var tr in tbl.Elements().Where(e => e.Name.LocalName == "tr"))
        {
            var row = new List<string>();
            foreach (var tc in tr.Elements().Where(e => e.Name.LocalName == "tc"))
            {
                if (hdrHex is null)
                {
                    hdrHex = tc.Elements().FirstOrDefault(e => e.Name.LocalName == "tcPr")?
                        .Elements().FirstOrDefault(e => e.Name.LocalName == "solidFill")?
                        .Descendants().FirstOrDefault(n => n.Name.LocalName == "srgbClr")?.Attribute("val")?.Value;
                }
                var val = string.Join("\n", tc.Descendants().Where(p => p.Name.LocalName == "p")
                    .Select(p => string.Concat(p.Descendants().Where(t => t.Name.LocalName == "t").Select(t => t.Value))));
                row.Add(val);
            }
            if (row.Count > 0) cells.Add(row);
        }

        if (cells.Count == 0) return null;
        return new CanvasElementData
        {
            Name = "Tablo",
            Type = ElementType.Table,
            X = x,
            Y = y,
            Width = Math.Max(120, w),
            Height = Math.Max(80, h),
            ZIndex = z,
            FillColor = !string.IsNullOrEmpty(hdrHex) ? "#" + hdrHex : "#1E3A8A",
            StrokeColor = "#CBD5E1",
            StrokeWidth = 2,
            FontSize = 22,
            TableCells = cells
        };
    }

    private static string ToOoxmlPreset(ShapeKind kind) => kind switch
    {
        ShapeKind.RoundedRect => "roundRect",
        ShapeKind.Ellipse => "ellipse",
        ShapeKind.Triangle => "triangle",
        ShapeKind.Diamond => "diamond",
        ShapeKind.Star => "star5",
        ShapeKind.ArrowRight => "rightArrow",
        ShapeKind.Line => "line",
        ShapeKind.BannerRibbon => "ribbon2",
        ShapeKind.BadgeRosette => "star16",
        _ => "rect"
    };

    private static ShapeKind FromOoxmlPreset(string? prst) => prst switch
    {
        "roundRect" => ShapeKind.RoundedRect,
        "ellipse" => ShapeKind.Ellipse,
        "triangle" => ShapeKind.Triangle,
        "diamond" => ShapeKind.Diamond,
        "star5" => ShapeKind.Star,
        "rightArrow" => ShapeKind.ArrowRight,
        "line" => ShapeKind.Line,
        "ribbon2" => ShapeKind.BannerRibbon,
        "star16" => ShapeKind.BadgeRosette,
        _ => ShapeKind.Rectangle
    };

    private static string DetectImageExtension(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return ".jpg";
        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return ".png";
        if (bytes.Length >= 4 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38) return ".gif";
        if (bytes.Length >= 2 && bytes[0] == 0x42 && bytes[1] == 0x4D) return ".bmp";
        return ".png";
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

    private static string EscapeXml(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (char ch in value)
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

    private static string BuildDefaultThemeXml() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
        """<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="OkulToren Theme"><a:themeElements>""" +
        """<a:clrScheme name="Office"><a:dk1><a:sysClr val="windowText" lastClr="000000"/></a:dk1><a:lt1><a:sysClr val="window" lastClr="FFFFFF"/></a:lt1><a:dk2><a:srgbClr val="1E293B"/></a:dk2><a:lt2><a:srgbClr val="F8FAFC"/></a:lt2><a:accent1><a:srgbClr val="2563EB"/></a:accent1><a:accent2><a:srgbClr val="DC2626"/></a:accent2><a:accent3><a:srgbClr val="059669"/></a:accent3><a:accent4><a:srgbClr val="D97706"/></a:accent4><a:accent5><a:srgbClr val="7C3AED"/></a:accent5><a:accent6><a:srgbClr val="0284C7"/></a:accent6><a:hlink><a:srgbClr val="2563EB"/></a:hlink><a:folHlink><a:srgbClr val="6D28D9"/></a:folHlink></a:clrScheme>""" +
        """<a:fontScheme name="Office"><a:majorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont><a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme>""" +
        """<a:fmtScheme name="Office"><a:fillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst><a:lnStyleLst><a:ln w="9525"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="19050"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln><a:ln w="25400"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:ln></a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>""" +
        """</a:themeElements></a:theme>""";

    private static string BuildDefaultSlideMasterXml() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
        """<p:sldMaster xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">""" +
        """<p:cSld><p:bg><p:bgRef idx="1001"><a:schemeClr val="bg1"/></p:bgRef></p:bg><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld>""" +
        """<p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>""" +
        """<p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst>""" +
        """</p:sldMaster>""";

    private static string BuildDefaultSlideLayoutXml() =>
        """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" +
        """<p:sldLayout xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" type="blank" preserve="1">""" +
        """<p:cSld name="Blank"><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld>""" +
        """</p:sldLayout>""";
}
