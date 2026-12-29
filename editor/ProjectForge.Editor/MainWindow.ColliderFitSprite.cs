using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expose direct rectangle creation and geometry-only refit in the existing collider card.</summary>
    private void RefreshColliderFitSprite(ForgeSceneEntity? entity, SceneBox2D? shape, bool validPixels)
    {
        if (ColliderFitSpriteButton is null) return;
        ColliderFitSpriteButton.IsVisible = StaticSizeCandidate(entity, out _);
        ColliderFitSpriteButton.Content = EditorLocalization.Get(shape is null ? "ColliderFitCreate" : "ColliderFitResize");
        ColliderFitSpriteButton.IsEnabled = ColliderFitSpriteButton.IsVisible && entity is not null && validPixels &&
            shape?.Mask is null && !_fixedObjects.Contains(entity.Id) && !_hiddenObjects.Contains(entity.Id);
        ToolTip.SetTip(ColliderFitSpriteButton, EditorLocalization.Get(shape?.Mask is null ? "ColliderFitHelp" : "ColliderFitMask"));
    }

    /// <summary>One existing scene-history edit. Fit local geometry before the object's ordinary scale; never
    /// apply unsaved unrelated inspector fields, replace a mask, change a body/trigger, or prune a joint.</summary>
    private void OnFitColliderSpriteClick(object? sender, RoutedEventArgs args)
    {
        if (!ColliderFitSpriteButton.IsEnabled || !ColliderFitSpriteButton.IsEffectivelyVisible ||
            !CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            !TryInspectorTransformTarget(true, out var scene, out var entity, out var identity) ||
            _hiddenObjects.Contains(identity.Entity)) return;
        var before = SceneBox2D.Read(entity);
        if (!StaticSizeCandidate(entity, out var asset) || before?.Mask is not null ||
            !TrySpriteSizeBasis(entity, asset, out var pixels, out var basis) ||
            GetSpriteBitmap(asset)?.PixelSize != pixels || basis.Width < .1 || basis.Height < .1)
        { SetStatus(EditorLocalization.Get("ColliderFitUnavailable"), warning: true); return; }

        var next = (before ?? new SceneBox2D(basis.Width, basis.Height)) with
        { Width = basis.Width, Height = basis.Height, OffsetX = 0, OffsetY = 0 };
        if (before == next) { SetStatus(EditorLocalization.Get("InspectorTransformUnchanged")); return; }
        try
        {
            var changed = SceneBox2D.Write(entity, next);
            // Insist on the existing typed geometry writer's exact roundtrip and retain an existing component slot.
            if (SceneBox2D.Read(changed) != next)
                throw new InvalidDataException(EditorLocalization.Get("ColliderFitUnavailable"));
            if (before.HasValue)
            {
                var collider = changed.Components.Single(component => component.TypeId == SceneBox2D.TypeId);
                changed = entity with { Components = entity.Components.Select(component =>
                    component.TypeId == SceneBox2D.TypeId ? collider : component).ToArray() };
            }
            var entities = scene.Entities.Select(item => item.Id == entity.Id ? changed : item).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("ColliderFitDone"));
        }
        catch (InvalidDataException error) { SetStatus(error.Message, warning: true); }
    }
}
