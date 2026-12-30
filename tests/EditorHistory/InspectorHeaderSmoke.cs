using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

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
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Sticky inspector presentation changed authored data or history.");
        }

        try
        {
            ApplyPanelProfile(savedLayout with { Right = 255, Inspector = true });
            RefreshHierarchy(a.Id);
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
            // The object action uses the ordinary graph session and selects B, not the first row A.
            RefreshHierarchy(b.Id);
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
                            var originalGraph=graph.ObjectScriptDocumentForSmoke;
                            static T Find<T>(Control owner,string name) where T:Control=>
                                owner.GetLogicalDescendants().OfType<T>().Single(c=>c.Name==name);
                            async Task<Window> Review(Window picker,string id)
                            {
                                Find<TextBox>(picker,"ObjectScriptLibrarySearch").Text=id;
                                await Until(()=>Find<ListBox>(picker,"ObjectScriptLibraryList").Items.Count==1&&
                                    Find<Button>(picker,"ObjectScriptLibraryConfirm").IsEnabled,"Ready script not selectable: "+id);
                                Click(Find<Button>(picker,"ObjectScriptLibraryConfirm"));
                                await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),
                                    "Ready script review did not open.");
                                return form.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
                            }
                            var review=await Review(nested,"visibility-toggle");
                            var toggle=Find<CheckBox>(review,"ObjectScriptValue0");
                            if(toggle.IsChecked!=true)throw new Exception("Ready boolean parameter did not preserve default.");
                            toggle.IsChecked=false;
                            await Until(()=>Find<Button>(review,"ObjectScriptAttachConfirm").IsEnabled,"Ready boolean value invalid.");
                            Click(review.GetLogicalDescendants().OfType<Button>().Single(btn=>Equals(btn.Content,EditorLocalization.Get("ObjScriptDefaults"))));
                            if(toggle.IsChecked!=true)throw new Exception("Ready boolean reset failed.");
                            review.Close(null);
                            await Until(()=>Find<Button>(form,"ObjectScriptReadyAttach").IsEnabled,"Ready review cancellation did not return.");
                            if(!ReferenceEquals(originalGraph,graph.ObjectScriptDocumentForSmoke))throw new Exception("Ready parameter review changed graph before confirmation.");
                            Click(Find<Button>(form,"ObjectScriptReadyAttach"));
                            await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Ready script shortcut did not reopen.");
                            nested=form.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
                            review=await Review(nested,"movement-color");
                            var color=review.GetLogicalDescendants().OfType<TextBox>().Single(c=>c.Name?.StartsWith("ObjectScriptValue")==true&&c.Text=="#6CE3AD");
                            var preview=Find<Border>(review,color.Name+"Preview");
                            color.Text="#BAD";
                            await Until(()=>!Find<Button>(review,"ObjectScriptAttachConfirm").IsEnabled,"Invalid tint accepted.");
                            color.Text="#F45959";
                            await Until(()=>Find<Button>(review,"ObjectScriptAttachConfirm").IsEnabled&&
                                preview.Background is Avalonia.Media.ISolidColorBrush brush&&brush.Color==Avalonia.Media.Color.Parse("#F45959"),
                                "Valid tint or exact preview rejected.");
                            Click(Find<Button>(review,"ObjectScriptAttachConfirm"));
                            await Until(()=>!form.IsVisible&&!ReferenceEquals(originalGraph,graph.ObjectScriptDocumentForSmoke),"Ready color script did not attach.");
                            if(!graph.ObjectScriptDocumentForSmoke.Variables.Any(v=>v.DefaultValue?.GetInt32()==0xF45959)||
                                !graph.ObjectScriptDocumentForSmoke.Variables.Any(v=>v.DefaultValue?.GetInt32()==0xFFFFFF))
                                throw new Exception("Ready color input lost exact numeric values.");
                            Click(graph.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
                            await Until(()=>ReferenceEquals(originalGraph,graph.ObjectScriptDocumentForSmoke),"Ready color attachment was not one Undo.");
                        }
                        else nested.Close(null);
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
                    if(form.IsVisible)form.Close(null);graph.Close(false);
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
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || InspectorHeaderName.Text != EditorLocalization.Format("InspectorHeaderGroupCount", 2))
                throw new Exception("Group selection header incorrect.");
            var groupBefore = _currentScene;
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(groupBefore, _currentScene)) throw new Exception("Hidden single-object header edited group.");
            RefreshHierarchy();
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || !string.IsNullOrEmpty(InspectorHeaderName.Text))
                throw new Exception("Empty selection exposed stale header state.");
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Inspector activity wrote files before explicit save.");
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}
