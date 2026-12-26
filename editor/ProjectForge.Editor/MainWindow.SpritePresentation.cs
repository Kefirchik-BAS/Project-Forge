using System.Globalization;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Shows the authored appearance independently of the object's true world pose.</summary>
    private void RefreshSpritePresentation(ForgeSceneEntity? entity)
    {
        RefreshMaterialInspector(entity);
        var authored = entity is null ? null : SceneSpritePresentation.Read(entity);
        var settings = authored ?? SceneSpritePresentation.Default;
        SpriteOpacityInput.Text = settings.OpacityPercent.ToString(CultureInfo.InvariantCulture);
        SpriteParallaxXInput.Text = settings.ParallaxXPercent.ToString(CultureInfo.InvariantCulture);
        SpriteParallaxYInput.Text = settings.ParallaxYPercent.ToString(CultureInfo.InvariantCulture);
        SpriteRenderLayerInput.Text = settings.RenderLayer.ToString(CultureInfo.InvariantCulture);
        SpriteSortOffsetInput.Text = settings.SortOffsetY.ToString(CultureInfo.InvariantCulture);
        SpriteBlendInput.SelectedIndex = settings.BlendMode;
        SpriteTintInput.Text = settings.TintRgb.ToString("X6", CultureInfo.InvariantCulture);
        SpriteMirrorXInput.IsChecked = settings.MirrorX;
        SpriteMirrorYInput.IsChecked = settings.MirrorY;
        DepthSortInput.IsChecked = SceneDepthSort.Read(_currentScene);
        DepthSortInput.IsEnabled = _currentScene is not null;
        SpriteBlendInput.IsEnabled = SpriteTintInput.IsEnabled = SpriteMirrorXInput.IsEnabled = SpriteMirrorYInput.IsEnabled = SpriteSortOffsetInput.IsEnabled = SpriteRenderLayerInput.IsEnabled = SpriteOpacityInput.IsEnabled = SpriteParallaxXInput.IsEnabled = SpriteParallaxYInput.IsEnabled =
            ApplySpritePresentation.IsEnabled = entity is not null;
        ResetSpritePresentation.IsEnabled = authored.HasValue;
    }

    /// <summary>Applies an appearance change as one undoable edit; reset removes only its component.</summary>
    private void OnSpritePresentationClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving || ProtectedSelection())
            return;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null || _groupSelection.Length > 1) return;
        var before = SceneSpritePresentation.Read(entity);
        var next = SceneSpritePresentation.Default;
        if (sender != ResetSpritePresentation)
        {
            if (!int.TryParse(SpriteOpacityInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int opacity) ||
                !int.TryParse(SpriteParallaxXInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(SpriteParallaxYInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) ||
                !int.TryParse(SpriteRenderLayerInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int layer) ||
                !int.TryParse(SpriteSortOffsetInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int offset) ||
                !SceneSpritePresentation.TryParseTint(SpriteTintInput.Text, out int tint) ||
                !(next = new(opacity, x, y, layer, offset, (SpriteMirrorXInput.IsChecked == true ? 1 : 0) | (SpriteMirrorYInput.IsChecked == true ? 2 : 0), tint, SpriteBlendInput.SelectedIndex)).IsValid)
            {
                SetStatus(EditorLocalization.Get("SpritePresentationInvalid"));
                return;
            }
        }
        if (next == SceneSpritePresentation.Default ? !before.HasValue : before == next) return;
        var updated = next.Write(entity);
        // Direct edits to shared appearance make the object independent.
        var previous = before ?? SceneSpritePresentation.Default;
        if (previous.TintRgb != next.TintRgb || previous.OpacityPercent != next.OpacityPercent || previous.BlendMode != next.BlendMode)
            updated = SceneMaterials.Detach(updated);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == entity.Id ? updated : item).ToArray() };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("SpritePresentationUpdated"));
    }
    /// <summary>Changes order for this scene as one reversible edit, without moving any objects.</summary>
    private void OnDepthSortClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving)
        {
            DepthSortInput.IsChecked = SceneDepthSort.Read(_currentScene);
            return;
        }
        bool enabled = DepthSortInput.IsChecked == true;
        if (enabled == SceneDepthSort.Read(scene)) return;
        RememberScene();
        _currentScene = SceneDepthSort.Write(scene, enabled);
        RenderScene();
        SetStatus(EditorLocalization.Get("DepthSortUpdated"));
    }
}
