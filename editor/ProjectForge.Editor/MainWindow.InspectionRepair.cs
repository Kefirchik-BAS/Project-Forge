namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Revalidate the complete live catalog before preview and again before a single in-memory authoring edit.</summary>
    private async Task PreviewPortalRepairAsync(ForgeProjectManifest project, ForgeSceneManifest scene, Guid id)
    {
        bool ScopeMatches() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene)
            && CanUseResources() && !_fixedObjects.Contains(id);
        if (!ScopeMatches() || scene.Entities.FirstOrDefault(e => e.Id == id) is not { Enabled: true, PrefabInstance: null } entity ||
            SceneBox2D.Read(entity) is not { IsTrigger: true, TriggerAction: 7, TargetScene: Guid old } box)
        { SetStatus(EditorLocalization.Get("InspectRepairProtected")); return; }
        try
        {
            bool IsInvalid(ForgeSceneManifest[] catalog) => old == scene.SceneId || !catalog.Any(level => level.SceneId == old);
            var catalog = await _projectService.LoadSceneCatalogAsync(project, scene);
            if (!ScopeMatches() || !IsInvalid(catalog)) { SetStatus(EditorLocalization.Get("InspectRepairStale")); return; }
            var choices = catalog.Where(level => level.SceneId != scene.SceneId).Select(PortalRepairWindow.Destination.FromScene).ToArray();
            if (choices.Length == 0) { SetStatus(EditorLocalization.Get("PortalTargetMissing")); return; }
            var destination = await new PortalRepairWindow(entity, old, choices).ShowDialog<PortalRepairWindow.Destination?>(this);
            if (destination is null) return;
            catalog = await _projectService.LoadSceneCatalogAsync(project, scene);
            if (!ScopeMatches() || !IsInvalid(catalog) || destination.Id == scene.SceneId ||
                !choices.Contains(destination) || catalog.FirstOrDefault(level => level.SceneId == destination.Id) is not { } latest ||
                PortalRepairWindow.Destination.FromScene(latest) != destination)
            { SetStatus(EditorLocalization.Get("InspectRepairStale")); return; }
            var updated = SceneBox2D.Write(entity, box with { TargetScene = destination.Id });
            var entities = scene.Entities.Select(e => e.Id == id ? updated : e).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(id);
            SetStatus(EditorLocalization.Get("InspectRepairDone"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
        { SetStatus(EditorLocalization.Get("InspectRepairStale")); }
    }
}
