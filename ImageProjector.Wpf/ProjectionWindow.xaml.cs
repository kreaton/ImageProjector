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
    }

    /// <summary>The largest picture worth decoding: the screen's size in pixels.</summary>
    public int PixelWidth => _monitor.Bounds.Width;
    public int PixelHeight => _monitor.Bounds.Height;

    private void OnSourceInitialized(object? sender, EventArgs e) => Monitors.Cover(this, _monitor);

    private void OnDpiChanged(object sender, DpiChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Monitors.Cover(this, _monitor), DispatcherPriority.Loaded);

    public bool ShowVignette
    {
        set => VignetteLayer.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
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
        MapCaption.Text = location is null ? name : $"{name}  ·  {location}   (M closes the map)";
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
    public async Task ShowSlideAsync(BitmapSource? image, string name, TransitionKind kind, int totalMs)
    {
        if (!_hasSlide)
        {
            // The very first slide always comes in like the transition's second half.
            _hasSlide = true;
            if (kind == TransitionKind.Cut)
            {
                Put(image, name);
                return;
            }
        }
        else
        {
            switch (kind)
            {
                case TransitionKind.Cut:
                    Put(image, name);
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

        Put(image, name);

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

    private void Put(BitmapSource? image, string name)
    {
        Picture.Source = image;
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
