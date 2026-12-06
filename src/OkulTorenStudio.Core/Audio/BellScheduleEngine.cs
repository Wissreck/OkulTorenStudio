using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OkulTorenStudio.Core.IO;
using OkulTorenStudio.Core.Models;

namespace OkulTorenStudio.Core.Audio;

public class AudioEngine : IDisposable
{
    private Process? _activeProcess;
    public event Action<string, bool>? StatusChanged;

    public void PlayFile(string filePath, string? displayLabel = null)
    {
        StopAll();
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            StatusChanged?.Invoke("Ses dosyası bulunamadı.", false);
            return;
        }

        try
        {
            var label = string.IsNullOrWhiteSpace(displayLabel) ? Path.GetFileName(filePath) : displayLabel;
            ProcessStartInfo psi;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // Uses built-in Windows PresentationCore MediaPlayer via PowerShell (supports MP3, WAV, WMA, M4A)
                var escaped = filePath.Replace("'", "''");
                var script =
                    "Add-Type -AssemblyName presentationCore; " +
                    "$p = New-Object System.Windows.Media.MediaPlayer; " +
                    $"$p.Open([Uri]::new('{escaped}')); " +
                    "$p.Play(); Start-Sleep -Milliseconds 600; " +
                    "while (-not $p.NaturalDuration.HasTimeSpan -and $i -lt 20) { Start-Sleep -Milliseconds 150; $i++ }; " +
                    "$dur = if ($p.NaturalDuration.HasTimeSpan) { [Math]::Min(600, [Math]::Ceiling($p.NaturalDuration.TimeSpan.TotalSeconds)) } else { 15 }; " +
                    "Start-Sleep -Seconds $dur; $p.Stop(); $p.Close();";
                psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -WindowStyle Hidden -Command \"{script}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
            }
            else
            {
                // Linux / Pardus: try ffplay, then paplay, then aplay
                var player = FindLinuxPlayer();
                if (player == "ffplay")
                    psi = new ProcessStartInfo("ffplay", $"-nodisp -autoexit -loglevel quiet \"{filePath}\"");
                else if (player == "paplay")
                    psi = new ProcessStartInfo("paplay", $"\"{filePath}\"");
                else
                    psi = new ProcessStartInfo("aplay", $"\"{filePath}\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
            }

            _activeProcess = Process.Start(psi);
            StatusChanged?.Invoke($"Çalıyor: {label}", true);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("Ses çalma hatası: " + ex.Message, false);
        }
    }

    public void StopAll()
    {
        if (_activeProcess is not null)
        {
            try
            {
                if (!_activeProcess.HasExited) _activeProcess.Kill(true);
            }
            catch { }
            _activeProcess.Dispose();
            _activeProcess = null;
            StatusChanged?.Invoke("Ses durduruldu.", false);
        }
    }

    private static string FindLinuxPlayer()
    {
        foreach (var cmd in new[] { "ffplay", "paplay", "aplay" })
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in pathEnv.Split(':'))
            {
                if (File.Exists(Path.Combine(dir, cmd))) return cmd;
            }
        }
        return "aplay";
    }

    public void Dispose() => StopAll();
}

public class BellPeriod
{
    public int Number { get; set; }
    public string Title { get; set; } = "1. Ders";
    public string EntryTime { get; set; } = "08:30";
    public string ExitTime { get; set; } = "09:10";
    public bool Enabled { get; set; } = true;
}

public class BellPlan
{
    public bool Active { get; set; } = false;
    public int PeriodCount { get; set; } = 8;
    public bool[] ActiveWeekdays { get; set; } = { true, true, true, true, true, false, false }; // Mon..Sun
    public string EntryAudioPath { get; set; } = string.Empty;
    public string ExitAudioPath { get; set; } = string.Empty;
    public List<BellPeriod> Periods { get; set; } = new();

    public static BellPlan CreateDefault(int periodCount = 8)
    {
        var plan = new BellPlan { PeriodCount = Math.Clamp(periodCount, 1, 16) };
        var start = new TimeSpan(8, 30, 0);
        for (int i = 1; i <= plan.PeriodCount; i++)
        {
            var end = start.Add(TimeSpan.FromMinutes(40));
            plan.Periods.Add(new BellPeriod
            {
                Number = i,
                Title = $"{i}. Ders",
                EntryTime = start.ToString(@"hh\:mm"),
                ExitTime = end.ToString(@"hh\:mm"),
                Enabled = true
            });
            start = end.Add(TimeSpan.FromMinutes(i == 4 ? 45 : 10)); // Öğle arası 4. dersten sonra
        }
        return plan;
    }
}

public class BellScheduleEngine : IDisposable
{
    private readonly System.Timers.Timer _timer;
    private string _lastTriggeredKey = string.Empty;

    public BellPlan Plan { get; private set; } = BellPlan.CreateDefault(8);
    public event Action<string, bool, string>? BellTriggered;

    public BellScheduleEngine()
    {
        LoadFromDisk();
        _timer = new System.Timers.Timer(1000);
        _timer.Elapsed += (_, _) => CheckNow(DateTime.Now);
    }

    public void StartMonitoring() => _timer.Start();
    public void StopMonitoring() => _timer.Stop();

    public void SetPlan(BellPlan plan, bool persist = true)
    {
        Plan = plan;
        if (persist) SaveToDisk();
    }

    public bool CheckNow(DateTime now)
    {
        if (!Plan.Active) return false;
        int dayIdx = ((int)now.DayOfWeek + 6) % 7; // Mon=0 .. Sun=6
        if (dayIdx < 0 || dayIdx >= Plan.ActiveWeekdays.Length || !Plan.ActiveWeekdays[dayIdx])
            return false;

        var hhmm = now.ToString("HH:mm");
        foreach (var p in Plan.Periods)
        {
            if (!p.Enabled) continue;
            if (p.EntryTime == hhmm)
            {
                var key = $"{now:yyyyMMdd}-{hhmm}-E-{p.Number}";
                if (key != _lastTriggeredKey)
                {
                    _lastTriggeredKey = key;
                    BellTriggered?.Invoke(p.Title, true, Plan.EntryAudioPath);
                    return true;
                }
            }
            if (p.ExitTime == hhmm)
            {
                var key = $"{now:yyyyMMdd}-{hhmm}-X-{p.Number}";
                if (key != _lastTriggeredKey)
                {
                    _lastTriggeredKey = key;
                    BellTriggered?.Invoke(p.Title, false, Plan.ExitAudioPath);
                    return true;
                }
            }
        }
        return false;
    }

    public static string GetConfigPath() => Path.Combine(ProjectSerializer.GetAppDataDirectory(), "bell_schedule.json");

    public void SaveToDisk()
    {
        try
        {
            var json = JsonSerializer.Serialize(Plan, StudioJsonOptions.Default);
            File.WriteAllText(GetConfigPath(), json);
        }
        catch { }
    }

    public void LoadFromDisk()
    {
        try
        {
            var path = GetConfigPath();
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<BellPlan>(File.ReadAllText(path), StudioJsonOptions.Default);
                if (loaded is not null && loaded.Periods.Count > 0) Plan = loaded;
            }
        }
        catch { }
    }

    public void Dispose() => _timer.Dispose();
}
