using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ImageProjector.Wpf;

/// <summary>
/// The map of the selected slide, next to the tray. It follows the selection, and opens without
/// taking the keyboard so the tray keys keep working. Closing it only hides it, so it opens again at once.
/// The map as it is framed can be saved as a picture.
/// </summary>
public partial class MapWindow : Window
{
    private readonly DispatcherTimer _savedTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private Slide? _slide;
    private bool _closing;

    /// <summary>The folder the last map picture went to, remembered by the owner between runs.</summary>
    public string? SaveFolder { get; set; }

    public MapWindow()
    {
        InitializeComponent();
        ShowActivated = false;
        Map.CloseRequested += HideMap;
        Map.SaveRequested += () => OnSave(this, new RoutedEventArgs());
        Map.LoadedChanged += UpdateButtons;
        _savedTimer.Tick += (_, _) => { _savedTimer.Stop(); SaveLabel.Text = "Save image…"; };
        UpdateButtons();
    }

    public void ShowSlide(Slide? slide)
    {
        _slide = slide;
        Title = slide is null ? "Map"
            : slide.Location is { } location ? $"Map  ·  {slide.Name}  ·  {location}"
            : $"Map  ·  {slide.Name}";
        Map.ShowLocation(slide?.Location);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        SaveButton.IsEnabled = Map.IsMapLoaded;
        BrowserButton.IsEnabled = Map.Location is not null;
    }

    public void HideMap()
    {
        Map.Pause();
        Hide();
        Owner?.Activate();
    }

    /// <summary>Really closes it, when the app ends.</summary>
    public void CloseForGood()
    {
        _closing = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closing) return;
        e.Cancel = true;
        HideMap();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OnSave(sender, e);
            e.Handled = true;
        }
        else if (e.Key is Key.Escape or Key.L && Keyboard.Modifiers == ModifierKeys.None)
        {
            HideMap();
            e.Handled = true;
        }
    }

    private void OnOpenInBrowser(object sender, RoutedEventArgs e)
    {
        if (Map.Location is { } location)
            MapView.OpenInBrowser(location.PageUrl);
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (!Map.IsMapLoaded)
            return;

        var name = _slide is null ? "Map" : Path.GetFileNameWithoutExtension(_slide.Name) + " – map";
        var dialog = new SaveFileDialog
        {
            Title = "Save the map as a picture",
            Filter = "PNG picture (*.png)|*.png",
            DefaultExt = ".png",
            FileName = name,
            InitialDirectory = SaveFolder ?? _slide?.Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            await Map.SaveImageAsync(dialog.FileName);
            SaveFolder = Path.GetDirectoryName(dialog.FileName);
            StatusText.Text = $"Saved {Path.GetFileName(dialog.FileName)}.";
            SaveLabel.Text = "Saved ✓";
            _savedTimer.Stop();
            _savedTimer.Start();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                       or System.Runtime.InteropServices.COMException)
        {
            StatusText.Text = $"Couldn't save the map: {ex.Message}";
        }
    }
}
