using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review the exact authored weighted table, then verify the saved ordinary graph never duplicates or loses a reward.</summary>
    private async Task VerifyLootAsync(DirectoryInfo root)
    {
        const string a="Loot.A",b="Loot.B";
        var project=await _projectService.CreateAsync(root.FullName,"Weighted loot authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(a,0),new(b,0)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var one=new ForgeItemDefinition(Guid.NewGuid(),"Gem",a,InventoryTestAsset,1,6,"none",0,0);
        var two=new ForgeItemDefinition(Guid.NewGuid(),"Coin",b,InventoryTestAsset,1,5,"none",0,0);
        var extras=Enumerable.Range(0,6).Select(i=>new ForgeItemDefinition(Guid.NewGuid(),"Extra "+i,"Loot.Extra"+i,InventoryTestAsset,1,6,"none",0,0)).ToArray();
        project=await ProjectService.UpdateItemsAsync(project,[one,two,..extras]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,20));
        var pickup=SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Loot",100),InventoryTestAsset),new SceneBox2D(32,32,IsTrigger:true));
        var npc=SceneNpcHealth2D.Write(new SceneDecorBehaviour("encounter",60,64,ApproachSpeed:90,
            DetectionRadius:150,StopDistance:16).Write(ForgeSceneSprite2D.Write(Entity("Loot NPC",-800),InventoryTestAsset)),new SceneNpcHealth2D(10));
        var crate=SceneBreakable2D.Write(SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Loot crate",-1000),InventoryTestAsset),
            new SceneBox2D(32,32)),new SceneBreakable2D(10));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,pickup,npc,crate]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var before=MessageGraph("Loot prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,before,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var settings=new LootSettings([new(one,2,70),new(two,3,30)]);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,before,[scene]);
        if(!settings.SourcesAvailable(report,[one,two])||
            new LootSettings([new(one,2,70),new(one,1,30)]).IsValid||
            new LootSettings([new(two,6,1)]).IsValid||new LootSettings([new(one,2,0)]).IsValid)
            throw new Exception("Loot accepted duplicate keys, overflow capacity or zero weight.");
        var plan=LootAuthoring.Create(scene,pickup.Id,settings);
        var prepared=LootAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Loot authoring was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Loot redo changed identities.");
        var runtime=prepared.Draft.Compile();string flag=CollectibleScriptSettings.FlagKey(pickup.Id);
        if(authored.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.RandomInt)!=1)throw new Exception("Loot did not create exactly one real random draw.");
        bool Hidden(GraphDispatchResult result)=>result.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetVisible&&c.EntityId==pickup.Id&&!c.Visible);
        var full=GraphSessionState.FromValues([new(a,0),new(b,3)]);
        var fullGraph=runtime.Instantiate(session:full);fullGraph.Start();
        if(Hidden(fullGraph.Enter(pickup.Id))||full.Read(a)!=0||full.Read(b)!=3||full.Read(flag)!=0)throw new Exception("Full candidate consumed loot or drew an alternative.");
        full.TryWrite(b,0);
        if(!Hidden(fullGraph.Enter(pickup.Id))||full.Read(flag)!=1)throw new Exception("Loot did not retry after space became available.");
        for(int i=0;i<32;i++)
        {
            var state=GraphSessionState.FromValues([new(a,0),new(b,0)]);
            var instance=runtime.Instantiate(session:state);instance.Start();
            if(!Hidden(instance.Enter(pickup.Id))||state.Read(flag)!=1||
                !((state.Read(a)==2&&state.Read(b)==0)||(state.Read(a)==0&&state.Read(b)==3)))
                throw new Exception("Loot did not select one eligible exact weighted outcome.");
            int oldA=state.Read(a),oldB=state.Read(b);
            instance.Exit(pickup.Id);_=instance.Enter(pickup.Id);
            var restoredState=state.Clone();var restore=runtime.Instantiate(session:restoredState);
            if(!Hidden(restore.Start())||restoredState.Read(a)!=oldA||restoredState.Read(b)!=oldB||restoredState.Read(flag)!=1)throw new Exception("Loot rerolled or failed to hide on restore.");
        }
        // Change an existing non-empty table, preserving its exact private roll and collected flag.
        var shape=LootEdit.Recognize(scene,authored,pickup.Id,[one,two])??throw new Exception("Existing loot table not recognized.");
        var changed=new LootSettings([new(one,1,20),new(two,4,80)]);
        var edit=LootEdit.Apply(shape,changed,[scene],[one,two]);
        if(!edit.Expected.Nodes.Select(n=>n.Id).SequenceEqual(authored.Nodes.Select(n=>n.Id))||
            !edit.Expected.Connections.SequenceEqual(authored.Connections)||LootEdit.Recognize(scene,edit.Expected,pickup.Id,[one,two])?.Settings.EmptyWeight!=0)
            throw new Exception("Loot edit changed graph identity or added an empty outcome.");
        var restoredLoot=GraphSessionState.FromValues([new(a,2),new(b,0),new(flag,1)]);
        var restoredEdit=edit.Draft.Compile().Instantiate(session:restoredLoot);
        if(!Hidden(restoredEdit.Start())||Hidden(restoredEdit.Enter(pickup.Id))||restoredLoot.Read(a)!=2||restoredLoot.Read(b)!=0)
            throw new Exception("Editing duplicated an already collected reward.");
        var blockedEdit=GraphSessionState.FromValues([new(a,0),new(b,2)]);
        var liveEdit=edit.Draft.Compile().Instantiate(session:blockedEdit);_=liveEdit.Start();
        if(Hidden(liveEdit.Enter(pickup.Id))||blockedEdit.Read(flag)!=0||blockedEdit.Read(b)!=2)
            throw new Exception("Edited amount failed all-candidate capacity guard.");
        var bad=authored.Nodes.Single(n=>n.Id==shape.Rows[0].Room);
        var customized=authored with{Nodes=authored.Nodes.Select(n=>n.Id==bad.Id?n with{
            Properties=new(n.Properties){["value"]=System.Text.Json.JsonSerializer.SerializeToElement(0)}}:n).ToArray()};
        if(LootEdit.Recognize(scene,customized,pickup.Id,[one,two]) is not null||shape.Accepts(changed with{EmptyWeight=1}))
            throw new Exception("Loot edit accepted custom guard or new outcome shape.");
        edit.Draft.Undo(false);if(!ReferenceEquals(edit.Draft.Document,authored))throw new Exception("Loot edit was not one Undo.");
        var expanded=new LootSettings([new(one,2,70),new(two,3,30),..extras.Select(e=>new LootOffer(e,1,10))],40);
        if(!expanded.IsValid||expanded.TotalWeight!=200||(expanded with{EmptyWeight=-1}).IsValid)
            throw new Exception("Expanded weighted loot limits failed.");
        var expandedRuntime=LootAuthoring.Prepare(LootAuthoring.Create(scene,pickup.Id,expanded),[scene],source).Draft.Compile();
        bool OneOrEmpty(GraphSessionState state)
        {
            int successes=0;
            foreach(var o in expanded.Offers)
            {
                int count=state.Read(o.Item.QuantityKey);
                if(count==o.Amount)successes++;else if(count!=0)return false;
            }
            return successes<=1;
        }
        for(int i=0;i<16;i++)
        {
            var state=GraphSessionState.FromValues(expanded.Offers.Select(o=>new KeyValuePair<string,int>(o.Item.QuantityKey,0)));
            var live=expandedRuntime.Instantiate(session:state);_=live.Start();var result=live.Enter(pickup.Id);
            if(!Hidden(result)||state.Read(flag)!=1||!OneOrEmpty(state))throw new Exception("Expanded loot did not consume exactly one valid draw.");
            var snapshot=state.Inspect();_=live.Exit(pickup.Id);_=live.Enter(pickup.Id);
            if(!snapshot.SequenceEqual(state.Inspect()))throw new Exception("Expanded loot rerolled.");
        }
        // A defeated NPC and a destroyed crate award from the same existing item store; no physical pickup is added.
        var normalSource=new SceneGraphSource(authored,GraphJson.Serialize(authored));
        var npcPlan=LootAuthoring.Create(scene,npc.Id,new LootSettings([new(one,2,1)]));
        var npcDraft=LootAuthoring.Prepare(npcPlan,[scene],normalSource);
        var npcSource=new SceneGraphSource(npcDraft.Draft.Document,GraphJson.Serialize(npcDraft.Draft.Document));
        var cratePlan=LootAuthoring.Create(scene,crate.Id,new LootSettings([new(two,3,1)]));
        var crateDraft=LootAuthoring.Prepare(cratePlan,[scene],npcSource);
        var defeatGraph=crateDraft.Draft.Document;
        LootAuthoring.RequireActions(defeatGraph,npcPlan);LootAuthoring.RequireActions(defeatGraph,cratePlan);
        if(!npcPlan.AfterDefeat||!cratePlan.AfterDefeat||SceneBox2D.Read(npc) is not null||SceneBox2D.Read(crate) is not {IsTrigger:false})
            throw new Exception("Defeat loot replaced scene physical properties.");
        var npcShape=LootEdit.Recognize(scene,defeatGraph,npc.Id,[one,two])??throw new Exception("Defeat loot table not editable.");
        var npcEdited=LootEdit.Apply(npcShape,new LootSettings([new(one,1,1)]),[scene],[one,two]);
        if(!npcEdited.Expected.Nodes.Select(n=>n.Id).SequenceEqual(defeatGraph.Nodes.Select(n=>n.Id))||
           !npcEdited.Expected.Connections.SequenceEqual(defeatGraph.Connections))
            throw new Exception("Defeat loot edit changed identities.");
        // A genuine authored keyboard/HUD action replaces synthetic writes of the damage keys.
        // The NPC and crate are both in range, the third selected object is not.
        var nearNpc=ForgeSceneTransform2D.Write(npc,new ForgeTransform2D(40,0,0,1,1));
        var nearCrate=ForgeSceneTransform2D.Write(crate,new ForgeTransform2D(-50,0,0,1,1));
        var farCrate=SceneBreakable2D.Write(SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Far crate",-800),InventoryTestAsset),
            new SceneBox2D(32,32)),new SceneBreakable2D(10));
        var actionButton=new HudButton{Id=Guid.NewGuid(),Text="Game action",Anchor=HudAnchor.BottomRight,OffsetX=10,OffsetY=10,
            Width=150,Height=40,FontSize=18,Color="#FFFFFF",Background="#303C50"};
        var actionScene=SceneHud.Write(scene with{Entities=[player,pickup,nearNpc,nearCrate,farCrate]},SceneHud.Read(scene) with{Buttons=[actionButton]});
        var actionSource=new SceneGraphSource(npcEdited.Expected,GraphJson.Serialize(npcEdited.Expected));
        ForgeItemDefinition[] actionItems=[one,two,..extras];
        var expectedAction=new PlayerObjectActionSettings(player.Id,[npc.Id,crate.Id,farCrate.Id],80,6,"F",actionButton.Id,extras[0],1);
        if(!expectedAction.SourcesAvailable(actionScene,actionSource.Document,actionItems)||
            (expectedAction with{Targets=[npc.Id,npc.Id]}).IsValid||
            (expectedAction with{Targets=[player.Id]}).SourcesAvailable(actionScene,actionSource.Document,actionItems)||
            (expectedAction with{Key="W"}).SourcesAvailable(actionScene,actionSource.Document,actionItems)||
            (expectedAction with{Cost=extras[0].Capacity!.Value+1}).SourcesAvailable(actionScene,actionSource.Document,actionItems))
            throw new Exception("Player action accepted invalid target, input or item cost.");
        PlayerObjectActionAuthoring.Prepared? action=null;
        var actionWindow=new PlayerObjectActionWindow(actionScene,actionSource.Document,actionItems,
            selection=>action=PlayerObjectActionAuthoring.Prepare(actionScene,[actionScene],actionSource,selection,actionItems));
        var actionDialog=actionWindow.ShowDialog<PlayerObjectActionSettings?>(this);
        await Task.Delay(150);actionWindow.UpdateLayout();
        T ActionPick<T>(string name)where T:Control=>actionWindow.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void ActionSelect(string name,string match){var box=ActionPick<ComboBox>(name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));}
        void ActionPress(string name)=>ActionPick<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // Add in the wrong order and move NPC up: the selected order, not name or UUID, determines priority.
        ActionSelect("PlayerActionTarget","Loot crate");ActionPress("PlayerActionAdd");
        ActionSelect("PlayerActionTarget","Loot NPC");ActionPress("PlayerActionAdd");ActionPress("PlayerActionUp");
        ActionSelect("PlayerActionTarget","Far crate");ActionPress("PlayerActionAdd");
        ActionSelect("PlayerActionKey","F");ActionSelect("PlayerActionButton","Game action");
        ActionPick<NumericUpDown>("PlayerActionDamage").Value=6;
        ActionSelect("PlayerActionCostItem",extras[0].Name);
        actionWindow.UpdateLayout();CaptureTestWindow(actionWindow,"combined-player-object-action");
        var actionStatus=ActionPick<TextBlock>("PlayerActionStatus");
        ActionPress("PlayerActionCreate");
        for(int i=0;i<80&&actionWindow.IsVisible;i++)await Task.Delay(25);
        if(actionWindow.IsVisible){var error=actionStatus.Text;actionWindow.Close(null);await actionDialog;throw new Exception("Player action wizard refused valid input: "+error);}
        var actionChoice=await actionDialog;
        if(actionChoice is null||action is null||!actionChoice.Targets.SequenceEqual(expectedAction.Targets)||actionChoice.CostItem!=extras[0]||
            actionChoice.Key!="F"||actionChoice.Button!=actionButton.Id||actionChoice.Damage!=6||actionChoice.Radius!=80)
            throw new Exception("Player action wizard changed selected data or priority.");
        var actionGraph=action.Draft.Document;action.Draft.Undo(false);if(!ReferenceEquals(action.Draft.Document,action.Baseline))throw new Exception("Player action was not one Undo.");
        action.Draft.Undo(true);if(!ReferenceEquals(action.Draft.Document,actionGraph))throw new Exception("Player action redo changed identities.");
        // The existing action is editable without recreating a single object, input or graph identity.
        var actionShape=PlayerObjectActionEdit.Recognize(actionScene,GraphJson.Parse(GraphJson.Serialize(actionGraph)),actionItems).Single(x=>x.Entry==action.Entry);
        var tune=actionShape.Settings with{Radius=45,Damage=5,Cost=2};
        PlayerObjectActionAuthoring.Prepared? tuned=null;
        var tuneWindow=new PlayerObjectActionWindow(actionScene,actionShape.Source,actionItems,
            value=>tuned=PlayerObjectActionEdit.Apply(actionShape,value,[actionScene],actionItems),existing:actionShape.Settings);
        var tuneDialog=tuneWindow.ShowDialog<PlayerObjectActionSettings?>(this);await Task.Delay(150);tuneWindow.UpdateLayout();
        T TunePick<T>(string name)where T:Control=>tuneWindow.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        if(TunePick<ComboBox>("PlayerActionKey").IsEnabled||TunePick<ComboBox>("PlayerActionButton").IsEnabled||
            TunePick<ComboBox>("PlayerActionCostItem").IsEnabled||TunePick<Button>("PlayerActionAdd").IsEnabled||
            TunePick<Button>("PlayerActionUp").IsEnabled||TunePick<Button>("PlayerActionRemove").IsEnabled)
            throw new Exception("Action editor exposed structure controls.");
        TunePick<NumericUpDown>("PlayerActionRadius").Value=tune.Radius;TunePick<NumericUpDown>("PlayerActionDamage").Value=tune.Damage;
        TunePick<NumericUpDown>("PlayerActionCostAmount").Value=tune.Cost;CaptureTestWindow(tuneWindow,"combined-player-action-edit");
        TunePick<Button>("PlayerActionCreate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<80&&tuneWindow.IsVisible;i++)await Task.Delay(25);
        if(tuneWindow.IsVisible){var error=TunePick<TextBlock>("PlayerActionStatus").Text;tuneWindow.Close(null);await tuneDialog;throw new Exception("Action edit refused valid input: "+error);}
        var tuneChoice=await tuneDialog;
        if(tuneChoice is null||tuned is null||tuneChoice.Radius!=45||tuneChoice.Damage!=5||tuneChoice.Cost!=2)
            throw new Exception("Action edit lost selected values.");
        var tunedGraph=tuned.Draft.Document;
        if(!tunedGraph.Nodes.Select(n=>n.Id).SequenceEqual(actionGraph.Nodes.Select(n=>n.Id))||
            !tunedGraph.Connections.SequenceEqual(actionGraph.Connections)||!tunedGraph.Events.Select(e=>e.Id).SequenceEqual(actionGraph.Events.Select(e=>e.Id))||
            !tunedGraph.Variables.Select(v=>v.Id).SequenceEqual(actionGraph.Variables.Select(v=>v.Id)))throw new Exception("Action edit changed UUIDs or connections.");
        tuned.Draft.Undo(false);if(!ReferenceEquals(tuned.Draft.Document,tuned.Baseline))throw new Exception("Action edit was not one Undo.");
        tuned.Draft.Undo(true);if(!ReferenceEquals(tuned.Draft.Document,tunedGraph))throw new Exception("Action edit redo changed identity.");
        var custom=tunedGraph with{Nodes=tunedGraph.Nodes.Select(n=>n.Id==actionShape.Rows[0].Limit?n with{
            Properties=new(n.Properties){["value"]=System.Text.Json.JsonSerializer.SerializeToElement(2)}}:n).ToArray()};
        if(PlayerObjectActionEdit.Recognize(actionScene,custom,actionItems).Any(x=>x.Entry==action.Entry)||
            actionShape.Accepts(tune with{Targets=[crate.Id,npc.Id,farCrate.Id]}))throw new Exception("Action edit accepted custom structure or different target order.");
        LootAuthoring.RequireActions(actionGraph,npcEdited.Plan);LootAuthoring.RequireActions(actionGraph,cratePlan);
        var compiledDefeats=action.Draft.Compile();
        string npcFlag=CollectibleScriptSettings.FlagKey(npc.Id),crateFlag=CollectibleScriptSettings.FlagKey(crate.Id);
        string costKey=extras[0].QuantityKey,npcDamage=SceneNpcHealth2D.DamageKey(npc.Id),crateDamage=SceneBreakable2D.DamageKey(crate.Id),farDamage=SceneBreakable2D.DamageKey(farCrate.Id);
        GraphSessionState pending;
        void RequireNative(bool valid,string reason){if(!valid)throw new Exception(reason);}
        void KeyAction(EngineRuntimeService world)
        {
            RequireNative(world.SetGraphKey("F",true)&&world.SetGraphKey("F",true),"Player action key was not routed.");
            world.Step();world.SetGraphKey("F",false);world.Step();
        }
        void HudAction(EngineRuntimeService world){RequireNative(world.QueueHudClick(actionButton.Id),"Player action HUD input missing.");world.Step();}
        using(var editedAction=EngineRuntimeService.StartScene(directory,actionScene.Entities,player,80,"WASD",graph:tuned.Draft.Compile(),
            session:GraphSessionState.FromValues([new(costKey,1)]),hud:SceneHud.Read(actionScene),sceneId:scene.SceneId))
        {
            editedAction.SetPaused(true);editedAction.SetPreviewFocus(true);KeyAction(editedAction);
            RequireNative(editedAction.SessionState.Read(npcDamage)==0&&editedAction.SessionState.Read(costKey)==1,"Edited cost did not prevent an unavailable input.");
            editedAction.SessionState.TryWrite(costKey,2);HudAction(editedAction);
            RequireNative(editedAction.SessionState.Read(npcDamage)==5&&editedAction.SessionState.Read(costKey)==0,"Edited radius, amount or cost did not reach gameplay.");
        }
        using(var defeats=EngineRuntimeService.StartScene(directory,actionScene.Entities,player,80,"WASD",graph:compiledDefeats,
            session:GraphSessionState.FromValues([new(a,6),new(b,0),new(costKey,1)]),hud:SceneHud.Read(actionScene),sceneId:scene.SceneId))
        {
            defeats.SetPaused(true);defeats.SetPreviewFocus(true);
            for(int i=0;i<62;i++)defeats.Step();
            RequireNative(defeats.SessionState.Read(npcFlag)==0&&defeats.SessionState.Read(crateFlag)==0&&
                defeats.SessionState.Read(a)==6&&defeats.SessionState.Read(b)==0,"Live objects produced a defeat reward.");
            KeyAction(defeats);
            RequireNative(defeats.SessionState.Read(npcDamage)==6&&defeats.SessionState.Read(crateDamage)==0&&defeats.SessionState.Read(costKey)==0,
                "Duplicate held key or incorrect priority/spending.");
            HudAction(defeats);
            RequireNative(defeats.SessionState.Read(npcDamage)==6&&defeats.SessionState.Read(costKey)==0,"Empty stock applied action.");
            defeats.SessionState.TryWrite(costKey,4);
            HudAction(defeats);
            for(int i=0;i<62;i++)defeats.Step();
            RequireNative(defeats.SessionState.Read(SceneNpcHealth2D.LatchKey(npc.Id))==1&&
                !defeats.CaptureSnapshot().Single(e=>e.Id==npc.Id).Visible&&defeats.SessionState.Read(npcFlag)==0&&
                defeats.SessionState.Read(a)==6&&defeats.SessionState.Read(costKey)==3,"Full inventory lost pending defeat reward.");
            pending=defeats.SessionState.Clone();
        }
        GraphSessionState collected;
        using(var defeats=EngineRuntimeService.StartScene(directory,actionScene.Entities,player,80,"WASD",graph:compiledDefeats,
            session:pending,hud:SceneHud.Read(actionScene),sceneId:scene.SceneId))
        {
            defeats.SetPaused(true);defeats.SetPreviewFocus(true);for(int i=0;i<62;i++)defeats.Step();
            RequireNative(defeats.SessionState.Read(npcFlag)==0&&defeats.SessionState.Read(a)==6,"A loaded pending reward overfilled inventory.");
            defeats.SessionState.TryWrite(a,0);
            for(int i=0;i<122;i++)defeats.Step();
            RequireNative(defeats.SessionState.Read(npcFlag)==1&&defeats.SessionState.Read(a)==1&&
                !defeats.CaptureSnapshot().Single(e=>e.Id==npc.Id).Visible,"Pending NPC loot did not grant exactly once after space freed.");
            KeyAction(defeats);
            RequireNative(defeats.SessionState.Read(crateDamage)==6&&defeats.SessionState.Read(costKey)==2,"Defeated first target blocked next live target.");
            HudAction(defeats);
            for(int i=0;i<122;i++)defeats.Step();
            RequireNative(defeats.SessionState.Read(crateFlag)==1&&defeats.SessionState.Read(b)==3&&
                defeats.SessionState.Read(SceneBreakable2D.LatchKey(crate.Id))==1&&defeats.SessionState.Read(costKey)==1,"Actual destroyed crate failed one-time award.");
            KeyAction(defeats);
            RequireNative(defeats.SessionState.Read(costKey)==1&&defeats.SessionState.Read(farDamage)==0,"Out-of-range target spent stock.");
            collected=defeats.SessionState.Clone();
        }
        using(var restored=EngineRuntimeService.StartScene(directory,actionScene.Entities,player,80,"WASD",graph:compiledDefeats,
            session:collected,hud:SceneHud.Read(actionScene),sceneId:scene.SceneId))
        {
            restored.SetPaused(true);restored.SetPreviewFocus(true);for(int i=0;i<122;i++)restored.Step();HudAction(restored);
            RequireNative(restored.SessionState.Read(a)==1&&restored.SessionState.Read(b)==3&&restored.SessionState.Read(costKey)==1&&
                restored.SessionState.Read(npcFlag)==1&&restored.SessionState.Read(crateFlag)==1&&restored.SessionState.Read(farDamage)==0,
                "Reload duplicated defeat rewards or spent stock.");
        }
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(pickup.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void StartLoot()=>InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==pickup.Id)).Single(m=>m.Name=="InspectorLogicLoot").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        StartLoot();await Until(()=>OwnedWindows.OfType<LootWindow>().Any(w=>w.IsVisible),"Loot authoring did not open.");
        var window=OwnedWindows.OfType<LootWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"LootCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Loot cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Loot cancel altered source.");
        StartLoot();await Until(()=>OwnedWindows.OfType<LootWindow>().Any(w=>w.IsVisible),"Loot authoring did not reopen.");
        window=OwnedWindows.OfType<LootWindow>().Single(w=>w.IsVisible);
        Pick<ComboBox>(window,"LootCount").SelectedItem=8;
        void Select(string name,string match){var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));}
        Select("LootItem0","Gem");Select("LootItem1","Coin");for(int i=0;i<extras.Length;i++)Select("LootItem"+(i+2),extras[i].Name);
        Pick<TextBox>(window,"LootAmount0").Text="2";Pick<TextBox>(window,"LootAmount1").Text="3";
        Pick<TextBox>(window,"LootWeight0").Text="70";Pick<TextBox>(window,"LootWeight1").Text="30";
        Pick<CheckBox>(window,"LootAllowEmpty").IsChecked=true;Pick<TextBox>(window,"LootEmptyWeight").Text="40";
        var apply=Pick<Button>(window,"LootCreate");await Until(()=>apply.IsEnabled,"Loot chart invalid.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"loot-authoring");
        if(!(Pick<TextBlock>(window,"LootSummary0").Text??"").Contains("35%")||!(Pick<TextBlock>(window,"LootSummary1").Text??"").Contains("15%")||!(Pick<TextBlock>(window,"LootEmptySummary").Text??"").Contains("20%"))
            throw new Exception("Displayed loot weights not exact.");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Loot private graph draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Loot published before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Loot Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);
        var beforeEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Existing loot graph unavailable.");
        byte[] beforeScene=File.ReadAllBytes(reopened.SceneFilePath);
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(pickup.Id);
        StartLoot();await Until(()=>OwnedWindows.OfType<LootWindow>().Any(w=>w.IsVisible),"Existing loot table edit form missing.");
        window=OwnedWindows.OfType<LootWindow>().Single(w=>w.IsVisible);
        if(Pick<ComboBox>(window,"LootCount").IsEnabled||Pick<ComboBox>(window,"LootItem0").IsEnabled||
            Pick<CheckBox>(window,"LootAllowEmpty").IsEnabled||Pick<TextBox>(window,"LootEmptyWeight").Text!="40")
            throw new Exception("Existing loot edit did not lock table shape.");
        Pick<TextBox>(window,"LootAmount0").Text="7";var update=Pick<Button>(window,"LootCreate");
        await Until(()=>!update.IsEnabled&&Pick<TextBlock>(window,"LootStatus").Text is {} hint&&
            (hint.Contains("Вариант 1",StringComparison.Ordinal)||hint.Contains("Outcome 1",StringComparison.Ordinal))&&
            (hint.Contains("количество",StringComparison.Ordinal)||hint.Contains("amount",StringComparison.Ordinal)),"Loot edit exceeded item capacity or exact outcome diagnostic missing.");
        Pick<TextBox>(window,"LootAmount0").Text="1";Pick<TextBox>(window,"LootAmount1").Text="4";
        Pick<TextBox>(window,"LootWeight0").Text="30";Pick<TextBox>(window,"LootWeight1").Text="50";
        Pick<TextBox>(window,"LootEmptyWeight").Text="60";
        await Until(()=>update.IsEnabled,"Existing loot terms not accepted.");
        if(!(Pick<TextBlock>(window,"LootSummary0").Text??"").Contains("15%")||!(Pick<TextBlock>(window,"LootEmptySummary").Text??"").Contains("30%"))
            throw new Exception("Loot edit probability preview inaccurate.");
        window.UpdateLayout();await Task.Delay(130);CaptureTestWindow(window,"loot-edit");
        Press(update);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Existing loot edit draft missing.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!beforeScene.SequenceEqual(File.ReadAllBytes(reopened.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,reopened))?.Digest!=beforeEdit.Digest)
            throw new Exception("Loot edit wrote before explicit Save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Existing loot edit Save failed.");
        reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Edited loot graph not saved.");
        var afterEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Edited loot graph unavailable.");
        if(!beforeScene.SequenceEqual(File.ReadAllBytes(reopened.SceneFilePath))||
            !beforeEdit.Document.Nodes.Select(n=>n.Id).SequenceEqual(afterEdit.Document.Nodes.Select(n=>n.Id))||
            !beforeEdit.Document.Connections.SequenceEqual(afterEdit.Document.Connections))throw new Exception("Loot edit changed scene or existing graph IDs.");
        expanded=new LootSettings([new(one,1,30),new(two,4,50),..extras.Select(e=>new LootOffer(e,1,10))],60);
        var currentShape=LootEdit.Recognize(reopened,afterEdit.Document,pickup.Id,[one,two,..extras])??throw new Exception("Saved loot edit did not reopen.");
        if(!currentShape.Settings.Offers.SequenceEqual(expanded.Offers)||currentShape.Settings.EmptyWeight!=60)
            throw new Exception("Saved loot edit did not preserve actual weights.");
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);world.SetMovementKey(3,true);for(int i=0;i<180&&world.SessionState.Read(flag)==0;i++)world.Step();world.SetMovementKey(3,false);
            if(world.SessionState.Read(flag)!=1||!OneOrEmpty(world.SessionState))
                throw new Exception("Native pickup did not grant one selected outcome.");
        }
        // Open the same production wizard from the actual health-enabled object and confirm graph-only changes.
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(npc.Id);
        InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==npc.Id)).Single(m=>m.Name=="InspectorLogicLoot")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<LootWindow>().Any(w=>w.IsVisible),"Defeat loot authoring did not open.");
        window=OwnedWindows.OfType<LootWindow>().Single(w=>w.IsVisible);
        Pick<ComboBox>(window,"LootCount").SelectedItem=1;Select("LootItem0","Gem");
        var defeatApply=Pick<Button>(window,"LootCreate");await Until(()=>defeatApply.IsEnabled,"Defeat table unavailable.");
        window.UpdateLayout();await Task.Delay(130);CaptureTestWindow(window,"loot-authoring");
        Press(defeatApply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Defeat loot graph draft missing.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Defeat loot save failed.");
        reopened=await _projectService.LoadMainSceneAsync(project);
        var actualDefeat=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Defeat loot graph missing.");
        if(LootEdit.Recognize(reopened,actualDefeat.Document,npc.Id,[one,two,..extras])?.Plan.AfterDefeat!=true||
            SceneNpcHealth2D.Read(reopened.Entities.Single(e=>e.Id==npc.Id))!=new SceneNpcHealth2D(10)||
            SceneBox2D.Read(reopened.Entities.Single(e=>e.Id==npc.Id)) is not null)
            throw new Exception("Defeat loot authoring lost health component or added collider.");
    }
}
