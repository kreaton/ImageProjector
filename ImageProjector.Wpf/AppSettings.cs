using System.IO;
using System.Text.Json;

namespace ImageProjector.Wpf;

public enum TransitionKind
{
    /// <summary>Straight cut to the next slide.</summary>
    Cut,
    /// <summary>Fade to black, then fade the next slide in.</summary>
    Fade,
    /// <summary>Like a slide changer: the slide slides out to the left, the next one slides in from the left.</summary>
    Projector,
}

public enum SoundKind
{
    Silent,
    /// <summary>A synthesized slide-changer clack, so there's a sound out of the box.</summary>
    BuiltIn,
    /// <summary>A sound file of the user's choice, such as a recording of a real projector.</summary>
    Custom,
}

/// <summary>Remembered between runs in %LOCALAPPDATA%\ImageProjector. Losing them is harmless, so failures are ignored.</summary>
internal sealed class AppSettings
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ImageProjector");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    /// <summary>The device name of the screen to project on, such as \\.\DISPLAY2.</summary>
    public string? ScreenDevice { get; set; }
    public TransitionKind Transition { get; set; } = TransitionKind.Projector;
    /// <summary>How long a whole change takes, out and in, in milliseconds.</summary>
    public int TransitionMs { get; set; } = 900;
    public bool AutoAdvance { get; set; }
    public int IntervalSeconds { get; set; } = 8;
    public bool Loop { get; set; }
    public SoundKind Sound { get; set; } = SoundKind.BuiltIn;
    public string? SoundFile { get; set; }
    public double Volume { get; set; } = 0.8;
    public bool ShowNotesOnScreen { get; set; }
    /// <summary>The file date in the photo's corner, like the date back of an old camera.</summary>
    public bool ShowDateOnScreen { get; set; }
    /// <summary>How long the show has been running, in the screen's top right corner.</summary>
    public bool ShowRunTime { get; set; }
    public bool LampVignette { get; set; } = true;
    public bool IncludeSubfolders { get; set; } = true;

    public string? LastImageFolder { get; set; }
    public string? LastTrayFolder { get; set; }
    public string? LastMapFolder { get; set; }
    public List<string> RecentTrays { get; set; } = [];

    public static AppSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
            settings.RecentTrays ??= [];
            settings.TransitionMs = Math.Clamp(settings.TransitionMs, 100, 4000);
            settings.IntervalSeconds = Math.Clamp(settings.IntervalSeconds, 1, 3600);
            settings.Volume = Math.Clamp(settings.Volume, 0, 1);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void AddRecent(string trayPath)
    {
        RecentTrays.RemoveAll(p => string.Equals(p, trayPath, StringComparison.OrdinalIgnoreCase));
        RecentTrays.Insert(0, trayPath);
        if (RecentTrays.Count > 10)
            RecentTrays.RemoveRange(10, RecentTrays.Count - 10);
    }
}
