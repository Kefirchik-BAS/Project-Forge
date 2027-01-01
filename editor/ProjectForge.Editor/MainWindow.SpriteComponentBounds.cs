using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Only ordinary, locally owned sprites/animations have editable component geometry.</summary>
    private static bool ComponentBoundsCandidate(ForgeSceneEntity? entity)=>entity is not null&&entity.PrefabInstance is null&&
        ForgeSceneSprite2D.IsValidAssetPath(SceneSpriteAnimation.EditorSprite(entity));

    /// <summary>Resolve exact static dimensions or the centered envelope of the base sprite and every clip frame.
    /// Headers are examined only on the explicit fit command; no whole animation is decoded into the bitmap cache.</summary>
    private bool TryComponentSpriteBounds(ForgeSceneEntity? entity, out Size basis)
    {
        basis=default;
        if(!ComponentBoundsCandidate(entity)||entity is null)return false;
        if(SceneAnimationLibrary.Read(entity) is not {} library)
            return StaticSizeCandidate(entity,out string asset)&&TrySpriteSizeBasis(entity,asset,out var pixels,out basis)&&
                GetSpriteBitmap(asset)?.PixelSize==pixels&&SpriteComponentBounds.Valid(basis);
        var frames=SceneAnimationLibrary.AllVisualFrames(library).AsEnumerable();
        if(ForgeSceneSprite2D.ReadAssetPath(entity) is string baseAsset)
            frames=frames.Append(new SpriteFrameReference(baseAsset,SceneSpriteRegion.Read(entity)));
        string? displayed=SceneSpriteAnimation.EditorSprite(entity);
        PixelSize? Pixels(string asset)
        {
            if(!TrySpriteSourcePixels(asset,out var pixels))return null;
            // Keep the ordinary rendered frame checked against its real decoded image, without loading every other frame.
            if(asset==displayed&&GetSpriteBitmap(asset)?.PixelSize!=pixels)return null;
            return pixels;
        }
        return SpriteComponentBounds.TryEnvelope(frames,Pixels,out basis);
    }

    private void RefreshSpriteLightFit(ForgeSceneEntity? entity)
    {
        if (LightFitSpriteButton is null || ShadowFitSpriteButton is null) return;
        bool visible = ComponentBoundsCandidate(entity);
        bool animated=visible&&entity is not null&&SceneAnimationLibrary.Read(entity) is not null;
        LightFitSpriteButton.Content=ShadowFitSpriteButton.Content=EditorLocalization.Get(animated?"SpriteBoundsAnimationFit":"SpriteBoundsFit");
        Avalonia.Controls.ToolTip.SetTip(LightFitSpriteButton,EditorLocalization.Get(animated?"SpriteBoundsAnimationHelp":"SpriteBoundsLightHelp"));
        Avalonia.Controls.ToolTip.SetTip(ShadowFitSpriteButton,EditorLocalization.Get(animated?"SpriteBoundsAnimationHelp":"SpriteBoundsShadowHelp"));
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
