using System.IO;
using System.Text.Json;
using ImageProjector.Core;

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

    /// <summary>The slide projector recording that comes with the app, the starting choice for "My own sound file".</summary>
    public static readonly string BundledSoundFile = Path.Combine(AppContext.BaseDirectory, "Assets", "slide-projector.wav");

    /// <summary>The device name of the screen to project on, such as \\.\DISPLAY2.</summary>
    public string? ScreenDevice { get; set; }
    public TransitionKind Transition { get; set; } = TransitionKind.Projector;
    /// <summary>How long a whole change takes, out and in, in milliseconds.</summary>
    public int TransitionMs { get; set; } = 900;
    public bool AutoAdvance { get; set; }
    public int IntervalSeconds { get; set; } = 8;
    public bool Loop { get; set; }
    public SoundKind Sound { get; set; } = SoundKind.BuiltIn;
    public string? SoundFile { get; set; } = BundledSoundFile;
    public double Volume { get; set; } = 0.8;
    public bool ShowNotesOnScreen { get; set; }
    /// <summary>The file date in the photo's corner, like the date back of an old camera.</summary>
    public bool ShowDateOnScreen { get; set; }
    /// <summary>How long the show has been running, in the screen's top right corner.</summary>
    public bool ShowRunTime { get; set; }
    /// <summary>The slide as a projector throws it: rounded, soft-edged, the lens darker toward the edges.</summary>
    public bool RetroMode { get; set; } = true;
    /// <summary>White light around the slide instead of black.</summary>
    public bool WhiteBackground { get; set; }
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
            if (string.IsNullOrWhiteSpace(settings.SoundFile))
                settings.SoundFile = BundledSoundFile;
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

    /// <summary>The show settings, to be saved with a tray.</summary>
    public ShowSettings ToShow() => new()
    {
        Transition = Transition.ToString(),
        TransitionMs = TransitionMs,
        AutoAdvance = AutoAdvance,
        IntervalSeconds = IntervalSeconds,
        Loop = Loop,
        Sound = Sound.ToString(),
        SoundFile = string.IsNullOrWhiteSpace(SoundFile) ? null : SoundFile,
        Volume = Math.Round(Volume, 2),
        ShowNotes = ShowNotesOnScreen,
        ShowDate = ShowDateOnScreen,
        ShowRunTime = ShowRunTime,
        RetroMode = RetroMode,
        WhiteBackground = WhiteBackground,
    };

    /// <summary>Takes over the show settings a tray was saved with. What it leaves out stays as it is.</summary>
    public void Apply(ShowSettings show)
    {
        if (Enum.TryParse<TransitionKind>(show.Transition, out var transition)) Transition = transition;
        if (show.TransitionMs is int ms) TransitionMs = Math.Clamp(ms, 100, 4000);
        if (show.AutoAdvance is bool auto) AutoAdvance = auto;
        if (show.IntervalSeconds is int interval) IntervalSeconds = Math.Clamp(interval, 1, 3600);
        if (show.Loop is bool loop) Loop = loop;
        if (Enum.TryParse<SoundKind>(show.Sound, out var sound)) Sound = sound;
        if (!string.IsNullOrWhiteSpace(show.SoundFile)) SoundFile = show.SoundFile;
        if (show.Volume is double volume) Volume = Math.Clamp(volume, 0, 1);
        if (show.ShowNotes is bool notes) ShowNotesOnScreen = notes;
        if (show.ShowDate is bool date) ShowDateOnScreen = date;
        if (show.ShowRunTime is bool runTime) ShowRunTime = runTime;
        if (show.RetroMode is bool retro) RetroMode = retro;
        if (show.WhiteBackground is bool white) WhiteBackground = white;
    }

    public void AddRecent(string trayPath)
    {
        RecentTrays.RemoveAll(p => string.Equals(p, trayPath, StringComparison.OrdinalIgnoreCase));
        RecentTrays.Insert(0, trayPath);
        if (RecentTrays.Count > 10)
            RecentTrays.RemoveRange(10, RecentTrays.Count - 10);
    }
}
