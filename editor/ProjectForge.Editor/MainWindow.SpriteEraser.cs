using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _eraseMode;
    private object? _eraseOperation;

    /// <summary>Arms an asset-specific grid eraser; ordinary object deletion remains separate.</summary>
    private void OnEraseSpriteClick(object? sender, RoutedEventArgs e)
    {
        var wasErase = _eraseMode;
        CancelSpritePlacement();
        if (wasErase) { SetStatus(EditorLocalization.Get("SpritePlacementCancelled")); return; }
        if (_currentScene is null || _currentProject is null || _dragEntityId.HasValue ||
            _switching || _confirming || _saving || SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        ArmBrush(entry.AssetPath, false, erase: true,region: _assetRegion);
        SetStatus(EditorLocalization.Get("EraseHint"));
    }

    /// <summary>Validates graph references before deleting one atomic, undoable set of fitted sprite objects.</summary>
    private async Task EraseGridCellsAsync(string path, IReadOnlyList<(int X, int Y)> cells)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || !_eraseMode ||
            cells.Count == 0 || cells.Count > StampLimit || _eraseOperation is not null) return;
        var region = _placementRegion;
        if (!IsUsableSpriteAsset(path) || SceneSpriteRegion.Pixels(GetSpriteBitmap(path), region) is not { } pixels)
        {
            CancelSpritePlacement();
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return;
        }

        var operation = new object();
        _eraseOperation = operation;
        var step = _gridStep;
        var geometry = GridSpriteGeometry.Fit(pixels.Width, pixels.Height,step);
        SpritePlacementMessage.Text = EditorLocalization.Get("EraseChecking");
        SetStatus(EditorLocalization.Get("EraseChecking"));
        try
        {
            // The graph is project-local, bounded and parsed without execution.
            var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (!ReferenceEquals(_eraseOperation, operation) || !ReferenceEquals(_currentScene, scene) ||
                !ReferenceEquals(_currentProject, project) || !_eraseMode || _switching || _saving || _confirming ||
                _gridStep != step || _placementAsset != path || _placementRegion != region) return;
            var protectedIds = source is null ? new HashSet<Guid>() : GridErasePolicy.GraphReferences(source.Bytes);
            protectedIds.UnionWith(_hiddenObjects);
            protectedIds.UnionWith(_fixedObjects);
            var ids = GridErasePolicy.Select(scene, path, step, geometry, cells, protectedIds, region);
            _eraseOperation = null;
            if (ids.Count > 0)
            {
                var selection = SelectedIds().Where(id => !ids.Contains(id)).ToArray();
                RememberScene();
                _currentScene = scene with { Entities = SceneDistanceJoint2D.Prune(scene.Entities.Where(entity => !ids.Contains(entity.Id)).ToArray()) };
                RefreshHierarchy(selectionIds: selection);
                if (SpriteAssetsList.SelectedItem is SpriteAssetEntry selected && selected.AssetPath == path)
                    ArmBrush(path, false, erase: true,region: region);
            }
            if (_eraseMode) SpritePlacementMessage.Text = EditorLocalization.Get("EraseHint");
            SetStatus(EditorLocalization.Format("EraseDone", ids.Count, cells.Count - ids.Count));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidDataException or System.Text.Json.JsonException)
        {
            if (!ReferenceEquals(_eraseOperation, operation)) return;
            Log(error.Message);
            SetStatus(EditorLocalization.Get("EraseFailed"));
            SpritePlacementMessage.Text = EditorLocalization.Get("EraseHint");
        }
        finally
        {
            if (ReferenceEquals(_eraseOperation, operation))
            {
                _eraseOperation = null;
                if (_eraseMode) SpritePlacementMessage.Text = EditorLocalization.Get("EraseHint");
            }
        }
    }
}
