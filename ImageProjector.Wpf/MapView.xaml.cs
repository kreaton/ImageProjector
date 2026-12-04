using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ImageProjector.Core;
using Microsoft.Web.WebView2.Core;

namespace ImageProjector.Wpf;

/// <summary>
/// OpenStreetMap with a marker on one location, drawn by a local page (Map\map.html) in WebView2.
/// It moves the marker without reloading, so stepping through slides keeps the map quick.
/// </summary>
public partial class MapView : UserControl
{
    // A real-looking host, as OpenStreetMap's tile servers want a Referer that a file:// page has none of.
    private const string Host = "imageprojector.map";
    private static readonly string UserDataFolder = Path.Combine(AppSettings.Folder, "WebView2");

    // Every map in the app shares one browser engine, which is how WebView2 wants one data folder used.
    private static Task<CoreWebView2Environment>? _environment;

    private readonly DispatcherTimer _stallTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private MapLocation? _wanted;
    private MapLocation? _shown;
    private bool _started;
    private bool _pageReady;
    private bool _failed;

    public MapView()
    {
        InitializeComponent();
        _stallTimer.Tick += OnStalled;
    }

    /// <summary>Shows a place, or says that the slide has none.</summary>
    public void ShowLocation(MapLocation? location)
    {
        _wanted = location;
        BrowserButton.Visibility = Visibility.Collapsed;
        if (location is null)
        {
            ShowMessage("\uE81D", "This slide has no location.\nOnly photos with GPS data in their EXIF can be shown on the map.");
            return;
        }
        if (_failed)
        {
            ShowMessage("\uE783", "The map can't be shown here.");
            BrowserButton.Visibility = Visibility.Visible;
            return;
        }
        if (!_pageReady)
            ShowMessage("\uE81D", "Loading the map…");
        MoveMap();
    }

    private void ShowMessage(string glyph, string text)
    {
        MessageGlyph.Text = glyph;
        MessageText.Text = text;
        Web.Visibility = Visibility.Hidden; // it would cover the message
    }

    private void MoveMap()
    {
        if (!_pageReady || _wanted is not { } location)
            return;

        Web.Visibility = Visibility.Visible;
        if (location == _shown)
            return;
        _shown = location;
        _ = Web.CoreWebView2.ExecuteScriptAsync(string.Create(CultureInfo.InvariantCulture, $"showLocation({location.Latitude},{location.Longitude})"));
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
        _stallTimer.Start();
        try
        {
            _environment ??= CoreWebView2Environment.CreateAsync(userDataFolder: UserDataFolder);
            await Web.EnsureCoreWebView2Async(await _environment);

            var web = Web.CoreWebView2;
            web.SetVirtualHostNameToFolderMapping(Host, Path.Combine(AppContext.BaseDirectory, "Map"), CoreWebView2HostResourceAccessKind.Deny);
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.NavigationStarting += OnNavigationStarting;
            web.NewWindowRequested += OnNewWindowRequested;
            web.ProcessFailed += OnProcessFailed;
            web.NavigationCompleted += (_, n) =>
            {
                if (!n.IsSuccess)
                    return; // the stall timer offers the browser
                _pageReady = true;
                _stallTimer.Stop();
                MoveMap();
            };
            web.Navigate($"https://{Host}/map.html");
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or InvalidOperationException or IOException
                                       or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Windows 11 includes the runtime, but it can be removed. The browser still works.
            _failed = true;
            _stallTimer.Stop();
            ShowLocation(_wanted);
        }
    }

    private void OnStalled(object? sender, EventArgs e)
    {
        _stallTimer.Stop();
        if (_pageReady) return;
        ShowMessage("\uE783", "The map is not loading. Are you offline?");
        BrowserButton.Visibility = _wanted is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
        {
            // A page that has gone is loaded again, and NavigationCompleted puts the marker back.
            _pageReady = false;
            _shown = null;
            Web.CoreWebView2.Reload();
        }
    }

    private void OnOpenInBrowser(object sender, RoutedEventArgs e)
    {
        if (_wanted is { } location)
            OpenInBrowser(location.PageUrl);
    }

    // The copyright link goes to the browser, not into the map.
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (new Uri(e.Uri).Host == Host)
            return;
        e.Cancel = true;
        OpenInBrowser(e.Uri);
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        OpenInBrowser(e.Uri);
    }

    internal static void OpenInBrowser(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }
}
