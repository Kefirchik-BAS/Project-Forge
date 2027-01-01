using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Capture the active editor scene for a cancellable background scan and offer exact issue navigation.</summary>
    private async void OnProjectInspectClick(object? sender, RoutedEventArgs args) => await ShowProjectInspectionAsync();

    /// <summary>Navigate only from the still-current authoring snapshot; never save or discard a draft to change scenes.</summary>
    private async Task ShowProjectInspectionAsync()
    {
        if (!CanUseResources() || _currentProject is not { } project) return;
        var active = _currentScene;
        var target = await new ProjectInspectionWindow(token => _projectService.InspectProjectAsync(project, active, token),
            allowGraphNavigation: !HasChanges,
            repairablePortals: active?.Entities.Where(entity => entity.Enabled && entity.PrefabInstance is null && !_fixedObjects.Contains(entity.Id))
                .Select(entity => entity.Id).ToHashSet(), allowCrossSceneNavigation: !HasChanges)
            .ShowDialog<ProjectInspectionTarget?>(this);
        if (target is null || active is null) return;
        await NavigateInspectionTargetAsync(project,active,target);
    }

    /// <summary>Reuse the same exact scene/graph source checks for inspection and export diagnostics.</summary>
    private async Task NavigateInspectionTargetAsync(ForgeProjectManifest project,ForgeSceneManifest active,ProjectInspectionTarget target)
    {
        if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(active,_currentScene)||!CanUseResources())return;
        if (target.SceneId != active.SceneId)
        {
            // A navigation click is not a request to save or discard. Cross-scene actions stay
            // blocked until the author explicitly resolves dirty edits outside the inspection.
            if (HasChanges)
            {
                SetStatus(EditorLocalization.Get("InspectCrossSceneDirty"));
                return;
            }
            if (target.Active || target.Kind == ProjectInspectionTargetKind.PortalRepair ||
                target.SceneFile is null || target.SceneRevision is null) return;
            if (!await SwitchSceneAsync(async () =>
            {
                // Check the manifest and bounded exact parsed scene bytes before replacing editor state.
                var next = await ProjectService.ReadInspectedSceneAsync(project, target);
                if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene) || HasChanges)
                    throw new InvalidDataException(EditorLocalization.Get("InspectSceneSourceChanged"));
                // Reject a changed graph before even switching scenes. The graph editor also checks
                // the exact source again immediately before opening the diagnosed node.
                if (target.Kind == ProjectInspectionTargetKind.GraphNode)
                {
                    try
                    {
                        var graph = await ProjectService.ReadSceneGraphSourceAsync(project, next);
                        if (target.GraphDigest is null || graph is null || graph.Digest != target.GraphDigest ||
                            graph.Document.Nodes?.Count(node => node?.Id == target.ItemId) != 1)
                            throw new InvalidDataException("Graph digest or node identity changed.");
                    }
                    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or
                        UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException)
                    { throw new InvalidDataException(EditorLocalization.Get("InspectGraphSourceChanged"), error); }
                    try { await ProjectService.VerifyProjectRevisionAsync(project); }
                    catch (ForgeWriteConflictException error)
                    { throw new InvalidDataException(EditorLocalization.Get("InspectSceneSourceChanged"), error); }
                }
                if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene) || HasChanges ||
                    !MatchesInspectionItem(next, target))
                    throw new InvalidDataException(EditorLocalization.Get("InspectSceneSourceChanged"));
                return next;
            }, requireClean: true)) return;
        }
        else if (!target.Active) return;

        // Only a captured and still-valid target may affect editor selection or open the ordinary
        // authoring tools. Actual editing still requires the user's separate Apply/Save action.
        if (_currentScene is not { } current || current.SceneId != target.SceneId ||
            !ReferenceEquals(_currentProject, project) || !CanUseResources() || !MatchesInspectionItem(current, target)) return;
        if (target.Kind == ProjectInspectionTargetKind.Entity)
        {
            RefreshHierarchy(target.ItemId);
            FocusSelection();
        }
        else if (target.Kind == ProjectInspectionTargetKind.PortalRepair && ReferenceEquals(current, active))
            await PreviewPortalRepairAsync(project, current, target.ItemId);
        else if (target.Kind == ProjectInspectionTargetKind.HudImage)
            await ShowHudEditorAsync(target.ItemId);
        else if (target.Kind == ProjectInspectionTargetKind.Hud)
            await ShowHudEditorAsync();
        else if (target.Kind == ProjectInspectionTargetKind.GraphNode && target.GraphDigest is { } digest)
            await ShowSceneGraphAsync(target.ItemId, digest);
        // Scene-only fallbacks have already navigated to the exact owning scene.
    }

    /// <summary>Never confuse entity, HUD, scene or graph identities, even if they reuse the same UUID.</summary>
    private static bool MatchesInspectionItem(ForgeSceneManifest scene, ProjectInspectionTarget target) =>
        scene.SceneId == target.SceneId && (target.Kind switch
        {
            ProjectInspectionTargetKind.Entity or ProjectInspectionTargetKind.PortalRepair =>
                scene.Entities.Any(entity => entity.Id == target.ItemId),
            ProjectInspectionTargetKind.HudImage => SceneHud.Read(scene).Images.Any(image => image.Id == target.ItemId),
            ProjectInspectionTargetKind.Scene or ProjectInspectionTargetKind.Hud => scene.SceneId == target.ItemId,
            ProjectInspectionTargetKind.GraphNode => target.GraphDigest is not null,
            _ => false
        });
}
