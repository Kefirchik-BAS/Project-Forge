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
        // A visible human label is only metadata: both same-name objects select different exact keys.
        var duplicate=wall with{Id=Guid.NewGuid()};
        var usages=SceneSessionKeyCatalog.Collect(draft.Document,SceneHud.Read(scene),[wall,duplicate]);
        if(usages.Length!=2||usages.Any(u=>u.Caption is null||!u.Caption.Contains("["))||
            usages.Select(u=>u.Caption).Distinct().Count()!=2)throw new Exception("Damage key captions are ambiguous.");
        var input=new TextBox();var picker=new SessionKeyPicker("DamageKeyTest",input);picker.RefreshKeys(usages);
        picker.SelectedIndex=Array.FindIndex(usages,u=>u.Key==damage);
        if(input.Text!=damage||usages.Any(u=>u.Key==latch))throw new Exception("Picker failed to select exact public damage key.");
        var compiled=GraphCompiler.Compile(draft.Document,sceneEntities:ProjectService.GraphEntities(scene));
        // The private latch cannot be written with an ordinary graph command.
        var write=draft.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt);
        var invalid=draft.Document with{Nodes=draft.Document.Nodes.Select(n=>n.Id==write.Id?n with{
            Properties=new(n.Properties){["key"]=System.Text.Json.JsonSerializer.SerializeToElement(latch)}}:n).ToArray()};
        try{GraphCompiler.Compile(invalid);throw new Exception("Private destruction latch was authorable.");}
        catch(GraphDiagnosticException){}
        var full=GraphSessionState.FromValues(Enumerable.Range(0,63).Select(i=>new KeyValuePair<string,int>("Full."+i,0)));
        try{using var rejected=EngineRuntimeService.StartScene(directory,scene.Entities,player,120,"WASD",session:full);
            throw new Exception("Insufficient session capacity was not rejected.");}
        catch(InvalidDataException){if(full.Count!=63)throw new Exception("Capacity rejection partially reserved damage keys.");}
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
                if(Snapshot(wall.Id).Visible||world.PreviewGeometry(Snapshot(wall.Id)) is not null||world.SessionState.Read(latch)!=1)
                    throw new Exception("Actual destruction failed.");
                Press("R");world.SetPreviewVisibility(wall.Id,true);
                if(Snapshot(wall.Id).Visible||world.SessionState.Read(damage)!=0||world.SessionState.Read(latch)!=1)
                    throw new Exception("Destruction was not one-way.");
                Walk(150);
                double x=Snapshot(actor.Id).Transform.PositionX;
                if(x<120||x>141||world.CaptureCheckpoint() is not {} captured||captured.Zone!=checkpoint.Id||
                    captured.SharedState?.Read(latch)!=1)
                    throw new Exception("Removed obstacle still blocks or ordinary obstacle/checkpoint did not work: "+x);
                saved=captured;
            }
            using(var restored=EngineRuntimeService.StartScene(directory,entities,actor,120,"WASD",checkpoint:saved,graph:compiled))
            {
                var broken=restored.CaptureSnapshot().Single(e=>e.Id==wall.Id);
                if(broken.Visible||restored.PreviewGeometry(broken) is not null||restored.SessionState.Read(latch)!=1)
                    throw new Exception("Restored game resurrected destroyed obstacle.");
            }
        }
        if(CollectibleScriptSettings.RemapFlag(damage,new Dictionary<Guid,Guid>{{wall.Id,ordinary.Id}})!=SceneBreakable2D.DamageKey(ordinary.Id))
            throw new Exception("Copied damage key was not remapped.");
    }
}
