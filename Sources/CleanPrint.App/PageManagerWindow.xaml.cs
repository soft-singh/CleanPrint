using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CleanPrint.App.Services;
using CleanPrint.App.ViewModels;
using Microsoft.Win32;
using CleanPrint.Core.Models;

namespace CleanPrint.App;

/// <summary>
/// Page Manager (ver_0.24.0): the job's pages as thumbnails, to reorder (drag, or Move Earlier/Later), delete and add blank pages. Works on a list of tiles only; nothing on disk
/// changes until Apply, which hands <see cref="Slots"/> (PageArrangement, Core) to MainViewModel.ApplyPageArrangementAsync. Deleting asks once, at Apply.
/// </summary>
public partial class PageManagerWindow : Window
{
    private readonly IReadOnlyList<string> _pageFiles;
    private readonly ObservableCollection<PageTile> _tiles = new();
    private readonly Dictionary<int, BitmapSource?> _thumbnails = new();   // by ORIGINAL index; survives Reset
    private Point? _dragStart;
    private bool _closed;
    private readonly Func<int, BitmapSource, Task<BitmapSource?>>? _annotate;
    private PageTile? _dropMarked;

    /// <summary>The arrangement chosen (set when the dialog returns true): slot k = the original 0-based index that becomes page k+1, or PageArrangement.NewPage.</summary>
    public IReadOnlyList<int> Slots { get; private set; } = Array.Empty<int>();

    /// <summary>For the new pages that come from image files: slot -> the file (the other new pages are blank).</summary>
    public IReadOnlyDictionary<int, string> NewPageImages { get; private set; } = new Dictionary<int, string>();

    /// <param name="annotate">Draws what is on a page onto its plain thumbnail (original index, thumbnail -> the drawn copy, or null to keep the plain one). Optional.</param>
    public PageManagerWindow(IReadOnlyList<string> pageFiles, int currentIndex, string jobName,
        Func<int, BitmapSource, Task<BitmapSource?>>? annotate = null)
    {
        InitializeComponent();
        _pageFiles = pageFiles;
        _annotate = annotate;
        Title = string.IsNullOrEmpty(jobName) ? "Pages" : $"Pages — {jobName}";
        PageList.ItemsSource = _tiles;
        Reset();
        if (currentIndex >= 0 && currentIndex < _tiles.Count)
        {
            PageList.SelectedItem = _tiles[currentIndex];
            Loaded += (_, _) => PageList.ScrollIntoView(_tiles[currentIndex]);
        }
        Loaded += async (_, _) => await LoadThumbnailsAsync();
        Closed += (_, _) => _closed = true;
        UpdateState();
    }

    // ---- tiles ------------------------------------------------------------------------------------------------------------------------------------------------------

    private void Reset()
    {
        _tiles.Clear();
        for (int i = 0; i < _pageFiles.Count; i++)
            _tiles.Add(new PageTile(i) { Thumbnail = _thumbnails.GetValueOrDefault(i) });
        Renumber();
    }

    /// <summary>Gives every tile its position number, and says where it came from if that changed.</summary>
    private void Renumber()
    {
        for (int k = 0; k < _tiles.Count; k++)
        {
            var t = _tiles[k];
            t.Label = $"Page {k + 1}";
            t.Caption = t.ImagePath is { } image ? Path.GetFileName(image) : t.IsNew ? "new blank page" : t.OriginalIndex != k ? $"was page {t.OriginalIndex + 1}" : "";
        }
    }

    private async Task LoadThumbnailsAsync()
    {
        for (int i = 0; i < _pageFiles.Count; i++)
        {
            if (_closed) return; // Apply renames these files next: stop reading them
            if (_thumbnails.ContainsKey(i)) continue;
            string path = _pageFiles[i];
            BitmapSource? thumb = await Task.Run(() => LoadThumbnail(path));
            _thumbnails[i] = thumb;
            foreach (var tile in _tiles.Where(t => t.OriginalIndex == i)) tile.Thumbnail = thumb;
        }

        // Then, page by page, the drawings on top (all plain thumbnails first, so the window fills quickly; a page with nothing drawn keeps its plain one).
        if (_annotate is null) return;
        for (int i = 0; i < _pageFiles.Count; i++)
        {
            if (_closed) return;
            if (_thumbnails.GetValueOrDefault(i) is not { } plain) continue;
            var drawn = await _annotate(i, plain);
            if (drawn is null || _closed) continue;
            _thumbnails[i] = drawn;
            foreach (var tile in _tiles.Where(t => t.OriginalIndex == i)) tile.Thumbnail = drawn;
        }
    }

