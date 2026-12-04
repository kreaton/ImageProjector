using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ImageProjector.Core;

namespace ImageProjector.Wpf;

/// <summary>
/// The screen: one slide at a time, full screen on the chosen monitor. It only shows what it is
/// told to; the tray manager decides which slide comes next, so keys and clicks are passed back.
/// </summary>
public partial class ProjectionWindow : Window
{
    private readonly MonitorInfo _monitor;
    private readonly DispatcherTimer _cursorTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(1.8) };
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Stopwatch _runTime = Stopwatch.StartNew();
    private DateTime? _date;
    private bool _showDate;
    private bool _hasSlide;
    private bool _blackedOut;

    /// <summary>A key pressed on the screen. Return true if it was used.</summary>
    public Func<Key, ModifierKeys, bool>? KeyHandler { get; set; }

    /// <summary>A click or wheel turn: +1 for the next slide, -1 for the previous one.</summary>
    public event Action<int>? StepRequested;

    public ProjectionWindow(MonitorInfo monitor, bool otherScreen)
    {
        _monitor = monitor;
        InitializeComponent();
        // On its own screen it must stay above that screen's taskbar; on the tray's screen it
        // must not, or the tray could never be brought back in front of it.
        Topmost = otherScreen;
        ShowActivated = !otherScreen;

        _cursorTimer.Tick += (_, _) => { _cursorTimer.Stop(); Cursor = Cursors.None; };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Fade(ToastBorder, 0, 400); };
        _cursorTimer.Start();
        _clockTimer.Tick += (_, _) => UpdateRunClock();
        Closed += (_, _) => _clockTimer.Stop();
    }

    /// <summary>The largest picture worth decoding: the screen's size in pixels.</summary>
    public int PixelWidth => _monitor.Bounds.Width;
    public int PixelHeight => _monitor.Bounds.Height;

    private void OnSourceInitialized(object? sender, EventArgs e) => Monitors.Cover(this, _monitor);

    private void OnDpiChanged(object sender, DpiChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Monitors.Cover(this, _monitor), DispatcherPriority.Loaded);

    // The light of the lamp, where no slide is in the way.
    private static readonly Brush LampLight = Frozen(new SolidColorBrush(Color.FromRgb(0xFC, 0xFA, 0xF4)));
    private bool _retro;

    /// <summary>
    /// The look of an old projector: the slide has the rounded corners and soft edges of a
    /// framed slide thrown on the wall, and the lens darkens toward the edges.
    /// </summary>
    public bool RetroMode
    {
        set
        {
            _retro = value;
            VignetteLayer.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            UpdateSlideMask(Frame.RenderSize);
        }
    }

    /// <summary>The lamp's white light around the slide, or black.</summary>
    public bool WhiteBackground
    {
        set => Background = value ? LampLight : Brushes.Black;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>Rounds and softens the picture's edges, in proportion to its size on the screen.</summary>
    private void UpdateSlideMask(Size size)
    {
        if (!_retro || size.Width < 4 || size.Height < 4)
        {
            Picture.OpacityMask = null;
            return;
        }
        var shortSide = Math.Min(size.Width, size.Height);
        var soft = Math.Max(2, shortSide * 0.008);    // how far the edge fades
        var corner = Math.Max(4, shortSide * 0.035);  // the radius of the corners
        var shape = new System.Windows.Shapes.Rectangle
        {
            Fill = Brushes.Black,
            RadiusX = corner,
            RadiusY = corner,
            Margin = new Thickness(soft),
            Effect = new System.Windows.Media.Effects.BlurEffect { Radius = soft * 2, KernelType = System.Windows.Media.Effects.KernelType.Gaussian },
        };
        var host = new System.Windows.Controls.Grid { Width = size.Width, Height = size.Height, Background = Brushes.Transparent, Children = { shape } };
        host.Measure(size);
        host.Arrange(new Rect(size));
        var mask = new VisualBrush(host)
        {
            Stretch = Stretch.Fill,
            Viewbox = new Rect(size),
            ViewboxUnits = BrushMappingMode.Absolute,
        };
        RenderOptions.SetCachingHint(mask, CachingHint.Cache);
        Picture.OpacityMask = mask;
    }

    /// <summary>The file date in the photo's corner, on or off.</summary>
    public bool ShowDate
    {
        set { _showDate = value; UpdateDateStamp(); }
    }

    /// <summary>How long the show has run, in the top right corner, on or off.</summary>
    public bool ShowRunTime
    {
        set
        {
            RunClockBorder.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) { UpdateRunClock(); _clockTimer.Start(); }
            else _clockTimer.Stop();
        }
    }

    private void UpdateRunClock()
    {
        var t = _runTime.Elapsed;
        RunClock.Text = $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    private void UpdateDateStamp()
    {
        DateStamp.Text = _date is { } d
            ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + Environment.NewLine + d.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
            : "";
        DateStamp.Visibility = _showDate && _date is not null && Picture.Source is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    // The date grows with the picture, as it would on a print.
    private void OnFrameSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var size = Math.Max(12, Math.Min(e.NewSize.Width, e.NewSize.Height) * 0.034);
        DateStamp.FontSize = size;
        DateStamp.Margin = new Thickness(0, 0, size * 1.1, size * 0.8);
        UpdateSlideMask(e.NewSize);
    }

    public void SetNote(string? note, bool visible)
    {
        NoteText.Text = note ?? "";
        NoteBorder.Visibility = visible && !string.IsNullOrWhiteSpace(note) ? Visibility.Visible : Visibility.Collapsed;
    }

    private MapView? _map;
    public bool IsMapOpen => MapLayer.Visibility == Visibility.Visible;

    /// <summary>Opens the map over the slide, or moves it to this slide's location if it's open.</summary>
    public void ShowMap(MapLocation? location, string name)
    {
        if (_map is null)
        {
            _map = new MapView();
            _map.CloseRequested += HideMap; // L pressed with the map clicked
            MapHost.Child = _map;
        }
        MapCaption.Text = location is null ? name : $"{name}  ·  {location}   (L closes the map)";
        _map.ShowLocation(location);
        MapLayer.Visibility = Visibility.Visible;
    }

    public void HideMap()
    {
        _map?.Pause();
        MapLayer.Visibility = Visibility.Collapsed;
        Focus();
    }

    public bool ToggleBlackout()
    {
        _blackedOut = !_blackedOut;
        Fade(Blackout, _blackedOut ? 1 : 0, 250);
        return _blackedOut;
    }

    public void Toast(string text)
    {
        ToastText.Text = text;
        Fade(ToastBorder, 1, 150);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>Changes to the slide with the transition; the task ends when the slide is in place.</summary>
    public async Task ShowSlideAsync(BitmapSource? image, string name, DateTime? date, TransitionKind kind, int totalMs)
    {
        if (!_hasSlide)
        {
            // The very first slide always comes in like the transition's second half.
            _hasSlide = true;
            if (kind == TransitionKind.Cut)
            {
                Put(image, name, date);
                return;
            }
        }
        else
        {
            switch (kind)
            {
                case TransitionKind.Cut:
                    Put(image, name, date);
                    return;

                case TransitionKind.Fade:
                    await Animate(Carrier, OpacityProperty, 1, 0, totalMs * 0.45, new SineEase { EasingMode = EasingMode.EaseIn });
                    await Task.Delay(TimeSpan.FromMilliseconds(totalMs * 0.1));
                    break;

                case TransitionKind.Projector:
                    // The changer pulls the slide out to the left, and for a moment the lamp shines through the empty gate.
                    var width = ActualWidth + 40;
                    var glowIn = Animate(LampGlow, OpacityProperty, 0, 0.32, totalMs * 0.4, null);
                    await Animate(Shift, TranslateTransform.XProperty, 0, -width, totalMs * 0.4, new QuadraticEase { EasingMode = EasingMode.EaseIn });
                    await glowIn;
                    Carrier.Visibility = Visibility.Hidden;
                    await Task.Delay(TimeSpan.FromMilliseconds(totalMs * 0.08));
                    break;
            }
        }

        Put(image, name, date);

        if (kind == TransitionKind.Fade)
        {
            await Animate(Carrier, OpacityProperty, 0, 1, totalMs * 0.45, new SineEase { EasingMode = EasingMode.EaseOut });
        }
        else if (kind == TransitionKind.Projector)
        {
            // ...and pushes the next one in from the same side, where it lands against the stop with a jolt.
            Carrier.Visibility = Visibility.Visible;
            var width = ActualWidth + 40;
            var glowOut = Animate(LampGlow, OpacityProperty, LampGlow.Opacity, 0, totalMs * 0.45, null);
            await Animate(Shift, TranslateTransform.XProperty, -width, 0, totalMs * 0.45, new CubicEase { EasingMode = EasingMode.EaseOut });
            await glowOut;
            await Jolt();
        }
    }

    private void Put(BitmapSource? image, string name, DateTime? date)
    {
        Picture.Source = image;
        _date = date;
        UpdateDateStamp();
        Missing.Visibility = image is null ? Visibility.Visible : Visibility.Collapsed;
        MissingName.Text = name;
        Carrier.Visibility = Visibility.Visible;
    }

    private Task Jolt()
    {
        var tcs = new TaskCompletionSource();
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(140) };
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(30))));
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(-2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(105))));
        shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
        shake.Completed += (_, _) => tcs.TrySetResult();
        Shift.BeginAnimation(TranslateTransform.YProperty, shake);
        return tcs.Task;
    }

    private static Task Animate(IAnimatable target, DependencyProperty property, double from, double to, double ms, IEasingFunction? ease)
    {
        var tcs = new TaskCompletionSource();
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(Math.Max(1, ms))) { EasingFunction = ease };
        animation.Completed += (_, _) => tcs.TrySetResult();
        target.BeginAnimation(property, animation);
        return tcs.Task;
    }

    private static void Fade(UIElement element, double to, double ms) =>
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)));

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (KeyHandler?.Invoke(key, Keyboard.Modifiers) == true)
            e.Handled = true;
    }

    private void OnLeftClick(object sender, MouseButtonEventArgs e) => StepRequested?.Invoke(+1);
    private void OnRightClick(object sender, MouseButtonEventArgs e) => StepRequested?.Invoke(-1);
    private void OnWheel(object sender, MouseWheelEventArgs e) => StepRequested?.Invoke(e.Delta < 0 ? +1 : -1);

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        Cursor = null;
        _cursorTimer.Stop();
        _cursorTimer.Start();
    }
}
