using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Reviewed library result: the named pattern and exact source revisions from the displayed preview.</summary>
internal sealed record ReviewedTileStamp(TileStampPreset Preset, TileStampAssetRevision[] Assets);

/// <summary>Choose existing reusable patterns or explicitly append a copied rectangle; no map edits happen in this window.</summary>
internal sealed class TileStampLibraryWindow : Window
{
    private readonly string _directory;
    private readonly int _currentSize;
    private readonly TileStampPreset? _candidate;
    private readonly ProjectBitmapCache _cache;
    private TileStampSnapshot? _snapshot;
    private ReviewedTileStamp? _review;
    private readonly ListBox _list;
    private readonly TextBox _name;
    private readonly TextBlock _detail, _status;
    private readonly Button _save, _load;
    private readonly StampPreview _preview;

    internal TileStampLibraryWindow(string directory, int currentSize, TileStampPreset? candidate)
    {
        _directory = directory;
        _currentSize = currentSize;
        _candidate = candidate;
        _cache = new(directory, 128L * 1024 * 1024);
        Title = T("TileStampLibrary"); Width = 720; Height = 520; MinWidth = 540; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _list = new ListBox { Name = "TileStampLibraryList", MinWidth = 170 };
        _name = new TextBox { Name = "TileStampLibraryName", PlaceholderText = T("TileStampName"), MaxLength = TileStampStore.MaxName };
        _detail = new TextBlock { Name = "TileStampLibraryDetail", TextWrapping = TextWrapping.Wrap };
        _status = new TextBlock { Name = "TileStampLibraryStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
        _preview = new StampPreview(_cache.Get) { Name = "TileStampLibraryPreview", MinHeight = 180, MinWidth = 190 };
        _save = new Button { Name = "TileStampLibrarySave", Content = T("TileStampSave"), IsEnabled = false };
        _load = new Button { Name = "TileStampLibraryLoad", Content = T("TileStampLoad"), IsEnabled = false };
        _save.Click += (_, _) => Save();
        _load.Click += (_, _) => Load();
        _list.SelectionChanged += (_, _) => ReviewSelection();
        var cancel = new Button { Name = "TileStampLibraryCancel", Content = T("Cancel") };
        cancel.Click += (_, _) => Close(null);
        var main = new Grid { ColumnDefinitions = new("205,*"), ColumnSpacing = 10 };
        main.Children.Add(_list);
        var right = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        right.Children.Add(_detail);
        Grid.SetRow(_preview, 1); right.Children.Add(_preview);
        Grid.SetRow(_load, 2); right.Children.Add(_load);
        Grid.SetColumn(right, 1); main.Children.Add(right);
        var saveRow = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        saveRow.Children.Add(_name); Grid.SetColumn(_save, 1); saveRow.Children.Add(_save);
        var info = new TextBlock { Text = candidate is null ? T("TileStampNoCopy") :
            EditorLocalization.Format("TileStampSaveHint", candidate.Width, candidate.Height, candidate.Tiles.Length, candidate.CellSize)+
                (candidate.AllLayers?" "+T("TileStampAllLayers")+" · "+TileMapEditorWindow.CompositeLayerCounts(candidate.Tiles):""),
            TextWrapping = TextWrapping.Wrap };
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto,Auto,Auto,Auto"), RowSpacing = 8 };
        body.Children.Add(new TextBlock { Text = T("TileStampLibraryHint"), TextWrapping = TextWrapping.Wrap });
        Grid.SetRow(main, 1); body.Children.Add(main);
        Grid.SetRow(info, 2); body.Children.Add(info);
        Grid.SetRow(saveRow, 3); body.Children.Add(saveRow);
        Grid.SetRow(_status, 4); body.Children.Add(_status);
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow(cancel, 5); body.Children.Add(cancel);
        Content = body;
        Closed += (_, _) => _cache.Dispose();
        try { _snapshot = TileStampStore.Read(directory); RefreshList(null); }
        catch (Exception error) when (InputError(error)) { _status.Text = error.Message; }
        _save.IsEnabled = candidate is not null && _snapshot is { Presets.Count: < TileStampStore.Limit };
        _name.IsEnabled = _save.IsEnabled;
    }

    /// <summary>Refresh the ordinary list while retaining exact name selection.</summary>
    private void RefreshList(string? selected)
    {
        _list.ItemsSource = _snapshot?.Presets ?? [];
        _list.SelectedItem = _snapshot?.Presets.FirstOrDefault(p => p.Name == selected);
        if (_list.SelectedItem is null && _list.Items.Count > 0) _list.SelectedIndex = 0;
        ReviewSelection();
    }

    /// <summary>Decode only the selected bounded pattern and retain exact asset bytes for explicit load.</summary>
    private void ReviewSelection()
    {
        _review = null; _load.IsEnabled = false; _cache.Dispose(); _preview.Preset = null;
        _detail.Text = T("TileStampNoSelection"); _status.Text = "";
        if (_list.SelectedItem is not TileStampPreset preset) return;
        _detail.Text = EditorLocalization.Format("TileStampDetails", preset.Name, preset.Width, preset.Height,
            preset.Tiles.Length, preset.CellSize, preset.AllLayers?T("TileStampAllLayers"):T("TileMapVisualLayer" + preset.Layer),
            preset.Holes?T(preset.AllLayers?"TileStampAllHolesSaved":"TileStampHoles"):T("TileStampKeepHoles"))+
            (preset.AllLayers?"\n"+TileMapEditorWindow.CompositeLayerCounts(preset.Tiles):"");
        try
        {
            var assets = TileStampStore.ReviewAssets(_directory, preset);
            foreach (var asset in assets)
                if (_cache.Get(asset.Path) is not { } image || image.PixelSize != asset.Size)
                    throw new InvalidDataException(T("TileStampSourceInvalid") + " " + asset.Path);
            TileStampStore.ConfirmAssets(_directory, assets);
            _preview.Preset = preset;
            _review = new(preset, assets);
            if (preset.CellSize != _currentSize) _status.Text = EditorLocalization.Format("TileStampSizeMismatch", preset.CellSize, _currentSize);
            else _load.IsEnabled = true;
        }
        catch (Exception error) when (InputError(error)) { _status.Text = error.Message; }
    }

    /// <summary>Append a named copy only on explicit save, leaving existing presets and the map draft untouched.</summary>
    private void Save()
    {
        if (_candidate is not { } candidate || _snapshot is not { } snapshot) return;
        try
        {
            var name = _name.Text?.Trim() ?? "";
            if (name.Length == 0) { _status.Text = T("TileStampEnterName"); return; }
            var preset = candidate with { Name = name };
            var assets = TileStampStore.ReviewAssets(_directory, preset);
            using (var validation = new ProjectBitmapCache(_directory, 128L * 1024 * 1024))
                foreach (var asset in assets)
                    if (validation.Get(asset.Path) is not { } image || image.PixelSize != asset.Size)
                        throw new InvalidDataException(T("TileStampSourceInvalid") + " " + asset.Path);
            TileStampStore.ConfirmAssets(_directory, assets);
            _snapshot = TileStampStore.Append(_directory, snapshot, preset);
            _name.Text = ""; RefreshList(name);
            _save.IsEnabled = _snapshot.Presets.Count < TileStampStore.Limit; _name.IsEnabled = _save.IsEnabled;
            _status.Text = EditorLocalization.Format("TileStampSaved", name);
        }
        catch (Exception error) when (InputError(error)) { _status.Text = error.Message; }
    }

    /// <summary>Require the same reviewed catalog and image revisions; never change map cell size implicitly.</summary>
    private void Load()
    {
        if (_review is not { } review || _snapshot is not { } snapshot || !_load.IsEnabled ||
            !ReferenceEquals(_list.SelectedItem, review.Preset) || review.Preset.CellSize != _currentSize) return;
        try
        {
            if (TileStampStore.Read(_directory).Digest != snapshot.Digest) throw new InvalidDataException(T("TileStampCatalogChanged"));
            TileStampStore.ConfirmAssets(_directory, review.Assets);
            Close(review);
        }
        catch (Exception error) when (InputError(error)) { _status.Text = error.Message; _load.IsEnabled = false; }
    }

    private static bool InputError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    private static string T(string key) => EditorLocalization.Get(key);

    /// <summary>Draw the selected stamp's actual sprite crops and orientation over its complete rectangular footprint.</summary>
    private sealed class StampPreview(Func<string, Bitmap?> bitmap) : Control
    {
        private TileStampPreset? _preset;
        internal TileStampPreset? Preset { get => _preset; set { _preset = value; InvalidateVisual(); } }
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#171C25")), null, new Rect(Bounds.Size));
            if (_preset is not { } preset || Bounds.Width <= 4 || Bounds.Height <= 4) return;
            double size = Math.Min(64, Math.Min((Bounds.Width - 4) / preset.Width, (Bounds.Height - 4) / preset.Height));
            double x = (Bounds.Width - preset.Width * size) / 2, y = (Bounds.Height - preset.Height * size) / 2;
            var grid = new Pen(Brushes.DimGray, 1);
            var solid = new Pen(Brushes.Gold, 1.5);
            for (int row = 0; row < preset.Height; row++)
            for (int column = 0; column < preset.Width; column++)
                context.DrawRectangle(null, grid, new Rect(x + column * size, y + row * size, size, size));
            foreach (var tile in preset.Tiles.OrderBy(t=>t.Layer))
            {
                var cell = new Rect(x + tile.X * size, y + tile.Y * size, size, size);
                TileMapCanvas.DrawTile(context, bitmap(tile.AssetPath), cell, tile.Region, tile.Orientation);
            }
            // Foreground artwork must not hide a lower layer's solid marker.
            foreach (var cell in preset.Tiles.Where(t=>t.Solid).Select(t=>(t.X,t.Y)).Distinct())
                context.DrawRectangle(null,solid,new Rect(x+cell.X*size,y+cell.Y*size,size,size).Deflate(1));
        }
    }
}
