using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace OkulTorenStudio.Core.IO;

public static class PdfTableExtractor
{
    private const long MaxPdfFileBytes = 64L * 1024 * 1024;
    private const int MaxPdfPages = 250;

    public static List<string[]> ExtractRows(string filePath)
    {
        return ExtractRows(filePath, out _, out _);
    }

    public static List<string[]> ExtractRows(string filePath, out bool hasSelectableText, out string errorMessage)
    {
        hasSelectableText = false;
        errorMessage = string.Empty;
        var rows = new List<string[]>();

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            errorMessage = "PDF dosyası bulunamadı.";
            return rows;
        }

        try
        {
            var fileLen = new FileInfo(filePath).Length;
            if (fileLen > MaxPdfFileBytes)
            {
                errorMessage = "PDF dosyası çok büyük (64 MB üstü). Yalnızca ilgili sınıf/öğretmen listesi PDF'ini seçin.";
                return rows;
            }

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = PdfDocument.Open(fs);
            int totalChars = 0;
            int pageCount = 0;
            bool truncated = false;

            foreach (var page in document.GetPages())
            {
                pageCount++;
                if (pageCount > MaxPdfPages)
                {
                    truncated = true;
                    break;
                }

                var words = page.GetWords()?.ToList() ?? new List<Word>();
                if (words.Count == 0)
                {
                    var rawText = page.Text;
                    if (!string.IsNullOrWhiteSpace(rawText))
                    {
                        totalChars += rawText.Trim().Length;
                        rows.AddRange(TabularImportHelper.ParseDelimitedText(rawText));
                    }
                    continue;
                }

                foreach (var w in words)
                    totalChars += w.Text?.Length ?? 0;

                var lineClusters = ClusterWordsIntoLines(words);
                foreach (var lineWords in lineClusters)
                {
                    var cells = SplitLineIntoCells(lineWords);
                    if (cells.Length == 0) continue;

                    if (cells.Length == 1 && (cells[0].Contains(';') || cells[0].Contains('\t')))
                    {
                        var delimited = TabularImportHelper.ParseDelimitedText(cells[0]);
                        if (delimited.Count > 0)
                        {
                            rows.AddRange(delimited);
                            continue;
                        }
                    }

                    rows.Add(cells);
                }
            }

            hasSelectableText = totalChars > 0;
            if (!hasSelectableText)
            {
                errorMessage = "Bu PDF dosyasında seçilebilir metin bulunamadı (taranmış görüntü/resim PDF olabilir). Excel, CSV veya metin seçilebilir e-Okul/MEBBİS PDF'i kullanın.";
            }
            else if (truncated)
            {
                errorMessage = $"PDF {MaxPdfPages} sayfadan uzun olduğu için ilk {MaxPdfPages} sayfa işlendi.";
            }
        }
        catch (Exception ex) when (IsPasswordOrEncryptionError(ex))
        {
            hasSelectableText = false;
            errorMessage = "PDF dosyası şifreli/korumalı olduğu için okunamadı.";
            return new List<string[]>();
        }
        catch (Exception ex)
        {
            errorMessage = "PDF okunamadı: " + ex.Message;
            return new List<string[]>();
        }

        return rows;
    }

    private static bool IsPasswordOrEncryptionError(Exception ex)
    {
        var msg = ex.Message ?? string.Empty;
        var typeName = ex.GetType().Name;
        return typeName.Contains("Encryption", StringComparison.OrdinalIgnoreCase)
            || typeName.Contains("Password", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("password", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("encrypted", StringComparison.OrdinalIgnoreCase)
            || msg.Contains("decrypt", StringComparison.OrdinalIgnoreCase);
    }

    private static List<List<Word>> ClusterWordsIntoLines(List<Word> words)
    {
        // PDF origin is bottom-left: sort top-to-bottom (descending MidY), then left-to-right.
        var sorted = words
            .Where(w => !string.IsNullOrWhiteSpace(w.Text))
            .OrderByDescending(w => (w.BoundingBox.Bottom + w.BoundingBox.Top) * 0.5)
            .ThenBy(w => w.BoundingBox.Left)
            .ToList();

        var lines = new List<(double MidY, double AvgHeight, List<Word> Words)>();

        foreach (var word in sorted)
        {
            double midY = (word.BoundingBox.Bottom + word.BoundingBox.Top) * 0.5;
            double h = Math.Max(4.0, word.BoundingBox.Height);

            int bestIdx = -1;
            double bestDist = double.MaxValue;

            // Lines are sorted descending by MidY, check recent lines first
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                double dist = Math.Abs(midY - lines[i].MidY);
                double tol = Math.Max(3.5, Math.Max(lines[i].AvgHeight, h) * 0.55);
                if (dist <= tol && dist < bestDist)
                {
                    bestDist = dist;
                    bestIdx = i;
                }
                else if (lines[i].MidY - midY > tol * 3.0)
                {
                    break;
                }
            }

            if (bestIdx >= 0)
            {
                var entry = lines[bestIdx];
                int n = entry.Words.Count;
                entry.Words.Add(word);
                double newMidY = (entry.MidY * n + midY) / (n + 1);
                double newAvgH = (entry.AvgHeight * n + h) / (n + 1);
                lines[bestIdx] = (newMidY, newAvgH, entry.Words);
            }
            else
            {
                lines.Add((midY, h, new List<Word> { word }));
            }
        }

        return lines
            .OrderByDescending(l => l.MidY)
            .Select(l => l.Words.OrderBy(w => w.BoundingBox.Left).ToList())
            .ToList();
    }

    private static string[] SplitLineIntoCells(List<Word> lineWords)
    {
        if (lineWords.Count == 0) return Array.Empty<string>();

        double totalW = 0;
        int totalChars = 0;
        foreach (var w in lineWords)
        {
            int len = Math.Max(1, w.Text.Trim().Length);
            totalW += Math.Max(1.0, w.BoundingBox.Width);
            totalChars += len;
        }
        double avgCharWidth = Math.Clamp(totalChars > 0 ? totalW / totalChars : 5.5, 3.5, 9.0);
        double cellGapThreshold = Math.Max(10.0, avgCharWidth * 2.2);

        var cells = new List<string>();
        var currentCell = new StringBuilder();
        Word? prev = null;

        foreach (var word in lineWords)
        {
            var text = word.Text.Trim();
            if (text.Length == 0) continue;

            if (text is "|" or ";")
            {
                if (currentCell.Length > 0)
                {
                    cells.Add(currentCell.ToString().Trim());
                    currentCell.Clear();
                }
                prev = word;
                continue;
            }

            if (prev is not null)
            {
                double gap = word.BoundingBox.Left - prev.BoundingBox.Right;
                if (gap > cellGapThreshold)
                {
                    if (currentCell.Length > 0)
                    {
                        cells.Add(currentCell.ToString().Trim());
                        currentCell.Clear();
                    }
                }
                else if (currentCell.Length > 0)
                {
                    currentCell.Append(' ');
                }
            }

            currentCell.Append(text);
            prev = word;
        }

        if (currentCell.Length > 0)
            cells.Add(currentCell.ToString().Trim());

        return cells.Where(c => !string.IsNullOrWhiteSpace(c)).ToArray();
    }
}
