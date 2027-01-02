using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private static void VerifyPersistentDaySeconds(ForgeSceneManifest scene,SceneGraphSource source,DayCycleSettings settings)
    {
        const string seconds="Environment.DaySeconds";
        var options=settings with{RemainingKey=seconds,Phases=settings.Phases.Select(p=>p with {DurationSeconds=4}).ToArray()};
        var plan=DayCycleAuthoring.Create(scene,options);
        var prepared=DayCycleAuthoring.Prepare(plan,[plan.Scene],source);
        var original=prepared.Draft.Document;
        var shape=DayCycleEdit.Recognize(plan.Scene,original)??throw new Exception("Persistent day cycle was not recognized.");
        if(shape.Initial.RemainingKey!=seconds||!shape.Initial.Phases.SequenceEqual(options.Phases))
            throw new Exception("Exact persistent day settings were lost.");
        var editedOptions=options with{Phases=options.Phases.Select((p,i)=>i==1?p with{DurationSeconds=2,AmbientPercent=83,LightPercent=22}:p).ToArray()};
        prepared.Draft.UpdateDayCycle(plan.Scene,shape,editedOptions);
        var edited=prepared.Draft.Document;
        if(!original.Nodes.Select(n=>n.Id).SequenceEqual(edited.Nodes.Select(n=>n.Id))||!original.Connections.SequenceEqual(edited.Connections)||
            !original.Variables.SequenceEqual(edited.Variables)||DayCycleEdit.Recognize(plan.Scene,edited)?.Initial.Phases[1]!=editedOptions.Phases[1])
            throw new Exception("Day edit changed stable identities or failed to reopen.");
        var changedState=GraphSessionState.FromValues([new(settings.PhaseKey,1),new(seconds,3)]);
        var changedGraph=prepared.Draft.Compile().Instantiate(session:changedState);_=changedGraph.Start();
        if(changedState.Read(seconds)!=2)throw new Exception("Shortened day phase did not normalize an invalid saved remainder.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,original))throw new Exception("Day edit was not one Undo.");
        var tampered=original with{Connections=original.Connections.Where(e=>e.FromNodeId!=shape.Fields[0].Ambient).ToArray()};
        if(DayCycleEdit.Recognize(plan.Scene,tampered) is not null)throw new Exception("Manually changed day route recognized.");
        var compiled=prepared.Draft.Compile();
        var state=GraphSessionState.FromValues([new(settings.PhaseKey,1),new(seconds,2)]);
        var active=compiled.Instantiate(session:state);_=active.Start();
        void Steps(GraphInstance graph,int count)
        {
            for(int i=0;i<count;i++)foreach(Guid timer in graph.AdvanceTimerTick())_=graph.FireTimer(timer,GraphCompiler.MaxExecutionSteps);
        }
        if(state.Read(seconds)!=2)throw new Exception("Saved phase seconds were reset.");
        Steps(active,60);
        if(state.Read(seconds)!=1||state.Read(settings.PhaseKey)!=1)throw new Exception("Whole-second countdown was not committed.");
        var saved=state.Clone();var loaded=compiled.Instantiate(session:saved);_=loaded.Start();
        Steps(loaded,59);
        if(saved.Read(seconds)!=1||saved.Read(settings.PhaseKey)!=1)throw new Exception("Restored phase advanced early.");
        Steps(loaded,1);
        if(saved.Read(seconds)!=4||saved.Read(settings.PhaseKey)!=2)throw new Exception("Restored phase did not expire atomically.");
        saved.TryWrite(settings.PhaseKey,-1);Steps(loaded,1);
        if(saved.Read(settings.PhaseKey)!=-1||saved.Read(seconds)!=4)throw new Exception("Unknown phase modified saved values.");
        Steps(loaded,120);if(saved.Read(seconds)!=4)throw new Exception("Unknown phase continued countdown.");
        saved.TryWrite(settings.PhaseKey,3);Steps(loaded,1);
        if(saved.Read(seconds)!=4||saved.Read(settings.PhaseKey)!=3)throw new Exception("External valid phase did not reset.");
        var invalid=GraphSessionState.FromValues([new(settings.PhaseKey,0),new(seconds,int.MaxValue)]);
        _=compiled.Instantiate(session:invalid).Start();
        if(invalid.Read(seconds)!=4)throw new Exception("Invalid saved remainder not normalized.");
        var fresh=new GraphSessionState();_=compiled.Instantiate(session:fresh).Start();
        if(fresh.Read(seconds)!=4||fresh.Read(settings.PhaseKey)!=0)throw new Exception("Fresh countdown default.");
    }

    /// <summary>Author four phases using the scene command and verify actual lighting, ticking and restored phase.</summary>
    private async Task VerifyDayCycleAsync(DirectoryInfo root)
    {
        const string key="Environment.DayPhase",secondsKey="Environment.DaySeconds";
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
        VerifyPersistentDaySeconds(scene,source,settings);
        var plan=DayCycleAuthoring.Create(scene,settings);var prepared=DayCycleAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Day cycle was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Day cycle redo changed identities.");
        var legacy=DayCycleEdit.Recognize(plan.Scene,authored)??throw new Exception("Legacy day cycle was not recognized.");
        if(legacy.Initial.RemainingKey is not null||!legacy.Initial.Phases.SequenceEqual(phases))throw new Exception("Legacy day settings were not restored.");
        var revisedSettings=settings with{Phases=phases.Select((p,i)=>i==0?p with{AmbientPercent=75,DurationSeconds=3}:p).ToArray()};
        prepared.Draft.UpdateDayCycle(plan.Scene,legacy,revisedSettings);
        if(DayCycleEdit.Recognize(plan.Scene,prepared.Draft.Document)?.Initial.Phases[0]!=revisedSettings.Phases[0])
            throw new Exception("Legacy day edit did not preserve the new values.");
        prepared.Draft.Undo(false);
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
        Pick<CheckBox>(window,"DayCyclePersistSeconds").IsChecked=true;
        Pick<TextBox>(window,"DayCycleRemainingKey").Text=secondsKey;await Until(()=>apply.IsEnabled,"Persistent countdown form invalid.");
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
            Steps(180);Check(1);Steps(60);Check(1);
            if(world.SessionState.Read(secondsKey)!=1)throw new Exception("Native partial countdown not persisted.");
            world.SetMovementKey(3,true);for(int i=0;i<60&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Cycle checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||reached.SharedState is null||reached.SharedState.Read(key)!=1||reached.SharedState.Read(secondsKey)!=1)throw new Exception("Partial native day countdown missing from checkpoint.");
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
        if(phase!=1||loaded.SessionState.Read(secondsKey)!=1)throw new Exception("Checkpoint lost saved whole seconds.");
        for(int i=0;i<59;i++)loaded.Step();
        if(loaded.SessionState.Read(key)!=phase)throw new Exception("Saved phase advanced too early on load.");
        loaded.Step();if(loaded.SessionState.Read(key)!=(phase+1)%4||loaded.SessionState.Read(secondsKey)!=phases[(phase+1)%4].DurationSeconds)throw new Exception("Restored partial phase did not advance.");
        // Existing scene command opens the real edit form; it never duplicates the cycle or HUD.
        var existingScene=_currentScene!;var existingSource=await ProjectService.ReadSceneGraphSourceAsync(project,existingScene)??throw new Exception("Day source missing.");
        Open();await Until(()=>OwnedWindows.OfType<DayCycleWindow>().Any(w=>w.IsVisible),"Existing day edit did not open.");
        var editWindow=OwnedWindows.OfType<DayCycleWindow>().Single(w=>w.IsVisible);
        if(Pick<TextBox>(editWindow,"DayCycleKey").IsEnabled||Pick<TextBox>(editWindow,"DaySeconds3").Text!="1")
            throw new Exception("Existing day edit reset keys or settings.");
        Pick<TextBox>(editWindow,"DaySeconds3").Text="0";
        await Until(()=>!Pick<Button>(editWindow,"DayCycleCreate").IsEnabled,"Invalid day duration accepted.");
        Pick<TextBox>(editWindow,"DaySeconds3").Text="3";Pick<TextBox>(editWindow,"DayAmbient3").Text="24";
        var saveEdit=Pick<Button>(editWindow,"DayCycleCreate");await Until(()=>saveEdit.IsEnabled,"Valid day edit rejected.");
        editWindow.UpdateLayout();await Task.Delay(130);editWindow.UpdateLayout();CaptureTestWindow(editWindow,"day-cycle-edit-authoring");
        Press(saveEdit);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Day edit draft did not open.");
        var editGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,existingScene))?.Digest!=existingSource.Digest)
            throw new Exception("Day edit published before explicit save.");
        Press(Pick<Button>(editGraph,"GraphSaveButton"));await Until(()=>!editGraph.IsVisible&&!_confirming,"Day edit save failed.");
        var finalScene=await _projectService.LoadMainSceneAsync(project);var finalSource=await ProjectService.ReadSceneGraphSourceAsync(project,finalScene);
        if(finalSource is null||!existingSource.Document.Nodes.Select(n=>n.Id).SequenceEqual(finalSource.Document.Nodes.Select(n=>n.Id))||
            !existingSource.Document.Connections.SequenceEqual(finalSource.Document.Connections)||SceneHud.Read(finalScene).Texts.Single(t=>t.Screen==DayCycleAuthoring.Screen).Id!=caption||
            DayCycleEdit.Recognize(finalScene,finalSource.Document)?.Initial.Phases[3]!=new DayCyclePhase(24,3,100))
            throw new Exception("Existing day edit did not preserve identities and new values.");
    }
}
