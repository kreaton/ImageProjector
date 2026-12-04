using System.Text.Json;
using System.Text.Json.Serialization;

namespace ImageProjector.Core;

/// <summary>One slide in the tray: a link to an image file, plus an optional note.</summary>
public sealed class SlideEntry
{
    /// <summary>Full path of the image when the tray was saved.</summary>
    public string Path { get; set; } = "";

    /// <summary>The same path relative to the .iptl file, used when the tray and its pictures were moved together.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RelativePath { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; set; }
}

/// <summary>
/// How the tray is to be shown, saved with it so a show looks and sounds the same next time.
/// Anything left out keeps the app's current setting, so older trays open as they always did.
/// </summary>
public sealed class ShowSettings
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Transition { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? TransitionMs { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? AutoAdvance { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? IntervalSeconds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Loop { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Sound { get; set; }
    /// <summary>The sound file's full path; on loading, resolved like a slide's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SoundFile { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SoundFileRelative { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Volume { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ShowNotes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ShowDate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ShowRunTime { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? RetroMode { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? WhiteBackground { get; set; }
}

/// <summary>
/// A slide tray as saved in a .iptl (Image Projector Tray List) file: JSON with the slides in order.
/// The tray only links to the images; it never copies them.
/// </summary>
public sealed class TrayFile
{
    public const string Extension = ".iptl";
    public const string Format = "ImageProjectorTray";
    public const int CurrentVersion = 1;

    public string Kind { get; set; } = "";
    public int Version { get; set; } = CurrentVersion;
    public List<SlideEntry> Slides { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShowSettings? Show { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static void Save(string trayPath, IEnumerable<SlideEntry> slides, ShowSettings? show = null)
    {
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(trayPath))!;
        var file = new TrayFile
        {
            Kind = Format,
            Slides = slides.Select(s => new SlideEntry
            {
                Path = s.Path,
                RelativePath = MakeRelative(folder, s.Path),
                Note = string.IsNullOrWhiteSpace(s.Note) ? null : s.Note,
            }).ToList(),
        };
        if (show is not null)
        {
            file.Show = show;
            show.SoundFileRelative = string.IsNullOrWhiteSpace(show.SoundFile) ? null : MakeRelative(folder, show.SoundFile);
        }

        // Write next to the target first, so a failed save never leaves half a tray behind.
        var temp = trayPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(file, Options));
        File.Move(temp, trayPath, overwrite: true);
    }

    /// <summary>Reads a tray's slides. Each slide's Path is resolved: the saved full path if it exists, else the relative one if that exists.</summary>
    /// <exception cref="InvalidDataException">The file isn't a tray.</exception>
    public static List<SlideEntry> Load(string trayPath) => Read(trayPath).Slides;

    /// <summary>Reads a tray with its show settings, if it has any. Paths are resolved as in <see cref="Load"/>.</summary>
    /// <exception cref="InvalidDataException">The file isn't a tray.</exception>
    public static TrayFile Read(string trayPath)
    {
        TrayFile? file;
        try
        {
            file = JsonSerializer.Deserialize<TrayFile>(File.ReadAllText(trayPath), Options);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("This file isn't an Image Projector tray.", ex);
        }
        if (file is null || file.Kind != Format)
            throw new InvalidDataException("This file isn't an Image Projector tray.");
        if (file.Version > CurrentVersion)
            throw new InvalidDataException("This tray was saved by a newer version of Image Projector.");

        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(trayPath))!;
        var result = new List<SlideEntry>();
        foreach (var slide in file.Slides ?? [])
        {
            if (string.IsNullOrWhiteSpace(slide.Path) && string.IsNullOrWhiteSpace(slide.RelativePath))
                continue;
            result.Add(new SlideEntry { Path = Resolve(folder, slide), Note = slide.Note });
        }
        file.Slides = result;
        if (file.Show is { } show && (!string.IsNullOrWhiteSpace(show.SoundFile) || !string.IsNullOrWhiteSpace(show.SoundFileRelative)))
            show.SoundFile = Resolve(folder, new SlideEntry { Path = show.SoundFile ?? "", RelativePath = show.SoundFileRelative });
        return file;
    }

    internal static string Resolve(string trayFolder, SlideEntry slide)
    {
        if (!string.IsNullOrWhiteSpace(slide.Path) && File.Exists(slide.Path))
            return slide.Path;
        if (!string.IsNullOrWhiteSpace(slide.RelativePath))
        {
            var relative = System.IO.Path.GetFullPath(System.IO.Path.Combine(trayFolder, slide.RelativePath));
            if (File.Exists(relative) || string.IsNullOrWhiteSpace(slide.Path))
                return relative;
        }
        return slide.Path; // missing either way: keep the original so the tray shows what was lost
    }

    private static string? MakeRelative(string folder, string path)
    {
        try
        {
            // Only on the same drive; across drives a relative path is meaningless.
            if (!string.Equals(System.IO.Path.GetPathRoot(folder), System.IO.Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase))
                return null;
            return System.IO.Path.GetRelativePath(folder, path);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
