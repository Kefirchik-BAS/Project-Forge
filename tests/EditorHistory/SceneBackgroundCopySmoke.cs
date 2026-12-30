using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Copy a selected scene through the real panel and modal; retain the unsaved authoring workspace.</summary>
    private async Task VerifySceneBackgroundCopyAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Background scene copy");
        var source = await _projectService.CreateSceneAsync(project, "Source");
        var parent = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Parent" }, new ForgeTransform2D(10, 20, 0, 1, 1));
        var child = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Child", ParentId = parent.Id }, new ForgeTransform2D(30, 40, 0, 1, 1));
        source = source with { Entities = [parent, child] };
        await _projectService.SaveSceneAsync(project, source);
        source = await _projectService.LoadSceneAsync(project, "Source.forgeScene");
        var graph = SceneGraphDraft.Create(source.Name, [], sceneEntities: ProjectService.GraphEntities(source));
        var start = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var visible = graph.AddNode(GraphNodeTypes.SetVisible, 240, 40);
        graph.SetProperties(visible, "", child.Id, 0);
        graph.Connect(start, "out", visible); graph.Connect(visible, "out", message);
        var originalGraph = await ProjectService.SaveSceneGraphAsync(project, source, graph.Document, null);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string graphPath = Path.Combine(directory, ProjectService.SceneGraphRelative(source.SceneId));
        byte[] sourceBytes = File.ReadAllBytes(source.SceneFilePath), graphBytes = File.ReadAllBytes(graphPath);
        byte[] projectBytes = File.ReadAllBytes(project.ProjectFilePath);
        await ShowProjectAsync(project);
        // Scene management is now an explicit rail view; exercise its real visible controls before hiding it.
        if (!SetLeftRailMode(LeftRailMode.Project)) throw new Exception("Could not open scene management.");
        await Until(() => ProjectScenesList.IsEffectivelyVisible, "Scene management did not become visible.");
        project = _currentProject!;
        string scenePath = _currentScene!.SceneFilePath;
        byte[] mainBytes = File.ReadAllBytes(scenePath);
        OnAddObjectClick(this, new RoutedEventArgs());
        var dirty = _currentScene!;
        var selected = _selectedEntityId;
        _cameraZoom = 1.5; _cameraOffset = new Point(15, -20);
        void Select(string file) => ProjectScenesList.SelectedItem = ProjectScenesList.Items.OfType<SceneChoice>().Single(x => x.File == file);
        void Unchanged()
        {
            if (!ReferenceEquals(dirty, _currentScene) || !ReferenceEquals(project, _currentProject) || !HasChanges ||
                !UndoMenu.IsEnabled || _selectedEntityId != selected || _cameraZoom != 1.5 || _cameraOffset != new Point(15, -20) ||
                !File.ReadAllBytes(scenePath).SequenceEqual(mainBytes) || !File.ReadAllBytes(source.SceneFilePath).SequenceEqual(sourceBytes) ||
                !File.ReadAllBytes(graphPath).SequenceEqual(graphBytes) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
                throw new Exception("Copy changed the live workspace or source files.");
        }
        async Task<Window> Open(string file, string name)
        {
            Select(file); NewSceneNameInput.Text = name;
            Click(SceneCopyWithoutOpenButton);
            await Until(() => OwnedWindows.Any(w => w.IsVisible && w.Title == EditorLocalization.Get("SceneCopyTitle")), "Scene copy review did not open.");
            return OwnedWindows.Single(w => w.IsVisible && w.Title == EditorLocalization.Get("SceneCopyTitle"));
        }
        async Task Finish(Window dialog, string button)
        {
            Click(Find<Button>(dialog, button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Scene copy did not finish.");
        }
        string output = Path.Combine(directory, "Scenes", "Copy.forgeScene");
        // A bad or occupied destination is rejected before the confirmation modal.
        foreach (var (badName, key) in new[] { ("CON", "SceneCopyInvalidName"), ("SOURCE", "SceneCopyNameUnavailable") })
        {
            Select("Source.forgeScene"); NewSceneNameInput.Text = badName;
            Click(SceneCopyWithoutOpenButton);
            await Until(() => !_confirming && IsEnabled && StatusText.Text?.Contains(EditorLocalization.Get(key)) == true,
                "Invalid or occupied name did not show a localized warning.");
            if (OwnedWindows.Any(w => w.IsVisible && w.Title == EditorLocalization.Get("SceneCopyTitle")))
                throw new Exception("Invalid scene copy opened confirmation.");
            Unchanged();
        }
        var dialog = await Open("Source.forgeScene", "Copy");
        if (!Find<SelectableTextBlock>(dialog, "SceneCopySource").Text!.Contains("Source.forgeScene"))
            throw new Exception("Scene copy review did not identify exact source.");
        await Finish(dialog, "SceneCopyCancel");
        if (File.Exists(output)) throw new Exception("Cancel published a scene.");
        Unchanged();
        dialog = await Open("Source.forgeScene", "Copy");
        File.AppendAllText(graphPath, "\n");
        await Finish(dialog, "SceneCopyConfirm");
        if (File.Exists(output) || StatusText.Text?.Contains(EditorLocalization.Get("SceneCopyFailed")) != true ||
            File.ReadAllBytes(graphPath).SequenceEqual(graphBytes))
            throw new Exception("Changed graph revision was not refused.");
        File.WriteAllBytes(graphPath, graphBytes); Unchanged();
        dialog = await Open("Source.forgeScene", "Copy");
        byte[] occupied = [1, 2, 3];
        File.WriteAllBytes(output, occupied);
        await Finish(dialog, "SceneCopyConfirm");
        if (!File.ReadAllBytes(output).SequenceEqual(occupied)) throw new Exception("Reviewed copy overwrote a newly occupied destination.");
        File.Delete(output); Unchanged();
        EditorLocalization.Apply("en");
        dialog = await Open("Source.forgeScene", "Copy");
        await Task.Delay(100); CaptureTestWindow(dialog, "scene-copy-without-switch");
        await Finish(dialog, "SceneCopyConfirm");
        var copied = await _projectService.LoadSceneAsync(project, "Copy.forgeScene");
        var copiedGraph = await ProjectService.LoadSceneGraphAsync(project, copied) ?? throw new Exception("Review copy graph missing.");
        if (copied.SceneId == source.SceneId || copied.Entities.Any(x => source.Entities.Any(y => x.Id == y.Id)) ||
            copied.Entities[1].ParentId != copied.Entities[0].Id || copiedGraph.Document.GraphId == originalGraph.Document.GraphId ||
            copiedGraph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.SetVisible).Properties["entity_id"].GetGuid() != copied.Entities[1].Id ||
            !ProjectScenesList.Items.OfType<SceneChoice>().Any(x => x.File == "Copy.forgeScene") ||
            ProjectScenesList.SelectedItem is not SceneChoice { File: "Source.forgeScene" })
            throw new Exception("Copy failed to remap the local graph/objects or refresh only the scene list.");
        Unchanged();
        // Copying the currently open dirty Main must clearly use its saved version, not the live edited object.
        dialog = await Open("Main.forgeScene", "Saved main copy");
        if (!Find<TextBlock>(dialog, "SceneCopyDirtyWarning").IsVisible) throw new Exception("Dirty source warning missing.");
        await Finish(dialog, "SceneCopyConfirm");
        if ((await _projectService.LoadSceneAsync(project, "Saved main copy.forgeScene")).Entities.Length != 0)
            throw new Exception("Dirty draft was silently included in a saved scene copy.");
        Unchanged();
        MoveHistory(false);
        if (HasChanges || !RedoMenu.IsEnabled) throw new Exception("Copy broke undo history.");
        MoveHistory(true);
        if (!ReferenceEquals(dirty, _currentScene)) throw new Exception("Copy broke redo history.");
        EditorLocalization.Apply("ru");

        // The viewport title opens a scene even when the management list is hidden. Two saved scenes
        // deliberately share the same displayed name; only file + UUID determine the destination.
        await _projectService.SaveSceneAsync(project, ProjectService.RenameScene(copied,source.Name));
        byte[] reviewedCopy=File.ReadAllBytes(output);
        await RefreshSceneListAsync(preserveSelection:true);
        Select("Source.forgeScene");
        var oldMode=_leftRailMode;
        if(!SetLeftRailMode(LeftRailMode.Hierarchy))throw new Exception("Could not hide scene management for viewport picker.");
        bool TitleHittable() => !ProjectScenesList.IsEffectivelyVisible && SceneTitleButton.TranslatePoint(
            new Point(SceneTitleButton.Bounds.Width/2,SceneTitleButton.Bounds.Height/2),this) is Point point &&
            this.InputHitTest(point) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(SceneTitleButton);
        try { await Until(TitleHittable, "Scene title shortcut was not actually hittable with scene management hidden."); }
        catch
        {
            var point = SceneTitleButton.TranslatePoint(new Point(SceneTitleButton.Bounds.Width/2,SceneTitleButton.Bounds.Height/2),this);
            var hit = point is Point p ? this.InputHitTest(p) as Visual : null;
            var ancestry = hit is null ? "none" : string.Join(" > ", hit.GetSelfAndVisualAncestors()
                .Select(v => v is Control c ? $"{c.GetType().Name}({c.Name}) {c.Bounds}" : v.GetType().Name));
            Console.WriteLine($"Scene picker hit: mode={_leftRailMode}, list={ProjectScenesList.IsEffectivelyVisible}, titleVisible={SceneTitleButton.IsEffectivelyVisible}, title={SceneTitleButton.Bounds}, point={point}, window={Bounds}, hit={ancestry}");
            CaptureTestWindow(this, "studio-scene-picker-hit-failure");
            throw;
        }
        async Task<ContextMenu> OpenTitle()
        {
            Click(SceneTitleButton);
            await Until(()=>SceneTitleButton.ContextMenu is {IsOpen:true},"Viewport scene picker did not open.");
            return SceneTitleButton.ContextMenu!;
        }
        MenuItem Choice(ContextMenu menu,string file)=>menu.Items.OfType<MenuItem>()
            .Single(item=>item.Tag is SceneChoice row&&row.File==file);
        async Task<Window> OpenPending(string file)
        {
            var popup=await OpenTitle();
            var choice=Choice(popup,file);
            if(!choice.IsEnabled)throw new Exception("Exact quick scene choice unavailable: "+file);
            choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle")),
                "Quick scene switch bypassed ordinary unsaved scene prompt.");
            return OwnedWindows.Single(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle"));
        }
        void Pending(Window pending,string key)=>Click(pending.GetVisualDescendants().OfType<Button>()
            .Single(button=>Equals(button.Content,EditorLocalization.Get(key))));
        var choicesPopup=await OpenTitle();
        var copyChoice=Choice(choicesPopup,"Copy.forgeScene");
        var sourceChoice=Choice(choicesPopup,"Source.forgeScene");
        if(copyChoice.Tag is not SceneChoice reviewed||reviewed.Id!=copied.SceneId||
            sourceChoice.Tag is not SceneChoice reviewedSource||reviewedSource.Id!=source.SceneId||
            !reviewed.Label.Contains(source.Name)||!reviewedSource.Label.Contains(source.Name)||
            Choice(choicesPopup,"Main.forgeScene").IsEnabled)
            throw new Exception("Quick scene picker lost exact duplicate names/UUIDs or offered reopening the active scene.");
        await Task.Delay(100);CaptureEditorView("viewport-scene-picker");
        choicesPopup.Close();
        copyChoice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Unchanged();
        var pending=await OpenPending("Copy.forgeScene");
        var previousChoices=ProjectScenesList.ItemsSource;
        Pending(pending,"Cancel");
        await Until(()=>!_confirming&&!_switching&&!ReferenceEquals(previousChoices,ProjectScenesList.ItemsSource),
            "Quick scene cancellation did not release normal scene decision.");
        if(ProjectScenesList.SelectedItem is not SceneChoice retained||retained.File!="Source.forgeScene")
            throw new Exception("Cancelling quick scene switch changed the management selection.");
        Unchanged();

        pending=await OpenPending("Copy.forgeScene");
        File.WriteAllBytes(output,File.ReadAllBytes(Path.Combine(directory,"Scenes","Saved main copy.forgeScene")));
        Pending(pending,"SkipSave");
        await Until(()=>!_confirming&&!_switching&&StatusText.Text?.Contains(EditorLocalization.Get("SceneQuickChanged"))==true,
            "Quick switch accepted a scene that replaced the reviewed UUID.");
        File.WriteAllBytes(output,reviewedCopy);
        await RefreshSceneListAsync(preserveSelection:true);
        Unchanged();
        pending=await OpenPending("Copy.forgeScene");Pending(pending,"SkipSave");
        await Until(()=>!_confirming&&!_switching&&_currentScene?.SceneId==copied.SceneId,
            "Quick switch did not open the exact selected saved scene.");
        if(Path.GetFileName(_currentScene!.SceneFilePath)!="Copy.forgeScene"||HasChanges||UndoMenu.IsEnabled||
            !File.ReadAllBytes(scenePath).SequenceEqual(mainBytes)||!File.ReadAllBytes(output).SequenceEqual(reviewedCopy)||
            !File.ReadAllBytes(source.SceneFilePath).SequenceEqual(sourceBytes)||!File.ReadAllBytes(graphPath).SequenceEqual(graphBytes))
            throw new Exception("Quick scene switch wrote a source/draft or opened wrong identity.");
        choicesPopup=await OpenTitle();Choice(choicesPopup,"Main.forgeScene").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>!_switching&&Path.GetFileName(_currentScene?.SceneFilePath)=="Main.forgeScene",
            "Clean quick switch did not return to exact Main scene.");
        SetLeftRailMode(oldMode);
    }
}
