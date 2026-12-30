using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private int _gridStep = 16;
    private bool _snapAlways;
    private bool _showGrid = true;
    private Border? _marquee;
    private Point _boxStart;
    private bool _extendBox;

    /// <summary>One grid origin and interval for all world-space editing tools.</summary>
    private double SnapWorld(double value) => Math.Round(value / _gridStep) * _gridStep;

    /// <summary>Keep the current step and both toggles visible in the menu.</summary>
    private void RefreshGridMenu()
    {
        StudioGridStep.Text = _gridStep.ToString();
        StudioGrid.Classes.Set("primary", _showGrid);
        StudioSnap.Classes.Set("primary", _snapAlways);
        ToolTip.SetTip(StudioGrid,EditorLocalization.Get("StudioGridHint"));
        ToolTip.SetTip(StudioSnap,EditorLocalization.Get(_snapAlways ? "ManualSnap" : "AlwaysSnap"));
        GridMenu.Header = EditorLocalization.Format("GridTitle", _gridStep);
        GridVisibility.Header = EditorLocalization.Get(_showGrid ? "HideLines" : "ShowLines");
        GridLock.Header = EditorLocalization.Get(_snapAlways ? "ManualSnap" : "AlwaysSnap");
    }

    /// <summary>Changes viewport preferences without modifying the project.</summary>
    private void OnGridOption(object? sender, RoutedEventArgs args)
    {
        if (sender == GridVisibility) _showGrid = !_showGrid;
        else if (sender == GridLock) _snapAlways = !_snapAlways;
        else if (sender is MenuItem { Tag: string value } && int.TryParse(value, out var step)
                 && step is 4 or 8 or 16 or 32 or 64)
        {
            if ((_stampMode || _brushMode) && step != _gridStep) CancelSpritePlacement();
            _gridStep = step;
        }
        RefreshGridMenu();
        RenderSceneGrid();
    }

    /// <summary>Reuse the main grid settings, including cancellation of an incompatible placement brush.</summary>
    private void OnStudioGrid(object? sender, RoutedEventArgs args)
    {
        var menu=new ContextMenu();
        var visibility=new MenuItem {Header=GridVisibility.Header};
        visibility.Click+=(_,_)=>OnGridOption(GridVisibility,args);
        menu.Items.Add(visibility);
        menu.Items.Add(new Separator());
        foreach(int size in new[]{4,8,16,32,64})
        {
            var step=new MenuItem {Tag=size.ToString(),Header=(size==_gridStep?"✓  ":"")+size+" × "+size};
            step.Click+=OnGridOption;
            menu.Items.Add(step);
        }
        menu.Open(StudioGrid);
    }

    /// <summary>Apply the same snapping preference as the main menu.</summary>
    private void OnStudioSnap(object? sender,RoutedEventArgs args)=>OnGridOption(GridLock,args);

    /// <summary>Change only the editor view, preserving the world point at the centre.</summary>
    private void OnStudioZoom(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is null||_dragEntityId.HasValue||_isPanning||_marquee is not null||
            _brushStroke is not null||_eraseOperation is not null)return;
        double requested=sender==StudioZoom?1:sender==StudioZoomIn?_cameraZoom*1.25:_cameraZoom/1.25;
        double next=Math.Clamp(requested,SceneTileMap.Read(_currentScene).Cells.Count>0?0.01:0.15,4);
        if(next==_cameraZoom)return;
        double ratio=next/_cameraZoom;
        _cameraOffset=new Point(_cameraOffset.X*ratio,_cameraOffset.Y*ratio);
        _cameraZoom=next;
        RenderScene();
    }

    /// <summary>Starts an overlay only, leaving the previous selection intact until release.</summary>
    private void StartBox(Point start, bool extend)
    {
        _boxStart = start;
        _extendBox = extend;
        _marquee = new Border
        {
            IsHitTestVisible = false, BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.Parse("#FF995A")),
            Background = new SolidColorBrush(Color.Parse("#28FF995A"))
        };
        UpdateBox(start);
    }

    /// <summary>Normalizes reversed drags in viewport coordinates.</summary>
    private Rect BoxBounds(Point end) => new(Math.Min(end.X, _boxStart.X), Math.Min(end.Y, _boxStart.Y),
        Math.Abs(end.X - _boxStart.X), Math.Abs(end.Y - _boxStart.Y));

    /// <summary>Reuses the overlay for every pointer sample.</summary>
    private void UpdateBox(Point end)
    {
        if (_marquee is null) return;
        var rect = BoxBounds(end);
        _marquee.Width = rect.Width;
        _marquee.Height = rect.Height;
        Canvas.SetLeft(_marquee, rect.X);
        Canvas.SetTop(_marquee, rect.Y);
        if (_marquee.Parent is null) SceneCanvas.Children.Add(_marquee);
    }

    /// <summary>Commits marker centers in the box. A null endpoint cancels without changing selection.</summary>
    private void FinishBox(Point? end)
    {
        if (_marquee is null) return;
        SceneCanvas.Children.Remove(_marquee);
        _marquee = null;
        var pointer = _captured;
        _captured = null;
        pointer?.Capture(null);
        if (end is not Point point || _currentScene is null) return;
        var ids = _extendBox ? SelectedIds().ToHashSet() : new HashSet<Guid>();
        var rect = BoxBounds(point);
        if (rect.Width >= 3 || rect.Height >= 3)
        {
            var matches = HierarchySearch2D.Create(_currentScene.Entities, SceneHierarchySearch.Text ?? "");
            foreach (var item in _currentScene.Entities)
                if (CanPick(item.Id) && matches(item) && rect.Contains(ScreenCenter(ForgeSceneTransform2D.Read(item))))
                    ids.Add(item.Id);
        }
        RefreshHierarchy(preserveFilter: true, selectionIds: ids.ToArray());
    }

    /// <summary>Moves the selection by one unit or one full interval without changing relative offsets.</summary>
    private bool NudgeSelection(Key key, bool grid)
    {
        if (_currentScene is null || _placementAsset is not null || _spritePickerMode || _isPanning || _dragEntityId.HasValue ||
            key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return false;
        var step = grid || _snapAlways ? _gridStep : 1;
        return MoveSelectedBy(key == Key.Left ? -step : key == Key.Right ? step : 0,
            key == Key.Up ? -step : key == Key.Down ? step : 0);
    }

    /// <summary>Snaps the first selected layer as an anchor without rounding individual offsets.</summary>
    private void OnSnapGroup(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _marquee is not null) return;
        var ids = SelectedIds().ToHashSet();
        var anchor = _currentScene.Entities.FirstOrDefault(e => ids.Contains(e.Id));
        if (anchor is null) return;
        var t = ForgeSceneTransform2D.Read(anchor);
        MoveSelectedBy(SnapWorld(t.PositionX) - t.PositionX, SnapWorld(t.PositionY) - t.PositionY);
    }

    /// <summary>Applies a common bounded translation as a single undo step.</summary>
    private bool MoveSelectedBy(double deltaX, double deltaY)
    {
        if (_currentScene is null) return false;
        var selection = SelectedIds();
        if (selection.Length == 0) return false;
        var ids = selection.ToHashSet();
        if (ProtectedSelection()) return true;
        var positions = _currentScene.Entities.Where(e => ids.Contains(e.Id))
            .ToDictionary(e => e.Id, e => ForgeSceneTransform2D.Read(e));
        if (positions.Count == 0) return false;
        var (dx, dy) = LimitGroupDelta(positions.Values.ToArray(), deltaX, deltaY);
        if (dx == 0 && dy == 0) return true;
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Select(e =>
            positions.TryGetValue(e.Id, out var t)
                ? ForgeSceneTransform2D.Write(e, GroupTranslation(t, dx, dy)) : e).ToArray() };
        RefreshHierarchyCore(null, preserveFilter: false, selectionIds: selection, committedTranslation: true);
        return true;
    }
}
