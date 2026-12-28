using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author both required conditions through the real picker, then play the puzzle in F5 and exported Data.</summary>
    private async Task VerifyCompositeGateRecipeAsync(DirectoryInfo root)
    {
        const string keys="Puzzle.Keys",power="Puzzle.Power",blocked="Нужны ключ и питание.";
        var project=await _projectService.CreateAsync(root.FullName,"Два условия");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var destination=await _projectService.CreateSceneAsync(project,"Соседняя сцена");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var gate=Zone("Выход",60);var item=ForgeSceneSprite2D.Write(Zone("Ключ",120),sprite);var toggle=Zone("Питание",180);
        HudText Text(string caption,string key,double y)=>new(){Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=y,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var hud=new HudDocument{Version=1,Texts=[Text("Ключи: ",keys,8),Text("Питание: ",power,42)]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,gate,item,toggle]}),hud);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Два условия",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var initial=New();initial.AttachPersistentCollectible(item,new(keys,1,"Ключи: "));
        var switchSettings=new SharedSwitchSettings(power,"Питание включено","Питание выключено","E",null);
        initial.AttachSharedSwitch(scene,toggle,switchSettings);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="CompositeGate");
        if(preset.Unavailable(scene,gate,false,false) is not null||preset.Unavailable(scene,player,false,false) is null)
            throw new Exception("Composite gate catalog eligibility");
        var settings=new CompositeGateSettings(keys,1,power,1,blocked,ObjectiveGateAction.Win);
        if((settings with{SecondKey=keys}).IsValid||(settings with{SecondThreshold=0}).IsValid||
            (settings with{SecondKey=CollectibleScriptSettings.FlagKey(item.Id)}).IsValid)
            throw new Exception("Composite gate accepts invalid requirements");
        var transition=New();transition.AttachCompositeGate(gate,settings with{Action=ObjectiveGateAction.ChangeScene,Destination=destination.SceneId});
        var ready=new GraphSessionState();ready.TryWrite(keys,2);ready.TryWrite(power,1);
        var direct=transition.Compile().Instantiate(session:ready);direct.Start();
        var result=direct.Enter(gate.Id);
        if(!result.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==destination.SceneId)||ready.Read(keys)!=2||ready.Read(power)!=1)
            throw new Exception("Composite gate transition or read-only requirements");
        var alternative=New();var any=settings with{RequireBoth=false};alternative.AttachCompositeGate(gate,any);
        var anyGraph=alternative.Compile();
        foreach(var (a,b,won) in new[]{(0,0,false),(2,0,true),(0,1,true),(2,1,true)})
        {
            var values=new GraphSessionState();values.TryWrite(keys,a);values.TryWrite(power,b);
            var run=anyGraph.Instantiate(session:values);run.Start();var outcome=run.Enter(gate.Id);
            if(outcome.Commands.Any(c=>c.Kind==GraphGameCommandKind.Win)!=won||
               values.Read(keys)!=a||values.Read(power)!=b||!won&&outcome.Message!=any.FailurePrefix(true)+"0")
                throw new Exception("Composite OR truth table/read-only state mismatch");
        }
        await ShowProjectAsync(project);RefreshHierarchy(gate.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<120&&!ok();i++)await Task.Delay(50);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Composite gate picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=10;
            var first=Find<TextBox>("TriggerObjectiveCounter");var second=Find<TextBox>("TriggerCompositeKey");
            var secondThreshold=Find<TextBox>("TriggerCompositeThreshold");var apply=Find<Button>("TriggerScriptApply");
            await Until(()=>second.IsEffectivelyVisible,"Composite fields missing");
            first.Text=keys;second.Text=power;Find<TextBox>("TriggerObjectiveBlockedText").Text=blocked;
            await Until(()=>apply.IsEnabled,"Composite valid requirements unavailable");
            second.Text=keys;await Until(()=>!apply.IsEnabled,"Composite alias accepted");
            second.Text=power;await Until(()=>apply.IsEnabled,"Composite valid second key not restored");
            secondThreshold.Text="0";await Until(()=>!apply.IsEnabled,"Composite accepted zero threshold");
            secondThreshold.Text="1";await Until(()=>apply.IsEnabled,"Composite threshold not restored");
            var outcome=Find<ComboBox>("TriggerObjectiveOutcome");var target=Find<ComboBox>("TriggerObjectiveDestination");
            outcome.SelectedIndex=1;await Until(()=>target.IsEffectivelyVisible&&!apply.IsEnabled,"Composite transition accepted missing destination");
            target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()!.Contains(destination.SceneId.ToString("D")));
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerObjectivePreview").Text?.Contains(destination.SceneId.ToString("D"))==true,"Composite preview missing exact target");
            outcome.SelectedIndex=0;
            var mode=Find<ComboBox>("TriggerCompositeMode");
            mode.SelectedIndex=1;
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerObjectivePreview").Text==EditorLocalization.Format("ScriptCompositeAnyPreview",keys,1,power,1,EditorLocalization.Get("ScriptObjectiveWin"),blocked),"Composite OR preview omitted requirements");
            mode.SelectedIndex=0;
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerObjectivePreview").Text==EditorLocalization.Format("ScriptCompositePreview",keys,1,power,1,EditorLocalization.Get("ScriptObjectiveWin"),blocked),"Composite AND preview omitted requirements");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Composite picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Composite graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Composite missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Composite not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Composite redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Composite graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Composite graph missing");
        var added=authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).ToArray();
        if(added.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt)!=2||added.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt)||
            source.Document.Connections.Any(edge=>!authored.Document.Connections.Contains(edge)))
            throw new Exception("Composite changed existing graph or shared session");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Composite F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Expect(int a,int b,bool won=false)
            {if(world.SessionState.Read(keys)!=a||world.SessionState.Read(power)!=b||world.GameWon!=won||world.GameLost)throw new Exception("Composite state mismatch");}
            Walk(3,60);Expect(0,0);if(world.LogicStatus!=settings.FailurePrefix(false)+"0")throw new Exception("Composite first requirement missing");
            Walk(3,60);Expect(1,0);Walk(1,60);Expect(1,0);if(world.LogicStatus!=settings.FailurePrefix(true)+"0")throw new Exception("Composite second requirement missing");
            Walk(3,120);world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);Expect(1,1);
            Walk(1,120);Expect(1,1,true);
        }finally{StopRuntime();}
        string runtimePath=Path.Combine(root.FullName,"CompositeRuntimeFixture"),parent=Path.Combine(root.FullName,"CompositeExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtimePath);
        var exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"CompositeSaves"));
        try
        {
            game.Show();
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==t);
            void Key(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
            await Until(()=>Displays("Ключи: 0")&&Displays("Питание: 0"),"Composite exported initial HUD");
            Key(PhysicalKey.D,true);await Until(()=>Displays(settings.FailurePrefix(false)+"0"),"Composite exported first requirement");
            await Until(()=>Displays("Ключи: 1"),"Composite exported key unreachable");Key(PhysicalKey.D,false);
            Key(PhysicalKey.A,true);await Until(()=>Displays(settings.FailurePrefix(true)+"0"),"Composite exported second requirement");Key(PhysicalKey.A,false);
            Key(PhysicalKey.D,true);await Until(()=>Displays(switchSettings.NearPrompt),"Composite exported switch unreachable");Key(PhysicalKey.D,false);
            Key(PhysicalKey.E,true);await Until(()=>Displays("Питание: 1"),"Composite exported switch not set");Key(PhysicalKey.E,false);
            Key(PhysicalKey.A,true);await Until(()=>Displays(EditorLocalization.Get("ScriptObjectiveReached"))&&Displays("Ключи: 1")&&Displays("Питание: 1")&&
                game.GetVisualDescendants().OfType<Button>().Any(b=>b.Content?.ToString()==EditorLocalization.Get("GameRetry")&&b.IsEffectivelyVisible),"Composite exported victory missing");
            Key(PhysicalKey.A,false);
        }finally{game.Close();}

        // Generate the alternative from the original authoring graph and verify a fresh real F5
        // run can win with just the key, without activating the second condition.
        initial.AttachCompositeGate(gate,any);
        await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,authored.Digest);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Composite OR F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Walk(int direction,int ticks)
            {
                world.SetMovementKey(direction,true);
                for(int i=0;i<ticks&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
                world.SetMovementKey(direction,false);
            }
            Walk(3,60);if(world.GameEnded||world.LogicStatus!=any.FailurePrefix(true)+"0")throw new Exception("Composite OR admitted neither condition");
            Walk(3,60);Walk(1,60);
            if(!world.GameWon||world.GameLost||world.SessionState.Read(keys)!=1||world.SessionState.Read(power)!=0)
                throw new Exception("Composite OR failed first-only victory");
        }finally{StopRuntime();}
    }


    /// <summary>Exercise the bounded preview and explicit destination selection, without creating any graph.</summary>
    private async Task VerifyObjectiveGatePickerAsync()
    {
        const string counter = "Inventory.Crystals";
        var a = new PortalRepairWindow.Destination(Guid.NewGuid(),"Лаборатория","A.forgeScene",42,DateTime.UnixEpoch);
        var b = new PortalRepairWindow.Destination(Guid.NewGuid(),"Лаборатория","B.forgeScene",42,DateTime.UnixEpoch);
        var picker = new TriggerScriptPickerWindow(counterKeys:[counter,counter,CollectibleScriptSettings.FlagKey(Guid.NewGuid())],
            canObjective:true,destinations:[a,b]);
        var opened = picker.ShowDialog<TriggerScriptSelection?>(this);
        T Find<T>(string name) where T:Control => picker.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(70);
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            var key=Find<TextBox>("TriggerObjectiveCounter");var threshold=Find<TextBox>("TriggerObjectiveThreshold");
            var blocked=Find<TextBox>("TriggerObjectiveBlockedText");var outcome=Find<ComboBox>("TriggerObjectiveOutcome");
            var target=Find<ComboBox>("TriggerObjectiveDestination");var suggestions=Find<ComboBox>("TriggerObjectiveSuggestions");
            var preview=Find<TextBlock>("TriggerObjectivePreview");var apply=Find<Button>("TriggerScriptApply");
            if(!key.IsVisible||key.Text!="Items.Collected"||threshold.Text!="1"||target.IsVisible||!apply.IsEnabled||
                suggestions.Items.Count!=1||preview.Text?.Contains("Items.Collected",StringComparison.Ordinal)!=true)
                throw new Exception("Objective defaults or preview");
            key.Text="bad key";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted invalid key");
            key.Text=CollectibleScriptSettings.FlagKey(Guid.NewGuid());await Task.Delay(60);
            if(apply.IsEnabled)throw new Exception("Objective accepted private item flag");
            suggestions.SelectedIndex=0;await Task.Delay(60);
            if(key.Text!=counter||!apply.IsEnabled)throw new Exception("Objective suggestion did not fill draft key");
            threshold.Text="0";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted zero threshold");
            threshold.Text="1000001";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted oversized threshold");
            threshold.Text="5";blocked.Text=" ";await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective accepted blank hint");
            blocked.Text="Сначала соберите образцы.";outcome.SelectedIndex=1;await Task.Delay(60);
            if(!target.IsVisible||apply.IsEnabled||target.Items.Count!=2)throw new Exception("Objective transition without explicit destination");
            target.SelectedItem=b;await Task.Delay(60);
            if(!apply.IsEnabled||preview.Text?.Contains(b.Id.ToString("D"),StringComparison.Ordinal)!=true||
                preview.Text?.Contains(counter,StringComparison.Ordinal)!=true)
                throw new Exception("Objective preview omitted exact target or counter");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||
                await opened!=new TriggerScriptSelection(5,null,null,new ObjectiveGateSettings(counter,5,"Сначала соберите образцы.",ObjectiveGateAction.ChangeScene,b.Id)))
                throw new Exception("Objective picker did not return selected same-name scene by UUID");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}

        picker=new TriggerScriptPickerWindow(canObjective:true);
        opened=picker.ShowDialog<TriggerScriptSelection?>(this);
        try
        {
            await Task.Delay(70);Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            var apply=Find<Button>("TriggerScriptApply");var outcome=Find<ComboBox>("TriggerObjectiveOutcome");
            outcome.SelectedIndex=1;await Task.Delay(60);if(apply.IsEnabled)throw new Exception("Objective allowed transition with no other scene");
            outcome.SelectedIndex=0;await Task.Delay(60);if(!apply.IsEnabled)throw new Exception("Objective blocked victory without other scene");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||
                await opened!=new TriggerScriptSelection(5,null,null,ObjectiveGateSettings.Default))
                throw new Exception("Objective victory default not returned");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}

        picker=new TriggerScriptPickerWindow(canObjective:false,destinations:[a]);
        opened=picker.ShowDialog<TriggerScriptSelection?>(this);
        try
        {
            await Task.Delay(70);Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=5;await Task.Delay(60);
            if(Find<Button>("TriggerScriptApply").IsEnabled||Find<TextBlock>("TriggerScriptStatus").Text!=EditorLocalization.Get("ScriptObjectiveIneligible"))
                throw new Exception("Objective attached to an ineligible collider");
            Find<Button>("TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not null)
                throw new Exception("Objective cancel returned a configuration");
        }
        finally{if(picker.IsVisible)picker.Close();await opened;}
    }

    /// <summary>Author both terminal outcomes; verify source preservation, read-only gate state, re-entry and export.</summary>
    private async Task VerifyObjectiveGateRecipeAsync(DirectoryInfo root)
    {
        await VerifyObjectiveGatePickerAsync();
        const string count="Inventory.Crystals", startMessage="Original start", exitMessage="Original exit";
        var project=await _projectService.CreateAsync(root.FullName,"Objective gate recipe");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene=await _projectService.LoadMainSceneAsync(project);
        var portalScene=await _projectService.CreateSceneAsync(project,"Portal objective");
        var destination=await _projectService.CreateSceneAsync(project,"Destination chamber");

        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Object("Actor",0),new SceneBox2D(4,4));
        var gate=Object("Victory gate",100);
        var portalPlayer=SceneBox2D.Write(Object("Portal actor",0),new SceneBox2D(4,4));
        var portalGate=SceneBox2D.Write(Object("Transition gate",100),new SceneBox2D(12,30,IsTrigger:true));
        var binding=new HudBinding {Source=HudValueSource.SessionInt,SessionKey=count};
        HudDocument Hud()=>new(){Version=1,Texts=[new HudText{Id=Guid.NewGuid(),Text="Collected: ",Anchor=HudAnchor.TopLeft,
            OffsetX=6,OffsetY=6,Width=220,Height=30,FontSize=16,Color="#FFFFFF",Binding=binding}]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with {Entities=[player,gate]}),Hud());
        portalScene=SceneHud.Write(new ScenePlayer(portalPlayer.Id,60).Write(portalScene with {Entities=[portalPlayer,portalGate]}),Hud());
        await _projectService.SaveSceneAsync(project,scene);
        await _projectService.SaveSceneAsync(project,portalScene);
        var preset=MechanicPreset.All.Single(p=>p.Id=="ObjectiveGate");
        var oldFinish=SceneBox2D.Write(gate,new SceneBox2D(6,20,IsTrigger:true,TriggerAction:3));
        var oldPortal=SceneBox2D.Write(gate,new SceneBox2D(6,20,IsTrigger:true,TriggerAction:7,TargetScene:destination.SceneId));
        var solid=SceneBox2D.Write(gate,new SceneBox2D(6,20));
        if(preset.Unavailable(scene,gate,false,false) is not null||preset.Unavailable(portalScene,portalGate,false,false) is not null||
            preset.Unavailable(scene,oldFinish,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,oldPortal,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,solid,false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,gate with {Enabled=false},false,false)!="ScriptObjectiveIneligible"||
            preset.Unavailable(scene,player,false,false)is null)
            throw new Exception("Objective catalog permitted native terminal action, solid, disabled or player");

        // The novice flow begins through the actual mechanics catalog and a separate, ordinary scene undo.
        await ShowProjectAsync(project);RefreshHierarchy(gate.Id);ResetHistory();RefreshHierarchy(gate.Id);
        var browse=ShowMechanicsAsync();MechanicsWindow? window=null;
        try
        {
            for(int i=0;i<100&&window is null;i++)
            {window=OwnedWindows.OfType<MechanicsWindow>().SingleOrDefault(w=>w.IsVisible);if(window is null)await Task.Delay(20);}
            if(window is null)throw new Exception("Objective catalog missing");
            var list=window.GetVisualDescendants().OfType<ListBox>().Single(x=>x.Name=="MechanicList");
            list.SelectedItem=preset;await Task.Delay(80);
            var apply=window.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="MechanicApply");
            if(!apply.IsEnabled||SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not null)
                throw new Exception("Objective preset changed authoring before apply");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await browse;
        }
        finally{if(window?.IsVisible==true)window.Close();await browse;}
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not {IsTrigger:true,TriggerAction:0})
            throw new Exception("Objective preset did not make passive trigger");
        MoveHistory(false);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not null)throw new Exception("Objective preset undo");
        MoveHistory(true);
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==gate.Id)) is not {IsTrigger:true,TriggerAction:0}||!await SaveCurrentAsync())
            throw new Exception("Objective preset redo/save");
        scene=_currentScene!;gate=scene.Entities.Single(e=>e.Id==gate.Id);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);

        var initial=SceneGraphDraft.Create("Existing game logic",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var startText=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        initial.SetProperties(startText,startMessage,null,0);
        var exit=initial.AddNode(GraphNodeTypes.TriggerExit,40,300);initial.SetProperties(exit,"",gate.Id,0);
        var exitText=initial.AddNode(GraphNodeTypes.Message,320,300);initial.SetProperties(exitText,exitMessage,null,0);
        var exitEnd=initial.AddNode(GraphNodeTypes.End,600,300);initial.Connect(exit,"out",exitText);initial.Connect(exitText,"out",exitEnd);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var sourceBytes=source.Bytes.ToArray();
        var outcome=new ObjectiveGateSettings(count,5,"Соберите образцы.",ObjectiveGateAction.Win);
        async Task Edit(bool save)
        {
            var graph=new GraphEditorWindow(project,scene with {SourceRevision=_savedSceneRevision},new SceneGraphSource(source.Document,source.Bytes),catalog,gate.Id,
                scriptRecipe:5,objective:outcome);
            var opened=graph.ShowDialog<bool>(this);
            try
            {
                await Task.Delay(100);
                Button Find(string key)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
                var undo=Find("GraphUndo");var redo=Find("GraphRedo");
                var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
                if(!undo.IsEnabled||disk is null||!sourceBytes.SequenceEqual(disk.Bytes))throw new Exception("Objective graph preview changed source");
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
                if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Objective recipe not one undo step");
                redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
                if(!undo.IsEnabled)throw new Exception("Objective redo unavailable");
                if(save)Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else graph.Close(false);
                if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened!=save)throw new Exception("Objective graph modal save/cancel");
            }
            finally{if(graph.IsVisible)graph.Close(false);await opened;}
        }
        await Edit(false);
        var canceled=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(canceled is null||!sourceBytes.SequenceEqual(canceled.Bytes))throw new Exception("Objective cancel changed graph bytes");
        await Edit(true);
        var finishGraph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Objective victory graph missing");
        var nodes=finishGraph.Document.Nodes;
        if(!nodes.Any(n=>n.Id==startText&&SceneGraphDraft.ReadValue(n,"text")==startMessage)||
            !nodes.Any(n=>n.Id==exitText&&SceneGraphDraft.ReadValue(n,"text")==exitMessage)||
            source.Document.Connections.Any(edge=>!finishGraph.Document.Connections.Any(e=>e.Id==edge.Id&&e.FromNodeId==edge.FromNodeId&&e.ToNodeId==edge.ToNodeId))||
            nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt))
            throw new Exception("Objective overwrote existing flow or wrote shared session state");
        var confirmed=new SceneGraphDraft(finishGraph.Document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene));
        var unchanged=confirmed.Document;
        Guid authoredEntry=confirmed.AttachObjectiveGate(gate,outcome with {Threshold=9});
        if(!ReferenceEquals(confirmed.Document,unchanged)||confirmed.Find(authoredEntry)?.NodeTypeId!=GraphNodeTypes.TriggerEnter)
            throw new Exception("Objective rewrote an existing enter handler");
        // Source graph's other events retain their exact topology, and the gate does not write new keys.
        var empty=new GraphSessionState();
        var instance=finishGraph.Compiled.Instantiate(session:empty);instance.Start();
        var rejected=instance.Enter(gate.Id);
        if(rejected.Message!=outcome.FailurePrefix+"0"||rejected.Commands.Length!=0||empty.Count!=0)
            throw new Exception("Unset objective must show zero without creating a key");

        // Separate scene: select another scene UUID for success. Invalid mode, target, key or existing broken flow cannot change history.
        catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var draft=SceneGraphDraft.Create("Transition condition",ProjectService.GraphTriggers(portalScene),
            ProjectService.GraphSceneTargets(portalScene,catalog),ProjectService.GraphEntities(portalScene));
        var portalOptions=outcome with {Action=ObjectiveGateAction.ChangeScene,Destination=destination.SceneId};
        var originalDraft=draft.Document;
        foreach(var invalid in new[]{portalOptions with {Destination=null},portalOptions with {Destination=portalScene.SceneId},
            portalOptions with {Destination=Guid.NewGuid()},portalOptions with {Threshold=0},portalOptions with {Threshold=1_000_001},
            portalOptions with {CounterKey=CollectibleScriptSettings.FlagKey(portalGate.Id)}})
        {
            try{draft.AttachObjectiveGate(portalGate,invalid);throw new Exception("Invalid objective configuration attached");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Invalid objective config changed graph");
        }
        var invalidGraph=new SceneGraphDraft(originalDraft,ProjectService.GraphTriggers(portalScene),
            ProjectService.GraphSceneTargets(portalScene,catalog),ProjectService.GraphEntities(portalScene));
        invalidGraph.AddNode(GraphNodeTypes.Message,100,900); // Deliberately missing outgoing edge.
        var invalidSnapshot=invalidGraph.Document;
        try{invalidGraph.AttachObjectiveGate(portalGate,portalOptions);throw new Exception("Objective attached to incomplete existing graph");}
        catch(GraphDiagnosticException){}
        if(!ReferenceEquals(invalidGraph.Document,invalidSnapshot))throw new Exception("Failed compile changed original graph");

        draft.AttachObjectiveGate(portalGate,portalOptions);
        var portalDocument=draft.Document;
        draft.Undo(false);if(!ReferenceEquals(draft.Document,originalDraft))throw new Exception("Objective transition insertion not atomic");
        draft.Undo(true);if(!ReferenceEquals(draft.Document,portalDocument))throw new Exception("Objective transition redo identity");
        var portalGraph=await ProjectService.SaveSceneGraphAsync(project,portalScene,portalDocument,null);

        EngineRuntimeService Start(ForgeSceneManifest level,CompiledGraph graph,GraphSessionState? state=null,string? projectDirectory=null)
        {
            var control=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(projectDirectory??directory,level.Entities,level.Entities.Single(e=>e.Id==control.Id),control.Speed,
                SceneMovementKeys.Read(level),graph:graph,hud:SceneHud.Read(level),session:state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int key,int ticks)
        {
            world.SetMovementKey(key,true);
            for(int i=0;i<ticks&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();
            world.SetMovementKey(key,false);
        }
        GraphSessionState shared;
        using(var world=Start(scene,finishGraph.Compiled))
        {
            if(world.LogicStatus!=startMessage)throw new Exception("Objective displaced authored Start");
            Move(world,3,100);
            if(world.GameEnded||world.PendingScene.HasValue||world.LogicStatus!=outcome.FailurePrefix+"0"||world.SessionState.Count!=0||
                world.ReadHudValue(binding)!=0)throw new Exception("Objective allowed empty shared counter");
            world.SessionState.TryWrite(count,4);world.Step();
            if(world.GameEnded||world.LogicStatus!=outcome.FailurePrefix+"0")throw new Exception("Objective retriggered while standing in zone");
            Move(world,1,100);if(world.LogicStatus!=exitMessage)throw new Exception("Objective displaced authored Exit");
            Move(world,3,100);
            if(world.GameEnded||world.LogicStatus!=outcome.FailurePrefix+"4"||world.SessionState.Read(count)!=4)
                throw new Exception("Objective accepted partial progress");
            world.SessionState.TryWrite(count,5);world.Step();
            if(world.GameEnded)throw new Exception("Objective completed without fresh entry");
            Move(world,1,100);Move(world,3,100);
            if(!world.GameWon||world.GameLost||world.PendingScene.HasValue||world.SessionState.Read(count)!=5||
                world.ReadHudValue(binding)!=5||world.LogicStatus!=EditorLocalization.Get("ScriptObjectiveReached"))
                throw new Exception("Objective equality victory or shared count changed");
            shared=world.SessionState;
        }
        using(var locked=Start(portalScene,portalGraph.Compiled))
        {
            locked.SessionState.TryWrite(count,4);Move(locked,3,100);
            if(locked.GameEnded||locked.PendingScene.HasValue||locked.LogicStatus!=portalOptions.FailurePrefix+"4"||
                locked.SessionState.Read(count)!=4)throw new Exception("Conditional portal allowed insufficient shared progress");
        }
        shared.TryWrite(count,6);
        using(var passed=Start(portalScene,portalGraph.Compiled,shared))
        {
            Move(passed,3,100);
            if(passed.PendingScene!=destination.SceneId||passed.GameEnded||passed.SessionState.Read(count)!=6)
                throw new Exception("Conditional portal overshoot/target or shared count changed");
        }

        // Copying a scene remaps only its gate entity, not the intentionally shared counter or selected destination UUID.
        var copied=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(portalScene.SceneFilePath),"Objective gate copy");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copied)??throw new Exception("Copied objective graph missing");
        var copiedGate=copied.Entities.Single(e=>e.Name==portalGate.Name);
        var copiedEnter=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter);
        var copiedCondition=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt);
        var copiedTarget=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ChangeScene);
        if(copiedGate.Id==portalGate.Id||SceneGraphDraft.ReadId(copiedEnter,"entity_id")!=copiedGate.Id||
            SceneGraphDraft.ReadValue(copiedCondition,"key")!=count||SceneGraphDraft.ReadId(copiedTarget,"scene_id")!=destination.SceneId)
            throw new Exception("Objective duplicate target or shared key changed");
        using(var copyWorld=Start(copied,copiedGraph.Compiled,shared))
        {
            Move(copyWorld,3,100);
            if(copyWorld.PendingScene!=destination.SceneId||copyWorld.SessionState.Read(count)!=6)
                throw new Exception("Copied objective gate broken");
        }

        // The same ordinary graph, its full scene catalog and exact target are packaged in Data.
        string runtime=Path.Combine(root.FullName,"ObjectiveRuntimeFixture"), parent=Path.Combine(root.FullName,"ObjectiveExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,portalScene,portalScene.SceneId);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedCatalog=await _projectService.LoadSceneCatalogAsync(exported);
        var exportedPortal=exportedCatalog.Single(s=>s.SceneId==portalScene.SceneId);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedPortal)??throw new Exception("Exported objective graph missing");
        if(exported.DefaultScene!=portalScene.SceneId||!exportedCatalog.Any(s=>s.SceneId==destination.SceneId))
            throw new Exception("Exported conditional portal target missing");
        using(var exportedWorld=Start(exportedPortal,exportedGraph.Compiled,shared,projectDirectory:data))
        {
            Move(exportedWorld,3,100);
            if(exportedWorld.PendingScene!=destination.SceneId||exportedWorld.SessionState.Read(count)!=6)
                throw new Exception("Exported conditional portal broken");
        }
        var finishDisk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var portalDisk=await ProjectService.ReadSceneGraphSourceAsync(project,portalScene);
        if(finishDisk is null||portalDisk is null||!finishGraph.Bytes.SequenceEqual(finishDisk.Bytes)||!portalGraph.Bytes.SequenceEqual(portalDisk.Bytes))
            throw new Exception("Objective runtime/export changed authored graphs");
    }
}
