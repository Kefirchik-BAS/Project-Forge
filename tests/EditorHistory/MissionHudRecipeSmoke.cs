using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.Gameplay;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Two-counter goal HUD authoring and exact re-edit of QuestLab with a real previous manual save.</summary>
    private async Task VerifyExistingMissionHudEditAsync(DirectoryInfo root)
    {
        const string inventory="Quest.Samples",completed="Quest.Delivered";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Edit quest goal HUD",Path.GetFullPath("samples/2D-Demo"),questLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var hud=SceneHud.Read(scene);var button=hud.Buttons.Single();var goal=hud.Texts.Single(t=>t.Text==L("QuestLabInitial"));
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Mission edit initial graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),
            ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var fixture=Draft(scene,source.Document);var shape=fixture.MissionHudEdits(scene).Single();
        var original=shape.Initial;var edited=original with{InitialText="Соберите образцы.",ProgressText="Образцы готовы, сдайте их роботу.",ReadyText="Задание сдано. К выходу!",ProgressThreshold=2};
        if(!shape.TwoKeys||shape.ReadyKey!=completed||shape.ProgressKey!=inventory||shape.Target!=goal.Id||
            original.Threshold!=1||original.ProgressThreshold!=3||fixture.ApplyMissionHudEdit(scene,shape,original)||fixture.CanUndo||shape.Changes(edited).Length!=4)
            throw new Exception("Mission edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{CounterKey="Other"},edited with{ProgressCounterKey=null},edited with{ProgressThreshold=0},edited with{ReadyText=" "}})
        {
            try{fixture.ApplyMissionHudEdit(scene,shape,invalid);throw new Exception("Mission edit invalid settings accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Mission invalid edit changed graph");
        }
        var stale=Draft(scene,source.Document);var staleShape=stale.MissionHudEdits(scene).Single();
        stale.SetProperties(staleShape.InitialCaption,"Новая правка",goal.Id,0);var retained=stale.Document;
        try{stale.ApplyMissionHudEdit(scene,staleShape,edited);throw new Exception("Mission stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Mission stale edit changed draft");
        var competing=Draft(scene,source.Document);var writer=competing.AddNode(GraphNodeTypes.SetHudText,400,3200);
        competing.SetProperties(writer,"Чужой писатель",goal.Id,0);if(competing.MissionHudEdits(scene).Length!=0)throw new Exception("Mission competing caption writer accepted");
        var altered=Draft(scene,source.Document);altered.SetProperties(shape.ProgressCondition,inventory,null,3,sessionOperation:"eq");
        if(altered.MissionHudEdits(scene).Length!=0)throw new Exception("Mission altered predicate accepted");
        // New no-code two-key insertion can coexist with the original goal on a different exact HUD text.
        var secondText=goal with{Id=Guid.NewGuid(),Text="Другой статус"};var extended=SceneHud.Write(scene,hud with{Texts=[..hud.Texts,secondText]});
        var two=Draft(extended,source.Document);var otherOptions=new MissionHudRecipeSettings("Other.Done",1,secondText.Id,"Начало","Готовность","Завершено","Other.Stock",2);
        if((otherOptions with{ProgressCounterKey=otherOptions.CounterKey}).IsValid)throw new Exception("Mission insertion accepted duplicate keys");
        two.InsertMissionHudRecipe(extended,otherOptions);
        var both=two.MissionHudEdits(extended);
        if(both.Length!=2||both.Single(s=>s.Target==secondText.Id).Initial!=otherOptions)throw new Exception("Mission two-key insertion not recognized");
        var state=new GraphSessionState();state.TryWrite("Other.Stock",2);
        var instance=two.Compile().Instantiate(session:state);var start=instance.Start();
        if(!start.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==secondText.Id&&c.HudText=="Готовность"))throw new Exception("Mission two-key readiness unavailable on Start");

        string runtime=Path.Combine(root.FullName,"MissionEditRuntime"),oldParent=Path.Combine(root.FullName,"MissionEditOld"),newParent=Path.Combine(root.FullName,"MissionEditNew"),saves=Path.Combine(root.FullName,"MissionEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var store=new CheckpointSaveStore(saves,oldExport.ProjectId,1);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        string near=EditorLocalization.Format("ScriptQuestNearBoth","E");
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int count,int flag)=>Displays(L("QuestLabInventory")+count)&&Displays(L("QuestLabDelivered")+flag);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Button GameAction(string resource)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>State(0,0)&&Displays(original.InitialText),"Mission old standalone initial HUD");
            Move(true);await Until(()=>State(3,0)&&Displays(near)&&Displays(original.ProgressText),"Mission old recipient unreachable");Move(false);
            Pause();game.UpdateLayout();var save=GameAction("GameSaveCheckpoint");
            await Until(()=>save.IsEffectivelyVisible&&save.IsEnabled,"Mission old manual save unavailable");save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>store.Exists(),"Mission old slot missing");
            var snapshot=store.Load();if(snapshot.Session.Single(v=>v.Key==inventory).Value!=3||snapshot.Session.Any(v=>v.Key==completed&&v.Value!=0))throw new Exception("Mission old save incorrect");
        }finally{game.Close();}
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Mission source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Mission edit graph missing");
            var window=graph??throw new Exception("Mission edit graph null");var launch=Find<Button>(window,"GraphMissionEditButton");
            if(!launch.IsEffectivelyVisible)throw new Exception("Mission edit toolbar action missing");Click(Action(window,"GraphMoreTools"));
            Click(Action(window,"GraphRecipes"));
            await Until(()=>window.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Mission creation picker missing");
            var creation=window.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));
            try
            {
                Find<ComboBox>(creation,"GraphRecipeChoice").SelectedIndex=4;
                var target=Find<ComboBox>(creation,"GraphMissionText");target.SelectedIndex=0;
                Find<TextBox>(creation,"GraphMissionCounter").Text=completed;Find<TextBox>(creation,"GraphMissionThreshold").Text="1";
                Find<CheckBox>(creation,"GraphMissionTwoKeys").IsChecked=true;
                var progress=Find<TextBox>(creation,"GraphMissionProgressKey");
                progress.Text=completed;Find<TextBox>(creation,"GraphMissionProgressThreshold").Text="3";
                var insert=Find<Button>(creation,"GraphRecipeInsert");await Until(()=>!insert.IsEnabled&&progress.IsEffectivelyVisible,"Mission creation accepted duplicate keys");
                progress.Text=inventory;await Until(()=>insert.IsEnabled&&Find<TextBlock>(creation,"GraphMissionPreview").Text is {} preview&&preview.Contains(completed)&&preview.Contains(inventory),"Mission creation two-key preview missing");
                Click(Find<Button>(creation,"GraphRecipeCancel"));await Until(()=>!creation.IsVisible,"Mission creation cancel not closed");
            }finally{if(creation.IsVisible)creation.Close();}
            async Task<MissionHudEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<MissionHudEditWindow>().Any(w=>w.IsVisible),"Mission edit modal missing");
                return window.OwnedWindows.OfType<MissionHudEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(MissionHudEditWindow dialog)
            {
                Find<TextBox>(dialog,"MissionEditProgressThreshold").Text="2";Find<TextBox>(dialog,"MissionEditInitial").Text=edited.InitialText;
                Find<TextBox>(dialog,"MissionEditProgress").Text=edited.ProgressText;Find<TextBox>(dialog,"MissionEditReady").Text=edited.ReadyText;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"MissionEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"MissionEditIdentity").Text!.Contains(goal.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"MissionEditIdentity").Text!.Contains(completed)||!Find<TextBlock>(modal,"MissionEditIdentity").Text!.Contains(inventory))throw new Exception("Mission edit identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Mission edit valid draft rejected");
                Find<TextBox>(modal,"MissionEditProgressThreshold").Text="0";await Until(()=>!apply.IsEnabled,"Mission edit invalid threshold accepted");
                Click(Find<Button>(modal,"MissionEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"MissionEditProgressThreshold").Text=="3","Mission edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Mission edit restored draft rejected");
                Click(Find<Button>(modal,"MissionEditCancel"));await Until(()=>!modal.IsVisible,"Mission edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Mission edit cancel changed graph");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"MissionEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"MissionEditPreview").Text is {} preview&&preview.Contains(edited.ProgressText)&&preview.Contains(edited.ReadyText)&&preview.Contains(inventory)&&preview.Contains(completed),"Mission preview incomplete");
                CaptureTestWindow(modal,"mission-hud-two-key-edit");Click(apply);await Until(()=>!modal.IsVisible,"Mission edit apply not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Mission edit Undo missing");var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Mission edit wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Mission edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"MissionEditProgressThreshold").Text!="3"||Find<TextBox>(modal,"MissionEditReady").Text!=original.ReadyText)throw new Exception("Mission Undo incorrect");Click(Find<Button>(modal,"MissionEditCancel"));await Until(()=>!modal.IsVisible,"Mission Undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Mission redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Mission edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(scene,saved.Document).MissionHudEdits(scene).Single().Initial;
        if(after!=edited||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Mission saved values/scene incorrect");
        var patch=shape.Changes(edited).ToDictionary(change=>change.Id);
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[change.Property]=change.Before}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Mission edit changed unrelated graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Mission F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            string Goal()=>world.Hud.Texts.Single(t=>t.Id==goal.Id).Text;
            void Walk(Func<bool> done){world.SetMovementKey(3,true);for(int i=0;i<240&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(3,false);if(!done())throw new Exception("Mission F5 route not reached");}
            if(Goal()!=edited.InitialText)throw new Exception("Mission F5 initial caption");
            Walk(()=>world.SessionState.Read(inventory)==2);Step(15);
            if(Goal()!=edited.ProgressText||world.SessionState.Read(completed)!=0)throw new Exception("Mission F5 changed readiness threshold/actual flag");
            Walk(()=>world.LogicStatus==near);world.QueueHudClick(button.Id);Step(15);
            if(Goal()!=edited.ReadyText||world.SessionState.Read(inventory)!=0||world.SessionState.Read(completed)!=1)throw new Exception("Mission F5 delivery changed");
            Walk(()=>world.GameWon);
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));var exported=await _projectService.OpenAsync(data);
        if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Mission edit export changed project ID");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>State(0,0)&&Displays(edited.InitialText),"Mission re-export fresh state");
            Pause();game.UpdateLayout();var load=GameAction("GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Mission prior slot load missing");
            Click(load);await Until(()=>State(3,0)&&Displays(edited.ProgressText),"Mission prior save/readiness not restored");
            Move(true);await Until(()=>Displays(near),"Mission restored recipient not reached");Move(false);
            game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>State(0,1)&&Displays(edited.ReadyText),"Mission standalone completed text/flag missing");CaptureTestWindow(game,"mission-hud-edited-delivered-small");
        }finally{game.Close();}
    }

    /// <summary>Author a decorative state indicator from real graph recipes, then observe F5 and exported game visuals.</summary>
    private async Task VerifyStateIndicatorRecipeAsync(DirectoryInfo root)
    {
        const string state="Puzzle.Power",startKey="Puzzle.StartCalls";
        var project=await _projectService.CreateAsync(root.FullName,"Индикатор состояния");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Sprite(string name,double x)=>ForgeSceneSprite2D.Write(Object(name,x),sprite);
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var toggle=SceneBox2D.Write(Object("Рычаг",60),new SceneBox2D(12,30,IsTrigger:true));
        var lamp=Sprite("Лампа",110);var other=Sprite("Лампа",150);var owned=Sprite("Чужая логика",185);
        var physical=SceneBox2D.Write(Sprite("Коллайдер",220),new SceneBox2D(4,4));
        var button=new HudButton{Id=Guid.NewGuid(),Text="Щёлкнуть",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var text=new HudText{Id=Guid.NewGuid(),Text="Энергия: ",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=state}};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,toggle,lamp,other,owned,physical]}),new HudDocument{Version=1,Texts=[text],Buttons=[button]});
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Индикатор",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var draft=New();
        var switchSettings=new SharedSwitchSettings(state,"Включено","Выключено","E",button.Id);
        draft.AttachSharedSwitch(scene,toggle,switchSettings);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=draft.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var count=draft.AddNode(GraphNodeTypes.CommandSessionInt,40,2200);draft.SetProperties(count,startKey,null,1,sessionOperation:"add");
        var hide=draft.AddNode(GraphNodeTypes.SetVisible,320,2200);draft.SetProperties(hide,"",owned.Id,0,visible:false);
        draft.Connect(start,"out",count);draft.Connect(count,"out",hide);draft.Connect(hide,"out",continuation);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        if(!StateIndicatorRecipeSettings.AvailableTargets(scene,source.Document).Select(e=>e.Id).ToHashSet().SetEquals([lamp.Id,other.Id]))
            throw new Exception("Indicator offered physical or already-owned target");
        var options=new StateIndicatorRecipeSettings(state,1,lamp.Id,true);
        if((options with{TargetId=owned.Id}).TargetAvailable(scene,source.Document)||(options with{TargetId=physical.Id}).TargetAvailable(scene,source.Document)||
           (options with{StateKey=CollectibleScriptSettings.FlagKey(toggle.Id)}).IsValid)
            throw new Exception("Indicator invalid target or key accepted");
        await ShowProjectAsync(project);scene=_currentScene!;
        var editor=new GraphEditorWindow(_currentProject!,scene,new SceneGraphSource(source.Document,source.Bytes),catalog);
        var opened=editor.ShowDialog<bool>(this);
        Button MainButton(string resource)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(resource));
        async Task Until(Func<bool> ok,string error){for(int i=0;i<120&&!ok();i++)await Task.Delay(50);if(!ok())throw new Exception(error);}
        try
        {
            await Task.Delay(100);MainButton("GraphRecipes").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window? modal=null;
            await Until(()=>(modal=editor.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GraphRecipes"))) is not null,"Indicator recipe modal missing");
            T Find<T>(string name)where T:Control=>modal!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            Find<ComboBox>("GraphRecipeChoice").SelectedIndex=6;
            var target=Find<ComboBox>("GraphIndicatorTarget");var key=Find<TextBox>("GraphIndicatorKey");
            var threshold=Find<TextBox>("GraphIndicatorThreshold");var insert=Find<Button>("GraphRecipeInsert");
            await Until(()=>target.IsEffectivelyVisible&&target.Items.Count==2&&!insert.IsEnabled,"Indicator picker target choices invalid");
            target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()!.Contains(lamp.Id.ToString("D")));
            key.Text=state;await Until(()=>insert.IsEnabled,"Indicator valid target unavailable");
            threshold.Text="0";await Until(()=>!insert.IsEnabled,"Indicator accepted zero threshold");
            threshold.Text="1";await Until(()=>insert.IsEnabled,"Indicator threshold not restored");
            var mode=Find<ComboBox>("GraphIndicatorMode");
            mode.SelectedIndex=1;await Until(()=>Find<TextBlock>("GraphIndicatorPreview").Text?.Contains(EditorLocalization.Get("GraphIndicatorHide"))==true,"Indicator inverse preview missing");
            mode.SelectedIndex=0;
            await Until(()=>insert.IsEnabled&&Find<TextBlock>("GraphIndicatorPreview").Text is {} preview&&preview.Contains(lamp.Id.ToString("D"))&&preview.Contains(state)&&preview.Contains(EditorLocalization.Get("GraphIndicatorShow")),"Indicator exact preview missing");
            insert.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!modal!.IsVisible,"Indicator modal not closed");
            var undo=MainButton("GraphUndo");var redo=MainButton("GraphRedo");
            await Until(()=>undo.IsEnabled,"Indicator missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Indicator not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Indicator redo missing");
            MainButton("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!editor.IsVisible,"Indicator graph not saved");
        }finally{if(editor.IsVisible)editor.Close(false);await opened;}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Indicator graph missing");
        var added=authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).ToArray();
        if(added.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible)!=2||added.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt)||
            StateIndicatorRecipeSettings.AvailableTargets(scene,authored.Document).Any(e=>e.Id==lamp.Id))
            throw new Exception("Indicator writes state or failed ownership protection");
        static bool Visible(EngineRuntimeService world,Guid id)=>world.CaptureSnapshot().Single(e=>e.Id==id).Visible;
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Indicator F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(15);}
            if(Visible(world,lamp.Id)||!Visible(world,other.Id)||Visible(world,owned.Id)||world.SessionState.Read(startKey)!=1)
                throw new Exception("Indicator initial state or original Start wrong");
            world.SetMovementKey(3,true);Step(60);world.SetMovementKey(3,false);
            Press();if(!Visible(world,lamp.Id)||world.SessionState.Read(state)!=1)throw new Exception("Indicator did not show");
            Press();if(Visible(world,lamp.Id)||world.SessionState.Read(state)!=0||world.SessionState.Read(startKey)!=1)
                throw new Exception("Indicator did not hide or repeated original Start");
        }finally{StopRuntime();}
        string runtimePath=Path.Combine(root.FullName,"IndicatorRuntimeFixture"),parent=Path.Combine(root.FullName,"IndicatorExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtimePath);
        var exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"IndicatorSaves"));
        try
        {
            game.Show();
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==t);
            bool Drawn(Guid id)=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null});
            void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
            void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays("Энергия: 0")&&Drawn(other.Id)&&!Drawn(lamp.Id),"Indicator exported initial actual sprite");
            Move(true);await Until(()=>Displays(switchSettings.NearPrompt),"Indicator exported switch unreachable");Move(false);
            Click();await Until(()=>Displays("Энергия: 1")&&Drawn(lamp.Id)&&Drawn(other.Id),"Indicator exported sprite did not appear");
            Click();await Until(()=>Displays("Энергия: 0")&&!Drawn(lamp.Id)&&Drawn(other.Id),"Indicator exported sprite did not disappear");
        }finally{game.Close();}
    }


    /// <summary>Author a reusable mission HUD through the real modal and exercise collection, gate, save and export.</summary>
    private async Task VerifyMissionHudRecipeAsync(DirectoryInfo root)
    {
        const string key = "Mission.Crystals", originalKey = "Mission.StartCalls";
        const string initialText = "Соберите три образца.", partialText = "Остались образцы.", readyText = "Образцы собраны — к выходу!";
        var project = await _projectService.CreateAsync(root.FullName, "Цель HUD — проверка");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite = "Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory, "Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"), Path.Combine(directory, sprite));
        var scene = await _projectService.LoadMainSceneAsync(project);
        var second = await _projectService.CreateSceneAsync(project, "Следующая локация");
        ForgeSceneEntity Object(string name, double x) => ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name },
            new ForgeTransform2D(x, 0, 0, 1, 1));
        ForgeSceneEntity Actor(string name) => SceneBox2D.Write(Object(name, 0), new SceneBox2D(4,4));
        ForgeSceneEntity Pickup(string name, double x) => SceneBox2D.Write(ForgeSceneSprite2D.Write(Object(name,x),sprite),
            new SceneBox2D(8,20,IsTrigger:true));
        ForgeSceneEntity Zone(string name, double x, int action = 0) => SceneBox2D.Write(Object(name,x),
            new SceneBox2D(8,20,IsTrigger:true,TriggerAction:action));
        var actor = Actor("Игрок"); var first = Pickup("Образец 1",30); var last = Pickup("Образец 2",140);
        var checkpoint = Zone("Контрольная точка",85,6); var gate = Zone("Выход",200);
        var actor2 = Actor("Игрок 2"); var finish = Zone("Финиш",80);
        HudText Text(string text, double y, HudBinding? binding = null) => new()
        {
            Id = Guid.NewGuid(), Text = text, Anchor = HudAnchor.TopLeft, OffsetX = 12, OffsetY = y, Width = 560,
            Height = 30, FontSize = 17, Color = "#FFE297", Binding = binding
        };
        HudBinding counter = new() { Source = HudValueSource.SessionInt, SessionKey = key };
        var goal = Text("Цель", 8); var other = Text("Цель",42); // Same visible name, distinct UUIDs.
        var owned = Text("Другая логика",76); var hidden = Text("Скрываемая надпись",110); var count = Text("Образцы: ",144,counter);
        var nextGoal = Text("Цель следующей сцены",8);
        var hud = new HudDocument { Version = 1, Texts = [goal,other,owned,hidden,count] };
        var secondHud = new HudDocument { Version = 1, Texts = [nextGoal,Text("Образцы: ",42,counter)] };
        scene = SceneHud.Write(new ScenePlayer(actor.Id,60).Write(scene with { Entities = [actor,first,checkpoint,last,gate] }),hud);
        second = SceneHud.Write(new ScenePlayer(actor2.Id,60).Write(second with { Entities = [actor2,finish] }),secondHud);
        await _projectService.SaveSceneAsync(project,scene);
        await _projectService.SaveSceneAsync(project,second);
        var catalog = await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New(ForgeSceneManifest level) => SceneGraphDraft.Create("Цель миссии",ProjectService.GraphTriggers(level),
            ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),
            ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        SceneGraphDraft Draft(ForgeSceneManifest level, GraphDocument document) => new(document,ProjectService.GraphTriggers(level),
            ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),
            ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var draft = New(scene);
        draft.AttachPersistentCollectible(first,new(key,1,"Собрано: "));
        draft.AttachPersistentCollectible(last,new(key,3,"Собрано: "));
        draft.AttachObjectiveGate(gate,new(key,3,"Ещё не все образцы.",ObjectiveGateAction.ChangeScene,second.SceneId));
        // Preserve the previous Start's effects exactly once; a timer update must never enter this old continuation.
        var start = draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var oldContinuation = draft.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var startCount = draft.AddNode(GraphNodeTypes.CommandSessionInt,40,3000);
        draft.SetProperties(startCount,originalKey,null,1,sessionOperation:"add");
        var oldCaption = draft.AddNode(GraphNodeTypes.SetHudText,320,3000);
        draft.SetProperties(oldCaption,"Авторская надпись",owned.Id,0);
        var oldVisibility = draft.AddNode(GraphNodeTypes.SetHudVisible,600,3000);
        draft.SetProperties(oldVisibility,"",hidden.Id,0,visible:false);
        draft.Connect(start,"out",startCount); draft.Connect(startCount,"out",oldCaption);
        draft.Connect(oldCaption,"out",oldVisibility); draft.Connect(oldVisibility,"out",oldContinuation);
        var originalMessage = draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&
            SceneGraphDraft.ReadValue(n,"text")==EditorLocalization.Get("GraphDefaultMessage")).Id;
        draft.SetProperties(originalMessage,"Старое событие начала",null,0);
        var source = await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var bytes = source.Bytes.ToArray();
        var sceneBytes = File.ReadAllBytes(scene.SceneFilePath);
        var options = new MissionHudRecipeSettings(key,3,goal.Id,initialText,partialText,readyText);
        var pristine = Draft(scene,source.Document);
        var original = pristine.Document;
        if(!MissionHudRecipeSettings.AvailableTexts(scene,original).Select(t=>t.Id).ToHashSet().SetEquals([goal.Id,other.Id]))
            throw new Exception("Mission HUD offered a bound or owned target");
        foreach(var invalid in new[]{options with { CounterKey = CollectibleScriptSettings.FlagKey(first.Id) },options with { CounterKey = "invalid key" },
            options with { Threshold = 0 },options with { Threshold = 1_000_001 },options with { TextId = Guid.NewGuid() },
            options with { TextId = count.Id },options with { TextId = owned.Id },options with { TextId = hidden.Id },options with { ReadyText = " " }})
        {
            try { pristine.InsertMissionHudRecipe(scene,invalid); throw new Exception("Invalid mission HUD accepted"); }
            catch(InvalidOperationException) {}
            if(!ReferenceEquals(pristine.Document,original)||pristine.CanUndo) throw new Exception("Rejected mission HUD altered history");
        }
        var broken = Draft(scene,source.Document); broken.AddNode(GraphNodeTypes.Message,40,3400);
        var brokenOriginal = broken.Document;
        try { broken.InsertMissionHudRecipe(scene,options);throw new Exception("Mission HUD accepted an incomplete graph"); }
        catch(GraphDiagnosticException) {}
        if(!ReferenceEquals(broken.Document,brokenOriginal))throw new Exception("Failed mission compilation altered graph");

        await ShowProjectAsync(project);
        scene = _currentScene!; // The fixture now uses the acquired scene after its explicit setup write.
        var editor = new GraphEditorWindow(_currentProject!,scene,new SceneGraphSource(source.Document,source.Bytes),catalog);
        var opened = editor.ShowDialog<bool>(this);
        Button MainButton(string name) => editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(name));
        async Task Configure(bool apply)
        {
            MainButton("GraphRecipes").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window? modal = null;
            for(int i=0;i<100&&modal is null;i++){modal=editor.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GraphRecipes"));if(modal is null)await Task.Delay(20);}
            if(modal is null)throw new Exception("Mission HUD modal missing");
            T Find<T>(string name)where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Find<ComboBox>("GraphRecipeChoice").SelectedIndex=4; await Task.Delay(60);
                var target=Find<ComboBox>("GraphMissionText"); var suggestion=Find<ComboBox>("GraphMissionSuggestions");
                var resource=Find<TextBox>("GraphMissionCounter"); var threshold=Find<TextBox>("GraphMissionThreshold");
                var insert=Find<Button>("GraphRecipeInsert"); var preview=Find<TextBlock>("GraphMissionPreview");
                if(target.Items.Count!=2||target.SelectedIndex!=-1||insert.IsEnabled||
                    !target.Items.Cast<object>().Any(o=>o.ToString()!.Contains(goal.Id.ToString("D")))||
                    !target.Items.Cast<object>().Any(o=>o.ToString()!.Contains(other.Id.ToString("D")))||
                    !suggestion.Items.Cast<object>().Any(o=>o.ToString()==key)||
                    suggestion.Items.Cast<object>().Any(o=>o.ToString()!.StartsWith(CollectibleScriptSettings.FlagPrefix,StringComparison.Ordinal)))
                    throw new Exception("Mission HUD target/key choices invalid");
                target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()!.Contains(goal.Id.ToString("D")));
                suggestion.SelectedItem=suggestion.Items.Cast<object>().Single(o=>o.ToString()==key);
                threshold.Text="0";await Task.Delay(60);if(insert.IsEnabled)throw new Exception("Invalid threshold accepted in mission modal");
                threshold.Text="3";resource.Text="invalid key";await Task.Delay(60);if(insert.IsEnabled)throw new Exception("Invalid key accepted in mission modal");
                resource.Text=key;
                Find<TextBox>("GraphMissionInitial").Text=initialText;
                Find<TextBox>("GraphMissionProgress").Text=partialText;
                Find<TextBox>("GraphMissionReady").Text=readyText;
                await Task.Delay(80);
                if(!insert.IsEnabled||preview.Text is not { } caption||!caption.Contains(goal.Id.ToString("D"))||!caption.Contains(key)||
                    !caption.Contains(initialText)||!caption.Contains(partialText)||!caption.Contains(readyText)||!caption.Contains("15"))
                    throw new Exception("Mission HUD preview omitted exact target or state");
                if(apply) CaptureTestWindow(modal,"mission-hud-authoring");
                Find<Button>(apply?"GraphRecipeInsert":"GraphRecipeCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100&&modal.IsVisible;i++)await Task.Delay(20);
                if(modal.IsVisible)throw new Exception("Mission modal did not close");
                await Task.Delay(80);
            }
            finally{if(modal.IsVisible)modal.Close();}
        }
        try
        {
            await Task.Delay(80);await Configure(false);
            if(MainButton("GraphUndo").IsEnabled)throw new Exception("Cancelled mission insertion changed history");
            var unchanged=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(unchanged is null||!bytes.SequenceEqual(unchanged.Bytes))throw new Exception("Cancelled mission changed disk");
            await Configure(true);
            var undo=MainButton("GraphUndo");var redo=MainButton("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Mission HUD recipe was not inserted");
            unchanged=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(unchanged is null||!bytes.SequenceEqual(unchanged.Bytes))throw new Exception("Mission HUD auto-saved graph");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Mission insertion did not undo atomically");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(!undo.IsEnabled)throw new Exception("Mission redo unavailable");
            MainButton("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Mission graph was not saved");
        }
        finally{if(editor.IsVisible)editor.Close(false);await opened;}
        var current = await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Mission graph missing");
        var authored = current.Document;
        var added = authored.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).ToArray();
        if(authored.Functions.Length!=source.Document.Functions.Length+1||added.Count(n=>n.NodeTypeId==GraphNodeTypes.CallFunction)!=2||
            added.Count(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==goal.Id)!=3||
            added.Any(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt or GraphNodeTypes.Win or GraphNodeTypes.ChangeScene)||
            source.Document.Connections.Where(edge=>edge.FromNodeId!=start).Any(edge=>!authored.Connections.Contains(edge))||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Mission template wrote state, replaced authored graph or modified scene");
        var duplicate = Draft(scene,authored); var duplicateOriginal=duplicate.Document;
        try{duplicate.InsertMissionHudRecipe(scene,options);throw new Exception("Existing mission caption replaced");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(duplicate.Document,duplicateOriginal))throw new Exception("Duplicate mission modified source");
        // Threshold one and negative values exercise the actual compiled graph without creating a key.
        var once = Draft(scene,source.Document);once.InsertMissionHudRecipe(scene,options with { Threshold=1 });
        foreach(int value in new[]{int.MinValue,0,1,int.MaxValue})
        {
            var session=new GraphSessionState();if(value!=0)session.TryWrite(key,value);
            var graph=once.Compile().Instantiate(session:session);
            var result=graph.Start(new GraphGameSnapshot(100,0,0));
            if(result.Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==goal.Id).HudText!=(value>=1?readyText:initialText)||
                session.Read(key)!=value||value==0&&session.Inspect().Any(pair=>pair.Key==key))
                throw new Exception("Mission HUD threshold one/negative/unset behavior");
        }

        var nextDraft=New(second);nextDraft.AttachObjectiveGate(finish,new(key,3,"Недостаточно.",ObjectiveGateAction.Win));
        nextDraft.InsertMissionHudRecipe(second,options with { TextId=nextGoal.Id });
        var nextGraph=await ProjectService.SaveSceneGraphAsync(project,second,nextDraft.Document,null);
        // The modal explicitly guides the author to the HUD editor when every eligible caption is already owned.
        var nextSource=await ProjectService.ReadSceneGraphSourceAsync(project,second)??throw new Exception("Second mission source missing");
        var occupiedEditor=new GraphEditorWindow(project,second,nextSource,catalog);
        var occupiedOpened=occupiedEditor.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(60);
            occupiedEditor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphRecipes"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window? modal=null;
            for(int i=0;i<100&&modal is null;i++){modal=occupiedEditor.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GraphRecipes"));if(modal is null)await Task.Delay(20);}
            if(modal is null)throw new Exception("No-target mission modal missing");
            try
            {
                modal.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphRecipeChoice").SelectedIndex=4;await Task.Delay(60);
                if(modal.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphMissionText").Items.Count!=0||
                    modal.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="GraphRecipeInsert").IsEnabled||
                    modal.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="GraphRecipeError").Text!=EditorLocalization.Get("GraphMissionNeedsText"))
                    throw new Exception("Mission modal did not explain how to add a free HUD caption");
            }
            finally{modal.Close();}
        }
        finally{if(occupiedEditor.IsVisible)occupiedEditor.Close(false);await occupiedOpened;}

        // Run the same authored source through the actual editor F5/F6 entrypoints, not only a direct native world.
        try
        {
            OnRunClick(this,new RoutedEventArgs()); OnPauseRuntimeClick(this,new RoutedEventArgs());
            var f5=_runtimeService??throw new Exception("Mission F5 did not start");
            var view=_runtimePreview??throw new Exception("Mission F5 view missing");
            f5.SetPreviewFocus(true);f5.SetMovementKey(3,true);
            for(int i=0;i<45;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            f5.SetMovementKey(3,false);
            if(f5.SessionState.Read(key)!=1||f5.Hud.Texts.Single(t=>t.Id==goal.Id).Text!=partialText||
                !view.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==partialText))
                throw new Exception("Mission F5/F6 did not refresh the actual HUD");
            CaptureTestWindow(view,"mission-hud-f5");
        }
        finally{StopRuntime();}

        EngineRuntimeService Start(ForgeSceneManifest level,CompiledGraph graph,GraphSessionState? state=null,PreviewCheckpoint? saved=null,string? dir=null)
        {
            var player=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(dir??directory,level.Entities,level.Entities.Single(e=>e.Id==player.Id),player.Speed,
                SceneMovementKeys.Read(level),saved,graph,SceneHud.Read(level),state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int direction,int ticks)
        {
            world.SetMovementKey(direction,true);
            for(int i=0;i<ticks&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();
            world.SetMovementKey(direction,false);
        }
        static void Refresh(EngineRuntimeService world){for(int i=0;i<MissionHudRecipeSettings.RefreshTicks;i++)world.Step();}
        string Caption(EngineRuntimeService world,Guid id)=>world.Hud.Texts.Single(t=>t.Id==id).Text;
        void Expect(EngineRuntimeService world,Guid id,string text,int value)
        {
            if(Caption(world,id)!=text||world.SessionState.Read(key)!=value||world.ReadHudValue(counter)!=value||world.InspectLogic()?.Error is not null)
                throw new Exception($"Mission HUD stale at {value}: {Caption(world,id)}");
        }

        PreviewCheckpoint snapshot;GraphSessionState carried;
        using(var world=Start(scene,current.Compiled))
        {
            Expect(world,goal.Id,initialText,0);
            if(world.SessionState.Inspect().Any(p=>p.Key==key)||world.SessionState.Read(originalKey)!=1||
                Caption(world,owned.Id)!="Авторская надпись"||world.IsHudVisible(hidden.Id)||Caption(world,other.Id)!=other.Text||
                world.LogicStatus!="Старое событие начала")
                throw new Exception("Mission Start wrote the counter or changed authored behavior");
            var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Read(scene));preview.Show();
            try
            {
                await Task.Delay(80);preview.Render(world.CaptureSnapshot());
                TextBlock Label(Guid id)=>(TextBlock)preview.GetVisualDescendants().OfType<Border>().Single(b=>b.Tag is Guid tag&&tag==id).Child!;
                var live=Label(goal.Id);if(live.Text!=initialText)throw new Exception("Mission initial F5 caption missing");
                Move(world,3,40);Refresh(world);preview.Render(world.CaptureSnapshot());
                Expect(world,goal.Id,partialText,1);
                if(!ReferenceEquals(live,Label(goal.Id))||live.Text!=partialText||Label(count.Id).Text!="Образцы: 1"||
                    world.SessionState.Read(originalKey)!=1||world.LogicStatus!="Собрано: 1")
                    throw new Exception("Mission timer rebuilt HUD, repeated Start or replaced status");
                Move(world,3,50);snapshot=world.CaptureCheckpoint()??throw new Exception("Mission checkpoint missing");
                if(snapshot.SharedState?.Read(key)!=1)throw new Exception("Mission checkpoint omitted progress");
                Move(world,3,60);Refresh(world);preview.Render(world.CaptureSnapshot());
                Expect(world,goal.Id,readyText,4);
                if(live.Text!=readyText||Label(count.Id).Text!="Образцы: 4"||!ReferenceEquals(live,Label(goal.Id))||world.GameEnded)
                    throw new Exception("Mission complete UI or unintended terminal command");
                // Observes changes from other trusted session writers, including downward transitions.
                if(!world.SessionState.TryWrite(key,1))throw new Exception("Session edit fixture");Refresh(world);Expect(world,goal.Id,partialText,1);
                world.SessionState.TryWrite(key,-2);Refresh(world);Expect(world,goal.Id,initialText,-2);
                world.SessionState.TryWrite(key,4);Refresh(world);Expect(world,goal.Id,readyText,4);
            }
            finally{preview.Close();world.SetPreviewFocus(true);}
            Move(world,3,100);
            if(world.PendingScene!=second.SceneId||world.GameEnded||world.SessionState.Read(key)!=4)throw new Exception("Mission objective gate did not transition");
            carried=world.SessionState;
        }
        using(var world=Start(second,nextGraph.Compiled,carried))
        {
            Expect(world,nextGoal.Id,readyText,4);
            Move(world,3,100);if(!world.GameWon||world.GameLost)throw new Exception("Mission gate did not finish in second scene");
        }
        var store=new ProjectForge.Gameplay.CheckpointSaveStore(Path.Combine(root.FullName,"MissionSaves"),project.ProjectId);
        store.Save(GameCheckpointPersistence.Capture(project.ProjectId,scene.SceneId,snapshot));
        var restored=GameCheckpointPersistence.Restore(project.ProjectId,catalog,store.Load());
        using(var world=Start(restored.Scene,current.Compiled,saved:restored.Checkpoint))
        {
            Expect(world,goal.Id,partialText,1);
            if(carried.Read(key)!=4)throw new Exception("Mission restore changed another session");
        }
        // Gate remains independently locked if the route bypasses both pickup triggers.
        using(var world=Start(scene,current.Compiled))
        {
            Move(world,0,30);Move(world,3,200);Move(world,2,30);
            Expect(world,goal.Id,initialText,0);
            if(world.PendingScene is not null||world.GameEnded||world.LogicStatus?.Contains("0",StringComparison.Ordinal)!=true)
                throw new Exception("Mission gate accepted missing items");
        }

        // Exported Data opens through the real standalone window. Movement, timer, and destination caption run normally.
        string runtime=Path.Combine(root.FullName,"MissionRuntimeFixture"),parent=Path.Combine(root.FullName,"MissionExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var game=RuntimePreviewWindow.OpenGame(data,Path.Combine(root.FullName,"MissionGameSaves"));
        try
        {
            game.Show();
            bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==text);
            async Task Until(Func<bool> test,string error)
            {for(int i=0;i<140&&!test();i++)await Task.Delay(50);if(!test())throw new Exception(error);}
            await Until(()=>Displays(initialText),"Exported mission initial caption missing");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.D});
            await Until(()=>Displays(partialText)&&Displays("Образцы: 1"),"Exported mission intermediate caption missing");
            await Until(()=>game.GameSceneIdForTest==second.SceneId&&game.Title==project.Name&&Displays(readyText)&&Displays("Образцы: 4"),
                "Exported mission gate or destination caption missing");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.D});
        }
        finally{game.Close();}
        // HUD and function identities are scene-local. Duplicating a scene preserves their internal UUID links,
        // remaps collectible actors/flags, and keeps the deliberately shared mission counter exact.
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия цели");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Copied mission graph missing");
        if(copy.SceneId==scene.SceneId||copyGraph.Document.GraphId==current.Document.GraphId||
            copy.Entities.Any(entity=>scene.Entities.Any(originalEntity=>originalEntity.Id==entity.Id))||
            !SceneHud.Read(copy).Texts.Any(text=>text.Id==goal.Id)||
            copyGraph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==goal.Id)!=3||
            copyGraph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key)<3)
            throw new Exception("Copied mission lost its local HUD links or shared key");
        var copiedState=new GraphSessionState();copiedState.TryWrite(key,3);
        using(var world=Start(copy,copyGraph.Compiled,copiedState))Expect(world,goal.Id,readyText,3);
        var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(disk is null||!current.Bytes.SequenceEqual(disk.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Mission runtime/export changed authored source");
    }
}
