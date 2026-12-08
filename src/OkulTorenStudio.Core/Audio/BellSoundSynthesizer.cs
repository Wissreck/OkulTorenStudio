using System.Text;
using OkulTorenStudio.Core.Config;

namespace OkulTorenStudio.Core.Audio;

public record BuiltInSoundInfo(string Key, string DisplayName, string FilePath, string RelativePath);

public static class BellSoundSynthesizer
{
    private const int SampleRate = 44100;

    public static IReadOnlyList<BuiltInSoundInfo> EnsureBuiltInSounds(string? targetDir = null)
    {
        var soundsDir = AppStoragePaths.GetSoundsDirectory(targetDir);

        var specs = new (string Key, string FileName, string DisplayName, (double FreqHz, double DurationSec, double PauseSec)[] Notes)[]
        {
            (
                "student_classic",
                "klasik_okul_zili.wav",
                "Klasik Okul Zili (Öğrenci Giriş)",
                new[]
                {
                    (523.25, 0.42, 0.05),
                    (659.25, 0.42, 0.05),
                    (783.99, 0.42, 0.05),
                    (1046.50, 0.95, 0.0)
                }
            ),
            (
                "teacher_chime",
                "ogretmen_zili.wav",
                "Öğretmen Zili (Yükselen Melodi)",
                new[]
                {
                    (659.25, 0.36, 0.05),
                    (830.61, 0.36, 0.05),
                    (987.77, 0.85, 0.0)
                }
            ),
            (
                "exit_bell",
                "cikis_zili.wav",
                "Teneffüs / Çıkış Zili",
                new[]
                {
                    (1046.50, 0.38, 0.04),
                    (880.00, 0.38, 0.04),
                    (698.46, 0.38, 0.04),
                    (523.25, 0.90, 0.0)
                }
            ),
            (
                "ceremony_gong",
                "toren_sinyali.wav",
                "Tören / Duyuru Sinyali",
                new[]
                {
                    (392.00, 0.55, 0.08),
                    (523.25, 1.25, 0.0)
                }
            )
        };

        var result = new List<BuiltInSoundInfo>(specs.Length);
        foreach (var s in specs)
        {
            var fullPath = Path.Combine(soundsDir, s.FileName);
            if (!File.Exists(fullPath) || new FileInfo(fullPath).Length < 44)
            {
                WriteSynthesizedWav(fullPath, s.Notes);
            }
            result.Add(new BuiltInSoundInfo(s.Key, s.DisplayName, fullPath, "sounds/" + s.FileName));
        }

        return result;
    }

    private static void WriteSynthesizedWav(string filePath, (double FreqHz, double DurationSec, double PauseSec)[] notes)
    {
        var samples = new List<short>(SampleRate * 3);
        const double attackSec = 0.012;

        foreach (var (freq, dur, pause) in notes)
        {
            int noteSamples = (int)Math.Round(dur * SampleRate);
            int attackSamples = Math.Max(1, (int)Math.Round(attackSec * SampleRate));

            for (int i = 0; i < noteSamples; i++)
            {
                double t = (double)i / SampleRate;
                double env = Math.Exp(-4.2 * t);
                if (i < attackSamples)
                {
                    env *= (double)i / attackSamples;
                }
                else if (i > noteSamples - attackSamples)
                {
                    env *= Math.Max(0.0, (double)(noteSamples - i) / attackSamples);
                }

                double wave =
                    0.65 * Math.Sin(2.0 * Math.PI * freq * t) +
                    0.24 * Math.Sin(2.0 * Math.PI * freq * 2.0 * t) +
                    0.11 * Math.Sin(2.0 * Math.PI * freq * 3.0 * t);

                double val = Math.Clamp(wave * env * 0.78, -1.0, 1.0);
                samples.Add((short)Math.Round(val * short.MaxValue));
            }

            int pauseSamples = (int)Math.Round(pause * SampleRate);
            for (int i = 0; i < pauseSamples; i++)
            {
                samples.Add(0);
            }
        }

        var parent = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        var tempPath = filePath + ".tmp." + Guid.NewGuid().ToString("N")[..8];
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs, Encoding.ASCII))
        {
            int dataBytes = samples.Count * sizeof(short);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataBytes);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);             // PCM subchunk size
            bw.Write((short)1);       // AudioFormat = PCM
            bw.Write((short)1);       // Mono
            bw.Write(SampleRate);
            bw.Write(SampleRate * 2); // ByteRate
            bw.Write((short)2);       // BlockAlign
            bw.Write((short)16);      // BitsPerSample
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataBytes);
            foreach (var sample in samples)
            {
                bw.Write(sample);
            }
        }

        File.Move(tempPath, filePath, overwrite: true);
    }
}
