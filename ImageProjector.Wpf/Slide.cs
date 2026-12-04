using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using ImageProjector.Core;

namespace ImageProjector.Wpf;

/// <summary>A slide in the tray, as the tray list shows it.</summary>
public sealed class Slide : INotifyPropertyChanged
{
    public Slide(string path, string? note = null)
    {
        Path = path;
        _note = note;
        Refresh();
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";

    public bool Exists { get; private set; }
    public DateTime? FileDate { get; private set; }
    public string DateText => FileDate is { } d ? d.ToString("g") : "File not found";

    private string? _note;
    public string? Note
    {
        get => _note;
        set
        {
            if (_note == value) return;
            _note = value;
            OnChanged();
            OnChanged(nameof(HasNote));
            OnChanged(nameof(NoteLine));
        }
    }
    public bool HasNote => !string.IsNullOrWhiteSpace(_note);
    /// <summary>The note's first line, for the list.</summary>
    public string NoteLine => _note?.Split('\n', 2)[0].Trim() ?? "";

    private int _number;
    /// <summary>Position in the tray, from 1, like the number written on a slide mount.</summary>
    public int Number { get => _number; set { if (_number != value) { _number = value; OnChanged(); } } }

    private BitmapSource? _thumbnail;
    public BitmapSource? Thumbnail { get => _thumbnail; set { _thumbnail = value; OnChanged(); } }
    public bool ThumbnailRequested { get; set; }

    private MapLocation? _location;
    /// <summary>Where the photo was taken, from its EXIF GPS data. Read in the background after the slide is added.</summary>
    public MapLocation? Location
    {
        get => _location;
        set
        {
            _location = value;
            OnChanged();
            OnChanged(nameof(HasLocation));
            OnChanged(nameof(LocationText));
        }
    }
    public bool HasLocation => _location is not null;
    public string LocationText => _location?.ToString() ?? "";

    private bool _isProjecting;
    /// <summary>On the screen right now.</summary>
    public bool IsProjecting { get => _isProjecting; set { if (_isProjecting != value) { _isProjecting = value; OnChanged(); } } }

    /// <summary>Re-reads the file date, and whether the file is still there.</summary>
    public void Refresh()
    {
        try
        {
            var info = new FileInfo(Path);
            Exists = info.Exists;
            FileDate = info.Exists ? info.LastWriteTime : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Exists = false;
            FileDate = null;
        }
        OnChanged(nameof(Exists));
        OnChanged(nameof(FileDate));
        OnChanged(nameof(DateText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
