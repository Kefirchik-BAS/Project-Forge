using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the reversible archive through the real dialog, including both saved and unsaved references.</summary>
    private async Task VerifySceneArchiveAsync(ForgeProjectManifest project, ForgeSceneManifest active)
    {
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var target = await _projectService.CreateSceneAsync(project, "Архивная лаборатория");
        byte[] sceneBytes = File.ReadAllBytes(target.SceneFilePath);
        var graph = await ProjectService.SaveSceneGraphAsync(project, target,
            SceneGraphDraft.Create("Архив", []).Document, null);
        string graphFile = Path.Combine(directory, ProjectService.SceneGraphRelative(target.SceneId));
        byte[] graphBytes = File.ReadAllBytes(graphFile);
        var originalProject = File.ReadAllBytes(project.ProjectFilePath);
        async Task Reject(Func<Task> action, string reason)
        {
            try { await action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Archive allowed: " + reason);
        }

        // Open and startup scenes are never eligible.
        await Reject(() => _projectService.ArchiveSceneAsync(project, active, active.SceneId), "active main");
        await Reject(() => _projectService.ArchiveSceneAsync(project, active, project.DefaultScene!.Value), "startup");

        var originalPortal = active.Entities.First(entity => SceneBox2D.Read(entity) is { TriggerAction: 7 });
        var portal = SceneBox2D.Write(originalPortal with { Id = Guid.NewGuid(), ParentId = null, Enabled = false },
            SceneBox2D.Read(originalPortal)!.Value with { TargetScene = target.SceneId });
        var dirty = active with { Entities = active.Entities.Append(portal).ToArray() };
        await Reject(() => _projectService.ArchiveSceneAsync(project, dirty, target.SceneId), "unsaved disabled portal");
        try
        {
            await _projectService.SaveSceneAsync(project, dirty);
            await Reject(() => _projectService.ArchiveSceneAsync(project, active, target.SceneId), "saved portal removed only in memory");
        }
        finally { await _projectService.SaveSceneAsync(project, active); }

        string prefab = await _projectService.CreatePrefabAsync(project, "Ссылка для архива", portal);
        try { await Reject(() => _projectService.ArchiveSceneAsync(project, active, target.SceneId), "prefab portal"); }
        finally { File.Delete(Path.Combine(directory, "Prefabs", prefab)); }

        var source = await ProjectService.ReadSceneGraphSourceAsync(project, active) ??
            throw new Exception("Missing adventure graph");
        string sourceFile = Path.Combine(directory, ProjectService.SceneGraphRelative(active.SceneId));
        try
        {
            var linked = source.Document with { Nodes = source.Document.Nodes.Append(new GraphNode
            {
                Id = Guid.NewGuid(), NodeTypeId = GraphNodeTypes.ChangeScene, NodeVersion = 1,
                Position = new GraphPosition { X = 0, Y = 0 },
                Properties = new() { ["scene_id"] = JsonSerializer.SerializeToElement(target.SceneId) }
            }).ToArray() };
            File.WriteAllBytes(sourceFile, GraphJson.Serialize(linked));
            await Reject(() => _projectService.ArchiveSceneAsync(project, active, target.SceneId), "graph transition");
            File.WriteAllText(sourceFile, "broken graph");
            await Reject(() => _projectService.ArchiveSceneAsync(project, active, target.SceneId), "incomplete graph scan");
        }
        finally { File.WriteAllBytes(sourceFile, source.Bytes); }
        if (!sceneBytes.SequenceEqual(File.ReadAllBytes(target.SceneFilePath)) ||
            (await _projectService.ReadArchivedSceneCatalogAsync(project)).Length != 0)
            throw new Exception("Rejected archive modified files");

        // A self-contained level is moved, not copied or deleted. The dialog keeps the operation reversible.
        var live = await _projectService.LoadSceneCatalogAsync(project, active);
        var dialog = new SceneArchiveWindow(_projectService, project, active, live, []);
        var opened = dialog.ShowDialog<bool>(this);
        await Task.Delay(100);
        var liveList = dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "LiveScenes");
        var archiveList = dialog.GetVisualDescendants().OfType<ListBox>().Single(list => list.Name == "ArchivedScenes");
        var move = dialog.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ArchiveScene");
        var restore = dialog.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "RestoreScene");
        var status = dialog.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Name == "ArchiveStatus");
        liveList.SelectedIndex = Array.FindIndex(live, scene => scene.SceneId == active.SceneId);
        if (move.IsEnabled) throw new Exception("Archive button enabled on protected open scene");
        liveList.SelectedIndex = Array.FindIndex(live, scene => scene.SceneId == target.SceneId);
        if (!move.IsEnabled) throw new Exception("Archive button disabled on unused secondary scene");
        move.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100 && !ready(); i++) await Task.Delay(50);
            if (!ready()) throw new Exception(error + ": " + status.Text);
        }
        await Until(() => archiveList.Items.Count == 1 && liveList.Items.Count == live.Length - 1 &&
            status.Text == EditorLocalization.Get("SceneArchiveMoved"), "Archive dialog move");
        string archivedFile = Path.Combine(directory, "Scenes", "Archive", Path.GetFileName(target.SceneFilePath));
        if (File.Exists(target.SceneFilePath) || !sceneBytes.SequenceEqual(File.ReadAllBytes(archivedFile)) ||
            !graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)) ||
            !originalProject.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))
            throw new Exception("Archive changed source data or graph");
        var archivedCatalog = await _projectService.LoadSceneCatalogAsync(project, active);
        var archivedGraphs = await ProjectService.LoadSceneGraphsAsync(project, archivedCatalog);
        if (archivedCatalog.Any(scene => scene.SceneId == target.SceneId) || archivedGraphs.ContainsKey(target.SceneId) ||
            (await _projectService.InspectProjectAsync(project, active)).Issues.Any(issue =>
                issue.Code == "PI_GRAPH_OWNER_UNKNOWN" && issue.Location.Contains(target.SceneId.ToString("N"))))
            throw new Exception("Archive leaked into runtime/export catalog or orphan graph diagnostic");
        try { await _projectService.CreateSceneAsync(project, target.Name); throw new Exception("Archived filename reused"); }
        catch (IOException) { }
        await Task.Delay(75);
        CaptureTestWindow(dialog, "adventure-scene-archive");

        // Refuse to overwrite a manually recreated live file; restoration then returns the exact bytes.
        File.Copy(archivedFile, target.SceneFilePath);
        try { await Reject(() => _projectService.RestoreArchivedSceneAsync(project, active, target.SceneId), "restore collision"); }
        finally { File.Delete(target.SceneFilePath); }
        archiveList.SelectedIndex = 0;
        if (!restore.IsEnabled) throw new Exception("Archive restore button disabled");
        restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => archiveList.Items.Count == 0 && liveList.Items.Count == live.Length &&
            status.Text == EditorLocalization.Get("SceneArchiveRestored"), "Archive dialog restore");
        if (File.Exists(archivedFile) || !sceneBytes.SequenceEqual(File.ReadAllBytes(target.SceneFilePath)) ||
            !graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)) ||
            (await _projectService.LoadSceneAsync(project, Path.GetFileName(target.SceneFilePath))).SceneId != target.SceneId ||
            (await ProjectService.ReadSceneGraphSourceAsync(project, target))?.Document.GraphId != graph.Document.GraphId)
            throw new Exception("Archive restoration changed scene or graph identity");
        dialog.GetVisualDescendants().OfType<Button>().Single(button => button.Content?.ToString() == EditorLocalization.Get("InspectClose"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (await Task.WhenAny(opened, Task.Delay(5000)) != opened || !await opened)
            throw new Exception("Archive dialog did not report changes");
        await RefreshSceneListAsync();
        Console.WriteLine("Reversible scene archive: portal, graph, prefab, restore and UI PASS");
    }
}
