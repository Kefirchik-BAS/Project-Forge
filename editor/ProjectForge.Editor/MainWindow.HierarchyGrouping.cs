using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Keep the command discoverable on a multi-selection; validate sibling/depth/branch locks on activation.</summary>
    private void RefreshHierarchyGroupingAction()
    {
        var selected = SelectedIds();
        bool available = _currentScene is not null && selected.Length >= 2 && !selected.Any(_fixedObjects.Contains);
        HierarchyGroupButton.IsVisible = selected.Length >= 2;
        HierarchyGroupButton.IsEnabled = HierarchyGroupMenu.IsEnabled = available;
    }

    /// <summary>Create one disabled organizational parent after the exact scene, selection and plan have been reviewed.</summary>
    private async void OnHierarchyGroupClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources() || _currentProject is not { } project || _currentScene is not { } scene ||
            _isPanning || _brushStroke is not null || _eraseOperation is not null || _dockPointer is not null) return;
        var selected = SelectedIds().ToHashSet();
        try
        {
            var plan = HierarchyGroupingPlan.Prepare(scene.Entities, selected, _fixedObjects, out var error);
            if (plan is null) { SetStatus(EditorLocalization.Get(error), warning: true); return; }
            string? name;
            _confirming = true;
            try { name = await new HierarchyGroupingWindow(plan).ShowDialog<string?>(this); }
            finally { _confirming = false; }
            if (name is null) return;
            if (!CanUseResources() || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                !selected.SetEquals(SelectedIds()))
            {
                SetStatus(EditorLocalization.Get("HierarchyParentStale"), warning: true); return;
            }
            // Revalidate branch locks and depth after the modal; never commit a stale reviewed plan.
            plan = HierarchyGroupingPlan.Prepare(scene.Entities, selected, _fixedObjects, out error);
            if (plan is null) { SetStatus(EditorLocalization.Get(error), warning: true); return; }
            var nameError = plan.NameError(name);
            if (nameError is not null) { SetStatus(EditorLocalization.Get(nameError), warning: true); return; }
            var groupId = Guid.NewGuid();
            var entities = plan.Apply(name, groupId);
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            // Open the existing tree view so the new parent and its immediate branches are visible.
            HierarchyTreeToggle.IsChecked = true;
            RefreshHierarchy(groupId);
            SetStatus(EditorLocalization.Format("HierarchyGroupDone", name, plan.Roots.Length));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("HierarchyGroupTitle"), error); }
        finally { RefreshHierarchyGroupingAction(); }
    }
}
