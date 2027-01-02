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
            gearKey="Gear.Slot",questKey="Quest.Stage",acceptKey="Quest.DialogueResult",dayKey="Environment.Day",weatherKey="Environment.Weather",
            xpKey="Progress.XP",levelKey="Progress.Level",pointsKey="Progress.Points",masteryKey="Progress.Mastery",enduranceKey="Progress.Endurance";
        const string asset="Assets/Sprites/combined-item.png",speedPrefix="Combined speed: ",supplyKey="Items.Supply";
        var project=await _projectService.CreateAsync(root.FullName,"Combined systems export");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(cash,12),new(stock,2),new(bootKey,0),new(gemKey,0),
            new(rewardKey,0),new(acceptKey,0),new(dayKey,0),new(weatherKey,0),new(xpKey,0),new(supplyKey,2)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,asset));
        var boots=new ForgeItemDefinition(Guid.NewGuid(),"Boots",bootKey,asset,1,6,"none",0,0);
        var gem=new ForgeItemDefinition(Guid.NewGuid(),"Gem",gemKey,asset,1,6,"none",0,0);
        var reward=new ForgeItemDefinition(Guid.NewGuid(),"Reward",rewardKey,asset,1,6,"none",0,0);
        var supplies=new ForgeItemDefinition(Guid.NewGuid(),"Supply",supplyKey,asset,1,6,"consume",1,0);
        ForgeItemDefinition[] items=[boots,gem,reward,..Enumerable.Range(1,8).Select(i=>new ForgeItemDefinition(
            Guid.NewGuid(),"Material "+i,"Items.Material"+i,asset,1,6,"none",0,0)),supplies];
        project=await ProjectService.UpdateItemsAsync(project,items);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var journalScene=await _projectService.CreateSceneAsync(project,"Quest journal room");
        ForgeSceneEntity Entity(string name,double x,double y=0)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,y,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,24));
        // Merchant is off the walking line: the independent proximity area reaches it, the solid body does not block the route.
        var merchant=SceneBox2D.Write(Entity("Merchant",230,45),new SceneBox2D(20,24));
        var giver=Entity("Quest giver",40,45);
        var toJournal=SceneBox2D.Write(Entity("Journal portal",-90),new SceneBox2D(20,24,IsTrigger:true,TriggerAction:7,TargetScene:journalScene.SceneId));
        var journalPlayer=SceneBox2D.Write(Entity("Journal player",0),new SceneBox2D(20,24));
        var fromJournal=SceneBox2D.Write(Entity("Return portal",90),new SceneBox2D(20,24,IsTrigger:true,TriggerAction:7,TargetScene:scene.SceneId));
        journalScene=new ScenePlayer(journalPlayer.Id,80).Write(journalScene with{Entities=[journalPlayer,fromJournal]});
        var loot=SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Loot",90),asset),new SceneBox2D(20,24,IsTrigger:true));
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",420),new SceneBox2D(20,24,IsTrigger:true,TriggerAction:6));
        var decor=ForgeSceneSprite2D.Write(Entity("Weather decoration",300,55),asset);
        var persistent=ForgeSceneTransform2D.WritePersistWorld(ForgeSceneSprite2D.Write(Entity("Remembered sprite",300,-90),asset),true);
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,merchant,giver,toJournal,loot,checkpoint,decor,persistent]});
        var speedHud=new HudText{Id=Guid.NewGuid(),Text=speedPrefix,Binding=new HudBinding{Source=HudValueSource.PlayerSpeedPercent},
            Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=8,Width=240,Height=34,FontSize=18,Color="#FFFFFF"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[speedHud]});

        SceneGraphSource? source=null;
        async Task<ProjectSharedKeyReport> Report()=>await ProjectService.ReadProjectSharedKeysAsync(project,scene,source?.Document,[scene]);
        void Accept(ForgeSceneManifest next,SceneGraphDraft draft)
        {
            scene=next;_=draft.Compile();source=new SceneGraphSource(draft.Document,GraphJson.Serialize(draft.Document));
        }
        VerifyExpandedProgression(scene,source);
        var progressionSettings=new ProgressionSettings(xpKey,levelKey,pointsKey,100,20,1,"P",
            [new("Мастерство",masteryKey,1,10),new("Выносливость",enduranceKey,1,10,3,masteryKey,1)]);
        // Start from the actual central window and publish the real progression wizard.
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);scene=_currentScene!;
        RefreshHierarchy(player.Id);
        byte[] beforeProgression=File.ReadAllBytes(scene.SceneFilePath);
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Progression dashboard did not open.");
        var startDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        Find<ListBox>(startDashboard,"GameSystemsRows").SelectedItem=Find<ListBox>(startDashboard,"GameSystemsRows").Items.OfType<ListBoxItem>()
            .Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==GameSystemsWindow.SystemKind.Progression);
        var progressionPicker=Find<ComboBox>(startDashboard,"GameSystemsTarget");
        progressionPicker.SelectedItem=progressionPicker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.Entity==player.Id);
        var startOpen=Find<Button>(startDashboard,"GameSystemsOpen");
        if(!startOpen.IsEnabled)throw new Exception("Progression not available in central dashboard.");
        startOpen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<ProgressionWindow>().Any(w=>w.IsVisible),"Actual progression wizard did not open.");
        var progressionWindow=OwnedWindows.OfType<ProgressionWindow>().Single(w=>w.IsVisible);
        var rankCount=Find<ComboBox>(progressionWindow,"ProgressionAttributeCount");rankCount.SelectedItem=6;
        progressionWindow.UpdateLayout();
        await Until(()=>Find<Button>(progressionWindow,"ProgressionCreate").IsEnabled&&
            progressionWindow.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="ProgressionName5"&&t.IsEffectivelyVisible),
            "Six-attribute progression form unavailable.");
        progressionWindow.UpdateLayout();await Task.Delay(130);CaptureTestWindow(progressionWindow,"combined-progression-six-attributes");
        rankCount.SelectedItem=2;
        await Until(()=>!progressionWindow.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="ProgressionName5"&&t.IsEffectivelyVisible),
            "Inactive rank fields visible.");
        Find<TextBox>(progressionWindow,"ProgressionName0").Text=progressionSettings.Attributes[0].Name;
        Find<TextBox>(progressionWindow,"ProgressionName1").Text=progressionSettings.Attributes[1].Name;
        Find<TextBox>(progressionWindow,"ProgressionMinLevel1").Text="3";
        Find<ComboBox>(progressionWindow,"ProgressionRequiredRank1").SelectedIndex=1;
        Find<TextBox>(progressionWindow,"ProgressionRankThreshold1").Text="11";
        var createProgression=Find<Button>(progressionWindow,"ProgressionCreate");
        await Until(()=>!createProgression.IsEnabled,"Impossible rank prerequisite accepted.");
        Find<TextBox>(progressionWindow,"ProgressionRankThreshold1").Text="1";
        await Until(()=>createProgression.IsEnabled,"Progression settings not accepted.");
        progressionWindow.UpdateLayout();await Task.Delay(150);CaptureTestWindow(progressionWindow,"combined-progression-authoring");
        createProgression.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Actual progression graph draft did not open.");
        var progressionGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!beforeProgression.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||await ProjectService.ReadSceneGraphSourceAsync(project,scene) is not null)
            throw new Exception("Progression draft wrote before confirmation.");
        Find<Button>(progressionGraph,"GraphSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!progressionGraph.IsVisible&&!_confirming,"Progression Save Together failed.");
        scene=await _projectService.LoadMainSceneAsync(project);
        source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Progression graph did not reopen.");
        // Reopen the existing progression through the same actual dashboard, never reconstructing its UUIDs.
        var priorProgression=ProgressionEdit.Recognize(scene,source.Document)??throw new Exception("Existing progression was not recognized.");
        var priorProgressionSource=source.Document;
        var priorProgressionHud=SceneHud.Elements(scene).Select(h=>h.Id).ToArray();
        var numericEdit=ProgressionEdit.Apply(priorProgression,priorProgression.Settings with{MaxLevel=21},[scene]);
        numericEdit.Draft.Undo(false);
        if(!ReferenceEquals(numericEdit.Draft.Document,priorProgressionSource))throw new Exception("Progression edit was not one Undo.");
        numericEdit.Draft.Undo(true);
        if(!ReferenceEquals(numericEdit.Draft.Document,numericEdit.Expected))throw new Exception("Progression redo lost its exact draft.");
        if(_selectedEntityId!=player.Id)throw new Exception("Progression save lost the player selection.");
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Existing progression dashboard did not open.");
        var editProgressDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        Find<ListBox>(editProgressDashboard,"GameSystemsRows").SelectedItem=Find<ListBox>(editProgressDashboard,"GameSystemsRows").Items.OfType<ListBoxItem>()
            .Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==GameSystemsWindow.SystemKind.Progression);
        var editProgressTarget=Find<ComboBox>(editProgressDashboard,"GameSystemsTarget").SelectedItem as GameSystemsWindow.Target;
        if(editProgressTarget is not {ExistingWizard:true}||editProgressTarget.Entity!=player.Id)
            throw new Exception("Configured progression did not route to its existing authoring window.");
        Find<Button>(editProgressDashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<ProgressionWindow>().Any(w=>w.IsVisible),"Existing progression wizard not opened.");
        var editProgressWindow=OwnedWindows.OfType<ProgressionWindow>().Single(w=>w.IsVisible);
        var editProgressApply=Find<Button>(editProgressWindow,"ProgressionCreate");
        if(editProgressApply.IsEnabled||!Find<TextBox>(editProgressWindow,"ProgressionXp").IsReadOnly||
            Find<ComboBox>(editProgressWindow,"ProgressionAttributeCount").IsEnabled)
            throw new Exception("Progression edit permits identity changes or unmodified apply.");
        Find<TextBox>(editProgressWindow,"ProgressionMaximum").Text="21";
        await Until(()=>editProgressApply.IsEnabled,"Valid existing progression edit not accepted.");
        editProgressWindow.UpdateLayout();await Task.Delay(130);CaptureTestWindow(editProgressWindow,"combined-progression-edit");
        editProgressApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Progression edit draft did not open.");
        var progressEditGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        Find<Button>(progressEditGraph,"GraphSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!progressEditGraph.IsVisible&&!_confirming,"Progression edit Save Together failed.");
        scene=await _projectService.LoadMainSceneAsync(project);
        source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Edited progression did not reopen.");
        var restoredProgression=ProgressionEdit.Recognize(scene,source.Document)??throw new Exception("Edited progression recognition lost.");
        if(restoredProgression.Settings.MaxLevel!=21||restoredProgression.Entry!=priorProgression.Entry||
            !source.Document.Nodes.Select(n=>n.Id).SequenceEqual(priorProgressionSource.Nodes.Select(n=>n.Id))||
            !source.Document.Connections.SequenceEqual(priorProgressionSource.Connections)||
            !SceneHud.Elements(scene).Select(h=>h.Id).SequenceEqual(priorProgressionHud))
            throw new Exception("Progression edit replaced graph/HUD identities or did not persist the new limit.");
        progressionSettings=progressionSettings with{MaxLevel=21};
        string initialDigest=source.Digest;
        if(ProgressionAuthoring.ExperienceKey(scene,source.Document)!=xpKey)throw new Exception("Progression XP binding did not persist.");
        var pTexts=SceneHud.Read(scene).Texts.Where(t=>t.Screen==ProgressionAuthoring.Screen).ToArray();
        var pButtons=SceneHud.Read(scene).Buttons.Where(b=>b.Screen==ProgressionAuthoring.Screen).ToArray();
        var progression=new ProgressionPlan(scene,progressionSettings,pTexts[0].Id,pTexts[1].Id,pTexts[2].Id,pTexts[3].Id,
            pTexts.Skip(4).Select(t=>t.Id).ToArray(),pButtons.Take(2).Select(b=>b.Id).ToArray(),pButtons[2].Id);
        var initialGraph=(await ProjectService.LoadSceneGraphAsync(project,scene))!.Compiled;
        var highXp=GraphSessionState.FromValues([new(xpKey,int.MaxValue)]);
        initialGraph.Instantiate(session:highXp).Start();
        if(highXp.Read(levelKey)!=21||highXp.Read(pointsKey)!=20)throw new Exception("Progression maximum XP overflowed.");
        var negative=GraphSessionState.FromValues([new(xpKey,-1),new(masteryKey,11)]);
        initialGraph.Instantiate(session:negative).Start();
        if(negative.Read(levelKey)!=1||negative.Read(pointsKey)!=0||negative.Read(masteryKey)!=11)
            throw new Exception("Progression corrupted invalid persisted values.");
        // XP-only quests share the existing progression key and never require or mutate an item.
        var xpOnlySettings=new ProjectQuestSettings("Quest.XpOnly",[new("Explore",cash,0)],null,0,xpKey,100);
        if(!xpOnlySettings.SourcesAvailable(scene,source.Document,await Report(),items))
            throw new Exception("XP-only quest source unavailable.");
        var xpOnly=ProjectQuestAuthoring.Create(scene,xpOnlySettings);
        var xpOnlyGraph=ProjectQuestAuthoring.Prepare(xpOnly,[scene],source).Draft.Compile();
        var xpState=GraphSessionState.FromValues([new(cash,0),new(xpKey,0),new(gemKey,1)]);
        xpOnlyGraph.Instantiate(session:xpState).Start();
        xpOnlyGraph.Instantiate(session:xpState).Start();
        if(xpState.Read(xpOnlySettings.StateKey)!=2||xpState.Read(xpKey)!=100||xpState.Read(gemKey)!=1)
            throw new Exception("XP-only quest failed or rewarded twice.");
        var fullXp=GraphSessionState.FromValues([new(cash,0),new(xpKey,int.MaxValue)]);
        xpOnlyGraph.Instantiate(session:fullXp).Start();
        if(fullXp.Read(xpOnlySettings.StateKey)!=1||fullXp.Read(xpKey)!=int.MaxValue)
            throw new Exception("XP-only quest overflowed instead of keeping pending state.");
        // Actual authoring cores append to the same prospective scene and exact previous draft snapshot.
        var shopSettings=new ShopSettings(cash,"Coins",[new(boots,5,1,stock),new(gem,7,1,null,new SharedValueRequirement(levelKey,3))]);
        if(!shopSettings.SourcesAvailable(await Report(),items))throw new Exception("Combined shop source unavailable.");
        scene=ObjectDialogueAuthoring.ZoneScene(scene,merchant.Id,source?.Document,32,32);
        var shop=ShopAuthoring.Create(scene,merchant.Id,shopSettings);
        Accept(shop.Scene,ShopAuthoring.Prepare(shop,[scene],source).Draft);
        var lootSettings=new LootSettings([new(gem,1,1)]);
        if(!lootSettings.SourcesAvailable(await Report(),items))throw new Exception("Combined loot source unavailable.");
        var pickup=LootAuthoring.Create(scene,loot.Id,lootSettings);
        Accept(pickup.Scene,LootAuthoring.Prepare(pickup,[scene],source).Draft);
        int gearValue=GearOption.StableValue(boots.Id);
        var gearSettings=new GearSettings(gearKey,"I",[new(boots,gearValue,125),new(gem,GearOption.StableValue(gem.Id),110,new SharedValueRequirement(levelKey,3))]);
        if(!gearSettings.SourcesAvailable(scene,source?.Document,await Report(),items))throw new Exception("Combined gear source unavailable.");
        var gear=GearAuthoring.Create(scene,gearSettings);
        Accept(gear.Scene,GearAuthoring.Prepare(gear,[scene],source).Draft);
        // The quest is accepted only through an actual generated NPC reply, not injected shared state.
        var conversation=new DialoguePlan{Pages=[new(){Speaker="Quest giver",Line="Help the village?",Answers=[
            new(){Text="Accept the request",Next=0,Actions=[new(){Key=acceptKey,Operation="set",Amount=5}]},new(){Text="Not now",Next=0}]}]};
        if(!ObjectDialogueAuthoring.KeysAvailable(conversation,await Report()))throw new Exception("Combined dialogue result source unavailable.");
        scene=ObjectDialogueAuthoring.ZoneScene(scene,giver.Id,source?.Document,32,32);
        var dialogue=ObjectDialogueAuthoring.Create(scene,giver.Id,conversation,true);
        Accept(dialogue.Scene,ObjectDialogueAuthoring.Prepare(dialogue,[scene],source).Draft);
        var reply=ProjectQuestAuthoring.DialogueAnswers(scene,source?.Document,await Report()).Single();
        if(reply.Owner!=giver.Id||reply.Key!=acceptKey||reply.Value!=5)throw new Exception("Combined quest did not bind the exact NPC reply.");
        var questSettings=new ProjectQuestSettings(questKey,[new("Find a gem",gemKey,1,gem),new("Buy boots",bootKey,1,boots)],reward,1,xpKey,250,
            Title:"Village request",AcceptanceKey:reply.Key,AcceptanceValue:reply.Value);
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
        // The large ordinary inventory must coexist with all seven existing systems in one scene.
        // Its last stack is an actual consumable, using the same quantity store as shop and quest.
        var inventorySettings=new InventorySlotsSettings("Supplies","B",items.Select(i=>i.Slot()).ToArray());
        if(!inventorySettings.SourcesAvailable(scene,source?.Document,await Report(),new HashSet<string>{asset}))
            throw new Exception("Combined inventory sources unavailable.");
        var inventory=InventorySlotsPlan.Create(SceneHud.Read(scene),inventorySettings);
        var inventoryScene=SceneHud.Write(scene,inventory.Hud);
        Accept(inventoryScene,InventorySlotsAuthoring.Prepare(inventoryScene,[inventoryScene],source,inventory).Draft);
        if(SceneHud.Read(scene).Buttons.Length<=16||inventory.Slots.Length!=12)
            throw new Exception("Combined scene does not exercise expanded HUD capacity.");
        if(source is not {} composed||composed.Document.Nodes.Length is <=256 or >GraphCompiler.MaxGraphNodes||composed.Document.Functions.Length>GraphFunction.MaxFunctions||
            composed.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.RandomInt)!=1)
            throw new Exception("Combined graph exceeds actual limits or lost loot draw.");
        ShopAuthoring.RequireActions(composed.Document,shop);LootAuthoring.RequireActions(composed.Document,pickup);
        GearAuthoring.RequireActions(composed.Document,gear);ProjectQuestAuthoring.RequireActions(composed.Document,quest);
        DayCycleAuthoring.RequireActions(composed.Document,day);WeatherAuthoring.RequireActions(composed.Document,weather);
        InventorySlotsAuthoring.RequireActions(composed.Document,inventory);
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,composed.Document,initialDigest);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Combined graph did not reopen.");
        if(!saved.Bytes.SequenceEqual(graph.Bytes)||!saved.Document.Nodes.Select(n=>n.Id).SequenceEqual(composed.Document.Nodes.Select(n=>n.Id)))
            throw new Exception("Combined authoring changed stored identities.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);byte[] graphBytes=saved.Bytes.ToArray();

        // Connect a second real scene to the same item quantities and equipment selection, then add a linked journal.
        var journalSpeed=speedHud with{Id=Guid.NewGuid()};
        journalScene=SceneHud.Write(journalScene,new HudDocument{Version=1,Texts=[journalSpeed]});
        var journalCatalog=new[]{scene,journalScene};
        var sharedReport=await ProjectService.ReadProjectSharedKeysAsync(project,journalScene,null,journalCatalog);
        var loadouts=await SharedLoadoutCatalog.ReadAsync(project,journalScene,null,journalCatalog,sharedReport);
        var invSet=loadouts.Inventories.Single(x=>x.SceneId==scene.SceneId&&x.Settings.Screen==inventorySettings.Screen);
        var gearSet=loadouts.Gear.Single(x=>x.SceneId==scene.SceneId);
        if(!loadouts.SharedGearAvailable(gearSet.Settings,sharedReport,items))throw new Exception("Combined exact shared equipment rejected.");
        // Any unowned writer in another scene makes an equipment key unsafe for reuse.
        var corrupt=sharedReport with{Rows=sharedReport.Rows.Select(r=>r.Key==gearKey?r with{References=[..r.References,
            new ProjectSharedKeyReference(journalScene.SceneId,journalScene.Name,"foreign",new SceneSessionKeyUsage(gearKey,GraphWrites:1))]}:r).ToArray()};
        if(loadouts.SharedGearAvailable(gearSet.Settings,corrupt,items))throw new Exception("Foreign equipment writer accepted.");
        SharedLoadoutPrepared? linked=null;
        var loadoutWindow=new SharedLoadoutWindow([invSet],[gearSet],["B","I","J"],c=>linked=SharedLoadoutAuthoring.Prepare(journalScene,journalCatalog,null,loadouts,c,sharedReport,items,new HashSet<string>{asset}));
        var loadoutDialog=loadoutWindow.ShowDialog<SharedLoadoutChoice?>(this);
        await Task.Delay(150);loadoutWindow.UpdateLayout();
        T PickLoadout<T>(string name)where T:Control=>loadoutWindow.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        PickLoadout<ComboBox>("SharedLoadoutInventory").SelectedIndex=1;PickLoadout<ComboBox>("SharedLoadoutGear").SelectedIndex=1;
        loadoutWindow.UpdateLayout();CaptureTestWindow(loadoutWindow,"combined-shared-loadout");
        var loadoutStatus=PickLoadout<TextBlock>("SharedLoadoutStatus");
        PickLoadout<Button>("SharedLoadoutApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!loadoutWindow.IsVisible,"Shared loadout wizard rejected valid sets: "+loadoutStatus.Text);
        if(await loadoutDialog is null||linked is null||linked.Inventory is not {} linkedInventory||linked.Gear is not {} linkedGear)
            throw new Exception("Shared loadout wizard did not prepare both systems.");
        if(linkedInventory.Slots.Select(s=>s.Spec).SequenceEqual(inventory.Slots.Select(s=>s.Spec))==false||
            linkedInventory.Elements.Intersect(inventory.Elements).Any()||linkedGear.Elements.Intersect(gear.Elements).Any()||linkedGear.Settings.SlotKey!=gearKey)
            throw new Exception("Shared loadout copied local identities or changed item data.");
        var linkedGraph=linked.Draft.Document;linked.Draft.Undo(false);
        if(!ReferenceEquals(linked.Draft.Document,linked.Baseline))throw new Exception("Shared loadout was not one graph undo.");
        linked.Draft.Undo(true);if(!ReferenceEquals(linked.Draft.Document,linkedGraph))throw new Exception("Shared loadout redo changed identities.");
        var journalEntries=QuestJournalCatalog.Read(project,journalCatalog,new Dictionary<Guid,GraphDocument>{{scene.SceneId,graph.Document}});
        var journalEntry=journalEntries.Single(e=>e.State==questKey&&e.SceneId==scene.SceneId&&e.RequiresAcceptance);
        var journalPlan=QuestJournalAuthoring.Create(linked.Scene,new([journalEntry],"J"));
        var journalDraft=QuestJournalAuthoring.Prepare(journalPlan,journalCatalog,new SceneGraphSource(linked.Draft.Document,GraphJson.Serialize(linked.Draft.Document)));
        QuestJournalAuthoring.RequireActions(journalDraft.Draft.Document,journalPlan,journalCatalog);
        await _projectService.SaveSceneAsync(project,journalPlan.Scene);
        journalScene=await _projectService.LoadSceneAsync(project,Path.GetFileName(journalScene.SceneFilePath));
        var journalSaved=await ProjectService.SaveSceneGraphAsync(project,journalScene,journalDraft.Draft.Document,null);
        var journalRow=SceneHud.Read(journalScene).Texts.Single(t=>t.QuestReference==journalEntry.Reference);
        var journalActive=HudLayout.DisplayText(journalRow,1,1);
        var journalComplete=HudLayout.DisplayText(journalRow,questSettings.Done,1);
        if(!journalActive.Contains("Buy boots",StringComparison.Ordinal)||journalActive==journalComplete)
            throw new Exception("Combined journal failed to link the exact second objective.");
        var mirroredCatalog=new[]{scene,journalScene};var mirroredReport=await ProjectService.ReadProjectSharedKeysAsync(project,scene,saved.Document,mirroredCatalog);
        var mirrored=await SharedLoadoutCatalog.ReadAsync(project,scene,new SceneGraphSource(saved.Document,saved.Bytes),mirroredCatalog,mirroredReport);
        if(mirrored.Gear.Length!=2||!mirrored.SharedGearAvailable(gearSet.Settings,mirroredReport,items))throw new Exception("Mirrored gear selection became uneditable.");
        byte[] journalBytes=File.ReadAllBytes(journalScene.SceneFilePath);

        // The real editor F5/F6 entry, not a synthetic GraphInstance or a fixture executable.
        await ShowProjectAsync(project);
        // Actual central workflow: existing systems point at exact graph references, new actions open the
        // existing authoring modal. Cancellation must not change any authored bytes.
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Game systems dashboard did not open.");
        var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        T Find<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        var quotaText=Find<TextBlock>(dashboard,"GameSystemsOverview").Text??"";
        var combinedHud=SceneHud.Read(scene);
        if(!quotaText.Contains(combinedHud.Buttons.Length+"/"+HudLayout.MaxButtons,StringComparison.Ordinal)||
           !quotaText.Contains(combinedHud.Texts.Length+"/"+HudLayout.MaxTexts,StringComparison.Ordinal))
            throw new Exception("Central dashboard does not report actual HUD capacity.");
        var rows=Find<ListBox>(dashboard,"GameSystemsRows");
        var targetPicker=Find<ComboBox>(dashboard,"GameSystemsTarget");
        void SelectSystem(GameSystemsWindow.SystemKind kind,Guid? entity=null)
        {
            rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==kind);
            if(entity is not null)targetPicker.SelectedItem=targetPicker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.Entity==entity);
        }
        var query=Find<TextBox>(dashboard,"GameSystemsSearch");
        var groupFilter=Find<ComboBox>(dashboard,"GameSystemsGroup");
        var stateFilter=Find<ComboBox>(dashboard,"GameSystemsState");
        query.Text="trade "+merchant.Name;
        // TextChanged filtering is queued by Avalonia. The unfiltered dashboard already contains Shop;
        // wait for the exact filtered target set, not just for a row that was present before typing.
        GameSystemsWindow.SystemRow[] BroadRoutes()=>rows.Items.OfType<ListBoxItem>().Select(i=>(GameSystemsWindow.SystemRow)i.Tag!).ToArray();
        await Until(()=>BroadRoutes() is {Length:>0} filtered&&filtered.SelectMany(r=>r.Targets).All(t=>t.Entity==merchant.Id)&&
            filtered.Any(r=>r.Kind==GameSystemsWindow.SystemKind.Shop&&r.Targets.Any(t=>t.Available&&t.Entity==merchant.Id)),
            "Broad trade intent did not resolve only the exact merchant.");
        var broadRoutes=BroadRoutes();
        // Trade can now mean a shop OR a repeatable exchange; neither may refer to a different object.
        if(broadRoutes.SelectMany(r=>r.Targets).Any(t=>t.Entity!=merchant.Id)||
            !broadRoutes.Single(r=>r.Kind==GameSystemsWindow.SystemKind.Shop).Targets.Any(t=>t.Available&&t.Entity==merchant.Id))
            throw new Exception("Broad trade intent lost the exact merchant identity.");
        query.Text="shop "+merchant.Name;
        await Until(()=>rows.Items.OfType<ListBoxItem>().Count()==1,"Specific shop intent did not identify one exact system.");
        if(rows.Items.OfType<ListBoxItem>().Single().Tag is not GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.Shop} searched||
            searched.Targets.Length!=1||searched.Targets[0].Entity!=merchant.Id||targetPicker.SelectedItem is not GameSystemsWindow.Target {Entity:var suggested}||suggested!=merchant.Id)
            throw new Exception("Dashboard search lost exact object or merchant route.");
        stateFilter.SelectedIndex=2;
        if(rows.Items.OfType<ListBoxItem>().Single().Tag is not GameSystemsWindow.SystemRow linkedRow||!linkedRow.Targets.All(GameSystemDiscovery.Linked))
            throw new Exception("Dashboard linked state is not actual target evidence.");
        query.Text="__missing_forge_system__";
        await Until(()=>rows.Items.Count==0&&!Find<Button>(dashboard,"GameSystemsOpen").IsEnabled,"No results retained a stale action.");
        Find<Button>(dashboard,"GameSystemsClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        groupFilter.SelectedIndex=groupFilter.Items.Count-3; // The item/economy path is the second of four paths.
        await Until(()=>rows.Items.Count==9,"Economy path did not list its exact nine steps.");
        if(!rows.Items.OfType<ListBoxItem>().Select(i=>((GameSystemsWindow.SystemRow)i.Tag!).Kind).SequenceEqual(
            new[]{GameSystemsWindow.SystemKind.Items,GameSystemsWindow.SystemKind.Defaults,GameSystemsWindow.SystemKind.Inventory,
            GameSystemsWindow.SystemKind.Gear,GameSystemsWindow.SystemKind.Storage,GameSystemsWindow.SystemKind.CraftStation,
            GameSystemsWindow.SystemKind.Shop,GameSystemsWindow.SystemKind.Loot,GameSystemsWindow.SystemKind.SharedLoadout}))
            throw new Exception("Economy workflow order changed or automated authoring.");
        dashboard.UpdateLayout();await Task.Delay(130);CaptureTestWindow(dashboard,"combined-game-systems-economy-path");
        Find<Button>(dashboard,"GameSystemsClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SelectSystem(GameSystemsWindow.SystemKind.Shop,merchant.Id);
        // Recognized stores route to the editable wizard instead of sending the user into the raw graph.
        // Require the exact generated graph and owner, and exercise the real dashboard command.
        if(targetPicker.SelectedItem is not GameSystemsWindow.Target {Node:null,Available:true,ExistingWizard:true} merchantTarget||
            merchantTarget.Entity!=merchant.Id||ShopEdit.Recognize(scene,composed.Document,merchant.Id,items) is not {} existingShop||
            !existingShop.Nodes.Any(id=>composed.Document.Nodes.Any(n=>n.Id==id&&
                SceneGraphDraft.ReadId(n,"element_id") is Guid element&&shop.Elements.Contains(element))))
            throw new Exception("Dashboard didn't resolve exact editable merchant graph evidence.");
        dashboard.UpdateLayout();await Task.Delay(150);CaptureTestWindow(dashboard,"combined-game-systems");
        Find<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Dashboard did not reopen the actual merchant wizard.");
        OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible).Close();
        await Until(()=>!_confirming&&!OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Dashboard cancelled merchant wizard did not finish.");
        if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Dashboard merchant cancellation changed authoring files.");
        // The dashboard must expose the existing exact inventory directly, even with other panels in the same scene.
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Existing inventory dashboard did not open.");
        dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        rows=Find<ListBox>(dashboard,"GameSystemsRows");targetPicker=Find<ComboBox>(dashboard,"GameSystemsTarget");
        SelectSystem(GameSystemsWindow.SystemKind.Inventory);
        var inventoryTarget=targetPicker.Items.OfType<GameSystemsWindow.Target>().Single(t=>t.Entity==player.Id&&t.ExistingWizard&&t.ActionEntry.HasValue);
        targetPicker.SelectedItem=inventoryTarget;
        Find<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<InventorySlotsEditWindow>().Any(w=>w.IsVisible),"Dashboard did not open the actual existing inventory editor.");
        var inventoryEdit=OwnedWindows.OfType<InventorySlotsEditWindow>().Single(w=>w.IsVisible);
        if(Find<ComboBox>(inventoryEdit,"InventorySlotsEditScreen").Items.Count!=1||
            !Find<ComboBox>(inventoryEdit,"InventorySlotsEditScreen").SelectedItem!.ToString()!.Contains(inventorySettings.Screen))
            throw new Exception("Dashboard existing inventory lost its exact screen.");
        Find<Button>(inventoryEdit,"InventorySlotsEditCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!inventoryEdit.IsVisible&&!_confirming,"Dashboard inventory cancellation did not finish.");
        if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Dashboard inventory cancellation touched saved authoring.");
        RefreshHierarchy(merchant.Id);
        // ShowProjectAsync reloads the scene. The context command must be built from the same
        // live snapshot and selected entity as the inspector, not the earlier fixture instance.
        if(!TryInspectorHeaderTarget(out var liveScene,out var liveMerchant)||liveMerchant.Id!=merchant.Id)
            throw new Exception("Object context did not select the live merchant.");
        InspectorLogicChoices(liveScene,liveMerchant).Single(m=>m.Name=="InspectorLogicGameSystems")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Object context did not open scoped systems.");
        var scopedDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var scopedRows=Find<ListBox>(scopedDashboard,"GameSystemsRows").Items.OfType<ListBoxItem>()
            .Select(i=>(GameSystemsWindow.SystemRow)i.Tag!).ToArray();
        if(scopedRows.Length==0||!scopedRows.Any(r=>r.Kind==GameSystemsWindow.SystemKind.Shop)||
            scopedRows.SelectMany(r=>r.Targets).Any(t=>t.Entity!=merchant.Id))
            throw new Exception("Object context did not retain exact scoped targets.");
        // Reset a search in the actual object dashboard: keep the exact object, rather than silently widening scope.
        var scopedSearch=Find<TextBox>(scopedDashboard,"GameSystemsSearch");
        var scopedList=Find<ListBox>(scopedDashboard,"GameSystemsRows");
        scopedSearch.Text="__missing_scoped_system__";
        await Until(()=>scopedList.Items.Count==0&&!Find<Button>(scopedDashboard,"GameSystemsOpen").IsEnabled,
            "An empty scoped search retained a stale action.");
        Find<Button>(scopedDashboard,"GameSystemsClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>scopedSearch.Text==""&&scopedList.Items.Count>0,"Scoped search did not restore results.");
        var resetRows=scopedList.Items.OfType<ListBoxItem>().Select(i=>(GameSystemsWindow.SystemRow)i.Tag!).ToArray();
        if(!resetRows.Any(r=>r.Kind==GameSystemsWindow.SystemKind.Shop)||resetRows.SelectMany(r=>r.Targets).Any(t=>t.Entity!=merchant.Id)||
            Find<ComboBox>(scopedDashboard,"GameSystemsGroup").SelectedIndex!=1)
            throw new Exception("Reset silently discarded the selected object.");
        // The exact scoped object can be found on canvas without opening a different wizard or changing saved authoring.
        scopedList.SelectedItem=scopedList.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.Shop});
        scopedDashboard.UpdateLayout();await Task.Delay(130);CaptureTestWindow(scopedDashboard,"combined-game-systems-object-reset");
        var locateObject=Find<Button>(scopedDashboard,"GameSystemsLocate");
        if(!locateObject.IsVisible)throw new Exception("Exact object route did not expose scene location.");
        locateObject.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!scopedDashboard.IsVisible&&!_confirming&&_selectedEntityId==merchant.Id,"Scoped locate did not select the exact object.");
        if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Object location changed authoring files.");
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Dashboard did not reopen after merchant cancellation.");
        dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        rows=Find<ListBox>(dashboard,"GameSystemsRows");targetPicker=Find<ComboBox>(dashboard,"GameSystemsTarget");
        SelectSystem(GameSystemsWindow.SystemKind.Loot);
        if(targetPicker.SelectedItem is not GameSystemsWindow.Target {Available:false} blockedLoot||blockedLoot.Entity!=merchant.Id||
            Find<Button>(dashboard,"GameSystemsOpen").IsEnabled)
            throw new Exception("The dashboard silently suggested another loot object instead of explaining the selected merchant.");
        SelectSystem(GameSystemsWindow.SystemKind.Loot,loot.Id);
        if(targetPicker.SelectedItem is not GameSystemsWindow.Target {Node:null,Available:true,ExistingWizard:true} lootTarget||
            lootTarget.Entity!=loot.Id||LootEdit.Recognize(scene,composed.Document,loot.Id,items) is not {} existingLoot||
            !composed.Document.Nodes.Any(n=>n.Id==existingLoot.Entry&&n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==loot.Id))
            throw new Exception("Dashboard didn't resolve exact editable loot trigger.");
        Find<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<LootWindow>().Any(w=>w.IsVisible),"Dashboard did not reopen the actual loot editor.");
        OwnedWindows.OfType<LootWindow>().Single(w=>w.IsVisible).Close();
        await Until(()=>!_confirming&&!OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Dashboard cancelled loot wizard did not finish.");
        if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
            !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
            throw new Exception("Dashboard loot cancellation changed authoring files.");
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Dashboard did not reopen after loot cancellation.");
        dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        rows=Find<ListBox>(dashboard,"GameSystemsRows");targetPicker=Find<ComboBox>(dashboard,"GameSystemsTarget");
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
        // The detached library can be used without selecting a character or saving dirty scene data.
        var originalScene=_currentScene??throw new Exception("Missing active scene.");
        var dirtyScene=originalScene with{Name=originalScene.Name+" (unsaved)"};
        _currentScene=dirtyScene;
        try
        {
            OnProjectDialogueClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Standalone dialogue board required scene save.");
            var libraryBoard=OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible);
            if(libraryBoard.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="DialogueBoardApply"))
                throw new Exception("Detached board can mutate the graph.");
            Find<TextBox>(libraryBoard,"DialogueLine0").Text="Detached project dialogue";
            libraryBoard.UpdateLayout();await Task.Delay(150);CaptureTestWindow(libraryBoard,"combined-dialogue-library");
            Find<Button>(libraryBoard,"DialogueLibrarySave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>libraryBoard.OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Dialogue save dialog missing.");
            var saveDialog=libraryBoard.OwnedWindows.Single(w=>w.IsVisible&&w.IsDialog);
            Find<TextBox>(saveDialog,"DialogueLibraryName").Text="Detached scenario";
            Find<Button>(saveDialog,"DialogueLibrarySaveApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ProjectDialogueLibrary.Listing listing;
            for(int wait=0;;wait++)
            {
                listing=await ProjectDialogueLibrary.ReadCatalogAsync(project);
                if(listing.Entries.Any(e=>e.Name=="Detached scenario"))break;
                if(wait>=100)throw new Exception("Dialogue library copy was not saved.");
                await Task.Delay(30);
            }
            var detached=await ProjectDialogueLibrary.ReadSelectedAsync(project,listing.Entries.Single(e=>e.Name=="Detached scenario"));
            if(detached.Plan.Pages[0].Line!="Detached project dialogue"||!ReferenceEquals(_currentScene,dirtyScene))
                throw new Exception("Library saved wrong dialogue or changed dirty scene.");
            var initialEntry=listing.Entries.Single(e=>e.Name=="Detached scenario");
            await Until(()=>libraryBoard.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains(initialEntry.Id.ToString("N")[..8],StringComparison.Ordinal)==true),"Initial library save did not return to the editor.");
            Find<TextBox>(libraryBoard,"DialogueLine0").Text="Updated project dialogue";
            Find<Button>(libraryBoard,"DialogueLibrarySave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>libraryBoard.OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Dialogue update dialog missing.");
            var updateDialog=libraryBoard.OwnedWindows.Single(w=>w.IsVisible&&w.IsDialog);
            Find<TextBox>(updateDialog,"DialogueLibraryName").Text="Renamed scenario";
            updateDialog.UpdateLayout();await Task.Delay(130);CaptureTestWindow(updateDialog,"combined-dialogue-library-update");
            Find<Button>(updateDialog,"DialogueLibraryUpdateApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ProjectDialogueLibrary.Entry? updatedEntry=null;
            for(int wait=0;;wait++)
            {
                listing=await ProjectDialogueLibrary.ReadCatalogAsync(project);
                updatedEntry=listing.Entries.SingleOrDefault(e=>e.Id==initialEntry.Id&&e.Name=="Renamed scenario");
                if(updatedEntry is not null)break;
                if(wait>=100)throw new Exception("Dialogue update did not preserve source identity.");
                await Task.Delay(30);
            }
            if(updatedEntry.Digest==initialEntry.Digest||listing.Entries.Any(e=>e.Name=="Detached scenario")||
                (await ProjectDialogueLibrary.ReadSelectedAsync(project,updatedEntry)).Plan.Pages[0].Line!="Updated project dialogue")
                throw new Exception("Dialogue update did not publish the exact selected revision.");
            bool staleRejected=false;
            try{_=await ProjectDialogueLibrary.UpdateAsync(project,initialEntry,"Stale edit",detached.Plan);}
            catch(InvalidDataException){staleRejected=true;}
            if(!staleRejected||(await ProjectDialogueLibrary.ReadSelectedAsync(project,updatedEntry)).Plan.Pages[0].Line!="Updated project dialogue")
                throw new Exception("Stale dialogue edit replaced a newer revision.");
            libraryBoard.Close();
            await Until(()=>!_confirming&&!libraryBoard.IsVisible,"Detached dialogue close failed.");
            if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||
                !(await ProjectService.ReadSceneGraphSourceAsync(project,scene))!.Bytes.SequenceEqual(graphBytes))
                throw new Exception("Standalone dialogue saved scene or graph unexpectedly.");
        }
        finally{_currentScene=originalScene;}
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Dialogue library dashboard missing.");
        var libraryDashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var libraryRows=Find<ListBox>(libraryDashboard,"GameSystemsRows");
        libraryRows.SelectedItem=libraryRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow r&&r.Kind==GameSystemsWindow.SystemKind.DialogueLibrary);
        var libraryOpen=Find<Button>(libraryDashboard,"GameSystemsOpen");
        if(!libraryOpen.IsEnabled||Find<ComboBox>(libraryDashboard,"GameSystemsTarget").IsVisible)
            throw new Exception("Independent dialogue entry incorrectly requires a scene object.");
        libraryOpen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Dashboard did not open detached dialogue board.");
        OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible).Close();
        await Until(()=>!_confirming&&!OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog),"Detached dashboard close failed.");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Combined F5 did not enter native runtime.");
            if(world.AmbientLight!=65||world.CaptureSnapshot().Single(e=>e.Id==decor.Id).Visible||
                world.SessionState.Read(cash)!=12||world.SessionState.Read(levelKey)!=1||world.SessionState.Read(pointsKey)!=0||world.ReadHudValue(speedHud.Binding!)!=100)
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
        var exportedJournal=(await _projectService.LoadSceneCatalogAsync(exported)).Single(s=>s.SceneId==journalScene.SceneId);
        var exportedJournalGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedJournal)??throw new Exception("Combined exported journal graph missing.");
        if(!exportedJournalGraph.Bytes.SequenceEqual(journalSaved.Bytes)||SceneHud.Read(exportedJournal).Texts.Single(t=>t.Id==journalRow.Id).QuestReference!=journalEntry.Reference||
            !File.ReadAllBytes(journalScene.SceneFilePath).SequenceEqual(journalBytes))throw new Exception("Combined export changed the journal or source quest reference.");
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
        void Move(bool held,PhysicalKey key=PhysicalKey.D)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=held?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        async Task VisitJournal(string expected)
        {
            Move(true,PhysicalKey.A);
            await Until(()=>game.GameSceneIdForTest==journalScene.SceneId,"Combined journal portal did not change the active scene.");
            Move(false,PhysicalKey.A);
            await Click(journalPlan.Panel.OpenButton!.Value);
            await Until(()=>Displays(expected),"Remote journal did not display real committed quest stage: "+expected);
            await Click(journalPlan.Panel.CloseButton!.Value);
        }
        async Task ReturnToQuest()
        {
            Move(true);await Until(()=>game.GameSceneIdForTest==scene.SceneId,"Combined return portal did not restore the source scene.");Move(false);
        }
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.Escape});
        bool VisibleEntity(Guid id)=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
        bool ProgressDone()=>Key(questKey)==questSettings.Done&&Key(rewardKey)==1&&Key(gemKey)==1&&Key(bootKey)==1&&Key(cash)==7&&Key(stock)==1&&Key(xpKey)==250&&Key(levelKey)==3;
        CheckpointSave captured;
        try
        {
            game.Width=1280;game.Height=720;game.Show();
            await Until(()=>Displays(speedPrefix+"100")&&VisibleEntity(loot.Id),"Combined exported startup HUD/world missing.");
            await Until(()=>Hud(dialogue.Prompt!.Value) is not null,"Combined quest giver prompt unavailable.");
            await Click(dialogue.Prompt!.Value);await Click(dialogue.Replies[1]);
            if(Key(questSettings.AcceptedKey)!=0||Key(acceptKey)!=0)throw new Exception("Declining quest incorrectly accepted it.");
            await Click(dialogue.Prompt!.Value);await Click(dialogue.Replies[0]);
            await Until(()=>Key(questSettings.AcceptedKey)==1&&Key(acceptKey)==5,"Actual NPC reply did not accept the quest.");
            Move(true);await Until(()=>Key(gemKey)==1&&Key(questKey)==1,"Accepted quest did not reach its second objective.");Move(false);
            await VisitJournal(journalActive);
            if(Key(questKey)!=1||Key(questSettings.AcceptedKey)!=1||Key(rewardKey)!=0||Key(xpKey)!=0)throw new Exception("Remote active journal changed quest or awarded it early.");
            await ReturnToQuest();Move(true);await Until(()=>Hud(shop.Prompt) is not null,"Merchant interaction missing after return.");Move(false);
            // The owned gem is not equipable at level one; the trade gate also cannot spend money.
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.I});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.I});
            await Click(gear.Options[1].Equip);
            if(Key(gearKey)!=0||!Displays(speedPrefix+"100"))throw new Exception("Combined level gate allowed gear early.");
            await Click(gear.Close);
            await Click(shop.Prompt);await Click(shop.Offers[1].Buy);
            if(Key(cash)!=12||Key(gemKey)!=1)throw new Exception("Combined level gate spent money early.");
            await Click(shop.Offers[0].Buy);
            await Until(ProgressDone,"Combined transaction did not advance/award quest from actual shared item quantities.");
            await Click(shop.Close);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.B});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.B});
            await Until(()=>Hud(inventory.Use) is not null&&Hud(shop.Prompt) is null,"Open inventory did not suppress the overlapping vendor prompt.");
            // The real runtime gates input as well as rendering. Independent counters stay visible.
            if(game.GameRuntimeForTest.QueueHudClick(shop.Prompt)||!Displays(speedPrefix+"100"))
                throw new Exception("Modal focus permitted a hidden trade input or hid the independent HUD.");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.I});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.I});
            await Until(()=>Hud(gear.Close) is not null&&Hud(inventory.Use) is null,
                "Opening gear did not take focus from the inventory.");
            if(game.GameRuntimeForTest.QueueHudClick(inventory.Use))
                throw new Exception("Background inventory accepted a click while gear owned focus.");
            await Click(gear.Close);
            await Until(()=>Hud(inventory.Use) is not null&&Hud(gear.Close) is null&&Hud(shop.Prompt) is null,
                "Closing gear did not restore the already opened inventory.");
            await Click(inventory.Slots[^1].Selector);
            await Click(inventory.Use);
            await Until(()=>Key(supplyKey)==1,"Combined inventory did not consume the last shared stack.");
            game.UpdateLayout();await Task.Delay(150);CaptureTestWindow(game,"combined-standalone-twelve-inventory");
            await Click(inventory.Close);
            await Until(()=>Hud(inventory.Use) is null&&Hud(shop.Prompt) is not null,"Combined inventory close did not restore the vendor prompt.");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.I});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.I});
            await Click(gear.Options[1].Equip);
            await Until(()=>Key(gearKey)==GearOption.StableValue(gem.Id)&&Displays(speedPrefix+"110")&&Key(gemKey)==1,
                "Combined standalone second equipment option didn't apply.");
            await Click(gear.Options[0].Equip);
            await Until(()=>Key(gearKey)==gearValue&&ProgressDone()&&Displays(speedPrefix+"125"),"Combined real equipment speed or stock wrong.");
            await Click(gear.Close);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.P});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.P});
            await Until(()=>Key(pointsKey)==2&&Hud(progression.Upgrade[0]) is not null,"Combined XP didn't generate points and panel.");
            await Click(progression.Upgrade[1]);
            if(Key(enduranceKey)!=0||Key(pointsKey)!=2)throw new Exception("Rank prerequisite spent points before mastery.");
            await Click(progression.Upgrade[0]);
            await Until(()=>Key(masteryKey)==1&&Key(pointsKey)==1,"Combined first attribute upgrade failed.");
            await Click(progression.Upgrade[1]);
            await Until(()=>Key(enduranceKey)==1&&Key(pointsKey)==0,"Combined second attribute upgrade failed.");
            await Click(progression.Upgrade[0]);
            if(Key(masteryKey)!=1||Key(pointsKey)!=0)throw new Exception("Combined upgrade incorrectly spent unavailable points.");
            game.UpdateLayout();await Task.Delay(150);CaptureTestWindow(game,"combined-progression");
            await Click(progression.Close);
            game.UpdateLayout();await Task.Delay(150);game.UpdateLayout();
            CaptureTestWindow(game,"combined-standalone-playing");
            Move(true);await Until(()=>game.GameCheckpointForTest?.Zone==checkpoint.Id,"Combined checkpoint not reached.");
            Move(false);Pause();await Until(()=>Control("GameSaveCheckpoint").IsEnabled,"Combined checkpoint save unavailable.");
            Control("GameSaveCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>store.Exists(),"Combined checkpoint slot not published.");
            captured=store.Load();
            int Saved(string key)=>captured.Session.SingleOrDefault(p=>p.Key==key)?.Value??0;
            if(captured.Version!=CheckpointSaveCodec.WorldPoseVersion||captured.WorldObjects?.SingleOrDefault() is not {} savedObject||
                savedObject.SceneId!=scene.SceneId||savedObject.EntityId!=persistent.Id||savedObject.X!=300||savedObject.Y!=-90||!savedObject.Visible||savedObject.Pose is not {RotationDegrees:0,ScaleX:1,ScaleY:1})
                throw new Exception("Combined checkpoint omitted exact marked world object.");
            if(captured.ZoneId!=checkpoint.Id||Saved(cash)!=7||Saved(stock)!=1||Saved(bootKey)!=1||
                Saved(gemKey)!=1||Saved(rewardKey)!=1||Saved(supplyKey)!=1||Saved(gearKey)!=gearValue||Saved(questKey)!=questSettings.Done||Saved(questSettings.AcceptedKey)!=1||Saved(acceptKey)!=5||Saved(xpKey)!=250||Saved(levelKey)!=3||Saved(pointsKey)!=0||Saved(masteryKey)!=1||Saved(enduranceKey)!=1||
                Saved(CollectibleScriptSettings.FlagKey(loot.Id))!=1||Saved(dayKey) is <0 or >3||Saved(weatherKey) is <0 or >1)
                throw new Exception("Combined actual checkpoint omitted gameplay/environment state.");
        }
        finally{game.Close();}

        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=1280;game.Height=720;game.Show();
            await Until(()=>Key(cash)==12&&Key(bootKey)==0&&Key(supplyKey)==2&&Key(questSettings.AcceptedKey)==0&&Key(acceptKey)==0&&Displays(speedPrefix+"100"),"Combined standalone new run not independent.");
            Pause();await Until(()=>Control("GameLoadCheckpoint").IsEnabled,"Combined standalone saved slot unavailable.");
            Control("GameLoadCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>ProgressDone()&&Key(gearKey)==gearValue&&Displays(speedPrefix+"125")&&
                game.GameCheckpointForTest?.Zone==checkpoint.Id&&Key(questSettings.AcceptedKey)==1&&Key(acceptKey)==5&&Key(supplyKey)==1&&Key(pointsKey)==0&&Key(masteryKey)==1&&Key(enduranceKey)==1,"Combined standalone reopen lost shared state or equipment.");
            // Real fixed-step environment continues from the restored phase; HUD always reflects a valid live state.
            await Until(()=>Key(dayKey) is >=0 and <=3&&Key(weatherKey) is >=0 and <=1&&
                Displays(DayCycleAuthoring.Caption(Key(dayKey)))&&Displays(WeatherAuthoring.Caption(states[Key(weatherKey)].Name)),
                "Combined standalone restored environment missing.");
            if(Key(CollectibleScriptSettings.FlagKey(loot.Id))!=1||VisibleEntity(loot.Id)||Hud(quest.Claim) is not null||
                store.Load().Session.Single(p=>p.Key==rewardKey).Value!=1)
                throw new Exception("Combined restore replayed reward or showed collected loot.");
            game.UpdateLayout();await Task.Delay(150);game.UpdateLayout();
            CaptureTestWindow(game,"combined-standalone-restored");
            await VisitJournal(journalComplete);
            await Until(()=>Displays(speedPrefix+"125")&&Key(gearKey)==gearValue&&Key(supplyKey)==1,"Mirrored equipment or stock lost on scene transition.");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.B});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.B});
            await Until(()=>Hud(linkedInventory.Use) is not null,"Mirrored inventory did not open.");
            await Click(linkedInventory.Close);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.I});
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.I});
            await Until(()=>Hud(linkedGear.Close) is not null,"Mirrored equipment did not open.");
            await Click(linkedGear.Close);
            if(!ProgressDone()||Key(questSettings.AcceptedKey)!=1||store.Load().Session.Single(p=>p.Key==rewardKey).Value!=1)
                throw new Exception("Restored remote journal re-awarded the completed quest.");
        }
        finally{game.Close();}
        Console.WriteLine(packaged?"Combined packaged Data gameplay PASS; launch Game.exe separately in Windows release harness.":
            "Combined exported Data gameplay PASS (fixture launcher, not an independent executable test).");
    }
    /// <summary>Expanded rank panels stay in bounds; a six-rank graph uses the actual existing progression dispatch.</summary>
    private static void VerifyExpandedProgression(ForgeSceneManifest scene,SceneGraphSource? source)
    {
        foreach(int count in new[]{1,3,4,5,6})
        {
            var attributes=Enumerable.Range(0,count).Select(i=>new ProgressionAttribute("Rank "+i,"Test.Progress.Rank"+i,i+1,1)).ToArray();
            if(count==6)attributes[^1]=attributes[^1] with{MinimumLevel=9,RequiredRankKey=attributes[0].Key,RequiredRank=1};
            var settings=new ProgressionSettings("Test.Progress.Xp","Test.Progress.Level","Test.Progress.Points",100,20,2,"P",attributes);
            var plan=ProgressionAuthoring.Create(scene,settings);
            var hud=SceneHud.Read(plan.Scene);
            var ids=plan.Elements.ToHashSet();
            foreach(var (w,h) in new[]{(1920d,1080d),(1024d,768d),(768d,1024d)})
            {
                var layout=HudLayout.Arrange(hud,w,h).Where(p=>ids.Contains(p.Element.Id)).ToArray();
                if(layout.Length!=5+2*count||layout.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                    throw new Exception("Expanded progression panel clipping.");
                for(int i=0;i<layout.Length;i++)for(int j=i+1;j<layout.Length;j++)
                    if(Math.Min(layout[i].X+layout[i].Width,layout[j].X+layout[j].Width)-Math.Max(layout[i].X,layout[j].X)>.001&&
                        Math.Min(layout[i].Y+layout[i].Height,layout[j].Y+layout[j].Height)-Math.Max(layout[i].Y,layout[j].Y)>.001)
                        throw new Exception("Expanded progression overlap.");
            }
            if(count!=6)continue;
            var prepared=ProgressionAuthoring.Prepare(plan,[plan.Scene],source);
            var state=GraphSessionState.FromValues([new(settings.ExperienceKey,700)]);
            var live=prepared.Draft.Compile().Instantiate(session:state);_=live.Start();
            if(state.Read(settings.LevelKey)!=8||state.Read(settings.PointsKey)!=14)throw new Exception("Expanded progression initial points incorrect.");
            _=live.KeyChanged("P",true,GraphCompiler.MaxExecutionSteps);
            var rejected=live.ClickUi(plan.Upgrade[^1],GraphCompiler.MaxExecutionSteps);
            if(rejected.Message!=settings.LevelRequirement(attributes[^1])||state.Read(attributes[^1].Key)!=0||state.Read(settings.PointsKey)!=14)
                throw new Exception("Level prerequisite not enforced before rank write.");
            _=live.ClickUi(plan.Upgrade[0],GraphCompiler.MaxExecutionSteps);
            if(!state.TryWrite(settings.ExperienceKey,800))throw new Exception("Cannot update XP.");
            // Load the same exact graph and shared values; rank/point derivation and prerequisites must survive.
            var reloaded=state.Clone();
            live=prepared.Draft.Compile().Instantiate(session:reloaded);_=live.Start();
            _=live.KeyChanged("P",true,GraphCompiler.MaxExecutionSteps);_=live.ClickUi(plan.Upgrade[^1],GraphCompiler.MaxExecutionSteps);
            if(reloaded.Read(attributes[^1].Key)!=1||reloaded.Read(settings.PointsKey)!=15-count)throw new Exception("Last attribute upgrade did not consume exact points.");
            _=live.ClickUi(plan.Upgrade[^1],GraphCompiler.MaxExecutionSteps);
            if(reloaded.Read(attributes[^1].Key)!=1||reloaded.Read(settings.PointsKey)!=15-count)throw new Exception("Attribute exceeded its cap.");
            var restored=reloaded.Clone();_=prepared.Draft.Compile().Instantiate(session:restored).Start();
            if(restored.Read(settings.PointsKey)!=15-count||restored.Read(attributes[^1].Key)!=1)
                throw new Exception("Expanded progression restore duplicated points.");
            prepared.Draft.Undo(false);
            if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Expanded progression was not one Undo.");
        }
    }

}
