using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author real consumable inputs and prove that only successful use spends shared inventory.</summary>
    private async Task VerifyConsumableRecipeAsync(DirectoryInfo root)
    {
        const string count="Inventory.Medkits";
        var project=await _projectService.CreateAsync(root.FullName,"Consumable medkit");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string asset="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,asset));
        var scene=await _projectService.LoadMainSceneAsync(project);
        var nextScene=await _projectService.CreateSceneAsync(project,"Second medkit room");
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action,int amount=25)=>SceneBox2D.Write(Object(name,x),
            new SceneBox2D(8,20,IsTrigger:true,TriggerAction:action,TriggerAmount:amount));
        var player=SceneBox2D.Write(Object("Actor",0),new SceneBox2D(4,4));
        var medkits=SceneBox2D.Write(ForgeSceneSprite2D.Write(Object("Medkit pack",40),asset),new SceneBox2D(8,20,IsTrigger:true));
        var damage=Zone("Damage",100,4,60);
        var checkpoint=Zone("Checkpoint",160,6);
        var damage2=Zone("Damage again",220,4,20);
        var portal=SceneBox2D.Write(Object("Portal",300),new SceneBox2D(8,20,IsTrigger:true,TriggerAction:7,TargetScene:nextScene.SceneId));
        var player2=SceneBox2D.Write(Object("Second actor",0),new SceneBox2D(4,4));
        var damage3=Zone("Second damage",40,4,30);
        HudBinding binding=new(){Source=HudValueSource.SessionInt,SessionKey=count};
        HudButton HudAction(string text,double x)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=x,OffsetY=42,
            Width=130,Height=35,FontSize=14,Color="#FFFFFF",Background="#205040"};
        var occupied=HudAction("Use",10);
        var available=HudAction("Use",170); // Same label, but only the exact unbound UUID may be attached.
        var nextButton=HudAction("Use medkit",10);
        HudDocument Hud(params HudButton[] buttons)=>new(){Version=1,Buttons=buttons,Texts=[
            new HudText{Id=Guid.NewGuid(),Text="Medkits: ",Anchor=HudAnchor.TopLeft,OffsetX=6,OffsetY=6,Width=200,Height=30,
                FontSize=16,Color="#FFFFFF",Binding=binding}]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,medkits,damage,checkpoint,damage2,portal]}),Hud(occupied,available));
        nextScene=SceneHud.Write(new ScenePlayer(player2.Id,60).Write(nextScene with{Entities=[player2,damage3]}),Hud(nextButton));
        await _projectService.SaveSceneAsync(project,scene);
        await _projectService.SaveSceneAsync(project,nextScene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft NewDraft(ForgeSceneManifest level)=>SceneGraphDraft.Create("Using inventory",ProjectService.GraphTriggers(level),
            ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),
            ProjectService.GraphHudElements(level));
        var initial=NewDraft(scene);
        initial.AttachPersistentCollectible(medkits,new(count,7,"Medkits: "));
        void Bind(string type,string key,Guid? button,double y)
        {
            var entry=initial.AddNode(type,40,y);initial.SetProperties(entry,key,button,0);
            var msg=initial.AddNode(GraphNodeTypes.Message,320,y);initial.SetProperties(msg,"Original input",null,0);
            var end=initial.AddNode(GraphNodeTypes.End,600,y);initial.Connect(entry,"out",msg);initial.Connect(msg,"out",end);
        }
        Bind(GraphNodeTypes.KeyDown,"R",null,1600);Bind(GraphNodeTypes.KeyUp,"J",null,1840);
        Bind(GraphNodeTypes.UiClick,"",occupied.Id,2080);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var sourceBytes=source.Bytes.ToArray();
        var options=new ConsumableRecipeSettings(count,2,25,"H",available.Id);

        var untouched=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene));
        var original=untouched.Document;
        foreach(var invalid in new[]{options with {Key="W"},options with{Key="R"},options with{Key="J"},
            options with{Key="Space"},options with{Button=occupied.Id},options with{Button=Guid.NewGuid()},
            options with{Key=null,Button=null},options with{Cost=0},options with{Healing=101},
            options with{CounterKey=CollectibleScriptSettings.FlagKey(medkits.Id)}})
        {
            try{untouched.InsertConsumableRecipe(scene,invalid);throw new Exception("Invalid or occupied consumable input accepted");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(untouched.Document,original))throw new Exception("Rejected consumable changed graph");
        }
        var invalidGraph=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene));
        invalidGraph.AddNode(GraphNodeTypes.Message,800,2300);
        var broken=invalidGraph.Document;
        try{invalidGraph.InsertConsumableRecipe(scene,options);throw new Exception("Consumable accepted incomplete existing graph");}
        catch(GraphDiagnosticException){}
        if(!ReferenceEquals(invalidGraph.Document,broken))throw new Exception("Failed consumable compile changed original");
        try{untouched.InsertConsumableRecipe(new ScenePlayer(null,60).Write(scene),options);throw new Exception("Consumable accepted scene without a designated player");}
        catch(InvalidOperationException){}

        // Real graph-recipe modal: preview exact shared key, eligible inputs, both sources, cancel and apply.
        await ShowProjectAsync(project);
        scene = _currentScene!; // The fixture now uses the acquired scene after its explicit setup write.
        var graph=new GraphEditorWindow(_currentProject!,scene,new SceneGraphSource(source.Document,source.Bytes),catalog);
        var graphOpened=graph.ShowDialog<bool>(this);
        Button MainButton(string label)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(label));
        async Task Configure(bool insert)
        {
            MainButton("GraphRecipes").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Window? window=null;
            for(int i=0;i<100&&window is null;i++)
            {window=graph.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GraphRecipes"));if(window is null)await Task.Delay(20);}
            if(window is null)throw new Exception("Consumable recipe configuration modal missing");
            T Find<T>(string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Find<ComboBox>("GraphRecipeChoice").SelectedIndex=3;await Task.Delay(60);
                var resource=Find<TextBox>("GraphConsumableCounter");var cost=Find<TextBox>("GraphConsumableCost");
                var heal=Find<TextBox>("GraphConsumableHealing");var key=Find<ComboBox>("GraphConsumableKey");
                var button=Find<ComboBox>("GraphConsumableButton");var suggestions=Find<ComboBox>("GraphConsumableSuggestions");
                var apply=Find<Button>("GraphRecipeInsert");var preview=Find<TextBlock>("GraphConsumablePreview");
                if(!resource.IsVisible||resource.Text!=count||cost.Text!="1"||heal.Text!="25"||key.SelectedItem?.ToString()!="H"||
                    !apply.IsEnabled||suggestions.Items.Count!=1||button.Items.Count!=2||
                    key.Items.Cast<object>().Any(o=>o.ToString() is "W" or "A" or "S" or "D" or "R" or "J" or "Space"))
                    throw new Exception("Consumable initial choices include occupied or movement inputs");
                resource.Text=CollectibleScriptSettings.FlagKey(medkits.Id);await Task.Delay(60);
                if(apply.IsEnabled)throw new Exception("Consumable private key accepted");
                suggestions.SelectedIndex=0;await Task.Delay(60);
                if(resource.Text!=count||!apply.IsEnabled)throw new Exception("Consumable shared key suggestion failed");
                cost.Text="0";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Zero-cost consumable accepted");
                cost.Text="2";heal.Text="101";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Oversized heal accepted");
                heal.Text="25";key.SelectedIndex=0;await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Consumable with no input accepted");
                key.SelectedItem=key.Items.Cast<object>().Single(o=>o.ToString()=="H");
                button.SelectedItem=button.Items.Cast<object>().Single(o=>o.ToString()?.Contains(available.Id.ToString("D"),StringComparison.Ordinal)==true);
                await Task.Delay(60);
                if(!apply.IsEnabled||preview.Text?.Contains(count,StringComparison.Ordinal)!=true||
                    preview.Text?.Contains(available.Id.ToString("D"),StringComparison.Ordinal)!=true)
                    throw new Exception("Consumable preview omitted counter or exact button UUID");
                Find<Button>(insert?"GraphRecipeInsert":"GraphRecipeCancel").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                for(int i=0;i<100&&window.IsVisible;i++)await Task.Delay(20);
                if(window.IsVisible)throw new Exception("Consumable modal did not close");
                await Task.Delay(80);
            }
            finally{if(window.IsVisible)window.Close();}
        }
        try
        {
            await Task.Delay(100);
            await Configure(false);
            if(MainButton("GraphUndo").IsEnabled)throw new Exception("Canceled consumable draft changed graph history");
            var before=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(before is null||!sourceBytes.SequenceEqual(before.Bytes))throw new Exception("Canceled consumable changed saved graph");
            await Configure(true);
            var undo=MainButton("GraphUndo");var redo=MainButton("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Consumable did not insert editable graph");
            var draftDisk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(draftDisk is null||!sourceBytes.SequenceEqual(draftDisk.Bytes))throw new Exception("Consumable inserted directly into saved graph");
            undo.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));await Task.Delay(60);
            if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Consumable insertion not one undo step");
            redo.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));await Task.Delay(60);
            if(!undo.IsEnabled)throw new Exception("Consumable redo unavailable");
            MainButton("SaveNow").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            if(await Task.WhenAny(graphOpened,Task.Delay(5000))!=graphOpened||!await graphOpened)
                throw new Exception("Consumable did not save through graph editor");
        }
        finally{if(graph.IsVisible)graph.Close(false);await graphOpened;}
        var compiled=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Consumable graph missing after save");
        var nodes=compiled.Document.Nodes;
        if(source.Document.Connections.Any(edge=>!compiled.Document.Connections.Any(e=>e.Id==edge.Id&&e.FromNodeId==edge.FromNodeId&&e.ToNodeId==edge.ToNodeId))||
            nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&SceneGraphDraft.ReadValue(n,"key")=="H")!=1||
            nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==available.Id)!=1)
            throw new Exception("Consumable overwrote authored inputs or failed to attach both");
        var already=new SceneGraphDraft(compiled.Document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene));
        var alreadyDocument=already.Document;
        try{already.InsertConsumableRecipe(scene,options);throw new Exception("Occupied consumable inputs replaced");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(already.Document,alreadyDocument))throw new Exception("Existing consumable handler was changed");

        // A missing key is read-only zero; a dead-player snapshot and a faulted event cannot spend or heal.
        var empty=new GraphSessionState();
        var instance=compiled.Compiled.Instantiate(session:empty);instance.Start(new GraphGameSnapshot(50,0,0));
        var failed=instance.KeyChanged("H",true,GraphCompiler.MaxNodes,new GraphGameSnapshot(50,0,0));
        if(failed.Commands.Length!=0||failed.Message!=options.MissingPrefix+"0"||empty.Count!=0)
            throw new Exception("Unset medkit supply created an entry or healed");
        var dead=new GraphSessionState();dead.TryWrite(count,4);
        instance=compiled.Compiled.Instantiate(session:dead);instance.Start(new GraphGameSnapshot(0,0,0));
        failed=instance.KeyChanged("H",true,GraphCompiler.MaxNodes,new GraphGameSnapshot(0,0,0));
        if(failed.Commands.Length!=0||dead.Read(count)!=4||failed.Message!=EditorLocalization.Get("GraphConsumableNotLiving"))
            throw new Exception("Dead actor consumed a medkit");
        var rollbackState=new GraphSessionState();rollbackState.TryWrite(count,2);
        instance=compiled.Compiled.Instantiate(session:rollbackState);instance.Start(new GraphGameSnapshot(50,0,0));
        try{instance.KeyChanged("H",true,8,new GraphGameSnapshot(50,0,0));throw new Exception("Consumable budget test did not fault");}
        catch(GraphDiagnosticException){}
        if(rollbackState.Read(count)!=2)throw new Exception("Faulted consumable event left a partial spend");

        var nextDraft=NewDraft(nextScene);
        var secondOptions=new ConsumableRecipeSettings(count,1,25,null,nextButton.Id);
        nextDraft.InsertConsumableRecipe(nextScene,secondOptions); // HUD-only input in another scene.
        var nextGraph=await ProjectService.SaveSceneGraphAsync(project,nextScene,nextDraft.Document,null);
        EngineRuntimeService Start(ForgeSceneManifest level,CompiledGraph logic,GraphSessionState? state=null,PreviewCheckpoint? saved=null,string? projectDirectory=null)
        {
            var control=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(projectDirectory??directory,level.Entities,level.Entities.Single(e=>e.Id==control.Id),control.Speed,
                SceneMovementKeys.Read(level),saved,logic,SceneHud.Read(level),state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int key,int ticks)
        {
            world.SetMovementKey(key,true);
            for(int i=0;i<ticks&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();
            world.SetMovementKey(key,false);
        }
        static void Press(EngineRuntimeService world)
        {
            if(!world.SetGraphKey("H",true))throw new Exception("Consumable key not bound");
            world.Step();
        }
        static void Release(EngineRuntimeService world){world.SetGraphKey("H",false);world.Step();}
        static void Click(EngineRuntimeService world,Guid id)
        {if(!world.QueueHudClick(id))throw new Exception("Consumable HUD input not bound");world.Step();}
        PreviewCheckpoint savedProgress;
        GraphSessionState carried;
        using(var world=Start(scene,compiled.Compiled))
        {
            Press(world);if(world.PlayerHealth!=100||world.SessionState.Count!=0||world.LogicStatus!=EditorLocalization.Get("GraphConsumableFullHealth"))
                throw new Exception("Full health consumed an unset item");
            Release(world);Move(world,3,50);
            if(world.SessionState.Read(count)!=7||world.PlayerHealth!=100||world.ReadHudValue(binding)!=7)throw new Exception("Medkit pack pickup");
            Click(world,available.Id);
            if(world.PlayerHealth!=100||world.SessionState.Read(count)!=7)throw new Exception("Full health wasted a collected medkit");
            Move(world,3,70);
            if(world.PlayerHealth!=40)throw new Exception("Initial damage missing");
            Press(world);
            if(world.PlayerHealth!=65||world.SessionState.Read(count)!=5)throw new Exception("Physical key medkit use");
            // OS repeats do not create another press; release is a separate edge.
            world.SetGraphKey("H",true);world.Step();world.SetGraphKey("H",true);world.Step();
            if(world.PlayerHealth!=65||world.SessionState.Read(count)!=5)throw new Exception("Held key repeatedly used medkits");
            Release(world);Move(world,3,50);
            savedProgress=world.CaptureCheckpoint()??throw new Exception("Medkit checkpoint missing");
            if(savedProgress.SharedState?.Read(count)!=5)throw new Exception("Medkit checkpoint omitted inventory");
            // Separate actual UI edges in the same fixed tick use a fresh health snapshot each time.
            if(!world.QueueHudClick(available.Id)||!world.QueueHudClick(available.Id)||!world.QueueHudClick(available.Id))
                throw new Exception("Medkit HUD events not queued");
            world.Step();
            if(world.PlayerHealth!=100||world.SessionState.Read(count)!=1||world.ReadHudValue(binding)!=1||
                world.LogicStatus!=EditorLocalization.Get("GraphConsumableFullHealth"))
                throw new Exception("Multi-click heal cap spent too many medkits");
            Move(world,3,65);
            if(world.PlayerHealth!=80)throw new Exception("Second damage missing");
            Press(world);
            if(world.PlayerHealth!=80||world.SessionState.Read(count)!=1||world.LogicStatus!=options.MissingPrefix+"1")
                throw new Exception("Insufficient supply changed health or count");
            Release(world);Move(world,3,100);
            if(world.PendingScene!=nextScene.SceneId||world.GameEnded)throw new Exception("Medkit scene portal missing");
            carried=world.SessionState;
        }
        using(var second=Start(nextScene,nextGraph.Compiled,carried))
        {
            if(second.SessionState.Read(count)!=1||second.PlayerHealth!=100)throw new Exception("Medkit shared inventory not carried to next scene");
            Move(second,3,50);Click(second,nextButton.Id);
            if(second.PlayerHealth!=95||second.SessionState.Read(count)!=0)throw new Exception("HUD-only exact-price medkit in second scene");
            Click(second,nextButton.Id);
            if(second.PlayerHealth!=95||second.SessionState.Read(count)!=0)throw new Exception("Empty inventory healed in second scene");
        }
        using(var restored=Start(scene,compiled.Compiled,saved:savedProgress))
        {
            if(restored.SessionState.Read(count)!=5||restored.PlayerHealth!=100||carried.Read(count)!=0)
                throw new Exception("Checkpoint did not restore independent prior medkit quantity");
            Move(restored,3,100);Click(restored,available.Id);
            if(restored.PlayerHealth!=100||restored.SessionState.Read(count)!=3||carried.Read(count)!=0)
                throw new Exception("Medkit use after checkpoint rollback");
        }

        string runtime=Path.Combine(root.FullName,"ConsumableRuntimeFixture"),parent=Path.Combine(root.FullName,"ConsumableExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene)??throw new Exception("Exported medkit graph missing");
        using(var world=Start(exportedScene,exportedGraph.Compiled,projectDirectory:data))
        {
            Move(world,3,120);Press(world);
            if(world.PlayerHealth!=65||world.SessionState.Read(count)!=5||world.ReadHudValue(binding)!=5)
                throw new Exception("Exported medkit use differs from editable graph");
        }
        var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(disk is null||!compiled.Bytes.SequenceEqual(disk.Bytes))throw new Exception("Medkit runtime/export changed authored graph");
    }
}
