using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    // Presentation only; cleared when opening a different scene/project.
    private readonly HashSet<Guid> _collapsedHierarchyParents = [];

    /// <summary>Reveal every selected UUID by opening only its ancestor chain, never unrelated folded siblings.</summary>
    private void RevealHierarchyAncestors(IReadOnlyDictionary<Guid, ForgeSceneEntity> byId, IReadOnlySet<Guid> selected)
    {
        foreach (Guid id in selected)
        {
            if (!byId.TryGetValue(id, out var entity)) continue;
            for (Guid? p = entity.ParentId; p.HasValue; p = byId[p.Value].ParentId)
                _collapsedHierarchyParents.Remove(p.Value);
        }
    }

    /// <summary>Enable folding controls in tree mode only; search temporarily ignores, but never changes, stored folds.</summary>
    private void RefreshHierarchyCollapseActions(bool tree, bool searching)
    {
        if (HierarchyCollapseActions is null || HierarchyCollapseAllButton is null || HierarchyExpandAllButton is null) return;
        HierarchyCollapseActions.IsVisible = tree && _hierarchyParentIds.Count > 0;
        HierarchyCollapseAllButton.IsEnabled = tree && !searching && _hierarchyParentIds.Count > _collapsedHierarchyParents.Count;
        HierarchyExpandAllButton.IsEnabled = tree && !searching && _collapsedHierarchyParents.Count > 0;
    }

    /// <summary>Ignore folding commands during scene switching, modal operations or search.</summary>
    private bool CanFoldHierarchy() => _currentScene is not null && HierarchyTreeToggle.IsChecked == true &&
        string.IsNullOrWhiteSpace(SceneHierarchySearch.Text) && !_saving && !_switching && !_confirming &&
        !_dragEntityId.HasValue && _marquee is null;

    /// <summary>Fold one branch; replace selected hidden descendants with its parent and preserve other selected UUIDs.</summary>
    private void ToggleHierarchyCollapse(Guid parent)
    {
        if (!CanFoldHierarchy() || !_hierarchyParentIds.Contains(parent)) return;
        var selected = SelectedIds().ToHashSet();
        if (!_collapsedHierarchyParents.Remove(parent))
        {
            _collapsedHierarchyParents.Add(parent);
            var branch = SceneHierarchy2D.Subtree(_currentScene!.Entities, parent).Select(entity => entity.Id).ToHashSet();
            if (selected.RemoveWhere(id => id != parent && branch.Contains(id)) > 0) selected.Add(parent);
        }
        RefreshHierarchy(preserveFilter: true, selectionIds: selected.ToArray());
    }

    /// <summary>Collapse all branches, moving any current descendant selection to its top-level parent.</summary>
    private void OnHierarchyCollapseAllClick(object? sender, RoutedEventArgs args)
    {
        if (!CanFoldHierarchy()) return;
        var selected = new HashSet<Guid>();
        foreach (var id in SelectedIds())
        {
            if (!_hierarchyParents.TryGetValue(id, out var entity)) continue;
            while (entity.ParentId is Guid p) entity = _hierarchyParents[p];
            selected.Add(entity.Id);
        }
        _collapsedHierarchyParents.UnionWith(_hierarchyParentIds);
        RefreshHierarchy(preserveFilter: true, selectionIds: selected.ToArray());
    }

    /// <summary>Clear all folds without changing the selected entities, visibility flags or document history.</summary>
    private void OnHierarchyExpandAllClick(object? sender, RoutedEventArgs args)
    {
        if (!CanFoldHierarchy()) return;
        _collapsedHierarchyParents.Clear();
        RefreshHierarchy(preserveFilter: true, selectionIds: SelectedIds());
    }
}
