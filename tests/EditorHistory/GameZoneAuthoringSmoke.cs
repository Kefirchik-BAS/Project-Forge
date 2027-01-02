using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Use the actual game object wizard to author health, retry and exact multi-level transitions.</summary>
    private async Task VerifyGameZoneAuthoringAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<350&&!done();i++)await Task.Delay(20);
            if(!done())throw new Exception(error);
        }
        VerifyIndependentTriggerZoneRuntime(root.FullName);
        VerifyIndependentZonePairBindings();
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1")
            VerifyIndependentZonePairRuntime(root.FullName);
        var project=await _projectService.CreateAsync(root.FullName,"Game zones");
        var first=await _projectService.CreateSceneAsync(project,"Level A");
        await _projectService.SaveSceneAsync(project,first with{Name="Twin"});
        await ShowProjectAsync(project);project=_currentProject!;
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string[] Images()=>Directory.GetFiles(Path.Combine(directory,"Assets","Sprites"),"*.png").Order(StringComparer.Ordinal).ToArray();
        async Task<Window> Open(GameObjectRole role,string name,int x,int y=0)
        {
            await Until(()=>CanCreatePrototypeShape(),"Game zone wizard unavailable.");
            OnGameObjectWizardClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Game object wizard did not open.");
            var dialog=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
            var list=Find<ListBox>(dialog,"GameObjectRolePicker");
            list.SelectedItem=list.Items.OfType<GameObjectChoice>().Single(c=>c.Role==role);
            Find<TextBox>(dialog,"GameObjectName").Text=name;
            Find<TextBox>(dialog,"GameObjectX").Text=x.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Find<TextBox>(dialog,"GameObjectY").Text=y.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Find<TextBox>(dialog,"GameObjectWidth").Text="32";Find<TextBox>(dialog,"GameObjectHeight").Text="32";
            return dialog;
        }
        async Task<ForgeSceneEntity> Create(Window dialog,string name)
        {
            int count=_currentScene!.Entities.Length;
            await Until(()=>Find<Button>(dialog,"GameObjectCreate").IsEnabled,"Game zone not ready: "+name);
            Click(Find<Button>(dialog,"GameObjectCreate"));
            await Until(()=>!dialog.IsVisible&&_currentScene!.Entities.Length==count+1,"Game zone not authored: "+name);
            return _currentScene!.Entities.Single(e=>e.Name==name);
        }
        // Start from a blocked ordinary intent on the empty scene, not from an undocumented menu.
        var emptyBefore=_currentScene!;
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Empty project systems missing.");
        var startup=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var startupRows=Find<ListBox>(startup,"GameSystemsRows");
        var startupSearch=Find<TextBox>(startup,"GameSystemsSearch");
        startupSearch.Text="NPC";
        startupRows.SelectedItem=startupRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.Npc});
        var setup=Find<Button>(startup,"GameSystemsPrerequisite");
        await Until(()=>setup.IsVisible&&!Find<Button>(startup,"GameSystemsOpen").IsEnabled,"Missing player did not lead to setup.");
        Click(setup);
        await Until(()=>startupRows.SelectedItem is ListBoxItem {Tag:GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.Player}}&&
            Find<Button>(startup,"GameSystemsOpen").IsEnabled,"Prerequisite did not navigate to real player setup.");
        if(!ReferenceEquals(emptyBefore,_currentScene)||!string.IsNullOrEmpty(startupSearch.Text))throw new Exception("Prerequisite changed scene or retained a blocking query.");
        Click(Find<Button>(startup,"GameSystemsOpen"));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Player setup did not open the ordinary object wizard.");
        var playerWizard=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
        if(Find<ListBox>(playerWizard,"GameObjectRolePicker").SelectedItem is not GameObjectChoice {Role:GameObjectRole.Player})
            throw new Exception("Player prerequisite opened the wrong role.");
        Find<TextBox>(playerWizard,"GameObjectName").Text="Runner";
        Find<TextBox>(playerWizard,"GameObjectX").Text="0";
        Find<TextBox>(playerWizard,"GameObjectY").Text="0";
        Find<TextBox>(playerWizard,"GameObjectWidth").Text="32";Find<TextBox>(playerWizard,"GameObjectHeight").Text="32";
        var player=await Create(playerWizard,"Runner");
        // Existing systems must navigate to the authored component, not spawn another object.
        async Task LocateExisting(GameSystemsWindow.SystemKind kind,ForgeSceneEntity entity)
        {
            var before=_currentScene!;RefreshHierarchy(player.Id);
            OnGameSystemsClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Existing object dashboard missing.");
            var dialog=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
            var row=Find<ListBox>(dialog,"GameSystemsRows");
            row.SelectedItem=row.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==kind);
            var picker=Find<ComboBox>(dialog,"GameSystemsTarget");
            var matched=picker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.Entity==entity.Id);
            if(!matched.LocateOnly||!matched.Available||!picker.Items.OfType<GameSystemsWindow.Target>().Any(t=>t.Entity is null&&!t.LocateOnly))
                throw new Exception("Existing object and new creation were not separated.");
            picker.SelectedItem=matched;Click(Find<Button>(dialog,"GameSystemsOpen"));
            await Until(()=>!dialog.IsVisible&&_selectedEntityId==entity.Id,"Existing object did not navigate to its exact identity.");
            if(!ReferenceEquals(before,_currentScene)||OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"))
                throw new Exception("Locating an authored object changed the scene or opened a generator.");
        }
        // New trigger zone route must open the correct role, and cancelling cannot publish a draft.
        var createdBefore=_currentScene!;
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Zone dashboard missing.");
        var zoneDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var zoneRows=Find<ListBox>(zoneDashboard,"GameSystemsRows");
        zoneRows.SelectedItem=zoneRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.TriggerZone});
        Click(Find<Button>(zoneDashboard,"GameSystemsOpen"));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Zone creation did not open.");
        var zoneWizard=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
        if(Find<ListBox>(zoneWizard,"GameObjectRolePicker").SelectedItem is not GameObjectChoice {Role:GameObjectRole.IndependentZone})
            throw new Exception("Zone setup opened the wrong role.");
        zoneWizard.Close();await Until(()=>!zoneWizard.IsVisible&&!_confirming,"Zone cancellation did not finish.");
        if(!ReferenceEquals(createdBefore,_currentScene))throw new Exception("Cancelled prerequisite created a zone.");
        // The dashboard exposes scene signals even before a custom graph exists; cancelling leaves the draft unchanged.
        var signalBefore=_currentScene!;
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Scene signal dashboard missing.");
        var gameSystems=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var systemRows=Find<ListBox>(gameSystems,"GameSystemsRows");
        systemRows.SelectedItem=systemRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.SceneSignals});
        Click(Find<Button>(gameSystems,"GameSystemsOpen"));
        await Until(()=>OwnedWindows.OfType<SceneSignalWindow>().Any(w=>w.IsVisible),"Scene signal wizard missing.");
        var signal=OwnedWindows.OfType<SceneSignalWindow>().Single(w=>w.IsVisible);
        var signalInput=Find<ComboBox>(signal,"SceneSignalInput");
        var signalAction=Find<ComboBox>(signal,"SceneSignalAction");signalAction.SelectedIndex=signalAction.Items.Count-1;
        signalInput.SelectedItem=signalInput.Items.OfType<SceneSignalInputChoice>().Single(i=>i.Input==new SceneSignalInput(SceneSignalInputKind.Key,"J",null));
        Click(Find<Button>(signal,"SceneSignalInputAdd"));
        await Until(()=>Find<Button>(signal,"SceneSignalApply").IsEnabled,"Signal input not accepted.");
        signal.UpdateLayout();await Task.Delay(130);CaptureTestWindow(signal,"prototype-game-scene-signals");
        Click(Find<Button>(signal,"SceneSignalCancel"));
        await Until(()=>!signal.IsVisible&&!_confirming,"Scene signal Cancel failed.");
        if(!ReferenceEquals(signalBefore,_currentScene))throw new Exception("Signal Cancel changed scene.");

        // First-game finish routes open the actual authored controls and presentation windows, not placeholders.
        async Task OpenFinishRoute(GameSystemsWindow.SystemKind kind,Type expected)
        {
            var before=_currentScene!;OnGameSystemsClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Finish route dashboard missing.");
            var page=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);var rows=Find<ListBox>(page,"GameSystemsRows");
            rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow row&&row.Kind==kind);
            Click(Find<Button>(page,"GameSystemsOpen"));
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.GetType()==expected),"Finish route did not open "+expected.Name);
            var opened=OwnedWindows.Single(w=>w.IsVisible&&w.GetType()==expected);opened.Close();
            await Until(()=>!opened.IsVisible&&!_controlMapBusy,"Finish route did not close.");
            if(!ReferenceEquals(before,_currentScene))throw new Exception("Cancelled finish route changed the scene.");
        }
        await OpenFinishRoute(GameSystemsWindow.SystemKind.Controls,typeof(SceneControlMapWindow));
        await OpenFinishRoute(GameSystemsWindow.SystemKind.Briefing,typeof(GameBriefingWindow));
        await OpenFinishRoute(GameSystemsWindow.SystemKind.Ending,typeof(GameEndingWindow));

        // A ready NPC must be an ordinary sprite with one real encounter behaviour, no physics body or duplicate graph.
        var beforeNpc=_currentScene!;
        var npcDialog=await Open(GameObjectRole.Npc,"Patrol character",900,900);
        var npcStop=Find<TextBox>(npcDialog,"GameObjectNpcStop");npcStop.Text="999";
        await Until(()=>!Find<Button>(npcDialog,"GameObjectCreate").IsEnabled,"Invalid NPC stop distance accepted.");
        npcStop.Text="20";Find<TextBox>(npcDialog,"GameObjectNpcPatrol").Text="75";
        if(Find<CheckBox>(npcDialog,"GameObjectNpcNavigation").IsChecked!=true)throw new Exception("Ready NPC navigation not enabled.");
        await Until(()=>Find<Button>(npcDialog,"GameObjectCreate").IsEnabled,"NPC settings failed to validate.");
        npcDialog.UpdateLayout();await Task.Delay(150);CaptureTestWindow(npcDialog,"prototype-game-npc-wizard");
        var npc=await Create(npcDialog,"Patrol character");
        var afterNpc=_currentScene!;
        if(SceneDecorBehaviour.Read(npc) is not {Mode:"encounter",Rate:75,StopDistance:20,NavigateTiles:true}||
            SceneBox2D.Read(npc).HasValue||!npc.Components.Any(c=>c.TypeId=="forge.sprite2d")||_selectedEntityId!=npc.Id)
            throw new Exception("NPC wizard did not create its real movement component and sprite.");
        await LocateExisting(GameSystemsWindow.SystemKind.Npc,npc);
        MoveHistory(false);if(!ReferenceEquals(beforeNpc,_currentScene))throw new Exception("NPC creation not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(afterNpc,_currentScene))throw new Exception("NPC redo changed the authored scene.");
        MoveHistory(false);

        var beforeTrigger=_currentScene!;
        var generic=await Open(GameObjectRole.Trigger,"Configurable zone",900,900);
        await Until(()=>Find<Button>(generic,"GameObjectCreateMechanic").IsEnabled&&Find<Button>(generic,"GameObjectCreateMechanic").IsVisible,
            "Direct mechanic configuration was not offered for a generic trigger.");
        Click(Find<Button>(generic,"GameObjectCreateMechanic"));
        await Until(()=>!generic.IsVisible&&OwnedWindows.OfType<MechanicsWindow>().Any(w=>w.IsVisible),
            "Create-and-configure did not open the ordinary mechanics catalog.");
        var mechanics=OwnedWindows.OfType<MechanicsWindow>().Single(w=>w.IsVisible);
        var created=_currentScene!;
        var genericEntity=created.Entities.Single(e=>e.Name=="Configurable zone");
        if(_selectedEntityId!=genericEntity.Id||SceneBox2D.Read(genericEntity) is not {IsTrigger:true,TriggerAction:0})
            throw new Exception("Mechanic catalog was not bound to the exact newly created trigger.");
        mechanics.Close(null);
        await Until(()=>!mechanics.IsVisible&&!_mechanicsOpening,"Mechanic catalog did not close.");
        if(!ReferenceEquals(created,_currentScene))throw new Exception("Cancelling configuration changed the trigger.");
        MoveHistory(false);
        if(!ReferenceEquals(beforeTrigger,_currentScene))throw new Exception("Generic trigger was not a single reversible creation.");
        // The invisible zone path creates no sprite asset or physical body, and uses the ordinary history.
        var beforeIndependent=_currentScene!;var originalImages=Images();
        var independentDialog=await Open(GameObjectRole.IndependentZone,"Invisible zone",850,880);
        if(!Find<Border>(independentDialog,"GameObjectZonePreview").IsVisible||
            Find<Image>(independentDialog,"GameObjectRolePreview").IsVisible)
            throw new Exception("Independent area did not have its own geometry preview.");
        var independent=await Create(independentDialog,"Invisible zone");
        if(SceneTriggerZone2D.Read(independent)!=new SceneTriggerZone2D(32,32)||
            SceneBox2D.Read(independent).HasValue||independent.Components.Any(c=>c.TypeId=="forge.sprite2d")||
            !originalImages.SequenceEqual(Images())||
            ForgeSceneTransform2D.Read(independent)!=new ForgeTransform2D(850,880,0,1,1))
            throw new Exception("Invisible trigger zone created a collider, sprite or wrong geometry.");
        await LocateExisting(GameSystemsWindow.SystemKind.TriggerZone,independent);
        // Open a selected zone's exact exit event and retain it while adding other sources.
        var zoneSignalBefore=_currentScene!;RefreshHierarchy(independent.Id);_ = OpenGameSystemsAsync(independent.Id);
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Scoped zone signal dashboard missing.");
        var scopedSignal=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var scopedRows=Find<ListBox>(scopedSignal,"GameSystemsRows");
        scopedRows.SelectedItem=scopedRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.SceneSignals});
        var zoneSourcePicker=Find<ComboBox>(scopedSignal,"GameSystemsTarget");
        var exactExit=new SceneSignalInput(SceneSignalInputKind.ZoneExit,null,independent.Id);
        if(zoneSourcePicker.Items.OfType<GameSystemsWindow.Target>().Any(t=>t.Entity!=independent.Id))throw new Exception("Scoped zone leaked another source.");
        zoneSourcePicker.SelectedItem=zoneSourcePicker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.SignalInput==exactExit);
        Click(Find<Button>(scopedSignal,"GameSystemsOpen"));
        await Until(()=>OwnedWindows.OfType<SceneSignalWindow>().Any(w=>w.IsVisible),"Exact exit signal wizard missing.");
        var exitSignal=OwnedWindows.OfType<SceneSignalWindow>().Single(w=>w.IsVisible);
        var lockedInputs=Find<ListBox>(exitSignal,"SceneSignalInputs");
        if(lockedInputs.Items.OfType<SceneSignalInputChoice>().Single().Input!=exactExit||Find<Button>(exitSignal,"SceneSignalInputRemove").IsEnabled)
            throw new Exception("Selected exit input was lost or removable.");
        Click(Find<Button>(exitSignal,"SceneSignalCancel"));await Until(()=>!exitSignal.IsVisible&&!_confirming,"Exit signal cancel failed.");
        if(!ReferenceEquals(zoneSignalBefore,_currentScene))throw new Exception("Scoped signal cancel changed scene.");
        // Existing ready world recipes are reached by their goal and the exact independent area, not a second generator.
        var guidedBefore=_currentScene!;RefreshHierarchy(independent.Id);OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Guided systems dashboard missing.");
        var guided=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);var guidedRows=Find<ListBox>(guided,"GameSystemsRows");
        var guidedSearch=Find<TextBox>(guided,"GameSystemsSearch");guidedSearch.Text="развилка";
        guidedRows.SelectedItem=guidedRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.ChoicePortal});
        if(Find<ComboBox>(guided,"GameSystemsTarget").SelectedItem is not GameSystemsWindow.Target {Available:false,Prerequisite:GameSystemsWindow.SystemKind.LevelMap})
            throw new Exception("Choice portal did not show missing destination prerequisite.");
        guidedSearch.Text="переключатель";
        guidedRows.SelectedItem=guidedRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.SharedSwitch});
        if(Find<ComboBox>(guided,"GameSystemsTarget").SelectedItem is not GameSystemsWindow.Target {Available:true} exact||exact.Entity!=independent.Id)
            throw new Exception("Shared switch failed to resolve the exact independent zone.");
        Click(Find<Button>(guided,"GameSystemsOpen"));
        await Until(()=>OwnedWindows.OfType<TriggerScriptPickerWindow>().Any(w=>w.IsVisible),"Shared switch did not open existing recipe.");
        var switchWizard=OwnedWindows.OfType<TriggerScriptPickerWindow>().Single(w=>w.IsVisible);
        var switchRecipe=Find<ComboBox>(switchWizard,"TriggerScriptRecipe");
        if(switchRecipe.IsEnabled||switchRecipe.SelectedIndex!=9)throw new Exception("Wrong guided switch recipe.");
        switchWizard.Close();await Until(()=>!switchWizard.IsVisible,"Shared switch cancellation did not finish.");
        if(!ReferenceEquals(guidedBefore,_currentScene))throw new Exception("Cancelled guided recipe changed scene.");
        MoveHistory(false);
        if(!ReferenceEquals(beforeIndependent,_currentScene))
            throw new Exception("Invisible trigger zone was not a single reversible creation.");

        // Add the second destination only after verifying the missing-destination prerequisite.
        // Later portal checks deliberately have two distinct scene IDs with equal names.
        var second=await _projectService.CreateSceneAsync(project,"Level B");
        await _projectService.SaveSceneAsync(project,second with{Name="Twin"});
        // Add an actual destination player with a fresh UUID and an independent camera, not an implicit cross-level copy.
        second=await _projectService.LoadSceneAsync(project,Path.GetFileName(second.SceneFilePath));
        var visitor=ForgeSceneTransform2D.Write(player with{Id=Guid.NewGuid(),Name="Arrival"},new ForgeTransform2D(0,0,0,.5,.5));
        await _projectService.SaveSceneAsync(project,new SceneCamera(visitor.Id,1).Write(
            new ScenePlayer(visitor.Id,160).Write(second with{Entities=[visitor]})));
        second=await _projectService.LoadSceneAsync(project,Path.GetFileName(second.SceneFilePath));
        var damageDialog=await Open(GameObjectRole.Damage,"Damage",100);
        Find<TextBox>(damageDialog,"GameObjectTriggerAmount").Text="101";
        await Until(()=>!Find<Button>(damageDialog,"GameObjectCreate").IsEnabled,"Out-of-range damage accepted.");
        Find<TextBox>(damageDialog,"GameObjectTriggerAmount").Text="37";
        var damaged=await Create(damageDialog,"Damage");
        var healDialog=await Open(GameObjectRole.Heal,"Heal",210);
        Find<TextBox>(healDialog,"GameObjectTriggerAmount").Text="20";
        var healed=await Create(healDialog,"Heal");
        var checkpointDialog=await Open(GameObjectRole.Checkpoint,"Checkpoint",320);
        var preserve=Find<CheckBox>(checkpointDialog,"GameObjectCheckpointHealth");
        await Until(()=>preserve.IsEffectivelyVisible&&preserve.IsChecked==false,"Checkpoint health control missing or not legacy default.");
        preserve.IsChecked=true;
        await Task.Delay(150);
        CaptureTestWindow(checkpointDialog,"prototype-game-checkpoint-health");
        var checkpoint=await Create(checkpointDialog,"Checkpoint");
        await LocateExisting(GameSystemsWindow.SystemKind.Checkpoint,checkpoint);
        var danger=await Create(await Open(GameObjectRole.Defeat,"Defeat",430,200),"Defeat");
        var beforePortal=_currentScene!;
        var beforeImages=Images();
        var beforeScene=File.ReadAllBytes(beforePortal.SceneFilePath);
        var portalDialog=await Open(GameObjectRole.Portal,"Portal",430);
        var destinations=Find<ComboBox>(portalDialog,"GameObjectPortalDestination");
        await Until(()=>destinations.Items.Count==2,"Level destination list failed.");
        if(destinations.SelectedIndex!=-1||Find<Button>(portalDialog,"GameObjectCreate").IsEnabled)
            throw new Exception("A portal target was chosen implicitly.");
        var reviewed=destinations.Items.OfType<GamePortalTarget>().Single(t=>t.Id==second.SceneId);
        if(!reviewed.PlayerReady||!reviewed.CameraReady||destinations.Items.OfType<GamePortalTarget>().Count(t=>t.Name=="Twin")!=2)
            throw new Exception("Portal destination player/camera or duplicate scene names misrepresented.");
        destinations.SelectedItem=reviewed;
        await Until(()=>Find<Button>(portalDialog,"GameObjectCreate").IsEnabled,"Explicit exact portal target rejected.");
        await Until(()=>Find<TextBlock>(portalDialog,"GameObjectPortalStatus").IsEffectivelyVisible&&
            Find<TextBlock>(portalDialog,"GameObjectPortalStatus").Text!.Contains(second.SceneId.ToString("D"),StringComparison.Ordinal),
            "Portal review did not display the exact destination.");
        await Task.Delay(120);
        CaptureTestWindow(portalDialog,"prototype-game-portal-review");
        // Replace a real reviewed level revision before confirming; ordinary save must not overwrite the source or import art.
        await _projectService.SaveSceneAsync(project,second with{Name="Changed destination"});
        Click(Find<Button>(portalDialog,"GameObjectCreate"));
        await Until(()=>!portalDialog.IsVisible&&StatusText.Text==EditorLocalization.Get("GameObjectPortalStale"),
            "A reviewed but changed destination was not blocked.");
        if(!ReferenceEquals(beforePortal,_currentScene)||!Images().SequenceEqual(beforeImages)||
            !File.ReadAllBytes(beforePortal.SceneFilePath).SequenceEqual(beforeScene))
            throw new Exception("Stale portal selection mutated the source scene or resource directory.");
        portalDialog=await Open(GameObjectRole.Portal,"Portal",430);
        destinations=Find<ComboBox>(portalDialog,"GameObjectPortalDestination");
        await Until(()=>destinations.Items.Count==2,"Refreshed portal target list failed.");
        destinations.SelectedItem=destinations.Items.OfType<GamePortalTarget>().Single(t=>t.Id==second.SceneId);
        var portal=await Create(portalDialog,"Portal");
        var authored=_currentScene!;
        if(SceneBox2D.Read(damaged) is not {IsTrigger:true,TriggerAction:4,TriggerAmount:37}||
            SceneBox2D.Read(healed) is not {IsTrigger:true,TriggerAction:5,TriggerAmount:20}||
            SceneBox2D.Read(checkpoint) is not {IsTrigger:true,TriggerAction:6,PreserveCheckpointHealth:true}||
            SceneBox2D.Read(danger) is not {IsTrigger:true,TriggerAction:2}||
            SceneBox2D.Read(portal) is not {IsTrigger:true,TriggerAction:7} box||box.TargetScene!=second.SceneId)
            throw new Exception("Wizard zones did not author exact native trigger components.");
        MoveHistory(false);
        if(!ReferenceEquals(beforePortal,_currentScene))throw new Exception("Portal creation was not one Undo.");
        MoveHistory(true);
        if(!ReferenceEquals(authored,_currentScene))throw new Exception("Portal redo changed its identity.");
        // A separate run verifies actual loss and recovery at the configured checkpoint.
        PreviewCheckpoint restored;
        using(var world=EngineRuntimeService.StartScene(directory,authored.Entities.Where(e=>e.Id!=portal.Id).ToArray(),player,160,"WASD"))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            world.SetMovementKey(3,true);for(int i=0;i<161;i++)world.Step();world.SetMovementKey(3,false);
            world.SetMovementKey(2,true);for(int i=0;i<115&&!world.GameEnded;i++)world.Step();world.SetMovementKey(2,false);
            if(!world.GameLost||world.RetryCheckpoint is not {Health:83} saved||saved.Zone!=checkpoint.Id)
                throw new Exception("Defeat did not preserve the authored retry checkpoint and health.");
            var disk=GameCheckpointPersistence.Capture(project.ProjectId,authored.SceneId,saved);
            var decoded=ProjectForge.Gameplay.CheckpointSaveCodec.Decode(
                ProjectForge.Gameplay.CheckpointSaveCodec.Encode(disk,project.ProjectId),project.ProjectId);
            (_,restored)=GameCheckpointPersistence.Restore(project.ProjectId,[authored],decoded);
        }
        // The native ABI permits exactly one live world per process. Dispose before restoring.
        using(var retry=EngineRuntimeService.StartScene(directory,authored.Entities,player,160,"WASD",restored))
        {
            if(retry.PlayerHealth!=83||retry.CaptureCheckpoint()?.Health!=83)
                throw new Exception("Checkpoint load did not restore captured health.");
        }
        using(var legacy=EngineRuntimeService.StartScene(directory,authored.Entities,player,160,"WASD",restored with{Health=null}))
        {
            if(legacy.PlayerHealth!=100||legacy.CaptureCheckpoint()?.Health is not null)
                throw new Exception("Legacy checkpoint must retain full health.");
        }
        if(!await SaveCurrentAsync())throw new Exception("Authored gameplay zone save failed.");
        var reloaded=await _projectService.LoadSceneAsync(project,Path.GetFileName(authored.SceneFilePath));
        if(SceneBox2D.Read(reloaded.Entities.Single(e=>e.Id==portal.Id))?.TargetScene!=second.SceneId||
            SceneBox2D.Read(reloaded.Entities.Single(e=>e.Id==damaged.Id))?.TriggerAmount!=37||
            SceneBox2D.Read(reloaded.Entities.Single(e=>e.Id==checkpoint.Id))?.PreserveCheckpointHealth!=true)
            throw new Exception("Authored gameplay zone save round trip changed its values.");
        var route=await _projectService.ReadSceneConnectionsAsync(_currentProject!,_currentScene!);
        if(!route.Links.Any(link=>link.ReferenceId==portal.Id&&link.TargetId==second.SceneId&&!link.Invalid&&!link.Disabled))
            throw new Exception("Authored portal route is missing from the actual level map.");

        // From a dirty second-level draft, use the actual project entry command, cross native zones and
        // advance the real preview to that draft. Neither the active document nor either scene file is changed.
        if(!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(second.SceneFilePath))))
            throw new Exception("Could not open the target level for project preview.");
        var savedTarget=_currentScene!;
        var targetBytes=File.ReadAllBytes(savedTarget.SceneFilePath);
        var sourceBytes=File.ReadAllBytes(reloaded.SceneFilePath);
        RememberScene();_currentScene=savedTarget with{Name="Draft arrival"};RefreshHierarchy();
        var draft=_currentScene!;
        await Until(()=>CanCreatePrototypeShape()&&RunPreviewButton.IsEnabled,"Project preview unavailable.");
        OnFirstLevelChecklistClick(this,new RoutedEventArgs());
        await Until(()=>FirstLevelChecklistButton.ContextMenu?.IsOpen==true,"Game creation actions did not open.");
        var menu=FirstLevelChecklistButton.ContextMenu!;
        if(!menu.Items.OfType<MenuItem>().Single(i=>i.Name=="FirstLevelRunStartup").IsEnabled)
            throw new Exception("Existing first-level startup command unavailable.");
        menu.Close();await Until(()=>!menu.IsOpen,"First-level menu did not close.");
        // The same existing launch operation is available from the first-game workflow, without finding another menu.
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Play workflow did not open.");
        var launchDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var launchSystems=Find<ListBox>(launchDashboard,"GameSystemsRows");
        launchSystems.SelectedItem=launchSystems.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow{Kind:GameSystemsWindow.SystemKind.Run});
        var launchPicker=Find<ComboBox>(launchDashboard,"GameSystemsTarget");
        await Until(()=>launchPicker.IsVisible&&launchPicker.ItemCount==2,"Current and startup play choices were not visible.");
        var launchChoices=launchPicker.Items.OfType<GameSystemsWindow.Target>().ToArray();
        if(!launchChoices.Single(t=>!t.RunFromStartup).Label.Contains(draft.Name,StringComparison.Ordinal)||
            !launchChoices.Single(t=>t.RunFromStartup).Label.Contains(reloaded.Name,StringComparison.Ordinal))
            throw new Exception("Play workflow did not name the exact current and startup levels.");
        launchPicker.SelectedItem=launchChoices.Single(t=>t.RunFromStartup);
        launchDashboard.UpdateLayout();await Task.Delay(80);CaptureTestWindow(launchDashboard,"game-systems-launch-startup");
        Click(Find<Button>(launchDashboard,"GameSystemsOpen"));
        try
        {
            await Until(()=>_runtimeService is not null&&_runtimePreview is not null&&_runtimeScene?.SceneId==reloaded.SceneId,
                "Project preview did not start at the actual startup level.");
            OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService!;
            world.SetPreviewFocus(true);
            void Walk(Func<bool> done,string failure)
            {
                world.SetMovementKey(3,true);
                for(int i=0;i<400&&!done()&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();
                world.SetMovementKey(3,false);
                if(!done())throw new Exception(failure+" · "+world.GameStatus());
            }
            Walk(()=>world.PlayerHealth==63,"Authored damage not applied.");
            Walk(()=>world.PlayerHealth==83,"Authored healing not applied.");
            if(world.CaptureSnapshot().Any(e=>e.Id==healed.Id))throw new Exception("Healing pickup not consumed in runtime.");
            Walk(()=>world.CurrentCheckpointZone==checkpoint.Id,"Authored checkpoint not reached.");
            Walk(()=>world.PendingScene==second.SceneId,"Authored portal did not emit exact level transition.");
            if(!AdvanceRuntimeLevel()||!ReferenceEquals(_runtimeScene,draft)||_runtimeService is not {} next||
                next.CaptureSnapshot().All(e=>e.Id!=visitor.Id)||_runtimeLaunchScene?.SceneId!=reloaded.SceneId||!_runtimePaused)
                throw new Exception("Project preview did not enter the exact authored target draft.");
        }
        finally{StopRuntime();}
        if(!ReferenceEquals(draft,_currentScene)||!HasChanges||
            !File.ReadAllBytes(savedTarget.SceneFilePath).SequenceEqual(targetBytes)||
            !File.ReadAllBytes(reloaded.SceneFilePath).SequenceEqual(sourceBytes))
            throw new Exception("Project preview saved or switched the active authoring draft.");
        MoveHistory(false);
        if(!ReferenceEquals(savedTarget,_currentScene)||HasChanges)throw new Exception("Preview damaged the ordinary scene history.");

        // Author a distinct real player profile on the current level, then reuse it in a new empty level.
        var profile=new CameraProfile(20,-10,32,40,.2,true,-500,-400,500,400);
        RememberScene();
        _currentScene=SceneMovementKeys.Write(new SceneCamera(visitor.Id,1.3,profile).Write(
            new ScenePlayer(visitor.Id,237).Write(savedTarget)),"IJKL");
        RefreshHierarchy();
        if(!await SaveCurrentAsync())throw new Exception("Player profile fixture save failed.");
        var sourceProfile=_currentScene!;var sourceProfileBytes=File.ReadAllBytes(sourceProfile.SceneFilePath);
        var third=await _projectService.CreateSceneAsync(project,"Level C");
        if(!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(third.SceneFilePath))))
            throw new Exception("Could not open a new empty level for player reuse.");
        var empty=_currentScene!;var emptyBytes=File.ReadAllBytes(empty.SceneFilePath);var images=Images();
        await Until(()=>CanCreatePrototypeShape(),"Player reuse action unavailable.");
        OnFirstLevelChecklistClick(this,new RoutedEventArgs());
        await Until(()=>FirstLevelChecklistButton.ContextMenu?.IsOpen==true,"Player reuse menu unavailable.");
        FirstLevelChecklistButton.ContextMenu!.Items.OfType<MenuItem>().Single(i=>i.Name=="FirstLevelReusePlayer")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="LevelPlayerReuseWindow"),"Player source chooser did not open.");
        var reuse=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="LevelPlayerReuseWindow");
        var playerSources=Find<ListBox>(reuse,"LevelPlayerSources");
        if(playerSources.Items.Count!=2||Find<Button>(reuse,"LevelPlayerApply").IsEnabled)
            throw new Exception("A player source was chosen implicitly or catalog omitted a level.");
        playerSources.SelectedItem=playerSources.Items.OfType<LevelPlayerSource>().Single(row=>row.Scene.SceneId==sourceProfile.SceneId);
        Find<TextBox>(reuse,"LevelPlayerName").Text="Player copy";
        Find<TextBox>(reuse,"LevelPlayerX").Text="123";Find<TextBox>(reuse,"LevelPlayerY").Text="-45";
        await Until(()=>Find<Button>(reuse,"LevelPlayerApply").IsEnabled&&Find<Image>(reuse,"LevelPlayerPreview").Source is not null,
            "The reviewed source player was unavailable.");
        await Task.Delay(120);CaptureTestWindow(reuse,"prototype-game-reuse-player");
        Click(Find<Button>(reuse,"LevelPlayerApply"));
        await Until(()=>!reuse.IsVisible&&_currentScene!.Entities.Length==1,"Player reuse did not create an object.");
        var reusedScene=_currentScene!;var copied=reusedScene.Entities.Single();
        if(copied.Id==visitor.Id||copied.PrefabInstance is not null||copied.ParentId is not null||copied.Name!="Player copy"||
            ScenePlayer.Read(reusedScene)!=new ScenePlayer(copied.Id,237)||
            SceneCamera.Read(reusedScene)!=new SceneCamera(copied.Id,1.3,profile with{Limited=false,Left=0,Top=0,Right=0,Bottom=0})||
            SceneMovementKeys.Read(reusedScene)!="IJKL"||SceneBox2D.Read(copied)!=SceneBox2D.Read(visitor)||
            ForgeSceneSprite2D.ReadAssetPath(copied)!=ForgeSceneSprite2D.ReadAssetPath(visitor)||
            ForgeSceneTransform2D.Read(copied)!=(ForgeSceneTransform2D.Read(visitor) with{PositionX=123,PositionY=-45})||
            !Images().SequenceEqual(images)||!File.ReadAllBytes(sourceProfile.SceneFilePath).SequenceEqual(sourceProfileBytes)||
            !File.ReadAllBytes(empty.SceneFilePath).SequenceEqual(emptyBytes))
            throw new Exception("Player reuse changed source/assets, omitted component settings, or reused an old identity.");
        MoveHistory(false);
        if(!ReferenceEquals(empty,_currentScene))throw new Exception("Player reuse did not undo as one scene operation.");
        MoveHistory(true);
        if(!ReferenceEquals(reusedScene,_currentScene))throw new Exception("Player reuse redo changed the new identity.");
        if(!await SaveCurrentAsync())throw new Exception("Reused player could not be saved.");
        // Create another empty level from the ordinary level map. Cancel must not save or create anything.
        var prior=_currentScene!;
        var priorBytes=File.ReadAllBytes(prior.SceneFilePath);
        RememberScene();_currentScene=ProjectService.RenameScene(prior,"Level authoring draft");RefreshHierarchy();
        var priorDraft=_currentScene!;
        const string createdName="Map-created empty level",createdFile=createdName+".forgeScene";
        async Task<SceneConnectionsWindow> OpenLevelMap()
        {
            await Until(()=>!_sceneMapBusy&&!_switching&&!_confirming,"Previous level map did not finish.");
            OnSceneConnectionsClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<SceneConnectionsWindow>().Any(w=>w.IsVisible),"Level map did not open.");
            return OwnedWindows.OfType<SceneConnectionsWindow>().Single(w=>w.IsVisible);
        }
        async Task ChoosePending(string key)
        {
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle")),
                "Map creation did not use the ordinary dirty scene prompt.");
            var prompt=OwnedWindows.Single(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle"));
            Click(prompt.GetVisualDescendants().OfType<Button>().Single(button=>Equals(button.Content,EditorLocalization.Get(key))));
            await Until(()=>!prompt.IsVisible&&!_confirming&&!_switching&&!_sceneMapBusy&&IsEnabled,"Map creation prompt did not finish.");
        }
        var levelMap=await OpenLevelMap();
        var levelName=Find<TextBox>(levelMap,"SceneMapNewLevelName");
        levelName.Text=Path.GetFileNameWithoutExtension(prior.SceneFilePath);
        await Until(()=>!Find<Button>(levelMap,"SceneMapCreateLevel").IsEnabled,"Duplicate live filename accepted.");
        levelName.Text=createdName;
        await Until(()=>Find<Button>(levelMap,"SceneMapCreateLevel").IsEnabled,"Create level action unavailable.");
        await Task.Delay(120);CaptureTestWindow(levelMap,"prototype-game-manage-levels");
        Click(Find<Button>(levelMap,"SceneMapCreateLevel"));await ChoosePending("Cancel");
        if(!ReferenceEquals(priorDraft,_currentScene)||!HasChanges||
            _projectService.ListSceneFiles(_currentProject!).Contains(createdFile)||
            !File.ReadAllBytes(prior.SceneFilePath).SequenceEqual(priorBytes))
            throw new Exception("Canceled level creation saved or discarded the draft or created a file.");
        levelMap=await OpenLevelMap();Find<TextBox>(levelMap,"SceneMapNewLevelName").Text=createdName;
        await Until(()=>Find<Button>(levelMap,"SceneMapCreateLevel").IsEnabled,"Create level action did not refresh.");
        Click(Find<Button>(levelMap,"SceneMapCreateLevel"));await ChoosePending("SaveNow");
        var newLevel=_currentScene!;
        if(newLevel.SceneId==prior.SceneId||newLevel.Name!=createdName||newLevel.Entities.Length!=0||HasChanges||
            (await _projectService.LoadSceneAsync(_currentProject!,createdFile)).SceneId!=newLevel.SceneId||
            (await _projectService.LoadSceneAsync(_currentProject!,Path.GetFileName(prior.SceneFilePath))).Name!="Level authoring draft")
            throw new Exception("Level map did not create an empty scene with ordinary save semantics.");

        // Startup assignment is a separate manifest edit: preserve the selected scene's unsaved authoring.
        byte[] newLevelBytes=File.ReadAllBytes(newLevel.SceneFilePath);
        RememberScene();_currentScene=ProjectService.RenameScene(newLevel,"Unsaved new level title");RefreshHierarchy();
        var newLevelDraft=_currentScene!;
        levelMap=await OpenLevelMap();
        Find<TextBox>(levelMap,"SceneMapSearch").Text=newLevel.SceneId.ToString("D");
        await Until(()=>Find<ListBox>(levelMap,"SceneMapScenes").Items.Count==1&&
            Find<TextBlock>(levelMap,"SceneMapCenter").Text!.Contains(newLevel.SceneId.ToString("D"))&&
            Find<Button>(levelMap,"SceneMapSetStartup").IsEnabled,"Exact startup selection unavailable.");
        Click(Find<Button>(levelMap,"SceneMapSetStartup"));
        await Until(()=>!levelMap.IsVisible&&OwnedWindows.OfType<SceneConnectionsWindow>().Any(w=>w.IsVisible&&!ReferenceEquals(w,levelMap)),
            "Map did not refresh after startup assignment.");
        var updatedMap=OwnedWindows.OfType<SceneConnectionsWindow>().Single(w=>w.IsVisible);
        await Until(()=>Find<TextBlock>(updatedMap,"SceneMapCenter").Text!.Contains(EditorLocalization.Get("SceneMapStartup"))&&
            !Find<Button>(updatedMap,"SceneMapSetStartup").IsEnabled,"Refreshed map omitted startup marker.");
        await Task.Delay(120);CaptureTestWindow(updatedMap,"prototype-game-startup-level");
        updatedMap.Close(null);
        await Until(()=>!updatedMap.IsVisible&&!_sceneMapBusy,"Startup assignment did not finish.");
        var persisted=await _projectService.OpenAsync(_currentProject!.ProjectFilePath);
        if(persisted.DefaultScene!=newLevel.SceneId||_currentProject?.DefaultScene!=newLevel.SceneId||
            !ReferenceEquals(newLevelDraft,_currentScene)||!HasChanges||!UndoMenu.IsEnabled||
            !File.ReadAllBytes(newLevel.SceneFilePath).SequenceEqual(newLevelBytes))
            throw new Exception("Startup assignment changed scene draft/history or failed to persist the exact level.");
        MoveHistory(false);
        if(!ReferenceEquals(newLevel,_currentScene)||HasChanges)throw new Exception("Startup assignment disturbed scene undo.");

    }

    /// <summary>A moving independent zone emits graph events without replacing solid physics or legacy trigger behavior.</summary>
    /// <summary>Several actual input events share one receiver; editing preserves UUIDs and prior routes.</summary>
    private static void VerifySceneSignalRoutes(ForgeSceneManifest scene,Guid zone,Guid filtered)
    {
        var button=new HudButton{Id=Guid.NewGuid(),Text="Notice",Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=8,
            Width=120,Height=35,FontSize=16,Color="#FFFFFF",Background="#254050"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[],Buttons=[button]});
        var enter=new SceneSignalInput(SceneSignalInputKind.ZoneEnter,null,zone);
        var exit=new SceneSignalInput(SceneSignalInputKind.ZoneExit,null,zone);
        var key=new SceneSignalInput(SceneSignalInputKind.Key,"J",null);
        var hud=new SceneSignalInput(SceneSignalInputKind.HudButton,null,button.Id);
        var first=new SceneSignalSettings(null,"Notice",SceneSignalAction.Message,[],"Shared notice",[enter,key,hud]);
        if(!first.SourcesAvailable(scene,null)||(first with{Inputs=[enter,enter]}).SourcesAvailable(scene,null)||
            (first with{Inputs=[new(SceneSignalInputKind.ZoneEnter,null,filtered)]}).SourcesAvailable(scene,null))
            throw new Exception("Signal accepted a duplicate or layer-filtered source.");
        var prepared=SceneSignalAuthoring.Prepare(scene,[scene],null,first);var document=prepared.Draft.Document;
        var live=prepared.Draft.Compile().Instantiate();_=live.Start();
        if(live.Enter(zone).Message!="Shared notice"||live.KeyChanged("J",true,256).Message!="Shared notice"||
            live.ClickUi(button.Id,256).Message!="Shared notice")throw new Exception("Signal inputs did not share the actual receiver.");
        if(document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent)!=3||
            document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent).Any(n=>SceneGraphDraft.ReadId(n,"event_id")!=prepared.Entry))
            throw new Exception("Signal sender lost exact receiver identity.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Signal creation was not one Undo.");
        var keep=new SceneSignalSettings(prepared.Entry,"Notice",SceneSignalAction.Keep,[],"",[exit]);
        if((keep with{Inputs=[enter]}).SourcesAvailable(scene,document)||!keep.SourcesAvailable(scene,document))
            throw new Exception("Signal reused occupied source or rejected a free opposite edge.");
        var added=SceneSignalAuthoring.Prepare(scene,[scene],new(document,GraphJson.Serialize(document)),keep);
        if(added.Entry!=prepared.Entry||!document.Nodes.All(n=>ReferenceEquals(n,added.Draft.Find(n.Id))))
            throw new Exception("Adding signal source modified prior receiver or routes.");
        var addedDoc=added.Draft.Document;
        var old=SceneSignalAuthoring.Recognize(scene,addedDoc,added.Entry)??throw new Exception("Canonical receiver not recognized.");
        var edit=new SceneSignalSettings(added.Entry,"Renamed notice",SceneSignalAction.Message,[],"New notice",[]);
        var revised=SceneSignalAuthoring.Prepare(scene,[scene],new(addedDoc,GraphJson.Serialize(addedDoc)),edit);
        var changed=SceneSignalAuthoring.Recognize(scene,revised.Draft.Document,revised.Entry)??throw new Exception("Edited receiver not recognized.");
        live=revised.Draft.Compile().Instantiate();_=live.Start();
        if(changed.Name!="Renamed notice"||!old.Actions.SequenceEqual(changed.Actions)||!revised.Draft.Document.Connections.SequenceEqual(addedDoc.Connections)||
            live.Enter(zone).Message!="New notice"||live.Exit(zone).Message!="New notice"||live.ClickUi(button.Id,256).Message!="New notice")
            throw new Exception("Signal edit failed to preserve receiver identity/routes or execute actual new message.");
        revised.Draft.Undo(false);if(!ReferenceEquals(revised.Draft.Document,revised.Baseline))throw new Exception("Signal edit was not one Undo.");
        var decoration=ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Decoration",Enabled=true},"Assets/Sprites/decor.png");
        scene=scene with{Entities=[..scene.Entities,decoration]};
        var visibility=new SceneSignalSettings(null,"Decor",SceneSignalAction.Hide,[decoration.Id],"",[key]);
        if((visibility with{Targets=[zone]}).SourcesAvailable(scene,null))
            throw new Exception("Signal visibility accepted physical object.");
        var hidden=SceneSignalAuthoring.Prepare(scene,[scene],null,visibility);
        var hiddenShape=SceneSignalAuthoring.Recognize(scene,hidden.Draft.Document,hidden.Entry)??throw new Exception("Visibility receiver not recognized.");
        live=hidden.Draft.Compile().Instantiate();_=live.Start();
        if(live.KeyChanged("J",true,256).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:false,EntityId:var target}||target!=decoration.Id)
            throw new Exception("Visibility action not executed on exact decoration.");
        var shown=SceneSignalAuthoring.Prepare(scene,[scene],new(hidden.Draft.Document,GraphJson.Serialize(hidden.Draft.Document)),
            visibility with{Receiver=hidden.Entry,Action=SceneSignalAction.Show,Inputs=[]});
        if(SceneSignalAuthoring.Recognize(scene,shown.Draft.Document,shown.Entry) is not {} shownShape||!hiddenShape.Actions.SequenceEqual(shownShape.Actions))
            throw new Exception("Visibility edit replaced identities.");
        live=shown.Draft.Compile().Instantiate();_=live.Start();
        if(live.KeyChanged("J",true,256).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:true,EntityId:var shownTarget}||shownTarget!=decoration.Id)
            throw new Exception("Edited visibility did not affect exact decoration.");

    }

    private static void VerifyIndependentTriggerZoneRuntime(string directory)
    {
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        var actor=SceneBox2D.Write(Object("Player",0),new SceneBox2D(4,4,CollidesWith:1));
        var body=new SceneBox2D(4,4);
        var settings=new SceneTriggerZone2D(20,20,OffsetX:-20);
        var solid=SceneTriggerZone2D.Write(SceneBox2D.Write(Object("Solid owner",40),body),settings);
        var moving=SceneTriggerZone2D.Write(Object("Moving zone",100),new SceneTriggerZone2D(12,12));
        var denied=SceneTriggerZone2D.Write(Object("Layer denied",20),new SceneTriggerZone2D(20,20,Layer:2));
        var legacy=SceneBox2D.Write(Object("Legacy collectible",34),new SceneBox2D(3,10,IsTrigger:true,TriggerAction:1));
        if(SceneBox2D.Read(solid)!=body||SceneTriggerZone2D.Read(solid)!=settings||SceneBox2D.Read(moving).HasValue)
            throw new Exception("Independent trigger changed physical body.");
        try{SceneTriggerZone2D.Write(legacy,settings);throw new Exception("Legacy sensor conflict accepted.");}catch(InvalidDataException){}
        var entities=new[]{actor,solid,moving,denied,legacy};
        SceneTriggerZone2D.ValidateScene(entities);
        // Ready graph-only mechanics reuse the exact independent geometry and never rewrite the collider.
        var scene=new ScenePlayer(actor.Id,60).Write(new ForgeSceneManifest{SceneId=Guid.NewGuid(),Entities=entities});
        VerifySceneSignalRoutes(scene,solid.Id,denied.Id);
        var quest=MechanicPreset.All.Single(p=>p.Id=="QuestTurnIn");
        var native=MechanicPreset.All.Single(p=>p.Id=="Damage");
        var bounds=MechanicPreset.All.Single(p=>p.Id=="TriggerBounds");
        if(quest.Unavailable(scene,solid,false,false) is not null||quest.ReplacementWarning(scene,solid) is not null||
            !ReferenceEquals(GuidedMechanicScript.PrepareTrigger(solid,quest),solid)||
            quest.Unavailable(scene,denied,false,false) is null||native.Unavailable(scene,solid,false,false) is null||
            bounds.Initial(scene,solid)!=(20d,20d,true)||bounds.Unavailable(scene,solid,false,false) is not null||
            !MechanicOverview.Describe(scene,solid).Any(row=>row.PresetId=="TriggerBounds"))
            throw new Exception("Ready mechanic catalogue lost independent bounds, filters or solid body protection.");
        var delivery=new QuestTurnInSettings("Items",2,"Delivered","Done","E",null,QuestTurnInAction.Stay);
        var prepared=GuidedMechanicScript.Prepare(scene,[scene],null,solid.Id,new TriggerScriptSelection(6,null,Quest:delivery));
        var session=GraphSessionState.FromValues([new("Items",2)]);
        var graph=prepared.Draft.Compile().Instantiate(session:session);graph.Start();
        graph.Enter(solid.Id);graph.KeyChanged("E",true,256);
        if(session.Read("Items")!=0||session.Read("Delivered")!=1||SceneBox2D.Read(solid)!=body||SceneTriggerZone2D.Read(solid)!=settings)
            throw new Exception("Ready quest did not work on independent zone with unchanged solid body.");
        var draft=SceneGraphDraft.Create("Independent zones",[solid.Id,moving.Id,denied.Id,legacy.Id],sceneEntities:entities.Select(e=>e.Id).ToHashSet(),transformTargets:[moving.Id],nativeSensors:[legacy.Id]);
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        void Event(string type,Guid owner,string message)
        {
            var entry=draft.AddNode(type,40,360);draft.SetProperties(entry,"",owner,0);
            var text=draft.AddNode(GraphNodeTypes.Message,360,360);draft.SetProperties(text,message,null,0);
            draft.Connect(entry,"out",text);draft.Connect(text,"out",end);
        }
        Event(GraphNodeTypes.TriggerEnter,moving.Id,"Moving entered");Event(GraphNodeTypes.TriggerExit,moving.Id,"Moving exited");
        void MoveOn(string key,int x)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,720);draft.SetProperties(entry,key,null,0);
            var move=draft.AddNode(GraphNodeTypes.SetPosition2D,360,720);draft.SetProperties(move,"",moving.Id,x,secondaryValue:0);
            draft.Connect(entry,"out",move);draft.Connect(move,"out",end);
        }
        MoveOn("E",0);MoveOn("R",100);
        using var world=EngineRuntimeService.StartScene(directory,entities,actor,60,"WASD",graph:draft.Compile());
        world.SetPaused(true);world.SetPreviewFocus(true);world.Step();
        if(world.DrainTriggerEvents().Events.Length!=0)throw new Exception("Initial independent zone overlap was incorrect.");
        void Press(string key)
        {
            if(!world.SetGraphKey(key,true))throw new Exception("Graph key rejected.");
            world.Step();world.SetGraphKey(key,false);world.Step();
        }
        Press("E");
        if(!world.DrainTriggerEvents().Events.SequenceEqual(new[]{new PreviewTriggerEvent(moving.Id,true)})||world.LogicStatus!="Moving entered")
            throw new Exception("Moving zone did not emit a graph entry.");
        world.Step();if(world.DrainTriggerEvents().Events.Length!=0)throw new Exception("Zone repeated its entry.");
        Press("R");
        if(!world.DrainTriggerEvents().Events.SequenceEqual(new[]{new PreviewTriggerEvent(moving.Id,false)})||world.LogicStatus!="Moving exited")
            throw new Exception("Moving zone did not emit a graph exit.");
        world.SetMovementKey(3,true);for(int step=0;step<60;step++)world.Step();world.SetMovementKey(3,false);
        var events=world.DrainTriggerEvents().Events;
        if(!events.Where(e=>e.Other==solid.Id).SequenceEqual(new[]{new PreviewTriggerEvent(solid.Id,true),new PreviewTriggerEvent(solid.Id,false)})||
            events.Any(e=>e.Other==denied.Id)||world.CollectedCount!=1||
            world.CaptureSnapshot().Single(e=>e.Id==actor.Id).Transform.PositionX is <=32 or >=40)
            throw new Exception("Independent zone did not preserve reciprocal filters and legacy events.");
    }

    /// <summary>Observe exact directed independent zones against a non-player compound dynamic body.</summary>
    private static void VerifyIndependentZonePairRuntime(string directory)
    {
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        string row=new string('1',8)+new string('0',16)+new string('1',8);
        var visitorShape=new SceneBox2D(32,32,Mask:string.Concat(Enumerable.Repeat(row,32)),
            CollidesWith:1,Dynamic:true,Gravity:0,FixedRotation:true);
        // This visitor owns another zone too: importing a script for its visitor role must not swap the pair.
        var visitor=SceneTriggerZone2D.Write(SceneBox2D.Write(Object("Visitor",0),visitorShape),
            new SceneTriggerZone2D(8,8,OffsetY:100));
        var moving=SceneTriggerZone2D.Write(Object("Moving zone",100),new SceneTriggerZone2D(4,4));
        var solidOwner=SceneTriggerZone2D.Write(SceneBox2D.Write(Object("Solid owner",200),new SceneBox2D(8,8)),
            new SceneTriggerZone2D(4,4,OffsetX:-188));
        var denied=SceneTriggerZone2D.Write(Object("Filtered zone",12),new SceneTriggerZone2D(4,4,Layer:2));
        var legacy=SceneBox2D.Write(Object("Legacy sensor",500),new SceneBox2D(4,4,IsTrigger:true));
        var entities=new[]{visitor,moving,solidOwner,denied,legacy};
        var ids=entities.Select(e=>e.Id).ToHashSet();
        var sensors=new HashSet<Guid>{visitor.Id,moving.Id,solidOwner.Id,denied.Id,legacy.Id};
        var solids=new HashSet<Guid>{visitor.Id,solidOwner.Id};
        SceneGraphDraft Draft(string name)=>SceneGraphDraft.Create(name,sensors,sceneEntities:ids,
            dynamicBodies:[visitor.Id],solidBodies:solids,transformTargets:[moving.Id],nativeSensors:[legacy.Id]);
        var draft=Draft("Exact pairs");
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid AddEdge(string type,Guid owner,string name)
        {
            var counter=draft.AddVariable(name,0);
            var entry=draft.AddNode(type,10,360);draft.SetProperties(entry,"",owner,0,otherEntity:visitor.Id);
            var add=draft.AddNode(GraphNodeTypes.AddInt,240,360);draft.SetProperties(add,"",counter,1);
            draft.Connect(entry,"out",add);draft.Connect(add,"out",end);
            return counter;
        }
        var entries=AddEdge(GraphNodeTypes.SensorEnter,moving.Id,"Entered");
        var exits=AddEdge(GraphNodeTypes.SensorExit,moving.Id,"Exited");
        var solidEntry=AddEdge(GraphNodeTypes.SensorEnter,solidOwner.Id,"Solid zone");
        var blockedEntry=AddEdge(GraphNodeTypes.SensorEnter,denied.Id,"Denied zone");
        void MoveOn(string key,int x)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,10,720);draft.SetProperties(entry,key,null,0);
            var move=draft.AddNode(GraphNodeTypes.SetPosition2D,240,720);draft.SetProperties(move,"",moving.Id,x,secondaryValue:0);
            draft.Connect(entry,"out",move);draft.Connect(move,"out",end);
        }
        MoveOn("E",0);MoveOn("R",12);MoveOn("T",100);
        using var world=EngineRuntimeService.StartScene(directory,entities,null,60,"WASD",graph:draft.Compile());
        world.SetPaused(true);world.SetPreviewFocus(true);world.Step();
        int Count(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
        if(Count(entries)!=0||Count(solidEntry)!=1||Count(blockedEntry)!=0)
            throw new Exception("Independent pair initial overlap, solid owner or reciprocal filter.");
        void Press(string key)
        {
            if(!world.SetGraphKey(key,true))throw new Exception("Independent pair graph key rejected.");
            world.Step();world.SetGraphKey(key,false);world.Step();
        }
        Press("E");
        if(Count(entries)!=0)throw new Exception("Independent pair used collider rectangle instead of mask.");
        Press("R");
        if(Count(entries)!=1||Count(exits)!=0||world.InspectLogic() is not
            {EventType:"GraphSensorEnter",EntityId:var zoneId,OtherEntityId:var visitorId}||
            zoneId!=moving.Id||visitorId!=visitor.Id)
            throw new Exception("Independent pair did not enter with exact directed identities.");
        world.Step();if(Count(entries)!=1)throw new Exception("Independent pair repeated a resting enter.");
        Press("T");
        if(Count(exits)!=1||Count(entries)!=1||Count(blockedEntry)!=0||Count(solidEntry)!=1||
            world.InspectLogic()?.Error is not null)
            throw new Exception("Independent pair exit or reciprocal filtering failed.");

    }

    /// <summary>Portable v6 retains both directed zone roles and lawful simultaneous solid membership.</summary>
    private static void VerifyIndependentZonePairBindings()
    {
        Guid origin=Guid.NewGuid(),originSensor=Guid.NewGuid(),visitor=Guid.NewGuid(),moving=Guid.NewGuid();
        var source=SceneGraphDraft.Create("Portable pair",[originSensor],sceneEntities:[origin,originSensor],
            dynamicBodies:[origin],solidBodies:[origin]);
        var rule=source.CreateObjectRule(origin,"Visitor rule",GraphNodeTypes.SensorEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0,pairOther:originSensor);
        var package=source.ExportObjectScript(rule,origin,"Visitor rule");
        var receiver=SceneGraphDraft.Create("Attached pair",[visitor,moving],sceneEntities:[visitor,moving],
            dynamicBodies:[visitor],solidBodies:[visitor],nativeSensors:[]);
        var attached=receiver.AttachObjectScript(package,visitor,pairBindings:new Dictionary<Guid,Guid>{{originSensor,moving}});
        var node=receiver.Document.Nodes.Single(n=>n.Id==attached);
        if(SceneGraphDraft.ReadId(node,"entity_id")!=moving||SceneGraphDraft.ReadId(node,"other_entity_id")!=visitor)
            throw new Exception("Portable sensor pair swapped independent-zone owner and visitor.");

        var both=SceneGraphDraft.Create("Dual role",[origin],sceneEntities:[origin,originSensor],
            dynamicBodies:[origin,originSensor],solidBodies:[origin,originSensor],nativeSensors:[]);
        var enter=both.CreateObjectRule(origin,"Zone enter",GraphNodeTypes.SensorEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0,pairOther:originSensor);
        var contact=both.CreateObjectRule(origin,"Solid contact",GraphNodeTypes.ContactEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,pairOther:originSensor);
        var dual=both.ExportObjectScript(enter,origin,"Dual role",[contact]);
        var next=SceneGraphDraft.Create("Dual role receiver",[visitor],sceneEntities:[visitor,moving],
            dynamicBodies:[visitor,moving],solidBodies:[visitor,moving],nativeSensors:[]);
        next.AttachObjectScript(dual,visitor,pairBindings:new Dictionary<Guid,Guid>{{originSensor,moving}});
        var executor=next.Compile().Instantiate();executor.Start();
        if(executor.ContactChanged(GraphContactPair.Create(visitor,moving,true),true,GraphCompiler.MaxNodes).Commands.Single() is not
            {Kind:GraphGameCommandKind.SetVisible,Visible:true,EntityId:var zone}||zone!=visitor||
            executor.ContactChanged(GraphContactPair.Create(visitor,moving),true,GraphCompiler.MaxNodes).Commands.Single() is not
            {Kind:GraphGameCommandKind.SetVisible,Visible:false,EntityId:var body}||body!=visitor)
            throw new Exception("Independent zone and solid events lost their distinct roles.");
    }
}
