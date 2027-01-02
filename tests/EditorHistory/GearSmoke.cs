using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Selected player → equipment form → saved HUD and speed modifier in the real world.</summary>
    private async Task VerifyGearAsync(DirectoryInfo root)
    {
        const string first="Gear.Boots",second="Gear.Coat",slot="Equipment.Movement";
        var project=await _projectService.CreateAsync(root.FullName,"Equipment authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(first,1),new(second,0)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var boots=new ForgeItemDefinition(Guid.NewGuid(),"Boots",first,InventoryTestAsset,1,6,"none",0,0);
        var coat=new ForgeItemDefinition(Guid.NewGuid(),"Coat",second,InventoryTestAsset,1,6,"none",0,0);
        project=await ProjectService.UpdateItemsAsync(project,[boots,coat]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1)),new SceneBox2D(20,20));
        var player=Entity("Player",0);var checkpoint=SceneBox2D.Write(Entity("Checkpoint",120),new SceneBox2D(24,30,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,checkpoint]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var prior=MessageGraph("Gear prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,prior,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,prior,[scene]);
        int bootId=GearOption.StableValue(boots.Id),coatId=GearOption.StableValue(coat.Id);
        var settings=new GearSettings(slot,"O",[new(boots,bootId,125),new(coat,coatId,90)]);
        if(!settings.SourcesAvailable(scene,prior,report,[boots,coat])||
            (settings with{ToggleKey="W"}).SourcesAvailable(scene,prior,report,[boots,coat])||
            (settings with{SlotKey=first}).IsValid||
            new GearOption(boots,bootId==1?2:1,125).IsValid)
            throw new Exception("Gear accepted wrong stable ID, aliased key or movement binding.");
        var plan=GearAuthoring.Create(scene,settings);var prepared=GearAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Gear authoring was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Gear redo changed identities.");
        var compiled=prepared.Draft.Compile();
        var unknown=GraphSessionState.FromValues([new(first,1),new(second,0),new(slot,-1)]);
        var started=compiled.Instantiate(session:unknown).Start();
        if(unknown.Read(slot)!=0||!started.Commands.Any(c=>c.Kind==GraphGameCommandKind.PlayerSpeed&&c.Value==100))
            throw new Exception("Invalid saved equipment was not normalized.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(player.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void StartGear()=>InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==player.Id)).Single(m=>m.Name=="InspectorLogicGear").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        StartGear();await Until(()=>OwnedWindows.OfType<GearWindow>().Any(w=>w.IsVisible),"Gear authoring did not open.");
        var window=OwnedWindows.OfType<GearWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"GearCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Gear cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Gear cancel changed scene/graph.");
        StartGear();await Until(()=>OwnedWindows.OfType<GearWindow>().Any(w=>w.IsVisible),"Gear re-open did not finish.");
        window=OwnedWindows.OfType<GearWindow>().Single(w=>w.IsVisible);Pick<ComboBox>(window,"GearCount").SelectedItem=2;
        void Select(string name,string match){var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));}
        Select("GearItem0","Boots");Select("GearItem1","Coat");
        Pick<TextBox>(window,"GearSpeed0").Text="125";Pick<TextBox>(window,"GearSpeed1").Text="90";
        var apply=Pick<Button>(window,"GearCreate");await Until(()=>apply.IsEnabled,"Gear form invalid.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"equipment-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Gear draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Equipment published before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Equipment Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Equipment graph missing.");
        var hud=SceneHud.Read(reopened);
        Guid equip=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Надеть · ","Equip · ")+"125%").Id;
        Guid other=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Надеть · ","Equip · ")+"90%").Id;
        Guid unequip=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Снять","Unequip")).Id;
        Guid close=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Закрыть","Close")).Id;
        var speed=new HudBinding{Source=HudValueSource.PlayerSpeedPercent};
        string saves=Path.Combine(root.FullName,"GearCheckpointSaves");var store=new ProjectForge.Gameplay.CheckpointSaveStore(saves,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            void Tap(Guid id){if(!world.QueueHudClick(id))throw new Exception("Gear button inaccessible.");world.Step();}
            void Toggle(){if(!world.SetGraphKey("O",true))throw new Exception("Equipment toggle unavailable.");world.Step();world.SetGraphKey("O",false);world.Step();}
            if(world.ReadHudValue(speed)!=100||world.IsHudVisible(equip)||world.QueueHudClick(equip))throw new Exception("Gear not initially closed or speed wrong.");
            Toggle();Tap(other);
            if(world.SessionState.Read(slot)!=0||world.ReadHudValue(speed)!=100)throw new Exception("Unowned item equipped.");
            Tap(equip);
            if(world.SessionState.Read(slot)!=bootId||world.ReadHudValue(speed)!=125||world.SessionState.Read(first)!=1)throw new Exception("Gear did not apply exact speed or consumed item.");
            Tap(unequip);
            if(world.SessionState.Read(slot)!=0||world.ReadHudValue(speed)!=100)throw new Exception("Unequip did not restore base speed.");
            Tap(equip);Tap(close);
            if(world.IsHudVisible(equip)||world.QueueHudClick(unequip))throw new Exception("Closed gear accepted a hidden click.");
            // An ordinary inventory change is sampled on the next fixed tick.
            world.SessionState.TryWrite(first,0);for(int i=0;i<4;i++)world.Step();
            if(world.SessionState.Read(slot)!=0||world.ReadHudValue(speed)!=100)throw new Exception("Gear effect survived losing owned item.");
            world.SessionState.TryWrite(first,1);world.Step();Toggle();Tap(equip);Tap(close);
            world.SetMovementKey(3,true);for(int i=0;i<180&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Equipment checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||reached.SharedState?.Read(slot)!=bootId)throw new Exception("Equipment checkpoint lost exact selection.");
            store.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,reached));
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);var reload=await _projectService.LoadMainSceneAsync(fresh);
        var restored=GameCheckpointPersistence.Restore(fresh.ProjectId,[reload],store.Load());
        var asset=await ProjectService.LoadSceneGraphAsync(fresh,restored.Scene)??throw new Exception("Equipment graph missing after reload.");
        using var loaded=EngineRuntimeService.StartScene(directory,restored.Scene.Entities,restored.Scene.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            restored.Checkpoint,graph:asset.Compiled,hud:SceneHud.Read(restored.Scene),session:ForgeSessionDefaults.CreateSession(fresh));
        loaded.SetPreviewFocus(true);loaded.SetPaused(true);
        if(loaded.SessionState.Read(slot)!=bootId||loaded.SessionState.Read(first)!=1||loaded.ReadHudValue(speed)!=125||loaded.IsHudVisible(equip))
            throw new Exception("Restored equipment did not restore its real effect.");
    }
}
