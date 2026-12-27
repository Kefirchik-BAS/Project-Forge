using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Capture the active editor scene for a cancellable background scan and offer exact active-object navigation.</summary>
    private async void OnProjectInspectClick(object? sender, RoutedEventArgs args) => await ShowProjectInspectionAsync();

    /// <summary>Navigate only to a still-current authoring snapshot. Selection and camera changes never save or alter scene data.</summary>
    private async Task ShowProjectInspectionAsync()
    {
        if (!CanUseResources() || _currentProject is not { } project) return;
        var active = _currentScene;
        var target = await new ProjectInspectionWindow(token => _projectService.InspectProjectAsync(project, active, token), allowGraphNavigation: !HasChanges,
                repairablePortals: active?.Entities.Where(entity => entity.Enabled && entity.PrefabInstance is null && !_fixedObjects.Contains(entity.Id))
                    .Select(entity => entity.Id).ToHashSet())
            .ShowDialog<ProjectInspectionTarget?>(this);
        if (target is null || active is null || !ReferenceEquals(project, _currentProject) ||
            !ReferenceEquals(active, _currentScene) || !CanUseResources() || target.SceneId != active.SceneId) return;
        if (target.Kind == ProjectInspectionTargetKind.Entity && active.Entities.Any(entity => entity.Id == target.ItemId))
        {
            RefreshHierarchy(target.ItemId);
            FocusSelection();
        }
        else if (target.Kind == ProjectInspectionTargetKind.PortalRepair)
            await PreviewPortalRepairAsync(project, active, target.ItemId);
        else if (target.Kind == ProjectInspectionTargetKind.HudImage && SceneHud.Read(active).Images.Any(image => image.Id == target.ItemId))
            await ShowHudEditorAsync(target.ItemId);
        else if (target.Kind == ProjectInspectionTargetKind.GraphNode && target.GraphDigest is { } digest)
            await ShowSceneGraphAsync(target.ItemId, digest);
    }
}
