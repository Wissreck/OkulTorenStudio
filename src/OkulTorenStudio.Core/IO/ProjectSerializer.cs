using System.Text.Json;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.IO;

public static class ProjectSerializer
{
    /// <summary>
    /// Crash-safe atomic save: writes to a temporary sibling file and atomically replaces the target.
    /// </summary>
    public static bool SaveProject(ProjectData project, string filePath, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            var fullPath = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = fullPath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
            var json = JsonSerializer.Serialize(project, StudioJsonOptions.Default);
            File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);
            File.Move(tempPath, fullPath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Proje kaydedilemedi: " + ex.Message;
            return false;
        }
    }

    public static bool LoadProject(string filePath, out ProjectData project, out string errorMessage)
    {
        project = ProjectData.CreateBlank();
        errorMessage = string.Empty;
        try
        {
            if (!File.Exists(filePath))
            {
                errorMessage = "Dosya bulunamadı: " + filePath;
                return false;
            }
            var json = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<ProjectData>(json, StudioJsonOptions.Default);
            if (parsed is null)
            {
                errorMessage = "Geçersiz proje dosyası.";
                return false;
            }
            if (parsed.Slides.Count == 0)
            {
                parsed.Slides.Add(SlideData.CreateBlank("Sayfa 1", parsed.PagePreset));
            }
            project = parsed;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = "Proje açılamadı: " + ex.Message;
            return false;
        }
    }

    public static string GetAppDataDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        var dir = Path.Combine(baseDir, "OkulTorenStudio");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static string GetAutoSaveDirectory()
    {
        var dir = Path.Combine(GetAppDataDirectory(), "autosave");
        Directory.CreateDirectory(dir);
        return dir;
    }
}
