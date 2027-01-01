using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ImageProjector.Core;
using Microsoft.Win32;

namespace ImageProjector.Wpf;

/// <summary>The tray manager: build the tray, then run the show from here.</summary>
public partial class MainWindow : Window
{
    internal const string RepoUrl = "https://github.com/kreaton/ImageProjector";
    private const string BuyMeACoffeeUrl = "https://www.buymeacoffee.com/phejndorf";
    private const string SlideDragFormat = "ImageProjector.SlideIndexes";

    private MapWindow? _mapWindow;

    private readonly ObservableCollection<Slide> _slides = [];
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly string[] _startupArgs;
    private readonly SemaphoreSlim _thumbnailGate = new(3);
    private readonly ProjectorSound _sound = new();
    private bool _loadingSettings;

    private string? _trayPath;
    private bool _dirty;

    // The show.
    private ProjectionWindow? _projection;
    private Slide? _current;
    private int _lastIndex = -1;
    private bool _changing;
    private int? _queuedIndex;
    private bool _autoPaused;
    private readonly DispatcherTimer _autoTimer = new();
    private readonly List<(string Path, BitmapSource? Image)> _screenCache = [];

    // Dragging slides within the tray.
    private Point _dragStart;
    private bool _dragArmed;
    private ListBoxItem? _pendingCollapse;
    private InsertionAdorner? _insertion;

    private int _previewVersion;

    public MainWindow(string[] args)
    {
        _startupArgs = args;
        InitializeComponent();
        TrayList.ItemsSource = _slides;
        _slides.CollectionChanged += OnSlidesChanged;
        _autoTimer.Tick += (_, _) =>
        {
            _autoTimer.Stop();
            Step(+1, fromAuto: true);
        };
        LoadSettingsIntoControls();
        UpdateTrayInfo();
        UpdateTitle();
        UpdateShowUi();
        ShowPreview(null);
    }

