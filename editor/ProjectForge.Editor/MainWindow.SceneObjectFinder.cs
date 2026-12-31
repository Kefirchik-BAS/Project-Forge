using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>A search is navigation only, and must not interrupt a scene gesture, modal or resource drag.</summary>
    private bool CanFindSceneObject() => CanUseResources() && _currentScene is not null &&
        !_isPanning && _brushStroke is null && _eraseOperation is null && _dockPointer is null;

    /// <summary>Ctrl+F is reserved in the main workspace; do not steal it from text, menu or resource controls.</summary>
    private bool HandleSceneObjectFinderShortcut(KeyEventArgs args)
    {
        if (args.Key != Key.F || args.KeyModifiers != KeyModifiers.Control ||
            _resourceDock is { IsKeyboardFocusWithin: true } ||
            (args.Source is Control control && control.GetSelfAndVisualAncestors().Any(item => item is TextBox or ComboBox or Menu or MenuItem)) ||
            !CanFindSceneObject()) return false;
        OnSceneObjectFinderClick(this, new RoutedEventArgs());
        return true;
    }

    /// <summary>Resolve the chosen UUID in the same live draft before applying selection or framing.</summary>
    private async void OnSceneObjectFinderClick(object? sender, RoutedEventArgs args)
    {
        if (!CanFindSceneObject() || _currentProject is not { } project || _currentScene is not { } scene) return;
        SceneObjectChoice? choice;
        _confirming = true;
        try
        {
            choice = await new SceneObjectFinderWindow(scene, _hiddenObjects, _fixedObjects, _selectedEntityId, entity=>
            {
                var path=SceneSpriteAnimation.EditorSprite(entity);
                var bitmap=path is null?null:GetSpriteBitmap(path);
                var region=SceneSpriteRegion.Displayed(entity);
                return bitmap is not null&&SceneSpriteRegion.Pixels(bitmap,region).HasValue?SceneSpriteRegion.Image(bitmap,region):null;
            }).ShowDialog<SceneObjectChoice?>(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneObjectFindTitle"), error); return; }
        finally { _confirming = false; }
        if (choice is null) return;
        if (!CanFindSceneObject() || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
            !scene.Entities.Any(entity => entity.Id == choice.Id))
        {
            SetStatus(EditorLocalization.Get("SceneObjectFindStale"), warning: true);
            return;
        }
        RefreshHierarchy(choice.Id);
        if (ProjectHierarchyPanel.IsEffectivelyVisible && _leftRailMode is not (LeftRailMode.All or LeftRailMode.Hierarchy))
            SetLeftRailMode(LeftRailMode.Hierarchy);
        if (choice.Frame) FocusSelection();
        // Keep the hierarchy in sync if it is visible; never reopen a dock or unhide an object implicitly.
        Dispatcher.UIThread.Post(() =>
        {
            if (_selectedEntityId == choice.Id && ReferenceEquals(scene, _currentScene) &&
                ProjectHierarchyPanel.IsVisible && SceneHierarchyList.SelectedItem is ForgeSceneEntity selected)
                SceneHierarchyList.ScrollIntoView(selected);
        }, DispatcherPriority.Loaded);
        SetStatus(EditorLocalization.Get("SceneObjectFindDone"));
    }
}
