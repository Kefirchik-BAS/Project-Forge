using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _brushMode;
    private GridBrushStroke? _brushStroke;
    private IPointer? _brushPointer;
    private Canvas? _brushOverlay;

    /// <summary>Toggles the freehand grid brush using the selected project sprite.</summary>
    private void OnPaintSpriteClick(object? sender, RoutedEventArgs e)
    {
        var wasBrush = _brushMode && !_eraseMode;
        CancelSpritePlacement();
        if (wasBrush) { SetStatus(EditorLocalization.Get("SpritePlacementCancelled")); return; }
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        ArmBrush(entry.AssetPath, StampColliderInput.IsChecked == true,region: _assetRegion);
        SetStatus(EditorLocalization.Get("BrushHint"));
    }

    /// <summary>Restores the selected brush after each successful atomic edit.</summary>
    private void ArmBrush(string path, bool collider, bool erase = false, TileSourceRect? region = null)
    {
        _placementAsset = path;
        _placementRegion = region;
        _brushMode = true;
        _eraseMode = erase;
        _stampCollider = collider;
        StampShapeInput.IsEnabled = StampColliderInput.IsEnabled = false;
        (erase ? EraseSpriteButton : PaintSpriteButton).Content = EditorLocalization.Get("CancelSpritePlacement");
        SpritePlacementHint.IsVisible = true;
        SpritePlacementMessage.Text = EditorLocalization.Get(erase ? "EraseHint" : "BrushHint");
    }

    /// <summary>Starts a draft with no changes to the scene or history.</summary>
    private bool BeginBrushStroke(Point point)
    {
        if (!_brushMode || _brushStroke is not null || _eraseOperation is not null || _switching || _saving || _confirming ||
            StampCell(point) is not { } cell) return false;
        _brushStroke = new GridBrushStroke();
        _brushStroke.Extend(cell);
        UpdateBrushGhost(point);
        return true;
    }

    /// <summary>Connects pointer samples and refreshes the bounded overlay.</summary>
    private void ExtendBrushStroke(Point point)
    {
        if (_brushStroke is not { } stroke || StampCell(point) is not { } cell) return;
        stroke.Extend(cell);
        UpdateBrushGhost(point);
    }

    /// <summary>Applies an entire valid stroke in one undoable edit and keeps the brush armed.</summary>
    private async Task FinishBrushStrokeAsync(Point point)
    {
        if (_brushStroke is not { } stroke || _placementAsset is not string path) return;
        ExtendBrushStroke(point);
        var collider = _stampCollider;
        var region = _placementRegion;
        var scene = _currentScene;
        CancelBrushStroke();
        SpritePlacementMessage.Text = EditorLocalization.Get(_eraseMode ? "EraseHint" : "BrushHint");
        if (stroke.Exceeded)
        {
            SetStatus(EditorLocalization.Get("BrushLimit"));
            return;
        }
        if (_eraseMode)
        {
            await EraseGridCellsAsync(path, stroke.Cells);
            return;
        }
        if (CommitGridCells(path, stroke.Cells, collider, region) &&
            _currentScene?.SceneId == scene?.SceneId &&
            SpriteAssetsList.SelectedItem is SpriteAssetEntry selected && selected.AssetPath == path)
            ArmBrush(path, collider, region: region);
    }

    /// <summary>Discards a draft before releasing capture; capture-loss callbacks cannot commit it.</summary>
    private void CancelBrushStroke()
    {
        var pointer = _brushPointer;
        _brushPointer = null;
        _brushStroke = null;
        HideBrushGhost();
        if (pointer?.Captured == SceneCanvas) pointer.Capture(null);
    }

    /// <summary>Removes the noninteractive draft overlay without altering scene objects.</summary>
    private void HideBrushGhost()
    {
        if (_brushOverlay is null) return;
        SceneCanvas.Children.Remove(_brushOverlay);
        _brushOverlay = null;
    }

    /// <summary>Draws the hovered cell or entire unique stroke in camera-correct screen coordinates.</summary>
    private void UpdateBrushGhost(Point point)
    {
        if (StampCell(point) is not { } cell) return;
        _brushOverlay ??= new Canvas { IsHitTestVisible = false };
        _brushOverlay.Width = Math.Max(0, SceneCanvas.Bounds.Width);
        _brushOverlay.Height = Math.Max(0, SceneCanvas.Bounds.Height);
        _brushOverlay.Children.Clear();
        var exceeded = _brushStroke?.Exceeded == true;
        var fill = new SolidColorBrush(Color.Parse(exceeded ? "#40FF3333" : _eraseMode ? "#308AA9FF" : "#30FF995A"));
        var outline = exceeded ? Brushes.Red : _eraseMode ? Brushes.DodgerBlue : Brushes.Orange;
        IReadOnlyList<(int X, int Y)> cells = _brushStroke?.Cells ?? [cell];
        var size = _gridStep * _cameraZoom;
        foreach (var (x, y) in cells)
        {
            var center = ScreenCenter(new ForgeTransform2D((double)x * _gridStep, (double)y * _gridStep, 0, 1, 1));
            var marker = new Border
            {
                Width = size, Height = size, BorderThickness = new Thickness(1),
                BorderBrush = outline, Background = fill, IsHitTestVisible = false
            };
            Canvas.SetLeft(marker, center.X - size / 2);
            Canvas.SetTop(marker, center.Y - size / 2);
            _brushOverlay.Children.Add(marker);
        }
        if (_brushOverlay.Parent is null) SceneCanvas.Children.Add(_brushOverlay);
        if (_brushStroke is not null)
            SpritePlacementMessage.Text = exceeded ? EditorLocalization.Get("BrushLimit") :
                EditorLocalization.Format(_eraseMode ? "EraseProgress" : "BrushProgress", cells.Count);
    }
}