    /// <summary>A small copy of a page (decoded straight to about 240 px, so a big scan costs little), frozen so the UI thread can show it. Null if it can't be read.</summary>
    private static BitmapSource? LoadThumbnail(string path)
    {
        try
        {
            // FileShare.Delete: a thumbnail still being read when Apply runs must not stop the page file being renamed.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;   // read now, so the file isn't held open
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelHeight = 240;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private List<PageTile> SelectedInOrder() =>
        PageList.SelectedItems.Cast<PageTile>().OrderBy(t => _tiles.IndexOf(t)).ToList();

    private void Reselect(IEnumerable<PageTile> tiles)
    {
        PageList.SelectedItems.Clear();
        foreach (var t in tiles) PageList.SelectedItems.Add(t);
        if (PageList.SelectedItems.Count > 0) PageList.ScrollIntoView(PageList.SelectedItems[0]);
    }

    /// <summary>Moves the given tiles, as a block in their current order, so they start at position <paramref name="insertAt"/> of the list WITHOUT them.</summary>
    private void MoveTilesTo(List<PageTile> moving, int insertAt)
    {
        foreach (var t in moving) _tiles.Remove(t);
        insertAt = Math.Clamp(insertAt, 0, _tiles.Count);
        for (int i = 0; i < moving.Count; i++) _tiles.Insert(insertAt + i, moving[i]);
        Renumber();
        Reselect(moving);
        UpdateState();
    }

    private void UpdateState()
    {
        var selected = PageList.SelectedItems.Count;
        bool any = selected > 0;
        var sel = any ? SelectedInOrder() : new List<PageTile>();
        MoveEarlierButton.IsEnabled = any && _tiles.IndexOf(sel[0]) > 0;
        MoveLaterButton.IsEnabled = any && _tiles.IndexOf(sel[^1]) < _tiles.Count - 1;
        DeleteButton.IsEnabled = any && selected < _tiles.Count;
        ResetButton.IsEnabled = IsChanged;

        int deleted = DeletedOriginals().Count, added = _tiles.Count(t => t.IsNew);
        bool moved = _tiles.Where(t => !t.IsNew).Select(t => t.OriginalIndex).Zip(_tiles.Where(t => !t.IsNew).Select(t => t.OriginalIndex).Skip(1)).Any(p => p.First > p.Second);
        var parts = new List<string> { $"{_tiles.Count} page{(_tiles.Count == 1 ? "" : "s")}" };
        if (moved) parts.Add("reordered");
        if (deleted > 0) parts.Add($"{deleted} to delete");
        if (added > 0) parts.Add($"{added} to add");
        if (selected > 0) parts.Add($"{selected} selected");
        SummaryText.Text = IsChanged || selected > 0
            ? string.Join(" · ", parts) + (IsChanged ? " — Apply to save." : "")
            : "Drag pages to reorder them, or drop image files here to add them as pages.";
    }

    private bool IsChanged =>
        _tiles.Count != _pageFiles.Count || _tiles.Select((t, k) => t.OriginalIndex != k).Any(x => x);

    private List<int> DeletedOriginals()
    {
        var kept = new HashSet<int>(_tiles.Where(t => !t.IsNew).Select(t => t.OriginalIndex));
        return Enumerable.Range(0, _pageFiles.Count).Where(i => !kept.Contains(i)).ToList();
    }

    // ---- buttons and keys -----------------------------------------------------------------------------------------------------------------------------------------------

    private void PageList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateState();

    private void MoveEarlier_Click(object sender, RoutedEventArgs e) => MoveSelection(-1);
    private void MoveLater_Click(object sender, RoutedEventArgs e) => MoveSelection(+1);

    /// <summary>Moves the selected pages one place: they gather as a block where the first (earlier) or last (later) of them was, shifted by one.</summary>
    private void MoveSelection(int delta)
    {
        var sel = SelectedInOrder();
        if (sel.Count == 0) return;
        int first = _tiles.IndexOf(sel[0]);
        int last = _tiles.IndexOf(sel[^1]);
        if (delta < 0 && first == 0 || delta > 0 && last == _tiles.Count - 1) return;
        // Position in the list WITHOUT the moving tiles: the number of other tiles before the new start.
        int othersBefore = _tiles.Take(first).Count(t => !sel.Contains(t));
        int othersBeforeLast = _tiles.Take(last).Count(t => !sel.Contains(t));
        MoveTilesTo(sel, delta < 0 ? othersBefore - 1 : othersBeforeLast + 1);
    }

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelection();

    private void DeleteSelection()
    {
        var sel = SelectedInOrder();
        if (sel.Count == 0) return;
        if (sel.Count >= _tiles.Count)
        {
            MessageBox.Show(this, "A job needs at least one page, so not every page can be deleted.", "Pages", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        int next = _tiles.IndexOf(sel[0]);
        foreach (var t in sel) _tiles.Remove(t);
        Renumber();
        Reselect(new[] { _tiles[Math.Min(next, _tiles.Count - 1)] });
        UpdateState();
    }

    private void AddBlank_Click(object sender, RoutedEventArgs e)
    {
        var sel = SelectedInOrder();
        int at = sel.Count > 0 ? _tiles.IndexOf(sel[^1]) + 1 : _tiles.Count;

        // Shape of the white sheet shown: that of the page before it (as the real page will be).
        var neighbour = _tiles.Take(at).LastOrDefault(t => !t.IsNew) ?? _tiles.Skip(at).FirstOrDefault(t => !t.IsNew);
        var tile = new PageTile(PageArrangement.NewPage);
        if (neighbour?.Thumbnail is { } thumb && thumb.PixelHeight > 0)
        {
            double aspect = (double)thumb.PixelWidth / thumb.PixelHeight;
            tile.PlaceholderWidth = aspect >= 128.0 / 158 ? 128 : 158 * aspect;
            tile.PlaceholderHeight = aspect >= 128.0 / 158 ? 128 / aspect : 158;
        }
        _tiles.Insert(at, tile);
        Renumber();
        Reselect(new[] { tile });
        UpdateState();
    }

    private void InsertImages_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Insert Images as Pages",
            Filter = "Image files|" + string.Join(";", JobImageStore.PageImageExtensions.Select(x => "*" + x)) + "|All files|*.*",
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        var sel = SelectedInOrder();
        InsertImages(dialog.FileNames, sel.Count > 0 ? _tiles.IndexOf(sel[^1]) + 1 : _tiles.Count);
    }

    /// <summary>Adds image files as new pages at position <paramref name="at"/>, in the order given (Explorer's order for a drop, the dialog's for the button). Files that can't be read
    /// or are too big are left out and listed. The pages are only written at Apply.</summary>
    private void InsertImages(IReadOnlyList<string> files, int at)
    {
        var problems = new List<string>();
        var added = new List<PageTile>();
        foreach (var file in files)
        {
            if (JobImageStore.CheckPageImage(file) is { } problem) { problems.Add($"{Path.GetFileName(file)}: {problem}"); continue; }
            added.Add(new PageTile(PageArrangement.NewPage) { ImagePath = file });
        }
        at = Math.Clamp(at, 0, _tiles.Count);
        for (int i = 0; i < added.Count; i++) _tiles.Insert(at + i, added[i]);
        if (added.Count > 0)
        {
            Renumber();
            Reselect(added);
            UpdateState();
            foreach (var tile in added) _ = LoadImageThumbnailAsync(tile);
        }
        if (problems.Count > 0)
            MessageBox.Show(this, "These files were not added:\n\n" + string.Join("\n", problems), "Insert Images", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async Task LoadImageThumbnailAsync(PageTile tile)
    {
        string path = tile.ImagePath!;
        tile.Thumbnail = await Task.Run(() => JobImageStore.LoadUprightThumbnail(path, 240));
    }

    private static List<string> DroppedImageFiles(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) is string[] paths
            ? paths.Where(p => File.Exists(p) && JobImageStore.PageImageExtensions.Contains(Path.GetExtension(p).ToLowerInvariant())).ToList()
            : new List<string>();

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Reset();
        UpdateState();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (e.Key == Key.Delete) { DeleteSelection(); e.Handled = true; }
        else if (ctrl && e.Key == Key.Left) { MoveSelection(-1); e.Handled = true; }
        else if (ctrl && e.Key == Key.Right) { MoveSelection(+1); e.Handled = true; }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (!IsChanged)
        {
            DialogResult = false;
            return;
        }
        var deleted = DeletedOriginals();
        if (deleted.Count > 0)
        {
            string list = MainViewModel.PageListText(deleted.Select(i => i + 1));
            var answer = MessageBox.Show(this,
                $"Delete {(deleted.Count == 1 ? "page" : $"{deleted.Count} pages:")} {list}?\n\nThe deleted pages and everything drawn on them are removed from this job (the page files are deleted). This cannot be undone.",
                "Pages", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes) return;
        }
        Slots = _tiles.Select(t => t.OriginalIndex).ToList();
        NewPageImages = _tiles.Select((t, k) => (t, k)).Where(x => x.t.ImagePath is not null).ToDictionary(x => x.k, x => x.t.ImagePath!);
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    // ---- drag to reorder ------------------------------------------------------------------------------------------------------------------------------------------------

    private PageTile? _pendingSingleSelect;

    private void PageList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Only a press ON a tile can start a drag (not on the scroll bar or the empty space).
        var tile = TileAt(e.OriginalSource as DependencyObject);
        _dragStart = tile is not null ? e.GetPosition(PageList) : null;
        _pendingSingleSelect = null;

        // A plain press on a tile that is already part of a multi-selection must not collapse the selection to that tile (the ListBox would), or several pages could
        // never be dragged together. Keep it; if the button comes up without a drag, THEN select just that tile, as Explorer does.
        if (tile is not null && Keyboard.Modifiers == ModifierKeys.None && PageList.SelectedItems.Count > 1 && PageList.SelectedItems.Contains(tile))
        {
            _pendingSingleSelect = tile;
            PageList.Focus();
            e.Handled = true;
        }
    }

    private void PageList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_pendingSingleSelect is { } tile) Reselect(new[] { tile });
        _pendingSingleSelect = null;
        _dragStart = null;
    }

    private void PageList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
        var now = e.GetPosition(PageList);
        if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _dragStart = null;
        _pendingSingleSelect = null;
        // Dragging a tile that isn't selected drags just that tile (as in Explorer).
        if (TileAt(e.OriginalSource as DependencyObject) is { } under && !PageList.SelectedItems.Contains(under))
            Reselect(new[] { under });
        var moving = SelectedInOrder();
        if (moving.Count == 0) return;
        DragDrop.DoDragDrop(PageList, new DataObject(typeof(List<PageTile>), moving), DragDropEffects.Move);
        ClearDropMarker();
    }

    private void PageList_DragOver(object sender, DragEventArgs e)
    {
        bool tiles = e.Data.GetDataPresent(typeof(List<PageTile>));
        bool files = !tiles && DroppedImageFiles(e.Data).Count > 0;   // image files dragged in from Explorer
        if (!tiles && !files) { e.Effects = DragDropEffects.None; ClearDropMarker(); e.Handled = true; return; }
        e.Effects = tiles ? DragDropEffects.Move : DragDropEffects.Copy;
        var (tile, after) = DropTarget(e);
        ClearDropMarker();
        if (tile is not null)
        {
            if (after) tile.DropAfter = true; else tile.DropBefore = true;
            _dropMarked = tile;
        }
        AutoScroll(e);
        e.Handled = true;
    }

    private void PageList_DragLeave(object sender, DragEventArgs e) => ClearDropMarker();

    private void PageList_Drop(object sender, DragEventArgs e)
    {
        ClearDropMarker();
        if (!e.Data.GetDataPresent(typeof(List<PageTile>)))
        {
            var files = DroppedImageFiles(e.Data);
            if (files.Count == 0) return;
            var (onTile, afterIt) = DropTarget(e);
            InsertImages(files, onTile is null ? _tiles.Count : _tiles.IndexOf(onTile) + (afterIt ? 1 : 0));
            e.Handled = true;
            return;
        }
        if (e.Data.GetData(typeof(List<PageTile>)) is not List<PageTile> moving || moving.Count == 0) return;
        var (tile, after) = DropTarget(e);
        int target;
        if (tile is null) target = _tiles.Count(t => !moving.Contains(t));                       // on the empty space: to the end
        else
        {
            // Dropping onto one of the moving tiles themselves leaves them where they are.
            if (moving.Contains(tile)) return;
            target = _tiles.Take(_tiles.IndexOf(tile)).Count(t => !moving.Contains(t)) + (after ? 1 : 0);
        }
        MoveTilesTo(moving, target);
        e.Handled = true;
    }

    /// <summary>The tile under the pointer and whether the drop goes after it (pointer in its right half), else before it; (null, false) over empty space.</summary>
    private (PageTile? Tile, bool After) DropTarget(DragEventArgs e)
    {
        if (TileContainerAt(e.OriginalSource as DependencyObject) is not { } container || container.DataContext is not PageTile tile) return (null, false);
        bool after = e.GetPosition(container).X > container.ActualWidth / 2;
        return (tile, after);
    }

    private void ClearDropMarker()
    {
        if (_dropMarked is null) return;
        _dropMarked.DropBefore = _dropMarked.DropAfter = false;
        _dropMarked = null;
    }

    /// <summary>Scrolls the list while a drag is near its top or bottom edge, so a page can be dragged further than one screenful.</summary>
    private void AutoScroll(DragEventArgs e)
    {
        if (FindChild<ScrollViewer>(PageList) is not { } scroller) return;
        double y = e.GetPosition(PageList).Y;
        const double edge = 40, step = 18;
        if (y < edge) scroller.ScrollToVerticalOffset(scroller.VerticalOffset - step);
        else if (y > PageList.ActualHeight - edge) scroller.ScrollToVerticalOffset(scroller.VerticalOffset + step);
    }

    private static PageTile? TileAt(DependencyObject? source) => TileContainerAt(source)?.DataContext as PageTile;

    private static ListBoxItem? TileContainerAt(DependencyObject? source)
    {
        while (source is not null && source is not ListBoxItem)
            source = source is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        return source as ListBoxItem;
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (FindChild<T>(child) is { } deeper) return deeper;
        }
        return null;
    }
}

