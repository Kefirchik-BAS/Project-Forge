using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
#if FORGE_EDITOR_TEST
    private string? _selectionSetTestRoot;
#endif
    private sealed record SelectionSetScope(ForgeProjectManifest Project, ForgeSceneManifest Scene,
        SceneSelectionSetStore Store, SceneSelectionSetSnapshot Snapshot, Guid[] CurrentSelection);
    private sealed record SelectionSetRow(SceneSelectionSet Set, int Missing, string Label)
    {
        public override string ToString()=>Label;
    }

    /// <summary>Open named selections only outside modal, runtime and active authoring gestures.</summary>
    private bool CanUseSceneSelectionSets()=>CanUseResources()&&_currentScene is not null&&
        !_isPanning&&_hierarchyDrag is null&&_brushStroke is null&&_dockPointer is null&&
        _eraseOperation is null&&_placementAsset is null&&!_spritePickerMode&&_prefabPlacement is null&&
        _runtimeService is null&&!_boundPreviewBusy&&!_restoringSelectionNavigation;

    private SceneSelectionSetStore CurrentSelectionSetStore(Guid projectId)
    {
#if FORGE_EDITOR_TEST
        if(_selectionSetTestRoot is not null)return new(_selectionSetTestRoot,projectId);
#endif
        return SceneSelectionSetStore.ForProject(projectId);
    }

    private bool SelectionSetScopeCurrent(SelectionSetScope scope)=>ReferenceEquals(scope.Project,_currentProject)&&
        ReferenceEquals(scope.Scene,_currentScene)&&!_saving&&!_switching&&!_confirming;

    /// <summary>Capture exact current selection and scene identity, independent of display names or branch order.</summary>
    private SelectionSetScope? CaptureSelectionSetScope()
    {
        if(!CanUseSceneSelectionSets()||_currentProject is not {} project||_currentScene is not {} scene)return null;
        var store=CurrentSelectionSetStore(project.ProjectId);
        return new(project,scene,store,store.Read(),SelectedIds().Distinct().Order().ToArray());
    }

    private static bool ValidSelectionSetMembers(SelectionSetScope scope)=>scope.CurrentSelection.Length is >0 and <=SceneSelectionSetStore.MaxObjects&&
        scope.CurrentSelection.All(scope.Scene.Entities.Select(e=>e.Id).ToHashSet().Contains);

    /// <summary>Quick recall from the compact hierarchy header; missing members lead explicitly to management.</summary>
    private void OnSceneSelectionSetsClick(object? sender,RoutedEventArgs e)
    {
        try
        {
            if(CaptureSelectionSetScope() is not {} scope)return;
            var ids=scope.Scene.Entities.Select(e=>e.Id).ToHashSet();
            var menu=new ContextMenu();
            var manage=new MenuItem{Name="SceneSelectionSetsManage",Header=EditorLocalization.Get("SceneSelectionSetsManage")};
            manage.Click+=async(_,_)=>{menu.Close();await ManageSceneSelectionSetsAsync(scope,null);};
            menu.Items.Add(manage);
            var sets=scope.Snapshot.Items.Where(item=>item.SceneId==scope.Scene.SceneId).ToArray();
            var combine=new MenuItem{Name="SceneSelectionCombine",Header=EditorLocalization.Get("SelectionCombineTitle"),IsEnabled=sets.Length>0};
            combine.Click+=async(_,_)=>{menu.Close();await CombineSceneSelectionSetsAsync(scope);};
            menu.Items.Add(combine);menu.Items.Add(new Separator());
            if(sets.Length==0)menu.Items.Add(new MenuItem{Header=EditorLocalization.Get("SceneSelectionSetEmpty"),IsEnabled=false});
            foreach(var set in sets)
            {
                int missing=set.ObjectIds.Count(id=>!ids.Contains(id));
                string label=EditorLocalization.Format(missing==0?"SceneSelectionSetMenuRow":"SceneSelectionSetMissingRow",set.Name,set.ObjectIds.Length,missing);
                var item=new MenuItem{Name="SceneSelectionSetRecall",Tag=set.Id,Header=new TextBlock{Text=label}};
                if(missing>0)
                {
                    ToolTip.SetTip(item,EditorLocalization.Get("SceneSelectionSetRepairHint"));
                    item.Click+=async(_,_)=>{menu.Close();await ManageSceneSelectionSetsAsync(scope,set.Id);};
                }
                else item.Click+=(_,_)=>{menu.Close();RecallSceneSelectionSet(scope,set,scope.Snapshot.Digest);};
                menu.Items.Add(item);
            }
            menu.Closing+=(_,_)=>Dispatcher.UIThread.Post(()=>
            {
                if(ReferenceEquals(SceneSelectionSetsButton.ContextMenu,menu)&&!menu.IsOpen)SceneSelectionSetsButton.ContextMenu=null;
            });
            SceneSelectionSetsButton.ContextMenu=menu;menu.Open(SceneSelectionSetsButton);
        }
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);}
    }

    /// <summary>Palette entry opens management directly even when the hierarchy panel is hidden.</summary>
    private async void OnSceneSelectionSetsManageClick(object? sender,RoutedEventArgs e)
    {
        try{if(CaptureSelectionSetScope() is {} scope)await ManageSceneSelectionSetsAsync(scope,null);}
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);}
    }

    /// <summary>Recall only a complete exact saved set in the still-current scene. Never substitute by name or reveal/unlock an object.</summary>
    private bool RecallSceneSelectionSet(SelectionSetScope scope,SceneSelectionSet set,string? digest)
    {
        if(!SelectionSetScopeCurrent(scope)||set.SceneId!=scope.Scene.SceneId)
        {SetStatus(EditorLocalization.Get("SceneSelectionSetChanged"),warning:true);return false;}
        if(!CanUseSceneSelectionSets())return false;
        try
        {
            var current=scope.Store.Read();
            if(current.Digest!=digest||!current.Items.Any(item=>SceneSelectionSetStore.Matches(item,set)))
                throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            var existing=scope.Scene.Entities.Select(e=>e.Id).ToHashSet();
            int missing=set.ObjectIds.Count(id=>!existing.Contains(id));
            if(missing>0)
            {
                SetStatus(EditorLocalization.Format("SceneSelectionSetRecallMissing",missing),warning:true);
                return false;
            }
            ApplyExactSceneSelection(set.ObjectIds);
            SetStatus(EditorLocalization.Format("SceneSelectionSetRecalled",set.Name,set.ObjectIds.Length));
            return true;
        }
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);return false;}
    }

    /// <summary>Selection presentation is reversible on a partial UI result, never an authored transaction.</summary>
    private void ApplyExactSceneSelection(Guid[] ids)
    {
        if(!SelectedIds().ToHashSet().SetEquals(ids))
        {
            // Ordinary hierarchy selection reveals ancestor rows and clears an incompatible text filter.
            // This changes only presentation and records the intentional selection in navigation history.
            var prior=SelectedIds();string? priorFilter=SceneHierarchySearch.Text;
            var folds=_collapsedHierarchyParents.ToArray();
            var navigation=_selectionNavigation.ToArray();int navigationIndex=_selectionNavigationIndex;
            RefreshHierarchy(selectionIds:ids);
            if(!SelectedIds().ToHashSet().SetEquals(ids))
            {
                // A UI inconsistency must not be reported as a successful partial recall.
                _restoringSelectionNavigation=true;
                try
                {
                    _collapsedHierarchyParents.Clear();_collapsedHierarchyParents.UnionWith(folds);
                    SceneHierarchySearch.Text=priorFilter;
                    RefreshHierarchy(selectionIds:prior,preserveFilter:true);
                    _selectionNavigation.Clear();_selectionNavigation.AddRange(navigation);
                    _selectionNavigationIndex=navigationIndex;
                }
                finally{_restoringSelectionNavigation=false;RefreshSelectionNavigation();}
                throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            }
        }
        if(ProjectHierarchyPanel.IsEffectivelyVisible&&_leftRailMode is not (LeftRailMode.All or LeftRailMode.Hierarchy))
            SetLeftRailMode(LeftRailMode.Hierarchy);
    }

    /// <summary>Open a scoped combination directly from the quick menu or command search.</summary>
    private async void OnSceneSelectionCombineClick(object? sender,RoutedEventArgs e)
    {
        try{if(CaptureSelectionSetScope() is {} scope)await CombineSceneSelectionSetsAsync(scope);}
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);}
    }

    private async Task CombineSceneSelectionSetsAsync(SelectionSetScope scope)
    {
        if(!SelectionSetScopeCurrent(scope)||!CanUseSceneSelectionSets()||
            !SelectedIds().Distinct().Order().SequenceEqual(scope.CurrentSelection))return;
        try
        {
            var snapshot=scope.Store.Read();
            if(snapshot.Digest!=scope.Snapshot.Digest)throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            var sets=snapshot.Items.Where(item=>item.SceneId==scope.Scene.SceneId).ToArray();
            if(sets.Length==0){SetStatus(EditorLocalization.Get("SceneSelectionSetEmpty"));return;}
            var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
            SelectionSetCombineChoice? choice;
            _confirming=true;
            try{choice=await new SelectionSetCombineWindow(scope.Scene,scope.CurrentSelection,sets,hidden,locked).ShowDialog<SelectionSetCombineChoice?>(this);}
            finally{_confirming=false;}
            if(choice is null)return;
            var latest=scope.Store.Read();
            if(!SelectionSetScopeCurrent(scope)||!CanUseSceneSelectionSets()||latest.Digest!=snapshot.Digest||
                !SelectedIds().Distinct().Order().SequenceEqual(scope.CurrentSelection)||!hidden.SetEquals(_hiddenObjects)||!locked.SetEquals(_fixedObjects)||
                choice.Sets.Distinct().Count()!=choice.Sets.Length)
                throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            var chosen=latest.Items.Where(item=>choice.Sets.Contains(item.Id)&&item.SceneId==scope.Scene.SceneId).ToArray();
            if(chosen.Length!=choice.Sets.Length)throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            var review=SelectionSetCombinePlan.Review(scope.Scene,scope.CurrentSelection,chosen,choice.Mode);
            if(!review.CanApply||!review.Ids.SequenceEqual(choice.Result))
                throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            ApplyExactSceneSelection(review.Ids);
            SetStatus(EditorLocalization.Format("SelectionCombineDone",review.Ids.Length,review.Added,review.Removed));
        }
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);}
    }

    /// <summary>Show current UUID membership and missing records, with explicit save, replace, remove and complete recall.</summary>
    private async Task ManageSceneSelectionSetsAsync(SelectionSetScope scope,Guid? selectedId)
    {
        if(!SelectionSetScopeCurrent(scope)){SetStatus(EditorLocalization.Get("SceneSelectionSetChanged"),warning:true);return;}
        if(!CanUseSceneSelectionSets())return;
        try
        {
            var snapshot=scope.Store.Read();
            if(snapshot.Digest!=scope.Snapshot.Digest)throw new InvalidDataException(EditorLocalization.Get("SceneSelectionSetChanged"));
            var byId=scope.Scene.Entities.ToDictionary(e=>e.Id);
            bool validCurrent=ValidSelectionSetMembers(scope);
            var dialog=new Window{Name="SceneSelectionSetsWindow",Title=EditorLocalization.Get("SceneSelectionSetsManage"),
                Width=710,Height=510,MinWidth=560,MinHeight=450,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            string T(string key)=>EditorLocalization.Get(key);
            var list=new ListBox{Name="SceneSelectionSetList",MinWidth=170};
            var members=new ListBox{Name="SceneSelectionSetMembers",ItemTemplate=new FuncDataTemplate<string>((value,_)=>new TextBlock
                {Text=value,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2)})};
            var detail=new TextBlock{Name="SceneSelectionSetDetail",TextWrapping=TextWrapping.Wrap};
            var currentText=new TextBlock{Name="SceneSelectionSetCurrent",TextWrapping=TextWrapping.Wrap,
                Text=EditorLocalization.Format("SceneSelectionSetCurrent",scope.CurrentSelection.Length,SceneSelectionSetStore.MaxObjects)};
            var status=new TextBlock{Name="SceneSelectionSetStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
            var name=new TextBox{Name="SceneSelectionSetName",PlaceholderText=T("SceneSelectionSetName"),MaxLength=SceneSelectionSetStore.MaxName};
            Button Make(string key)=>new(){Name=key,Content=T(key)};
            var save=Make("SceneSelectionSetSave");var replace=Make("SceneSelectionSetReplace");var remove=Make("SceneSelectionSetRemove");
            var go=Make("SceneSelectionSetGo");var cancel=Make("Cancel");
            ToolTip.SetTip(replace,T("SceneSelectionSetReplaceHint"));ToolTip.SetTip(remove,T("SceneSelectionSetRemoveHint"));
            var split=new Grid{ColumnDefinitions=new("205,*"),ColumnSpacing=9};
            split.Children.Add(list);
            var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5};
            right.Children.Add(detail);Grid.SetRow(members,1);right.Children.Add(members);
            Grid.SetColumn(right,1);split.Children.Add(right);
            var saveRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=7};
            saveRow.Children.Add(name);Grid.SetColumn(save,1);saveRow.Children.Add(save);
            var actions=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var button in new[]{go,replace,remove,cancel}){button.Margin=new Thickness(0,0,6,6);actions.Children.Add(button);}
            var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto,Auto,Auto,Auto"),RowSpacing=8};
            body.Children.Add(new TextBlock{Text=EditorLocalization.Format("SceneSelectionSetHelp",scope.Scene.Name),TextWrapping=TextWrapping.Wrap});
            Grid.SetRow(split,1);body.Children.Add(split);Grid.SetRow(currentText,2);body.Children.Add(currentText);
            Grid.SetRow(saveRow,3);body.Children.Add(saveRow);Grid.SetRow(actions,4);body.Children.Add(actions);
            Grid.SetRow(status,5);body.Children.Add(status);dialog.Content=body;

            void Refresh()
            {
                var selected=list.SelectedItem as SelectionSetRow;
                go.IsEnabled=selected is {Missing:0};remove.IsEnabled=selected is not null;
                replace.IsEnabled=validCurrent&&selected is not null&&!selected.Set.ObjectIds.SequenceEqual(scope.CurrentSelection);
                save.IsEnabled=validCurrent&&snapshot.Items.Count<SceneSelectionSetStore.TotalLimit&&
                    snapshot.Items.Count(item=>item.SceneId==scope.Scene.SceneId)<SceneSelectionSetStore.PerSceneLimit&&
                    SceneSelectionSetStore.ValidName(name.Text) is {} valid&&
                    !snapshot.Items.Any(item=>item.SceneId==scope.Scene.SceneId&&string.Equals(item.Name,valid,StringComparison.OrdinalIgnoreCase));
                detail.Text=selected is null?T("SceneSelectionSetChoose"):EditorLocalization.Format(
                    selected.Missing==0?"SceneSelectionSetMemberCount":"SceneSelectionSetRepairRequired",
                    selected.Set.ObjectIds.Length,selected.Missing);
                members.ItemsSource=selected?.Set.ObjectIds.Select(id=>
                {
                    if(!byId.TryGetValue(id,out var entity))return EditorLocalization.Format("SceneSelectionSetAbsent",id.ToString("D"));
                    string flags=(_hiddenObjects.Contains(id)?" · "+T("SceneObjectFindHidden"):"")+
                        (_fixedObjects.Contains(id)?" · "+T("SceneObjectFindLocked"):"")+
                        (!entity.Enabled?" · "+T("SceneObjectFindDisabled"):"");
                    return entity.Name+flags+"\n"+id.ToString("D");
                }).ToArray()??[];
            }
            void RefreshList(Guid? wanted)
            {
                var rows=snapshot.Items.Where(item=>item.SceneId==scope.Scene.SceneId).Select(item=>
                {
                    int missing=item.ObjectIds.Count(id=>!byId.ContainsKey(id));
                    return new SelectionSetRow(item,missing,EditorLocalization.Format(
                        missing==0?"SceneSelectionSetMenuRow":"SceneSelectionSetMissingRow",item.Name,item.ObjectIds.Length,missing));
                }).ToArray();
                list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(row=>row.Set.Id==wanted);
                Refresh();
            }
            bool ScopeStillCurrent()=>SelectionSetScopeCurrent(scope)&&
                SelectedIds().Distinct().Order().SequenceEqual(scope.CurrentSelection);
            list.SelectionChanged+=(_,_)=>Refresh();
            name.TextChanged+=(_,_)=>Refresh();
            save.Click+=(_,_) =>
            {
                if(!ScopeStillCurrent()){status.Text=T("SceneSelectionSetChanged");return;}
                if(!save.IsEnabled||SceneSelectionSetStore.ValidName(name.Text) is not {} valid)return;
                try
                {
                    var set=new SceneSelectionSet(Guid.NewGuid(),scope.Scene.SceneId,valid,scope.CurrentSelection.ToArray());
                    snapshot=scope.Store.Add(snapshot,set);name.Text="";RefreshList(set.Id);
                    status.Text=EditorLocalization.Format("SceneSelectionSetSaved",set.Name);
                }
                catch(Exception error) when(SelectionSetInputError(error)){status.Text=error.Message;}
            };
            replace.Click+=(_,_) =>
            {
                if(!ScopeStillCurrent()){status.Text=T("SceneSelectionSetChanged");return;}
                if(!replace.IsEnabled||list.SelectedItem is not SelectionSetRow row)return;
                try
                {
                    snapshot=scope.Store.Replace(snapshot,row.Set,scope.CurrentSelection.ToArray());
                    RefreshList(row.Set.Id);status.Text=EditorLocalization.Format("SceneSelectionSetReplaced",row.Set.Name,scope.CurrentSelection.Length);
                }
                catch(Exception error) when(SelectionSetInputError(error)){status.Text=error.Message;}
            };
            remove.Click+=(_,_) =>
            {
                if(!SelectionSetScopeCurrent(scope)){status.Text=T("SceneSelectionSetChanged");return;}
                if(list.SelectedItem is not SelectionSetRow row)return;
                try{snapshot=scope.Store.Remove(snapshot,row.Set);RefreshList(null);status.Text=EditorLocalization.Format("SceneSelectionSetRemoved",row.Set.Name);}
                catch(Exception error) when(SelectionSetInputError(error)){status.Text=error.Message;}
            };
            go.Click+=(_,_)=>{if(go.IsEnabled&&list.SelectedItem is SelectionSetRow row&&row.Missing==0)dialog.Close(row.Set);};
            cancel.Click+=(_,_)=>dialog.Close(null);
            RefreshList(selectedId);
            var result=await dialog.ShowDialog<SceneSelectionSet?>(this);
            if(result is not null)RecallSceneSelectionSet(scope,result,snapshot.Digest);
        }
        catch(Exception error) when(SelectionSetInputError(error)){SetStatus(error.Message,warning:true);}
    }

    private static bool SelectionSetInputError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
