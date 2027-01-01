using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Resolve exact project-local image and crop dimensions, checking the actual decoded sprite as well.</summary>
    private bool TryComponentSpriteBounds(ForgeSceneEntity? entity, out Size basis)
    {
        basis = default;
        return entity is not null && StaticSizeCandidate(entity, out string asset) &&
            TrySpriteSizeBasis(entity, asset, out var pixels, out basis) &&
            GetSpriteBitmap(asset)?.PixelSize == pixels && SpriteComponentBounds.Valid(basis);
    }

    private void RefreshSpriteLightFit(ForgeSceneEntity? entity)
    {
        if (LightFitSpriteButton is null || ShadowFitSpriteButton is null) return;
        bool visible = StaticSizeCandidate(entity, out _);
        bool enabled = visible && entity is not null && !_fixedObjects.Contains(entity.Id) &&
            !_hiddenObjects.Contains(entity.Id) && _groupSelection.Length <= 1;
        LightFitSpriteButton.IsVisible = ShadowFitSpriteButton.IsVisible = visible;
        LightFitSpriteButton.IsEnabled = ShadowFitSpriteButton.IsEnabled = enabled;
    }

    private void OnFitLightSpriteClick(object? sender, RoutedEventArgs args) => FitLightOrShadow(false);

    private void OnFitShadowSpriteClick(object? sender, RoutedEventArgs args) => FitLightOrShadow(true);

    /// <summary>Update one component and one Undo entry without applying unrelated uncommitted fields.</summary>
    private void FitLightOrShadow(bool shadow)
    {
        var control = shadow ? ShadowFitSpriteButton : LightFitSpriteButton;
        if (!control.IsEnabled || !control.IsEffectivelyVisible || !CanUseSceneSelectionSets() ||
            _bindingBusy || _importingSprites || _groupSelection.Length > 1 || ProtectedSelection() ||
            !TryInspectorTransformTarget(true, out var scene, out var entity, out var identity) ||
            _hiddenObjects.Contains(identity.Entity)) return;
        if (!TryComponentSpriteBounds(entity, out var basis))
        { SetStatus(EditorLocalization.Get("SpriteBoundsUnavailable"), warning: true); return; }
        try
        {
            ForgeSceneEntity changed;
            if (shadow)
            {
                var old = SceneShadow2D.Read(entity);
                var value = SpriteComponentBounds.Shadow(old ?? ShadowBox2D.Default, basis);
                if (old == value) return;
                changed = SceneShadow2D.Write(entity, value);
            }
            else
            {
                var old = SceneLighting2D.Read(entity);
                var value = SpriteComponentBounds.Light(old ?? PointLight2D.Default, basis, ForgeSceneTransform2D.Read(entity));
                if (old == value) return;
                changed = SceneLighting2D.Write(entity, value);
            }
            var entities = scene.Entities.Select(item => item.Id == entity.Id ? changed : item).ToArray();
            SceneLighting2D.Validate(entities);
            SceneShadow2D.Validate(entities);
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("LightUpdated"));
        }
        catch (InvalidDataException error) { SetStatus(error.Message, warning: true); }
    }
}
