using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the bounded preview and explicit destination selection, without creating any graph.</summary>
    private async Task VerifyObjectiveGatePickerAsync()
    {
        const string counter = "Inventory.Crystals";
        var a = new PortalRepairWindow.Destination(Guid.NewGuid(),"Лаборатория","A.forgeScene",42,DateTime.UnixEpoch);
        var b = new PortalRepairWindow.Destination(Guid.NewGuid(),"Лаборатория","B.forgeScene",42,DateTime.UnixEpoch);
        var picker = new TriggerScriptPickerWindow(counterKeys:[counter,counter,CollectibleScriptSettings.FlagKey(Guid.NewGuid())],
            canObjective:true,destinations:[a,b]);
        var opened = picker.ShowDialog<TriggerScriptSelection?>(this);
        T Find<T>(string name) where T:Control => picker.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(70);
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            var key=Find<TextBox>("TriggerObjectiveCounter");var threshold=Find<TextBox>("TriggerObjectiveThreshold");
            var blocked=Find<TextBox>("TriggerObjectiveBlockedText");var outcome=Find<ComboBox>("TriggerObjectiveOutcome");
            var target=Find<ComboBox>("TriggerObjectiveDestination");var suggestions=Find<ComboBox>("TriggerObjectiveSuggestions");
            var preview=Find<TextBlock>("TriggerObjectivePreview");var apply=Find<Button>("TriggerScriptApply");
            if(!key.IsVisible||key.Text!="Items.Collected"||threshold.Text!="1"||target.IsVisible||!apply.IsEnabled||
                suggestions.Items.Count!=1||preview.Text?.Contains("Items.Collected",StringComparison.Ordinal)!=true)
                throw new Exception("Objective defaults or preview");
            key.Text="bad key";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted invalid key");
            key.Text=CollectibleScriptSettings.FlagKey(Guid.NewGuid());await Task.Delay(60);
            if(apply.IsEnabled)throw new Exception("Objective accepted private item flag");
            suggestions.SelectedIndex=0;await Task.Delay(60);
            if(key.Text!=counter||!apply.IsEnabled)throw new Exception("Objective suggestion did not fill draft key");
            threshold.Text="0";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted zero threshold");
            threshold.Text="1000001";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted oversized threshold");
            threshold.Text="5";blocked.Text=" ";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted blank hint");
            blocked.Text="Сначала соберите образцы.";outcome.SelectedIndex=1;await Task.Delay(60);
            if(!target.IsVisible||apply.IsEnabled||target.Items.Count!=2)throw new Exception("Objective transition without explicit destination");
            target.SelectedItem=b;await Task.Delay(60);
            if(!apply.IsEnabled||preview.Text?.Contains(b.Id.ToString("D"),StringComparison.Ordinal)!=true||
                preview.Text?.Contains(counter,StringComparison.Ordinal)!=true)
                throw new Exception("Objective preview omitted exact target or counter");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||
                await opened!=new TriggerScriptSelection(5,null,null,new ObjectiveGateSettings(counter,5,"Сначала соберите образцы.",ObjectiveGateAction.ChangeScene,b.Id)))
                throw new Exception("Objective picker did not return selected same-name scene by UUID");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}

        picker=new TriggerScriptPickerWindow(canObjective:true);
        opened=picker.ShowDialog<TriggerScriptSelection?>(this);
        try
        {
            await Task.Delay(70);Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            var apply=Find<Button>("TriggerScriptApply");var outcome=Find<ComboBox>("TriggerObjectiveOutcome");
            outcome.SelectedIndex=1;await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective allowed transition with no other scene");
            outcome.SelectedIndex=0;await Task.Delay(60);if(!apply.IsEnabled)throw new Exception("Objective blocked victory without other scene");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||
                await opened!=new TriggerScriptSelection(5,null,null,ObjectiveGateSettings.Default))
                throw new Exception("Objective victory default not returned");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}

        picker=new TriggerScriptPickerWindow(canObjective:false,destinations:[a]);
        opened=picker.ShowDialog<TriggerScriptSelection?>(this);
        try
        {
            await Task.Delay(70);Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            if(Find<Button>("TriggerScriptApply").IsEnabled||Find<TextBlock>("TriggerScriptStatus").Text!=EditorLocalization.Get("ScriptObjectiveIneligible"))
                throw new Exception("Objective attached to an ineligible collider");
            Find<Button>("TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not null)
                throw new Exception("Objective cancel returned a configuration");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}
    }

    /// <summary>Author both terminal outcomes; verify source preservation, read-only gate state, re-entry and export.</summary>
    private async Task VerifyObjectiveGateRecipeAsync(DirectoryInfo root)
    {
        await VerifyObjectiveGatePickerAsync();
        const string count="Inventory.Crystals", startMessage="Original start", exitMessage="Original exit";
        var project=await _projectService.CreateAsync(root.FullName,"Objective gate recipe");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene=await _projectService.LoadMainSceneAsync(project);
        var portalScene=await _projectService.CreateSceneAsync(project,"Portal objective");
        var destination=await _projectService.CreateSceneAsync(project,"Destination chamber");

        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Object("Actor",0),new SceneBox2D(4,4));
        var gate=Object("Victory gate",100);
        var portalPlayer=SceneBox2D.Write(Object("Portal actor",0),new SceneBox2D(4,4));
        var portalGate=SceneBox2D.Write(Object("Transition gate",100),new SceneBox2D(12,30,IsTrigger:true));
        var binding=new HudBinding {Source=HudValueSource.SessionInt,SessionKey=count};
        HudDocument Hud()=>new(){Version=1,Texts=[new HudText{Id=Guid.NewGuid(),Text="Collected: ",Anchor=HudAnchor.TopLeft,
            OffsetX=6,OffsetY=6,Width=220,Height=30,FontSize=16,Color="#FFFFFF",Binding=binding}]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with {Entities=[player,gate]}),Hud());
        portalScene=SceneHud.Write(new ScenePlayer(portalPlayer.Id,60).Write(portalScene with {Entities=[portalPlayer,portalGate]}),Hud());
        await _projectService.SaveSceneAsync(project,scene);
        await _projectService.SaveSceneAsync(project,portalScene);
        var preset=MechanicPreset.All.Single(p=>p.Id=="ObjectiveGate");
        var oldFinish=SceneBox2D.Write(gate,new SceneBox2D(6,20,IsTrigger:true,TriggerAction:3));
        var oldPortal=SceneBox2D.Write(gate,new SceneBox2D(6,20,IsTrigger:true,TriggerAction:7,TargetScene:destination.SceneId));
        var solid=SceneBox2D.Write(gate,new SceneBox2D(6,20));
        if(preset.Unavailable(scene,gate,false,false) is not null||preset.Unavailable(portalScene,portalGate,false,false) is not null||
            preset.Unavailable(scene,oldFinish,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,oldPortal,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,solid,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,gate with {Enabled=false},false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,player,false,false)is null)
            throw new Exception("Objective catalog permitted native terminal action, solid, disabled or player");

        // The novice flow begins through the actual mechanics catalog and a separate, ordinary scene undo.
        await ShowProjectAsync(project);RefreshHierarchy(gate.Id);ResetHistory();RefreshHierarchy(gate.Id);
        var browse=ShowMechanicsAsync();MechanicsWindow? window=null;
        try
        {
            for(int i=0;i<100&&window is null;i++)
            {window=OwnedWindows.OfType<MechanicsWindow>().SingleOrDefault(w=>w.IsVisible);if(window is null)await Task.Delay(20);}
            if(window is null)throw new Exception("Objective catalog missing");
            var list=window.GetVisualDescendants().OfType<ListBox>().Single(x=>x.Name=="MechanicList");
            list.SelectedItem=preset;await Task.Delay(80);
            var apply=window.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="MechanicApply");
            if(!apply.IsEnabled||SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not null)
                throw new Exception("Objective preset changed authoring before apply");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await browse;
        }
        finally{if(window?.IsVisible==true)window.Close();await browse;}
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not {IsTrigger:true,TriggerAction:0})
            throw new Exception("Objective preset did not make passive trigger");
        MoveHistory(false);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not null)throw new Exception("Objective preset undo");
        MoveHistory(true);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not {IsTrigger:true,TriggerAction:0}||!await SaveCurrentAsync())
            throw new Exception("Objective preset redo/save");
        scene=_currentScene!;gate=scene.Entities.Single(e=>e.Id==gate.Id);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);

        var initial=SceneGraphDraft.Create("Existing game logic",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var startText=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        initial.SetProperties(startText,startMessage,null,0);
        var exit=initial.AddNode(GraphNodeTypes.TriggerExit,40,300);initial.SetProperties(exit,"",gate.Id,0);
        var exitText=initial.AddNode(GraphNodeTypes.Message,320,300);initial.SetProperties(exitText,exitMessage,null,0);
        var exitEnd=initial.AddNode(GraphNodeTypes.End,600,300);initial.Connect(exit,"out",exitText);initial.Connect(exitText,"out",exitEnd);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var sourceBytes=source.Bytes.ToArray();
        var outcome=new ObjectiveGateSettings(count,5,"Соберите образцы.",ObjectiveGateAction.Win);
        async Task Edit(bool save)
        {
            var graph=new GraphEditorWindow(project,scene with {SourceRevision=_savedSceneRevision},new SceneGraphSource(source.Document,source.Bytes),catalog,gate.Id,
                scriptRecipe:5,objective:outcome);
            var opened=graph.ShowDialog<bool>(this);
            try
            {
                await Task.Delay(100);
                Button Find(string key)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
                var undo=Find("GraphUndo");var redo=Find("GraphRedo");
                var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
                if(!undo.IsEnabled||disk is null||!sourceBytes.SequenceEqual(disk.Bytes))throw new Exception("Objective graph preview changed source");
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
                if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Objective recipe not one undo step");
                redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
                if(!undo.IsEnabled)throw new Exception("Objective redo unavailable");
                if(save)Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else graph.Close(false);
                if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened!=save)throw new Exception("Objective graph modal save/cancel");
            }
            finally{if(graph.IsVisible)graph.Close(false);await opened;}
        }
        await Edit(false);
        var canceled=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(canceled is null||!sourceBytes.SequenceEqual(canceled.Bytes))throw new Exception("Objective cancel changed graph bytes");
        await Edit(true);
        var finishGraph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Objective victory graph missing");
        var nodes=finishGraph.Document.Nodes;
        if(!nodes.Any(n=>n.Id==startText&&SceneGraphDraft.ReadValue(n,"text")==startMessage)||
            !nodes.Any(n=>n.Id==exitText&&SceneGraphDraft.ReadValue(n,"text")==exitMessage)||
            source.Document.Connections.Any(edge=>!finishGraph.Document.Connections.Any(e=>e.Id==edge.Id&&e.FromNodeId==edge.FromNodeId&&e.ToNodeId==edge.ToNodeId))||
            nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt))
            throw new Exception("Objective overwrote existing flow or wrote shared session state");
        var confirmed=new SceneGraphDraft(finishGraph.Document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene));
        var unchanged=confirmed.Document;
        Guid authoredEntry=confirmed.AttachObjectiveGate(gate,outcome with {Threshold=9});
        if(!ReferenceEquals(confirmed.Document,unchanged)||confirmed.Find(authoredEntry)?.NodeTypeId!=GraphNodeTypes.TriggerEnter)
            throw new Exception("Objective rewrote an existing enter handler");
        // Source graph's other events retain their exact topology, and the gate does not write new keys.
        var empty=new GraphSessionState();
        var instance=finishGraph.Compiled.Instantiate(session:empty);instance.Start();
        var rejected=instance.Enter(gate.Id);
        if(rejected.Message!=outcome.FailurePrefix+"0"||rejected.Commands.Length!=0||empty.Count!=0)
            throw new Exception("Unset objective must show zero without creating a key");

        // Separate scene: select another scene UUID for success. Invalid mode, target, key or existing broken flow cannot change history.
        catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var draft=SceneGraphDraft.Create("Transition condition",ProjectService.GraphTriggers(portalScene),
            ProjectService.GraphSceneTargets(portalScene,catalog),ProjectService.GraphEntities(portalScene));
        var portalOptions=outcome with {Action=ObjectiveGateAction.ChangeScene,Destination=destination.SceneId};
        var originalDraft=draft.Document;
        foreach(var invalid in new[]{portalOptions with {Destination=null},portalOptions with {Destination=portalScene.SceneId},
            portalOptions with {Destination=Guid.NewGuid()},portalOptions with {Threshold=0},portalOptions with {Threshold=1_000_001},
            portalOptions with {CounterKey=CollectibleScriptSettings.FlagKey(portalGate.Id)}})
        {
            try{draft.AttachObjectiveGate(portalGate,invalid);throw new Exception("Invalid objective configuration attached");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Invalid objective config changed graph");
        }
        var invalidGraph=new SceneGraphDraft(originalDraft,ProjectService.GraphTriggers(portalScene),
            ProjectService.GraphSceneTargets(portalScene,catalog),ProjectService.GraphEntities(portalScene));
        invalidGraph.AddNode(GraphNodeTypes.Message,100,900); // Deliberately missing outgoing edge.
        var invalidSnapshot=invalidGraph.Document;
        try{invalidGraph.AttachObjectiveGate(portalGate,portalOptions);throw new Exception("Objective attached to incomplete existing graph");}
        catch(GraphDiagnosticException){}
        if(!ReferenceEquals(invalidGraph.Document,invalidSnapshot))throw new Exception("Failed compile changed original graph");

        draft.AttachObjectiveGate(portalGate,portalOptions);
        var portalDocument=draft.Document;
        draft.Undo(false);if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Objective transition insertion not atomic");
        draft.Undo(true);if(!ReferenceEquals(draft.Document,portalDocument))throw new Exception("Objective transition redo identity");
        var portalGraph=await ProjectService.SaveSceneGraphAsync(project,portalScene,portalDocument,null);

        EngineRuntimeService Start(ForgeSceneManifest level,CompiledGraph graph,GraphSessionState? state=null,string? projectDirectory=null)
        {
            var control=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(projectDirectory??directory,level.Entities,level.Entities.Single(e=>e.Id==control.Id),control.Speed,
                SceneMovementKeys.Read(level),graph:graph,hud:SceneHud.Read(level),session:state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int key,int ticks)
        {
            world.SetMovementKey(key,true);
            for(int i=0;i<ticks&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();
            world.SetMovementKey(key,false);
        }
        GraphSessionState shared;
        using(var world=Start(scene,finishGraph.Compiled))
        {
            if(world.LogicStatus!=startMessage)throw new Exception("Objective displaced authored Start");
            Move(world,3,100);
            if(world.GameEnded||world.PendingScene.HasValue||world.LogicStatus!=outcome.FailurePrefix+"0"||world.SessionState.Count!=0||
                world.ReadHudValue(binding)!=0)throw new Exception("Objective allowed empty shared counter");
            world.SessionState.TryWrite(count,4);world.Step();
            if(world.GameEnded||world.LogicStatus!=outcome.FailurePrefix+"0")throw new Exception("Objective retriggered while standing in zone");
            Move(world,1,100);if(world.LogicStatus!=exitMessage)throw new Exception("Objective displaced authored Exit");
            Move(world,3,100);
            if(world.GameEnded||world.LogicStatus!=outcome.FailurePrefix+"4"||world.SessionState.Read(count)!=4)
                throw new Exception("Objective accepted partial progress");
            world.SessionState.TryWrite(count,5);world.Step();
            if(world.GameEnded)throw new Exception("Objective completed without fresh entry");
            Move(world,1,100);Move(world,3,100);
            if(!world.GameWon||world.GameLost||world.PendingScene.HasValue||world.SessionState.Read(count)!=5||
                world.ReadHudValue(binding)!=5||world.LogicStatus!=EditorLocalization.Get("ScriptObjectiveReached"))
                throw new Exception("Objective equality victory or shared count changed");
            shared=world.SessionState;
        }
        using(var locked=Start(portalScene,portalGraph.Compiled))
        {
            locked.SessionState.TryWrite(count,4);Move(locked,3,100);
            if(locked.GameEnded||locked.PendingScene.HasValue||locked.LogicStatus!=portalOptions.FailurePrefix+"4"||
                locked.SessionState.Read(count)!=4)throw new Exception("Conditional portal allowed insufficient shared progress");
        }
        shared.TryWrite(count,6);
        using(var passed=Start(portalScene,portalGraph.Compiled,shared))
        {
            Move(passed,3,100);
            if(passed.PendingScene!=destination.SceneId||passed.GameEnded||passed.SessionState.Read(count)!=6)
                throw new Exception("Conditional portal overshoot/target or shared count changed");
        }

        // Copying a scene remaps only its gate entity, not the intentionally shared counter or selected destination UUID.
        var copied=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(portalScene.SceneFilePath),"Objective gate copy");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copied)??throw new Exception("Copied objective graph missing");
        var copiedGate=copied.Entities.Single(e=>e.Name==portalGate.Name);
        var copiedEnter=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter);
        var copiedCondition=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt);
        var copiedTarget=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ChangeScene);
        if(copiedGate.Id==portalGate.Id||SceneGraphDraft.ReadId(copiedEnter,"entity_id")!=copiedGate.Id||
            SceneGraphDraft.ReadValue(copiedCondition,"key")!=count||SceneGraphDraft.ReadId(copiedTarget,"scene_id")!=destination.SceneId)
            throw new Exception("Objective duplicate target or shared key changed");
        using(var copyWorld=Start(copied,copiedGraph.Compiled,shared))
        {
            Move(copyWorld,3,100);
            if(copyWorld.PendingScene!=destination.SceneId||copyWorld.SessionState.Read(count)!=6)
                throw new Exception("Copied objective gate broken");
        }

        // The same ordinary graph, its full scene catalog and exact target are packaged in Data.
        string runtime=Path.Combine(root.FullName,"ObjectiveRuntimeFixture"), parent=Path.Combine(root.FullName,"ObjectiveExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,portalScene,portalScene.SceneId);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedCatalog=await _projectService.LoadSceneCatalogAsync(exported);
        var exportedPortal=exportedCatalog.Single(s=>s.SceneId==portalScene.SceneId);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedPortal)??throw new Exception("Exported objective graph missing");
        if(exported.DefaultScene!=portalScene.SceneId||!exportedCatalog.Any(s=>s.SceneId==destination.SceneId))
            throw new Exception("Exported conditional portal target missing");
        using(var exportedWorld=Start(exportedPortal,exportedGraph.Compiled,shared,projectDirectory:data))
        {
            Move(exportedWorld,3,100);
            if(exportedWorld.PendingScene!=destination.SceneId||exportedWorld.SessionState.Read(count)!=6)
                throw new Exception("Exported conditional portal broken");
        }
        var finishDisk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var portalDisk=await ProjectService.ReadSceneGraphSourceAsync(project,portalScene);
        if(finishDisk is null||portalDisk is null||!finishGraph.Bytes.SequenceEqual(finishDisk.Bytes)||!portalGraph.Bytes.SequenceEqual(portalDisk.Bytes))
            throw new Exception("Objective runtime/export changed authored graphs");
    }
}
