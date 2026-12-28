using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _spritePickerMode;

    /// <summary>Arms an eyedropper that selects the displayed scene image and switches to its grid brush.</summary>
    private void OnPickSpriteClick(object? sender, RoutedEventArgs e)
    {
        var wasPicker = _spritePickerMode;
        CancelSpritePlacement();
        if (wasPicker) { SetStatus(EditorLocalization.Get("SpritePlacementCancelled")); return; }
        if (_currentScene is null || _currentProject is null || _dragEntityId.HasValue ||
            _switching || _confirming || _saving) return;
        _spritePickerMode = true;
        PickSpriteButton.Content = EditorLocalization.Get("CancelSpritePlacement");
        SpritePlacementHint.IsVisible = true;
        SpritePlacementMessage.Text = EditorLocalization.Get("PickSpriteHint");
        SetStatus(EditorLocalization.Get("PickSpriteHint"));
    }

    /// <summary>Samples the front visible marker using the same camera and rotation hit test as selection.</summary>
    private void PickSceneSprite(Point point)
    {
        if (!_spritePickerMode || _currentScene is null || _switching || _saving || _confirming) return;
        var hitFrame = CreateHitTestFrame(_currentScene.Entities.Length);
        var hit = SceneSpritePresentation.DrawOrder(_currentScene.Entities, SceneDepthSort.Read(_currentScene)).LastOrDefault(entity =>
            !_hiddenObjects.Contains(entity.Id) && IsPointInsideEntityMarker(entity, point, hitFrame));
        var path = hit is null ? null : SceneSpriteAnimation.EditorSprite(hit);
        if (path is null || !IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null)
        {
            SetStatus(EditorLocalization.Get("PickSpriteMissing"));
            return;
        }
        // Revealing a resource may clear a filename filter. Scene selection and history stay intact.
        CancelSpritePlacement();
        RefreshSpriteAssets(path);
        if (SpriteAssetsList.SelectedItem is not SpriteAssetEntry selected ||
            selected.AssetPath != path || _assetPreviewBitmap is null)
        {
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return;
        }
        var region = hit is null ? null : SceneSpriteRegion.Displayed(hit);
        if (region is { } crop && !crop.Fits(_assetPreviewBitmap.PixelSize))
        {
            SetStatus(EditorLocalization.Get("SpriteRegionInvalid"));
            return;
        }
        SetLibraryRegion(region);
        ArmBrush(path, StampColliderInput.IsChecked == true,region: region);
        SetStatus(EditorLocalization.Format("PickSpriteDone", Path.GetFileName(path)));
    }
}
