using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the real sticky inspector controls at minimum dock width; runtime, lock and editor visibility are distinct.</summary>
    private async Task VerifyInspectorHeaderAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var project = await _projectService.CreateAsync(root.FullName, "Inspector header");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var a = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Object A" },
            new ForgeTransform2D(-70, 20, 0, 1, 1));
        var b = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Object B", Enabled = false },
            new ForgeTransform2D(80, 20, 0, 1, 1));
        a=ForgeSceneSprite2D.Write(a,PrototypeShapeAsset.Create(Path.GetDirectoryName(project.ProjectFilePath)!,PrototypeShape.Circle));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [a, b] });
        scene=await _projectService.LoadMainSceneAsync(project);
        var logic=new SceneGraphDraft(MessageGraph("Событие объекта"),[],sceneEntities:[a.Id,b.Id]);
        var end=logic.Document.Nodes.Single(node=>node.NodeTypeId==GraphNodeTypes.End).Id;
        var firstRule=logic.AddNode(GraphNodeTypes.Timer,30,220);
        var secondRule=logic.AddNode(GraphNodeTypes.Timer,30,410);
        logic.SetProperties(firstRule,"",null,5,repeat:true);
        logic.SetProperties(secondRule,"",null,7,repeat:true);
        logic.SetNodeNote(firstRule,"Проверка A");logic.SetNodeNote(secondRule,"Обновление A");
        logic.Connect(firstRule,"out",end);logic.Connect(secondRule,"out",end);
        var attachedGraph=SceneGraphDraft.WithObjectRuleOwners(logic.Document,
            new[]{new KeyValuePair<Guid,Guid>(firstRule,a.Id),new KeyValuePair<Guid,Guid>(secondRule,a.Id)});
        await ProjectService.SaveSceneGraphAsync(project,scene,attachedGraph,null);
        var graphPath=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] graphBytes=File.ReadAllBytes(graphPath);
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        var savedLayout = CapturePanels();
        var manifest = File.ReadAllBytes(project.ProjectFilePath);
        var saved = File.ReadAllBytes(baseline.SceneFilePath);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(entity => entity.Id == id);
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(graphPath).SequenceEqual(graphBytes))
                throw new Exception("Sticky inspector presentation changed authored data or history.");
        }

        try
        {
            ApplyPanelProfile(savedLayout with { Right = 255, Inspector = true });
            RefreshHierarchy(a.Id);
            for(int i=0;i<200&&(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="2");i++)await Task.Delay(25);
            var ruleShortcuts=InspectorOwnedRuleShortcuts.Children.OfType<Button>().ToArray();
            if(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="2"||ruleShortcuts.Length!=2||
                !ruleShortcuts.Select(row=>row.Tag).ToHashSet().SetEquals(new object[]{firstRule,secondRule})||
                ruleShortcuts.Any(row=>ToolTip.GetTip(row)?.ToString()?.Contains(((Guid)row.Tag!).ToString("D"),StringComparison.Ordinal)!=true||
                    row.Content is not TextBlock caption||caption.Text!=(Equals(row.Tag,firstRule)?"⚡ Проверка A":"⚡ Обновление A")))
                throw new Exception("Sticky inspector did not show only the exact saved, attached events.");
            await Task.Delay(60);
            if (!InspectorHeaderActions.IsVisible || InspectorHeaderName.Text != a.Name ||
                !InspectorHeaderEnabled.IsEnabled || InspectorHeaderEnabled.IsChecked != true ||
                ObjectEnabledInput.IsChecked != true || !InspectorHeaderVisibility.IsEnabled || !InspectorHeaderLock.IsEnabled ||
                InspectorHeaderActions.Bounds.Width <= 0 || InspectorHeaderEnabled.Bounds.Width <= 0 ||
                InspectorHeaderVisibility.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1 ||
                InspectorHeaderLock.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1 ||
                !InspectorLogicAdd.IsVisible || !InspectorLogicAdd.IsEnabled || InspectorLogicActions.Bounds.Width<=0 ||
                InspectorLogicAdd.Bounds.Right>InspectorLogicActions.Bounds.Width+1)
                throw new Exception("Inspector header selection controls or responsive dock layout.");
            // A native layout/scroll pass may still be queued after ShowProject/RefreshHierarchy,
            // especially under concurrent Windows builds. Wait for the real hit target, not a fixed timing.
            bool CatalogReachable()
            {
                return AddParameter.IsEffectivelyVisible && AddParameter.IsEnabled && !InspectorNoSelectionText.IsVisible &&
                    !InspectorSectionCommands.IsEffectivelyVisible && AddParameter.Bounds.Width>0 && AddParameter.Bounds.Height>0 &&
                    AddParameter.TranslatePoint(new Point(AddParameter.Bounds.Width/2, AddParameter.Bounds.Height/2), this) is Point center &&
                    this.InputHitTest(center) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(AddParameter);
            }
            for(int i=0;i<200&&!CatalogReachable();i++)await Task.Delay(25);
            if(!CatalogReachable())
            {
                var point=AddParameter.TranslatePoint(new Point(AddParameter.Bounds.Width/2,AddParameter.Bounds.Height/2),this);
                var actualHit=point is Point p?this.InputHitTest(p):null;
                throw new Exception($"Sticky component catalog is not actually reachable: visible={AddParameter.IsEffectivelyVisible}, " +
                    $"enabled={AddParameter.IsEnabled}, empty={InspectorNoSelectionText.IsVisible}, tools={InspectorSectionCommands.IsEffectivelyVisible}, " +
                    $"bounds={AddParameter.Bounds}, center={point}, hit={actualHit}.");
            }
            foreach (var field in new[]{TransformXInput,TransformYInput,TransformScaleXInput,TransformScaleYInput,TransformRotationInput})
            {
                if (!field.IsEffectivelyVisible || !field.IsEnabled || field.Bounds.Width < 30 ||
                    field.TranslatePoint(new Point(0,0), StudioTransformFields) is not Point top ||
                    field.TranslatePoint(new Point(field.Bounds.Width,field.Bounds.Height), StudioTransformFields) is not Point bottom ||
                    top.X < -1 || top.Y < -1 || bottom.X > StudioTransformFields.Bounds.Width + 1 ||
                    bottom.Y > StudioTransformFields.Bounds.Height + 1)
                    throw new Exception("Compact transform fields are clipped.");
            }
            InspectorSectionToolsToggle.IsChecked = true;
            await Task.Delay(60);
            if (!InspectorSectionCommands.IsEffectivelyVisible)
                throw new Exception("Inspector section commands cannot be revealed.");
            InspectorSectionToolsToggle.IsChecked = false;
            Click(AddParameter);
            for (int i=0;i<80 && InspectorScrollViewer.ContextMenu is not {IsOpen:true};i++) await Task.Delay(25);
            if (InspectorScrollViewer.ContextMenu is not {IsOpen:true} componentMenu ||
                !componentMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Header,EditorLocalization.Get("LightHeading"))))
                throw new Exception("Component menu did not offer actual unused inspector sections.");
            componentMenu.Close();
            Unchanged();
            var firstShortcut=InspectorOwnedRuleShortcuts.Children.OfType<Button>().Single(row=>Equals(row.Tag,firstRule));
            Click(firstShortcut);
            try
            {
                for(int i=0;i<160&&!OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.GetVisualDescendants().OfType<Grid>()
                    .Any(heading=>heading.Name=="GraphStudioSelectedNode"&&Equals(heading.Tag,firstRule)));i++)await Task.Delay(25);
                if(!OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.GetVisualDescendants().OfType<Grid>()
                    .Any(heading=>heading.Name=="GraphStudioSelectedNode"&&Equals(heading.Tag,firstRule))))
                    throw new Exception("Attached-script shortcut did not focus the exact saved event.");
            }
            finally
            {
                foreach(var graph in OwnedWindows.OfType<GraphEditorWindow>().Where(w=>w.IsVisible).ToArray())graph.Close(false);
                for(int i=0;i<160&&_confirming;i++)await Task.Delay(25);
            }
            Unchanged();
            // The object action uses the ordinary graph session and selects B, not the first row A.
            RefreshHierarchy(b.Id);
            Click(firstShortcut);
            for(int i=0;i<200&&(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="0");i++)await Task.Delay(25);
            if(_confirming||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible)||
                !InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="0"||
                InspectorOwnedRuleShortcuts.IsVisible||InspectorOwnedRuleShortcuts.Children.Count!=0)
                throw new Exception("An obsolete script shortcut or count survived a different selected object.");
            if (!InspectorObjectScripts.IsVisible || !InspectorObjectScripts.IsEnabled)
                throw new Exception("Object visual script action missing.");
            try
            {
                Click(InspectorObjectScripts);
                for (int i = 0; i < 160 && !OwnedWindows.OfType<GraphEditorWindow>().Any(w => w.IsVisible &&
                    w.OwnedWindows.Any(d => d.IsVisible && d.Name == "ObjectScriptsWindow")); i++)
                    await Task.Delay(25);
                var graph = OwnedWindows.OfType<GraphEditorWindow>().Single(w => w.IsVisible);
                var scripts = graph.OwnedWindows.Single(w => w.IsVisible && w.Name == "ObjectScriptsWindow");
                var objects = scripts.GetLogicalDescendants().OfType<ListBox>().Single(x => x.Name == "ObjectScriptsObjects");
                if (!(objects.SelectedItem?.ToString() ?? "").Contains(b.Id.ToString("N")[..8], StringComparison.Ordinal))
                    throw new Exception("Object navigator selected a different UUID.");
                scripts.Close(null); graph.Close(false);
                for (int i = 0; i < 160 && _confirming; i++) await Task.Delay(25);
                if (_confirming) throw new Exception("Object graph session did not finish.");
            }
            finally
            {
                foreach (var graph in OwnedWindows.OfType<GraphEditorWindow>().Where(w => w.IsVisible).ToArray())
                {
                    foreach (var dialog in graph.OwnedWindows.Where(w => w.IsVisible).ToArray()) dialog.Close(null);
                    graph.Close(false);
                }
            }
            Unchanged(); RefreshHierarchy(a.Id);
            async Task Until(Func<bool> done,string error)
            {for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
            async Task<ContextMenu> OpenLogicMenu()
            {
                Click(InspectorLogicAdd);
                await Until(()=>InspectorLogicAdd.ContextMenu is {IsOpen:true},"Inspector logic menu did not open.");
                return InspectorLogicAdd.ContextMenu!;
            }
            static MenuItem LogicItem(ContextMenu menu,string name)=>menu.Items.OfType<MenuItem>().Single(i=>i.Name==name);
            var stale=await OpenLogicMenu();var staleItem=LogicItem(stale,"InspectorLogicReadyRules");
            RefreshHierarchy(b.Id);stale.Close();staleItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(50);
            if(_confirming||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible))
                throw new Exception("Stale logic menu opened another object's graph.");
            RefreshHierarchy(a.Id);
            async Task CheckDirect(string itemName,string? childName)
            {
                var menu=await OpenLogicMenu();var item=LogicItem(menu,itemName);menu.Close();
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.OwnedWindows.Any(d=>d.IsVisible&&d.Name=="ObjectScriptsWindow")),
                    "Inspector direct logic session did not open: "+itemName);
                var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
                var form=graph.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                try
                {
                    if(!(form.GetLogicalDescendants().OfType<ListBox>().Single(x=>x.Name=="ObjectScriptsObjects").SelectedItem?.ToString()??"").Contains(a.Id.ToString("N")[..8],StringComparison.Ordinal))
                        throw new Exception("Inspector menu selected the wrong object.");
                    if(childName is not null)
                    {
                        await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name==childName),"Direct catalogue did not open: "+childName);
                        var nested=form.OwnedWindows.Single(w=>w.IsVisible&&w.Name==childName);
                        if(itemName=="InspectorLogicReadyScripts")
                        {
                            var source=nested.GetLogicalDescendants().OfType<ComboBox>().Single(x=>x.Name=="ObjectScriptLibrarySource");
                            var purposes=nested.GetLogicalDescendants().OfType<ComboBox>().Single(x=>x.Name=="ObjectScriptLibraryPurpose");
                            var rows=nested.GetLogicalDescendants().OfType<ListBox>().Single(x=>x.Name=="ObjectScriptLibraryList");
                            await Until(()=>rows.Items.Count>0&&purposes.IsVisible,
                                "Direct ready script catalogue did not load.");
                            if(source.IsVisible||source.SelectedIndex!=1||rows.Items.Cast<ProjectObjectScriptLibrary.Entry>().Any(e=>!e.IsBuiltIn)||
                                !rows.Items.Cast<ProjectObjectScriptLibrary.Entry>().Any(e=>e.File=="visibility-toggle"))
                                throw new Exception("Direct ready catalogue offered local scripts or lost purpose filter.");
                        }
                        nested.Close(null);
                    }
                    else
                    {
                        var title=form.GetLogicalDescendants().OfType<TextBox>().Single(x=>x.Name=="RuleTitle");
                        await Until(()=>title.IsFocused,"Create rule shortcut did not focus the editable title.");
                    }
                }
                finally
                {
                    foreach(var nested in form.OwnedWindows.Where(w=>w.IsVisible).ToArray())nested.Close(null);
                    form.Close(null);graph.Close(false);
                }
                await Until(()=>!_confirming,"Inspector direct logic session did not finish.");
                Unchanged();
            }
            await CheckDirect("InspectorLogicCreate",null);
            await CheckDirect("InspectorLogicReadyRules","RuleRecipesWindow");
            await CheckDirect("InspectorLogicMechanics","MechanicRecipesWindow");
            await CheckDirect("InspectorLogicLibrary","ObjectScriptLibraryWindow");
            await CheckDirect("InspectorLogicReadyScripts","ObjectScriptLibraryWindow");
            // The sticky label identifies the current object, not a partially typed unpublished rename.
            SelectedObjectNameInput.Text = "Unapplied name";
            if (InspectorHeaderName.Text != a.Name) throw new Exception("Header showed unpublished name.");
            SelectedObjectNameInput.Text = a.Name;
            Click(ObjectEnabledInput); Unchanged(); // no-op direct click must not manufacture history

            Click(InspectorHeaderVisibility);
            if (!_hiddenObjects.Contains(a.Id) || !Entity(a.Id).Enabled ||
                !Equals(InspectorHeaderVisibility.Content, EditorLocalization.Get("RevealObjects")))
                throw new Exception("Inspector visibility confused runtime activity.");
            Click(InspectorHeaderLock);
            if (!_fixedObjects.Contains(a.Id) || InspectorHeaderEnabled.IsEnabled || ObjectEnabledInput.IsEnabled ||
                !Equals(InspectorHeaderLock.Content, EditorLocalization.Get("UnlockObjects")))
                throw new Exception("Inspector activity remained editable on locked object.");
            // A disabled control can be invoked programmatically; both old and new paths must restore the actual state.
            ObjectEnabledInput.IsChecked = false; Click(ObjectEnabledInput);
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (ObjectEnabledInput.IsChecked != true || InspectorHeaderEnabled.IsChecked != true ||
                !Entity(a.Id).Enabled) throw new Exception("Locked inspector activity bypassed or displayed stale state.");
            Unchanged();
            await Task.Delay(100); CaptureTestWindow(this, "inspector-selection-header");
            Click(InspectorHeaderLock); Click(InspectorHeaderVisibility);
            if (_fixedObjects.Contains(a.Id) || _hiddenObjects.Contains(a.Id) || !InspectorHeaderEnabled.IsEnabled ||
                !ObjectEnabledInput.IsEnabled) throw new Exception("Inspector view toggles failed to restore.");
            Unchanged();

            // Authored activity changes exactly once and both entry points follow undo/redo.
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (Entity(a.Id).Enabled || InspectorHeaderEnabled.IsChecked != false || ObjectEnabledInput.IsChecked != false ||
                !UndoMenu.IsEnabled || RedoMenu.IsEnabled || !ReferenceEquals(Entity(b.Id), baseline.Entities[1]))
                throw new Exception("Sticky activity did not affect only the selected object.");
            var disabled = _currentScene!;
            Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(disabled, _currentScene)) throw new Exception("Repeated sticky activity recorded a no-op.");
            MoveHistory(false); Unchanged();
            if (InspectorHeaderEnabled.IsChecked != true || ObjectEnabledInput.IsChecked != true)
                throw new Exception("Activity controls not synchronized after Undo.");
            MoveHistory(true);
            if (!ReferenceEquals(disabled, _currentScene) || InspectorHeaderEnabled.IsChecked != false ||
                ObjectEnabledInput.IsChecked != false) throw new Exception("Activity controls not synchronized after Redo.");
            ObjectEnabledInput.IsChecked = true; Click(ObjectEnabledInput);
            if (!Entity(a.Id).Enabled || InspectorHeaderEnabled.IsChecked != true)
                throw new Exception("Original activity control failed to synchronize.");

            RefreshHierarchy(selectionIds: [a.Id, b.Id]);
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || AddParameter.IsVisible || InspectorHeaderName.Text != EditorLocalization.Format("InspectorHeaderGroupCount", 2))
                throw new Exception("Group selection header incorrect.");
            var groupBefore = _currentScene;
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(groupBefore, _currentScene)) throw new Exception("Hidden single-object header edited group.");
            RefreshHierarchy();
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || AddParameter.IsEffectivelyVisible || !InspectorNoSelectionText.IsVisible || !string.IsNullOrEmpty(InspectorHeaderName.Text))
                throw new Exception("Empty selection exposed stale header state.");
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Inspector activity wrote files before explicit save.");
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}
