using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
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
        var dirty=_currentScene;
        var map=await Open();
        if(!Find<TextBlock>(map,"ControlMapMovement").Text!.Contains("I / ↑")||
            Rows(map).Single(r=>r.NodeId==click).Input!="Live caption"||
            Rows(map).Single(r=>r.NodeId==pressed).Warnings.Contains("ControlMapOverlap"))
            throw new Exception("Map did not use live movement and HUD settings.");
        await Select(map,pressed);
        if(Find<Button>(map,"ControlMapOpen").IsEnabled)throw new Exception("Dirty map allowed graph opening.");
        await CloseMap(map);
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
