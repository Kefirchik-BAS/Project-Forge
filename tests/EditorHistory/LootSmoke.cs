using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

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
        project=await ProjectService.UpdateItemsAsync(project,[one,two]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,20));
        var pickup=SceneBox2D.Write(ForgeSceneSprite2D.Write(Entity("Loot",100),InventoryTestAsset),new SceneBox2D(32,32,IsTrigger:true));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,pickup]});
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
        Pick<ComboBox>(window,"LootCount").SelectedItem=2;
        void Select(string name,string match){var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));}
        Select("LootItem0","Gem");Select("LootItem1","Coin");
        Pick<TextBox>(window,"LootAmount0").Text="2";Pick<TextBox>(window,"LootAmount1").Text="3";
        Pick<TextBox>(window,"LootWeight0").Text="70";Pick<TextBox>(window,"LootWeight1").Text="30";
        var apply=Pick<Button>(window,"LootCreate");await Until(()=>apply.IsEnabled,"Loot chart invalid.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"loot-authoring");
        if(!(Pick<TextBlock>(window,"LootSummary0").Text??"").Contains("70%")||!(Pick<TextBlock>(window,"LootSummary1").Text??"").Contains("30%"))
            throw new Exception("Displayed loot weights not exact.");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Loot private graph draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Loot published before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Loot Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Loot graph not saved.");
        using var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,session:ForgeSessionDefaults.CreateSession(project));
        world.SetPreviewFocus(true);world.SetPaused(true);world.SetMovementKey(3,true);for(int i=0;i<180&&world.SessionState.Read(flag)==0;i++)world.Step();world.SetMovementKey(3,false);
        if(world.SessionState.Read(flag)!=1||!((world.SessionState.Read(a)==2&&world.SessionState.Read(b)==0)||(world.SessionState.Read(a)==0&&world.SessionState.Read(b)==3)))
            throw new Exception("Native pickup did not grant one selected outcome.");
    }
}
