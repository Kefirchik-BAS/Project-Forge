using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly HashSet<Guid> _hiddenObjects = [];
    private readonly HashSet<Guid> _fixedObjects = [];

    /// <summary>Editor visibility and movement guards never change runtime components.</summary>
    private bool CanPick(Guid id) => !_hiddenObjects.Contains(id) && !_fixedObjects.Contains(id);

    /// <summary>Blocks destructive and positional edits atomically for a mixed selection.</summary>
    private bool ProtectedSelection()
    {
        if (!SelectedIds().Any(_fixedObjects.Contains)) return false;
        SetStatus(EditorLocalization.Get("ProtectedSelection"));
        return true;
    }

    /// <summary>Enable a step if a selected layer can cross an unselected neighbor.</summary>
    private void UpdateLayerButtons()
    {
        var items = _currentScene?.Entities ?? [];
        var ids = SelectedIds().ToHashSet();
        ObjectArrayMenu.IsEnabled = ids.Count > 0 && !ids.Overlaps(_fixedObjects) && !ids.Overlaps(_hiddenObjects);
        bool up = false, down = false;
        if (!ids.Overlaps(_fixedObjects))
            for (int i = 1; i < items.Length; i++)
            {
                var a = ids.Contains(items[i - 1].Id);
                var b = ids.Contains(items[i].Id);
                up |= a && !b;
                down |= b && !a;
            }
        RaiseLayer.IsEnabled = ToFront.IsEnabled = up;
        LowerLayer.IsEnabled = ToBack.IsEnabled = down;
        var hidden = items.Count(e => _hiddenObjects.Contains(e.Id));
        var locked = items.Count(e => _fixedObjects.Contains(e.Id));
        LayerState.Text = EditorLocalization.Format("LayerState", hidden, locked);
        LayerState.IsVisible = hidden + locked > 0;
        VisibilityButton.Content = EditorLocalization.Get(ids.Overlaps(_hiddenObjects) ? "RevealObjects" : "HideObjects");
        LockButton.Content = EditorLocalization.Get(ids.Overlaps(_fixedObjects) ? "UnlockObjects" : "LockObjects");
        VisibilityButton.IsEnabled = LockButton.IsEnabled = ids.Count > 0;
        if (_selectedEntityId is Guid id && _fixedObjects.Contains(id)) SetTransformInspectorEnabled(false);
    }

    /// <summary>Reorders selected blocks in one pass, retaining both sets' relative order.</summary>
    private void OnLayerClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || _dragEntityId.HasValue || ProtectedSelection()) return;
        var ids = SelectedIds().ToHashSet();
        if (ids.Count == 0) return;
        var items = _currentScene.Entities.ToArray();
        if (sender == ToFront || sender == ToBack)
            items = items.OrderBy(item => ids.Contains(item.Id) == (sender == ToFront)).ToArray();
        else
        {
            int step = sender == RaiseLayer ? 1 : -1;
            for (int i = step > 0 ? items.Length - 2 : 1; i >= 0 && i < items.Length && i + step < items.Length; i -= step)
                if (ids.Contains(items[i].Id) && !ids.Contains(items[i + step].Id))
                    (items[i], items[i + step]) = (items[i + step], items[i]);
        }
        if (items.SequenceEqual(_currentScene.Entities)) return;
        RememberScene();
        _currentScene = _currentScene with { Entities = items };
        RefreshHierarchy(preserveFilter: true, selectionIds: ids.ToArray());
        SceneHierarchyList.ScrollIntoView(items.Last(item => ids.Contains(item.Id)));
    }

    /// <summary>A mixed group is restored first so hidden or protected members remain recoverable.</summary>
    private void OnViewStateClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _marquee is not null) return;
        var ids = SelectedIds();
        if (sender == RevealAll) _hiddenObjects.Clear();
        else if (sender == UnlockAll) _fixedObjects.Clear();
        else
        {
            var set = sender == LockButton ? _fixedObjects : _hiddenObjects;
            if (set.Overlaps(ids)) set.ExceptWith(ids);
            else set.UnionWith(ids);
        }
        RefreshHierarchy(preserveFilter: true, selectionIds: ids);
    }

    /// <summary>Builds a fresh localized context menu, targeting the front visible marker or the current group.</summary>
    private ContextMenu? ShowLayerMenu(Point point, bool temporarySnap = false)
    {
        if (_currentScene is null) return null;
        var hitFrame = CreateHitTestFrame(_currentScene.Entities.Length);
        var hits = SceneSpritePresentation.DrawOrder(_currentScene.Entities, SceneDepthSort.Read(_currentScene)).Where(item =>
            !_hiddenObjects.Contains(item.Id) && IsPointInsideEntityMarker(item, point, hitFrame)).Reverse().ToArray();
        var hit = hits.FirstOrDefault();
        if (hit is not null && !IsSelected(hit.Id)) RefreshHierarchy(hit.Id);
        var menu = new ContextMenu();
        // Keep the existing object context menu untouched. Only an empty viewport location offers creation.
        if (hit is null && PrototypeHereMenu(menu, point, _snapAlways || temporarySnap) is { } createHere)
        {
            menu.Items.Add(createHere);
            if (PrototypeObstacleHereMenu(menu, point, _snapAlways || temporarySnap) is { } obstacleHere)
                menu.Items.Add(obstacleHere);
            if (PrototypeGoalHereMenu(menu, point, _snapAlways || temporarySnap) is { } goalHere)
                menu.Items.Add(goalHere);
            menu.Items.Add(new Separator());
        }
        if(hits.Length>1)menu.Items.Add(BuildOverlapMenu(hits));
        var selected = SelectedIds().Length > 0;
        // Bind to the same commands as the keyboard and main menu.
        void Add(string key, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = key == "FocusObjectsMenu" ? ShortcutLabel(key, _workspaceShortcuts.Bindings.FocusSelection) : EditorLocalization.Get(key), IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        if (selected)
        {
            Add("EditObjectLayers", OnEditObjectLayers, SelectedIds().Length == 1 && !SelectedIds().Any(_fixedObjects.Contains));
            Add("MaterialsTitle", () => OnMaterialsClick(this, new RoutedEventArgs()),
                SelectedIds().Length == 1 && !SelectedIds().Any(_fixedObjects.Contains));
            Add("SimilarSceneTitle", () => OnSceneSimilarSelectionClick(this, new RoutedEventArgs()), CanSelectSimilarSceneObjects());
            Add("MaterialSelectMatching", () => OnSelectMatchingMaterialClick(this, new RoutedEventArgs()), MatchingMaterialIds().Length > 0);
            if (SelectedIds().Length > 1)
            {
                Add("HierarchyGroupTitle", () => OnHierarchyGroupClick(this, new RoutedEventArgs()), HierarchyGroupMenu.IsEnabled);
                Add("GroupRenameTitle", () => OnGroupRenameClick(this, new RoutedEventArgs()), GroupRenameMenu.IsEnabled);
                Add("GroupTransformTitle", () => OnGroupTransformClick(this, new RoutedEventArgs()), GroupTransformMenu.IsEnabled);
                Add("GroupPivotTitle", () => OnGroupPivotClick(this, new RoutedEventArgs()), GroupPivotMenu.IsEnabled);
                Add("GroupAppearanceTitle", () => OnGroupAppearanceClick(this, new RoutedEventArgs()), GroupAppearanceMenu.IsEnabled);
                Add("GroupDrawOrderTitle",()=>OnGroupDrawOrderClick(this,new RoutedEventArgs()),GroupAppearanceMenu.IsEnabled);
                Add("GroupMaterialsTitle", () => OnGroupMaterialsClick(this, new RoutedEventArgs()), GroupMaterialsMenu.IsEnabled);
                Add("GroupAnimationTitle", () => OnGroupAnimationClick(this, new RoutedEventArgs()), GroupAnimationMenu.IsEnabled);
                Add("GroupColliderTitle", () => OnGroupColliderClick(this, new RoutedEventArgs()), GroupColliderMenu.IsEnabled);
                Add("GroupBindingTitle", () => OnGroupBindingClick(this, new RoutedEventArgs()), GroupBindingMenu.IsEnabled);
                Add("GroupParameterTitle", () => OnGroupParameterClick(this, new RoutedEventArgs()), GroupParameterMenu.IsEnabled);
                Add("GroupEffectTitle", () => OnGroupEffectClick(this, new RoutedEventArgs()), GroupEffectMenu.IsEnabled);
                Add("GroupColliderCopyTitle", () => OnGroupColliderCopyClick(this, new RoutedEventArgs()), GroupColliderCopyMenu.IsEnabled);
                Add("GroupPhysicsTitle", () => OnGroupPhysicsClick(this, new RoutedEventArgs()), GroupPhysicsMenu.IsEnabled);
                Add("GroupEnableTitle", () => OnGroupEnableClick(this, new RoutedEventArgs()), GroupEnableMenu.IsEnabled);
                Add("GroupDisableTitle", () => OnGroupDisableClick(this, new RoutedEventArgs()), GroupDisableMenu.IsEnabled);
            }
            Add("HierarchySelectParent", () => OnHierarchySelectParentClick(this, new RoutedEventArgs()), HierarchySelectParentButton.IsEnabled);
            Add("HierarchySelectChildren", () => OnHierarchySelectChildrenClick(this, new RoutedEventArgs()), HierarchySelectChildrenButton.IsEnabled);
            Add("HierarchySelectBranch", () => OnHierarchySelectBranchClick(this, new RoutedEventArgs()), HierarchySelectBranchButton.IsEnabled);
            Add("HierarchyTransformTitle", () => OnHierarchyTransformClick(this, new RoutedEventArgs()), HierarchyTransformButton.IsEnabled);
            Add("HierarchyParentTitle", () => OnChangeHierarchyParentClick(this, new RoutedEventArgs()), ChangeHierarchyParentButton.IsEnabled);
            Add("FocusObjectsMenu", FocusSelection);
            Add("MenuDuplicate", DuplicateSelection);
            Add("ObjectArrayTitle", () => OnObjectArrayClick(this, new RoutedEventArgs()), ObjectArrayMenu.IsEnabled);
            Add("CopyObjectsMenu", () => CopySelection(false));
            Add("CutObjectsMenu", () => CopySelection(true), !SelectedIds().Any(_fixedObjects.Contains));
        }
        if (hit is null && PasteHereMenu(menu, point, _snapAlways || temporarySnap) is { } pasteHere)
            menu.Items.Add(pasteHere);
        Add("PasteObjectsMenu", () => PasteSelection(false), _objectClipboard.Length > 0);
        if (selected)
        {
            menu.Items.Add(new Separator());
            Add("BringFront", () => OnLayerClick(ToFront, new RoutedEventArgs()), ToFront.IsEnabled);
            Add("SendBack", () => OnLayerClick(ToBack, new RoutedEventArgs()), ToBack.IsEnabled);
            Add(SelectedIds().Any(_hiddenObjects.Contains) ? "RevealObjects" : "HideObjects",
                () => OnViewStateClick(VisibilityButton, new RoutedEventArgs()));
            Add(SelectedIds().Any(_fixedObjects.Contains) ? "UnlockObjects" : "LockObjects",
                () => OnViewStateClick(LockButton, new RoutedEventArgs()));
            Add("ButtonDelete", () => OnDeleteObjectClick(this, new RoutedEventArgs()), !SelectedIds().Any(_fixedObjects.Contains));
        }
        menu.Items.Add(new Separator());
        Add("RevealAll", () => OnViewStateClick(RevealAll, new RoutedEventArgs()));
        Add("UnlockAll", () => OnViewStateClick(UnlockAll, new RoutedEventArgs()));
        menu.Open(SceneCanvas);
        return menu;
    }

    /// <summary>Pick by ID in front-to-back order. Locked objects remain inspectable and hidden ones stay excluded.</summary>
    private MenuItem BuildOverlapMenu(ForgeSceneEntity[] hits)
    {
        var scene=_currentScene;
        var picker=new MenuItem {Name="StudioOverlap",Header=EditorLocalization.Get("StudioUnderPointer")+" ("+hits.Length+")"};
        foreach(var entity in hits)
        {
            var id=entity.Id;
            var option=new MenuItem {Tag=id,Header=(IsSelected(id)?"✓  ":"")+entity.Name+"  ["+id.ToString("N")[..8]+"]"};
            ToolTip.SetTip(option,id.ToString("D"));
            option.Click+=(_,_)=>
            {
                if(scene is null||!ReferenceEquals(scene,_currentScene)||_hiddenObjects.Contains(id)||
                    _switching||_saving||_dragEntityId.HasValue)return;
                RefreshHierarchy(id);
                SceneCanvas.Focus();
            };
            picker.Items.Add(option);
        }
        return picker;
    }
}
