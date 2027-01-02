using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show the actual authored selection, not the uncommitted text in a lower inspector field.</summary>
    private void RefreshInspectorHeader(ForgeSceneEntity[] selected)
    {
        // Keep component discovery and filtering above the scroll region, but never offer an
        // object-specific component action when there is no unique authoring target.
        InspectorNoSelectionText.IsVisible = selected.Length == 0;
        InspectorMaterialRow.IsVisible=selected.Length==1;
        InspectorEmptyCreate.ContextMenu?.Close();InspectorEmptyCreate.ContextMenu=null;
        InspectorEmptyActions.IsVisible=selected.Length==0&&_currentProject is not null&&_currentScene is not null;
        InspectorEmptyCount.Text=_currentScene is {} current&&current.Entities.Length>0
            ?EditorLocalization.Format("InspectorEmptySceneCount",current.Entities.Length):EditorLocalization.Get("InspectorEmptyClearScene");
        InspectorEmptyFind.IsVisible=_currentScene?.Entities.Length>0;
        InspectorEmptyMap.IsVisible=_currentScene is {} mapScene&&ScenePrimitives3D.Read(mapScene).Length==0;
        InspectorSearchBar.IsVisible=StudioInspectorFilterToggle.IsVisible=selected.Length==1;
        InspectorComponentBar.IsVisible=selected.Length>0;
        AddParameter.IsVisible = selected.Length == 1;
        if (selected.Length == 0) InspectorSectionToolsToggle.IsChecked = false;
        if (selected.Length != 1)
        {
            InspectorHeaderName.Text = selected.Length > 1
                ? EditorLocalization.Format("InspectorHeaderGroupCount", selected.Length) : "";
            ToolTip.SetTip(InspectorHeaderName, null);
            InspectorHeaderActions.IsVisible = false;
            InspectorReadyAppearance.IsVisible = InspectorReadyAppearance.IsEnabled = false;
            RefreshObjectResourceSourceAction(null);
            InspectorObjectScripts.IsVisible = InspectorObjectScripts.IsEnabled = false;
            ResetInspectorOwnedRules();
            InspectorLogicActions.IsVisible = InspectorLogicAdd.IsVisible = InspectorLogicAdd.IsEnabled = false;
            InspectorHeaderEnabled.IsEnabled = InspectorHeaderVisibility.IsEnabled = InspectorHeaderLock.IsEnabled = false;
            return;
        }

        var entity = selected[0];
        if(_inspectorRuleTarget is {} oldTarget &&
            (oldTarget.Owner!=entity.Id||oldTarget.Scene!=_currentScene?.SceneId||
             oldTarget.ProjectFile!=_currentProject?.ProjectFilePath))ResetInspectorOwnedRules();
        InspectorHeaderName.Text = entity.Name;
        ToolTip.SetTip(InspectorHeaderName, entity.Name + " · " + entity.Id.ToString("D"));
        InspectorHeaderActions.IsVisible = true;
        RefreshObjectResourceSourceAction(entity);
        InspectorObjectScripts.IsVisible = InspectorObjectScripts.IsEnabled = true;
        InspectorLogicActions.IsVisible = InspectorLogicAdd.IsVisible = InspectorLogicAdd.IsEnabled = true;
        RefreshSingleRuntimeControls(entity);
        bool hidden = _hiddenObjects.Contains(entity.Id), locked = _fixedObjects.Contains(entity.Id);
        InspectorHeaderVisibility.Content = EditorLocalization.Get(hidden ? "RevealObjects" : "HideObjects");
        InspectorHeaderLock.Content = EditorLocalization.Get(locked ? "UnlockObjects" : "LockObjects");
        InspectorHeaderVisibility.IsEnabled = InspectorHeaderLock.IsEnabled = true;
        // A sprite-less object exposes its next natural authoring action without opening another inspector section.
        InspectorReadyAppearance.IsVisible = ForgeSceneSprite2D.ReadAssetPath(entity) is null &&
            SceneSpriteAnimation.Read(entity) is null && _currentScene is {} scene && ScenePrimitives3D.Read(scene).Length==0;
        InspectorReadyAppearance.IsEnabled = InspectorReadyAppearance.IsVisible && !locked;
        ToolTip.SetTip(InspectorHeaderVisibility, EditorLocalization.Get(hidden ? "InspectorHeaderShowHelp" : "InspectorHeaderHideHelp"));
        ToolTip.SetTip(InspectorHeaderLock, EditorLocalization.Get(locked ? "InspectorHeaderUnlockHelp" : "InspectorHeaderLockHelp"));
    }

    /// <summary>Offer concrete entry points when nothing is selected; every action reuses its existing guarded workflow.</summary>
    private void OnInspectorEmptyActionClick(object? sender,RoutedEventArgs args)
    {
        if(!CanOpenViewportAuthoringTools()||SelectedIds().Length!=0)return;
        if(sender==InspectorEmptyCreate)
        {
            if(CreateViewportCreationMenu() is not {} menu)return;
            InspectorEmptyCreate.ContextMenu=menu;menu.Open(InspectorEmptyCreate);
        }
        else if(sender==InspectorEmptyAssets)OnFloatingResourceBrowserClick(this,args);
        else if(sender==InspectorEmptyFind&&_currentScene?.Entities.Length>0)OnSceneObjectFinderClick(this,args);
        else if(sender==InspectorEmptyMap&&CanOpenSceneOverview())OnSceneOverviewClick(this,args);
    }

    /// <summary>Keep both runtime checkboxes in sync without writing history or resetting other inspector inputs.</summary>
    private void RefreshSingleRuntimeControls(ForgeSceneEntity entity)
    {
        bool writable = !_fixedObjects.Contains(entity.Id);
        InspectorHeaderEnabled.IsChecked = ObjectEnabledInput.IsChecked = entity.Enabled;
        InspectorHeaderEnabled.IsEnabled = ObjectEnabledInput.IsEnabled = writable;
    }

    /// <summary>Resolve the current single object only while the scene and editor interaction are stable.</summary>
    private bool TryInspectorHeaderTarget(out ForgeSceneManifest scene, out ForgeSceneEntity entity)
    {
        scene = null!; entity = null!;
        if (!CanUseResources() || _currentScene is not { } current || _selectedEntityId is not Guid id ||
            _groupSelection.Length > 1 || _isPanning || _brushStroke is not null || _eraseOperation is not null ||
            _dockPointer is not null || current.Entities.FirstOrDefault(e => e.Id == id) is not { } selected)
            return false;
        scene = current; entity = selected;
        return true;
    }

    /// <summary>Open the shared visual graph and exact object navigator, never guessing an object from its name.</summary>
    private async void OnInspectorObjectScriptsClick(object? sender, RoutedEventArgs args)
    {
        if (_hierarchyDrag is not null || !TryInspectorHeaderTarget(out _, out var entity)) return;
        await ShowSceneGraphAsync(initialObject: entity.Id);
    }

    /// <summary>Discover rule creation and reusable catalogues directly on a single selected object.</summary>
    private void OnInspectorLogicAddClick(object? sender, RoutedEventArgs args)
    {
        if (_hierarchyDrag is not null || !TryInspectorHeaderTarget(out var scene, out var entity)) return;
        var menu=new ContextMenu();
        foreach(var item in InspectorLogicChoices(scene,entity))menu.Items.Add(item);
        InspectorLogicAdd.ContextMenu=menu;menu.Open(InspectorLogicAdd);
    }

    /// <summary>One set of exact object-script starts shared by the inspector and viewport.</summary>
    private IReadOnlyList<MenuItem> InspectorLogicChoices(ForgeSceneManifest scene,ForgeSceneEntity entity,Func<bool>? stillAvailable=null)
    {
        var items=new List<MenuItem>();
        void Add(string name,string label,GraphEditorWindow.ObjectScriptStart start)
        {
            var item=new MenuItem{Name=name,Header=EditorLocalization.Get(label)};
            item.Click+=async(_,_)=>
            {
                // A stale menu must not bind a template to a different object or unsaved scene.
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await ShowSceneGraphAsync(initialObject:entity.Id,initialObjectStart:start);
            };
            items.Add(item);
        }
        if(CanOpenGameSystems()&&ScenePrimitives3D.Read(scene).Length==0)
        {
            var systems=new MenuItem{Name="InspectorLogicGameSystems",Header=ProjectItems.L("Игровые системы объекта…","Object game systems…")};
            systems.Click+=async(_,_)=>{
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenGameSystemsAsync(actual.Id);
            };
            items.Add(systems);
        }
        // The user selects an interaction source before opening the existing dialogue editor; no raw HUD bindings.
        if(scene.Entities.Any(e=>e.Id==ScenePlayer.Read(scene).Id)&&entity.Id!=ScenePlayer.Read(scene).Id&&entity.Enabled&&
            entity.PrefabInstance is null&&!_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&ScenePrimitives3D.Read(scene).Length==0)
        {
            var dialogue=new MenuItem{Name="InspectorLogicDialogue",Header=EditorLocalization.Get("ObjectDialogueTitle")};
            void StartDialogue(string name,string label,bool click)
            {
                var item=new MenuItem{Name=name,Header=EditorLocalization.Get(label)};
                item.Click+=async(_,_)=>{
                    if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                        !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                    await OpenObjectDialogueAsync(scene,entity,click);
                };
                dialogue.Items.Add(item);
            }
            if(SceneHud.Elements(scene).Any(h=>h.Screen=="Dialogue "+entity.Id.ToString("N")))
            {
                var edit=new MenuItem{Name="InspectorDialogueEdit",Header=ProjectItems.L("Изменить диалог…","Edit dialogue…")};
                edit.Click+=async(_,_)=>{
                    if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                        !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                    await OpenObjectDialogueAsync(scene,entity,true);
                };
                // There is one existing linked dialogue: expose its existing edit command directly.
                // New dialogue creation still needs a choice of two genuinely different start modes.
                items.Add(edit);
            }
            else
            {
                StartDialogue("InspectorDialogueClick","ObjectDialogueClick",true);
                StartDialogue("InspectorDialogueEnter","ObjectDialogueEnter",false);
                items.Add(dialogue);
            }
            var shop=new MenuItem{Name="InspectorLogicShop",Header=ProjectItems.L("Настроить торговца…","Set up shop…")};
            shop.Click+=async(_,_)=>{
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenObjectShopAsync(scene,entity);
            };
            items.Add(shop);
            bool defeatLoot=LootAuthoring.IsDefeatSource(entity);
            if(defeatLoot||CollectibleScriptSettings.SupportsEntity(entity,true)&&!SceneTriggerZone2D.Read(entity).HasValue)
            {
                var loot=new MenuItem{Name="InspectorLogicLoot",Header=defeatLoot?ProjectItems.L("Награда за поражение / разрушение…","Defeat / destruction reward…"):
                    ProjectItems.L("Настроить случайную добычу…","Set up random loot…")};
                loot.Click+=async(_,_)=>
                {
                    if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                        !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                    await OpenObjectLootAsync(scene,entity);
                };
                items.Add(loot);
            }
        }
        if(ScenePlayer.Read(scene).Id==entity.Id&&ConsumableRecipeSettings.HasPlayer(scene)&&entity.Enabled&&
            entity.PrefabInstance is null&&!_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&ScenePrimitives3D.Read(scene).Length==0)
        {
            var gear=new MenuItem{Name="InspectorLogicGear",Header=ProjectItems.L("Настроить экипировку…","Set up equipment…")};
            gear.Click+=async(_,_)=>
            {
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenPlayerGearAsync(scene,entity);
            };
            items.Add(gear);
            var quest=new MenuItem{Name="InspectorLogicQuest",Header=ProjectItems.L("Создать цепочку задания…","Create quest chain…")};
            quest.Click+=async(_,_)=>
            {
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenProjectQuestAsync(scene,entity);
            };
            items.Add(quest);
            var questScreens=ProjectQuestEdit.NamedScreens(scene);
            if(questScreens.Length>0)
            {
                MenuItem EditQuest(string screen,string label)
                {
                    var item=new MenuItem{Header=label};
                    item.Click+=async(_,_)=>{
                        if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                            !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                        await OpenProjectQuestEditAsync(scene,entity,screen);
                    };
                    return item;
                }
                if(questScreens.Length==1)
                {
                    var (screen,label)=questScreens[0];
                    var item=EditQuest(screen,label==screen[6..]?ProjectItems.L("Настроить готовое задание…","Edit existing quest…"):
                        ProjectItems.L("Настроить задание: ","Edit quest: ")+label+"…");
                    item.Name="InspectorQuestEdit";items.Add(item);
                }
                else
                {
                    var edits=new MenuItem{Name="InspectorQuestEdit",Header=ProjectItems.L("Настроить готовое задание","Edit existing quest")};
                    foreach(var (screen,label) in questScreens)edits.Items.Add(EditQuest(screen,label));
                    items.Add(edits);
                }
            }

        }
        if (SceneNpcHealth2D.Read(entity).HasValue||SceneNpcHealth2D.Supports(entity))
        {
            var health=new MenuItem{Name="InspectorLogicNpcHealth",Header=ProjectItems.L("Здоровье NPC…","NPC health…")};
            health.Click+=async(_,_)=>{
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenNpcHealthAsync(scene,entity);
            };
            items.Add(health);
        }
        if (SceneBreakable2D.Read(entity).HasValue || SceneBox2D.Read(entity) is { IsTrigger:false, Dynamic:false, Moving:false, OneWay:false })
        {
            var breakable=new MenuItem{Name="InspectorLogicBreakable",Header=ProjectItems.L("Разрушаемый объект…","Breakable object…")};
            breakable.Click+=async(_,_)=>{
                if(stillAvailable?.Invoke()==false||_hierarchyDrag is not null||!TryInspectorHeaderTarget(out var actualScene,out var actual)||
                    !ReferenceEquals(scene,actualScene)||actual.Id!=entity.Id)return;
                await OpenObjectBreakableAsync(scene,entity);
            };
            items.Add(breakable);
        }
        Add("InspectorLogicCreate","InspectorLogicCreate",GraphEditorWindow.ObjectScriptStart.Rule);
        Add("InspectorLogicReadyRules","InspectorLogicReadyRules",GraphEditorWindow.ObjectScriptStart.Recipes);
        Add("InspectorLogicMechanics","InspectorLogicMechanics",GraphEditorWindow.ObjectScriptStart.Mechanics);
        Add("InspectorLogicReadyScripts","ObjScriptReadyDirect",GraphEditorWindow.ObjectScriptStart.ReadyLibrary);
        Add("InspectorLogicLibrary","InspectorLogicLibrary",GraphEditorWindow.ObjectScriptStart.Library);
        return items;
    }

    /// <summary>Use the same guarded authoring command for the sticky and original activity checkboxes.</summary>
    private void OnInspectorHeaderEnabledClick(object? sender, RoutedEventArgs args) =>
        SetSingleObjectRuntimeEnabled(InspectorHeaderEnabled.IsChecked == true);

    /// <summary>Only a validated change of runtime activity records history; locked or no-op attempts resynchronize.</summary>
    private void SetSingleObjectRuntimeEnabled(bool enabled)
    {
        if (!TryInspectorHeaderTarget(out var scene, out var entity) || _fixedObjects.Contains(entity.Id))
        {
            // A disabled/programmatically clicked checkbox can still change its own display; restore actual state.
            if (_selectedEntityId is Guid id && _currentScene?.Entities.FirstOrDefault(e => e.Id == id) is { } actual)
                RefreshSingleRuntimeControls(actual);
            if (_selectedEntityId is Guid locked && _fixedObjects.Contains(locked))
                SetStatus(EditorLocalization.Get("ProtectedSelection"));
            return;
        }
        if (entity.Enabled == enabled) { RefreshSingleRuntimeControls(entity); return; }
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item =>
            item.Id == entity.Id ? item with { Enabled = enabled } : item).ToArray() };
        RefreshHierarchy(entity.Id);
        Log($"Object {(enabled ? "enabled" : "disabled")}: {entity.Id}");
        SetStatus(EditorLocalization.Get("InspectorHeaderRuntimeChanged"));
    }

    /// <summary>Reuse editor-only visibility and protection commands; never confuse them with runtime activity.</summary>
    private void OnInspectorHeaderViewStateClick(object? sender, RoutedEventArgs args)
    {
        if (!TryInspectorHeaderTarget(out _, out _)) return;
        if (sender == InspectorHeaderVisibility) OnViewStateClick(VisibilityButton, args);
        else if (sender == InspectorHeaderLock) OnViewStateClick(LockButton, args);
    }
}
