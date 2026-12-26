using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Resolve a single selected parent and every descendant, including hidden and inactive records.</summary>
    private ForgeSceneEntity[] HierarchyTransformTargets()
    {
        var selected = SelectedIds();
        if (_currentScene is not { } scene || selected.Length != 1 || _fixedObjects.Contains(selected[0]) ||
            !scene.Entities.Any(entity => entity.ParentId == selected[0])) return [];
        var branch = SceneHierarchy2D.Subtree(scene.Entities, selected[0]);
        return branch.Any(entity => _fixedObjects.Contains(entity.Id)) ? [] : branch;
    }

    /// <summary>Expose explicit whole-branch editing only when every member can be edited.</summary>
    private void RefreshHierarchyTransformAction()
    {
        if (HierarchyTransformButton is not null)
            HierarchyTransformButton.IsEnabled = HierarchyTransformTargets().Length > 1;
    }

    /// <summary>Open a world-space transformation around the selected parent's origin.</summary>
    private async void OnHierarchyTransformClick(object? sender, RoutedEventArgs args) => await TransformHierarchyBranchAsync();

    /// <summary>Validate the whole branch before and after the dialog and commit world poses as one undoable edit.</summary>
    private async Task<bool> TransformHierarchyBranchAsync()
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _saving || _switching ||
            _confirming || _dragEntityId.HasValue || _marquee is not null) return false;
        var branch = HierarchyTransformTargets();
        if (branch.Length < 2) return false;
        Guid root = SelectedIds()[0];
        var ids = branch.Select(entity => entity.Id).ToHashSet();
        var targets = branch.Select(entity => new GroupTransformTarget(entity.Id, entity.Name, ForgeSceneTransform2D.Read(entity))).ToArray();
        var origin = targets.Single(target => target.Id == root).Pose;
        _confirming = true;
        try
        {
            var changes = await new GroupPivotWindow(targets, (origin.PositionX, origin.PositionY))
                .ShowDialog<Dictionary<Guid, ForgeTransform2D>?>(this);
            if (changes is null) return false;
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                !SelectedIds().SequenceEqual(new[] { root }) || !ids.SetEquals(HierarchyTransformTargets().Select(entity => entity.Id)) ||
                changes.Any(pair => !ids.Contains(pair.Key) || !InspectorTransformRules.IsValid(pair.Value)))
            {
                SetStatus(EditorLocalization.Get("GroupTransformStale")); return false;
            }
            if (changes.Count == 0) { SetStatus(EditorLocalization.Get("InspectorTransformUnchanged")); return true; }
            var modified = scene.Entities.Select(entity => changes.TryGetValue(entity.Id, out var pose) ?
                ForgeSceneTransform2D.Write(entity, pose) : entity).ToArray();
            ProjectService.ValidateLinkedPrefabScene(modified);
            RememberScene();
            _currentScene = scene with { Entities = modified };
            RefreshHierarchy(root, preserveFilter: true);
            SetStatus(EditorLocalization.Format("HierarchyTransformApplied", changes.Count));
            return true;
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("HierarchyTransformTitle"), error); return false; }
        finally { _confirming = false; RefreshHierarchyTransformAction(); }
    }
}