    // ───────────────────────── Startup and closing ─────────────────────────

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        RefreshScreens();
        if (_startupArgs.Length == 0)
            return;
        var tray = _startupArgs.FirstOrDefault(a => ImageFiles.IsTray(a) && File.Exists(a));
        if (tray is not null)
            OpenTray(tray);
        else
            await AddAsync(_startupArgs, _slides.Count);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!ConfirmDiscard())
        {
            e.Cancel = true;
            return;
        }
        StopShow();
        if (_mapWindow is not null)
        {
            _settings.LastMapFolder = _mapWindow.SaveFolder;
            _mapWindow.CloseForGood();
        }
        _settings.Save();
    }

    private void OnExit(object sender, RoutedEventArgs e) => Close();

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnStateChanged(EventArgs e)
    {
        bool maximized = WindowState == WindowState.Maximized;
        // Windows makes a maximized window a little larger than the screen.
        Root.Margin = maximized ? new Thickness(7) : default;
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        base.OnStateChanged(e);
    }

    // ───────────────────────── The tray ─────────────────────────

    private void OnSlidesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
            foreach (Slide slide in e.OldItems)
                slide.PropertyChanged -= OnSlidePropertyChanged;
        if (e.NewItems is not null)
            foreach (Slide slide in e.NewItems)
                slide.PropertyChanged += OnSlidePropertyChanged;

        for (int i = 0; i < _slides.Count; i++)
            _slides[i].Number = i + 1;
        UpdateTrayInfo();
        UpdateShowStatus();
    }

    private void OnSlidePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Slide.Location) && sender is Slide located)
        {
            // Read in the background, so it can arrive after the slide was selected or projected.
            if (located == SelectedSlide && _mapWindow?.IsVisible == true)
                _mapWindow.ShowSlide(located);
            if (located == _current && _projection?.IsMapOpen == true)
                _projection.ShowMap(located.Location, located.Name);
            return;
        }
        if (e.PropertyName == nameof(Slide.Note))
        {
            MarkDirty();
            if (_projection is not null && sender == _current)
                _projection.SetNote(_current?.Note, _settings.ShowNotesOnScreen);
        }
    }

    private void UpdateTrayInfo()
    {
        TrayCount.Text = _slides.Count switch
        {
            0 => "Empty",
            1 => "1 slide",
            var n => $"{n} slides",
        };
        EmptyHint.Visibility = _slides.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private string TrayName => _trayPath is null ? "Untitled tray" : Path.GetFileNameWithoutExtension(_trayPath);

    private void UpdateTitle()
    {
        TrayTitle.Text = TrayName + (_dirty ? " •" : "");
        Title = $"{TrayName}{(_dirty ? " •" : "")} – Image Projector";
    }

    private void MarkDirty()
    {
        if (_dirty) return;
        _dirty = true;
        UpdateTitle();
    }

    private void SetStatus(string text) => StatusText.Text = text;

    /// <summary>Adds the images among the paths (folders are searched) before the slide at insertAt.</summary>
    private async Task AddAsync(IReadOnlyList<string> paths, int insertAt)
    {
        SetStatus("Looking for pictures…");
        var recursive = _settings.IncludeSubfolders;
        var files = await Task.Run(() => ImageFiles.Expand(paths, recursive));
        if (files.Count == 0)
        {
            SetStatus("No pictures found there.");
            return;
        }

        insertAt = Math.Clamp(insertAt, 0, _slides.Count);
        var added = new List<Slide>();
        foreach (var file in files)
        {
            var slide = new Slide(file);
            _slides.Insert(insertAt + added.Count, slide);
            added.Add(slide);
        }
        MarkDirty();
        Select([added[0]]);
        SetStatus(added.Count == 1 ? $"Added {added[0].Name}." : $"Added {added.Count} pictures.");
        foreach (var slide in added)
            _ = LoadThumbnailAsync(slide);
    }

    private async Task LoadThumbnailAsync(Slide slide)
    {
        if (slide.ThumbnailRequested) return;
        slide.ThumbnailRequested = true;
        await _thumbnailGate.WaitAsync();
        try
        {
            if (_slides.Contains(slide))
            {
                slide.Thumbnail = await ImageLoader.LoadAsync(slide.Path, 180, 180);
                slide.Location = await Task.Run(() => MapLocation.Read(slide.Path));
            }
        }
        finally
        {
            _thumbnailGate.Release();
        }
    }

    private void Select(IReadOnlyCollection<Slide> slides)
    {
        TrayList.SelectedItems.Clear();
        foreach (var slide in slides)
            TrayList.SelectedItems.Add(slide);
        if (slides.Count > 0)
        {
            TrayList.ScrollIntoView(slides.First());
            FocusItem(slides.First());
        }
    }

    private void FocusItem(Slide slide)
    {
        TrayList.UpdateLayout();
        if (TrayList.ItemContainerGenerator.ContainerFromItem(slide) is ListBoxItem item && !NoteBox.IsKeyboardFocusWithin)
            item.Focus();
    }

    private List<int> SelectedIndexes() =>
        TrayList.SelectedItems.Cast<Slide>().Select(s => _slides.IndexOf(s)).Where(i => i >= 0).Order().ToList();

    private Slide? SelectedSlide => TrayList.SelectedItem as Slide;

    private void MoveSelected(Func<List<int>, int> insertAt)
    {
        var indexes = SelectedIndexes();
        if (indexes.Count == 0) return;
        var moving = indexes.Select(i => _slides[i]).ToList();
        var target = insertAt(indexes);
        var list = _slides.ToList();
        TrayOrder.MoveTo(list, indexes, target);
        ApplyOrder(list);
        Select(moving);
    }

    /// <summary>Puts the slides in the new order with Move, so the list keeps its items and scroll position.</summary>
    private void ApplyOrder(IList<Slide> order)
    {
        bool changed = false;
        for (int i = 0; i < order.Count; i++)
        {
            var from = _slides.IndexOf(order[i]);
            if (from != i)
            {
                _slides.Move(from, i);
                changed = true;
            }
        }
        if (changed) MarkDirty();
    }

    private void OnMoveUp(object sender, RoutedEventArgs e) => MoveSelected(ix => Math.Max(0, ix[0] - 1));
    private void OnMoveDown(object sender, RoutedEventArgs e) => MoveSelected(ix => Math.Min(_slides.Count, ix[^1] + 2));
    private void OnMoveToStart(object sender, RoutedEventArgs e) => MoveSelected(_ => 0);
    private void OnMoveToEnd(object sender, RoutedEventArgs e) => MoveSelected(_ => _slides.Count);

    private void OnRemove(object sender, RoutedEventArgs e) => RemoveSelected();

    private void RemoveSelected()
    {
        var indexes = SelectedIndexes();
        if (indexes.Count == 0) return;
        for (int k = indexes.Count - 1; k >= 0; k--)
            _slides.RemoveAt(indexes[k]);
        MarkDirty();
        SetStatus(indexes.Count == 1 ? "Removed 1 slide from the tray. The picture itself is untouched." : $"Removed {indexes.Count} slides from the tray. The pictures themselves are untouched.");
        if (_slides.Count > 0)
            Select([_slides[Math.Min(indexes[0], _slides.Count - 1)]]);
    }

    private void OnDeleteFiles(object sender, RoutedEventArgs e) => DeleteSelectedFiles();

    /// <summary>Moves the selected slides' pictures to the Recycle Bin and takes them out of the tray.</summary>
    private void DeleteSelectedFiles()
    {
        var chosen = SelectedIndexes().Select(i => _slides[i]).ToList();
        if (chosen.Count == 0) return;
        var paths = chosen.Where(s => File.Exists(s.Path)).Select(s => s.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (paths.Count == 0)
        {
            RemoveSelected();
            return;
        }

        var what = paths.Count == 1 ? $"\"{Path.GetFileName(paths[0])}\"" : $"these {paths.Count} pictures";
        var answer = MessageBox.Show(this,
            $"Move {what} to the Recycle Bin and remove {(paths.Count == 1 ? "it" : "them")} from the tray?\n\nThe {(paths.Count == 1 ? "file is" : "files are")} deleted from the disk, not just from the tray. You can restore {(paths.Count == 1 ? "it" : "them")} from the Recycle Bin.",
            "Delete picture files", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK) return;

        var owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var deleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? firstError = null;
        foreach (var path in paths)
        {
            _screenCache.RemoveAll(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
            if (RecycleBin.TrySend(path, owner, out var error))
                deleted.Add(path);
            else
                firstError ??= $"Couldn't delete {Path.GetFileName(path)}: {error}.";
        }

        // Every slide of a deleted picture goes, including copies elsewhere in the tray,
        // and the chosen slides whose files were missing already.
        var firstIndex = SelectedIndexes().FirstOrDefault();
        var gone = _slides.Where(s => deleted.Contains(s.Path) || (chosen.Contains(s) && !File.Exists(s.Path))).ToList();
        foreach (var slide in gone)
            _slides.Remove(slide);
        if (gone.Count > 0) MarkDirty();
        if (_slides.Count > 0)
            Select([_slides[Math.Min(firstIndex, _slides.Count - 1)]]);

        var done = deleted.Count == 1 ? "Moved 1 picture to the Recycle Bin." : $"Moved {deleted.Count} pictures to the Recycle Bin.";
        SetStatus(firstError is null ? done : deleted.Count > 0 ? $"{done} {firstError}" : firstError);
    }

    private void OnRemoveMissing(object sender, RoutedEventArgs e)
    {
        // Looks again, as files can be deleted, moved or renamed while the tray is open.
        foreach (var slide in _slides)
            slide.Refresh();
        var missing = _slides.Where(s => !s.Exists).ToList();
        if (missing.Count == 0)
        {
            SetStatus(_slides.Count == 0 ? "The tray is empty." : "Every slide's picture is there. Nothing to remove.");
            return;
        }
        foreach (var slide in missing)
            _slides.Remove(slide);
        MarkDirty();
        SetStatus(missing.Count == 1
            ? $"Removed 1 slide whose picture is gone: {missing[0].Name}."
            : $"Removed {missing.Count} slides whose pictures are gone.");
        if (_slides.Count > 0 && SelectedSlide is null)
            Select([_slides[0]]);
    }

    private void OnSelectAll(object sender, RoutedEventArgs e) => TrayList.SelectAll();

    private void OnSortByName(object sender, RoutedEventArgs e) =>
        ApplyOrder(_slides.OrderBy(s => s.Name, NaturalComparer.Instance).ToList());

    private void OnSortByDate(object sender, RoutedEventArgs e) =>
        ApplyOrder(_slides.OrderBy(s => s.FileDate ?? DateTime.MaxValue).ThenBy(s => s.Name, NaturalComparer.Instance).ToList());

    private void OnReverse(object sender, RoutedEventArgs e) => ApplyOrder(_slides.Reverse().ToList());

    private void OnOpenExternal(object sender, RoutedEventArgs e)
    {
        if (SelectedSlide is not { } slide) return;
        if (!File.Exists(slide.Path))
        {
            SetStatus($"Can't find {slide.Path}.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(slide.Path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            SetStatus($"Windows couldn't open {slide.Name}: {ex.Message}");
        }
    }

    private void OnShowInFolder(object sender, RoutedEventArgs e)
    {
        if (SelectedSlide is not { } slide) return;
        var target = File.Exists(slide.Path) ? $"/select,\"{slide.Path}\"" : $"\"{slide.Folder}\"";
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            SetStatus(ex.Message);
        }
    }

    private void OnEditNote(object sender, RoutedEventArgs e)
    {
        if (SelectedSlide is null) return;
        NoteBox.Focus();
        NoteBox.CaretIndex = NoteBox.Text.Length;
    }

    // ───────────────────────── Selection and preview ─────────────────────────

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowPreview(SelectedSlide);
        if (_mapWindow?.IsVisible == true)
            _mapWindow.ShowSlide(SelectedSlide);
    }

    // ───────────────────────── Map ─────────────────────────

    private void OnShowMap(object sender, RoutedEventArgs e) => ToggleMap();

    /// <summary>During the show: the map over the slide on the screen. Otherwise: a map window for the selected slide.</summary>
    private void ToggleMap()
    {
        if (_projection is not null)
        {
            if (_projection.IsMapOpen)
                _projection.HideMap();
            else if (_current is not null)
                _projection.ShowMap(_current.Location, _current.Name);
            return;
        }

        if (_mapWindow?.IsVisible == true)
        {
            _mapWindow.HideMap();
            return;
        }
        if (SelectedSlide is null)
        {
            SetStatus("Select a slide to see where it was taken.");
            return;
        }
        _mapWindow ??= new MapWindow { Owner = this, SaveFolder = _settings.LastMapFolder };
        _mapWindow.ShowSlide(SelectedSlide);
        _mapWindow.Show();
    }

    private async void ShowPreview(Slide? slide)
    {
        var version = ++_previewVersion;
        SlideCard.IsEnabled = slide is not null;
        PreviewImage.Source = slide?.Thumbnail;
        PreviewHint.Text = slide is null ? "Select a slide" : slide.Exists ? "" : "File not found";
        PreviewHint.Visibility = slide is null || !slide.Exists ? Visibility.Visible : Visibility.Collapsed;
        PreviewInfo.Text = "";
        if (slide is null) return;

        slide.Refresh();
        long size = 0;
        try { if (slide.Exists) size = new FileInfo(slide.Path).Length; } catch (IOException) { }
        var info = slide.Exists ? $"{slide.DateText} · {FormatSize(size)}" : "File not found";
        PreviewInfo.Text = info;
        if (!slide.Exists) return;

        var image = await ImageLoader.LoadAsync(slide.Path, 760, 400);
        if (version != _previewVersion) return;
        PreviewImage.Source = image;
        if (image is null)
        {
            PreviewHint.Text = "Windows can't decode this picture";
            PreviewHint.Visibility = Visibility.Visible;
        }
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1 << 20 => $"{bytes / (double)(1 << 20):0.0} MB",
        >= 1 << 10 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} bytes",
    };

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemFrom(e.OriginalSource as DependencyObject) is not { DataContext: Slide slide })
            return;
        if (_projection is not null)
            GoTo(_slides.IndexOf(slide));
        else
            OnOpenExternal(sender, e);
    }

    // ───────────────────────── Files: trays ─────────────────────────

    private bool ConfirmDiscard()
    {
        if (!_dirty || _slides.Count == 0 && _trayPath is null)
            return true;
        var answer = MessageBox.Show(this, $"Save the changes to {TrayName}?", "Image Projector",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer switch
        {
            MessageBoxResult.Yes => SaveTray(saveAs: false),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    private void OnNewTray(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        StopShow();
        _slides.Clear();
        _trayPath = null;
        _dirty = false;
        UpdateTitle();
        SetStatus("New, empty tray.");
    }

    private void OnOpenTray(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        var dialog = new OpenFileDialog
        {
            Title = "Open a slide tray",
            Filter = "Image Projector trays (*.iptl)|*.iptl|All files|*.*",
            InitialDirectory = _settings.LastTrayFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) == true)
            OpenTray(dialog.FileName, confirmed: true);
    }

    private void OpenTray(string path, bool confirmed = false)
    {
        if (!confirmed && !ConfirmDiscard()) return;
        TrayFile tray;
        try
        {
            tray = TrayFile.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            MessageBox.Show(this, $"Couldn't open {Path.GetFileName(path)}.\n\n{ex.Message}", "Image Projector",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            _settings.RecentTrays.Remove(path);
            return;
        }

        StopShow();
        _slides.Clear();
        foreach (var entry in tray.Slides)
            _slides.Add(new Slide(entry.Path, entry.Note));
        // The tray brings the settings it was shown with.
        if (tray.Show is { } show)
        {
            _settings.Apply(show);
            LoadSettingsIntoControls();
        }
        _trayPath = Path.GetFullPath(path);
        _dirty = false;
        _settings.LastTrayFolder = Path.GetDirectoryName(_trayPath);
        _settings.AddRecent(_trayPath);
        _settings.Save();
        UpdateTitle();

        var missing = _slides.Count(s => !s.Exists);
        SetStatus($"Opened {TrayName}: {_slides.Count} slides" + (missing > 0 ? $", {missing} of them can't be found." : "."));
        if (_slides.Count > 0)
            Select([_slides[0]]);
        foreach (var slide in _slides)
            _ = LoadThumbnailAsync(slide);
    }

    private void OnSaveTray(object sender, RoutedEventArgs e) => SaveTray(saveAs: false);
    private void OnSaveTrayAs(object sender, RoutedEventArgs e) => SaveTray(saveAs: true);

    private bool SaveTray(bool saveAs)
    {
        var path = _trayPath;
        if (saveAs || path is null)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save the slide tray",
                Filter = "Image Projector trays (*.iptl)|*.iptl",
                DefaultExt = TrayFile.Extension,
                FileName = TrayName == "Untitled tray" ? "My slide show" : TrayName,
                InitialDirectory = _settings.LastTrayFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            };
            if (dialog.ShowDialog(this) != true)
                return false;
            path = dialog.FileName;
        }

        try
        {
            TrayFile.Save(path, _slides.Select(s => new SlideEntry { Path = s.Path, Note = s.Note }), _settings.ToShow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Couldn't save the tray.\n\n{ex.Message}", "Image Projector", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        _trayPath = Path.GetFullPath(path);
        _dirty = false;
        _settings.LastTrayFolder = Path.GetDirectoryName(_trayPath);
        _settings.AddRecent(_trayPath);
        _settings.Save();
        UpdateTitle();
        SetStatus($"Saved {Path.GetFileName(_trayPath)}.");
        BuildRecentMenu();
        return true;
    }

    private void BuildRecentMenu()
    {
        RecentMenu.Items.Clear();
        foreach (var path in _settings.RecentTrays)
        {
            var item = new MenuItem { Header = path.Replace("_", "__"), Tag = path };
            item.Click += (_, _) => OpenTray(path);
            RecentMenu.Items.Add(item);
        }
        RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
    }

    // ───────────────────────── Files: images ─────────────────────────

    private async void OnAddImages(object sender, RoutedEventArgs e)
    {
        var extensions = string.Join(";", ImageFiles.Extensions.Select(x => "*" + x));
        var dialog = new OpenFileDialog
        {
            Title = "Add pictures to the tray",
            Multiselect = true,
            Filter = $"Pictures|{extensions}|All files|*.*",
            InitialDirectory = _settings.LastImageFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != true) return;
        _settings.LastImageFolder = Path.GetDirectoryName(dialog.FileNames[0]);
        await AddAsync(dialog.FileNames, InsertionPointForAdding());
    }

    private async void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Add every picture in a folder",
            Multiselect = true,
            InitialDirectory = _settings.LastImageFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dialog.ShowDialog(this) != true) return;
        _settings.LastImageFolder = dialog.FolderNames[0];
        await AddAsync(dialog.FolderNames, InsertionPointForAdding());
    }

    /// <summary>New pictures go to the end of the tray.</summary>
    private int InsertionPointForAdding() => _slides.Count;

    private void OnSubfoldersToggled(object sender, RoutedEventArgs e)
    {
        _settings.IncludeSubfolders = SubfoldersMenu.IsChecked;
        _settings.Save();
    }

    // ───────────────────────── Drag and drop ─────────────────────────

    private static ListBoxItem? ItemFrom(DependencyObject? element)
    {
        while (element is not null and not ListBoxItem)
            element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        return element as ListBoxItem;
    }

    private void OnListMouseDown(object sender, MouseButtonEventArgs e)
    {
        var item = ItemFrom(e.OriginalSource as DependencyObject);
        _dragArmed = item is not null;
        _dragStart = e.GetPosition(TrayList);
        _pendingCollapse = null;

        // Pressing on one of several selected slides keeps them all selected, so they can be dragged together.
        if (item is { IsSelected: true } && TrayList.SelectedItems.Count > 1 && Keyboard.Modifiers == ModifierKeys.None)
        {
            _pendingCollapse = item;
            item.Focus();
            e.Handled = true;
            TrayList.PreviewMouseLeftButtonUp += OnListMouseUpOnce;
        }
    }

    private void OnListMouseUpOnce(object sender, MouseButtonEventArgs e)
    {
        TrayList.PreviewMouseLeftButtonUp -= OnListMouseUpOnce;
        if (_pendingCollapse is { DataContext: Slide slide })
            Select([slide]);
        _pendingCollapse = null;
        _dragArmed = false;
    }

    private void OnListMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed)
            return;
        var delta = e.GetPosition(TrayList) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragArmed = false;
        _pendingCollapse = null;
        TrayList.PreviewMouseLeftButtonUp -= OnListMouseUpOnce;
        var indexes = SelectedIndexes();
        if (indexes.Count == 0) return;
        DragDrop.DoDragDrop(TrayList, new DataObject(SlideDragFormat, indexes.ToArray()), DragDropEffects.Move);
        HideInsertion();
    }

    private static bool HasDroppableFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);

    /// <summary>Where a drop at the mouse would insert, and the y of the line that shows it.</summary>
    private (int Index, double Y) DropPoint(DragEventArgs e)
    {
        if (_slides.Count == 0)
            return (0, 4);
        var position = e.GetPosition(TrayList);
        var hit = TrayList.InputHitTest(position) as DependencyObject;
        if (ItemFrom(hit) is { DataContext: Slide slide } item)
        {
            var index = _slides.IndexOf(slide);
            var local = e.GetPosition(item);
            bool after = local.Y > item.ActualHeight / 2;
            var top = item.TranslatePoint(new Point(0, after ? item.ActualHeight : 0), TrayList).Y;
            return (after ? index + 1 : index, top);
        }

        // Below the last slide: the end of the tray.
        if (TrayList.ItemContainerGenerator.ContainerFromIndex(_slides.Count - 1) is ListBoxItem last && last.IsVisible)
        {
            var bottom = last.TranslatePoint(new Point(0, last.ActualHeight), TrayList).Y;
            if (position.Y >= bottom)
                return (_slides.Count, bottom);
        }
        return (_slides.Count, -1);
    }

    private void OnListDragOver(object sender, DragEventArgs e)
    {
        bool internalDrag = e.Data.GetDataPresent(SlideDragFormat);
        if (!internalDrag && !HasDroppableFiles(e))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        e.Effects = internalDrag ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;

        var (_, y) = DropPoint(e);
        ShowInsertion(y);
        AutoScroll(e.GetPosition(TrayList).Y);
    }

    private void AutoScroll(double y)
    {
        if (FindDescendant<ScrollViewer>(TrayList) is not { } viewer) return;
        if (y < 40) viewer.ScrollToVerticalOffset(viewer.VerticalOffset - 12);
        else if (y > TrayList.ActualHeight - 40) viewer.ScrollToVerticalOffset(viewer.VerticalOffset + 12);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            if (FindDescendant<T>(child) is { } deeper) return deeper;
        }
        return null;
    }

    private void OnListDragLeave(object sender, DragEventArgs e)
    {
        // DragLeave also fires when moving between items; only hide when the mouse has left the list.
        var position = e.GetPosition(TrayList);
        if (position.X < 0 || position.Y < 0 || position.X > TrayList.ActualWidth || position.Y > TrayList.ActualHeight)
            HideInsertion();
    }

    private void ShowInsertion(double y)
    {
        if (_insertion is null)
        {
            var layer = AdornerLayer.GetAdornerLayer(TrayList);
            if (layer is null) return;
            _insertion = new InsertionAdorner(TrayList);
            layer.Add(_insertion);
        }
        _insertion.Y = y;
    }

    private void HideInsertion()
    {
        if (_insertion is null) return;
        AdornerLayer.GetAdornerLayer(TrayList)?.Remove(_insertion);
        _insertion = null;
    }

    private async void OnListDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var (index, _) = DropPoint(e);
        HideInsertion();

        if (e.Data.GetData(SlideDragFormat) is int[] indexes)
        {
            var moving = indexes.Where(i => i < _slides.Count).Select(i => _slides[i]).ToList();
            var list = _slides.ToList();
            TrayOrder.MoveTo(list, indexes, index);
            ApplyOrder(list);
            Select(moving);
            return;
        }
        await DropFilesAsync(e, index);
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasDroppableFiles(e) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        await DropFilesAsync(e, _slides.Count);
    }

    private async Task DropFilesAsync(DragEventArgs e, int index)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
            return;
        // Let Explorer get on with its life before we start reading folders.
        Activate();
        var tray = paths.FirstOrDefault(ImageFiles.IsTray);
        if (tray is not null && paths.Length == 1)
        {
            OpenTray(tray);
            return;
        }
        await AddAsync(paths.Where(p => !ImageFiles.IsTray(p)).ToList(), index);
    }

    // ───────────────────────── Keys ─────────────────────────

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        bool typing = Keyboard.FocusedElement is TextBox;

        // No shortcuts underneath a card: Esc closes it, and F1 toggles the keyboard overview.
        if (AboutOverlay.IsVisible || KeysOverlay.IsVisible)
        {
            if (key == Key.Escape || key == Key.F1 && KeysOverlay.IsVisible)
            {
                CloseOverlays();
                e.Handled = true;
            }
            else if (key == Key.F1)
            {
                CloseOverlays();
                OnShowKeys(this, e);
                e.Handled = true;
            }
            return;
        }
        if (key == Key.F1 && mods == ModifierKeys.None)
        {
            OnShowKeys(this, e);
            e.Handled = true;
            return;
        }

        if (key == Key.F5)
        {
            if (mods == ModifierKeys.Shift) StartShowFromSelected(); else StartShow(0);
            e.Handled = true;
            return;
        }

        // While the show runs, the keys drive it, unless a note is being typed.
        if (_projection is not null && !typing && mods == ModifierKeys.None && HandleShowKey(key, mods))
        {
            e.Handled = true;
            return;
        }

        if (typing && key != Key.Escape)
        {
            if (mods == ModifierKeys.Control && key == Key.S) { SaveTray(false); e.Handled = true; }
            return;
        }
        if (typing && key == Key.Escape)
        {
            if (SelectedSlide is { } s) FocusItem(s);
            e.Handled = true;
            return;
        }

        e.Handled = true;
        switch (mods, key)
        {
            case (ModifierKeys.Control, Key.N): OnNewTray(sender, e); break;
            case (ModifierKeys.Control, Key.O): OnOpenTray(sender, e); break;
            case (ModifierKeys.Control, Key.S): SaveTray(false); break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.S): SaveTray(true); break;
            case (ModifierKeys.Control, Key.I): OnAddImages(sender, e); break;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.I): OnAddFolder(sender, e); break;
            case (ModifierKeys.Control, Key.E): OnOpenExternal(sender, e); break;
            case (ModifierKeys.Control, Key.Up): OnMoveUp(sender, e); break;
            case (ModifierKeys.Control, Key.Down): OnMoveDown(sender, e); break;
            case (ModifierKeys.Control, Key.Home): OnMoveToStart(sender, e); break;
            case (ModifierKeys.Control, Key.End): OnMoveToEnd(sender, e); break;
            case (ModifierKeys.None, Key.Delete): RemoveSelected(); break;
            case (ModifierKeys.Control, Key.Delete): DeleteSelectedFiles(); break;
            case (ModifierKeys.None, Key.F2): OnEditNote(sender, e); break;
            case (ModifierKeys.None, Key.Enter): OnOpenExternal(sender, e); break;
            case (ModifierKeys.None, Key.L): ToggleMap(); break;
            case (ModifierKeys.None, Key.Escape) when _projection is not null: StopShow(); break;
            default: e.Handled = false; break;
        }
    }

    /// <summary>The keys of the show, from either window. Presentation clickers send Page Up and Page Down.</summary>
    private bool HandleShowKey(Key key, ModifierKeys mods)
    {
        if (mods != ModifierKeys.None && key != Key.F5) return false;
        switch (key)
        {
            case Key.Right or Key.Down or Key.PageDown or Key.Space or Key.Enter:
                Step(+1); return true;
            case Key.Left or Key.Up or Key.PageUp or Key.Back:
                Step(-1); return true;
            case Key.Home:
                GoTo(0); return true;
            case Key.End:
                GoTo(_slides.Count - 1); return true;
            case Key.Escape:
                StopShow(); return true;
            case Key.P:
                ToggleAuto(); return true;
            case Key.L:
                ToggleMap(); return true;
            case Key.N:
                NotesBox.IsChecked = !(NotesBox.IsChecked == true);
                OnSettingChanged(NotesBox, new RoutedEventArgs());
                _projection?.Toast(_settings.ShowNotesOnScreen ? "Notes on the screen" : "Notes hidden");
                return true;
            case Key.D:
                DateBox.IsChecked = !(DateBox.IsChecked == true);
                OnSettingChanged(DateBox, new RoutedEventArgs());
                _projection?.Toast(_settings.ShowDateOnScreen ? "File date on the photo" : "Date hidden");
                return true;
            case Key.T:
                RunTimeBox.IsChecked = !(RunTimeBox.IsChecked == true);
                OnSettingChanged(RunTimeBox, new RoutedEventArgs());
                _projection?.Toast(_settings.ShowRunTime ? "Running time on the screen" : "Running time hidden");
                return true;
            case Key.B or Key.OemPeriod:
                if (_projection?.ToggleBlackout() == true) _projection.Toast("Screen blank – B to show it again");
                return true;
            case Key.F5:
                if (mods == ModifierKeys.Shift) StartShowFromSelected(); else StartShow(0);
                return true;
        }
        return false;
    }

    // ───────────────────────── The show ─────────────────────────

    private void OnProjectButton(object sender, RoutedEventArgs e)
    {
        if (_projection is null) StartShow(0); else StopShow();
    }

    private void OnProjectFromStart(object sender, RoutedEventArgs e) => StartShow(0);
    private void OnProjectFromSelected(object sender, RoutedEventArgs e) => StartShowFromSelected();
    private void OnStopProjecting(object sender, RoutedEventArgs e) => StopShow();

    private void StartShowFromSelected() =>
        StartShow(SelectedSlide is { } slide ? _slides.IndexOf(slide) : 0);

    private void StartShow(int index)
    {
        if (_slides.Count == 0)
        {
            SetStatus("Put some slides in the tray first.");
            return;
        }
        if (_projection is not null)
        {
            GoTo(index);
            return;
        }

        var monitor = ScreenBox.SelectedItem as MonitorInfo ?? Monitors.All().FirstOrDefault();
        if (monitor is null) return;
        bool otherScreen = !string.Equals(monitor.Device, Monitors.DeviceOf(this), StringComparison.OrdinalIgnoreCase);

        _projection = new ProjectionWindow(monitor, otherScreen)
        {
            KeyHandler = HandleShowKey,
            RetroMode = _settings.RetroMode,
            WhiteBackground = _settings.WhiteBackground,
            ShowDate = _settings.ShowDateOnScreen,
            ShowRunTime = _settings.ShowRunTime,
        };
        _projection.StepRequested += step => Step(step);
        _projection.Closed += OnProjectionClosed;
        _autoPaused = false;
        _sound.Preload(_settings.Sound, _settings.SoundFile, _settings.Volume);
        _projection.Show();
        if (otherScreen)
            Activate(); // the tray manager keeps the keyboard; the keys work from either window

        UpdateShowUi();
        GoTo(index);
    }

    private void StopShow() => _projection?.Close();

    private void OnProjectionClosed(object? sender, EventArgs e)
    {
        _projection = null;
        _autoTimer.Stop();
        _sound.Stop();
        if (_current is not null) _current.IsProjecting = false;
        _current = null;
        _queuedIndex = null;
        _changing = false;
        _screenCache.Clear();
        UpdateShowUi();
        if (IsVisible) Activate();
    }

    private void UpdateShowUi()
    {
        bool showing = _projection is not null;
        ProjectLabel.Text = showing ? "Stop" : "Project";
        ProjectIcon.Text = showing ? "\uE71A" : "\uE768";
        ProjectButton.ToolTip = showing ? "Stop the show (Esc)" : "Project from the first slide (F5)";
        UpdateShowStatus();
    }

    private void UpdateShowStatus()
    {
        if (_projection is null)
        {
            ShowStatus.Text = "";
            return;
        }
        var index = _current is null ? -1 : _slides.IndexOf(_current);
        var position = index >= 0 ? $"Slide {index + 1} of {_slides.Count}" : "Slide removed";
        var auto = _settings.AutoAdvance ? (_autoPaused ? " · auto paused (P)" : $" · auto every {_settings.IntervalSeconds} s") : "";
        ShowStatus.Text = $"● On screen · {position}{auto}   ←/→ change · B blank · Esc stop";
    }

    private void Step(int direction, bool fromAuto = false)
    {
        if (_projection is null || _slides.Count == 0) return;

        int from = _queuedIndex ?? (_current is null ? -1 : _slides.IndexOf(_current));
        int next;
        if (from < 0)
        {
            // The slide on the screen was taken out of the tray: carry on from where it was.
            int at = Math.Clamp(_lastIndex, 0, _slides.Count - 1);
            next = direction > 0 ? at : TrayOrder.Previous(at, _slides.Count, _settings.Loop);
        }
        else
        {
            next = direction > 0
                ? TrayOrder.Next(from, _slides.Count, _settings.Loop)
                : TrayOrder.Previous(from, _slides.Count, _settings.Loop);
        }

        if (next < 0)
        {
            if (fromAuto) _autoPaused = true;
            _projection.Toast(direction > 0 ? "End of the tray" : "First slide");
            UpdateShowStatus();
            return;
        }
        GoTo(next);
    }

    private async void GoTo(int index)
    {
        if (_projection is null || index < 0 || index >= _slides.Count) return;
        if (_changing)
        {
            // A change is under way: go straight to the latest slide asked for when it's done.
            _queuedIndex = index;
            return;
        }

        _changing = true;
        _autoTimer.Stop();
        try
        {
            while (_projection is not null && index >= 0 && index < _slides.Count)
            {
                var slide = _slides[index];
                var image = await ScreenImageAsync(slide);
                if (_projection is null) return;

                _sound.Play(_settings.Sound, _settings.SoundFile, _settings.Volume);
                if (_current is not null) _current.IsProjecting = false;
                _current = slide;
                _lastIndex = index;
                slide.IsProjecting = true;
                Select([slide]);
                UpdateShowStatus();

                _projection.SetNote(null, false);
                await _projection.ShowSlideAsync(image, slide.Name, slide.FileDate, _settings.Transition, _settings.TransitionMs);
                _projection?.SetNote(slide.Note, _settings.ShowNotesOnScreen);
                if (_projection?.IsMapOpen == true)
                    _projection.ShowMap(slide.Location, slide.Name);

                if (_queuedIndex is int queued)
                {
                    _queuedIndex = null;
                    index = queued;
                    continue;
                }
                break;
            }
        }
        finally
        {
            _changing = false;
        }

        if (_projection is null || _current is null) return;
        PreloadNeighbours();
        RestartAutoTimer();
    }

    private void RestartAutoTimer()
    {
        _autoTimer.Stop();
        if (_projection is null || !_settings.AutoAdvance || _autoPaused || _changing) return;
        _autoTimer.Interval = TimeSpan.FromSeconds(_settings.IntervalSeconds);
        _autoTimer.Start();
        UpdateShowStatus();
    }

    private void ToggleAuto()
    {
        if (!_settings.AutoAdvance)
        {
            AutoBox.IsChecked = true;
            _autoPaused = false;
            OnSettingChanged(AutoBox, new RoutedEventArgs());
            _projection?.Toast($"Auto: every {_settings.IntervalSeconds} s");
            return;
        }
        _autoPaused = !_autoPaused;
        _projection?.Toast(_autoPaused ? "Auto paused – P to go on" : $"Auto: every {_settings.IntervalSeconds} s");
        RestartAutoTimer();
        UpdateShowStatus();
    }

    private async Task<BitmapSource?> ScreenImageAsync(Slide slide)
    {
        var cached = _screenCache.FindIndex(c => c.Path == slide.Path);
        if (cached >= 0)
        {
            var hit = _screenCache[cached];
            _screenCache.RemoveAt(cached);
            _screenCache.Add(hit);
            return hit.Image;
        }
        if (_projection is null) return null;
        var image = await ImageLoader.LoadAsync(slide.Path, _projection.PixelWidth, _projection.PixelHeight);
        if (_screenCache.FindIndex(c => c.Path == slide.Path) < 0)
        {
            _screenCache.Add((slide.Path, image));
            while (_screenCache.Count > 6) _screenCache.RemoveAt(0);
        }
        return image;
    }

    private void PreloadNeighbours()
    {
        if (_current is null) return;
        var index = _slides.IndexOf(_current);
        foreach (var i in new[] { TrayOrder.Next(index, _slides.Count, _settings.Loop), TrayOrder.Previous(index, _slides.Count, _settings.Loop) })
            if (i >= 0)
                _ = ScreenImageAsync(_slides[i]);
    }

    // ───────────────────────── Screens ─────────────────────────

    private void OnRefreshScreens(object sender, RoutedEventArgs e) => RefreshScreens();
    private void OnScreenDropDown(object? sender, EventArgs e) => RefreshScreens(keepOpen: true);

    private void RefreshScreens(bool keepOpen = false)
    {
        var screens = Monitors.All();
        var wanted = (ScreenBox.SelectedItem as MonitorInfo)?.Device ?? _settings.ScreenDevice;
        var own = Monitors.DeviceOf(this);

        _loadingSettings = true;
        ScreenBox.ItemsSource = screens;
        ScreenBox.SelectedItem =
            screens.FirstOrDefault(s => s.Device == wanted)
            ?? screens.FirstOrDefault(s => s.Device != own)   // a projector, if there is one
            ?? screens.FirstOrDefault();
        _loadingSettings = false;
        if (keepOpen) ScreenBox.IsDropDownOpen = true;
        UpdateScreenHint();
    }

    private void OnScreenChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateScreenHint();
        if (_loadingSettings || ScreenBox.SelectedItem is not MonitorInfo monitor) return;
        _settings.ScreenDevice = monitor.Device;
        _settings.Save();

        // Moving to another screen mid-show: restart it there, on the same slide.
        if (_projection is not null && ScreenBox.IsDropDownOpen == false)
        {
            var index = _current is null ? 0 : Math.Max(0, _slides.IndexOf(_current));
            StopShow();
            StartShow(index);
        }
    }

    private void UpdateScreenHint()
    {
        var screens = ScreenBox.ItemsSource as List<MonitorInfo> ?? [];
        var own = Monitors.DeviceOf(this);
        var chosen = ScreenBox.SelectedItem as MonitorInfo;
        ScreenHint.Text = screens.Count <= 1
            ? "One screen: the show covers this window. Connect a projector to keep the tray in view."
            : chosen?.Device == own
                ? "That's the screen this window is on: the show will cover it."
                : "The tray stays on this screen while the show runs on the other one. Keys work in both.";
    }

    // ───────────────────────── Settings ─────────────────────────

    private void LoadSettingsIntoControls()
    {
        _loadingSettings = true;
        SelectByTag(TransitionBox, _settings.Transition.ToString());
        SelectByTag(SoundBox, _settings.Sound.ToString());
        TimeSlider.Value = _settings.TransitionMs;
        IntervalSlider.Value = Math.Clamp(_settings.IntervalSeconds, 1, 60);
        VolumeSlider.Value = _settings.Volume;
        AutoBox.IsChecked = _settings.AutoAdvance;
        LoopBox.IsChecked = _settings.Loop;
        NotesBox.IsChecked = _settings.ShowNotesOnScreen;
        DateBox.IsChecked = _settings.ShowDateOnScreen;
        RunTimeBox.IsChecked = _settings.ShowRunTime;
        RetroBox.IsChecked = _settings.RetroMode;
        WhiteBox.IsChecked = _settings.WhiteBackground;
        SoundFileBox.Text = _settings.SoundFile ?? "";
        SubfoldersMenu.IsChecked = _settings.IncludeSubfolders;
        _loadingSettings = false;
        UpdateSettingTexts();
        BuildRecentMenu();
    }

    private static void SelectByTag(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[0];

    private void UpdateSettingTexts()
    {
        TimeText.Text = $"{TimeSlider.Value / 1000:0.0#} s";
        IntervalText.Text = $"{IntervalSlider.Value:0} s";
        SoundFilePanel.Visibility = _settings.Sound == SoundKind.Custom ? Visibility.Visible : Visibility.Collapsed;
        TimeSlider.IsEnabled = _settings.Transition != TransitionKind.Cut;
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => OnSettingChanged(sender, e);

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings || !IsInitialized) return;
        if (TransitionBox.SelectedItem is ComboBoxItem { Tag: string transition })
            _settings.Transition = Enum.Parse<TransitionKind>(transition);
        if (SoundBox.SelectedItem is ComboBoxItem { Tag: string sound })
            _settings.Sound = Enum.Parse<SoundKind>(sound);
        _settings.TransitionMs = (int)TimeSlider.Value;
        var autoWas = (_settings.AutoAdvance, _settings.IntervalSeconds);
        _settings.AutoAdvance = AutoBox.IsChecked == true;
        _settings.IntervalSeconds = (int)IntervalSlider.Value;
        _settings.Loop = LoopBox.IsChecked == true;
        _settings.Volume = VolumeSlider.Value;
        _settings.ShowNotesOnScreen = NotesBox.IsChecked == true;
        _settings.ShowDateOnScreen = DateBox.IsChecked == true;
        _settings.ShowRunTime = RunTimeBox.IsChecked == true;
        _settings.RetroMode = RetroBox.IsChecked == true;
        _settings.WhiteBackground = WhiteBox.IsChecked == true;
        UpdateSettingTexts();

        if (_projection is not null)
        {
            _projection.RetroMode = _settings.RetroMode;
            _projection.WhiteBackground = _settings.WhiteBackground;
            _projection.ShowDate = _settings.ShowDateOnScreen;
            _projection.ShowRunTime = _settings.ShowRunTime;
            _projection.SetNote(_current?.Note, _settings.ShowNotesOnScreen);
            if (autoWas != (_settings.AutoAdvance, _settings.IntervalSeconds))
            {
                if (_settings.AutoAdvance && sender == AutoBox) _autoPaused = false;
                RestartAutoTimer();
            }
            UpdateShowStatus();
        }

        // The show settings are saved with the tray too, so changing them changes the tray.
        if (_slides.Count > 0 || _trayPath is not null)
            MarkDirty();

        // Sliders fire for every step: save when the user lets go rather than on each tick.
        if (sender is not Slider)
            _settings.Save();
    }

    private void OnBrowseSound(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the slide change sound",
            Filter = "Sound files|*.wav;*.mp3;*.wma;*.m4a;*.aac;*.flac|All files|*.*",
            InitialDirectory = string.IsNullOrEmpty(_settings.SoundFile) ? null : Path.GetDirectoryName(_settings.SoundFile),
        };
        if (dialog.ShowDialog(this) != true) return;
        _settings.SoundFile = dialog.FileName;
        _settings.Sound = SoundKind.Custom;
        SoundFileBox.Text = dialog.FileName;
        _loadingSettings = true;
        SelectByTag(SoundBox, nameof(SoundKind.Custom));
        _loadingSettings = false;
        UpdateSettingTexts();
        _settings.Save();
        if (_slides.Count > 0 || _trayPath is not null)
            MarkDirty();
        _sound.Play(_settings.Sound, _settings.SoundFile, _settings.Volume);
    }

    private void OnTestSound(object sender, RoutedEventArgs e)
    {
        if (_settings.Sound == SoundKind.Custom && (string.IsNullOrEmpty(_settings.SoundFile) || !File.Exists(_settings.SoundFile)))
        {
            SetStatus("Choose a sound file first.");
            return;
        }
        if (_settings.Sound == SoundKind.Silent)
        {
            SetStatus("The sound is set to Silent.");
            return;
        }
        _sound.Play(_settings.Sound, _settings.SoundFile, _settings.Volume);
    }

    // ───────────────────────── Help: keys and About ─────────────────────────

    private static readonly (string Section, (string Keys, string Action)[] Rows)[] KeyOverview =
    [
        ("Building the tray",
        [
            ("Ctrl+I  ·  Ctrl+Shift+I", "Add images  ·  add a folder"),
            ("Drag and drop", "Pictures or folders onto the window; slides within the tray to reorder"),
            ("Ctrl+↑  ·  Ctrl+↓", "Move the selected slides up  ·  down"),
            ("Ctrl+Home  ·  Ctrl+End", "Move them to the start  ·  end"),
            ("Del", "Remove from the tray (the files stay)"),
            ("Ctrl+Del", "Delete the picture files: to the Recycle Bin, and out of the tray"),
            ("Ctrl+A", "Select all"),
            ("F2", "Edit the note"),
            ("Enter  ·  Ctrl+E", "Open in the default program"),
            ("L", "Location: map of where the selected photo was taken"),
            ("Ctrl+N  ·  Ctrl+O", "New tray  ·  open a tray"),
            ("Ctrl+S  ·  Ctrl+Shift+S", "Save the tray  ·  save as"),
        ]),
        ("During the show (in either window)",
        [
            ("F5  ·  Shift+F5", "Start from the first  ·  the selected slide"),
            ("→ ↓ Space Page Down, click", "Next slide"),
            ("← ↑ Backspace Page Up, right-click", "Previous slide"),
            ("Home  ·  End", "First  ·  last slide"),
            ("L", "Location map over the slide, on and off"),
            ("P", "Automatic advance on; pause; go on"),
            ("N", "Notes on the screen, on and off"),
            ("D", "File date on the photo, on and off"),
            ("T", "Running time since the show started, on and off"),
            ("B", "Blank the screen"),
            ("Esc", "Stop the show"),
            ("Double-click a slide", "Jump to it"),
        ]),
        ("Anywhere",
        [
            ("F1", "This overview"),
        ]),
    ];

    private void OnShowKeys(object sender, RoutedEventArgs e)
    {
        if (KeysGrid.Children.Count == 0)
            BuildKeysGrid();
        MainLayer.IsEnabled = false;
        KeysOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => KeysCloseButton.Focus(), DispatcherPriority.Input);
    }

    private void BuildKeysGrid()
    {
        KeysGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        KeysGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 380 });
        var accent = (Brush)FindResource("AccentLightBrush");
        var secondary = (Brush)FindResource("TextSecondary");
        int row = 0;
        foreach (var (section, rows) in KeyOverview)
        {
            KeysGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var header = new TextBlock
            {
                Text = section.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = accent,
                Margin = new Thickness(0, row == 0 ? 0 : 14, 0, 6),
            };
            Grid.SetRow(header, row++);
            Grid.SetColumnSpan(header, 2);
            KeysGrid.Children.Add(header);

            foreach (var (keys, action) in rows)
            {
                KeysGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var keyText = new TextBlock { Text = keys, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 24, 3) };
                var actionText = new TextBlock { Text = action, FontSize = 13, Foreground = secondary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
                Grid.SetRow(keyText, row);
                Grid.SetRow(actionText, row++);
                Grid.SetColumn(actionText, 1);
                KeysGrid.Children.Add(keyText);
                KeysGrid.Children.Add(actionText);
            }
        }
    }

    private void OnAbout(object sender, RoutedEventArgs e)
    {
        // Set by hand, as a plain Image would take the first, 16 px frame and blur it.
        AboutIcon.Source ??= BitmapDecoder
            .Create(new Uri("pack://application:,,,/ImageProjector;component/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(f => f.PixelWidth);
        AboutVersion.Text = $"Version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
        MainLayer.IsEnabled = false;
        AboutOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(() => AboutCloseButton.Focus(), DispatcherPriority.Input);
    }

    private void CloseOverlays()
    {
        AboutOverlay.Visibility = Visibility.Collapsed;
        KeysOverlay.Visibility = Visibility.Collapsed;
        MainLayer.IsEnabled = true;
        if (SelectedSlide is { } slide) FocusItem(slide); else TrayList.Focus();
    }

    private void OnCloseOverlay(object sender, RoutedEventArgs e) => CloseOverlays();
    private void OnOverlayClick(object sender, MouseButtonEventArgs e) => CloseOverlays();

    // A click on the card itself must not reach the overlay behind it.
    private void OnCardClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private async void OnCheckForUpdates(object sender, RoutedEventArgs e)
    {
        if (!Updater.IsAvailable)
        {
            MessageBox.Show(this, "Updates are only available in the installed app.", "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        AboutUpdateButton.IsEnabled = false;
        try
        {
            if (await Updater.DownloadLatestAsync() is not { } update)
            {
                MessageBox.Show(this, "You have the latest version.", "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (Updater.IsAnotherCopyRunning())
            {
                MessageBox.Show(this,
                    $"Version {update.Version} is ready. It installs when you close all open copies of the app.",
                    "Check for updates", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(this,
                $"Version {update.Version} is ready. Do you want to restart the app and install it now?\n\nIf you choose No, it installs when you close the app.",
                "Check for updates", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm == MessageBoxResult.Yes)
                Updater.CloseAndInstall(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Update failed: {ex.Message}", "Check for updates", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            AboutUpdateButton.IsEnabled = true;
        }
    }

    private void OnBuyMeACoffee(object sender, RoutedEventArgs e) => MapView.OpenInBrowser(BuyMeACoffeeUrl);

    private void OnCreditLink(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        MapView.OpenInBrowser(e.Uri.AbsoluteUri);
        e.Handled = true;
    }
}
