using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author explicit player control captions through the control map and verify actual gameplay/export identity.</summary>
    private async Task VerifyGameInputLabelsAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error){for(int i=0;i<200&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        var project=await _projectService.CreateAsync(root.FullName,"Подписи управления");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var player=SceneBox2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player"},new SceneBox2D(14,14));
        var checkpoint=SceneBox2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Checkpoint"},new SceneBox2D(38,38,IsTrigger:true,TriggerAction:6));
        scene=SceneCheckpointAutosave.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,checkpoint]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Control labels",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene));
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid Entry(string type,string key,string text)
        {
            var entry=draft.AddNode(type,10,160);draft.SetProperties(entry,key,null,0);
            var message=draft.AddNode(GraphNodeTypes.Message,280,160);draft.SetProperties(message,text,null,0);
            draft.Connect(entry,"out",message);draft.Connect(message,"out",end);return entry;
        }
        Guid press=Entry(GraphNodeTypes.KeyDown,"E","Actual interaction"),release=Entry(GraphNodeTypes.KeyUp,"R","Actual reset");
        var graph=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        await ShowProjectAsync(project);project=_currentProject!;var baseline=_currentScene!;
        string graphFile=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] sceneBytes=File.ReadAllBytes(baseline.SceneFilePath),graphBytes=File.ReadAllBytes(graphFile);
        async Task<GameInputLabelsWindow> Open()
        {
            await Until(()=>!_controlMapBusy,"Previous controls edit still active");
            Click(SceneControlMapButton);
            await Until(()=>OwnedWindows.OfType<SceneControlMapWindow>().Any(w=>w.IsVisible),"Control map did not open for labels");
            var map=OwnedWindows.OfType<SceneControlMapWindow>().Single(w=>w.IsVisible);
            var action=Find<Button>(map,"ControlMapEditLabels");
            if(!action.IsEnabled)throw new Exception("Valid input labels authoring unavailable");
            Click(action);await Until(()=>OwnedWindows.OfType<GameInputLabelsWindow>().Any(w=>w.IsVisible),"Label editor did not open");
            return OwnedWindows.OfType<GameInputLabelsWindow>().Single(w=>w.IsVisible);
        }
        async Task Closed(GameInputLabelsWindow window)=>await Until(()=>!window.IsVisible&&!_controlMapBusy,"Label edit did not settle");
        void Fill(GameInputLabelsWindow window)
        {
            Find<TextBox>(window,"GameInputLabel0").Text="Поговорить";
            Find<TextBox>(window,"GameInputLabel1").Text="Сбросить загадку";
        }
        void Original()
        {
            if(!ReferenceEquals(_currentScene,baseline)||HasChanges||UndoMenu.IsEnabled||
                !sceneBytes.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath))||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))
                throw new Exception("Cancelled/stale labels changed source or history");
        }
        var dialog=await Open();Fill(dialog);
        await Until(()=>Find<Button>(dialog,"GameInputLabelsApply").IsEnabled&&Find<TextBlock>(dialog,"GameInputLabelsPreview").Text!.Contains("E — Поговорить")&&
            Find<TextBlock>(dialog,"GameInputLabelsPreview").Text!.Contains("R — Сбросить загадку"),"Label preview did not match actual key/edge");
        CaptureTestWindow(dialog,"game-input-labels-author");
        Click(Find<Button>(dialog,"GameInputLabelsCancel"));await Closed(dialog);Original();
        dialog=await Open();Fill(dialog);await Until(()=>Find<Button>(dialog,"GameInputLabelsApply").IsEnabled,"Label apply unavailable");
        File.AppendAllText(graphFile,"\n");
        Click(Find<Button>(dialog,"GameInputLabelsApply"));await Closed(dialog);File.WriteAllBytes(graphFile,graphBytes);
        if(StatusText.Text?.Contains(L("InspectGraphSourceChanged"))!=true)throw new Exception("Changed graph revision was not refused");Original();
        dialog=await Open();Fill(dialog);await Until(()=>Find<Button>(dialog,"GameInputLabelsApply").IsEnabled,"Label apply unavailable");
        Click(Find<Button>(dialog,"GameInputLabelsApply"));await Closed(dialog);
        var edited=_currentScene??throw new Exception("Labels draft absent");
        if(!HasChanges||GameInputLabels.Resolve(edited,graph.Document).Length!=2||!UndoMenu.IsEnabled||
            !graphBytes.SequenceEqual(File.ReadAllBytes(graphFile))||!sceneBytes.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath)))
            throw new Exception("Label apply changed graph or disk instead of scene draft");
        MoveHistory(false);
        if(!ReferenceEquals(_currentScene,baseline)||HasChanges||UndoMenu.IsEnabled||!RedoMenu.IsEnabled)throw new Exception("Labels did not use one Undo");
        MoveHistory(true);
        if(!ReferenceEquals(_currentScene,edited)||!HasChanges)throw new Exception("Label Redo did not restore exact draft");
        if(!await SaveCurrentAsync())throw new Exception("Could not save player labels");
        var saved=await _projectService.LoadMainSceneAsync(project);
        var actual=GameInputLabels.Resolve(saved,graph.Document);
        if(actual.Length!=2||actual.Single(label=>label.EntryId==press).Text!="Поговорить"||
            actual.Single(label=>label.EntryId==release).Text!="Сбросить загадку"||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))
            throw new Exception("Saved labels lost exact event identity or modified graph");
        // Ordinary F5 retains the actual registered graph behavior and editor-only controls.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(60);
            var world=_runtimeService??throw new Exception("Label F5 world missing");world.SetPreviewFocus(true);
            world.SetGraphKey("E",true);OnStepRuntimeClick(this,new RoutedEventArgs());world.SetGraphKey("E",false);
            if(world.LogicStatus!="Actual interaction"||_runtimePreview is not {} preview||
                preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameControlsHelp").IsEffectivelyVisible)
                throw new Exception("Labels changed actual graph event or exposed standalone menu in F5");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"LabelRuntime"),parent=Path.Combine(root.FullName,"LabelExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        async Task CheckExport(string key,string expectedPress)
        {
            string exe=await ProjectService.ExportGameAsync(runtime,parent,project,saved);
            string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
            string saves=Path.Combine(root.FullName,"LabelSaves");
            var auto=ProjectForge.Gameplay.CheckpointSaveStore.Autosave(saves,project.ProjectId);
            var game=RuntimePreviewWindow.OpenGame(data,saves);
            try
            {
                game.Show();await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Label fixture checkpoint not saved");
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=Avalonia.Input.InputElement.KeyDownEvent,Key=Avalonia.Input.Key.Escape});
                Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameControlsHelp"));
                await Until(()=>game.OwnedWindows.OfType<GameControlsWindow>().Any(w=>w.IsVisible),"Actual player help did not open");
                var help=game.OwnedWindows.OfType<GameControlsWindow>().Single(w=>w.IsVisible);
                if(Find<TextBlock>(help,"GameControlsPress0").Text!=EditorLocalization.Format("GameControlsPress",expectedPress)||
                    Find<TextBlock>(help,"GameControlsRelease0").Text!=EditorLocalization.Format("GameControlsRelease","R — Сбросить загадку"))
                    throw new Exception("Player help guessed or lost exact authored labels");
                CaptureTestWindow(help,"game-input-labels-"+key);
                Click(Find<Button>(help,"GameControlsClose"));
                await Until(()=>!help.IsVisible&&game.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameControlsHelp").IsEnabled,"Help modal did not restore paused owner");
                if(game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="Actual interaction"&&t.IsEffectivelyVisible))throw new Exception("Reading label fired gameplay");
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=Avalonia.Input.InputElement.KeyDownEvent,Key=Avalonia.Input.Key.Escape});
                await Until(()=>!game.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameControlsHelp").IsEffectivelyVisible,"Help did not resume gameplay");
                var physical=key=="E"?Avalonia.Input.PhysicalKey.E:Avalonia.Input.PhysicalKey.T;
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=Avalonia.Input.InputElement.KeyDownEvent,PhysicalKey=physical});
                await Until(()=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="Actual interaction"&&t.IsEffectivelyVisible),"Original authored event did not execute");
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=Avalonia.Input.InputElement.KeyUpEvent,PhysicalKey=physical});
            }finally{game.Close();}
            // The real standalone startup menu also shows only exact authored labels, before any world starts.
            bool started=false;var launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{started=true;g.Close();},saves);
            if(launch is RuntimePreviewWindow)throw new Exception("Label startup should review existing auto");
            string slot=Path.Combine(saves,"ProjectForge","Saves",project.ProjectId.ToString("N"),"checkpoint-auto.json");
            var before=File.ReadAllBytes(slot);
            try
            {
                launch.Show();Click(Find<Button>(launch,"GameLaunchControlsHelp"));
                await Until(()=>launch.OwnedWindows.OfType<GameControlsWindow>().Any(w=>w.IsVisible),"Authored startup help missing");
                var help=launch.OwnedWindows.OfType<GameControlsWindow>().Single(w=>w.IsVisible);
                if(Find<TextBlock>(help,"GameControlsPress0").Text!=EditorLocalization.Format("GameControlsPress",expectedPress)||
                    Find<TextBlock>(help,"GameControlsRelease0").Text!=EditorLocalization.Format("GameControlsRelease","R — Сбросить загадку")||
                    Find<TextBlock>(help,"GameControlsAuthored0").Text!=L("GameControlsAuthored"))throw new Exception("Startup help did not use exact authored labels");
                Click(Find<Button>(help,"GameControlsClose"));
                await Until(()=>!help.IsVisible&&Find<Button>(launch,"GameLaunchControlsHelp").IsEnabled,"Startup label help did not close");
                if(started||!before.SequenceEqual(File.ReadAllBytes(slot)))throw new Exception("Authored label preview started gameplay");
            }finally{launch.Close();}
        }
        await CheckExport("E","E — Поговорить");
        // Preserve the graph event UUID but deliberately change its physical key: old label must not follow it.
        var changed=new SceneGraphDraft(graph.Document,ProjectService.GraphTriggers(saved),sceneEntities:ProjectService.GraphEntities(saved));
        changed.SetProperties(press,"T",null,0);
        var replaced=await ProjectService.SaveSceneGraphAsync(project,saved,changed.Document,graph.Digest);
        if(GameInputLabels.Resolve(saved,replaced.Document).Length!=1||GameInputLabels.Read(saved).Length!=2)
            throw new Exception("Changed key did not fall back without mutating authored scene");
        await CheckExport("T","T");
        if(!GameInputLabels.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(actual))
            throw new Exception("Playing/exporting changed player label settings");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(saved.SceneFilePath),"Копия подписей");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Copied input graph absent");
        if(copy.SceneId==saved.SceneId||copyGraph.Document.GraphId==replaced.Document.GraphId||
            !GameInputLabels.Resolve(copy,copyGraph.Document).SequenceEqual(GameInputLabels.Resolve(saved,replaced.Document)))
            throw new Exception("Copied scene lost matching graph-local labels or revived a stale key label");
    }

    /// <summary>Exercise the ordinary control map, live movement/HUD, diagnostics and exact graph-source navigation.</summary>
    private async Task VerifySceneControlMapAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Control map");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var player=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player"};
        var first=new HudButton{Id=Guid.NewGuid(),Text="Use",Anchor=HudAnchor.TopLeft,OffsetX=10,OffsetY=20,
            Width=140,Height=40,FontSize=18,Color="#FFFFFF",Background="#405A78"};
        var unused=first with{Id=Guid.NewGuid(),Text="Unused",OffsetY=80};
        scene=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player]});
        scene=SceneHud.Write(scene,HudDocument.Empty with{Buttons=[first,unused]});
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Control map",[],sceneButtons:ProjectService.GraphButtons(scene),
            hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid Key(string type,string key)
        {
            var id=draft.AddNode(type,10,160);
            draft.SetProperties(id,key,null,0);draft.Connect(id,"out",end);
            return id;
        }
        var pressed=Key(GraphNodeTypes.KeyDown,"W");var released=Key(GraphNodeTypes.KeyUp,"W");var action=Key(GraphNodeTypes.KeyDown,"E");
        var click=draft.AddNode(GraphNodeTypes.UiClick,10,360);draft.SetProperties(click,"",first.Id,0);draft.Connect(click,"out",end);
        var graph=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        await ShowProjectAsync(project);project=_currentProject!;
        var baseline=_currentScene!;
        string graphFile=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] sceneBytes=File.ReadAllBytes(baseline.SceneFilePath),graphBytes=File.ReadAllBytes(graphFile);
        async Task<SceneControlMapWindow> Open()
        {
            await Until(()=>!_controlMapBusy,"Previous control map still active.");
            Click(SceneControlMapButton);
            await Until(()=>OwnedWindows.OfType<SceneControlMapWindow>().Any(w=>w.IsVisible),"Control map did not open.");
            return OwnedWindows.OfType<SceneControlMapWindow>().Single(w=>w.IsVisible);
        }
        SceneControlRow[] Rows(SceneControlMapWindow window)=>Find<ListBox>(window,"ControlMapRows").Items.OfType<SceneControlRow>().ToArray();
        async Task Select(SceneControlMapWindow window,Guid node)
        {
            Find<TextBox>(window,"ControlMapSearch").Text=node.ToString("D");
            var list=Find<ListBox>(window,"ControlMapRows");
            await Until(()=>Rows(window).Length==1&&Rows(window)[0].NodeId==node,"Control map exact-node search failed.");
            list.SelectedItem=Rows(window)[0];
        }
        async Task CloseMap(SceneControlMapWindow window)
        {
            Click(Find<Button>(window,"ControlMapClose"));
            await Until(()=>!window.IsVisible&&!_controlMapBusy,"Control map did not close.");
        }
        void NoWrites()
        {
            if(!sceneBytes.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath))||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))
                throw new Exception("Control map rewrote source files.");
        }

        RememberScene();
        _currentScene=SceneHud.Write(SceneMovementKeys.Write(baseline,"IJKL"),HudDocument.Empty with
            {Buttons=[first with{Text="Live caption"},unused]});
        var unsavedObject=player with{Id=Guid.NewGuid(),Name="Unsaved graph target"};
        _currentScene=_currentScene with{Entities=[.._currentScene.Entities,unsavedObject]};
        var dirty=_currentScene;
        var map=await Open();
        if(!Find<TextBlock>(map,"ControlMapMovement").Text!.Contains("I / ↑")||
            Rows(map).Single(r=>r.NodeId==click).Input!="Live caption"||
            Rows(map).Single(r=>r.NodeId==pressed).Warnings.Contains("ControlMapOverlap"))
            throw new Exception("Map did not use live movement and HUD settings.");
        await Select(map,pressed);
        await Until(()=>Find<Button>(map,"ControlMapOpen").IsEnabled,"Dirty map blocked graph draft.");
        Click(Find<Button>(map,"ControlMapOpen"));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Dirty map did not open graph draft.");
        var dirtyGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        await Until(()=>dirtyGraph.GraphCloseStateForSmoke().Selected==pressed,"Wrong dirty graph event focused.");
        NoWrites();dirtyGraph.Close(false);
        await Until(()=>!dirtyGraph.IsVisible&&!_controlMapBusy&&!_confirming,"Dirty graph did not close.");
        Click(WorkspaceGraphTool);
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Toolbar blocked unsaved object.");
        var toolbarGraph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        var graphDraft=toolbarGraph.GraphCloseStateForSmoke().Draft;
        Guid newNode=graphDraft.AddNode(GraphNodeTypes.SetVisible,500,700);
        graphDraft.SetProperties(newNode,"",unsavedObject.Id,0,visible:true);
        if(SceneGraphDraft.ReadId(graphDraft.Find(newNode)!,"entity_id")!=unsavedObject.Id)
            throw new Exception("Unsaved object UUID missing in graph draft.");
        toolbarGraph.Close(false);
        await Until(()=>!toolbarGraph.IsVisible&&!_confirming,"Toolbar graph did not close.");
        NoWrites();
        if(!ReferenceEquals(dirty,_currentScene)||!HasChanges||!UndoMenu.IsEnabled)throw new Exception("Dirty map mutated draft.");
        NoWrites();MoveHistory(false);

        map=await Open();
        var rows=Rows(map);
        if(!rows.Single(r=>r.NodeId==pressed).Warnings.Contains("ControlMapOverlap")||
            !rows.Single(r=>r.NodeId==released).Warnings.Contains("ControlMapOverlap")||
            rows.Any(r=>r.Warnings.Contains("ControlMapDuplicate"))||
            rows.Single(r=>r.NodeId==click).ButtonId!=first.Id||
            !rows.Any(r=>r.NodeId is null&&r.ButtonId==unused.Id&&r.Warnings.Contains("ControlMapNoHandler")))
            throw new Exception("Control map juxtaposed key down/up or missed HUD identity.");
        await Task.Delay(120);CaptureTestWindow(map,"scene-control-map");
        await Select(map,action);
        File.AppendAllText(graphFile,"\n");
        Click(Find<Button>(map,"ControlMapOpen"));
        await Until(()=>!map.IsVisible&&!_controlMapBusy&&!_confirming,"Stale map operation did not settle.");
        File.WriteAllBytes(graphFile,graphBytes);
        if(OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible)||
            StatusText.Text?.Contains(EditorLocalization.Get("InspectGraphSourceChanged"))!=true)
            throw new Exception("Stale control map opened graph node.");
        NoWrites();

        // Two separate object-owned reactions share a key without making control help ambiguous.
        var secondOwner=player with{Id=Guid.NewGuid(),Name="Second object"};
        var sharedScene=baseline with{Entities=[player,secondOwner]};
        var sharedDraft=SceneGraphDraft.Create("Shared controls",[],sceneEntities:[player.Id,secondOwner.Id]);
        var firstInput=sharedDraft.CreateObjectRule(player.Id,"First use",GraphNodeTypes.KeyDown,"E",
            [new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0);
        var secondInput=sharedDraft.CreateObjectRule(secondOwner.Id,"Second use",GraphNodeTypes.KeyDown,"E",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0);
        var sharedBindings=GameInputLabels.Bindings(sharedDraft.Document);
        var sharedReport=SceneControlMap.Build(sharedScene,new SceneGraphSource(sharedDraft.Document,[]));
        if(sharedBindings.Length!=2||sharedReport.Rows.Where(r=>r.NodeId==firstInput||r.NodeId==secondInput)
            .Any(r=>r.Warnings.Contains("ControlMapDuplicate")||r.Owner is null)||
            sharedReport.Rows.Single(r=>r.NodeId==secondInput).Owner?.Contains(secondOwner.Id.ToString("D"))!=true)
            throw new Exception("Shared physical input was not mapped to each exact object.");
        var sharedLabels=sharedBindings.Select((binding,i)=>new GameInputLabel(binding.EventId,binding.EntryId,binding.Kind,binding.Key,i==0?"Open":"Light")).ToArray();
        sharedScene=GameInputLabels.Write(sharedScene,sharedDraft.Document,sharedLabels);
        if(GameInputLabels.Resolve(sharedScene,sharedDraft.Document).Length!=2||
            GameInputLabels.ForHelp(sharedScene,sharedDraft.Document)[("E",true)]!="Open · Light")
            throw new Exception("Shared control labels lost an independent action.");
        // Malformed-but-readable authored declarations must remain inspectable, not executable.
        var duplicate=draft.Document.Nodes.Single(n=>n.Id==pressed) with{Id=Guid.NewGuid()};
        var unsupported=duplicate with{Id=Guid.NewGuid(),Properties=new(){["key"]=JsonSerializer.SerializeToElement("F12")}};
        var missing=draft.Document.Nodes.Single(n=>n.Id==click) with{Id=Guid.NewGuid(),
            Properties=new(){["button_id"]=JsonSerializer.SerializeToElement(Guid.NewGuid())}};
        GraphEvent Entry(GraphNode n)=>new(){Id=Guid.NewGuid(),EntryNodeId=n.Id,EventTypeId=n.NodeTypeId,Name=n.NodeTypeId,PayloadParameters=[]};
        var invalid=draft.Document with{Nodes=draft.Document.Nodes.Concat([duplicate,unsupported,missing]).ToArray(),
            Events=draft.Document.Events.Concat([Entry(duplicate),Entry(missing)]).ToArray()};
        File.WriteAllBytes(graphFile,GraphJson.Serialize(invalid));
        map=await Open();rows=Rows(map);
        if(!rows.Single(r=>r.NodeId==duplicate.Id).Warnings.Contains("ControlMapDuplicate")||
            !rows.Single(r=>r.NodeId==unsupported.Id).Warnings.Contains("ControlMapUnsupported")||
            !rows.Single(r=>r.NodeId==unsupported.Id).Warnings.Contains("ControlMapUnregistered")||
            !rows.Single(r=>r.NodeId==missing.Id).Warnings.Contains("ControlMapMissingButton"))
            throw new Exception("Control map hid invalid declarations.");
        await CloseMap(map);
        File.WriteAllText(graphFile,"invalid graph fixture");
        map=await Open();
        if(!Find<TextBlock>(map,"ControlMapNotice").Text!.Contains(EditorLocalization.Get("ControlMapPartial"))||
            Rows(map).Any(r=>r.CanOpen)||!Rows(map).Any(r=>r.ButtonId==first.Id&&r.Warnings.Contains("ControlMapUnknownHandler")))
            throw new Exception("Unreadable graph was falsely reported complete.");
        await CloseMap(map);File.WriteAllBytes(graphFile,graphBytes);NoWrites();

        map=await Open();await Select(map,action);
        await Until(()=>Find<Button>(map,"ControlMapOpen").IsEnabled,"Exact node navigation unavailable.");
        Click(Find<Button>(map,"ControlMapOpen"));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Exact control node did not open graph editor.");
        var editor=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        await Until(()=>editor.GraphCloseStateForSmoke().Selected==action,"Wrong graph event focused.");
        var opened=editor.GraphCloseStateForSmoke();
        if(opened.Scene!=scene.SceneId||opened.Digest!=graph.Digest||opened.Draft.CanUndo)
            throw new Exception("Control map changed graph authoring snapshot.");
        editor.Close(false);
        await Until(()=>!editor.IsVisible&&!_controlMapBusy&&!_confirming,"Graph navigation did not finish.");
        if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled)
            throw new Exception("Control map changed authored scene.");
        NoWrites();
    }
}
