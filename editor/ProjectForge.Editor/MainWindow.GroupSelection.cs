namespace ProjectForge.Editor;

public partial class MainWindow
{
    private Guid[] _groupSelection = [];

    /// <summary>Returns a fresh UUID snapshot; the single-object inspector has no active object for groups.</summary>
    private Guid[] SelectedIds() => _groupSelection.Length > 1 ? _groupSelection.ToArray() :
        _selectedEntityId is Guid id ? [id] : [];

    /// <summary>Tests membership without changing the order of scene layers.</summary>
    private bool IsSelected(Guid id) => _selectedEntityId == id || _groupSelection.Contains(id);

    /// <summary>Maintains a single editable inspector target or an explicit group-only state.</summary>
    private void ApplySelectedEntities(ForgeSceneEntity[] entities)
    {
        _groupSelection = entities.Length > 1 ? entities.Select(e => e.Id).ToArray() : [];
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
        RefreshGroupEditActions();
        RefreshPrefabBatchActions();
        RefreshHierarchyParentAction();
        UpdateSpriteAssignButton();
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
