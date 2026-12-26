using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private FuncDataTemplate<ForgeSceneEntity>? _hierarchyTreeTemplate;
    private Dictionary<Guid, int> _hierarchyDepths = [];
    private Dictionary<Guid, ForgeSceneEntity> _hierarchyParents = [];

    /// <summary>Keep the original entity records and flat order unless the optional tree view is selected.</summary>
    private ForgeSceneEntity[] OrderedHierarchyEntities(ForgeSceneEntity[] entities)
    {
        if (HierarchyTreeToggle.IsChecked != true)
        {
            if (SceneHierarchyList.ItemTemplate is not null) SceneHierarchyList.ItemTemplate = null;
            return entities.Reverse().ToArray();
        }
        var rows = SceneHierarchy2D.TreeRows(entities);
        _hierarchyDepths = rows.ToDictionary(row => row.Entity.Id, row => row.Depth);
        _hierarchyParents = entities.ToDictionary(entity => entity.Id);
        // Recycled containers may temporarily have null content. Reuse the same template, with current depth data.
        _hierarchyTreeTemplate ??= new FuncDataTemplate<ForgeSceneEntity>((entity, _) =>
        {
            if (entity is null) return new TextBlock();
            int depth = _hierarchyDepths.GetValueOrDefault(entity.Id);
            var text = new TextBlock { Text = (depth > 0 ? "↳ " : "") + entity.ToString(),
                Margin = new Thickness(Math.Min(depth, 10) * 12, 0, 0, 0) };
            if (entity.ParentId is Guid parent && _hierarchyParents.TryGetValue(parent, out var owner))
                ToolTip.SetTip(text, EditorLocalization.Format("HierarchyParentTip", owner.Name, parent.ToString("D"), depth));
            return text;
        });
        if (!ReferenceEquals(SceneHierarchyList.ItemTemplate, _hierarchyTreeTemplate))
            SceneHierarchyList.ItemTemplate = _hierarchyTreeTemplate;
        return rows.Select(row => row.Entity).ToArray();
    }

    /// <summary>Tree view changes only presentation; keep the exact selection and filter.</summary>
    private void OnHierarchyTreeModeChanged(object? sender, RoutedEventArgs args)
    {
        if (SceneHierarchyList is not null && SceneHierarchySearch is not null)
            RefreshHierarchy(preserveFilter: true, selectionIds: SelectedIds());
    }

    /// <summary>Enable parent editing only for a nonempty unlocked selection.</summary>
    private void RefreshHierarchyParentAction()
    {
        if (ChangeHierarchyParentButton is null) return;
        var selected = SelectedIds();
        ChangeHierarchyParentButton.IsEnabled = _currentScene is not null && selected.Length > 0 && !selected.Any(_fixedObjects.Contains);
        RefreshHierarchyTransformAction();
        if (HierarchySelectBranchButton is not null)
            HierarchySelectBranchButton.IsEnabled = selected.Length == 1 && _currentScene is { } scene &&
                scene.Entities.Any(entity => entity.ParentId == selected[0]);
    }

    /// <summary>Select the complete branch (including hidden/locked records) without altering the scene.</summary>
    private bool SelectHierarchyBranch()
    {
        if (_currentScene is not { } scene || _saving || _switching || _confirming ||
            _dragEntityId.HasValue || _marquee is not null) return false;
        var selected = SelectedIds();
        if (selected.Length != 1 || !scene.Entities.Any(entity => entity.ParentId == selected[0])) return false;
        var branch = SceneHierarchy2D.Subtree(scene.Entities, selected[0]);
        // Refresh clears a query that excludes any selected UUID so the whole branch is visible in the list.
        RefreshHierarchy(selectionIds: branch.Select(entity => entity.Id).ToArray());
        SetStatus(EditorLocalization.Format("HierarchySelectBranchStatus", branch.Length));
        return true;
    }

    /// <summary>Route the panel, command palette and context menu to the same selection operation.</summary>
    private void OnHierarchySelectBranchClick(object? sender, RoutedEventArgs args) => SelectHierarchyBranch();

    /// <summary>Open a parent-change preview for the current selection.</summary>
    private async void OnChangeHierarchyParentClick(object? sender, RoutedEventArgs args) => await ChangeHierarchyParentAsync();

    /// <summary>Apply a confirmed parent change to selected roots in one scene edit, keeping world poses unchanged.</summary>
    private async Task<bool> ChangeHierarchyParentAsync()
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _saving || _switching ||
            _confirming || _dragEntityId.HasValue || _marquee is not null) return false;
        var selected = SelectedIds().ToHashSet();
        if (selected.Count == 0 || selected.Any(_fixedObjects.Contains)) return false;
        bool ScopeMatches() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            selected.SetEquals(SelectedIds()) && !selected.Any(_fixedObjects.Contains);
        _confirming = true;
        try
        {
            var roots = SceneHierarchy2D.MoveRoots(scene.Entities, selected).ToHashSet();
            var dialog = new HierarchyParentWindow(scene.Entities.Where(entity => roots.Contains(entity.Id)).ToArray(),
                SceneHierarchy2D.ParentChoices(scene.Entities, roots, _fixedObjects));
            var chosen = await dialog.ShowDialog<HierarchyParentChoice?>(this);
            if (chosen is null) return false;
            if (!ScopeMatches() || chosen.ParentId is Guid id && _fixedObjects.Contains(id))
            {
                SetStatus(EditorLocalization.Get("HierarchyParentStale")); return false;
            }
            var entities = SceneHierarchy2D.Reparent(scene.Entities, selected, chosen.ParentId, _fixedObjects);
            if (ReferenceEquals(entities, scene.Entities)) return true;
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(preserveFilter: true, selectionIds: selected.ToArray());
            SetStatus(EditorLocalization.Format("HierarchyParentChanged", roots.Count));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("HierarchyParentFailed"), error);
            return false;
        }
        finally { _confirming = false; RefreshHierarchyParentAction(); }
    }
}
