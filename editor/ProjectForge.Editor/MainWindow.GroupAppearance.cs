using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Apply a validated partial appearance plan to the same group as a single undoable scene edit.</summary>
    private async void OnGroupAppearanceClick(object? sender,RoutedEventArgs args)
    {
        bool orderRequested=false;
        await EditGroupEntityPlanAsync((entities,project)=>new GroupAppearanceWindow(entities,
            directory:Path.GetDirectoryName(project.ProjectFilePath),requestDrawOrder:()=>orderRequested=true),
            "GroupAppearanceTitle","GroupAppearanceApplied");
        if(orderRequested)await EditGroupDrawOrderAsync();
    }

    /// <summary>Assign or detach an existing material for the selected group without editing its library.</summary>
    private async void OnGroupMaterialsClick(object? sender, RoutedEventArgs args) =>
        await EditGroupEntityPlanAsync((entities, project) => new GroupMaterialsWindow(entities, project.Materials), "GroupMaterialsTitle", "GroupMaterialsApplied");

    /// <summary>Edit filters and existing dynamic-body properties, never generating colliders for other objects.</summary>
    private async void OnGroupPhysicsClick(object? sender, RoutedEventArgs args) =>
        await EditGroupEntityPlanAsync((entities, _) => new GroupPhysicsWindow(entities), "GroupPhysicsTitle", "GroupPhysicsApplied");

    /// <summary>Commit a private entity plan only if the project, scene and complete group are unchanged.</summary>
    private async Task EditGroupEntityPlanAsync(Func<ForgeSceneEntity[], ForgeProjectManifest, Window> buildDialog, string titleKey, string appliedKey)
    {
        if (!TryGroupEditTargets(out var project, out var scene, out var selected)) return;
        var selectedIds = selected.Select(e => e.Id).ToHashSet();
        Dictionary<Guid, ForgeSceneEntity>? changes;
        _confirming = true;
        try { changes = await buildDialog(selected, project).ShowDialog<Dictionary<Guid, ForgeSceneEntity>?>(this); }
        catch (Exception error) { ReportError(EditorLocalization.Get(titleKey), error); return; }
        finally { _confirming = false; }
        if (changes is null) return;
        if (!TryGroupEditTargets(out var currentProject, out var currentScene, out var currentSelected) ||
            !ReferenceEquals(project, currentProject) || !ReferenceEquals(scene, currentScene) ||
            !selectedIds.SetEquals(currentSelected.Select(e => e.Id)) ||
            changes.Any(pair => !selectedIds.Contains(pair.Key) || pair.Value.Id != pair.Key))
        {
            SetStatus(EditorLocalization.Get("GroupTransformStale")); return;
        }
        if (changes.Count == 0) { SetStatus(EditorLocalization.Get("GroupEntityUnchanged")); return; }
        var modified = scene.Entities.Select(e => changes.TryGetValue(e.Id, out var next) ? next : e).ToArray();
        RememberScene();
        _currentScene = scene with { Entities = modified };
        RefreshHierarchy(selectionIds: selectedIds.ToArray());
        SetStatus(EditorLocalization.Format(appliedKey, changes.Count));
    }
}
