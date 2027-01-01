using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Require the same idle authoring boundary as other multi-object creation tools.</summary>
    private bool ObjectArrayInteractionIdle() => !_saving && !_switching && !_dragEntityId.HasValue &&
        _marquee is null && _brushStroke is null && _hierarchyDrag is null && !_isPanning &&
        _placementAsset is null && _prefabPlacement is null && !_spritePickerMode && _eraseOperation is null &&
        _dockPointer is null && _runtimeService is null && !_boundPreviewBusy && !_bindingBusy && !_importingSprites &&
        !OwnedWindows.Any(window => window.IsVisible && (window.IsDialog || window is GraphEditorWindow));

    /// <summary>Resolve an exact editable scene selection; array creation never operates during other authoring gestures.</summary>
    private bool TryObjectArraySelection(out ForgeProjectManifest project, out ForgeSceneManifest scene, out HashSet<Guid> ids)
    {
        project = null!; scene = null!; ids = SelectedIds().ToHashSet();
        if (_currentProject is not { } p || _currentScene is not { } s || ids.Count == 0 ||
            !ObjectArrayInteractionIdle() || _confirming || ProtectedSelection() || ids.Overlaps(_hiddenObjects)) return false;
        project = p; scene = s; return true;
    }

    /// <summary>Check the saved graph without executing it; reject changes to the exact scene/selection or graph before commit.</summary>
    private async void OnObjectArrayClick(object? sender, RoutedEventArgs args)
    {
        if (!TryObjectArraySelection(out var project, out var scene, out var ids))
        { SetStatus(EditorLocalization.Get("ObjectArrayStale")); return; }
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            ids.SetEquals(SelectedIds()) && !ids.Overlaps(_fixedObjects) && !ids.Overlaps(_hiddenObjects) &&
            ObjectArrayInteractionIdle();
        _confirming = true;
        try
        {
            var graph = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (!ScopeValid()) { SetStatus(EditorLocalization.Get("ObjectArrayStale"), warning: true); return; }
            var referenced = graph is null ? new HashSet<Guid>() : GridErasePolicy.GraphReferences(graph.Bytes);
            var sourceError = ObjectArrayPlan.CheckSources(scene, ids, referenced);
            var request = await new ObjectArrayWindow(scene, ids, sourceError).ShowDialog<ObjectArrayRequest?>(this);
            if (request is null) return;
            var currentGraph = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (!ScopeValid() || graph?.Digest != currentGraph?.Digest)
            { SetStatus(EditorLocalization.Get("ObjectArrayStale"), warning: true); return; }
            var review = ObjectArrayPlan.Review(scene, ids, request, sourceError);
            if (!review.CanApply) { SetStatus(EditorLocalization.Get(review.Error ?? "ObjectArrayStale")); return; }
            var copies = ObjectArrayPlan.Create(review);
            var entities = scene.Entities.Concat(copies).ToArray();
            SceneDistanceJoint2D.ValidateScene(entities);
            SceneLighting2D.Validate(entities);
            SceneShadow2D.Validate(entities);
            SceneParticleEmitter.ValidateScene(entities);
            _ = SceneHierarchy2D.Validate(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(selectionIds: copies.Select(copy => copy.Id).ToArray());
            var message=EditorLocalization.Format("ObjectArrayDone",copies.Length);
            if(review.Rows.Any(row=>EncounterCopyPolicy.HasOutput(row.Source)))message+=" "+EditorLocalization.Get("EncounterCopyOutputCleared");
            SetStatus(message);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("ObjectArrayTitle"), error); }
        finally { _confirming = false; }
    }
}
