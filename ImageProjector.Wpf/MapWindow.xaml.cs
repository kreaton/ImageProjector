using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ImageProjector.Core;

namespace ImageProjector.Wpf;

/// <summary>
/// The map of the selected slide, next to the tray. It follows the selection, and opens without
/// taking the keyboard so the tray keys keep working. Closing it only hides it, so it opens again at once.
/// </summary>
public partial class MapWindow : Window
{
    private bool _closing;

    public MapWindow()
    {
        InitializeComponent();
        ShowActivated = false;
    }

    public void ShowSlide(Slide? slide)
    {
        Title = slide is null ? "Map"
            : slide.Location is { } location ? $"Map  ·  {slide.Name}  ·  {location}"
            : $"Map  ·  {slide.Name}";
        Map.ShowLocation(slide?.Location);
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
        Hide();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.M)
        {
            Hide();
            Owner?.Activate();
            e.Handled = true;
        }
    }
}
