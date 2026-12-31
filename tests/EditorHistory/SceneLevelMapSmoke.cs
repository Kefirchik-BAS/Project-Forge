using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the ordinary map entry, exact graph/portal identities, neighbor navigation and dirty-scene guards.</summary>
    private async Task VerifySceneLevelMapAsync(DirectoryInfo root)
    {
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done,string error)
        {
            for (int i=0;i<250;i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName,"Level map");
        var main = await _projectService.LoadMainSceneAsync(project);
        var a = await _projectService.CreateSceneAsync(project,"Level A");
        var b = await _projectService.CreateSceneAsync(project,"Level B");
        var isolated = await _projectService.CreateSceneAsync(project,"Isolated");
        ForgeSceneEntity Portal(string name,Guid scene,bool enabled = true) => SceneBox2D.Write(
            new ForgeSceneEntity { Id=Guid.NewGuid(),Name=name,Enabled=enabled },
            new SceneBox2D(30,40,IsTrigger:true,TriggerAction:7,TargetScene:scene));
        var exit = Portal("Exit A",a.SceneId); var disabled = Portal("Closed A",a.SceneId,false);
        var broken = Portal("Missing level",Guid.NewGuid(),false); var entry = Portal("To main",main.SceneId);
        await _projectService.SaveSceneAsync(project,main with { Entities=[exit,disabled,broken] });
        await _projectService.SaveSceneAsync(project,b with { Name="Twin",Entities=[entry] });
        await _projectService.SaveSceneAsync(project,a with { Name="Twin" });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string brokenGraph = Path.Combine(directory,ProjectService.SceneGraphRelative(isolated.SceneId));
        Directory.CreateDirectory(Path.GetDirectoryName(brokenGraph)!);
        File.WriteAllText(brokenGraph,"invalid fixture");
        byte[] mainBytes = File.ReadAllBytes(baseline.SceneFilePath), aBytes = File.ReadAllBytes(a.SceneFilePath);
        var report = await _projectService.ReadSceneConnectionsAsync(project,baseline);
        if (report.Scenes.Length != 4 || report.Scenes.Count(node => node.Name=="Twin") != 2 ||
            !report.Scenes.Any(node => node.Id==main.SceneId && node.Startup) ||
            !report.Scenes.Any(node => node.Id==isolated.SceneId) ||
            report.UnreadableGraphs.Length!=1 || !report.Links.Any(link=>link.ReferenceId==broken.Id && link.Invalid && link.Disabled))
            throw new Exception("Level catalog omitted identities or partial/invalid links.");
        // Review the same identities in the Studio archive window without moving files.
        var archive=new SceneArchiveWindow(_projectService,project,baseline,
            await _projectService.LoadSceneCatalogAsync(project,baseline),[]);
        var archiveTask=archive.ShowDialog<bool>(this);
        await Task.Delay(100);
        var liveList=Find<ListBox>(archive,"LiveScenes");
        var archiveMove=Find<Button>(archive,"ArchiveScene");
        if(liveList.Items.Count!=4) throw new Exception("Archive review omitted scenes.");
        liveList.SelectedItem=liveList.Items.Cast<object>().Single(row=>row.ToString()!.Contains(main.SceneId.ToString("D")));
        if(archiveMove.IsEnabled)throw new Exception("Archive review allowed protected startup scene.");
        CaptureTestWindow(archive,"studio-scene-archive");
        archive.Close(false);await archiveTask;
        if(!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(mainBytes))throw new Exception("Archive review wrote scene.");
        async Task<SceneConnectionsWindow> Open()
        {
            await Until(()=>!_sceneMapBusy,"Previous map operation was not finished.");
            Click(SceneConnectionsButton);
            await Until(()=>OwnedWindows.OfType<SceneConnectionsWindow>().Any(w=>w.IsVisible),"Level map did not open.");
            return OwnedWindows.OfType<SceneConnectionsWindow>().Single(w=>w.IsVisible);
        }
        async Task Select(SceneConnectionsWindow dialog,Guid id)
        {
            Find<TextBox>(dialog,"SceneMapSearch").Text=id.ToString("D");
            var list=Find<ListBox>(dialog,"SceneMapScenes");
            await Until(()=>list.Items.Count==1 && Find<TextBlock>(dialog,"SceneMapCenter").Text!.Contains(id.ToString("D")),
                "Exact scene map search did not select UUID.");
        }
        async Task Closed(SceneConnectionsWindow dialog) => await Until(()=>!dialog.IsVisible,"Map did not close.");
        async Task Pending(string key)
        {
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle")),
                "Dirty map navigation did not ask before switching.");
            var prompt=OwnedWindows.Single(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle"));
            Click(prompt.GetLogicalDescendants().OfType<Button>().Single(button=>Equals(button.Content,EditorLocalization.Get(key))));
            await Until(()=>!prompt.IsVisible&&!_confirming&&!_switching&&!_sceneMapBusy&&IsEnabled,"Dirty navigation prompt did not finish.");
        }
        var map=await Open();
        var rows=Find<ListBox>(map,"SceneMapScenes");
        if (rows.Items.Count!=4 || !Find<TextBlock>(map,"SceneMapCenter").Text!.Contains(main.SceneId.ToString("D")) ||
            Find<StackPanel>(map,"SceneMapIncoming").Children.OfType<Grid>().Count()!=1 ||
            Find<StackPanel>(map,"SceneMapOutgoing").Children.OfType<Grid>().Count()!=2)
            throw new Exception("Selected startup map did not show all exact incoming/outgoing neighbors.");
        var incoming=Find<StackPanel>(map,"SceneMapIncoming").Children.OfType<Grid>().Single();
        var incomingButton=incoming.Children.OfType<Button>().Single();
        if (incomingButton.Content is not TextBlock incomingText || incomingText.Foreground is null ||
            !incomingText.Text!.Contains("Level B.forgeScene") ||
            !Find<StackPanel>(map,"SceneMapOutgoing").Children.OfType<Grid>().SelectMany(row=>row.Children.OfType<Button>())
                .Any(button=>button.Content is TextBlock text && text.Foreground is not null && text.Text!.Contains("Level A.forgeScene")))
            throw new Exception("Map neighbor cards did not expose visible labels.");
        Click(incomingButton);
        await Until(()=>Find<TextBlock>(map,"SceneMapCenter").Text!.Contains(b.SceneId.ToString("D")),"Neighbor card did not focus exact level.");
        await Select(map,isolated.SceneId);
        if (!Find<TextBlock>(map,"SceneMapCenter").Text!.Contains(EditorLocalization.Get("SceneMapNoKnownLinks")))
            throw new Exception("Partial scan falsely asserted isolated level.");
        await Select(map,main.SceneId);
        Find<TextBox>(map,"SceneMapSearch").Text="";
        await Until(()=>rows.Items.Count==4,"Full level list did not return.");
        await Task.Delay(120); CaptureTestWindow(map,"scene-level-map");
        map.Close(null); await Closed(map);
        if (!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled)
            throw new Exception("Read-only level map changed authored data.");
        File.Delete(brokenGraph); // Test-owned invalid graph fixture only.
        map=await Open(); await Select(map,isolated.SceneId);
        if (!Find<TextBlock>(map,"SceneMapCenter").Text!.Contains(EditorLocalization.Get("SceneMapNoLinks")))
            throw new Exception("Complete scan did not expose isolated level.");
        map.Close(null); await Closed(map);

        RememberScene(); _currentScene=ProjectService.RenameScene(baseline,"Unsaved title");
        var draft=_currentScene;
        map=await Open(); await Select(map,a.SceneId); Click(Find<Button>(map,"SceneMapOpenScene"));
        await Closed(map); await Pending("Cancel");
        if (!ReferenceEquals(draft,_currentScene)||!HasChanges||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(mainBytes))
            throw new Exception("Canceled map navigation discarded or saved draft.");

        map=await Open(); await Select(map,a.SceneId);
        // Replace the exact selected saved file with another valid UUID only after the map review.
        // Use the fixture's exact serialized bytes, changing only its UUID string.
        var changed=System.Text.Encoding.UTF8.GetString(aBytes).Replace(a.SceneId.ToString("D"),Guid.NewGuid().ToString("D"),StringComparison.OrdinalIgnoreCase);
        if (changed==System.Text.Encoding.UTF8.GetString(aBytes)) throw new Exception("Stale map fixture did not replace UUID.");
        File.WriteAllText(a.SceneFilePath,changed);
        Click(Find<Button>(map,"SceneMapOpenScene")); await Closed(map); await Pending("SkipSave");
        File.WriteAllBytes(a.SceneFilePath,aBytes);
        if (!ReferenceEquals(draft,_currentScene)||!HasChanges||
            StatusText.Text?.Contains(EditorLocalization.Get("SceneMapChanged")) != true)
            throw new Exception("Changed level UUID bypassed navigation identity or discarded draft.");

        map=await Open(); await Select(map,a.SceneId); Click(Find<Button>(map,"SceneMapOpenScene"));
        await Closed(map); await Pending("SaveNow");
        await Until(()=>_currentScene?.SceneId==a.SceneId,"Exact twin level was not opened.");
        var saved=await _projectService.LoadSceneAsync(_currentProject!,Path.GetFileName(baseline.SceneFilePath));
        if (saved.Name!="Unsaved title"||!File.ReadAllBytes(a.SceneFilePath).SequenceEqual(aBytes))
            throw new Exception("Map did not retain ordinary save semantics.");

        map=await Open(); await Select(map,b.SceneId);
        Find<ComboBox>(map,"ConnectionFilter").SelectedIndex=1;
        var links=Find<ListBox>(map,"ConnectionList");
        await Until(()=>links.Items.Count==1&&Convert.ToString(links.Items[0])!.Contains("To main"),"Focused outgoing filter did not use selected level.");
        Click(Find<Button>(map,"ConnectionOpenSource")); await Closed(map);
        await Until(()=>_currentScene?.SceneId==b.SceneId&&_selectedEntityId==entry.Id,"Original source-link action did not navigate exact owner.");

        // A graph transition must open its exact selected node, not merely the scene.
        var graphDraft=SceneGraphDraft.Create("Map graph",[],sceneTargets:[b.SceneId]);
        var message=graphDraft.Document.Nodes.Single(node=>node.NodeTypeId==GraphNodeTypes.Message);
        var graphNode=graphDraft.InsertOnConnection(message.Id,"out",GraphNodeTypes.ChangeScene,520,50);
        await ProjectService.SaveSceneGraphAsync(project,a,graphDraft.Document,null);
        var graphFile=Path.Combine(directory,ProjectService.SceneGraphRelative(a.SceneId));
        byte[] graphBytes=File.ReadAllBytes(graphFile);
        async Task<SceneConnectionsWindow> OpenGraphReference()
        {
            var dialog=await Open();
            await Select(dialog,a.SceneId);
            Find<TextBox>(dialog,"ConnectionSearch").Text=graphNode.ToString("D");
            await Until(()=>Find<ListBox>(dialog,"ConnectionList").Items.Count==1 &&
                Find<TextBlock>(dialog,"SceneMapLinkDetails").Text!.Contains(graphNode.ToString("D")),
                "Map link details did not identify the graph node.");
            return dialog;
        }
        map=await OpenGraphReference();
        File.AppendAllText(graphFile,"\n");
        try
        {
            Click(Find<Button>(map,"ConnectionOpenSource")); await Closed(map);
            await Until(()=>!_sceneMapBusy&&!_switching&&!_confirming,"Stale map graph navigation did not finish.");
            if(_currentScene?.SceneId!=b.SceneId || OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible))
                throw new Exception("Stale graph reference switched scenes or opened the graph.");
        }
        finally { File.WriteAllBytes(graphFile,graphBytes); }
        map=await OpenGraphReference();
        await Task.Delay(100); CaptureTestWindow(map,"studio-scene-level-map-graph");
        Click(Find<Button>(map,"ConnectionOpenSource")); await Closed(map);
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Graph reference did not open graph editor.");
        var graphWindow=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        var selected=typeof(GraphEditorWindow).GetField("_selected",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)?.GetValue(graphWindow);
        if(_currentScene?.SceneId!=a.SceneId || selected is not Guid selectedId || selectedId!=graphNode)
            throw new Exception("Graph map navigation did not focus exact source node.");
        Click(Find<Button>(graphWindow,"GraphCloseButton"));
        await Until(()=>!graphWindow.IsVisible&&!_sceneMapBusy&&!_confirming,"Graph reference editor did not close.");
        if(!File.ReadAllBytes(graphFile).SequenceEqual(graphBytes)) throw new Exception("Read-only graph map navigation saved changes.");

    }
}
