using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _stampMode;
    private bool _stampCollider;
    private (int X, int Y)? _stampStart;
    private const int StampLimit = GridBrushStroke.Limit;

    /// <summary>Arms an atomic two-corner grid fill using a project sprite.</summary>
    private void OnStampSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_spritePickerMode) CancelSpritePlacement();
        if (_placementAsset is not null)
        {
            var wasStamp = _stampMode;
            CancelSpritePlacement();
            if (wasStamp) { SetStatus(EditorLocalization.Get("SpritePlacementCancelled")); return; }
        }
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        _placementAsset = entry.AssetPath;
        _placementRegion = _assetRegion;
        _stampMode = true;
        _stampCollider = StampColliderInput.IsChecked == true;
        StampColliderInput.IsEnabled = false;
        SpritePlacementHint.IsVisible = true;
        SpritePlacementMessage.Text = EditorLocalization.Get("StampFirstCorner");
        StampSpriteButton.Content = EditorLocalization.Get("CancelSpritePlacement");
        SetStatus(EditorLocalization.Get("StampFirstCorner"));
    }

    /// <summary>Converts screen coordinates to a valid integer grid index, including scene boundaries.</summary>
    private (int X, int Y)? StampCell(Point point)
    {
        var world = PlacementTransform(point, false);
        if (world is null) return null;
        var limit = 10000 / _gridStep;
        return (Math.Clamp((int)Math.Round(world.Value.PositionX / _gridStep), -limit, limit),
            Math.Clamp((int)Math.Round(world.Value.PositionY / _gridStep), -limit, limit));
    }

    /// <summary>Normalizes reversed corners and counts inclusively without allocating objects.</summary>
    private static (int Left, int Top, int Right, int Bottom, long Count) StampExtent((int X, int Y) a, (int X, int Y) b)
    {
        var left = Math.Min(a.X, b.X); var right = Math.Max(a.X, b.X);
        var top = Math.Min(a.Y, b.Y); var bottom = Math.Max(a.Y, b.Y);
        return (left, top, right, bottom, (long)(right - left + 1) * (bottom - top + 1));
    }

    /// <summary>Draws a camera-correct bounded selection preview instead of allocating one ghost per cell.</summary>
    private void UpdateStampGhost(Point point)
    {
        if (StampCell(point) is not { } cell) return;
        var bounds = StampExtent(_stampStart ?? cell, cell);
        var start = ScreenCenter(new ForgeTransform2D((bounds.Left - 0.5) * _gridStep,
            (bounds.Top - 0.5) * _gridStep, 0, 1, 1));
        var end = ScreenCenter(new ForgeTransform2D((bounds.Right + 0.5) * _gridStep,
            (bounds.Bottom + 0.5) * _gridStep, 0, 1, 1));
        _ghost ??= new Border
        {
            IsHitTestVisible = false, BorderThickness = new Thickness(2),
            Child = new TextBlock { IsHitTestVisible = false, Foreground = Brushes.White,
                FontSize = 11, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }
        };
        var allowed = bounds.Count <= StampLimit;
        _ghost.BorderBrush = allowed ? Brushes.Orange : Brushes.Red;
        _ghost.Background = new SolidColorBrush(Color.Parse(allowed ? "#30FF995A" : "#40FF3333"));
        ((TextBlock)_ghost.Child!).Text = EditorLocalization.Format("StampCellCount", bounds.Count);
        _ghost.Width = end.X - start.X;
        _ghost.Height = end.Y - start.Y;
        Canvas.SetLeft(_ghost, start.X);
        Canvas.SetTop(_ghost, start.Y);
        if (_ghost.Parent is null) SceneCanvas.Children.Add(_ghost);
    }

    /// <summary>Commits the selected grid rectangle in one history entry, preserving proportion and existing objects.</summary>
    private bool TryStampSprite(Point point, string path)
    {
        if (_currentScene is null || StampCell(point) is not { } cell) return true;
        if (_stampStart is null)
        {
            _stampStart = cell;
            SpritePlacementMessage.Text = EditorLocalization.Get("StampSecondCorner");
            SetStatus(EditorLocalization.Get("StampSecondCorner"));
            UpdateStampGhost(point);
            return true;
        }
        var bounds = StampExtent(_stampStart.Value, cell);
        if (bounds.Count > StampLimit)
        {
            SetStatus(EditorLocalization.Get("StampLimit"));
            UpdateStampGhost(point);
            return true;
        }
        var cells = new List<(int X, int Y)>((int)bounds.Count);
        for (var y = bounds.Top; y <= bounds.Bottom; y++)
        for (var x = bounds.Left; x <= bounds.Right; x++)
            cells.Add((x, y));
        CommitGridCells(path, cells, _stampCollider, _placementRegion);
        return true;
    }

    /// <summary>Creates one atomic grid edit shared by rectangle and freehand tools.</summary>
    private bool CommitGridCells(string path, IReadOnlyList<(int X, int Y)> cells, bool collider, TileSourceRect? region = null)
    {
        if (_currentScene is null || cells.Count == 0 || cells.Count > StampLimit) return false;
        if (!IsUsableSpriteAsset(path) || SceneSpriteRegion.Pixels(GetSpriteBitmap(path), region) is not { } pixels)
        {
            CancelSpritePlacement();
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return false;
        }
        // Match the existing sprite geometry; uniform scale fits the largest dimension inside the grid cell.
        var geometry = GridSpriteGeometry.Fit(pixels.Width, pixels.Height,_gridStep);
        var scale = geometry.Scale;
        var occupied = _currentScene.Entities
            .Where(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == path && SceneSpriteRegion.Read(entity) == region)
            .Select(ForgeSceneTransform2D.Read)
            .Select(transform => (transform.PositionX, transform.PositionY)).ToHashSet();
        var created = new List<ForgeSceneEntity>(cells.Count);
        foreach (var (x, y) in cells)
        {
            var worldX = (double)x * _gridStep; var worldY = (double)y * _gridStep;
            if (!occupied.Add((worldX, worldY))) continue;
            var entity = WithLibrarySprite(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path, region);
            entity = ForgeSceneTransform2D.Write(entity, new ForgeTransform2D(worldX, worldY, 0, scale, scale));
            if (collider)
            {
                // Local dimensions use the image aspect ratio, before applying the uniform cell scale.
                entity = SceneBox2D.Write(entity, new SceneBox2D(geometry.Width, geometry.Height));
            }
            created.Add(entity);
        }
        // The native renderer has a 4096-command frame capacity; a large fill must not make a playable scene exceed it.
        if (created.Count > 0 && _currentScene.Entities.Length > 4096 - created.Count)
        {
            SetStatus(EditorLocalization.Get("StampSceneLimit"));
            return false;
        }
        CancelSpritePlacement();
        if (created.Count > 0)
        {
            RememberScene();
            _currentScene = _currentScene with { Entities = _currentScene.Entities.Concat(created).ToArray() };
            RefreshHierarchy(selectionIds: created.Select(entity => entity.Id).ToArray());
        }
        SetStatus(EditorLocalization.Format("StampDone", created.Count, cells.Count - created.Count));
        return true;
    }
}
