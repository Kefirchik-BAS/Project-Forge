using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author four phases using the scene command and verify actual lighting, ticking and restored phase.</summary>
    private async Task VerifyDayCycleAsync(DirectoryInfo root)
    {
        const string key="Environment.DayPhase";
        var project=await _projectService.CreateAsync(root.FullName,"Day cycle authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(key,2)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,20));
        var light=SceneLighting2D.Write(Entity("Lantern",80),PointLight2D.Default with{Intensity=72});
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",24),new SceneBox2D(18,30,IsTrigger:true,TriggerAction:6));
        scene=SceneLighting2D.WriteAmbient(new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,light,checkpoint]}),77);
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var prior=MessageGraph("Day cycle prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,prior,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        DayCyclePhase[] phases=[new(65,1,50),new(100,2,0),new(48,1,75),new(18,1,100)];
        var settings=new DayCycleSettings(key,phases,[light.Id]);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,prior,[scene]);
        if(!settings.SourcesAvailable(scene,prior,report)||(settings with{Phases=[new(99,0,50),..phases.Skip(1)]}).IsValid||
            (settings with{Lights=[light.Id,light.Id]}).IsValid)throw new Exception("Invalid cycle settings accepted.");
        var plan=DayCycleAuthoring.Create(scene,settings);var prepared=DayCycleAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Day cycle was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Day cycle redo changed identities.");
        var compiled=prepared.Draft.Compile();
        var unknown=GraphSessionState.FromValues([new(key,99)]);
        var started=compiled.Instantiate(session:unknown).Start();
        if(unknown.Read(key)!=99||!started.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudText==DayCycleAuthoring.Caption(-1)))
            throw new Exception("Unknown day phase was reset or not explained.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void Open()=>OnDayCycleClick(this,new RoutedEventArgs());
        Open();await Until(()=>OwnedWindows.OfType<DayCycleWindow>().Any(w=>w.IsVisible),"Cycle authoring did not open.");
        var window=OwnedWindows.OfType<DayCycleWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"DayCycleCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Cycle cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Cycle cancel changed source.");
        Open();await Until(()=>OwnedWindows.OfType<DayCycleWindow>().Any(w=>w.IsVisible),"Cycle authoring did not reopen.");
        window=OwnedWindows.OfType<DayCycleWindow>().Single(w=>w.IsVisible);
        for(int i=0;i<4;i++)Pick<TextBox>(window,"DaySeconds"+i).Text=phases[i].DurationSeconds.ToString();
        Pick<CheckBox>(window,"DayCycleLight"+light.Id.ToString("N")).IsChecked=true;
        var apply=Pick<Button>(window,"DayCycleCreate");await Until(()=>apply.IsEnabled,"Cycle authoring invalid.");
        window.UpdateLayout();await Task.Delay(120);window.UpdateLayout();CaptureTestWindow(window,"day-cycle-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Cycle draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Cycle was saved before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Cycle Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Cycle missing.");
        var hud=SceneHud.Read(reopened);Guid caption=hud.Texts.Single(t=>t.Screen==DayCycleAuthoring.Screen).Id;
        string saves=Path.Combine(root.FullName,"DayCycleCheckpointSaves");var store=new ProjectForge.Gameplay.CheckpointSaveStore(saves,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,hud:hud,ambientLight:77,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            void Check(int phase)
            {
                var lighting=world.CaptureLightingComparison();
                if(world.SessionState.Read(key)!=phase||lighting.Ambient!=phases[phase].AmbientPercent||lighting.Lights[light.Id].Settings.Intensity!=phases[phase].LightPercent||
                    world.Hud.Texts.Single(t=>t.Id==caption).Text!=DayCycleAuthoring.Caption(phase))
                    throw new Exception($"Actual phase {phase} incorrect: shared {world.SessionState.Read(key)}, ambient {lighting.Ambient}, light {lighting.Lights[light.Id].Settings.Intensity}.");
            }
            void Steps(int number){for(int i=0;i<number;i++)world.Step();}
            Check(2);Steps(59);Check(2);Steps(1);Check(3);Steps(60);Check(0);Steps(60);Check(1);Steps(119);Check(1);Steps(1);Check(2);
            world.SetMovementKey(3,true);for(int i=0;i<60&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Cycle checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||reached.SharedState is null)throw new Exception("Day phase missing from checkpoint.");
            store.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,reached));
            world.SessionState.TryWrite(key,99);Steps(2);
            var fallback=world.CaptureLightingComparison();
            if(world.SessionState.Read(key)!=99||fallback.Ambient!=77||fallback.Lights[light.Id].Settings.Intensity!=72||
                world.Hud.Texts.Single(t=>t.Id==caption).Text!=DayCycleAuthoring.Caption(-1))throw new Exception("Unknown phase did not restore authored lights.");
            Steps(120);if(world.SessionState.Read(key)!=99)throw new Exception("Invalid phase continued ticking.");
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);var reload=await _projectService.LoadMainSceneAsync(fresh);
        var restored=GameCheckpointPersistence.Restore(fresh.ProjectId,[reload],store.Load());
        var asset=await ProjectService.LoadSceneGraphAsync(fresh,restored.Scene)??throw new Exception("Cycle graph missing after reload.");
        using var loaded=EngineRuntimeService.StartScene(directory,restored.Scene.Entities,restored.Scene.Entities.Single(e=>e.Id==player.Id),80,"WASD",restored.Checkpoint,
            graph:asset.Compiled,hud:SceneHud.Read(restored.Scene),ambientLight:77,session:ForgeSessionDefaults.CreateSession(fresh));
        loaded.SetPreviewFocus(true);loaded.SetPaused(true);
        int phase=loaded.SessionState.Read(key);
        if(phase is <0 or >3||loaded.AmbientLight!=phases[phase].AmbientPercent||loaded.Hud.Texts.Single(t=>t.Id==caption).Text!=DayCycleAuthoring.Caption(phase))
            throw new Exception("Restored phase did not apply actual lighting.");
        for(int i=0;i<phases[phase].DurationSeconds*60-1;i++)loaded.Step();
        if(loaded.SessionState.Read(key)!=phase)throw new Exception("Phase countdown did not restart on load.");
        loaded.Step();if(loaded.SessionState.Read(key)!=(phase+1)%4)throw new Exception("Restored phase did not advance.");
    }
}
