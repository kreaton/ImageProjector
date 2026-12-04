using System.IO;
using System.Windows.Media;

namespace ImageProjector.Wpf;

/// <summary>Plays the slide-change sound: the user's own file, or a synthesized slide-changer clack.</summary>
internal sealed class ProjectorSound
{
    private readonly MediaPlayer _player = new();
    private string? _openPath;

    private static readonly string BuiltInPath = Path.Combine(AppSettings.Folder, "projector-clack.wav");

    public void Play(SoundKind kind, string? customFile, double volume)
    {
        string? path = kind switch
        {
            SoundKind.BuiltIn => EnsureBuiltIn(),
            SoundKind.Custom when !string.IsNullOrWhiteSpace(customFile) && File.Exists(customFile) => customFile,
            _ => null,
        };
        if (path is null)
            return;

        if (!string.Equals(path, _openPath, StringComparison.OrdinalIgnoreCase))
        {
            _player.Open(new Uri(path));
            _openPath = path;
        }
        _player.Volume = volume;
        _player.Stop();
        _player.Position = TimeSpan.Zero;
        _player.Play();
    }

    public void Stop() => _player.Stop();

    private static string? EnsureBuiltIn()
    {
        try
        {
            if (!File.Exists(BuiltInPath))
            {
                Directory.CreateDirectory(AppSettings.Folder);
                File.WriteAllBytes(BuiltInPath, SynthesizeClack());
            }
            return BuiltInPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// A slide changer, roughly: the latch clicks, the arm whirs as it pulls the slide out and pushes the
    /// next one in, then the slide lands in the gate with a dull clunk. 16-bit mono WAV.
    /// </summary>
    internal static byte[] SynthesizeClack()
    {
        const int rate = 44100;
        const double length = 0.62;
        int n = (int)(rate * length);
        var samples = new double[n];
        var random = new Random(1957);
        double lowpass = 0;

        void Click(double at, double gain, double decay, double tone)
        {
            int start = (int)(at * rate);
            for (int i = start; i < n; i++)
            {
                double t = (i - start) / (double)rate;
                double env = Math.Exp(-t / decay);
                if (env < 0.001) break;
                double noise = random.NextDouble() * 2 - 1;
                samples[i] += gain * env * (0.6 * noise + 0.4 * Math.Sin(2 * Math.PI * tone * t));
            }
        }

        void Thump(double at, double gain, double freq, double decay)
        {
            int start = (int)(at * rate);
            for (int i = start; i < n; i++)
            {
                double t = (i - start) / (double)rate;
                double env = Math.Exp(-t / decay);
                if (env < 0.001) break;
                // The pitch drops a little as it settles, like a heavy part hitting a stop.
                double f = freq * (1 + 0.6 * Math.Exp(-t / 0.01));
                samples[i] += gain * env * Math.Sin(2 * Math.PI * f * t);
            }
        }

        // 1. Latch release.
        Click(0.000, 0.55, 0.004, 2400);
        Click(0.012, 0.30, 0.003, 3100);

        // 2. The arm travelling out and back: filtered noise with a motor hum, swelling and fading.
        int whirStart = (int)(0.03 * rate), whirEnd = (int)(0.36 * rate);
        for (int i = whirStart; i < whirEnd; i++)
        {
            double t = (i - whirStart) / (double)(whirEnd - whirStart);
            double env = Math.Sin(Math.PI * t) * 0.22;
            lowpass += 0.08 * ((random.NextDouble() * 2 - 1) - lowpass);
            double hum = Math.Sin(2 * Math.PI * 110 * i / rate) * 0.35 + Math.Sin(2 * Math.PI * 220 * i / rate) * 0.15;
            // A ratcheting flutter on top.
            double flutter = 0.7 + 0.3 * Math.Sign(Math.Sin(2 * Math.PI * 38 * i / rate));
            samples[i] += env * flutter * (lowpass * 2.2 + hum);
        }
        Click(0.19, 0.25, 0.005, 1800); // the old slide leaving

        // 3. The new slide landing in the gate.
        Click(0.37, 0.75, 0.006, 1500);
        Thump(0.37, 0.9, 70, 0.07);
        Click(0.40, 0.25, 0.004, 2200); // a little rattle
        Thump(0.40, 0.3, 140, 0.03);

        // Normalize, with a short fade at the end.
        double peak = samples.Max(Math.Abs);
        var data = new byte[44 + n * 2];
        using (var writer = new BinaryWriter(new MemoryStream(data)))
        {
            writer.Write("RIFF"u8);
            writer.Write(36 + n * 2);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);   // PCM
            writer.Write((short)1);   // mono
            writer.Write(rate);
            writer.Write(rate * 2);   // bytes per second
            writer.Write((short)2);   // block align
            writer.Write((short)16);  // bits per sample
            writer.Write("data"u8);
            writer.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double fade = Math.Min(1.0, (n - i) / (rate * 0.02));
                writer.Write((short)Math.Clamp(samples[i] / peak * 0.9 * fade * short.MaxValue, short.MinValue, short.MaxValue));
            }
        }
        return data;
    }
}
