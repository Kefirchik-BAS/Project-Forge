using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Do not remove the declared endpoint while any saved graph node still refers to the same entity.</summary>
    private static async Task<bool> SceneUsesBridgeAsync(ForgeProjectManifest project, ForgeSceneManifest scene, Guid id)
    {
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        return source?.Document.Nodes.Any(node => node.NodeTypeId is GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.BehaviourIntEvent &&
            node.Properties.TryGetValue("entity_id", out var entity) && entity.ValueKind == System.Text.Json.JsonValueKind.String &&
            entity.TryGetGuid(out var target) && target == id) == true;
    }

    /// <summary>One undoable authoring opt-in; enabling does not inspect, compile, load, or execute user code.</summary>
    private async void OnToggleCSharpGraphBridgeClick(object? sender, RoutedEventArgs args)
    {
        if (_bindingBusy || _boundPreviewBusy || _runtimeService is not null || _currentProject is not { } project ||
            _currentScene is not { } scene || SelectedIds().Length != 1 || _selectedEntityId is not Guid id ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity || _fixedObjects.Contains(id) ||
            _dragEntityId.HasValue || _switching || _saving || _confirming ||
            !SceneCSharpBehaviour.Eligible(scene,entity) || SceneCSharpBehaviour.Read(entity) is not { } authored) return;
        _bindingBusy = true; _confirming = true;
        try
        {
            if (authored.GraphBridge && await SceneUsesBridgeAsync(project,scene,id))
            { SetStatus(EditorLocalization.Get("BoundGraphBridgeReferenced")); return; }
            if (!ReferenceEquals(project,_currentProject) || !ReferenceEquals(scene,_currentScene) ||
                _selectedEntityId != id || SelectedIds().Length != 1 || _fixedObjects.Contains(id) ||
                _dragEntityId.HasValue || _switching || _saving || _runtimeService is not null) return;
            var replacement = SceneCSharpBehaviour.Write(entity, authored with { GraphBridge = !authored.GraphBridge });
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == id ? replacement : e).ToArray() };
            RefreshHierarchy(id);
            SetStatus(EditorLocalization.Get("BoundGraphBridgeChanged"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or GraphDiagnosticException)
        { SetStatus(EditorLocalization.Get("BoundGraphBridgeReferenced")); }
        finally { _confirming = false; _bindingBusy = false; }
    }
}
