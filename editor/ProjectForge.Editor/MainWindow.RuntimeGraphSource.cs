namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Stop only the exact running preview after confirming the saved source and selected node.</summary>
    private async Task<bool> OpenRuntimeGraphNodeAsync(ForgeProjectManifest project, ForgeSceneManifest authored,
        ForgeSceneManifest level, EngineRuntimeService runtime, RuntimePreviewWindow preview, string digest, Guid node)
    {
        bool Current(bool switching = false) => ReferenceEquals(_currentProject, project) && ReferenceEquals(_currentScene, authored) &&
            ReferenceEquals(_runtimeService, runtime) && ReferenceEquals(_runtimePreview, preview) &&
            ReferenceEquals(_runtimeScene, level) && !HasChanges && !_saving && _switching == switching && !_confirming &&
            !_dragEntityId.HasValue && _hierarchyDrag is null;
        var recordedEvent = preview.DisplayedGraphEvent;
        if (!Current()) return false;
        try
        {
            var graphScene = authored with { SourceRevision = _savedSceneRevision };
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
            if (authored.SceneId == level.SceneId)
            {
                if (!await MatchesRuntimeGraphSourceAsync(project, graphScene, digest, node) || !Current()) return false;
                StopRuntime();
            }
            else
            {
                // Capture the exact runtime scene from the loaded catalog, not a current path/name guess.
                if (level.SourceRevision is null || string.IsNullOrEmpty(level.SceneFilePath)) return false;
                var target = new ProjectInspectionTarget(level.SceneId, node, level.Name, ProjectInspectionTargetKind.GraphNode,
                    digest, Path.GetFileName(level.SceneFilePath), level.SourceRevision, Active: false);
                async Task<ForgeSceneManifest> ReadDestination()
                {
                    var next = await ProjectService.ReadInspectedSceneAsync(project, target);
                    if (!await MatchesRuntimeGraphSourceAsync(project, next, digest, node))
                        throw new InvalidDataException(EditorLocalization.Get("InspectGraphSourceChanged"));
                    await ProjectService.VerifyGraphAuthoringSourcesAsync(project, next);
                    await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
                    return next;
                }
                // Refuse stale data quietly before switching. Recheck inside the normal scene
                // switch before it stops F5 or changes the editor's saved snapshot.
                _ = await ReadDestination();
                if (!Current()) return false;
                if (!await SwitchSceneAsync(async () =>
                {
                    var next = await ReadDestination();
                    if (!Current(switching: true))
                        throw new InvalidDataException(EditorLocalization.Get("InspectSceneSourceChanged"));
                    return next;
                }, requireClean: true)) return false;
            }
            await ShowSceneGraphAsync(node, digest, recordedEvent: recordedEvent);
            return true;
        }
        catch (Exception issue) when (issue is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or NotSupportedException)
        {
            // An external revision or unavailable graph must not close a live session.
            return false;
        }
    }

    /// <summary>Match the immutable graph source and exact node, never an approximate name or label.</summary>
    private static async Task<bool> MatchesRuntimeGraphSourceAsync(ForgeProjectManifest project, ForgeSceneManifest scene, string digest, Guid node)
    {
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        return source is not null && source.Digest == digest && source.Document.Nodes?.Count(item => item.Id == node) == 1;
    }
}
