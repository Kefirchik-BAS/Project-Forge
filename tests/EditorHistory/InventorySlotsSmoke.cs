using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private const string InventoryTestAsset="Assets/Sprites/crystal.png",InventoryTestMedkits="Inventory.Medkits",InventoryTestCoins="Inventory.Coins";
    private static ForgeSceneManifest InventoryFixture(ForgeSceneManifest scene)
    {
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Object("Actor",0),new SceneBox2D(4,4));
        var damage=SceneBox2D.Write(Object("Damage",100),new SceneBox2D(8,20,IsTrigger:true,TriggerAction:4,TriggerAmount:60));
        var checkpoint=SceneBox2D.Write(Object("Checkpoint",160),new SceneBox2D(12,20,IsTrigger:true,TriggerAction:6));
        var hud=new HudDocument{Version=1,Texts=[new HudText{Id=Guid.NewGuid(),Text="Previous HUD",Anchor=HudAnchor.TopLeft,OffsetX=6,OffsetY=6,Width=200,Height=30,FontSize=16,Color="#FFFFFF"}]};
        return SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,damage,checkpoint]}),hud);
    }
    private static InventorySlotsSettings InventoryFixtureSettings(bool third=false)=>new("Items","I",third?
        [new("Medkit",InventoryTestMedkits,InventoryTestAsset,InventorySlotAction.Heal,2,25),new("Coin",InventoryTestCoins,InventoryTestAsset,InventorySlotAction.Consume,1,0),new("Gem","Inventory.Gems",InventoryTestAsset,InventorySlotAction.None,0,0)]:
        [new("Medkit",InventoryTestMedkits,InventoryTestAsset,InventorySlotAction.Heal,2,25),new("Coin",InventoryTestCoins,InventoryTestAsset,InventorySlotAction.Consume,1,0)]);

    /// <summary>Portable exact graph compiler and authored layout checks, independent of a native window/solver.</summary>
    internal static void VerifyInventorySlotsCoreForSmoke()
    {
        var scene=InventoryFixture(new ForgeSceneManifest{SceneId=Guid.NewGuid()});
        var original=MessageGraph("Existing logic");var source=new SceneGraphSource(original,GraphJson.Serialize(original));
        var baseHud=SceneHud.Read(scene);var plan=InventorySlotsPlan.Create(baseHud,InventoryFixtureSettings(true));
        var proposed=SceneHud.Write(scene,plan.Hud);
        var prepared=InventorySlotsAuthoring.Prepare(proposed,[proposed],source,plan);
        var authored=prepared.Draft.Document;
        if(!original.Events.All(e=>authored.Events.Contains(e))||!baseHud.Texts.All(t=>plan.Hud.Texts.Contains(t))||
            plan.Elements.Length!=12||plan.Elements.Distinct().Count()!=12||!prepared.Baseline.Nodes.SequenceEqual(original.Nodes))
            throw new Exception("Inventory replaced prior authored elements, events or IDs.");
        InventorySlotsAuthoring.RequireActions(authored,plan);
        prepared.Draft.Undo(false);bool rejected=false;
        try{InventorySlotsAuthoring.RequireActions(prepared.Draft.Document,plan);}catch(InvalidOperationException){rejected=true;}
        if(!rejected||!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Inventory Undo or save guard failed.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Inventory redo lost UUIDs.");
        foreach(var (w,h) in new[]{(1920d,1080d),(1280d,720d),(1024d,768d),(768d,1024d)})
        {
            var placements=HudLayout.Arrange(plan.Hud,w,h).Where(p=>plan.Elements.Contains(p.Element.Id)).ToArray();
            if(placements.Length!=12||placements.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                throw new Exception("Inventory viewport clipping.");
            for(int i=0;i<placements.Length;i++)for(int j=i+1;j<placements.Length;j++)
            {
                var a=placements[i];var b=placements[j];
                if(Math.Min(a.X+a.Width,b.X+b.Width)-Math.Max(a.X,b.X)>.001&&Math.Min(a.Y+a.Height,b.Y+b.Height)-Math.Max(a.Y,b.Y)>.001)
                    throw new Exception("Inventory authored elements overlap.");
            }
        }
        var session=GraphSessionState.FromValues([new(InventoryTestMedkits,2),new(InventoryTestCoins,1),new("Inventory.Gems",5)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:session);
        var start=runtime.Start(new(100,0,0));
        bool Visibility(GraphDispatchResult result,bool shown)=>result.Commands.Count(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.Visible==shown&&c.HudElementId is Guid id&&plan.Elements.Contains(id))==12;
        if(start.Message!="Existing logic"||!Visibility(start,false)||!Visibility(runtime.KeyChanged("I",true,GraphCompiler.MaxNodes),true))throw new Exception("Inventory start or toggle lost previous logic.");
        GraphDispatchResult Click(Guid id,int health=100)=>runtime.ClickUi(id,GraphCompiler.MaxNodes,new(health,0,0));
        _=Click(plan.Use);_=Click(plan.Slots[0].Selector);var full=Click(plan.Use);
        if(session.Read(InventoryTestMedkits)!=2||full.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeHealth))throw new Exception("Inventory consumed with full health or no choice.");
        var healed=Click(plan.Use,40);
        if(session.Read(InventoryTestMedkits)!=0||healed.Commands.Count(c=>c.Kind==GraphGameCommandKind.ChangeHealth&&c.Value==25)!=1)throw new Exception("Inventory exact heal/cost wrong.");
        _=Click(plan.Slots[1].Selector);_=Click(plan.Use);_=Click(plan.Use);
        _=Click(plan.Slots[2].Selector);_=Click(plan.Use);
        if(session.Read(InventoryTestCoins)!=0||session.Read("Inventory.Gems")!=5||!Visibility(Click(plan.Close),false))throw new Exception("Inventory resource/view-only/close failed.");
        // The interactive rehearsal uses the ordinary compiled graph, not duplicated effect arithmetic.
        var trial=InventorySlotsPreviewSession.Create(scene,plan,key=>key==InventoryTestMedkits?4:2,40);
        if(trial.IsOpen||trial.Click(plan.Use))throw new Exception("Inventory rehearsal accepts hidden input.");
        trial.Toggle();if(!trial.IsOpen||!trial.Click(plan.Slots[0].Selector)||!trial.Click(plan.Use)||trial.Health!=65||trial.ReadQuantity(InventoryTestMedkits)!=2)
            throw new Exception("Inventory rehearsal did not execute the authored effect.");
        trial.Click(plan.Use);trial.Click(plan.Use);
        if(trial.Health!=90||trial.ReadQuantity(InventoryTestMedkits)!=0)throw new Exception("Inventory rehearsal did not respect empty stock.");
        trial.Click(plan.Close);if(trial.IsOpen||trial.Click(plan.Use))throw new Exception("Inventory rehearsal close did not gate input.");
        trial.Toggle();if(!trial.IsOpen||trial.ReadQuantity(InventoryTestMedkits)!=0||trial.Health!=90)throw new Exception("Inventory rehearsal lost its detached state.");
        var reset=InventorySlotsPreviewSession.Create(scene,plan,_=>4,100);reset.Toggle();reset.Click(plan.Slots[0].Selector);reset.Click(plan.Use);
        if(reset.Health!=100||reset.ReadQuantity(InventoryTestMedkits)!=4||trial.Health!=90||
            !original.Events.All(e=>authored.Events.Contains(e))||plan.Hud.Texts.Single(t=>t.Id==plan.Detail).Text!=EditorLocalization.Get("InventorySlotChoose"))
            throw new Exception("Inventory rehearsal reset or full health protection failed.");
        VerifyInventorySlotsEditCoreForSmoke();
        VerifyExpandedInventorySlots(scene,source);
        VerifyInventorySharedEffect(scene,source);
        VerifyCatalogueCraftCore(scene,source);

    }

    private static void VerifyCatalogueCraftCore(ForgeSceneManifest scene,SceneGraphSource source)
    {
        const string first="Craft.CatalogWood",second="Craft.CatalogFiber",output="Craft.CatalogKit";
        var bench=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Craft bench",Enabled=true},new ForgeTransform2D(240,0,0,1,1)),new SceneBox2D(24,30,IsTrigger:true));
        scene=scene with{Entities=[..scene.Entities,bench]};
        var draft=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var settings=new CraftingSettings(first,3,second,2,output,2,"Kit made","E",null,OutputCapacity:4);
        draft.AttachCrafting(scene,bench,settings);
        var recognized=draft.CraftingEdits(scene).Single();
        if(recognized.Initial!=settings)throw new Exception("Catalogue craft lost exact capacity.");
        void Attempt(int before,bool grant)
        {
            var state=GraphSessionState.FromValues([new(first,7),new(second,5),new(output,before)]);
            var live=draft.Compile().Instantiate(session:state);_=live.Start();_=live.Enter(bench.Id);_=live.KeyChanged("E",true,GraphCompiler.MaxExecutionSteps);
            if(state.Read(first)!=(grant?4:7)||state.Read(second)!=(grant?3:5)||state.Read(output)!=(grant?before+2:before))throw new Exception("Catalogue craft did not enforce capacity atomically.");
        }
        Attempt(2,true);Attempt(3,false);Attempt(-1,false);
        var old=draft.Document;
        if(!draft.ApplyCraftingEdit(scene,recognized,settings with{OutputAmount=3})||draft.CraftingEdits(scene).Single().Initial.OutputCapacity!=4||!old.Nodes.Select(n=>n.Id).SequenceEqual(draft.Document.Nodes.Select(n=>n.Id)))throw new Exception("Craft edit lost linked capacity or IDs.");
        draft.Undo(false);if(!ReferenceEquals(draft.Document,old))throw new Exception("Craft balance edit is not one Undo.");
    }

    /// <summary>A reusable effect is ordinary graph data, with exact cost, nonnegative target and checked addition.</summary>
    private static void VerifyInventorySharedEffect(ForgeSceneManifest scene,SceneGraphSource source)
    {
        const string stat="Stats.Reputation",token="Inventory.Token";
        var consume=new InventorySlotSpec("Token",token,InventoryTestAsset,InventorySlotAction.GrantShared,2,0,stat,15);
        var stash=new InventorySlotSpec("Coin",InventoryTestCoins,InventoryTestAsset,InventorySlotAction.None,0,0);
        var settings=new InventorySlotsSettings("Reputation","I",[consume,stash]);
        if(!settings.IsValid||(settings with{Slots=[consume with{EffectKey=token},stash]}).IsValid||
            (settings with{Slots=[consume with{EffectKey=stash.Key},stash]}).IsValid||
            (consume with{EffectAmount=0}).IsValid)throw new Exception("Invalid aliased item effect accepted.");
        var plan=InventorySlotsPlan.Create(SceneHud.Read(scene),settings);
        var proposed=SceneHud.Write(scene,plan.Hud);
        var draft=InventorySlotsAuthoring.Prepare(proposed,[proposed],source,plan).Draft;
        var compiled=draft.Compile();
        void Run(int initial,int stock,bool grant,int added,CompiledGraph graph)
        {
            var state=GraphSessionState.FromValues([new(token,stock),new(stat,initial)]);
            var live=graph.Instantiate(session:state);_=live.Start();_=live.KeyChanged("I",true,GraphCompiler.MaxExecutionSteps);
            _=live.ClickUi(plan.Slots[0].Selector,GraphCompiler.MaxExecutionSteps);
            _=live.ClickUi(plan.Use,GraphCompiler.MaxExecutionSteps);
            if(state.Read(token)!=(grant?stock-2:stock)||state.Read(stat)!=(grant?initial+added:initial))
                throw new Exception("Shared effect did not atomically update inventory and parameter.");
        }
        Run(10,2,true,15,compiled);Run(int.MaxValue-14,4,false,15,compiled);
        Run(-1,4,false,15,compiled);Run(10,1,false,15,compiled);
        var preview=InventorySlotsPreviewSession.Create(scene,plan,k=>k==stat?10:4,60);
        preview.Toggle();preview.Click(plan.Slots[0].Selector);preview.Click(plan.Use);
        if(preview.ReadQuantity(stat)!=25||preview.ReadQuantity(token)!=2)
            throw new Exception("Detached effect rehearsal ignored actual parameter.");
        var shape=draft.InventorySlotsEdits(proposed).Single();
        if(shape.Slots[0].Initial!=consume||!draft.EditInventorySlots(proposed,shape,[new(2,0,25),new(0,0)]))
            throw new Exception("Effect balance cannot be edited without replacing graph.");
        Run(10,2,true,25,draft.Compile());Run(int.MaxValue-24,4,false,25,draft.Compile());
    }

    /// <summary>Maximum eight actual stacks: ordinary HUD arrangement, compile, preview, recognition and edit in place.</summary>
    private static void VerifyExpandedInventorySlots(ForgeSceneManifest scene,SceneGraphSource source)
    {
        foreach(int count in new[]{8,InventorySlotsSettings.MaximumSlots})
        {
            var slots=Enumerable.Range(0,count).Select(i=>new InventorySlotSpec("Item "+i,"Inventory.Item"+i,
                InventoryTestAsset,InventorySlotAction.Heal,2,10)).ToArray();
            var plan=InventorySlotsPlan.Create(SceneHud.Read(scene),new("Expanded","I",slots));
            var proposed=SceneHud.Write(scene,plan.Hud);
            var draft=InventorySlotsAuthoring.Prepare(proposed,[proposed],source,plan).Draft;
            var original=draft.Document;
            if(plan.Elements.Length!=3*count+3||original.Nodes.Length>GraphCompiler.MaxGraphNodes||
                !source.Document.Events.All(e=>original.Events.Contains(e)))throw new Exception("Expanded inventory quota or continuation.");
            foreach(var (w,h) in new[]{(960d,540d),(1280d,720d),(768d,1024d)})
            {
                var layout=HudLayout.Arrange(plan.Hud,w,h).Where(p=>plan.Elements.Contains(p.Element.Id)).ToArray();
                if(layout.Length!=plan.Elements.Length||layout.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                    throw new Exception("Expanded inventory outside viewport.");
                for(int i=0;i<layout.Length;i++)for(int j=i+1;j<layout.Length;j++)
                    if(Math.Min(layout[i].X+layout[i].Width,layout[j].X+layout[j].Width)-Math.Max(layout[i].X,layout[j].X)>.001&&
                       Math.Min(layout[i].Y+layout[i].Height,layout[j].Y+layout[j].Height)-Math.Max(layout[i].Y,layout[j].Y)>.001)
                        throw new Exception("Expanded inventory overlaps.");
            }
            var preview=InventorySlotsPreviewSession.Create(scene,plan,_=>4,40);
            preview.Toggle();
            if(!preview.IsOpen||!preview.Click(plan.Slots[^1].Selector)||!preview.Click(plan.Use)||
                preview.ReadQuantity(slots[^1].Key)!=2||preview.ReadQuantity(slots[0].Key)!=4||preview.Health!=50)
                throw new Exception("Last inventory slot failed.");
            preview.Click(plan.Close);if(preview.IsOpen||preview.Click(plan.Use))throw new Exception("Expanded inventory close.");
            var edit=draft.InventorySlotsEdits(proposed).Single();
            var values=edit.Slots.Select(s=>new InventorySlotBalance(s.Initial.Cost,s.Initial.Healing)).ToArray();
            values[^1]=new(1,20);
            if(!draft.EditInventorySlots(proposed,edit,values)||!original.Nodes.Select(n=>n.Id).SequenceEqual(draft.Document.Nodes.Select(n=>n.Id))||
                !original.Connections.SequenceEqual(draft.Document.Connections)||draft.InventorySlotsEdits(proposed).Single().Slots[^1].Initial.Healing!=20)
                throw new Exception("Expanded inventory edit lost identities.");
            draft.Undo(false);if(!ReferenceEquals(draft.Document,original))throw new Exception("Expanded inventory edit Undo.");
        }
    }

    /// <summary>Exercise the object-first entry, exact HUD graph commands, one Undo and reusable dialogue snapshots.</summary>
    private async Task VerifyObjectDialogueAsync(DirectoryInfo root)
    {
        const string key="Inventory.Coins",trust="Npc.Trust";
        var project=await _projectService.CreateAsync(root.FullName,"Object dialogue authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(key,3),new(trust,0)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        const string alternate="Inventory.OtherCoins";
        project=await ProjectService.UpdateItemsAsync(project,[new(Guid.NewGuid(),"Gold coins",key,InventoryTestAsset,1,100,"none",0,0),
            new(Guid.NewGuid(),"Gold coins",alternate,InventoryTestAsset,1,100,"none",0,0),
            new(Guid.NewGuid(),"Trust marks",trust,InventoryTestAsset,1,100,"none",0,0)]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1)),new SceneBox2D(20,20));
        var player=Entity("Player",0);var npc=Entity("NPC",200);
        var lantern=SceneBreakable2D.Write(ForgeSceneSprite2D.Write(Entity("Lantern",-800),InventoryTestAsset),new SceneBreakable2D(10));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,npc,lantern]});
        var counter=new HudText{Id=Guid.NewGuid(),Text="Coins: ",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=12,
            Width=200,Height=30,FontSize=18,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneHud.Write(scene,SceneHud.Read(scene) with{Texts=[counter]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var original=MessageGraph("Prior logic");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,original,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var dialogue=new DialoguePlan{Condition=trust,Comparison="ge",Required=0,Pages=[new(){Speaker="NPC",Line="Which route?",Answers=[new(){Text="Help",Next=2,Requirement=new(){Key=trust,Operation="ge",Value=2},Actions=[new(){Key=key,Operation="add",Amount=4}]},new(){Text="Leave",Next=0}]},new(){Line="Thank you",Answers=[new(){Text="Finish",Next=0}]}]};
        var zone=ObjectDialogueAuthoring.ZoneScene(scene,npc.Id,source.Document,32,32);
        if(SceneTriggerZone2D.Read(scene.Entities.Single(e=>e.Id==npc.Id)) is not null||SceneTriggerZone2D.Read(zone.Entities.Single(e=>e.Id==npc.Id)) is null||SceneBox2D.Read(npc)!=SceneBox2D.Read(zone.Entities.Single(e=>e.Id==npc.Id)))
            throw new Exception("Object dialogue zone changed the solid collider or original scene.");
        foreach(bool clickToStart in new[]{true,false})
        {
            var plan=ObjectDialogueAuthoring.Create(zone,npc.Id,dialogue,clickToStart);
            var prepared=ObjectDialogueAuthoring.Prepare(plan,[plan.Scene],source);var authored=prepared.Draft.Document;
            if(!original.Events.All(e=>authored.Events.Contains(e))||!SceneGraphDraft.ObjectRuleOwners(authored).Values.Contains(npc.Id)||SceneHud.Read(plan.Scene).Buttons.Any(b=>!b.HiddenAtStart))throw new Exception("Object dialogue lost source or exact ownership.");
            ObjectDialogueAuthoring.RequireActions(authored,plan);prepared.Draft.Undo(false);bool rejected=false;
            try{ObjectDialogueAuthoring.RequireActions(prepared.Draft.Document,plan);}catch(InvalidOperationException){rejected=true;}
            if(!rejected||!ReferenceEquals(prepared.Baseline,prepared.Draft.Document))throw new Exception("Object dialogue Undo or save guard failed.");
            prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Object dialogue redo changed IDs.");
            var state=GraphSessionState.FromValues([new(key,3),new(trust,0)]);var live=prepared.Draft.Compile().Instantiate(session:state);_=live.Start();
            bool Shows(GraphDispatchResult result,string line)=>result.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==plan.Caption&&c.HudText==line);
            GraphDispatchResult Click(Guid id)=>live.ClickUi(id,GraphCompiler.MaxNodes);
            _=Click(plan.Replies[0]);if(state.Read(key)!=3)throw new Exception("An outside dialogue reply changed stock.");
            var enter=live.Enter(npc.Id);var opening=plan.Prompt is Guid prompt?Click(prompt):enter;
            if(!Shows(opening,"NPC · Which route?")||!Shows(Click(plan.Replies[0]),DialogueGateText.Failure("NPC · Which route?",dialogue.Pages[0].Answers[0].Requirement!.Caption))||state.Read(key)!=3||!state.TryWrite(trust,2)||!Shows(Click(plan.Replies[0]),"Thank you")||state.Read(key)!=7)throw new Exception("Object dialogue did not follow exact branch and effect.");
            _=Click(plan.Replies[1]);if(state.Read(key)!=7)throw new Exception("Hidden reply was accepted.");
            _=live.Exit(npc.Id);_=Click(plan.Replies[0]);if(state.Read(key)!=7)throw new Exception("Exit failed to reset dialogue.");
            _=live.Enter(npc.Id);if(plan.Prompt is Guid p)_=Click(p);_=Click(plan.Replies[1]);if(state.Read(key)!=7)throw new Exception("Second branch changed stock.");
            var recognized=ObjectDialogueEdit.Recognize(plan.Scene,authored,npc.Id)??throw new Exception("Generated dialogue was not recognized for editing.");
            if(recognized.Initial.Comparison!="ge"||recognized.Initial.Pages[0].Answers[0].Text!="Help"||recognized.Initial.Pages[0].Answers[0].Requirement is not {Operation:"ge",Value:2}||recognized.Initial.Pages[0].Speaker!="NPC"||recognized.Initial.Pages[0].Answers[0].Next!=2||recognized.Initial.Pages[0].Answers[0].Actions[0].Amount!=4)
                throw new Exception("Dialogue reconstruction lost the exact text, branch or effect.");
            var changed=ProjectDialogueLibrary.Copy(recognized.Initial);changed.Pages[0].Line="Revised line";changed.Pages[0].Answers[0].Actions[0].Amount=6;changed.Pages[0].Answers[0].Requirement!.Value=3;changed.Comparison="le";changed.Required=3;
            changed.Pages[0].Answers[1].Next=2;
            prepared.Draft.UpdateObjectDialogue(plan.Scene,recognized,changed);var revised=prepared.Draft.Document;
            if(!revised.Nodes.Select(n=>n.Id).SequenceEqual(authored.Nodes.Select(n=>n.Id))||
                !revised.Connections.Select(e=>e.Id).SequenceEqual(authored.Connections.Select(e=>e.Id))||
                ObjectDialogueEdit.Recognize(plan.Scene,revised,npc.Id)?.Initial.Pages[0].Answers[1].Next!=2)
                throw new Exception("Dialogue edit changed graph identities or did not preserve the new branch.");
            var editedState=GraphSessionState.FromValues([new(key,3),new(trust,0)]);var edited=prepared.Draft.Compile().Instantiate(session:editedState);_=edited.Start();
            var revisedEnter=edited.Enter(npc.Id);var revisedOpen=plan.Prompt is Guid startPrompt?edited.ClickUi(startPrompt,GraphCompiler.MaxNodes):revisedEnter;
            if(!Shows(revisedOpen,"NPC · Revised line")||!Shows(edited.ClickUi(plan.Replies[0],GraphCompiler.MaxNodes),DialogueGateText.Failure("NPC · Revised line",changed.Pages[0].Answers[0].Requirement!.Caption))||editedState.Read(key)!=3||!editedState.TryWrite(trust,3)||!Shows(edited.ClickUi(plan.Replies[0],GraphCompiler.MaxNodes),"Thank you")||editedState.Read(key)!=9)
                throw new Exception("Edited dialogue did not execute its new text and effect.");
            prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Dialogue edit was not one Undo.");
            var unsafeGraph=authored with{Connections=authored.Connections.Where(e=>e.Id!=recognized.Rows[0].Answers[0].DestinationEdge).ToArray()};
            if(ObjectDialogueEdit.Recognize(plan.Scene,unsafeGraph,npc.Id) is not null)throw new Exception("Manually changed dialogue was misrecognized.");
        }
        // The second reply grants trust so the real preview can demonstrate both denial and success without injecting runtime values.
        var playableDialogue=ProjectDialogueLibrary.Copy(dialogue);
        playableDialogue.Pages[0].Answers[1].Actions.Add(new(){Key=trust,Operation="add",Amount=2});
        var item=await ProjectDialogueLibrary.SaveNewAsync(project,"NPC conversation",playableDialogue);
        var listing=await ProjectDialogueLibrary.ReadCatalogAsync(project);if(listing.Entries.Single().Id!=item.Id)throw new Exception("Saved dialogue not discoverable.");
        var copy=await ProjectDialogueLibrary.ReadSelectedAsync(project,item);if(copy.Plan.Comparison!="ge"||copy.Plan.Pages[0].Answers[0].Requirement?.Key!=trust)throw new Exception("Dialogue library lost requirements.");copy.Plan.Pages[0].Line="Detached";
        if((await ProjectDialogueLibrary.ReadSelectedAsync(project,item)).Plan.Pages[0].Line!="Which route?")throw new Exception("Dialogue source was not detached.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(npc.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void ClickButton(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        async Task<ContextMenu> OpenDialogueLogicMenu()
        {
            ClickButton(InspectorLogicAdd);
            await Until(()=>InspectorLogicAdd.ContextMenu is {IsOpen:true},"Selected NPC logic menu did not open.");
            return InspectorLogicAdd.ContextMenu!;
        }
        var creationMenu=await OpenDialogueLogicMenu();
        var menu=creationMenu.Items.OfType<MenuItem>().Single(m=>m.Name=="InspectorLogicDialogue");
        if(menu.Items.OfType<MenuItem>().Select(m=>m.Name).ToHashSet().SetEquals(new[]{"InspectorDialogueClick","InspectorDialogueEnter"})==false||
            creationMenu.Items.OfType<MenuItem>().Any(m=>m.Name=="InspectorDialogueEdit"))
            throw new Exception("New dialogue must retain its two explicit start choices.");
        var start=menu.Items.OfType<MenuItem>().Single(m=>m.Name=="InspectorDialogueClick");
        creationMenu.Close();start.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Object dialogue entry did not open the board.");
        var board=OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible);
        ClickButton(Pick<Button>(board,"DialogueLibraryOpen"));
        await Until(()=>board.OwnedWindows.Any(w=>w.IsVisible),"Project dialogue picker did not open.");
        var picker=board.OwnedWindows.Single(w=>w.IsVisible);
        Pick<ListBox>(picker,"DialogueLibraryList").SelectedIndex=0;ClickButton(Pick<Button>(picker,"DialogueLibraryOpenApply"));
        await Until(()=>!picker.IsVisible&&board.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text=="Which route?"),"Saved dialogue was not loaded into board.");
        // The library rebuild replaces the toolbar and cards; allow the layout/render pass before capturing.
        board.UpdateLayout();await Task.Delay(130);board.UpdateLayout();
        if(Pick<Button>(board,"DialogueBoardApply").Bounds.Width<1||
            !board.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Text=="Which route?"&&t.Bounds.Width>0&&t.Bounds.Height>0)||
            !board.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Polyline>().Any())
            throw new Exception("Dialogue board did not arrange the loaded cards and links.");
        if(Pick<ComboBox>(board,"DialogueReplyRequirementOperation0_0").SelectedIndex!=2)throw new Exception("Loaded reply condition missing.");
        var conditionPicker=Pick<ComboBox>(board,"DialogueReplyRequirementKey0_0");
        var consequencePicker=Pick<ComboBox>(board,"DialogueReplyEffectKey0_0_0");
        object Choice(ComboBox box,string title)=>box.Items.Cast<object>().Single(o=>o.ToString()==title);
        if(conditionPicker.SelectedItem?.ToString()!="Trust marks"||consequencePicker.SelectedItem?.ToString()!="Gold coins · "+key||
            Pick<ComboBox>(board,"DialogueStartCondition").SelectedItem?.ToString()!="Trust marks")
            throw new Exception("Loaded dialogue exposed technical keys instead of exact known captions.");
        conditionPicker.SelectedItem=conditionPicker.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Lantern",StringComparison.Ordinal));
        if(!Equals(ToolTip.GetTip(conditionPicker),conditionPicker.SelectedItem+"\n"+SceneBreakable2D.DamageKey(lantern.Id)))
            throw new Exception("Known object caption lost its exact data reference.");
        conditionPicker.SelectedItem=Choice(conditionPicker,"Trust marks");
        consequencePicker.SelectedItem=Choice(consequencePicker,"Gold coins · "+alternate);
        consequencePicker.SelectedItem=Choice(consequencePicker,"Gold coins · "+key);
        ClickButton(Pick<Button>(board,"DialogueBoardPreviewOpen"));
        await Until(()=>board.OwnedWindows.Any(w=>w.Name=="DialogueBoardPreview"&&w.IsVisible),"Named-data dialogue preview did not open.");
        var trial=board.OwnedWindows.Single(w=>w.Name=="DialogueBoardPreview"&&w.IsVisible);
        if(Pick<TextBlock>(trial,"DialoguePreviewOutcome0").Text?.Contains("Gold coins",StringComparison.Ordinal)!=true||
            !trial.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains("Trust marks",StringComparison.Ordinal)==true))
            throw new Exception("Rehearsal no longer describes the same named condition and consequence.");
        trial.Close();await Until(()=>!trial.IsVisible,"Dialogue preview did not close.");
        CaptureTestWindow(board,"object-dialogue-authoring");
        ClickButton(Pick<Button>(board,"DialogueBoardApply"));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Object dialogue graph draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)throw new Exception("Board applied to disk before explicit save.");
        ClickButton(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Object dialogue Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var graphAsset=await ProjectService.LoadSceneGraphAsync(project,reopened);
        if(graphAsset is null||SceneTriggerZone2D.Read(reopened.Entities.Single(e=>e.Id==npc.Id)) is null||SceneHud.Read(reopened).Buttons.Length!=3||!_history.CanUndo)throw new Exception("Object dialogue scene or graph did not persist.");
        // Follow the same authored NPC into F5, make real HUD choices, then return to the same selection.
        var authoredShape=ObjectDialogueEdit.Recognize(reopened,graphAsset.Document,npc.Id)
            ??throw new Exception("Saved dialogue could not be recognized for preview.");
        Guid promptId=SceneHud.Read(reopened).Buttons.Single(b=>b.FocusPolicy==HudFocusPolicy.HideWhileModal).Id;
        if(_selectedEntityId!=npc.Id)throw new Exception("Saving dialogue lost its NPC selection.");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var preview=_runtimePreview??throw new Exception("Dialogue F5 did not open the preview.");
            var world=_runtimeService??throw new Exception("Dialogue F5 did not start native runtime.");
            Button? Hud(Guid id)=>preview.GetVisualDescendants().OfType<Button>().SingleOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
            string? Label(Guid id)=>preview.GetVisualDescendants().OfType<Border>().SingleOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible)?.Child is TextBlock t?t.Text:null;
            Button Reply(string label)=>preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid&&b.IsVisible&&b.Content?.ToString()==label);
            void Step()=>OnStepRuntimeClick(this,new RoutedEventArgs());
            void Tap(Button button){ClickButton(button);Step();}
            preview.Activate();await Task.Delay(100);preview.UpdateLayout();
            if(Hud(promptId) is not null||Label(counter.Id)!="Coins: 3")throw new Exception("Dialogue starts outside its zone or with incorrect HUD value.");
            preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
            for(int i=0;i<240&&Hud(promptId) is null;i++)Step();
            preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
            Tap(Hud(promptId)??throw new Exception("Moving into the NPC zone did not show the actual interaction."));
            if(Label(authoredShape.Caption)!="NPC · Which route?")throw new Exception("F5 did not display the authored first page.");
            var help=DialogueGateText.Label(playableDialogue.Pages[0].Answers[0]);
            Tap(Reply(help));
            if(Label(authoredShape.Caption)!=DialogueGateText.Failure("NPC · Which route?",playableDialogue.Pages[0].Answers[0].Requirement!.Caption)||
                Label(counter.Id)!="Coins: 3")throw new Exception("F5 denied reply changed the actual bound counter.");
            Tap(Reply("Leave"));Tap(Hud(promptId)??throw new Exception("F5 did not restore the interaction after a reply."));
            Tap(Reply(help));
            if(Label(authoredShape.Caption)!="Thank you"||Label(counter.Id)!="Coins: 7"||world.SessionState.Read(key)!=7)
                throw new Exception("F5 successful reply did not display the next page and committed HUD value.");
            preview.UpdateLayout();await Task.Delay(130);CaptureTestWindow(preview,"object-dialogue-playback");
        }
        finally{StopRuntime();}
        // No RefreshHierarchy here: leaving gameplay must return to the already-selected authoring context.
        if(_selectedEntityId!=npc.Id||_currentScene?.SceneId!=reopened.SceneId)
            throw new Exception("Stopping F5 lost the authored NPC or scene.");
        var existingScene=_currentScene!;var existingSource=await ProjectService.ReadSceneGraphSourceAsync(project,existingScene)??throw new Exception("Saved dialogue source missing.");
        var editMenu=await OpenDialogueLogicMenu();
        if(editMenu.Items.OfType<MenuItem>().Any(m=>m.Name=="InspectorLogicDialogue"))
            throw new Exception("Existing dialogue still requires opening a single-command submenu.");
        var editAction=editMenu.Items.OfType<MenuItem>().Single(m=>m.Name=="InspectorDialogueEdit");
        editMenu.Close();editAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Existing dialogue board did not open.");
        var editBoard=OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible);
        if(Pick<TextBox>(editBoard,"DialogueLine0").Text!="Which route?")throw new Exception("Existing board did not load authored text.");
        Pick<TextBox>(editBoard,"DialogueLine0").Text="Changed in editor";
        var editedConsequence=Pick<ComboBox>(editBoard,"DialogueReplyEffectKey0_0_0");
        editedConsequence.SelectedItem=Choice(editedConsequence,"Gold coins · "+alternate);
        editBoard.UpdateLayout();await Task.Delay(130);CaptureTestWindow(editBoard,"object-dialogue-editing");
        ClickButton(Pick<Button>(editBoard,"DialogueBoardApply"));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Edited dialogue graph draft missing.");
        var editGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,existingScene))?.Digest!=existingSource.Digest)
            throw new Exception("Dialogue edited disk before graph save.");
        ClickButton(Pick<Button>(editGraph,"GraphSaveButton"));
        await Until(()=>!editGraph.IsVisible&&!_confirming,"Edited dialogue Save failed.");
        var finalScene=await _projectService.LoadMainSceneAsync(project);var finalSource=await ProjectService.ReadSceneGraphSourceAsync(project,finalScene);
        var finalDialogue=ObjectDialogueEdit.Recognize(finalScene,finalSource?.Document,npc.Id)?.Initial;
        if(finalDialogue is null||finalDialogue.Pages[0].Line!="Changed in editor"||finalDialogue.Pages[0].Answers[0].Actions[0].Key!=alternate||
            !SceneHud.Read(finalScene).Buttons.Select(b=>b.Id).SequenceEqual(SceneHud.Read(reopened).Buttons.Select(b=>b.Id))||
            !finalSource!.Document.Nodes.Select(n=>n.Id).SequenceEqual(existingSource.Document.Nodes.Select(n=>n.Id)))
            throw new Exception("Edited dialogue was not restored with original identities.");
        if(_selectedEntityId!=npc.Id)throw new Exception("Saving the edited dialogue lost its authoring context.");
        var reopenMenu=await OpenDialogueLogicMenu();
        var reopenAction=reopenMenu.Items.OfType<MenuItem>().Single(m=>m.Name=="InspectorDialogueEdit");
        reopenMenu.Close();reopenAction.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<DialogueBoardWindow>().Any(w=>w.IsVisible),"Returning to the saved dialogue did not reopen its board.");
        var restoredBoard=OwnedWindows.OfType<DialogueBoardWindow>().Single(w=>w.IsVisible);
        if(Pick<TextBox>(restoredBoard,"DialogueLine0").Text!="Changed in editor"||
            Pick<ComboBox>(restoredBoard,"DialogueReplyEffectKey0_0_0").SelectedItem?.ToString()!="Gold coins · "+alternate)
            throw new Exception("Reopened dialogue board did not restore the edited text and exact named consequence.");
        restoredBoard.Close();await Until(()=>!restoredBoard.IsVisible&&!_confirming,"Reopened dialogue did not close.");
    }

    /// <summary>Open the real authoring wizard, verify explicit scene+graph save, then use the authored slots in the actual native world.</summary>
    private async Task VerifyInventorySlotsAsync(DirectoryInfo root)
    {
        await VerifyObjectDialogueAsync(root);
        await VerifyShopAsync(root);
        await VerifyLootAsync(root);
        await VerifyGearAsync(root);
        await VerifyProjectQuestAsync(root);
        await VerifyDayCycleAsync(root);
        await VerifyWeatherAsync(root);
        VerifyInventorySlotsCoreForSmoke();
        var project=await _projectService.CreateAsync(root.FullName,"Item slots inventory");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(InventoryTestMedkits,2),new(InventoryTestCoins,1),new("Stats.Reputation",10)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var scene=InventoryFixture(await _projectService.LoadMainSceneAsync(project));
        await _projectService.SaveSceneAsync(project,scene);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,MessageGraph("Existing logic"),null);
        await ShowProjectAsync(project);scene=_currentScene!;
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string originalDigest=source.Digest;
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        // Through the actual project command, define the two item cards once, with the original legacy keys.
        OnProjectItemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<ProjectItemsWindow>().Any(w=>w.IsVisible),"Item library missing.");
        var library=OwnedWindows.OfType<ProjectItemsWindow>().Single(w=>w.IsVisible);
        byte[] manifestBefore=File.ReadAllBytes(project.ProjectFilePath);
        void FillItem(string name,string? quantity,int useMode,int units,int heal,int pickup,string? effect=null,int effectAmount=0,bool apply=true)
        {
            var key=Pick<ComboBox>(library,"ItemLibraryKeyChoice");
            if(quantity is not null)key.SelectedItem=key.Items.OfType<ProjectItemsWindow.KeyChoice>().Single(o=>o.Value==quantity);
            Pick<TextBox>(library,"ItemLibraryName").Text=name;
            Pick<ComboBox>(library,"ItemLibraryIcon").SelectedIndex=0;
            Pick<TextBox>(library,"ItemLibraryPickup").Text=pickup.ToString();
            Pick<TextBox>(library,"ItemLibraryCapacity").Text="10";
            Pick<ComboBox>(library,"ItemLibraryUse").SelectedIndex=useMode;
            Pick<TextBox>(library,"ItemLibraryCost").Text=units.ToString();
            Pick<TextBox>(library,"ItemLibraryHealing").Text=heal.ToString();
            if(effect is not null)
            {
                var targets=Pick<ComboBox>(library,"ItemLibraryEffectKey");
                targets.SelectedItem=targets.Items.OfType<ProjectItemsWindow.KeyChoice>().Single(x=>x.Value==effect);
                Pick<TextBox>(library,"ItemLibraryEffectAmount").Text=effectAmount.ToString();
            }
            var set=Pick<Button>(library,"ItemLibrarySet");if(!set.IsEnabled)throw new Exception("Valid item was rejected.");
            if(apply)Click(set);
        }
        FillItem("Medkit",InventoryTestMedkits,2,2,25,2);
        Click(Pick<Button>(library,"ItemLibraryNew"));
        FillItem("Coin",InventoryTestCoins,1,1,0,1);
        Click(Pick<Button>(library,"ItemLibraryNew"));
        FillItem("Gem",null,0,0,0,1);
        var libraryList=Pick<ListBox>(library,"ItemLibraryList");
        Pick<ComboBox>(library,"ItemLibraryUseFilter").SelectedIndex=3;
        Pick<ComboBox>(library,"ItemLibraryCapacityFilter").SelectedIndex=1;
        var selectedMedkit=libraryList.Items.OfType<ForgeItemDefinition>().Single();
        libraryList.SelectedItem=selectedMedkit;
        Click(Pick<Button>(library,"ItemLibraryDuplicate"));
        if(libraryList.SelectedItem is not ForgeItemDefinition copy||copy.Id==selectedMedkit.Id||
            copy.QuantityKey!=ProjectItems.NewKey(copy.Id)||(copy with{Id=selectedMedkit.Id,QuantityKey=selectedMedkit.QuantityKey,Name=selectedMedkit.Name})!=selectedMedkit||
            libraryList.Items.OfType<ForgeItemDefinition>().Count()!=4)
            throw new Exception("Item duplicate did not preserve settings with fresh independent identity.");
        Pick<TextBox>(library,"ItemLibrarySearch").Text=copy.Id.ToString("D");
        if(libraryList.Items.OfType<ForgeItemDefinition>().Single().Id!=copy.Id)throw new Exception("Exact UUID search failed.");
        Pick<TextBox>(library,"ItemLibrarySearch").Text="No matching card";
        if(libraryList.Items.OfType<ForgeItemDefinition>().Any()||
            Pick<TextBox>(library,"ItemLibraryName").Text!=copy.Name||
            Pick<Button>(library,"ItemLibraryRemove").IsEnabled)
            throw new Exception("Temporary filter silently replaced or allowed deletion of the selected hidden card.");
        Pick<TextBox>(library,"ItemLibrarySearch").Text="";
        if(libraryList.SelectedItem is not ForgeItemDefinition restoredCard||restoredCard.Id!=copy.Id)
            throw new Exception("Clearing an item filter did not restore the exact selected card.");
        Click(Pick<Button>(library,"ItemLibraryNew"));
        // Starting by changing a quantity, before entering a name, must not be a silent discard.
        var newPickup=Pick<TextBox>(library,"ItemLibraryPickup");newPickup.Text="3";
        if(Pick<Button>(library,"ItemLibrarySave").IsEnabled||Pick<TextBox>(library,"ItemLibrarySearch").IsEnabled||
            Pick<ListBox>(library,"ItemLibraryList").IsEnabled||!Pick<Button>(library,"ItemLibraryDiscardCard").IsEnabled)
            throw new Exception("Incomplete new card could be discarded by navigation or Save.");
        Click(Pick<Button>(library,"ItemLibraryDiscardCard"));
        if(newPickup.Text!="1"||!Pick<Button>(library,"ItemLibrarySave").IsEnabled)
            throw new Exception("Discarding an incomplete card did not restore the untouched form.");
        // One explicit Save suffices when the current card is valid; do not make the user apply it first.
        FillItem("Influence",null,3,1,0,1,"Stats.Reputation",15,apply:false);
        if(!Pick<Button>(library,"ItemLibrarySave").IsEnabled||Pick<TextBox>(library,"ItemLibrarySearch").IsEnabled)
            throw new Exception("A valid current card required a redundant Apply or permitted losing its draft.");
        if(!manifestBefore.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))throw new Exception("Item form persisted before explicit save.");
        library.UpdateLayout();await Task.Delay(130);library.UpdateLayout();CaptureTestWindow(library,"project-item-library");
        Click(Pick<Button>(library,"ItemLibrarySave"));
        await Until(()=>!library.IsVisible&&!_switching,"Item library save did not finish.");
        project=_currentProject??throw new Exception("Item library lost project.");
        var reopenedItems=await _projectService.OpenAsync(project.ProjectFilePath);
        var definitions=ProjectItems.List(reopenedItems);
        var medkit=definitions.Single(i=>i.QuantityKey==InventoryTestMedkits);var coin=definitions.Single(i=>i.QuantityKey==InventoryTestCoins);
        var gem=definitions.Single(i=>i.Name=="Gem");var influence=definitions.Single(i=>i.Name=="Influence");var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,source.Document,[scene]);
        if(medkit.Slot()!=InventoryFixtureSettings().Slots[0]||coin.Slot()!=InventoryFixtureSettings().Slots[1]||
            medkit.Pickup().Amount!=2||gem.QuantityKey!=ProjectItems.NewKey(gem.Id)||
            !report.Rows.Any(row=>row.Key==gem.QuantityKey&&row.ItemName=="Gem"&&row.InitialValue is null)||
            !definitions.Contains(copy)||!report.Rows.Any(row=>row.Key==copy.QuantityKey&&row.InitialValue is null)||
            influence.UseMode!="grant_shared"||influence.EffectKey!="Stats.Reputation"||influence.EffectAmount!=15||
            reopenedItems.SessionDefaults is not {Length:3}||!ReferenceEquals(scene,_currentScene))
            throw new Exception("Item library lost the user-authored key, effect, generated key or scene.");
        bool immutable=false;byte[] publishedManifest=File.ReadAllBytes(project.ProjectFilePath);
        try{await ProjectService.UpdateItemsAsync(reopenedItems,definitions.Select(i=>i.Id==gem.Id?i with{QuantityKey="Item.Replaced"}:i).ToArray());}
        catch(InvalidDataException){immutable=true;}
        if(!immutable||!publishedManifest.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))throw new Exception("Item key rewrite was not rejected.");
        // Linked reusable action survives manifest reopening and the same ordinary HUD compilation.
        var effectSettings=new InventorySlotsSettings("Effect","I",[influence.Slot(),medkit.Slot()]);
        if(!effectSettings.SourcesAvailable(scene,source.Document,report,new HashSet<string>{InventoryTestAsset}))
            throw new Exception("Linked shared effect no longer resolves its actual target.");
        var effectPlan=InventorySlotsPlan.Create(SceneHud.Read(scene),effectSettings);
        var effectPreview=InventorySlotsPreviewSession.Create(scene,effectPlan,k=>k=="Stats.Reputation"?10:2,40);
        effectPreview.Toggle();effectPreview.Click(effectPlan.Slots[0].Selector);effectPreview.Click(effectPlan.Use);
        if(effectPreview.ReadQuantity("Stats.Reputation")!=25||effectPreview.ReadQuantity(influence.QuantityKey)!=1)
            throw new Exception("Saved reusable item did not apply exact effect.");
        var craftPicker=new TriggerScriptPickerWindow(canQuest:true,questKeys:["E"],initialRecipe:16,lockRecipe:true,projectItems:definitions);
        var craftTask=craftPicker.ShowDialog<TriggerScriptSelection?>(this);
        await Until(()=>craftPicker.IsVisible,"Catalogue craft picker missing.");
        void ChooseCraft(string suffix,ForgeItemDefinition item)
        {
            var combo=Pick<ComboBox>(craftPicker,"TriggerCraft"+suffix+"Item");
            combo.SelectedItem=combo.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==item.Id);
            var keyInput=Pick<TextBox>(craftPicker,"TriggerCraft"+suffix+"Key");
            if(!keyInput.IsReadOnly||keyInput.Text!=item.QuantityKey)throw new Exception("Catalogue craft key was not exact.");
        }
        ChooseCraft("First",medkit);ChooseCraft("Second",coin);ChooseCraft("Output",gem);
        var craftOutput=Pick<TextBox>(craftPicker,"TriggerCraftOutputAmount");var craftApply=Pick<Button>(craftPicker,"TriggerScriptApply");
        craftOutput.Text=(gem.Capacity!.Value+1).ToString();await Until(()=>!craftApply.IsEnabled,"Catalogue craft accepted excess capacity.");
        craftOutput.Text="2";await Until(()=>craftApply.IsEnabled,"Valid catalogue craft unavailable.");
        var outputPicker=Pick<ComboBox>(craftPicker,"TriggerCraftOutputItem");outputPicker.SelectedItem=outputPicker.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item is null);
        if(Pick<TextBox>(craftPicker,"TriggerCraftOutputKey").IsReadOnly)throw new Exception("Manual craft key remains locked.");
        ChooseCraft("Output",gem);craftPicker.UpdateLayout();await Task.Delay(130);craftPicker.UpdateLayout();CaptureTestWindow(craftPicker,"crafting-item-library");
        Click(craftApply);await Until(()=>craftTask.IsCompleted,"Craft picker did not finish.");
        if((await craftTask)?.Crafting is not {} craftSettings||craftSettings.FirstKey!=medkit.QuantityKey||craftSettings.SecondKey!=coin.QuantityKey||craftSettings.OutputKey!=gem.QuantityKey||craftSettings.OutputCapacity!=gem.Capacity||craftSettings.OutputAmount!=2)throw new Exception("Craft picker lost exact linked settings.");
        var storageOwner=Guid.NewGuid();
        var storagePicker=new TriggerScriptPickerWindow(canQuest:true,questKeys:["E","Q"],initialRecipe:17,lockRecipe:true,projectItems:definitions,storageOwner:storageOwner);
        var storageTask=storagePicker.ShowDialog<TriggerScriptSelection?>(this);
        await Until(()=>storagePicker.IsVisible,"Catalogue storage picker missing.");
        var storageChoice=Pick<ComboBox>(storagePicker,"TriggerStorageItem");
        var carryKey=Pick<TextBox>(storagePicker,"TriggerStorageCarry");var carryCap=Pick<TextBox>(storagePicker,"TriggerStorageCarryCap");
        var storedKey=Pick<TextBox>(storagePicker,"TriggerStorageStored");var storageAmount=Pick<TextBox>(storagePicker,"TriggerStorageAmount");
        var storageApply=Pick<Button>(storagePicker,"TriggerScriptApply");
        var manualKey=carryKey.Text;var manualCap=carryCap.Text;var manualStored=storedKey.Text;
        var medkitChoice=storageChoice.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==medkit.Id);
        storageChoice.SelectedItem=medkitChoice;
        if(!carryKey.IsReadOnly||!carryCap.IsReadOnly||carryKey.Text!=medkit.QuantityKey||carryCap.Text!=medkit.Capacity!.Value.ToString()||
            storedKey.Text!="Storage."+storageOwner.ToString("N"))throw new Exception("Storage item binding is not exact.");
        storageAmount.Text=(medkit.Capacity.Value+1).ToString();await Until(()=>!storageApply.IsEnabled,"Storage allowed excess item capacity.");
        storageAmount.Text="1";await Until(()=>storageApply.IsEnabled,"Valid item storage unavailable.");
        storageChoice.SelectedItem=storageChoice.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item is null);
        if(carryKey.IsReadOnly||carryCap.IsReadOnly||carryKey.Text!=manualKey||carryCap.Text!=manualCap||storedKey.Text!=manualStored)
            throw new Exception("Storage manual fields were not restored.");
        storageChoice.SelectedItem=medkitChoice;
        storagePicker.UpdateLayout();await Task.Delay(130);storagePicker.UpdateLayout();CaptureTestWindow(storagePicker,"storage-item-library");
        Click(storageApply);await Until(()=>storageTask.IsCompleted,"Storage picker did not finish.");
        if((await storageTask)?.StorageTransfer is not {} storageSettings||storageSettings.CarryKey!=medkit.QuantityKey||
            storageSettings.CarryCapacity!=medkit.Capacity||storageSettings.StoredKey!="Storage."+storageOwner.ToString("N")||
            !storageSettings.CatalogCapacityAllowed(definitions)||(storageSettings with{CarryCapacity=null}).CatalogCapacityAllowed(definitions))
            throw new Exception("Storage settings lost exact item capacity.");
        // A selected library item feeds the existing pickup recipe and the exact same HUD/consumption graph.
        var picker=new TriggerScriptPickerWindow(canCollect:true,initialRecipe:4,projectItems:definitions);
        var openPicker=picker.ShowDialog<TriggerScriptSelection?>(this);
        await Until(()=>picker.IsVisible,"Item pickup picker missing.");
        var itemChoice=Pick<ComboBox>(picker,"TriggerCollectibleItem");
        itemChoice.SelectedItem=itemChoice.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==medkit.Id);
        if(!Pick<TextBox>(picker,"TriggerCollectibleCounter").IsReadOnly)throw new Exception("Linked pickup key was editable.");
        Click(Pick<Button>(picker,"TriggerScriptApply"));await Until(()=>openPicker.IsCompleted,"Linked pickup did not finish.");
        var pickup=(await openPicker)?.Collectible??throw new Exception("Linked pickup missing.");
        if(pickup!=medkit.Pickup())throw new Exception("Pickup did not use the exact item definition.");
        var pickupEntity=SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {Id=Guid.NewGuid(),Name="Medkit pickup"},new ForgeTransform2D(240,0,0,1,1)),InventoryTestAsset),new SceneBox2D(6,20,IsTrigger:true));
        var testScene=scene with{Entities=[..scene.Entities,pickupEntity]};
        var itemPlan=InventorySlotsPlan.Create(SceneHud.Read(testScene),new("Items","I",[medkit.Slot(),coin.Slot()]));
        testScene=SceneHud.Write(testScene,itemPlan.Hud);
        var itemGraph=InventorySlotsAuthoring.Prepare(testScene,[testScene],null,itemPlan).Draft;
        itemGraph.AttachPersistentCollectible(pickupEntity,pickup);
        var shared=GraphSessionState.FromValues([new(InventoryTestMedkits,0),new(InventoryTestCoins,0)]);
        var linkedRuntime=itemGraph.Compile().Instantiate(session:shared);
        _=linkedRuntime.Start(new(40,0,0));_=linkedRuntime.Enter(pickupEntity.Id);_=linkedRuntime.Enter(pickupEntity.Id);
        if(shared.Read(medkit.QuantityKey)!=2)throw new Exception("Pickup did not add to the linked quantity exactly once.");
        _=linkedRuntime.KeyChanged("I",true,GraphCompiler.MaxNodes);_=linkedRuntime.ClickUi(itemPlan.Slots[0].Selector,GraphCompiler.MaxNodes,new(40,0,0));
        var useLinked=linkedRuntime.ClickUi(itemPlan.Use,GraphCompiler.MaxNodes,new(40,0,0));
        if(shared.Read(medkit.QuantityKey)!=0||!useLinked.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeHealth&&c.Value==25))
            throw new Exception("Linked item HUD/consumption did not spend the same pickup quantity.");
        async Task<InventorySlotsWindow> Open()
        {
            await Until(CanOpenInventorySlots,"Inventory command unavailable.");
            OnInventorySlotsClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<InventorySlotsWindow>().Any(w=>w.IsVisible),"Inventory modal missing.");
            return OwnedWindows.OfType<InventorySlotsWindow>().Single(w=>w.IsVisible);
        }
        var modal=await Open();
        Pick<ComboBox>(modal,"InventorySlotsToggle").SelectedItem="I";
        for(int i=0;i<2;i++)
        {
            var linked=Pick<ComboBox>(modal,"InventorySlotItem"+i);
            linked.SelectedItem=linked.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==(i==0?influence:coin).Id);
        }
        await Until(()=>Pick<Button>(modal,"InventorySlotsPreviewRun").IsEnabled,"Reusable effect wizard unavailable.");
        Pick<ComboBox>(modal,"InventorySlotsPreviewStock").SelectedIndex=1;
        Click(Pick<Button>(modal,"InventorySlotsPreviewRun"));
        var effectCanvas=Pick<HudPreviewCanvas>(modal,"InventorySlotsPreviewCanvas");
        await Until(()=>effectCanvas.Children.OfType<Button>().Any(b=>b.Content?.ToString()=="Influence"&&b.IsVisible),"Effect preview buttons unavailable.");
        Click(effectCanvas.Children.OfType<Button>().Single(b=>b.Content?.ToString()=="Influence"));
        Click(effectCanvas.Children.OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("InventorySlotUse")));
        await Until(()=>Pick<TextBlock>(modal,"InventorySlotsPreviewStatus").Text?.Contains("Stats.Reputation: 25",StringComparison.Ordinal)==true,"Actual preview omitted modified parameter.");
        modal.UpdateLayout();await Task.Delay(130);modal.UpdateLayout();CaptureTestWindow(modal,"inventory-shared-effect");
        Click(Pick<Button>(modal,"InventorySlotsCancel"));
        await Until(()=>!modal.IsVisible&&!_confirming,"Inventory cancellation did not finish.");
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=originalDigest||_history.CanUndo)
            throw new Exception("Canceled inventory wizard modified scene or graph.");
        // Exercise all twelve authored cards in the same actual window, independently of the two linked items.
        var eightReport=new ProjectSharedKeyReport(Enumerable.Range(0,12).Select(i=>
            new ProjectSharedKeyRow("Inventory.Test"+i,[],4)).ToArray(),1,1,0,false);
        var eight=new InventorySlotsWindow(scene,source.Document,eightReport,[InventoryTestAsset],
            path=>InventorySlotIconReview.ReadAsync(directory,path));
        var eightTask=eight.ShowDialog<InventorySlotsPlan?>(this);
        await Until(()=>eight.IsVisible,"Twelve-slot inventory window missing.");
        Pick<ComboBox>(eight,"InventorySlotsCount").SelectedItem=12;
        for(int i=0;i<12;i++)
        {
            Pick<ComboBox>(eight,"InventorySlotIcon"+i).SelectedIndex=0;
            Pick<TextBox>(eight,"InventorySlotName"+i).Text="Item "+(i+1);
        }
        await Until(()=>Pick<Button>(eight,"InventorySlotsApply").IsEnabled,"Expanded inventory preview unavailable.");
        Click(Pick<Button>(eight,"InventorySlotsPreviewRun"));
        var eightCanvas=Pick<HudPreviewCanvas>(eight,"InventorySlotsPreviewCanvas");
        await Until(()=>eightCanvas.Children.OfType<Button>().Count(b=>b.IsVisible)==14,"Twelve slots did not expose fourteen interactive buttons.");
        eight.UpdateLayout();await Task.Delay(150);eight.UpdateLayout();
        var eightFrame=Pick<Canvas>(eight,"InventorySlotsPreviewFrame");
        foreach(var button in eightCanvas.Children.OfType<Button>().Where(b=>b.IsVisible))
        {
            var point=button.TranslatePoint(default,eightFrame);
            if(point is null||point.Value.X<0||point.Value.Y<0||point.Value.X+button.Bounds.Width>eightFrame.Bounds.Width+.5||
                point.Value.Y+button.Bounds.Height>eightFrame.Bounds.Height+.5)
                throw new Exception("Expanded inventory clipped a usable button.");
        }
        CaptureTestWindow(eight,"prototype-game-inventory-twelve-slots");
        Click(Pick<Button>(eight,"InventorySlotsCancel"));await Until(()=>eightTask.IsCompleted,"Expanded inventory cancellation failed.");
        if(!ReferenceEquals(scene,_currentScene))throw new Exception("Expanded inventory trial mutated the scene.");
        modal=await Open();
        Pick<ComboBox>(modal,"InventorySlotsToggle").SelectedItem="I";
        var firstItem=Pick<ComboBox>(modal,"InventorySlotItem0");
        firstItem.SelectedItem=firstItem.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==medkit.Id);
        async Task<Window> OpenBulk()
        {
            Click(Pick<Button>(modal,"InventorySlotsBulk"));
            await Until(()=>modal.OwnedWindows.Any(w=>w.Name=="InventorySlotsBulkWindow"&&w.IsVisible),"Inventory bulk picker missing.");
            return modal.OwnedWindows.Single(w=>w.Name=="InventorySlotsBulkWindow"&&w.IsVisible);
        }
        var bulkModal=await OpenBulk();
        if(bulkModal.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="InventoryBulk_"+medkit.Id.ToString("N")))throw new Exception("Bulk picker includes existing item");
        Pick<CheckBox>(bulkModal,"InventoryBulk_"+coin.Id.ToString("N")).IsChecked=true;
        Click(Pick<Button>(bulkModal,"InventorySlotsBulkCancel"));await Until(()=>!bulkModal.IsVisible,"Bulk cancellation failed.");
        if((firstItem.SelectedItem as ProjectItems.Choice)?.Item?.Id!=medkit.Id||(Pick<ComboBox>(modal,"InventorySlotItem1").SelectedItem as ProjectItems.Choice)?.Item is not null)throw new Exception("Bulk cancellation changed draft.");
        bulkModal=await OpenBulk();Pick<CheckBox>(bulkModal,"InventoryBulk_"+coin.Id.ToString("N")).IsChecked=true;
        Click(Pick<Button>(bulkModal,"InventorySlotsBulkApply"));await Until(()=>!bulkModal.IsVisible&&(Pick<ComboBox>(modal,"InventorySlotItem1").SelectedItem as ProjectItems.Choice)?.Item?.Id==coin.Id,"Bulk apply failed.");
        if((firstItem.SelectedItem as ProjectItems.Choice)?.Item?.Id!=medkit.Id)throw new Exception("Bulk apply overwrote configured item.");
        for(int i=0;i<2;i++)
        {
            var linked=Pick<ComboBox>(modal,"InventorySlotItem"+i);
            linked.SelectedItem=linked.Items.OfType<ProjectItems.Choice>().Single(c=>c.Item?.Id==(i==0?medkit:coin).Id);
            if(Pick<ComboBox>(modal,"InventorySlotKey"+i).IsEnabled||Pick<TextBox>(modal,"InventorySlotName"+i).IsEnabled)
                throw new Exception("Linked inventory item was not locked to its definition.");
        }
        var apply=Pick<Button>(modal,"InventorySlotsApply");await Until(()=>apply.IsEnabled,"Reviewed inventory preview unavailable.");
        Pick<ComboBox>(modal,"InventorySlotsPreviewStock").SelectedIndex=1;
        Click(Pick<Button>(modal,"InventorySlotsPreviewRun"));
        var rehearsalCanvas=Pick<HudPreviewCanvas>(modal,"InventorySlotsPreviewCanvas");
        await Until(()=>rehearsalCanvas.Children.OfType<Button>().Any(b=>b.Content?.ToString()=="Medkit"&&b.IsVisible),"Inventory rehearsal buttons unavailable.");
        Button PreviewButton(string text)=>rehearsalCanvas.Children.OfType<Button>().Single(b=>b.Content?.ToString()==text);
        Click(PreviewButton("Medkit"));Click(PreviewButton(EditorLocalization.Get("InventorySlotUse")));
        if(Pick<TextBlock>(modal,"InventorySlotsPreviewStatus").Text?.Contains("65/100",StringComparison.Ordinal)!=true||
            !rehearsalCanvas.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.Text=="Medkit × 2"))
            throw new Exception("Inventory interactive preview did not update health or count.");
        await Task.Delay(100);
        var previewFrame=Pick<Canvas>(modal,"InventorySlotsPreviewFrame");
        void VerifyVisibleButtons()
        {
            foreach(var button in rehearsalCanvas.Children.OfType<Button>().Where(b=>b.IsVisible))
            {
                var origin=button.TranslatePoint(default,previewFrame);
                if(origin is null||origin.Value.X<0||origin.Value.Y<0||origin.Value.X+button.Bounds.Width>previewFrame.Bounds.Width+.5||
                    origin.Value.Y+button.Bounds.Height>previewFrame.Bounds.Height+.5)
                    throw new Exception("Inventory rehearsal clipped a usable button.");
            }
        }
        VerifyVisibleButtons();CaptureTestWindow(modal,"inventory-item-slots");
        double originalWidth=modal.Width;modal.Width=modal.MinWidth;
        await Task.Delay(150);VerifyVisibleButtons();modal.Width=originalWidth;
        await Task.Delay(150);VerifyVisibleButtons();
        Click(Pick<Button>(modal,"InventorySlotsPreviewToggle"));
        if(rehearsalCanvas.Children.OfType<Button>().Any(b=>b.IsVisible))throw new Exception("Inventory rehearsal failed to close.");
        Click(Pick<Button>(modal,"InventorySlotsPreviewToggle"));
        if(!rehearsalCanvas.Children.OfType<Button>().Any(b=>b.IsVisible))throw new Exception("Inventory rehearsal failed to reopen.");
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=originalDigest)
            throw new Exception("Inventory rehearsal touched the authored project.");
        Click(apply);
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Inventory graph draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        var generated=graph.ObjectScriptDocumentForSmoke;
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=originalDigest)
            throw new Exception("Inventory draft silently saved scene or graph.");
        Click(Pick<Button>(graph,"GraphUndoButton"));
        var save=Pick<Button>(graph,"GraphSaveButton");Click(save);
        await Until(()=>Pick<TextBlock>(graph,"GraphStudioStatus").Text?.Contains(EditorLocalization.Get("InventorySlotsActionsMissing"),StringComparison.Ordinal)==true,"Inventory save guard did not reject undone actions.");
        if(!graph.IsVisible||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Inventory blocked save changed scene.");
        var redo=graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphRedo"));Click(redo);
        if(!GraphJson.Serialize(generated).SequenceEqual(GraphJson.Serialize(graph.ObjectScriptDocumentForSmoke)))throw new Exception("Inventory redo changed authored graph.");
        Click(save);await Until(()=>!graph.IsVisible&&!_confirming,"Inventory Save Together did not finish.");
        var saved=await _projectService.LoadMainSceneAsync(project);var graphAsset=await ProjectService.LoadSceneGraphAsync(project,saved)??throw new Exception("Saved inventory graph missing.");
        if(!GraphJson.Serialize(generated).SequenceEqual(graphAsset.Bytes)||!_history.CanUndo||!ReferenceEquals(_currentScene,_savedScene))throw new Exception("Inventory did not preserve graph or scene history.");

        // Reopen the saved inventory and edit one existing slot through the actual graph command.
        byte[] savedSceneBytes=File.ReadAllBytes(saved.SceneFilePath);
        OnSceneGraphClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Saved inventory graph did not reopen.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        MenuItem? EditMenu()=>graph.GetVisualDescendants().OfType<Border>().Where(c=>c.ContextMenu is not null)
            .SelectMany(c=>c.ContextMenu!.Items.OfType<MenuItem>()).FirstOrDefault(m=>m.Name=="GraphInventorySlotsEditMenu");
        await Until(()=>EditMenu() is not null,"Saved inventory contextual edit command unavailable.");
        EditMenu()!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>graph.OwnedWindows.OfType<InventorySlotsEditWindow>().Any(w=>w.IsVisible),"Inventory edit window missing.");
        var editWindow=graph.OwnedWindows.OfType<InventorySlotsEditWindow>().Single(w=>w.IsVisible);
        Pick<TextBox>(editWindow,"InventorySlotsEditCost0").Text="1";
        Pick<TextBox>(editWindow,"InventorySlotsEditHeal0").Text="30";
        await Task.Delay(100);CaptureTestWindow(editWindow,"inventory-edit-existing-slots");
        Click(Pick<Button>(editWindow,"InventorySlotsEditApply"));
        await Until(()=>!editWindow.IsVisible&&!GraphJson.Serialize(generated).SequenceEqual(GraphJson.Serialize(graph.ObjectScriptDocumentForSmoke)),
            "Existing inventory edit did not change the graph.");
        var editedGraph=graph.ObjectScriptDocumentForSmoke;
        // The reopened graph contains freshly deserialized JsonElement defaults; record equality is not
        // value equality across that round trip. Compare the entire unchanged document by serialized value.
        if(!editedGraph.Nodes.Select(n=>n.Id).SequenceEqual(generated.Nodes.Select(n=>n.Id)))
            throw new Exception("Existing inventory edit changed node identities.");
        if(!GraphJson.Serialize(editedGraph with{Nodes=generated.Nodes}).SequenceEqual(GraphJson.Serialize(generated)))
            throw new Exception("Existing inventory edit changed non-node graph data.");
        if(!savedSceneBytes.SequenceEqual(File.ReadAllBytes(saved.SceneFilePath)))
            throw new Exception("Existing inventory edit changed scene bytes.");
        Click(Pick<Button>(graph,"GraphSaveButton"));
        await Until(()=>!graph.IsVisible&&!_confirming,"Edited existing inventory save did not finish.");
        graphAsset=await ProjectService.LoadSceneGraphAsync(project,saved)??throw new Exception("Edited inventory graph missing.");
        if(!GraphJson.Serialize(editedGraph).SequenceEqual(graphAsset.Bytes)||!savedSceneBytes.SequenceEqual(File.ReadAllBytes(saved.SceneFilePath)))
            throw new Exception("Existing inventory graph was not saved independently of scene.");
        var hud=SceneHud.Read(saved);var screen=hud.Texts.Single(t=>t.Binding?.SessionKey==InventoryTestMedkits).Screen;
        Guid[] items=SceneHud.Elements(saved).Where(e=>e.Screen==screen).Select(e=>e.Id).ToArray();
        Guid selectMedkit=hud.Buttons.Single(b=>b.Screen==screen&&b.Text=="Medkit").Id,selectCoin=hud.Buttons.Single(b=>b.Screen==screen&&b.Text=="Coin").Id;
        Guid use=hud.Buttons.Single(b=>b.Screen==screen&&b.Text==EditorLocalization.Get("InventorySlotUse")).Id,close=hud.Buttons.Single(b=>b.Screen==screen&&b.Text==EditorLocalization.Get("InventorySlotClose")).Id;
        var player=saved.Entities.Single(e=>e.Id==ScenePlayer.Read(saved).Id);
        string saves=Path.Combine(root.FullName,"InventorySlotsCheckpointSaves");
        var store=new ProjectForge.Gameplay.CheckpointSaveStore(saves,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,saved.Entities,player,60,"WASD",graph:graphAsset.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            void Tap(Guid id){if(!world.QueueHudClick(id))throw new Exception("Visible inventory button rejected.");world.Step();}
            if(items.Length!=9||items.Any(world.IsHudVisible)||world.QueueHudClick(use))throw new Exception("Closed inventory accepted use.");
            if(!world.SetGraphKey("I",true))throw new Exception("Inventory toggle missing.");world.Step();world.SetGraphKey("I",false);world.Step();
            if(items.Any(id=>!world.IsHudVisible(id)))throw new Exception("Inventory did not open.");
            Tap(use);Tap(selectMedkit);Tap(use);
            if(world.SessionState.Read(InventoryTestMedkits)!=2||world.PlayerHealth!=100)throw new Exception("Full health or no selection consumed stock.");
            world.SetMovementKey(3,true);for(int i=0;i<120;i++)world.Step();world.SetMovementKey(3,false);
            if(world.PlayerHealth!=40)throw new Exception("Inventory fixture damage missing.");
            Tap(use);if(world.PlayerHealth!=70||world.SessionState.Read(InventoryTestMedkits)!=1)throw new Exception("Edited healing slot did not commit exact cost/effect.");
            Tap(selectCoin);Tap(use);Tap(use);if(world.SessionState.Read(InventoryTestCoins)!=0||world.PlayerHealth!=70)throw new Exception("Resource slot wrong.");
            if(!world.QueueHudClick(close)||!world.QueueHudClick(use))throw new Exception("Queue close/use rejected.");world.Step();
            if(items.Any(world.IsHudVisible)||world.QueueHudClick(use)||world.SessionState.Read(InventoryTestCoins)!=0)throw new Exception("Closed inventory failed to gate following clicks.");
            // Capture an actually reached checkpoint, then mutate only the later live world.
            world.SetMovementKey(3,true);
            for(int i=0;i<180&&!world.HasCheckpoint;i++)world.Step();
            world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Inventory checkpoint unreachable.");
            if(reached.Zone!=saved.Entities.Single(e=>e.Name=="Checkpoint").Id||
                reached.SharedState is not {} state||state.Read(InventoryTestMedkits)!=1||state.Read(InventoryTestCoins)!=0)
                throw new Exception("Inventory checkpoint omitted committed stock.");
            if(!world.SessionState.TryWrite(InventoryTestMedkits,99)||!world.SessionState.TryWrite(InventoryTestCoins,99))
                throw new Exception("Inventory post-checkpoint fixture write rejected.");
            store.Save(GameCheckpointPersistence.Capture(project.ProjectId,saved.SceneId,
                world.CaptureCheckpoint()??throw new Exception("Inventory checkpoint lost.")));
        }
        // Fresh store, project/scene read and native world use the same path as Game.exe load.
        var reopened=await _projectService.OpenAsync(project.ProjectFilePath);
        var reloaded=await _projectService.LoadMainSceneAsync(reopened);
        var restored=GameCheckpointPersistence.Restore(reopened.ProjectId,[reloaded],
            new ProjectForge.Gameplay.CheckpointSaveStore(saves,reopened.ProjectId).Load());
        var restoredGraph=await ProjectService.LoadSceneGraphAsync(reopened,restored.Scene)??throw new Exception("Saved inventory graph missing after reopen.");
        var restoredHud=SceneHud.Read(restored.Scene);
        using(var world=EngineRuntimeService.StartScene(directory,restored.Scene.Entities,
            restored.Scene.Entities.Single(e=>e.Id==restored.Checkpoint.Player),60,"WASD",
            restored.Checkpoint,graph:restoredGraph.Compiled,hud:restoredHud,session:ForgeSessionDefaults.CreateSession(reopened)))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            if(world.SessionState.Read(InventoryTestMedkits)!=1||world.SessionState.Read(InventoryTestCoins)!=0||
                world.ReadHudValue(restoredHud.Texts.Single(t=>t.Binding?.SessionKey==InventoryTestMedkits).Binding!)!=1||
                world.ReadHudValue(restoredHud.Texts.Single(t=>t.Binding?.SessionKey==InventoryTestCoins).Binding!)!=0||
                world.PlayerHealth!=100||items.Any(world.IsHudVisible)||world.QueueHudClick(use))
                throw new Exception("Restored inventory stock, HUD, health reset or initial visibility wrong.");
            if(!world.SetGraphKey("I",true))throw new Exception("Restored inventory toggle missing.");
            world.Step();world.SetGraphKey("I",false);world.Step();
            if(items.Any(id=>!world.IsHudVisible(id)))throw new Exception("Restored inventory did not open.");
            void Tap(Guid id){if(!world.QueueHudClick(id))throw new Exception("Restored inventory button rejected.");world.Step();}
            Tap(use);Tap(selectCoin);Tap(use);Tap(selectMedkit);Tap(use);
            if(world.SessionState.Read(InventoryTestMedkits)!=1||world.SessionState.Read(InventoryTestCoins)!=0||world.PlayerHealth!=100)
                throw new Exception("Restored no-selection, empty resource or full-health guard spent stock.");
        }
    }
}
