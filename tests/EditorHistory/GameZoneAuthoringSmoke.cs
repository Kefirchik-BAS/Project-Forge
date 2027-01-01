using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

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
        var project=await _projectService.CreateAsync(root.FullName,"Game zones");
        var first=await _projectService.CreateSceneAsync(project,"Level A");
        var second=await _projectService.CreateSceneAsync(project,"Level B");
        await _projectService.SaveSceneAsync(project,first with{Name="Twin"});
        await _projectService.SaveSceneAsync(project,second with{Name="Twin"});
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
        var player=await Create(await Open(GameObjectRole.Player,"Runner",0),"Runner");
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
        var checkpoint=await Create(await Open(GameObjectRole.Checkpoint,"Checkpoint",320),"Checkpoint");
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
            SceneBox2D.Read(checkpoint) is not {IsTrigger:true,TriggerAction:6}||
            SceneBox2D.Read(danger) is not {IsTrigger:true,TriggerAction:2}||
            SceneBox2D.Read(portal) is not {IsTrigger:true,TriggerAction:7} box||box.TargetScene!=second.SceneId)
            throw new Exception("Wizard zones did not author exact native trigger components.");
        MoveHistory(false);
        if(!ReferenceEquals(beforePortal,_currentScene))throw new Exception("Portal creation was not one Undo.");
        MoveHistory(true);
        if(!ReferenceEquals(authored,_currentScene))throw new Exception("Portal redo changed its identity.");
        // A separate run verifies actual loss and recovery at the configured checkpoint.
        using(var world=EngineRuntimeService.StartScene(directory,authored.Entities.Where(e=>e.Id!=portal.Id).ToArray(),player,160,"WASD"))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            world.SetMovementKey(3,true);for(int i=0;i<161;i++)world.Step();world.SetMovementKey(3,false);
            world.SetMovementKey(2,true);for(int i=0;i<115&&!world.GameEnded;i++)world.Step();world.SetMovementKey(2,false);
            if(!world.GameLost||world.RetryCheckpoint?.Zone!=checkpoint.Id)throw new Exception("Defeat did not preserve the authored retry checkpoint.");
        }
        if(!await SaveCurrentAsync())throw new Exception("Authored gameplay zone save failed.");
        var reloaded=await _projectService.LoadSceneAsync(project,Path.GetFileName(authored.SceneFilePath));
        if(SceneBox2D.Read(reloaded.Entities.Single(e=>e.Id==portal.Id))?.TargetScene!=second.SceneId||
            SceneBox2D.Read(reloaded.Entities.Single(e=>e.Id==damaged.Id))?.TriggerAmount!=37)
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
        menu.Items.OfType<MenuItem>().Single(i=>i.Name=="FirstLevelRunStartup").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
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
    }
}
