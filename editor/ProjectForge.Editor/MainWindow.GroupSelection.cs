namespace ProjectForge.Editor;

public partial class MainWindow
{
    private Guid[] _groupSelection = [];
    private const int GroupMembershipThreshold = 64;
    private Guid[]? _indexedGroupSelection;
    private HashSet<Guid>? _groupMembership;

    /// <summary>Replace the ordered, immutable group snapshot and release any index for the previous selection.</summary>
    private void ReplaceGroupSelection(Guid[] selection)
    {
        _groupSelection = selection;
        _indexedGroupSelection = null;
        _groupMembership = null;
    }

    /// <summary>Returns a fresh UUID snapshot; the single-object inspector has no active object for groups.</summary>
    private Guid[] SelectedIds() => _groupSelection.Length > 1 ? _groupSelection.ToArray() :
        _selectedEntityId is Guid id ? [id] : [];

    /// <summary>Tests membership without changing the order of scene layers.</summary>
    private bool IsSelected(Guid id)
    {
        if (_selectedEntityId == id) return true;
        var selection = _groupSelection;
        if (selection.Length < GroupMembershipThreshold) return selection.Contains(id);
        // Keep the ordered selection array authoritative for the inspector, hierarchy and undo.
        // Only repeated membership checks in a large unchanged selection use a bounded lookup.
        if (!ReferenceEquals(_indexedGroupSelection, selection))
        {
            _groupMembership = new HashSet<Guid>(selection);
            _indexedGroupSelection = selection;
        }
        return _groupMembership!.Contains(id);
    }

    /// <summary>Maintains a single editable inspector target or an explicit group-only state.</summary>
    private void ApplySelectedEntities(ForgeSceneEntity[] entities)
    {
        ReplaceGroupSelection(entities.Length > 1 ? entities.Select(e => e.Id).ToArray() : []);
        if (entities.Length == 1)
        {
            _selectedEntityId = entities[0].Id;
            UpdateSelectedEntityInspector(entities[0]);
        }
        else
        {
            ClearSelectedEntityInspector();
            if (_groupSelection.Length > 1)
                SelectedObjectIdText.Text = EditorLocalization.Format("SelectionGroup", _groupSelection.Length);
        }
        UpdateLayerButtons();
        RefreshInspectorHeader(entities);
        RefreshSimilarSceneSelectionMenu(entities);
        RefreshGroupEditActions();
        RefreshPrefabBatchActions();
        RefreshHierarchyParentAction();
        RefreshViewportSelectionActions(entities);
        UpdateSpriteAssignButton();
        _resourceDock?.UpdateAssignmentAvailability();
        _floatingResourceBrowser?.Browser.UpdateAssignmentAvailability();
        RememberSelectionNavigation(entities);
    }

    /// <summary>Toggles one viewport hit by UUID, retaining previous visible group members.</summary>
    private void ToggleSelection(Guid id)
    {
        var ids = SelectedIds().ToHashSet();
        if (!ids.Add(id)) ids.Remove(id);
        RefreshHierarchy(selectionIds: ids.ToArray());
    }

    /// <summary>Limits a common world-space delta for the entire group, preserving inter-object offsets.</summary>
    private static ForgeTransform2D GroupTranslation(ForgeTransform2D source, double dx, double dy) =>
        source with { PositionX = source.PositionX + dx, PositionY = source.PositionY + dy };

    /// <summary>Computes a shared translation within every selected object's valid authored bounds.</summary>
    private static (double X, double Y) LimitGroupDelta(ForgeTransform2D[] transforms, double dx, double dy) =>
        (Math.Clamp(dx, -10000 - transforms.Min(t => t.PositionX), 10000 - transforms.Max(t => t.PositionX)),
         Math.Clamp(dy, -10000 - transforms.Min(t => t.PositionY), 10000 - transforms.Max(t => t.PositionY)));
}
