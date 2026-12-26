using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Find unique immediate parents or children of all selected objects in stored order, independent of filters or locks.</summary>
    private Guid[] HierarchyRelativeIds(bool parents)
    {
        if (_currentScene is not { } scene) return [];
        var selected = SelectedIds().ToHashSet();
        if (selected.Count == 0) return [];
        if (parents)
        {
            var ids = scene.Entities.Where(e => selected.Contains(e.Id) && e.ParentId.HasValue)
                .Select(e => e.ParentId!.Value).ToHashSet();
            return scene.Entities.Where(e => ids.Contains(e.Id)).Select(e => e.Id).ToArray();
        }
        return scene.Entities.Where(e => e.ParentId is Guid p && selected.Contains(p)).Select(e => e.Id).ToArray();
    }

    /// <summary>Relative navigation is presentation only, including hidden or locked targets; no document edit.</summary>
    private void RefreshHierarchyRelativeSelectionActions()
    {
        if (HierarchySelectParentButton is null || HierarchySelectChildrenButton is null) return;
        HierarchySelectParentButton.IsEnabled = HierarchyRelativeIds(true).Length > 0;
        HierarchySelectChildrenButton.IsEnabled = HierarchyRelativeIds(false).Length > 0;
    }

    /// <summary>Replace selection with target relatives, clearing filters only if necessary and revealing folded ancestors.</summary>
    private bool SelectHierarchyRelatives(bool parents)
    {
        if (_currentScene is null || _saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null)
            return false;
        var ids = HierarchyRelativeIds(parents);
        if (ids.Length == 0) return false;
        RefreshHierarchy(selectionIds: ids);
        SetStatus(EditorLocalization.Format("HierarchySelectRelativeStatus", ids.Length));
        return true;
    }

    /// <summary>Navigate to the immediate parent set from panel, context menu or palette.</summary>
    private void OnHierarchySelectParentClick(object? sender, RoutedEventArgs args) => SelectHierarchyRelatives(true);

    /// <summary>Navigate to the immediate child set from panel, context menu or palette.</summary>
    private void OnHierarchySelectChildrenClick(object? sender, RoutedEventArgs args) => SelectHierarchyRelatives(false);
}
