using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Drive real named-selection menus, exact recall across rename/tree/filter, missing-object repair, and local persistence.</summary>
    private async Task VerifySceneSelectionSetsAsync(DirectoryInfo root)
    {
        var oldTestRoot=_selectionSetTestRoot;
        var initialTree=HierarchyTreeToggle.IsChecked;
        var initialTools=HierarchyFocusToolsToggle.IsChecked;
        _selectionSetTestRoot=Path.Combine(root.FullName,"isolated-selection-preferences");
        try
        {
            var project=await _projectService.CreateAsync(root.FullName,"Named selections");
            var source=await _projectService.LoadMainSceneAsync(project);
            var parent=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Market group"};
            var child=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Old crate",ParentId=parent.Id};
            var locked=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Locked lamp",Enabled=false};
            var outside=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Other object"};
            await _projectService.SaveSceneAsync(project,source with{Entities=[parent,child,locked,outside]});
            var second=await _projectService.CreateSceneAsync(project,"Another selection scene");
            await ShowProjectAsync(project);
            project=_currentProject!;var baseline=_currentScene!;
            var store=CurrentSelectionSetStore(project.ProjectId);
            byte[] manifest=File.ReadAllBytes(project.ProjectFilePath),saved=File.ReadAllBytes(baseline.SceneFilePath),
                secondBytes=File.ReadAllBytes(second.SceneFilePath);
            ResetHistory();HierarchyTreeToggle.IsChecked=true;
            _hiddenObjects.Add(child.Id);_fixedObjects.Add(locked.Id);
            var group=new[]{child.Id,locked.Id};
            RefreshHierarchy(selectionIds:group);
            _cameraZoom=1.3;_cameraOffset=new Point(137,-55);RenderScene();
            double zoom=_cameraZoom;var offset=_cameraOffset;
            void OriginalFiles()
            {
                if(!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                    !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved)||
                    !File.ReadAllBytes(second.SceneFilePath).SequenceEqual(secondBytes))
                    throw new Exception("Named selection operation wrote project data");
            }
            void OriginalProtectionAndView()
            {
                if(!_hiddenObjects.SetEquals([child.Id])||!_fixedObjects.SetEquals([locked.Id])||
                    _currentScene!.Entities.Single(e=>e.Id==locked.Id).Enabled!=false||_cameraZoom!=zoom||_cameraOffset!=offset)
                    throw new Exception("Named selection altered protection or camera");
            }
            static T Find<T>(Window window,string name) where T:Control=>
                window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            static void Click(Control control,RoutedEvent routed)=>control.RaiseEvent(new RoutedEventArgs(routed));
            async Task Until(Func<bool> done,string error)
            {
                for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
                throw new Exception(error);
            }
            HierarchyFocusToolsToggle.IsChecked=true;
            await Until(()=>SceneSelectionSetsButton.IsEffectivelyVisible&&SceneSelectionSetsButton.Bounds.Width>20&&SceneHierarchyList.Bounds.Width>50,"Named selection header not laid out");
            ContextMenu Menu()
            {
                Click(SceneSelectionSetsButton,Button.ClickEvent);
                return SceneSelectionSetsButton.ContextMenu is {IsOpen:true} menu?menu:throw new Exception("Named selection menu missing");
            }
            async Task<Window> Manage(Guid? id=null)
            {
                var menu=Menu();
                var item=id.HasValue?menu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,id.Value)):
                    menu.Items.OfType<MenuItem>().Single(i=>i.Name=="SceneSelectionSetsManage");
                Click(item,MenuItem.ClickEvent);
                await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="SceneSelectionSetsWindow"),"Selection sets manager did not open");
                return OwnedWindows.Single(w=>w.IsVisible&&w.Name=="SceneSelectionSetsWindow");
            }
            async Task CloseManager(Window window)
            {
                Click(Find<Button>(window,"Cancel"),Button.ClickEvent);
                await Until(()=>!window.IsVisible&&IsEnabled,"Selection sets manager did not close");
            }
            void Recall(Guid id)
            {
                var menu=Menu();
                Click(menu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,id)),MenuItem.ClickEvent);
            }

            var manager=await Manage();
            Find<TextBox>(manager,"SceneSelectionSetName").Text="Market set";
            await Until(()=>Find<Button>(manager,"SceneSelectionSetSave").IsEnabled,"Named selection create not available");
            Click(Find<Button>(manager,"SceneSelectionSetSave"),Button.ClickEvent);
            var stored=store.Read().Items.Single();
            if(stored.SceneId!=baseline.SceneId||stored.Name!="Market set"||!stored.ObjectIds.SequenceEqual(group.Order()))
                throw new Exception("Named selection did not persist exact UUIDs");
            var displayed=Find<ListBox>(manager,"SceneSelectionSetMembers").Items.OfType<string>().ToArray();
            if(displayed.Length!=2||!displayed.Any(t=>t.Contains(child.Id.ToString("D"))&&t.Contains(EditorLocalization.Get("SceneObjectFindHidden")))||
                !displayed.Any(t=>t.Contains(locked.Id.ToString("D"))&&t.Contains(EditorLocalization.Get("SceneObjectFindLocked"))))
                throw new Exception("Manager did not show exact protected members");
            Find<TextBox>(manager,"SceneSelectionSetName").Text="MARKET SET";
            await Until(()=>!Find<Button>(manager,"SceneSelectionSetSave").IsEnabled,"Duplicate set name offered");
            await Task.Delay(100);CaptureTestWindow(manager,"scene-selection-sets");
            await CloseManager(manager);
            if(!ReferenceEquals(baseline,_currentScene)||!SelectedIds().ToHashSet().SetEquals(group)||UndoMenu.IsEnabled||HasChanges)
                throw new Exception("Saving a selection set changed scene or history");
            OriginalFiles();OriginalProtectionAndView();

            // Combine multiple complete saved sets and a live selection by exact identity, without modifying their bytes.
            var other=new SceneSelectionSet(Guid.NewGuid(),baseline.SceneId,"Other set",new[]{parent.Id,outside.Id}.Order().ToArray());
            var twoSets=store.Add(store.Read(),other);
            var union=SelectionSetCombinePlan.Review(baseline,[parent.Id],[stored,other],SelectionSetCombineMode.Union);
            var overlap=SelectionSetCombinePlan.Review(baseline,[parent.Id,child.Id],[stored],SelectionSetCombineMode.Intersect);
            var subtract=SelectionSetCombinePlan.Review(baseline,[parent.Id,child.Id],[stored],SelectionSetCombineMode.Subtract);
            var xor=SelectionSetCombinePlan.Review(baseline,[parent.Id,child.Id],[stored],SelectionSetCombineMode.SymmetricDifference);
            if(!union.CanApply||union.Ids.Length!=4||union.Added!=3||union.Removed!=0||
                !overlap.Ids.SequenceEqual([child.Id])||!subtract.Ids.SequenceEqual([parent.Id])||
                !xor.Ids.SequenceEqual([parent.Id,locked.Id])||
                SelectionSetCombinePlan.Review(baseline,[parent.Id],[stored,other],SelectionSetCombineMode.CommonToAll).CanApply)
                throw new Exception("Saved selection combination arithmetic was incorrect.");
            RefreshHierarchy(parent.Id);
            var combineMenu=Menu();Click(combineMenu.Items.OfType<MenuItem>().Single(i=>i.Name=="SceneSelectionCombine"),MenuItem.ClickEvent);
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="SceneSelectionCombineWindow"),"Selection combination did not open.");
            var combined=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="SceneSelectionCombineWindow");
            Find<ComboBox>(combined,"SelectionCombineMode").SelectedIndex=(int)SelectionSetCombineMode.Union;
            Click(Find<Button>(combined,"SelectionCombineMarkAll"),Button.ClickEvent);
            await Until(()=>Find<Button>(combined,"SelectionCombineApply").IsEnabled&&
                Find<ListBox>(combined,"SelectionCombineRows").Items.OfType<ForgeSceneEntity>().Count()==4,"Selection union review unavailable.");
            await Task.Delay(100);CaptureTestWindow(combined,"scene-selection-combination");
            Click(Find<Button>(combined,"SelectionCombineApply"),Button.ClickEvent);
            await Until(()=>!combined.IsVisible&&!_confirming&&SelectedIds().Length==4,"Reviewed union did not select all four exact UUIDs.");
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||store.Read().Digest!=twoSets.Digest||
                !SelectedIds().ToHashSet().SetEquals(union.Ids))
                throw new Exception("Selection combination modified scene, saved sets or exact membership.");
            OriginalFiles();OriginalProtectionAndView();
            store.Remove(store.Read(),other);

            // Recall exact UUIDs through a folded branch and a text filter incompatible with the set.
            RefreshHierarchy(parent.Id);
            ToggleHierarchyCollapse(parent.Id);
            SceneHierarchySearch.Text="Market group";
            await Until(()=>SceneHierarchyList.ItemCount==1&&SelectedIds().SequenceEqual([parent.Id]),"Filter fixture did not settle");
            Recall(stored.Id);
            await Until(()=>SelectedIds().ToHashSet().SetEquals(group)&&string.IsNullOrEmpty(SceneHierarchySearch.Text),"Complete named selection not restored");
            if(_collapsedHierarchyParents.Contains(parent.Id)||UndoMenu.IsEnabled||HasChanges)
                throw new Exception("Set recall failed to reveal hierarchy row or edited history");
            OriginalFiles();OriginalProtectionAndView();

            // Changing a local preference while a menu is open invalidates that exact menu snapshot.
            RefreshHierarchy(outside.Id);
            var staleMenu=Menu();
            var beforeExternal=store.Read();
            var extra=new SceneSelectionSet(Guid.NewGuid(),baseline.SceneId,"External edit",[outside.Id]);
            var external=store.Add(beforeExternal,extra);
            Click(staleMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,stored.Id)),MenuItem.ClickEvent);
            if(!SelectedIds().SequenceEqual([outside.Id])||UndoMenu.IsEnabled)throw new Exception("Stale menu applied a selection");
            store.Remove(external,extra);

            // Rename and delete are deliberate ordinary scene edits; set operations add no authored entries.
            RefreshHierarchy(child.Id);
            SelectedObjectNameInput.Text="Renamed crate";
            Click(ApplyObjectNameButton,Button.ClickEvent);
            var renamed=_currentScene!;
            if(renamed.Entities.Single(e=>e.Id==child.Id).Name!="Renamed crate"||!UndoMenu.IsEnabled)
                throw new Exception("Rename fixture failed");
            RefreshHierarchy(outside.Id);Recall(stored.Id);
            await Until(()=>SelectedIds().ToHashSet().SetEquals(group),"Renamed UUID not recalled");
            if(!ReferenceEquals(renamed,_currentScene))throw new Exception("Recall rewrote renamed scene");
            OriginalProtectionAndView();

            RefreshHierarchy(child.Id);OnDeleteObjectClick(null,new RoutedEventArgs(Button.ClickEvent));
            var deleted=_currentScene!;
            if(deleted.Entities.Any(e=>e.Id==child.Id))throw new Exception("Deletion fixture failed");
            RefreshHierarchy(outside.Id);
            manager=await Manage(stored.Id); // Stale quick item opens management, not partial recall.
            var rows=Find<ListBox>(manager,"SceneSelectionSetMembers").Items.OfType<string>().ToArray();
            if(Find<Button>(manager,"SceneSelectionSetGo").IsEnabled||!Find<Button>(manager,"SceneSelectionSetReplace").IsEnabled||
                !rows.Contains(EditorLocalization.Format("SceneSelectionSetAbsent",child.Id.ToString("D"))))
                throw new Exception("Missing UUID did not show explicit repair controls");
            await Task.Delay(100);CaptureTestWindow(manager,"scene-selection-set-repair");
            await CloseManager(manager);
            if(!SelectedIds().SequenceEqual([outside.Id])||!ReferenceEquals(deleted,_currentScene)||
                !store.Read().Items.Single().ObjectIds.SequenceEqual(group.Order()))
                throw new Exception("Missing set silently recalled or changed local membership");

            manager=await Manage(stored.Id);
            Click(Find<Button>(manager,"SceneSelectionSetReplace"),Button.ClickEvent);
            var repaired=store.Read().Items.Single();
            if(repaired.Id!=stored.Id||repaired.Name!=stored.Name||!repaired.ObjectIds.SequenceEqual([outside.Id])||
                !Find<Button>(manager,"SceneSelectionSetGo").IsEnabled)
                throw new Exception("Explicit repair failed to replace only the chosen set");
            await CloseManager(manager);
            if(!ReferenceEquals(deleted,_currentScene)||!SelectedIds().SequenceEqual([outside.Id]))
                throw new Exception("Repair altered authored scene or selection");
            MoveHistory(false);
            if(!ReferenceEquals(renamed,_currentScene))throw new Exception("Named selection inserted extra history after deletion");
            MoveHistory(false);
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges)
                throw new Exception("Named selection inserted extra history after rename");
            OriginalFiles();

            // Scene and project identities isolate saved sets, and a fresh open resolves the repaired UUID.
            ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(c=>c.Id==second.SceneId);
            OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>_currentScene?.SceneId==second.SceneId&&!_switching,"Second scene navigation");
            var menu=Menu();
            if(menu.Items.OfType<MenuItem>().Any(item=>item.Name=="SceneSelectionSetRecall"))
                throw new Exception("Selection set leaked to another scene");
            menu.Close();
            if(CurrentSelectionSetStore(Guid.NewGuid()).Read().Items.Count!=0)
                throw new Exception("Selection set leaked to another project");
            ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(c=>c.Id==baseline.SceneId);
            OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>_currentScene?.SceneId==baseline.SceneId&&!_switching,"Original scene reopen");
            var reopened=_currentScene!;Recall(repaired.Id);
            await Until(()=>SelectedIds().SequenceEqual([outside.Id]),"Persisted repaired set not recalled");
            manager=await Manage();
            var list=Find<ListBox>(manager,"SceneSelectionSetList");
            list.SelectedItem=list.Items.OfType<SelectionSetRow>().Single();
            Click(Find<Button>(manager,"SceneSelectionSetRemove"),Button.ClickEvent);
            if(store.Read().Items.Count!=0)throw new Exception("Explicit set removal failed");
            await CloseManager(manager);
            if(!ReferenceEquals(reopened,_currentScene)||HasChanges||UndoMenu.IsEnabled||!SelectedIds().SequenceEqual([outside.Id]))
                throw new Exception("Removing set changed authored scene or selection");
            OriginalFiles();
        }
        finally
        {
            SceneSelectionSetsButton.ContextMenu?.Close();
            _selectionSetTestRoot=oldTestRoot;
            HierarchyTreeToggle.IsChecked=initialTree;
            HierarchyFocusToolsToggle.IsChecked=initialTools;
        }
    }
}
