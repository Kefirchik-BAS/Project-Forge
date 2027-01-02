using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Weather and day cycle coexist; real emitter visibility, particle aging, decor and checkpoint restoration.</summary>
    private async Task VerifyWeatherAsync(DirectoryInfo root)
    {
        const string key="Environment.Weather",day="Environment.DayPhase";
        var project=await _projectService.CreateAsync(root.FullName,"Weather authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(key,0),new(day,0)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Entity("Player",0),new SceneBox2D(20,20));
        var rain=SceneParticleEmitter.Write(Entity("Rain",55),new ParticleEmitterSettings(60,12,60,90,10,0,4,0xA1B8FF));
        var fog=ForgeSceneSprite2D.Write(Entity("Fog decoration",110),InventoryTestAsset);
        var cloud=ForgeSceneSprite2D.Write(Entity("Cloud decoration",165),InventoryTestAsset);
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",24),new SceneBox2D(18,30,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,rain,fog,cloud,checkpoint]});
        var dayPlan=DayCycleAuthoring.Create(scene,new DayCycleSettings(day,[new(65,1,50),new(100,1,0),new(48,1,75),new(18,1,100)],[]));
        var dayDraft=DayCycleAuthoring.Prepare(dayPlan,[scene],null);
        await _projectService.SaveSceneAsync(project,dayPlan.Scene);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,dayDraft.Draft.Document,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        WeatherState[] states=[new("Clear",[]),new("Rain",[rain.Id]),new("Fog",[fog.Id])];
        var settings=new WeatherSettings(key,states,1);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,source.Document,[scene]);
        if(!settings.SourcesAvailable(scene,source.Document,report)||WeatherSettings.AvailableObjects(scene,source.Document).Select(e=>e.Id).ToHashSet().SetEquals([rain.Id,fog.Id,cloud.Id])==false||
            (settings with{States=[new("A",[]),new("B",[])]}).IsValid||
            (settings with{StateKey=day}).SourcesAvailable(scene,source.Document,report))
            throw new Exception("Weather eligibility or shared write conflict invalid.");
        var plan=WeatherAuthoring.Create(scene,settings);var prepared=WeatherAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Weather was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Weather redo changed identities.");
        var edit=WeatherEdit.Recognize(plan.Scene,authored)??throw new Exception("Existing weather was not recognized.");
        var edited=settings with{CycleSeconds=2,States=[new("Clear evening",[fog.Id]),new("Rain",[rain.Id]),new("Fog",[])]};
        if(!edit.Accepts(edited)||(edit.Accepts(edited with{RandomOrder=true})))throw new Exception("Weather edit identity constraints invalid.");
        var editedScene=edit.UpdateScene(plan.Scene,edited);
        prepared.Draft.UpdateWeather(editedScene,edit,edited);
        if(!authored.Nodes.Select(n=>n.Id).SequenceEqual(prepared.Draft.Document.Nodes.Select(n=>n.Id))||
            !authored.Connections.SequenceEqual(prepared.Draft.Document.Connections)||
            WeatherEdit.Recognize(editedScene,prepared.Draft.Document) is not {} revised||!WeatherEditShape.Same(edited,revised.Initial))
            throw new Exception("Weather edit changed identities or failed to reopen.");
        var editedState=GraphSessionState.FromValues([new(key,0),new(day,0)]);
        var editedRuntime=prepared.Draft.Compile().Instantiate(session:editedState);
        var initial=editedRuntime.Start();
        if(!initial.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==plan.Caption&&c.HudText==WeatherAuthoring.Caption("Clear evening")))
            throw new Exception("Edited initial weather caption missing.");
        for(int tick=0;tick<119;tick++)foreach(Guid timer in editedRuntime.AdvanceTimerTick())_=editedRuntime.FireTimer(timer,GraphCompiler.MaxExecutionSteps);
        if(editedState.Read(key)!=0)throw new Exception("Edited weather advanced early.");
        foreach(Guid timer in editedRuntime.AdvanceTimerTick())_=editedRuntime.FireTimer(timer,GraphCompiler.MaxExecutionSteps);
        if(editedState.Read(key)!=1)throw new Exception("Edited weather duration did not apply.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Weather edit was not one Undo.");
        var varied=settings with{States=[..states,new("Cloud",[cloud.Id]),new("Wet fog",[rain.Id,fog.Id]),new("Cloud fog",[cloud.Id,fog.Id])],RandomOrder=true};
        if(!varied.IsValid||(varied with{CycleSeconds=null}).IsValid)throw new Exception("Random weather settings invalid.");
        var randomPlan=WeatherAuthoring.Create(scene,varied);
        var randomDraft=WeatherAuthoring.Prepare(randomPlan,[scene],source).Draft;
        if(WeatherEdit.Recognize(randomPlan.Scene,randomDraft.Document) is not {} randomShape||!randomShape.Initial.RandomOrder)throw new Exception("Random weather edit recognition failed.");
        var randomGraph=randomDraft.Compile();
        var randomState=GraphSessionState.FromValues([new(key,0),new(day,0)]);
        var randomRuntime=randomGraph.Instantiate(session:randomState);_=randomRuntime.Start();
        void TickRandom(int ticks){for(int i=0;i<ticks;i++)foreach(var due in randomRuntime.AdvanceTimerTick())_=randomRuntime.FireTimer(due,GraphCompiler.MaxExecutionSteps);}
        for(int i=0;i<18;i++)
        {
            int before=randomState.Read(key);TickRandom(59);
            if(randomState.Read(key)!=before)throw new Exception("Random weather changed early.");
            TickRandom(1);int after=randomState.Read(key);
            if(after<0||after>=varied.States.Length||after==before)throw new Exception("Random weather repeated or was out of range.");
        }
        randomState.TryWrite(key,99);TickRandom(60);
        if(randomState.Read(key)!=99)throw new Exception("Random cycle overwrote unknown persisted state.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().SingleOrDefault(x=>x.Name==name)??throw new Exception("Missing "+name+"; available: "+string.Join(",",parent.GetVisualDescendants().OfType<T>().Select(x=>x.Name)));
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void Open()=>OnWeatherClick(this,new RoutedEventArgs());
        Open();await Until(()=>OwnedWindows.OfType<WeatherWindow>().Any(w=>w.IsVisible),"Weather authoring did not open.");
        var window=OwnedWindows.OfType<WeatherWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"WeatherCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Weather cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Weather cancel changed source.");
        Open();await Until(()=>OwnedWindows.OfType<WeatherWindow>().Any(w=>w.IsVisible),"Weather authoring did not reopen.");
        window=OwnedWindows.OfType<WeatherWindow>().Single(w=>w.IsVisible);
        Pick<ComboBox>(window,"WeatherCount").SelectedItem=3;window.UpdateLayout();await Task.Delay(80);window.UpdateLayout();Pick<TextBox>(window,"WeatherSeconds").Text="1";
        for(int i=0;i<3;i++)Pick<TextBox>(window,"WeatherName"+i).Text=states[i].Name;
        Pick<CheckBox>(window,"WeatherVisual1"+rain.Id.ToString("N")).IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual2"+fog.Id.ToString("N")).IsChecked=true;
        var apply=Pick<Button>(window,"WeatherCreate");await Until(()=>apply.IsEnabled,"Weather authoring invalid.");
        Pick<ComboBox>(window,"WeatherCount").SelectedItem=6;window.UpdateLayout();await Until(()=>window.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="WeatherVisual5"+fog.Id.ToString("N")),"Expanded weather cards did not appear.");window.UpdateLayout();Pick<CheckBox>(window,"WeatherRandom").IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual3"+cloud.Id.ToString("N")).IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual4"+rain.Id.ToString("N")).IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual4"+fog.Id.ToString("N")).IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual5"+cloud.Id.ToString("N")).IsChecked=true;
        Pick<CheckBox>(window,"WeatherVisual5"+fog.Id.ToString("N")).IsChecked=true;
        await Until(()=>apply.IsEnabled,"Six-state random weather form invalid.");
        window.UpdateLayout();await Task.Delay(130);CaptureTestWindow(window,"weather-random-authoring");
        Pick<CheckBox>(window,"WeatherRandom").IsChecked=false;Pick<ComboBox>(window,"WeatherCount").SelectedItem=3;
        await Until(()=>apply.IsEnabled,"Sequential weather form corrupted by random preview.");
        window.UpdateLayout();await Task.Delay(120);window.UpdateLayout();CaptureTestWindow(window,"weather-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Weather draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Weather was saved before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Weather Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);
        var beforeWeather=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Weather missing.");
        var originalHud=SceneHud.Elements(reopened).Select(e=>e.Id).ToArray();
        await ShowProjectAsync(project);scene=_currentScene!;
        Open();await Until(()=>OwnedWindows.OfType<WeatherWindow>().Any(w=>w.IsVisible),"Existing weather edit did not open.");
        window=OwnedWindows.OfType<WeatherWindow>().Single(w=>w.IsVisible);
        if(Pick<ComboBox>(window,"WeatherCount").IsEnabled||!Pick<TextBox>(window,"WeatherKey").IsReadOnly||
            Pick<CheckBox>(window,"WeatherAutomatic").IsEnabled||Pick<TextBox>(window,"WeatherName0").Text!=states[0].Name)
            throw new Exception("Existing weather form did not lock exact shape.");
        Pick<TextBox>(window,"WeatherName0").Text="Clear updated";
        var update=Pick<Button>(window,"WeatherCreate");await Until(()=>update.IsEnabled,"Weather edit rejected valid name.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"weather-edit-authoring");
        Press(update);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Weather edit draft missing.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,reopened))?.Digest!=beforeWeather.Digest)
            throw new Exception("Weather edit wrote before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Weather edit Save Together failed.");
        reopened=await _projectService.LoadMainSceneAsync(project);
        var updatedWeather=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Edited weather missing.");
        if(!originalHud.SequenceEqual(SceneHud.Elements(reopened).Select(e=>e.Id))||
            !beforeWeather.Document.Nodes.Select(n=>n.Id).SequenceEqual(updatedWeather.Document.Nodes.Select(n=>n.Id))||
            !beforeWeather.Document.Connections.SequenceEqual(updatedWeather.Document.Connections))
            throw new Exception("Published weather edit changed identities.");
        states[0]=new("Clear updated",[]);
        var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Weather missing.");
        var hud=SceneHud.Read(reopened);Guid caption=hud.Texts.Single(t=>t.Screen==WeatherAuthoring.Screen(key)).Id;
        string saves=Path.Combine(root.FullName,"WeatherCheckpointSaves");var store=new CheckpointSaveStore(saves,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,hud:hud,ambientLight:77,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            bool Visible(Guid id)=>world.CaptureSnapshot().Single(e=>e.Id==id).Visible;
            void Check(int state,bool expectedFog)
            {
                if(world.SessionState.Read(key)!=state||Visible(fog.Id)!=expectedFog||world.Hud.Texts.Single(t=>t.Id==caption).Text!=WeatherAuthoring.Caption(states[state].Name))
                    throw new Exception($"Weather state {state} did not apply exact decor and caption.");
            }
            void Steps(int number){for(int i=0;i<number;i++)world.Step();}
            Check(0,false);Steps(59);Check(0,false);
            if(world.CaptureParticles().Any(p=>p.Emitter==rain.Id))throw new Exception("Hidden rain emitted particles.");
            Steps(1);Check(1,false);Steps(20);
            if(!world.CaptureParticles().Any(p=>p.Emitter==rain.Id)||world.AmbientLight!=100)throw new Exception("Rain or independent day cycle did not run.");
            Steps(40);Check(2,true);Steps(15);
            if(world.CaptureParticles().Any(p=>p.Emitter==rain.Id)||world.AmbientLight!=48)throw new Exception("Hidden particles failed to age or day cycle stopped.");
            world.SetMovementKey(3,true);for(int i=0;i<60&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Weather checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||reached.SharedState is null)throw new Exception("Weather state omitted from checkpoint.");
            store.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,reached));
            world.SessionState.TryWrite(key,99);Steps(2);
            if(world.SessionState.Read(key)!=99||Visible(fog.Id)||world.Hud.Texts.Single(t=>t.Id==caption).Text!=WeatherAuthoring.Unknown)
                throw new Exception("Unknown weather did not hide controlled decor.");
            Steps(120);if(world.SessionState.Read(key)!=99||world.CaptureParticles().Any(p=>p.Emitter==rain.Id))throw new Exception("Invalid weather continued cycle.");
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);var reload=await _projectService.LoadMainSceneAsync(fresh);
        var restored=GameCheckpointPersistence.Restore(fresh.ProjectId,[reload],store.Load());
        var asset=await ProjectService.LoadSceneGraphAsync(fresh,restored.Scene)??throw new Exception("Weather graph missing after reload.");
        using var loaded=EngineRuntimeService.StartScene(directory,restored.Scene.Entities,restored.Scene.Entities.Single(e=>e.Id==player.Id),80,"WASD",restored.Checkpoint,
            graph:asset.Compiled,hud:SceneHud.Read(restored.Scene),ambientLight:77,session:ForgeSessionDefaults.CreateSession(fresh));
        loaded.SetPreviewFocus(true);loaded.SetPaused(true);
        int state=loaded.SessionState.Read(key);
        if(state is <0 or >2||loaded.CaptureSnapshot().Single(e=>e.Id==fog.Id).Visible!=(state==2)||loaded.Hud.Texts.Single(t=>t.Id==caption).Text!=WeatherAuthoring.Caption(states[state].Name))
            throw new Exception("Restored weather did not apply actual scenery.");
        for(int i=0;i<60;i++)loaded.Step();if(loaded.SessionState.Read(key)!=(state+1)%3)throw new Exception("Restored weather did not advance.");
    }
}
