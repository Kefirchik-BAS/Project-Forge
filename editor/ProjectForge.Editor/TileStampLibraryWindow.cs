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
    private readonly TextBox _name,_search,_renameName;
    private readonly ComboBox _filter,_previewLayer;
    private readonly TextBlock _count;
    private bool _refreshing;
    private readonly TextBlock _detail, _status;
    private readonly Button _save, _load,_rename,_remove;
    private readonly StampPreview _preview;

    internal TileStampLibraryWindow(string directory, int currentSize, TileStampPreset? candidate)
    {
        _directory = directory;
        _currentSize = currentSize;
        _candidate = candidate;
        _cache = new(directory, 128L * 1024 * 1024);
        Title = T("TileStampLibrary"); Width=900;Height=620;MinWidth=720;MinHeight=470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _list = new ListBox { Name = "TileStampLibraryList", MinWidth = 170 };
        _search=new TextBox{Name="TileStampLibrarySearch",PlaceholderText=T("TileStampLibrarySearch"),MaxLength=160};
        _filter=new ComboBox{Name="TileStampLibraryFilter",ItemsSource=new[]{T("TileStampLibraryAll"),T("TileStampLibraryCompatible"),
            T("TileStampLibrarySingle"),T("TileStampAllLayers")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        _previewLayer=new ComboBox{Name="TileStampLibraryLayer",ItemsSource=new[]{T("TileOverviewAll")}
            .Concat(Enumerable.Range(0,SceneTileMap.LayerCount).Select(i=>T("TileMapVisualLayer"+i))).ToArray(),
            SelectedIndex=0,IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Stretch};
        _count=new TextBlock{Name="TileStampLibraryCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        _name = new TextBox { Name = "TileStampLibraryName", PlaceholderText = T("TileStampName"), MaxLength = TileStampStore.MaxName };
        _detail = new TextBlock { Name = "TileStampLibraryDetail", TextWrapping = TextWrapping.Wrap };
        _status = new TextBlock { Name = "TileStampLibraryStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
        _preview = new StampPreview(_cache.Get) { Name = "TileStampLibraryPreview", MinHeight = 180, MinWidth = 190 };
        _renameName=new TextBox{Name="TileStampLibraryRenameName",MaxLength=TileStampStore.MaxName,IsEnabled=false,
            PlaceholderText=T("TileStampLibraryRenameName")};
        _rename=new Button{Name="TileStampLibraryRename",Content=T("TileStampLibraryRename"),IsEnabled=false};
        _remove=new Button{Name="TileStampLibraryRemove",Content=T("TileStampLibraryRemove"),IsEnabled=false};
        _rename.Click+=(_,_)=>Rename();_remove.Click+=async(_,_)=>await RemoveAsync();
        _save = new Button { Name = "TileStampLibrarySave", Content = T("TileStampSave"), IsEnabled = false };
        _load = new Button { Name = "TileStampLibraryLoad", Content = T("TileStampLoad"), IsEnabled = false };
        _save.Click += (_, _) => Save();
        _load.Click += (_, _) => Load();
        _list.SelectionChanged += (_, _) => {if(!_refreshing)ReviewSelection();};
        _search.TextChanged+=(_,_)=>{if(!_refreshing)RefreshList((_list.SelectedItem as TileStampPreset)?.Name);};
        _filter.SelectionChanged+=(_,_)=>{if(!_refreshing)RefreshList((_list.SelectedItem as TileStampPreset)?.Name);};
        _previewLayer.SelectionChanged+=(_,_)=>_preview.VisibleLayer=_previewLayer.SelectedIndex>0?_previewLayer.SelectedIndex-1:null;
        var cancel = new Button { Name = "TileStampLibraryCancel", Content = T("Cancel") };
        cancel.Click += (_, _) => Close(null);
        var main=new Grid{ColumnDefinitions=new("300,6,*"),ColumnSpacing=6};
        main.ColumnDefinitions[0].MinWidth=240;main.ColumnDefinitions[2].MinWidth=290;
        var left=new Grid{RowDefinitions=new("Auto,Auto,Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_filter,1);left.Children.Add(_filter);Grid.SetRow(_count,2);left.Children.Add(_count);
        Grid.SetRow(_list,3);left.Children.Add(_list);
        var management=new StackPanel{Spacing=5,Children={_renameName,
            new WrapPanel{Children={_rename,_remove}}}};
        _rename.Margin=_remove.Margin=new Thickness(3);
        Grid.SetRow(management,4);left.Children.Add(management);
        main.Children.Add(StudioDialog.Section(T("TileStampLibrary"),left));StudioDialog.Divider(main,1,0,"TileStampLibraryDivider");
        var right=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=6,Children={_detail}};
        Grid.SetRow(_previewLayer,1);right.Children.Add(_previewLayer);
        Grid.SetRow(_preview,2);right.Children.Add(_preview);
        Grid.SetRow(_load,3);_load.Classes.Add("primary");right.Children.Add(_load);
        var section=StudioDialog.Section(T("TileStampLibraryPreviewTitle"),right);Grid.SetColumn(section,2);main.Children.Add(section);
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
        var before=(_list.SelectedItem as TileStampPreset);
        var all=_snapshot?.Presets??[];
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var filtered=all.Where(p=>_filter.SelectedIndex switch{1=>p.CellSize==_currentSize,2=>!p.AllLayers,3=>p.AllLayers,_=>true})
            .Where(p=>words.All(word=>(p.Name+" "+p.Width+"×"+p.Height+" "+p.CellSize+" "+
                string.Join(" ",p.Tiles.Select(t=>t.AssetPath).Distinct(StringComparer.Ordinal))+" "+
                (p.AllLayers?T("TileStampAllLayers"):T("TileMapVisualLayer"+p.Layer))).Contains(word,StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        _refreshing=true;
        try
        {
            _list.ItemsSource=filtered;
            _list.SelectedItem=filtered.FirstOrDefault(p=>p.Name==selected)??filtered.FirstOrDefault();
        }
        finally{_refreshing=false;}
        _count.Text=EditorLocalization.Format("TileStampLibraryCount",filtered.Length,all.Count);
        if(!ReferenceEquals(before,_list.SelectedItem)||_review is null)ReviewSelection();
    }

    /// <summary>Decode only the selected bounded pattern and retain exact asset bytes for explicit load.</summary>
    private void ReviewSelection()
    {
        _review=null;_load.IsEnabled=false;_cache.Dispose();_preview.Preset=null;
        _previewLayer.IsEnabled=false;_previewLayer.SelectedIndex=0;_preview.VisibleLayer=null;
        _renameName.Text="";_renameName.IsEnabled=_rename.IsEnabled=_remove.IsEnabled=false;
        _detail.Text = T("TileStampNoSelection"); _status.Text = "";
        if(_list.SelectedItem is not TileStampPreset preset)return;
        _renameName.Text=preset.Name;_renameName.IsEnabled=_rename.IsEnabled=_remove.IsEnabled=_snapshot is not null;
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
            _preview.Preset=preset;_previewLayer.IsEnabled=preset.AllLayers;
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
            _name.Text="";_refreshing=true;
            try{_search.Text="";_filter.SelectedIndex=0;}finally{_refreshing=false;}
            RefreshList(name);
            _save.IsEnabled = _snapshot.Presets.Count < TileStampStore.Limit; _name.IsEnabled = _save.IsEnabled;
            _status.Text = EditorLocalization.Format("TileStampSaved", name);
        }
        catch (Exception error) when (InputError(error)) { _status.Text = error.Message; }
    }

    /// <summary>Rename only the exact existing catalog entry; permit management even if an image is unavailable.</summary>
    private void Rename()
    {
        if(_snapshot is not {} snapshot||_list.SelectedItem is not TileStampPreset preset)return;
        string name=_renameName.Text?.Trim()??"";
        try
        {
            if(name.Length==0){_status.Text=T("TileStampEnterName");return;}
            _snapshot=TileStampStore.Rename(_directory,snapshot,preset.Name,name);
            _refreshing=true;try{_search.Text="";_filter.SelectedIndex=0;}finally{_refreshing=false;}
            RefreshList(name);_status.Text=EditorLocalization.Format("TileStampLibraryRenamed",preset.Name,name);
        }
        catch(Exception error)when(InputError(error)){_status.Text=error.Message;}
    }

    /// <summary>Confirm the exact name before deleting only its catalog record, never the source assets or scene.</summary>
    private async Task RemoveAsync()
    {
        if(_snapshot is not {} snapshot||_list.SelectedItem is not TileStampPreset preset)return;
        var confirmation=new Window{Title=T("TileStampLibraryRemove"),Width=460,SizeToContent=SizeToContent.Height,
            CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var remove=new Button{Name="TileStampLibraryRemoveConfirm",Content=T("TileStampLibraryRemove")};
        var cancel=new Button{Name="TileStampLibraryRemoveCancel",Content=T("Cancel"),IsCancel=true};
        remove.Click+=(_,_)=>confirmation.Close(true);cancel.Click+=(_,_)=>confirmation.Close(false);
        confirmation.Content=new StackPanel{Margin=new Thickness(16),Spacing=12,Children={
            new TextBlock{Text=EditorLocalization.Format("TileStampLibraryRemoveQuestion",preset.Name),TextWrapping=TextWrapping.Wrap},
            new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,remove}}}};
        if(!await confirmation.ShowDialog<bool>(this)||!ReferenceEquals(snapshot,_snapshot)||!ReferenceEquals(preset,_list.SelectedItem))return;
        try
        {
            _snapshot=TileStampStore.Remove(_directory,snapshot,preset.Name);RefreshList(null);
            _save.IsEnabled=_candidate is not null&&_snapshot.Presets.Count<TileStampStore.Limit;_name.IsEnabled=_save.IsEnabled;
            _status.Text=EditorLocalization.Format("TileStampLibraryRemoved",preset.Name);
        }
        catch(Exception error)when(InputError(error)){_status.Text=error.Message;}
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
        private int? _visibleLayer;
        internal int? VisibleLayer{get=>_visibleLayer;set{_visibleLayer=value;InvalidateVisual();}}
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
            var visible=preset.Tiles.Where(t=>!_visibleLayer.HasValue||t.Layer==_visibleLayer.Value).ToArray();
            foreach(var tile in visible.OrderBy(t=>t.Layer))
            {
                var cell = new Rect(x + tile.X * size, y + tile.Y * size, size, size);
                TileMapCanvas.DrawTile(context, bitmap(tile.AssetPath), cell, tile.Region, tile.Orientation);
            }
            // Foreground artwork must not hide a lower layer's solid marker.
            foreach (var cell in visible.Where(t=>t.Solid).Select(t=>(t.X,t.Y)).Distinct())
                context.DrawRectangle(null,solid,new Rect(x+cell.X*size,y+cell.Y*size,size,size).Deflate(1));
        }
    }
}
