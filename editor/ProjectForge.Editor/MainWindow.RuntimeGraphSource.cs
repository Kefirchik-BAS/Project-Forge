namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Stop only the exact running preview after confirming the saved source and selected node.</summary>
    private async Task<bool> OpenRuntimeGraphNodeAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        EngineRuntimeService runtime, RuntimePreviewWindow preview, string digest, Guid node)
    {
        bool Current() => ReferenceEquals(_currentProject, project) && ReferenceEquals(_currentScene, scene) &&
            ReferenceEquals(_runtimeService, runtime) && ReferenceEquals(_runtimePreview, preview) &&
            _runtimeScene?.SceneId == scene.SceneId && !HasChanges && !_saving && !_switching && !_confirming &&
            !_dragEntityId.HasValue && _hierarchyDrag is null;
        if (!Current()) return false;
        try
        {
            var graphScene = scene with { SourceRevision = _savedSceneRevision };
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
            var source = await ProjectService.ReadSceneGraphSourceAsync(project, graphScene);
            if (!Current() || source is null || source.Digest != digest || source.Document.Nodes?.Count(item => item.Id == node) != 1)
                return false;
            StopRuntime();
            await ShowSceneGraphAsync(node, digest);
            return true;
        }
        catch (Exception issue) when (issue is IOException or InvalidOperationException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or NotSupportedException)
        {
            // An external revision or unavailable graph must not close a live session.
            return false;
        }
    }
}
