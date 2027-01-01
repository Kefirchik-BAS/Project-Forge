using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Check the actual modal: valid bounded preview, reserved flag protection, suggestions, cancel and eligibility.</summary>
    private async Task VerifyCollectiblePickerAsync()
    {
        const string shared = "Inventory.Crystals";
        var picker = new TriggerScriptPickerWindow(true, [shared, shared, CollectibleScriptSettings.FlagKey(Guid.NewGuid())]);
        var opened = picker.ShowDialog<TriggerScriptSelection?>(this);
        T Find<T>(string name) where T : Control => picker.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        try
        {
            await Task.Delay(70);
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex = 4;
            await Task.Delay(50);
            var key = Find<TextBox>("TriggerCollectibleCounter"); var amount = Find<TextBox>("TriggerCollectibleAmount");
            var prefix = Find<TextBox>("TriggerCollectiblePrefix"); var apply = Find<Button>("TriggerScriptApply");
            var preview = Find<TextBlock>("TriggerCollectiblePreview"); var suggestions = Find<ComboBox>("TriggerCollectibleSuggestions");
            if (!key.IsVisible || key.Text != "Items.Collected" || !apply.IsEnabled ||
                preview.Text?.Contains("Items.Collected", StringComparison.Ordinal) != true || suggestions.Items.Count != 1)
                throw new Exception("Collectible initial draft or key suggestions");
            key.Text = "bad key"; await Task.Delay(60); if (apply.IsEnabled) throw new Exception("Invalid collectible key accepted");
            key.Text = CollectibleScriptSettings.FlagKey(Guid.NewGuid()); await Task.Delay(60); if (apply.IsEnabled) throw new Exception("Reserved collectible flag accepted as counter");
            suggestions.SelectedIndex = 0; await Task.Delay(60);
            if (key.Text != shared || !apply.IsEnabled) throw new Exception("Collectible suggestion did not fill draft key");
            amount.Text = "0"; await Task.Delay(60); if (apply.IsEnabled) throw new Exception("Collectible zero increment accepted");
            amount.Text = "101"; await Task.Delay(60); if (apply.IsEnabled) throw new Exception("Collectible large increment accepted");
            amount.Text = "3"; prefix.Text = " "; await Task.Delay(60); if (apply.IsEnabled) throw new Exception("Collectible blank prefix accepted");
            prefix.Text = "Кристаллы: "; await Task.Delay(60);
            if (!apply.IsEnabled || preview.Text?.Contains(shared, StringComparison.Ordinal) != true)
                throw new Exception("Collectible valid draft rejected");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (await Task.WhenAny(opened, Task.Delay(5000)) != opened ||
                await opened != new TriggerScriptSelection(4, null, new CollectibleScriptSettings(shared, 3, "Кристаллы: ")))
                throw new Exception("Collectible picker failed explicit apply");
        }
        finally { if (picker.IsVisible) picker.Close(); await opened; }
        picker = new TriggerScriptPickerWindow(false);
        opened = picker.ShowDialog<TriggerScriptSelection?>(this);
        try
        {
            await Task.Delay(70);
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex = 4; await Task.Delay(60);
            if (Find<Button>("TriggerScriptApply").IsEnabled ||
                Find<TextBlock>("TriggerScriptStatus").Text != EditorLocalization.Get("ScriptCollectibleIneligible"))
                throw new Exception("Nonpassive trigger can attach persistent recipe");
            Find<Button>("TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (await Task.WhenAny(opened, Task.Delay(5000)) != opened || await opened is not null)
                throw new Exception("Collectible cancel returned a result");
        }
        finally { if (picker.IsVisible) picker.Close(); await opened; }
    }

    /// <summary>Author a reusable once-per-session item through the catalog and graph; verify immutable edits, runtime and copies.</summary>
    private async Task VerifyCollectibleRecipeAsync(DirectoryInfo root,bool guidedOnly=false)
    {
        if(!guidedOnly)await VerifyCollectiblePickerAsync();
        const string count = "Inventory.Crystals", preserved = "Original.Start";
        var project = await _projectService.CreateAsync(root.FullName, "Collectible recipe");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string asset = "Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory, "Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"), Path.Combine(directory, asset));
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name, double x) => ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name=name },
            new ForgeTransform2D(x,0,0,1,1));
        var actor = SceneBox2D.Write(Object("Actor", 0), new SceneBox2D(4,4));
        var first = ForgeSceneSprite2D.Write(Object("Sample A",100), asset);
        var second = SceneBox2D.Write(ForgeSceneSprite2D.Write(Object("Sample B",220), asset), new SceneBox2D(6,20,IsTrigger:true));
        var checkpoint = SceneBox2D.Write(Object("Checkpoint",160), new SceneBox2D(8,20,IsTrigger:true,TriggerAction:6));
        string flag1 = CollectibleScriptSettings.FlagKey(first.Id), flag2 = CollectibleScriptSettings.FlagKey(second.Id);
        var decor = new SceneDecorBehaviour("session_rotate",0,0,SpeedKey:flag1,AngleKey:"Decor.Angle").Write(
            ForgeSceneSprite2D.Write(Object("Flag reader",500), asset));
        var hud = new HudDocument { Version=1, Texts=[
            new HudText { Id=Guid.NewGuid(),Text="Collected: ",Anchor=HudAnchor.TopLeft,OffsetX=4,OffsetY=4,Width=220,Height=30,
                FontSize=16,Color="#FFFFFF",Binding=new HudBinding { Source=HudValueSource.SessionInt,SessionKey=count } },
            new HudText { Id=Guid.NewGuid(),Text="A: ",Anchor=HudAnchor.TopLeft,OffsetX=4,OffsetY=40,Width=120,Height=30,
                FontSize=14,Color="#FFFFFF",Binding=new HudBinding { Source=HudValueSource.SessionInt,SessionKey=flag1 } }
        ] };
        scene = SceneHud.Write(new ScenePlayer(actor.Id,60).Write(scene with { Entities=[actor,first,second,checkpoint,decor] }), hud);
        var preset = MechanicPreset.All.Single(p => p.Id == "PersistentPickup");
        var native = SceneBox2D.Write(first, new SceneBox2D(6,20,IsTrigger:true,TriggerAction:1));
        var solid = SceneBox2D.Write(first, new SceneBox2D(6,20));
        if (preset.Unavailable(scene,first,false,false) is not null || preset.Unavailable(scene,second,false,false) is not null ||
            preset.Unavailable(scene,native,false,false) != "ScriptCollectibleIneligible" ||
            preset.Unavailable(scene,solid,false,false) != "ScriptCollectibleIneligible" ||
            preset.Unavailable(scene,first with {Enabled=false},false,false) != "ScriptCollectibleIneligible" ||
            preset.Unavailable(scene,actor,false,false) is null)
            throw new Exception("Collectible incompatible collider or invisible object availability");

        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project); RefreshHierarchy(first.Id); ResetHistory(); RefreshHierarchy(first.Id);
        var beforeGuided=_currentScene!;byte[] beforeGuidedBytes=File.ReadAllBytes(beforeGuided.SceneFilePath);
        async Task UntilGuided(Func<bool> ready,string error)
        {for(int i=0;i<200;i++){if(ready())return;await Task.Delay(20);}throw new Exception(error);}
        static T GuidedFind<T>(Avalonia.Controls.Window window,string name) where T:Control=>
            window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        foreach(bool proceed in new[]{false,true})
        {
            var browse=ShowMechanicsAsync();MechanicsWindow? window=null;TriggerScriptPickerWindow? picker=null;
            Avalonia.Controls.Window? saveReview=null;GraphEditorWindow? graph=null;
            try
            {
                await UntilGuided(()=>(window=OwnedWindows.OfType<MechanicsWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,
                    "Collectible catalog window missing");
                GuidedFind<ListBox>(window!,"MechanicList").SelectedItem=preset;
                var guided=GuidedFind<Button>(window!,"MechanicGuidedScript");
                await UntilGuided(()=>guided.IsEnabled&&guided.IsEffectivelyVisible,"Guided collectible setup unavailable.");
                guided.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await UntilGuided(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,
                    "Selected mechanic did not open its actual configuration.");
                var recipePicker=GuidedFind<ComboBox>(picker!,"TriggerScriptRecipe");
                if(recipePicker.SelectedIndex!=4||recipePicker.IsEnabled||!ReferenceEquals(beforeGuided,_currentScene)||
                    !beforeGuidedBytes.SequenceEqual(File.ReadAllBytes(beforeGuided.SceneFilePath))||UndoMenu.IsEnabled)
                    throw new Exception("Guided recipe lost selected identity or mutated scene before confirmation.");
                if(!proceed)
                {
                    GuidedFind<Button>(picker!,"TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await browse;
                    if(!ReferenceEquals(beforeGuided,_currentScene)||UndoMenu.IsEnabled)
                        throw new Exception("Cancelled guided setup created a collider.");
                    continue;
                }
                // The exact chosen configuration is prepared before any source write.
                GuidedFind<TextBox>(picker!,"TriggerCollectibleCounter").Text=count;
                GuidedFind<TextBox>(picker!,"TriggerCollectibleAmount").Text="2";
                GuidedFind<TextBox>(picker!,"TriggerCollectiblePrefix").Text="Crystals: ";
                await UntilGuided(()=>GuidedFind<Button>(picker!,"TriggerScriptApply").IsEnabled,"Guided fields invalid.");
                if(guidedOnly)CaptureTestWindow(picker!,"prototype-guided-mechanic-configuration");
                GuidedFind<Button>(picker!,"TriggerScriptApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await UntilGuided(()=>(saveReview=OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="MechanicGuidedSaveReview")) is not null,
                    "Guided trigger did not offer explicit save review.");
                if(!ReferenceEquals(beforeGuided,_currentScene)||!beforeGuidedBytes.SequenceEqual(File.ReadAllBytes(beforeGuided.SceneFilePath)))
                    throw new Exception("Guided review saved before authorization.");
                GuidedFind<Button>(saveReview!,"MechanicGuidedSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await UntilGuided(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,
                    "Guided setup did not open the prepared real graph.");
                var prepared=graph!.ObjectScriptDocumentForSmoke;
                if(GuidedMechanicScript.ExistingEntry(prepared,first.Id) is null||!GuidedFind<Button>(graph,"GraphUndoButton").IsEnabled||
                    HasChanges||await ProjectService.ReadSceneGraphSourceAsync(project,_currentScene!) is not null||
                    SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==first.Id)) is not{IsTrigger:true,TriggerAction:0})
                    throw new Exception("Guided setup did not retain an undoable graph draft and explicitly saved collider.");
                if(guidedOnly)
                {
                    CaptureTestWindow(graph,"prototype-guided-mechanic-graph");
                    graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("SaveNow"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(await Task.WhenAny(browse,Task.Delay(5000))!=browse)throw new Exception("Guided graph Save did not complete.");
                    await browse;
                    var published=await ProjectService.LoadSceneGraphAsync(project,_currentScene!)??throw new Exception("Guided graph Save did not publish.");
                    if(GuidedMechanicScript.ExistingEntry(published.Document,first.Id)!=GuidedMechanicScript.ExistingEntry(prepared,first.Id))
                        throw new Exception("Guided graph Save changed the authored event identity.");
                    using var world=Start(_currentScene!,published.Compiled);
                    Move(world,3,100);
                    if(world.SessionState.Read(count)!=2||world.SessionState.Read(flag1)!=1||Visible(world,first.Id)||
                        world.ReadHudValue(hud.Texts[0].Binding!)!=2)
                        throw new Exception("Saved guided mechanic did not actually collect and update the HUD.");
                    return;
                }
                graph.Close(false);await browse;
                if(await ProjectService.ReadSceneGraphSourceAsync(project,_currentScene!) is not null)
                    throw new Exception("Closing guided graph draft published it without Save.");
            }
            finally
            {
                if(graph?.IsVisible==true)graph.Close(false);if(saveReview?.IsVisible==true)saveReview.Close(false);
                if(picker?.IsVisible==true)picker.Close(null);if(window?.IsVisible==true)window.Close();await browse;
            }
        }
        if (SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==first.Id)) is not {IsTrigger:true,TriggerAction:0})
            throw new Exception("Collectible catalog did not create passive zone");
        MoveHistory(false);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==first.Id)) is not null)
            throw new Exception("Collectible collider undo");
        MoveHistory(true);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==first.Id)) is not {IsTrigger:true,TriggerAction:0} || !await SaveCurrentAsync())
            throw new Exception("Collectible collider redo/save");
        scene = _currentScene!;
        first = scene.Entities.Single(e=>e.Id==first.Id);

        var initial = SceneGraphDraft.Create("Collectibles", ProjectService.GraphTriggers(scene), sceneEntities:ProjectService.GraphEntities(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=initial.Document.Connections.Single(e=>e.FromNodeId==start).ToNodeId;
        var legacy=initial.AddNode(GraphNodeTypes.CommandSessionInt,400,40);
        initial.SetProperties(legacy,preserved,null,1,sessionOperation:"add");
        initial.Connect(start,"out",legacy);initial.Connect(legacy,"out",continuation);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        byte[] sourceBytes=source.Bytes.ToArray();
        var options = new CollectibleScriptSettings(count,2,"Crystals: ");
        async Task Edit(bool save)
        {
            var graph = new GraphEditorWindow(project,scene with {SourceRevision=_savedSceneRevision},new SceneGraphSource(source.Document,source.Bytes),attachTrigger:first.Id,
                scriptRecipe:4,collectible:options);
            var shown=graph.ShowDialog<bool>(this);
            try
            {
                await Task.Delay(100);
                Button Find(string key)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
                var undo=Find("GraphUndo"); var redo=Find("GraphRedo");
                var diskDraft=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
                if(!undo.IsEnabled || diskDraft is null || !sourceBytes.SequenceEqual(diskDraft.Bytes))
                    throw new Exception("Collectible graph draft not isolated");
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
                if(undo.IsEnabled || !redo.IsEnabled)throw new Exception("Collectible recipe not one undo step");
                redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
                if(!undo.IsEnabled)throw new Exception("Collectible graph redo missing");
                if(save) Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else graph.Close(false);
                if(await Task.WhenAny(shown,Task.Delay(5000))!=shown || await shown!=save)
                    throw new Exception("Collectible graph save/cancel");
            }
            finally{if(graph.IsVisible)graph.Close(false);await shown;}
        }
        await Edit(false);
        var cancelledGraph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(cancelledGraph is null || !sourceBytes.SequenceEqual(cancelledGraph.Bytes))
            throw new Exception("Cancel changed collectible graph bytes");
        await Edit(true);
        var savedGraph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Saved collectible graph missing");
        var draft=new SceneGraphDraft(savedGraph.Document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene));
        var originalDraft=draft.Document;
        Guid oldEntry=draft.AttachPersistentCollectible(first,options with {Amount=9});
        if(!ReferenceEquals(draft.Document,originalDraft)||draft.Find(oldEntry)?.NodeTypeId!=GraphNodeTypes.TriggerEnter)
            throw new Exception("Existing collectible script replaced");
        try { draft.AttachPersistentCollectible(second,options with {CounterKey=flag2}); throw new Exception("Reserved key accepted"); }
        catch(InvalidOperationException) {}
        if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Invalid collectible partially changed graph");
        var conflict=new SceneGraphDraft(originalDraft,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene));
        var conflictNode=conflict.AddNode(GraphNodeTypes.SetVisible,300,300);
        conflict.SetProperties(conflictNode,"",second.Id,0,visible:true);
        var conflictSnapshot=conflict.Document;
        try { conflict.AttachPersistentCollectible(second,options);throw new Exception("Visibility ownership conflict accepted"); }
        catch(InvalidOperationException){}
        if(!ReferenceEquals(conflict.Document,conflictSnapshot))throw new Exception("Visibility conflict changed source");
        draft.AttachPersistentCollectible(second,options with {Amount=3});
        var both = draft.Document;
        draft.Undo(false); if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Second collectible not atomic");
        draft.Undo(true); if(!ReferenceEquals(draft.Document,both))throw new Exception("Second collectible redo lost identity");
        var compiled=await ProjectService.SaveSceneGraphAsync(project,scene,both,savedGraph.Digest);

        // Both key writes are one event transaction: an overflow or exhausted session key budget cannot consume the item.
        foreach(bool capacity in new[]{false,true})
        {
            var blocked=new GraphSessionState();
            blocked.TryWrite(preserved,0);
            if(capacity) for(int i=0;i<GraphSessionState.MaxKeys-1;i++)blocked.TryWrite("Full."+i,0);
            else blocked.TryWrite(count,int.MaxValue);
            var instance=compiled.Compiled.Instantiate(session:blocked);
            instance.Start();
            try{instance.Enter(first.Id);throw new Exception("Blocked collectible event unexpectedly succeeded");}catch(GraphDiagnosticException){}
            if(blocked.Inspect().Any(k=>k.Key==flag1) || !capacity && blocked.Read(count)!=int.MaxValue)
                throw new Exception("Collectible transaction left partial flag or count");
        }

        EngineRuntimeService Start(ForgeSceneManifest level, CompiledGraph graph, GraphSessionState? state=null, PreviewCheckpoint? saved=null,
            string? projectDirectory=null)
        {
            var player=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(projectDirectory??directory,level.Entities,level.Entities.Single(e=>e.Id==player.Id),player.Speed,
                SceneMovementKeys.Read(level),saved,graph,SceneHud.Read(level),state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int key,int ticks)
        {
            world.SetMovementKey(key,true);for(int i=0;i<ticks;i++)world.Step();world.SetMovementKey(key,false);
        }
        static bool Visible(EngineRuntimeService world, Guid id)=>world.CaptureSnapshot().Single(e=>e.Id==id).Visible;
        GraphSessionState carried;
        PreviewCheckpoint checkpointProgress;
        using(var world=Start(scene,compiled.Compiled))
        {
            if(world.SessionState.Read(preserved)!=1||!Visible(world,first.Id)||!Visible(world,second.Id))throw new Exception("Original Start or fresh visibility");
            Move(world,3,100);
            if(world.SessionState.Read(count)!=2||Visible(world,first.Id)||world.ReadHudValue(hud.Texts[0].Binding!)!=2)
                throw new Exception("First collectible or HUD");
            Move(world,3,80);checkpointProgress=world.CaptureCheckpoint()??throw new Exception("Collectible checkpoint absent");
            Move(world,3,70);Move(world,1,150);
            if(world.SessionState.Read(count)!=5||Visible(world,second.Id)||world.SessionState.Read(flag1)!=1||world.SessionState.Read(flag2)!=1||
                world.ReadHudValue(hud.Texts[0].Binding!)!=5||world.InspectLogic()?.Error is not null)
                throw new Exception("Second collectible, repeated entry or session flags");
            carried=world.SessionState;
        }
        using(var returnWorld=Start(scene,compiled.Compiled,carried))
        {
            if(returnWorld.SessionState.Read(preserved)!=2||Visible(returnWorld,first.Id)||Visible(returnWorld,second.Id))
                throw new Exception("Collectible Start restoration displaced existing flow");
            Move(returnWorld,3,250);
            if(returnWorld.SessionState.Read(count)!=5)throw new Exception("Collected item duplicated after reentry");
        }
        using(var rollback=Start(scene,compiled.Compiled,saved:checkpointProgress))
        {
            if(rollback.SessionState.Read(count)!=2||Visible(rollback,first.Id)||!Visible(rollback,second.Id))
                throw new Exception("Collectible checkpoint initial restoration");
            Move(rollback,3,100);
            if(rollback.SessionState.Read(count)!=5||Visible(rollback,second.Id))throw new Exception("Collectible checkpoint replay");
        }

        var copied=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Collectible copy");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copied)??throw new Exception("Copied collectible graph missing");
        var newFirst=copied.Entities.Single(e=>e.Name==first.Name);var newSecond=copied.Entities.Single(e=>e.Name==second.Name);
        string newFlag1=CollectibleScriptSettings.FlagKey(newFirst.Id),newFlag2=CollectibleScriptSettings.FlagKey(newSecond.Id);
        var keys=copyGraph.Document.Nodes.Where(n=>GraphNodeTypes.IsSession(n.NodeTypeId)||GraphNodeTypes.IsSessionDirect(n.NodeTypeId))
            .Select(n=>SceneGraphDraft.ReadValue(n,"key")).ToArray();
        if(newFirst.Id==first.Id||newSecond.Id==second.Id||keys.Contains(flag1)||keys.Contains(flag2)||
            !keys.Contains(newFlag1)||!keys.Contains(newFlag2)||!keys.Contains(count)||
            SceneHud.Read(copied).Texts[1].Binding?.SessionKey!=newFlag1||
            SceneDecorBehaviour.Read(copied.Entities.Single(e=>e.Name==decor.Name))?.SpeedKey!=newFlag1)
            throw new Exception("Collectible duplicate flag references or shared counter remap");
        using(var copiedWorld=Start(copied,copyGraph.Compiled,carried))
        {
            if(!Visible(copiedWorld,newFirst.Id)||!Visible(copiedWorld,newSecond.Id)||copiedWorld.SessionState.Read(count)!=5)
                throw new Exception("Copied collectible inherited original private flag");
            Move(copiedWorld,3,100);
            if(copiedWorld.SessionState.Read(count)!=7||copiedWorld.SessionState.Read(flag1)!=1||
                copiedWorld.SessionState.Read(newFlag1)!=1||copiedWorld.SessionState.Read(newFlag2)!=0)
                throw new Exception("Copied collectible did not share counter independently");
        }
        using(var fresh=Start(scene,compiled.Compiled))
            if(fresh.SessionState.Read(count)!=0||!Visible(fresh,first.Id)||!Visible(fresh,second.Id))
                throw new Exception("Collectible leaked across fresh sessions");

        // The authoring recipe itself is editor-only; stand-alone data uses the same ordinary saved graph.
        string runtime=Path.Combine(root.FullName,"CollectibleRuntimeFixture"), parent=Path.Combine(root.FullName,"CollectibleExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene)??throw new Exception("Exported collectible graph missing");
        GraphSessionState exportedState;
        using(var exportedWorld=Start(exportedScene,exportedGraph.Compiled,projectDirectory:data))
        {
            Move(exportedWorld,3,100);
            if(exportedWorld.SessionState.Read(count)!=2||Visible(exportedWorld,first.Id)||
                exportedWorld.ReadHudValue(SceneHud.Read(exportedScene).Texts[0].Binding!)!=2)
                throw new Exception("Exported collectible counter or sprite");
            exportedState=exportedWorld.SessionState;
        }
        using(var exportedReturn=Start(exportedScene,exportedGraph.Compiled,exportedState,projectDirectory:data))
        {
            Move(exportedReturn,3,100);
            if(exportedReturn.SessionState.Read(count)!=2||Visible(exportedReturn,first.Id))
                throw new Exception("Exported collectible repeated on return");
        }
        var finalGraph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(finalGraph is null || !compiled.Bytes.SequenceEqual(finalGraph.Bytes))
            throw new Exception("Collectible runtime/export changed authored graph bytes");
    }
}