/// <summary>One page in the Page Manager: an existing page (its original index) or a new blank one (<see cref="PageArrangement.NewPage"/>).</summary>
public sealed class PageTile : INotifyPropertyChanged
{
    public PageTile(int originalIndex) => OriginalIndex = originalIndex;

    public int OriginalIndex { get; }
    public bool IsNew => OriginalIndex == PageArrangement.NewPage;

    private string _label = "";
    public string Label { get => _label; set => Set(ref _label, value); }

    private string _caption = "";
    public string Caption { get => _caption; set => Set(ref _caption, value); }

    private BitmapSource? _thumbnail;
    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set { if (Set(ref _thumbnail, value)) OnPropertyChanged(nameof(PlaceholderVisibility)); }
    }

    /// <summary>The white sheet shown for a new page, or while a thumbnail loads (A4 portrait shape unless set).</summary>
    public double PlaceholderWidth { get; set; } = 112;
    public double PlaceholderHeight { get; set; } = 158;
    /// <summary>For a new page made from an image file: that file (null for a blank new page or an existing page).</summary>
    public string? ImagePath { get; init; }

    public Visibility PlaceholderVisibility => _thumbnail is null || (IsNew && ImagePath is null) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NewLabelVisibility => IsNew && ImagePath is null ? Visibility.Visible : Visibility.Collapsed;   // "NEW" on a blank sheet only; an image page shows its picture

    private bool _dropBefore, _dropAfter;
    public bool DropBefore { get => _dropBefore; set { if (Set(ref _dropBefore, value)) OnPropertyChanged(nameof(DropBeforeVisibility)); } }
    public bool DropAfter { get => _dropAfter; set { if (Set(ref _dropAfter, value)) OnPropertyChanged(nameof(DropAfterVisibility)); } }
    public Visibility DropBeforeVisibility => _dropBefore ? Visibility.Visible : Visibility.Hidden;
    public Visibility DropAfterVisibility => _dropAfter ? Visibility.Visible : Visibility.Hidden;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
