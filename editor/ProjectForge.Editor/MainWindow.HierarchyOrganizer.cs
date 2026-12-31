using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private FuncDataTemplate<ForgeSceneEntity>? _hierarchyTreeTemplate;
    private FuncDataTemplate<ForgeSceneEntity>? _studioLayerTemplate;
    private Guid? _studioLayerPlayer;
    private Dictionary<Guid, int> _hierarchyDepths = [];
    private Dictionary<Guid, ForgeSceneEntity> _hierarchyParents = [];
    private HashSet<Guid> _hierarchyParentIds = [];
    private HashSet<Guid> _renderedCollapsedParents = [];
    private bool _renderedHierarchySearch;
    private Guid? _renderedHierarchyPlayer;
    private const int HierarchyProjectionCacheMinRows = 128;
    private ForgeSceneEntity[]? _hierarchyProjectionSource;
    private ForgeSceneEntity[] _hierarchyProjectionRecords = [];
    private SceneHierarchyRow[] _hierarchyProjectionRows = [];

    /// <summary>Stable role icon from authored component IDs and the exact scene player/branch identity.
    /// No loading sprites, reading masks, interpreting object names or changing scene data is needed.</summary>
    internal static (string Glyph,string Color,string Label) HierarchyStudioRole(ForgeSceneEntity entity,Guid? player,bool branch)
    {
        if(entity.Id==player)return ("◉","#FFC678","PlayerHeading");
        if(entity.PrefabInstance is not null)return ("◇","#C6AEF3","LinkedPrefabHeading");
        int role=0;
        foreach(var component in entity.Components)
        {
            // Higher priority roles keep their distinctive symbol when a sprite/collider is also attached.
            role=Math.Max(role,component.TypeId switch
            {
                SceneLighting2D.TypeId=>7,SceneParticleEmitter.TypeId=>6,SceneShadow2D.TypeId=>5,
                SceneSpriteAnimation.TypeId=>4,SceneBox2D.TypeId=>3,"forge.sprite2d"=>2,_=>0
            });
        }
        return role switch
        {
            7=>("☀","#FFC678","SimilarSceneLight"),
            6=>("✦","#8DEBDD","SimilarSceneParticles"),
            5=>("◩","#A7B7CE","ShadowHeading"),
            4=>("▸","#B5C9FE","SimilarSceneAnimation"),
            3=>("▣","#9FC8E9","SimilarSceneCollider"),
            2=>("◫","#B1DECF","SimilarSceneSprite"),
            _ when branch=>("▤","#AEBED2","HierarchyGroupDefaultName"),
            _=>("▫","#9AABBE","HierarchyNewObject")
        };
    }

    /// <summary>Reuse only the exact immutable records in the exact stored order, rejecting even an in-place array edit.</summary>
    private bool MatchesHierarchyProjection(ForgeSceneEntity[] entities)
    {
        if (!ReferenceEquals(_hierarchyProjectionSource, entities) || _hierarchyProjectionRecords.Length != entities.Length) return false;
        for (int i = 0; i < entities.Length; i++)
            if (!ReferenceEquals(entities[i], _hierarchyProjectionRecords[i])) return false;
        return true;
    }

    /// <summary>Release the extra projection references when leaving tree presentation or resetting the workspace template.</summary>
    private void ClearHierarchyProjection()
    {
        _hierarchyProjectionSource = null;
        _hierarchyProjectionRecords = [];
        _hierarchyProjectionRows = [];
    }

    /// <summary>Keep flat layer order or display the tree, revealing requested UUIDs and ignoring folds during search.</summary>
    private ForgeSceneEntity[] OrderedHierarchyEntities(ForgeSceneEntity[] entities, string query, IReadOnlySet<Guid> requested)
    {
        // Keep the command rows stable when only the selection or search changes.
        bool tree = HierarchyTreeToggle.IsChecked == true;
        if (!tree)
        {
            ClearHierarchyProjection();
            HierarchyBranchActions.IsVisible = entities.Any(entity => entity.ParentId.HasValue);
            // Layer order needs no tree projection. Build glyphs only for realized rows.
            Guid? layerPlayer = ScenePlayer.Read(_currentScene).Id;
            if (_studioLayerTemplate is null || _studioLayerPlayer != layerPlayer)
            {
                _studioLayerPlayer = layerPlayer;
                _studioLayerTemplate = new FuncDataTemplate<ForgeSceneEntity>((item, _) =>
                {
                    if (item is null) return new TextBlock();
                    var role = HierarchyStudioRole(item, layerPlayer, false);
                    var row = new Grid { ColumnDefinitions = new("19,*") };
                    var icon = new TextBlock { Name="StudioLayerRole", Text=role.Glyph, Tag=item.Id,
                        Foreground=Brush.Parse(role.Color), VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center };
                    var title = new TextBlock { Text=item.ToString(), TextTrimming=TextTrimming.CharacterEllipsis,
                        VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center };
                    Grid.SetColumn(title, 1);
                    row.Children.Add(icon);
                    row.Children.Add(title);
                    ToolTip.SetTip(row, item.Name + "\n" + EditorLocalization.Get(role.Label));
                    return row;
                });
            }
            if (!ReferenceEquals(SceneHierarchyList.ItemTemplate, _studioLayerTemplate))
                SceneHierarchyList.ItemTemplate = _studioLayerTemplate;
            RefreshHierarchyCollapseActions(false, false);
            return entities.Reverse().ToArray();
        }
        // Template reset accompanies language/workspace changes; do not retain the old projection across it.
        if (_hierarchyTreeTemplate is null) ClearHierarchyProjection();
        // Small-scene full UI timing did not show a reliable win; retain its original rebuild path.
        bool reuseProjection = entities.Length >= HierarchyProjectionCacheMinRows;
        bool treeChanged = false;
        if (!reuseProjection || !MatchesHierarchyProjection(entities))
        {
            var rows = SceneHierarchy2D.TreeRows(entities);
            var depths = rows.ToDictionary(row => row.Entity.Id, row => row.Depth);
            var byId = entities.ToDictionary(entity => entity.Id);
            var parentIds = entities.Where(entity => entity.ParentId.HasValue).Select(entity => entity.ParentId!.Value).ToHashSet();
            treeChanged = !_hierarchyParentIds.SetEquals(parentIds) || _hierarchyParents.Count != byId.Count ||
                byId.Any(pair => !_hierarchyParents.TryGetValue(pair.Key, out var previous) ||
                    previous.ParentId != pair.Value.ParentId || previous.Name != pair.Value.Name ||
                    previous.Enabled!=pair.Value.Enabled ||
                    (previous.PrefabInstance is null)!=(pair.Value.PrefabInstance is null) ||
                    (!ReferenceEquals(previous.Components,pair.Value.Components) &&
                        HierarchyStudioRole(previous,null,false).Glyph!=HierarchyStudioRole(pair.Value,null,false).Glyph) ||
                    _hierarchyDepths.GetValueOrDefault(pair.Key) != depths[pair.Key]);
            _hierarchyDepths = depths; _hierarchyParents = byId; _hierarchyParentIds = parentIds;
            if (reuseProjection)
            {
                _hierarchyProjectionSource = entities;
                _hierarchyProjectionRecords = entities.ToArray();
            }
            else ClearHierarchyProjection();
            _hierarchyProjectionRows = rows;
        }
        HierarchyBranchActions.IsVisible = _hierarchyParentIds.Count > 0;
        bool searching = query.Length > 0;
        _collapsedHierarchyParents.IntersectWith(_hierarchyParentIds);
        if (!searching) RevealHierarchyAncestors(_hierarchyParents, requested);
        Guid? player=ScenePlayer.Read(_currentScene).Id;
        bool changed = _hierarchyTreeTemplate is null || _renderedHierarchySearch != searching ||
            _renderedHierarchyPlayer != player || !_renderedCollapsedParents.SetEquals(_collapsedHierarchyParents) || treeChanged;
        _renderedHierarchyPlayer=player;
        _renderedHierarchySearch = searching; _renderedCollapsedParents = _collapsedHierarchyParents.ToHashSet();
        // Keep a stable template for ordinary refreshes. When folding/parentage changes, rebuild stale row visuals.
        if (changed) _hierarchyTreeTemplate = new FuncDataTemplate<ForgeSceneEntity>((entity, _) =>
        {
            if (entity is null) return new TextBlock(); // Recycled containers may temporarily have null content.
            int depth = _hierarchyDepths.GetValueOrDefault(entity.Id);
            var row = new Grid { Name = "HierarchyDragRow", Tag = entity.Id, ColumnDefinitions = new("24,16,16,*"),
                Margin = new Thickness(Math.Min(depth, 7) * 10, 0, 0, 0) };
            // Draw the branch elbow in the indentation gutter without intercepting drag gestures.
            if (depth > 0)
                row.Children.Add(new Border { BorderBrush=Brush.Parse("#62738D"), BorderThickness=new Thickness(1,0,0,1),
                    Width=8, Height=12, Margin=new Thickness(-6,0,0,0), IsHitTestVisible=false,
                    HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Left,
                    VerticalAlignment=Avalonia.Layout.VerticalAlignment.Top });
            var role=HierarchyStudioRole(entity,_renderedHierarchyPlayer,_hierarchyParentIds.Contains(entity.Id));
            var glyph=new TextBlock { Name="HierarchyObjectRole", Tag=entity.Id, Text=role.Glyph,
                Foreground=Brush.Parse(role.Color), FontSize=12, HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center, IsHitTestVisible=false };
            Avalonia.Automation.AutomationProperties.SetName(glyph,EditorLocalization.Get(role.Label));
            Grid.SetColumn(glyph,2);row.Children.Add(glyph);
            var text = new TextBlock { Text = entity.ToString(), TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(text, 3); row.Children.Add(text);
            var handle = BuildHierarchyDragHandle(entity.Id);
            Grid.SetColumn(handle, 1); row.Children.Add(handle);
            if (_hierarchyParentIds.Contains(entity.Id))
            {
                bool closed = _renderedCollapsedParents.Contains(entity.Id);
                var arrow = new Button { Content = closed ? "▸" : "▾", Tag = entity.Id, Padding = new Thickness(0),
                    Width = 22, Height = 20, Focusable = false, IsEnabled = !_renderedHierarchySearch,
                    HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center };
                string label = EditorLocalization.Get(closed ? "HierarchyExpandBranch" : "HierarchyCollapseBranch");
                Avalonia.Automation.AutomationProperties.SetName(arrow, label);
                ToolTip.SetTip(arrow, label);
                arrow.Click += (_, args) => { args.Handled = true; ToggleHierarchyCollapse(entity.Id); };
                row.Children.Add(arrow);
            }
            ToolTip.SetTip(text, EditorLocalization.Get(role.Label)+"\n"+EditorLocalization.Format("HierarchyPathTip",
                HierarchySearch2D.PathOf(entity, _hierarchyParents), entity.Id.ToString("D"), depth));
            return row;
        });
        if (!ReferenceEquals(SceneHierarchyList.ItemTemplate, _hierarchyTreeTemplate))
            SceneHierarchyList.ItemTemplate = _hierarchyTreeTemplate;
        RefreshHierarchyCollapseActions(true, searching);
        // Folds and search are evaluated every time; only the underlying validated tree is cached.
        var visible = searching || (reuseProjection && _collapsedHierarchyParents.Count == 0) ? _hierarchyProjectionRows :
            SceneHierarchy2D.VisibleTreeRows(_hierarchyProjectionRows, _collapsedHierarchyParents);
        return visible.Select(row => row.Entity).ToArray();
    }

    /// <summary>Tree view changes only presentation; keep the exact selection and filter.</summary>
    private void OnHierarchyTreeModeChanged(object? sender, RoutedEventArgs args)
    {
        CancelHierarchyDrag();
        if (SceneHierarchyList is not null && SceneHierarchySearch is not null)
            RefreshHierarchy(preserveFilter: true, selectionIds: SelectedIds());
    }

    /// <summary>Enable parent editing only for a nonempty unlocked selection.</summary>
    private void RefreshHierarchyParentAction()
    {
        if (ChangeHierarchyParentButton is null) return;
        var selected = SelectedIds();
        ChangeHierarchyParentButton.IsEnabled = _currentScene is not null && selected.Length > 0 && !selected.Any(_fixedObjects.Contains);
        RefreshHierarchyGroupingAction();
        RefreshHierarchyTransformAction();
        RefreshHierarchyRelativeSelectionActions();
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
