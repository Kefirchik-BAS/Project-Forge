using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>A test-only empty project composed with all six actual authoring cores, not a shipped example.
    /// F5 exercises environment in native execution; standalone exercises the complete linked gameplay and save/load.</summary>
    private async Task VerifyCombinedSystemsExportAsync(DirectoryInfo root)
    {
        const string cash="Wallet.Cash",stock="Shop.Stock",bootKey="Items.Boots",gemKey="Items.Gem",rewardKey="Items.Reward",
            gearKey="Gear.Slot",questKey="Quest.Stage",dayKey="Environment.Day",weatherKey="Environment.Weather";
        const string asset="Assets/Sprites/combined-item.png",speedPrefix="Combined speed: ";
        var project=await _projectService.CreateAsync(root.FullName,"Combined systems export");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(cash,12),new(stock,2),new(bootKey,0),new(gemKey,0),
            new(rewardKey,0),new(dayKey,0),new(weatherKey,0)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,asset));
        var boots=new ForgeItemDefinition(Guid.NewGuid(),"Boots",bootKey,asset,1,6,"none",0,0);
        var gem=new ForgeItemDefinition(Guid.NewGuid(),"Gem",gemKey,asset,1,6,"none",0,0);
        var reward=new ForgeItemDefinition(Guid.NewGuid(),"Reward",rewardKey,asset,1,6,"none",0,0);
        ForgeItemDefinition[] items=[boots,gem,reward];
        project=await ProjectService.UpdateItemsAsync(project,items);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x,double y=0)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,y,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,24));
        // Merchant is off the walking line: the independent proximity area reaches it, the solid body does not block the route.
        var merchant=SceneBox2D.Write(Entity("Merchant",230,45),new SceneBox2D(20,24));
        var loot=SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Loot",90),asset),new SceneBox2D(20,24,IsTrigger:true));
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",420),new SceneBox2D(20,24,IsTrigger:true,TriggerAction:6));
        var decor=ForgeSceneSprite2D.Write(Entity("Weather decoration",300,55),asset);
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,merchant,loot,checkpoint,decor]});
        var speedHud=new HudText{Id=Guid.NewGuid(),Text=speedPrefix,Binding=new HudBinding{Source=HudValueSource.PlayerSpeedPercent},
            Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=8,Width=240,Height=34,FontSize=18,Color="#FFFFFF"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[speedHud]});

        SceneGraphSource? source=null;
        async Task<ProjectSharedKeyReport> Report()=>await ProjectService.ReadProjectSharedKeysAsync(project,scene,source?.Document,[scene]);
        void Accept(ForgeSceneManifest next,SceneGraphDraft draft)
        {
            scene=next;_=draft.Compile();source=new SceneGraphSource(draft.Document,GraphJson.Serialize(draft.Document));
        }
        // Actual authoring cores append to the same prospective scene and exact previous draft snapshot.
        var shopSettings=new ShopSettings(cash,"Coins",[new(boots,5,1,stock),new(gem,7,1,null)]);
        if(!shopSettings.SourcesAvailable(await Report(),items))throw new Exception("Combined shop source unavailable.");
        scene=ObjectDialogueAuthoring.ZoneScene(scene,merchant.Id,source?.Document,32,32);
        var shop=ShopAuthoring.Create(scene,merchant.Id,shopSettings);
        Accept(shop.Scene,ShopAuthoring.Prepare(shop,[scene],source).Draft);
        var lootSettings=new LootSettings([new(gem,1,1)]);
        if(!lootSettings.SourcesAvailable(await Report(),items))throw new Exception("Combined loot source unavailable.");
        var pickup=LootAuthoring.Create(scene,loot.Id,lootSettings);
        Accept(pickup.Scene,LootAuthoring.Prepare(pickup,[scene],source).Draft);
        int gearValue=GearOption.StableValue(boots.Id);
        var gearSettings=new GearSettings(gearKey,"I",[new(boots,gearValue,125),new(gem,GearOption.StableValue(gem.Id),110)]);
        if(!gearSettings.SourcesAvailable(scene,source?.Document,await Report(),items))throw new Exception("Combined gear source unavailable.");
        var gear=GearAuthoring.Create(scene,gearSettings);
        Accept(gear.Scene,GearAuthoring.Prepare(gear,[scene],source).Draft);
        var questSettings=new ProjectQuestSettings(questKey,[new("Find a gem",gemKey,1,gem),new("Buy boots",bootKey,1,boots)],reward,1);
        if(!questSettings.SourcesAvailable(scene,source?.Document,await Report(),items))throw new Exception("Combined quest source unavailable.");
        var quest=ProjectQuestAuthoring.Create(scene,questSettings);
        Accept(quest.Scene,ProjectQuestAuthoring.Prepare(quest,[scene],source).Draft);
        DayCyclePhase[] phases=[new(65,1,50),new(100,2,0),new(48,1,75),new(18,1,100)];
        var daySettings=new DayCycleSettings(dayKey,phases,[]);
        if(!daySettings.SourcesAvailable(scene,source?.Document,await Report()))throw new Exception("Combined day source unavailable.");
        var day=DayCycleAuthoring.Create(scene,daySettings);
        Accept(day.Scene,DayCycleAuthoring.Prepare(day,[scene],source).Draft);
        WeatherState[] states=[new("Clear",[]),new("Fog",[decor.Id])];
        var weatherSettings=new WeatherSettings(weatherKey,states,1);
        if(!weatherSettings.SourcesAvailable(scene,source?.Document,await Report()))throw new Exception("Combined weather source unavailable.");
        var weather=WeatherAuthoring.Create(scene,weatherSettings);
        Accept(weather.Scene,WeatherAuthoring.Prepare(weather,[scene],source).Draft);
        if(source is not {} composed||composed.Document.Nodes.Length is <=256 or >GraphCompiler.MaxGraphNodes||composed.Document.Functions.Length>GraphFunction.MaxFunctions||
            composed.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.RandomInt)!=1)
            throw new Exception("Combined graph exceeds actual limits or lost loot draw.");
        ShopAuthoring.RequireActions(composed.Document,shop);LootAuthoring.RequireActions(composed.Document,pickup);
        GearAuthoring.RequireActions(composed.Document,gear);ProjectQuestAuthoring.RequireActions(composed.Document,quest);
        DayCycleAuthoring.RequireActions(composed.Document,day);WeatherAuthoring.RequireActions(composed.Document,weather);
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,composed.Document,null);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Combined graph did not reopen.");
        if(!saved.Bytes.SequenceEqual(graph.Bytes)||!saved.Document.Nodes.Select(n=>n.Id).SequenceEqual(composed.Document.Nodes.Select(n=>n.Id)))
            throw new Exception("Combined authoring changed stored identities.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);byte[] graphBytes=saved.Bytes.ToArray();

        // The real editor F5/F6 entry, not a synthetic GraphInstance or a fixture executable.
        await ShowProjectAsync(project);
        // Actual central workflow: existing systems point at exact graph references, new actions open the
        // existing authoring modal. Cancellation must not change any authored bytes.
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Game systems dashboard did not open.");
        var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        T Find<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        var rows=Find<ListBox>(dashboard,"GameSystemsRows");
        var targetPicker=Find<ComboBox>(dashboard,"GameSystemsTarget");
        void SelectSystem(GameSystemsWindow.SystemKind kind,Guid? entity=null)
        {
            rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==kind);
            if(entity is not null)targetPicker.SelectedItem=targetPicker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.Entity==entity);
        }
        SelectSystem(GameSystemsWindow.SystemKind.Shop,merchant.Id);
        if(targetPicker.SelectedItem is not GameSystemsWindow.Target {Node:Guid shopNode,Available:true}||
            !composed.Document.Nodes.Any(n=>n.Id==shopNode&&SceneGraphDraft.ReadId(n,"element_id") is Guid id&&shop.Elements.Contains(id)))
            throw new Exception("Dashboard didn't resolve exact merchant graph evidence.");
        dashboard.UpdateLayout();await Task.Delay(150);CaptureTestWindow(dashboard,"combined-game-systems");
        SelectSystem(GameSystemsWindow.SystemKind.Loot,loot.Id);
        if(targetPicker.SelectedItem is not GameSystemsWindow.Target {Node:Guid lootNode}||
            !composed.Document.Nodes.Any(n=>n.Id==lootNode&&n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==loot.Id))
            throw new Exception("Dashboard didn't resolve exact loot trigger.");
        SelectSystem(GameSystemsWindow.SystemKind.Dialogue,decor.Id);
        var open=Find<Button>(dashboard,"GameSystemsOpen");
        if(!open.IsEnabled)throw new Exception("Dashboard failed to offer a new interaction.");
        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Dashboard did not open the actual dialogue wizard.");
        OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible).Close();
        await Until(()=>!_confirming&&!OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Dashboard cancelled wizard did not finish.");
        if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Dashboard cancellation changed authoring files.");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Combined F5 did not enter native runtime.");
            if(world.AmbientLight!=65||world.CaptureSnapshot().Single(e=>e.Id==decor.Id).Visible||
                world.SessionState.Read(cash)!=12||world.ReadHudValue(speedHud.Binding!)!=100)
                throw new Exception("Combined F5 did not apply initial project state.");
            for(int i=0;i<60;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            if(world.SessionState.Read(dayKey)!=1||world.AmbientLight!=100||world.SessionState.Read(weatherKey)!=1||
                !world.CaptureSnapshot().Single(e=>e.Id==decor.Id).Visible)
                throw new Exception("Combined day and weather did not execute together in F5.");
        }
        finally{StopRuntime();}

        // Real packaged runtime when the release harness supplies one; local fixture checks exporter and playable Data only.
        string? publishedRuntime=Environment.GetEnvironmentVariable("FORGE_TEST_PACKAGED_ROOT");
        bool packaged=!string.IsNullOrWhiteSpace(publishedRuntime);
        string runtimeRoot=packaged?Path.GetFullPath(publishedRuntime!):Path.Combine(root.FullName,"CombinedRuntimeFixture");
        if(!packaged)
        {
            Directory.CreateDirectory(Path.Combine(runtimeRoot,"Engine"));Directory.CreateDirectory(Path.Combine(runtimeRoot,"Editor"));
            File.WriteAllText(Path.Combine(runtimeRoot,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimeRoot,"Engine/forge_abi.dll"),"fixture");
            var notice=Path.Combine(runtimeRoot,"Editor","ThirdPartyNotices","Fixture");
            Directory.CreateDirectory(notice);File.WriteAllText(Path.Combine(notice,"LICENSE.txt"),"Nested notice fixture");
            WriteRuntimeFixtureManifest(runtimeRoot,"ThirdPartyNotices/Fixture/LICENSE.txt");
        }
        string parent=Environment.GetEnvironmentVariable("FORGE_TEST_COMBINED_EXPORT_PARENT")??Path.Combine(root.FullName,"CombinedExport");
        Directory.CreateDirectory(parent);
        var readiness=await ProjectService.InspectGameExportAsync(runtimeRoot,project,scene,true);
        if(!readiness.CanExport)throw new Exception("Combined export is blocked: "+string.Join(", ",readiness.Issues.Select(i=>i.Code)));
        string exe=await ProjectService.ExportGameAsync(runtimeRoot,parent,project,scene,scene.SceneId);
        VerifyExportedNotices(runtimeRoot,Path.GetDirectoryName(exe)!,packaged);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),saves=Path.Combine(root.FullName,"CombinedSaves");
        var exported=await _projectService.OpenAsync(data);var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene)??throw new Exception("Combined exported graph missing.");
        if(exported.ProjectId!=project.ProjectId||exportedScene.SceneId!=scene.SceneId||
            !ProjectItems.List(exported).SequenceEqual(items)||!exportedGraph.Bytes.SequenceEqual(graphBytes)||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,asset))||
            !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Combined export changed source or lost exact item/graph/asset identity.");

        var store=new CheckpointSaveStore(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(50);if(!ready())throw new Exception(error);}
        int Key(string key)=>game.GameSessionStateForTest.Read(key);
        Button? Hud(Guid id)=>game.GetVisualDescendants().OfType<Button>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
        Button Control(string name)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(name));
        bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
        async Task Click(Guid id){await Until(()=>Hud(id) is {IsEnabled:true},"Combined HUD button unavailable: "+id);Hud(id)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(50);}
        void Move(bool held)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=held?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.Escape});
        bool VisibleEntity(Guid id)=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
        bool ProgressDone()=>Key(questKey)==questSettings.Done&&Key(rewardKey)==1&&Key(gemKey)==1&&Key(bootKey)==1&&Key(cash)==7&&Key(stock)==1;
        CheckpointSave captured;
        try
        {
            game.Width=1280;game.Height=720;game.Show();
            await Until(()=>Displays(speedPrefix+"100")&&VisibleEntity(loot.Id),"Combined exported startup HUD/world missing.");
            Move(true);
            await Until(()=>Key(gemKey)==1&&Key(questKey)==1&&Hud(shop.Prompt) is not null,"Combined standalone loot/merchant interaction missing.");
            Move(false);await Click(shop.Prompt);await Click(shop.Offers[0].Buy);
            await Until(ProgressDone,"Combined transaction did not advance/award quest from actual shared item quantities.");
            await Click(shop.Close);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.I});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.I});
            await Click(gear.Options[1].Equip);
            await Until(()=>Key(gearKey)==GearOption.StableValue(gem.Id)&&Displays(speedPrefix+"110")&&Key(gemKey)==1,
                "Combined standalone second equipment option didn't apply.");
            await Click(gear.Options[0].Equip);
            await Until(()=>Key(gearKey)==gearValue&&ProgressDone()&&Displays(speedPrefix+"125"),"Combined real equipment speed or stock wrong.");
            await Click(gear.Close);
            game.UpdateLayout();await Task.Delay(150);game.UpdateLayout();
            CaptureTestWindow(game,"combined-standalone-playing");
            Move(true);await Until(()=>game.GameCheckpointForTest?.Zone==checkpoint.Id,"Combined checkpoint not reached.");
            Move(false);Pause();await Until(()=>Control("GameSaveCheckpoint").IsEnabled,"Combined checkpoint save unavailable.");
            Control("GameSaveCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>store.Exists(),"Combined checkpoint slot not published.");
            captured=store.Load();
            int Saved(string key)=>captured.Session.SingleOrDefault(p=>p.Key==key)?.Value??0;
            if(captured.ZoneId!=checkpoint.Id||Saved(cash)!=7||Saved(stock)!=1||Saved(bootKey)!=1||
                Saved(gemKey)!=1||Saved(rewardKey)!=1||Saved(gearKey)!=gearValue||Saved(questKey)!=questSettings.Done||
                Saved(CollectibleScriptSettings.FlagKey(loot.Id))!=1||Saved(dayKey) is <0 or >3||Saved(weatherKey) is <0 or >1)
                throw new Exception("Combined actual checkpoint omitted gameplay/environment state.");
        }
        finally{game.Close();}

        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=1280;game.Height=720;game.Show();
            await Until(()=>Key(cash)==12&&Key(bootKey)==0&&Displays(speedPrefix+"100"),"Combined standalone new run not independent.");
            Pause();await Until(()=>Control("GameLoadCheckpoint").IsEnabled,"Combined standalone saved slot unavailable.");
            Control("GameLoadCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>ProgressDone()&&Key(gearKey)==gearValue&&Displays(speedPrefix+"125")&&
                game.GameCheckpointForTest?.Zone==checkpoint.Id,"Combined standalone reopen lost shared state or equipment.");
            // Real fixed-step environment continues from the restored phase; HUD always reflects a valid live state.
            await Until(()=>Key(dayKey) is >=0 and <=3&&Key(weatherKey) is >=0 and <=1&&
                Displays(DayCycleAuthoring.Caption(Key(dayKey)))&&Displays(WeatherAuthoring.Caption(states[Key(weatherKey)].Name)),
                "Combined standalone restored environment missing.");
            if(Key(CollectibleScriptSettings.FlagKey(loot.Id))!=1||VisibleEntity(loot.Id)||Hud(quest.Claim) is not null||
                store.Load().Session.Single(p=>p.Key==rewardKey).Value!=1)
                throw new Exception("Combined restore replayed reward or showed collected loot.");
            game.UpdateLayout();await Task.Delay(150);game.UpdateLayout();
            CaptureTestWindow(game,"combined-standalone-restored");
        }
        finally{game.Close();}
        Console.WriteLine(packaged?"Combined packaged Data gameplay PASS; launch Game.exe separately in Windows release harness.":
            "Combined exported Data gameplay PASS (fixture launcher, not an independent executable test).");
    }
}
