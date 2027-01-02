using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>One actual merchant path from the selected object to a saved graph and exact persistent item keys.</summary>
    private async Task VerifyShopAsync(DirectoryInfo root)
    {
        const string cash="Shop.Wallet",first="Shop.Medkit",second="Shop.Gem",stock="Shop.Stock";
        var project=await _projectService.CreateAsync(root.FullName,"Merchant authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(cash,12),new(first,4),new(second,0),new(stock,2)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var medkit=new ForgeItemDefinition(Guid.NewGuid(),"Medkit",first,InventoryTestAsset,1,6,"heal",1,25);
        var gem=new ForgeItemDefinition(Guid.NewGuid(),"Gem",second,InventoryTestAsset,1,6,"none",0,0);
        project=await ProjectService.UpdateItemsAsync(project,[medkit,gem]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1)),new SceneBox2D(20,20));
        var player=Entity("Player",0);var merchant=Entity("Merchant",150);
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",-80),new SceneBox2D(24,30,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,merchant,checkpoint]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var prior=MessageGraph("Merchant prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,prior,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var settings=new ShopSettings(cash,"Wallet",[new(medkit,5,1,stock),new(gem,4,2,null)]);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,prior,[scene]);
        if(!settings.SourcesAvailable(report,[medkit,gem])||
            (settings with{Offers=[new(medkit,5,1,first)]}).IsValid||
            (settings with{CurrencyKey=first}).IsValid)
            throw new Exception("Shop accepted aliased wallet/item/stock keys.");
        var zone=ObjectDialogueAuthoring.ZoneScene(scene,merchant.Id,prior,32,32);
        var plan=ShopAuthoring.Create(zone,merchant.Id,settings);
        var prepared=ShopAuthoring.Prepare(plan,[scene],source);
        var authored=prepared.Draft.Document;prepared.Draft.Undo(false);
        if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Shop draft was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Shop redo changed identities.");
        var state=GraphSessionState.FromValues([new(cash,12),new(first,4),new(second,0),new(stock,2)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:state);_=runtime.Start();
        GraphDispatchResult Click(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxNodes);
        void Expected(int money,int med,int g,int seller)
        {
            if(state.Read(cash)!=money||state.Read(first)!=med||state.Read(second)!=g||state.Read(stock)!=seller)
                throw new Exception("Shop transaction did not conserve exact resources.");
        }
        _=Click(plan.Offers[0].Buy);Expected(12,4,0,2);
        _=runtime.Enter(merchant.Id);_=Click(plan.Offers[0].Buy);Expected(12,4,0,2);
        _=Click(plan.Prompt);_=Click(plan.Offers[0].Buy);Expected(7,5,0,1);
        _=Click(plan.Offers[0].Buy);Expected(2,6,0,0);
        _=Click(plan.Offers[0].Buy);_=Click(plan.Offers[1].Buy);Expected(2,6,0,0);
        state.TryWrite(cash,10);state.TryWrite(first,4);_=Click(plan.Offers[0].Buy);Expected(10,4,0,0); // Merchant sold out.
        _=Click(plan.Offers[1].Buy);Expected(6,4,2,0);
        state.TryWrite(second,5);_=Click(plan.Offers[1].Buy);Expected(6,4,5,0); // Capacity.
        _=Click(plan.Close);state.TryWrite(second,0);_=Click(plan.Offers[1].Buy);Expected(6,4,0,0);
        _=Click(plan.Prompt);_=runtime.Exit(merchant.Id);_=Click(plan.Offers[1].Buy);Expected(6,4,0,0);
        // Check the actual owner-first command, review and guarded combined scene/graph publication.
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(merchant.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void StartShop()=>InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==merchant.Id)).Single(m=>m.Name=="InspectorLogicShop").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        StartShop();await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Shop authoring did not open.");
        var window=OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"ShopCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Shop cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Shop cancel changed scene/graph.");
        StartShop();await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Shop re-open did not finish.");
        window=OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible);
        void Select(string name,string match)
        {
            var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));
        }
        Select("ShopCurrency",cash);Pick<ComboBox>(window,"ShopOfferCount").SelectedItem=2;
        Select("ShopItem0","Medkit");Select("ShopItem1","Gem");Select("ShopStock0",stock);
        Pick<TextBox>(window,"ShopPrice0").Text="5";Pick<TextBox>(window,"ShopPrice1").Text="4";Pick<TextBox>(window,"ShopAmount1").Text="2";
        var apply=Pick<Button>(window,"ShopCreate");await Until(()=>apply.IsEnabled,"Reviewed shop preview unavailable.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"merchant-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Shop draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Shop published before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Shop Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened);
        if(published is null||SceneTriggerZone2D.Read(reopened.Entities.Single(e=>e.Id==merchant.Id)) is null||
            SceneHud.Read(reopened).Buttons.Length!=4||!_history.CanUndo)
            throw new Exception("Merchant HUD, zone or graph not saved.");
        // Actual native HUD, transaction, exit and checkpoint reload use the authored graph, not the wizard model.
        var hud=SceneHud.Read(reopened);
        Guid prompt=hud.Buttons.Single(b=>b.Text.StartsWith(ShopAuthoring.L("Торговля: ","Trade: "),StringComparison.Ordinal)).Id;
        Guid purchase=hud.Buttons.Single(b=>b.Text==ShopAuthoring.L("Купить ","Buy ")+"1 / 5").Id;
        string saveDirectory=Path.Combine(root.FullName,"MerchantCheckpointSaves");
        var saveStore=new ProjectForge.Gameplay.CheckpointSaveStore(saveDirectory,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),
            80,"WASD",graph:published.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.IsHudVisible(prompt)||world.QueueHudClick(purchase))throw new Exception("Merchant accepted distant interaction.");
            world.SetMovementKey(3,true);for(int i=0;i<180&&!world.IsHudVisible(prompt);i++)world.Step();world.SetMovementKey(3,false);
            if(!world.QueueHudClick(prompt))throw new Exception("Native merchant prompt inaccessible.");
            world.Step();
            if(!world.IsHudVisible(purchase)||!world.QueueHudClick(purchase))throw new Exception("Native buy button inaccessible.");
            world.Step();
            if(world.SessionState.Read(cash)!=7||world.SessionState.Read(first)!=5||world.SessionState.Read(stock)!=1)
                throw new Exception("Native merchant purchase was not atomic.");
            world.SetMovementKey(1,true);for(int i=0;i<360&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(1,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Merchant checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||world.IsHudVisible(purchase)||world.QueueHudClick(purchase)||
                reached.SharedState is not {} savedState||savedState.Read(cash)!=7||savedState.Read(first)!=5||savedState.Read(stock)!=1)
                throw new Exception("Merchant exit or checkpoint lost purchase.");
            world.SessionState.TryWrite(cash,99);world.SessionState.TryWrite(first,99);world.SessionState.TryWrite(stock,99);
            saveStore.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,world.CaptureCheckpoint()!));
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);
        var reloaded=await _projectService.LoadMainSceneAsync(fresh);
        var restore=GameCheckpointPersistence.Restore(fresh.ProjectId,[reloaded],saveStore.Load());
        var graphAsset=await ProjectService.LoadSceneGraphAsync(fresh,restore.Scene)??throw new Exception("Saved merchant missing.");
        var loadedHud=SceneHud.Read(restore.Scene);
        using(var world=EngineRuntimeService.StartScene(directory,restore.Scene.Entities,restore.Scene.Entities.Single(e=>e.Id==player.Id),
            80,"WASD",restore.Checkpoint,graph:graphAsset.Compiled,hud:loadedHud,session:ForgeSessionDefaults.CreateSession(fresh)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.SessionState.Read(cash)!=7||world.SessionState.Read(first)!=5||world.SessionState.Read(stock)!=1||
                world.ReadHudValue(loadedHud.Texts.Single(t=>t.Binding?.SessionKey==cash).Binding!)!=7||
                world.ReadHudValue(loadedHud.Texts.Single(t=>t.Binding?.SessionKey==stock).Binding!)!=1||
                world.IsHudVisible(purchase)||world.QueueHudClick(purchase))
                throw new Exception("Reload changed merchant balances, stock or closed state.");
        }
    }
}
