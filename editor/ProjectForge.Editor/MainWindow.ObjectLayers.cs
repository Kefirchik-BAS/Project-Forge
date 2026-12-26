using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open the same object editor from the inspector.</summary>
    private void OnEditObjectLayersButton(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => OnEditObjectLayers();

    /// <summary>Apply a confirmed layer edit as one scene history entry.</summary>
    private async void OnEditObjectLayers()
    {
        if (_currentScene is not { } scene || _selectedEntityId is not Guid id || _fixedObjects.Contains(id) ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity) return;
        Bitmap? bitmap = ForgeSceneSprite2D.ReadAssetPath(entity) is string path ? GetSpriteBitmap(path) : null;
        var dialog = new ObjectLayerEditorWindow(entity, bitmap);
        var result = await dialog.ShowDialog<(ForgeSceneEntity Entity, SceneBox2D? Box)?>(this);
        if (result is not { } edit || !ReferenceEquals(scene, _currentScene)) return;
        var updated = SceneBox2D.Write(edit.Entity, edit.Box);
        if (ForgeSceneTransform2D.Read(updated) == ForgeSceneTransform2D.Read(entity) &&
            SceneBox2D.Read(updated) == SceneBox2D.Read(entity)) return;
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == id ? updated : e).ToArray() };
        RefreshHierarchy(id);
        SetStatus(EditorLocalization.Get("ShapeSaved"));
    }
}
