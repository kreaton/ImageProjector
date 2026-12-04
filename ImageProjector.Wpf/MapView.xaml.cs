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
/// While a map loads, a counter shows how long it has taken: first here, until the browser engine
/// has started, then on the page itself, as the browser covers anything WPF draws over it.
/// </summary>
public partial class MapView : UserControl
{
    // A real-looking host, as OpenStreetMap's tile servers want a Referer that a file:// page has none of.
    private const string Host = "imageprojector.map";
    private const int GiveUpSeconds = 30;
    private static readonly string UserDataFolder = Path.Combine(AppSettings.Folder, "WebView2");

    // Every map in the app shares one browser engine, which is how WebView2 wants one data folder used.
    private static Task<CoreWebView2Environment>? _environment;

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _loadClock = new();
    private MapLocation? _wanted;
    private MapLocation? _shown;
    private bool _started;
    private bool _pageReady;
    private bool _failed;
    private bool _gaveUp;

    /// <summary>M or Esc pressed inside the map, where the keys go to the page rather than the window.</summary>
    public event Action? CloseRequested;

    /// <summary>Ctrl+S pressed inside the map.</summary>
    public event Action? SaveRequested;

    /// <summary>The map for the current location has all its tiles, or it changed to one that hasn't.</summary>
    public event Action? LoadedChanged;

    /// <summary>The map shows the current location with all its tiles, ready to be saved as a picture.</summary>
    public bool IsMapLoaded { get; private set; }

    public MapLocation? Location => _wanted;

    public MapView()
    {
        InitializeComponent();
        _tick.Tick += OnTick;
    }

    /// <summary>Shows a place, or says that the slide has none.</summary>
    public void ShowLocation(MapLocation? location)
    {
        // Waiting for the browser engine counts as one wait, however often the slide changes meanwhile.
        if (_pageReady ? location != _shown : !_loadClock.IsRunning)
            _loadClock.Restart();
        _wanted = location;
        SetLoaded(false);
        BrowserButton.Visibility = Visibility.Collapsed;

        if (location is null)
        {
            _tick.Stop();
            ShowMessage("\uE81D", "This slide has no location.\nOnly photos with GPS data in their EXIF can be shown on the map.");
            return;
        }
        if (_failed)
        {
            _tick.Stop();
            ShowMessage("\uE783", "The map can't be shown here.");
            BrowserButton.Visibility = Visibility.Visible;
            return;
        }
        if (!_pageReady)
        {
            _gaveUp = false;
            _tick.Start();
            ShowLoadingMessage();
        }
        MoveMap();
    }

    /// <summary>Stops counting when the map is put away, and the next open counts from zero.</summary>
    public void Pause()
    {
        _tick.Stop();
        _loadClock.Reset();
        _shown = null; // so showing it again starts the loading text afresh
    }

    private void ShowLoadingMessage()
    {
        var seconds = (int)_loadClock.Elapsed.TotalSeconds;
        ShowMessage("\uE81D", $"Loading a map can be slow – {seconds} {(seconds == 1 ? "second" : "seconds")}.\nPress L to cancel.");
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_pageReady || _wanted is null)
        {
            _tick.Stop();
            return;
        }
        if (_loadClock.Elapsed.TotalSeconds >= GiveUpSeconds && !_gaveUp)
        {
            _gaveUp = true;
            _tick.Stop();
            ShowMessage("\uE783", "The map is not loading. Are you offline?\nPress L to close it.");
            BrowserButton.Visibility = Visibility.Visible;
            return;
        }
        ShowLoadingMessage();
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

        _tick.Stop();
        BrowserButton.Visibility = Visibility.Collapsed;
        Web.Visibility = Visibility.Visible;
        if (location == _shown)
        {
            SetLoaded(true);
            return;
        }
        _shown = location;
        var waited = _loadClock.Elapsed.TotalSeconds;
        _ = Web.CoreWebView2.ExecuteScriptAsync(string.Create(CultureInfo.InvariantCulture,
            $"showLocation({location.Latitude},{location.Longitude},{waited:0.0})"));
    }

    private void SetLoaded(bool loaded)
    {
        if (IsMapLoaded == loaded) return;
        IsMapLoaded = loaded;
        LoadedChanged?.Invoke();
    }

    /// <summary>Saves what the map shows, marker and copyright line included, as a PNG.</summary>
    public async Task SaveImageAsync(string path)
    {
        if (!_pageReady)
            throw new InvalidOperationException("The map hasn't loaded yet.");
        // The zoom buttons are for using the map, not for the picture of it.
        const string zoom = "document.querySelector('.leaflet-control-zoom')";
        await Web.CoreWebView2.ExecuteScriptAsync($"{zoom}.style.visibility='hidden'");
        await Task.Delay(120); // a frame or two, so the capture is drawn without them
        try
        {
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            await Web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
        }
        finally
        {
            await Web.CoreWebView2.ExecuteScriptAsync($"{zoom}.style.visibility=''");
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started) return;
        _started = true;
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
            web.WebMessageReceived += OnWebMessage;
            web.NavigationCompleted += (_, n) =>
            {
                if (!n.IsSuccess)
                    return; // the counter runs on, and offers the browser in the end
                _pageReady = true;
                MoveMap();
            };
            web.Navigate($"https://{Host}/map.html");
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or InvalidOperationException or IOException
                                       or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // Windows 11 includes the runtime, but it can be removed. The browser still works.
            _failed = true;
            ShowLocation(_wanted);
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string? message;
        try { message = e.TryGetWebMessageAsString(); }
        catch (ArgumentException) { return; }

        switch (message)
        {
            case "loaded": SetLoaded(true); break;
            case "close": CloseRequested?.Invoke(); break;
            case "save": SaveRequested?.Invoke(); break;
        }
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
        {
            // A page that has gone is loaded again, and NavigationCompleted puts the marker back.
            _pageReady = false;
            _shown = null;
            SetLoaded(false);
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
