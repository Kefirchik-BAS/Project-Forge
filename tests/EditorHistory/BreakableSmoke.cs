using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Actual authoring window, compiled graph damage and movement through a removed solid in both physics paths.</summary>
    private async Task VerifyBreakableAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Breakable obstacles");
        // A full legal initial-state manifest uses exactly half of the expanded session.
        var maxSeed=Enumerable.Range(0,ForgeSessionDefaults.MaxEntries).Select(i=>new ForgeSessionDefault("Test."+i,i)).ToArray();
        var seeded=ForgeSessionDefaults.CreateSession(project with {SessionDefaults=maxSeed});
        if(seeded is null||seeded.Count!=ForgeSessionDefaults.MaxEntries||seeded.Read(maxSeed[^1].Key)!=maxSeed[^1].Value)
            throw new Exception("Maximum valid initial values were not created.");
        try{ForgeSessionDefaults.Validate(maxSeed.Append(new ForgeSessionDefault("Test.Overflow",0)).ToArray());
            throw new Exception("Initial values above half of the session were accepted.");}
        catch(InvalidDataException){}
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/breakable.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,asset));
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},
            new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",-80),new SceneBox2D(8,8,Gravity:0));
        var wall=SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Breakable",0),asset),new SceneBox2D(20,60));
        var ordinary=SceneBox2D.Write(Entity("Solid",150),new SceneBox2D(20,60));
        var checkpoint=SceneBox2D.Write(Entity("Save",100),new SceneBox2D(16,60,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,120).Write(scene with{Entities=[player,wall,ordinary,checkpoint]});
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);RefreshHierarchy(wall.Id);
        var authoring=OpenObjectBreakableAsync(_currentScene!,_currentScene!.Entities.Single(e=>e.Id==wall.Id));
        BreakableWindow? dialog=null;
        for(int i=0;i<60&&dialog is null;i++){await Task.Delay(50);dialog=OwnedWindows.OfType<BreakableWindow>().SingleOrDefault(w=>w.IsVisible);}
        if(dialog is null)throw new Exception("Breakable wizard not found");
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Find<TextBox>("BreakableDurability").Text="6";
        if(Find<TextBox>("BreakableDamageKey").Text!=SceneBreakable2D.DamageKey(wall.Id))throw new Exception("Wrong damage key");
        CaptureTestWindow(dialog,"breakable-authoring");
        Find<Button>("BreakableApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await authoring;
        if(SceneBreakable2D.Read(_currentScene!.Entities.Single(e=>e.Id==wall.Id)) is not {Durability:6})throw new Exception("Wizard did not commit durability");
        await _projectService.SaveSceneAsync(project,_currentScene!);
        scene=await _projectService.LoadMainSceneAsync(project);
        wall=scene.Entities.Single(e=>e.Id==wall.Id);
        if(SceneBreakable2D.Read(wall) is not {Durability:6})throw new Exception("Breakable property not persisted");
        // Open the real shortcut, verify the selected exact event, undo once and close without a graph write.
        await ShowProjectAsync(project);RefreshHierarchy(wall.Id);
        var reactionTask=OpenObjectBreakableAsync(_currentScene!,_currentScene!.Entities.Single(e=>e.Id==wall.Id));
        BreakableWindow? reactionDialog=null;
        for(int i=0;i<60&&reactionDialog is null;i++){await Task.Delay(50);reactionDialog=OwnedWindows.OfType<BreakableWindow>().SingleOrDefault(w=>w.IsVisible);}
        if(reactionDialog is null)throw new Exception("Reaction wizard not found");
        reactionDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="BreakableApplyEvent").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        GraphEditorWindow? graphWindow=null;GraphNode? chosen=null;
        for(int i=0;i<100&&chosen is null;i++)
        {
            await Task.Delay(50);graphWindow=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible);
            if(graphWindow is not null)
            {
                var state=graphWindow.GraphCloseStateForSmoke();
                chosen=state.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&
                    SceneGraphDraft.ReadValue(n,"key")==SceneBreakable2D.LatchKey(wall.Id)&&state.Selected==n.Id);
            }
        }
        if(graphWindow is null||chosen is null||SceneGraphDraft.ReadValue(chosen,"change_direction")!="3"||
            SceneGraphDraft.ReadValue(chosen,"watch_threshold")!="1")throw new Exception("Wizard did not open the exact destruction reaction.");
        CaptureTestWindow(graphWindow,"breakable-reaction");
        graphWindow.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GraphUndoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(graphWindow.GraphCloseStateForSmoke().Document.Nodes.Any(n=>n.Id==chosen.Id))throw new Exception("Shortcut was not one undo.");
        graphWindow.Close();
        await reactionTask;
        if(await ProjectService.ReadSceneGraphSourceAsync(project,scene) is not null)throw new Exception("Opening reaction wrote graph without save.");
        var draft=SceneGraphDraft.Create("Damage",[]);
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        string damage=SceneBreakable2D.DamageKey(wall.Id),latch=SceneBreakable2D.LatchKey(wall.Id);
        void Action(string key,string operation,int value, int y)
        {
            Guid trigger=draft.AddNode(GraphNodeTypes.KeyDown,0,y);draft.SetProperties(trigger,key,null,0);
            Guid command=draft.AddNode(GraphNodeTypes.CommandSessionInt,300,y);draft.SetProperties(command,damage,null,value,sessionOperation:operation);
            draft.Connect(trigger,"out",command);draft.Connect(command,"out",end);
        }
        Action("P","add",2,250);Action("R","set",0,500);
        var beforeReaction=draft.Document;
        Guid reaction=draft.EnsureBreakableEvent(scene,wall.Id,0,800,540);
        var reactionDoc=draft.Document;
        draft.Undo(false);
        if(!ReferenceEquals(draft.Document,beforeReaction))throw new Exception("Reaction creation was not one undo.");
        draft.Undo(true);
        if(!ReferenceEquals(draft.Document,reactionDoc)||draft.EnsureBreakableEvent(scene,wall.Id,0,800,540)!=reaction||
            !ReferenceEquals(draft.Document,reactionDoc))throw new Exception("Reaction opening duplicated the event.");
        const string rewardKey="Reward.Destroyed";
        Guid reactionEnd=draft.Document.Connections.Single(e=>e.FromNodeId==reaction).ToNodeId;
        Guid reward=draft.AddNode(GraphNodeTypes.CommandSessionInt,300,800);
        draft.SetProperties(reward,rewardKey,null,1,sessionOperation:"add");
        draft.Connect(reaction,"out",reward);draft.Connect(reward,"out",reactionEnd);
        // A visible human label is only metadata: both same-name objects select different exact keys.
        var duplicate=wall with{Id=Guid.NewGuid()};
        var usages=SceneSessionKeyCatalog.Collect(draft.Document,SceneHud.Read(scene),[wall,duplicate]);
        var damageUsages=usages.Where(u=>u.Key.StartsWith(SceneBreakable2D.DamagePrefix,StringComparison.Ordinal)).ToArray();
        if(damageUsages.Length!=2||damageUsages.Any(u=>u.Caption is null||!u.Caption.Contains("["))||
            damageUsages.Select(u=>u.Caption).Distinct().Count()!=2)throw new Exception("Damage key captions are ambiguous.");
        var input=new TextBox();var picker=new SessionKeyPicker("DamageKeyTest",input);picker.RefreshKeys(usages);
        picker.SelectedIndex=Array.FindIndex(usages,u=>u.Key==damage);
        if(input.Text!=damage||usages.Any(u=>u.Key==latch))throw new Exception("Picker failed to select exact public damage key.");
        var watchers=SceneSessionKeyCatalog.DestructionEvents(scene);
        if(watchers.Length!=1||watchers[0].Key!=latch)throw new Exception("Destruction key missing from dedicated event choices.");
        var compiled=GraphCompiler.Compile(draft.Document,sceneEntities:ProjectService.GraphEntities(scene),sceneDestructionTargets:ProjectService.GraphDestructionTargets(scene));
        // The private latch cannot be written with an ordinary graph command.
        var write=draft.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt);
        var invalid=draft.Document with{Nodes=draft.Document.Nodes.Select(n=>n.Id==write.Id?n with{
            Properties=new(n.Properties){["key"]=System.Text.Json.JsonSerializer.SerializeToElement(latch)}}:n).ToArray()};
        try{GraphCompiler.Compile(invalid);throw new Exception("Private destruction latch was authorable.");}
        catch(GraphDiagnosticException){}
        var full=GraphSessionState.FromValues(Enumerable.Range(0,GraphSessionState.MaxKeys-1).Select(i=>new KeyValuePair<string,int>("Full."+i,0)));
        try{using var rejected=EngineRuntimeService.StartScene(directory,scene.Entities,player,120,"WASD",session:full);
            throw new Exception("Insufficient session capacity was not rejected.");}
        catch(InvalidDataException){if(full.Count!=GraphSessionState.MaxKeys-1)throw new Exception("Capacity rejection partially reserved damage keys.");}
        // An ordinary object or incorrect threshold cannot be selected as the one-way destruction event.
        foreach(var changed in new[]{System.Text.Json.JsonSerializer.SerializeToElement(SceneBreakable2D.LatchKey(ordinary.Id)),
            System.Text.Json.JsonSerializer.SerializeToElement(2)})
        {
            string property=changed.ValueKind==System.Text.Json.JsonValueKind.String?"key":"watch_threshold";
            var bad=draft.Document with{Nodes=draft.Document.Nodes.Select(n=>n.Id==reaction?n with{
                Properties=new(n.Properties){[property]=changed}}:n).ToArray()};
            try{GraphCompiler.Compile(bad,sceneDestructionTargets:ProjectService.GraphDestructionTargets(scene));
                throw new Exception("Invalid destruction event accepted.");}
            catch(GraphDiagnosticException){}
        }
        var savedGraph=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        if(savedGraph.Document.Nodes.Length!=draft.Document.Nodes.Length)throw new Exception("Damage graph did not persist");
        bool box2d=Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1";
        foreach(bool native in box2d?new[]{false,true}:new[]{false})
        {
            var actor=SceneBox2D.Write(player,new SceneBox2D(8,8,Dynamic:native,Gravity:0,FixedRotation:true));
            var entities=scene.Entities.Select(e=>e.Id==actor.Id?actor:e).ToArray();
            PreviewCheckpoint saved;
            using(var world=EngineRuntimeService.StartScene(directory,entities,actor,120,"WASD",graph:compiled))
            {
                world.SetPaused(true);world.SetPreviewFocus(true);
                RuntimeEntitySnapshot Snapshot(Guid id)=>world.CaptureSnapshot().Single(e=>e.Id==id);
                void Walk(int ticks){world.SetMovementKey(3,true);for(int i=0;i<ticks;i++)world.Step();world.SetMovementKey(3,false);}
                void Press(string key){if(!world.SetGraphKey(key,true))throw new Exception("Damage event not available");world.Step();world.SetGraphKey(key,false);}
                Walk(75);
                if(Snapshot(actor.Id).Transform.PositionX>-10||!Snapshot(wall.Id).Visible||world.PreviewGeometry(Snapshot(wall.Id)) is null)
                    throw new Exception("Original obstacle did not block player.");
                Press("P");Press("P");
                if(world.SessionState.Read(damage)!=4||!Snapshot(wall.Id).Visible||world.SessionState.Read(latch)!=0)
                    throw new Exception("Partial damage destroyed obstacle early.");
                Press("P");
                if(world.SessionState.Read(rewardKey)!=1)throw new Exception("Actual destruction reaction did not fire at fixed tick.");
                if(Snapshot(wall.Id).Visible||world.PreviewGeometry(Snapshot(wall.Id)) is not null||world.SessionState.Read(latch)!=1)
                    throw new Exception("Actual destruction failed.");
                Press("R");world.SetPreviewVisibility(wall.Id,true);
                if(Snapshot(wall.Id).Visible||world.SessionState.Read(damage)!=0||world.SessionState.Read(latch)!=1)
                    throw new Exception("Destruction was not one-way.");
                Walk(150);
                double x=Snapshot(actor.Id).Transform.PositionX;
                if(x<120||x>141||world.CaptureCheckpoint() is not {} captured||captured.Zone!=checkpoint.Id||
                    captured.SharedState?.Read(latch)!=1||captured.SharedState?.Read(rewardKey)!=1)
                    throw new Exception("Removed obstacle still blocks or ordinary obstacle/checkpoint did not work: "+x);
                saved=captured;
            }
            using(var restored=EngineRuntimeService.StartScene(directory,entities,actor,120,"WASD",checkpoint:saved,graph:compiled))
            {
                var broken=restored.CaptureSnapshot().Single(e=>e.Id==wall.Id);
                restored.SetPaused(true);for(int i=0;i<5;i++)restored.Step();
                if(broken.Visible||restored.PreviewGeometry(broken) is not null||restored.SessionState.Read(latch)!=1||
                    restored.SessionState.Read(rewardKey)!=1)
                    throw new Exception("Restored game resurrected destroyed obstacle.");
            }
        }
        // A Start action causes a real destruction; the first eligible tick publishes its reaction once.
        Guid start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid continuation=draft.Document.Connections.Single(e=>e.FromNodeId==start).ToNodeId;
        Guid startDamage=draft.AddNode(GraphNodeTypes.CommandSessionInt,200,1050);
        draft.SetProperties(startDamage,damage,null,6,sessionOperation:"set");draft.Connect(start,"out",startDamage);draft.Connect(startDamage,"out",continuation);
        var startCompiled=GraphCompiler.Compile(draft.Document,sceneDestructionTargets:ProjectService.GraphDestructionTargets(scene));
        using(var initial=EngineRuntimeService.StartScene(directory,scene.Entities,player,120,"WASD",graph:startCompiled))
        {
            if(initial.CaptureSnapshot().Single(e=>e.Id==wall.Id).Visible||initial.SessionState.Read(rewardKey)!=0)
                throw new Exception("Start did not produce only the physical destruction.");
            initial.SetPaused(true);for(int i=0;i<5;i++)initial.Step();
            if(initial.SessionState.Read(rewardKey)!=1)throw new Exception("Start destruction reaction did not fire exactly once.");
        }
        if(CollectibleScriptSettings.RemapFlag(damage,new Dictionary<Guid,Guid>{{wall.Id,ordinary.Id}})!=SceneBreakable2D.DamageKey(ordinary.Id))
            throw new Exception("Copied damage key was not remapped.");
    }
}
