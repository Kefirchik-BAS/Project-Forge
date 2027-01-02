using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private static void VerifyDualGear(ForgeSceneManifest scene,SceneGraphSource source,GearSettings settings,ForgeItemDefinition accessoryItem)
    {
        const string extraKey="Gear.Extra";
        var first=settings.Options[0];
        var extra=new GearOption(accessoryItem,GearOption.StableValue(accessoryItem.Id),110);
        var dual=settings with{Options=[first],AccessoryKey=extraKey,Accessory=extra};
        var plan=GearAuthoring.Create(scene,dual);var prepared=GearAuthoring.Prepare(plan,[plan.Scene],source);
        var entries=HudLayout.Arrange(SceneHud.Read(plan.Scene),HudLayout.ReferenceWidth,HudLayout.ReferenceHeight)
            .Where(e=>plan.Elements.Contains(e.Element.Id)).ToArray();
        if(entries.Length!=plan.Elements.Length||entries.Any(e=>e.X<0||e.Y<0||e.X+e.Width>HudLayout.ReferenceWidth||e.Y+e.Height>HudLayout.ReferenceHeight))
            throw new Exception("Dual equipment rendering outside HUD.");
        for(int i=0;i<entries.Length;i++)for(int j=i+1;j<entries.Length;j++)
            if(Math.Min(entries[i].X+entries[i].Width,entries[j].X+entries[j].Width)-Math.Max(entries[i].X,entries[j].X)>0.001&&
                Math.Min(entries[i].Y+entries[i].Height,entries[j].Y+entries[j].Height)-Math.Max(entries[i].Y,entries[j].Y)>0.001)
                throw new Exception("Dual equipment controls overlap.");
        var state=GraphSessionState.FromValues([new(first.Item.QuantityKey,1),new(extra.Item.QuantityKey,1)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:state);_=runtime.Start();
        _=runtime.KeyChanged(dual.ToggleKey,true,GraphCompiler.MaxExecutionSteps);
        int Speed(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxExecutionSteps).Commands.Single(c=>c.Kind==GraphGameCommandKind.PlayerSpeed).Value;
        if(Speed(plan.Options[0].Equip)!=first.SpeedPercent||Speed(plan.Accessory!.Equip)!=first.SpeedPercent+10||
            state.Read(dual.SlotKey)!=first.Value||state.Read(extraKey)!=extra.Value||
            state.Read(extra.Item.QuantityKey)!=1||state.Read(first.Item.QuantityKey)!=1)
            throw new Exception("Dual gear composition or independent state.");
        if(Speed(plan.Unequip)!=110||state.Read(extraKey)!=extra.Value||Speed(plan.Options[0].Equip)!=first.SpeedPercent+10||
            Speed(plan.AccessoryUnequip!.Value)!=first.SpeedPercent||state.Read(dual.SlotKey)!=first.Value)
            throw new Exception("Dual gear independent removal.");
        state.TryWrite(extraKey,extra.Value);var restored=prepared.Draft.Compile().Instantiate(session:state.Clone()).Start();
        if(restored.Commands.Single(c=>c.Kind==GraphGameCommandKind.PlayerSpeed).Value!=first.SpeedPercent+10)
            throw new Exception("Dual gear restored composition.");
        state.TryWrite(extra.Item.QuantityKey,0);
        var clean=prepared.Draft.Compile().Instantiate(session:state).Start();
        if(state.Read(extraKey)!=0||state.Read(dual.SlotKey)!=first.Value||
            clean.Commands.Single(c=>c.Kind==GraphGameCommandKind.PlayerSpeed).Value!=first.SpeedPercent)
            throw new Exception("Dual gear lost accessory normalization.");
        var definitions=new[]{first.Item,extra.Item};
        var shape=GearEdit.Recognize(plan.Scene,prepared.Draft.Document,definitions)??throw new Exception("Dual gear edit recognition failed.");
        var changed=dual with{Options=[first with{SpeedPercent=130}],Accessory=extra with{SpeedPercent=120}};
        var edit=GearEdit.Apply(shape,changed,[plan.Scene],definitions);
        if(!edit.Expected.Nodes.Select(n=>n.Id).SequenceEqual(shape.Source.Nodes.Select(n=>n.Id))||
            !edit.Expected.Connections.SequenceEqual(shape.Source.Connections)||!SceneHud.Elements(edit.Scene).Select(e=>e.Id).SequenceEqual(SceneHud.Elements(plan.Scene).Select(e=>e.Id)))
            throw new Exception("Dual gear edit changed graph or HUD identities.");
        var preserved=GraphSessionState.FromValues([new(dual.SlotKey,first.Value),new(extraKey,extra.Value),new(first.Item.QuantityKey,1),new(extra.Item.QuantityKey,1)]);
        var replay=edit.Draft.Compile().Instantiate(session:preserved);var restoredEdit=replay.Start();
        if(restoredEdit.Commands.Single(c=>c.Kind==GraphGameCommandKind.PlayerSpeed).Value!=150||
            preserved.Read(dual.SlotKey)!=first.Value||preserved.Read(extraKey)!=extra.Value||
            replay.ClickUi(plan.Unequip,GraphCompiler.MaxExecutionSteps).Commands.Single(c=>c.Kind==GraphGameCommandKind.PlayerSpeed).Value!=120)
            throw new Exception("Edited dual gear combination or saved selection incorrect.");
        var speedNode=shape.Source.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.PlayerSpeed);
        var customized=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>n.Id==speedNode.Id?n with{
            Properties=new(n.Properties){["percent"]=System.Text.Json.JsonSerializer.SerializeToElement(99)}}:n).ToArray()};
        if(GearEdit.Recognize(plan.Scene,customized,definitions) is not null)throw new Exception("Manual speed customization was not rejected.");
        edit.Draft.Undo(false);if(!ReferenceEquals(edit.Draft.Document,shape.Source))throw new Exception("Dual gear edit was not one Undo.");

    }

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
        VerifyDualGear(scene,source,settings,coat);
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
        // Exercise the new real configuration, including rejection of the same item in both slots.
        Pick<ComboBox>(window,"GearCount").SelectedItem=1;
        var mainItem=Pick<ComboBox>(window,"GearItem0");mainItem.SelectedItem=mainItem.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Boots",StringComparison.Ordinal));
        Pick<CheckBox>(window,"GearAccessoryEnabled").IsChecked=true;
        var accessory=Pick<ComboBox>(window,"GearAccessoryItem");accessory.SelectedItem=accessory.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Boots",StringComparison.Ordinal));
        await Until(()=>!Pick<Button>(window,"GearCreate").IsEnabled,"One item was accepted in both equipment slots.");
        accessory.SelectedItem=accessory.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Coat",StringComparison.Ordinal));
        await Until(()=>Pick<Button>(window,"GearCreate").IsEnabled,"Independent accessory configuration rejected.");
        accessory.BringIntoView();window.UpdateLayout();await Task.Delay(150);CaptureTestWindow(window,"prototype-game-equipment-dual");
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
        var reopened=await _projectService.LoadMainSceneAsync(project);
        var beforeEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Equipment graph missing.");
        var beforeHud=SceneHud.Elements(reopened).Select(e=>e.Id).ToArray();byte[] beforeScene=File.ReadAllBytes(reopened.SceneFilePath);
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(player.Id);
        StartGear();await Until(()=>OwnedWindows.OfType<GearWindow>().Any(w=>w.IsVisible),"Existing gear edit form not opened.");
        window=OwnedWindows.OfType<GearWindow>().Single(w=>w.IsVisible);
        if(Pick<ComboBox>(window,"GearItem0").IsEnabled||Pick<TextBox>(window,"GearSpeed0").Text!="125"||
            Pick<ComboBox>(window,"GearCount").IsEnabled||!Pick<TextBox>(window,"GearSlotKey").IsReadOnly)
            throw new Exception("Existing gear form did not lock exact identities.");
        Pick<TextBox>(window,"GearSpeed0").Text="130";Pick<TextBox>(window,"GearSpeed1").Text="85";
        var update=Pick<Button>(window,"GearCreate");await Until(()=>update.IsEnabled,"Existing gear speed edit rejected.");
        window.UpdateLayout();await Task.Delay(130);CaptureTestWindow(window,"equipment-edit");
        Press(update);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Existing gear edit draft missing.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!beforeScene.SequenceEqual(File.ReadAllBytes(reopened.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,reopened))?.Digest!=beforeEdit.Digest)
            throw new Exception("Equipment edit wrote before explicit Save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Equipment edit Save Together failed.");
        reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Edited equipment graph missing.");
        var afterEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Edited equipment graph missing.");
        if(!beforeHud.SequenceEqual(SceneHud.Elements(reopened).Select(e=>e.Id))||
            !beforeEdit.Document.Nodes.Select(n=>n.Id).SequenceEqual(afterEdit.Document.Nodes.Select(n=>n.Id))||
            !beforeEdit.Document.Connections.SequenceEqual(afterEdit.Document.Connections))throw new Exception("Gear edit changed existing identities.");
        var hud=SceneHud.Read(reopened);
        Guid equip=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Надеть · ","Equip · ")+"130%").Id;
        Guid other=hud.Buttons.Single(b=>b.Text==GearAuthoring.L("Надеть · ","Equip · ")+"85%").Id;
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
            if(world.SessionState.Read(slot)!=bootId||world.ReadHudValue(speed)!=130||world.SessionState.Read(first)!=1)throw new Exception("Gear did not apply exact speed or consumed item.");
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
        if(loaded.SessionState.Read(slot)!=bootId||loaded.SessionState.Read(first)!=1||loaded.ReadHudValue(speed)!=130||loaded.IsHudVisible(equip))
            throw new Exception("Restored equipment did not restore its real effect.");
    }
}
