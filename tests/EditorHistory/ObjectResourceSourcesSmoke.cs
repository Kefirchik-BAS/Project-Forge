using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual inspector source chooser, precise catalog navigation and stale/missing guards.</summary>
    private async Task VerifyObjectResourceSourcesAsync(DirectoryInfo root)
    {
        await VerifySpriteUsageNavigationAsync(root);
        await VerifyLiveResourceUsageAsync(root);
        await VerifyPrototypeGalleryAsync(root);
        await VerifyPrototypeShapeCreationAsync(root);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control owner, string name) where T : Control =>
            owner.GetLogicalDescendants().OfType<T>().Single(item => item.Name == name);
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        const string sprite = "Assets/Sprites/base.png", frame = "Assets/Sprites/frame.png", missing = "Assets/Sprites/missing.png";
        const string audio = "Assets/Audio/surface.wav";
        var project = await _projectService.CreateAsync(root.FullName, "Object sources");
        var material = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Material A", Sound = new(audio, 50) };
        project = project with { Materials = [material] };
        await _projectService.SaveAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory, "Assets/Sprites"));
        foreach (var path in new[] { sprite, frame })
        {
            using var input = Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png"));
            using var output = File.Create(Path.Combine(directory, path));
            input.CopyTo(output);
        }
        Directory.CreateDirectory(Path.Combine(directory, "Assets/Audio"));
        // A silent, valid PCM16 sample is enough for catalog metadata inspection.
        byte[] wave = Convert.FromHexString("524946462800000057415645666D74201000000001000100401F0000803E000002001000646174610400000000000000");
        File.WriteAllBytes(Path.Combine(directory, audio), wave);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var actor = SceneMaterials.Assign(ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor sources" }, sprite), material);
        var idle = Guid.NewGuid(); var run = Guid.NewGuid();
        actor = new SceneAnimationLibrary(idle, [new(idle, "Idle", new SceneSpriteAnimation([sprite, frame], 12, true)),
            new(run, "Run", new SceneSpriteAnimation([frame, missing], 12, true))]).Write(actor);
        var other = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "No sources" };
        await _projectService.SaveSceneAsync(project, scene with { Entities = [actor, other] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        var savedLayout = CapturePanels();
        var paths = new[] { project.ProjectFilePath, baseline.SceneFilePath, Path.Combine(directory, sprite),
            Path.Combine(directory, frame), Path.Combine(directory, audio) };
        var bytes = paths.ToDictionary(path => path, File.ReadAllBytes);
        _fixedObjects.Add(actor.Id); _hiddenObjects.Add(actor.Id);
        RefreshHierarchy(actor.Id);
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !_fixedObjects.Contains(actor.Id) || !_hiddenObjects.Contains(actor.Id) ||
                bytes.Any(pair => !File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)))
                throw new Exception("Object resource navigation changed scene, history, lock or files.");
        }
        async Task<ObjectResourceSourcesWindow> Open(Action entry)
        {
            if (!InspectorObjectSources.IsVisible || !InspectorObjectSources.IsEnabled)
                throw new Exception("Inspector source action unavailable.");
            entry();
            await Until(() => OwnedWindows.OfType<ObjectResourceSourcesWindow>().Any(window => window.IsVisible),
                "Object source chooser did not open.");
            return OwnedWindows.OfType<ObjectResourceSourcesWindow>().Single(window => window.IsVisible);
        }
        async Task Select(ObjectResourceSourcesWindow window, string path)
        {
            Find<TextBox>(window, "ObjectSourceSearch").Text = path;
            var rows = Find<ListBox>(window, "ObjectSourceRows");
            await Until(() => rows.Items.OfType<ObjectResourceSource>().Count() == 1 &&
                rows.Items.OfType<ObjectResourceSource>().Single().Path == path, "Exact source selection failed.");
        }
        async Task Finish(ObjectResourceSourcesWindow window, string action)
        {
            Click(Find<Button>(window, action));
            await Until(() => !window.IsVisible && !_confirming && IsEnabled, "Source chooser did not close.");
        }
        async Task Located(ProjectResourceKind kind, string path, Guid? id = null)
        {
            await Until(() => _resourceDock?.Selected is { } selected && selected.Kind == kind &&
                selected.RelativePath == path && (id is null || selected.Identity == id),
                "Resource browser did not locate the exact source.");
            if (_selectedEntityId != actor.Id || _bottomPanelCollapsed || !OutputPanelBorder.IsVisible)
                throw new Exception("Source navigation changed scene selection or failed to restore panel.");
            Unchanged();
        }

        try
        {
            SetResourceTab(true);
            BottomPanelToggleButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!_bottomPanelCollapsed || _resourceDock is not null) throw new Exception("Fixture failed to collapse resources.");
            var window = await Open(() => Click(InspectorObjectSources));
            var sources = Find<ListBox>(window, "ObjectSourceRows").Items.OfType<ObjectResourceSource>().ToArray();
            if (sources.Length != 5 || sources.Single(source => source.Path == sprite).Role != "ObjectSourceBaseAnimation" ||
                sources.Count(source => source.Path == frame) != 1 ||
                sources.Single(source => source.Kind == ProjectResourceKind.Material).Identity != material.Id ||
                sources.Single(source => source.Kind == ProjectResourceKind.Audio).Path != audio)
                throw new Exception("Exact object sources, deduplication or role metadata.");
            await Task.Delay(100); CaptureTestWindow(window, "inspector-object-sources");
            await Select(window, missing);
            await Until(() => !Find<Button>(window, "ObjectSourceLocate").IsEnabled, "Missing source offered navigation.");
            Click(Find<Button>(window, "ObjectSourceLocate"));
            if (!window.IsVisible || !_bottomPanelCollapsed || _resourceDock is not null)
                throw new Exception("Unavailable source attempted navigation.");
            await Finish(window, "ObjectSourceCancel");
            if (!_bottomPanelCollapsed || _resourceDock is not null || _selectedEntityId != actor.Id)
                throw new Exception("Source chooser cancellation opened a dock or changed selection.");
            Unchanged();

            // Explicitly locate the material even though a base sprite exists; exact UUID and collapsed state are protected.
            window = await Open(() => Click(InspectorObjectSources));
            await Select(window, ProjectResourceCatalog.MaterialKey(material.Id));
            await Finish(window, "ObjectSourceLocate");
            await Located(ProjectResourceKind.Material, ProjectResourceCatalog.MaterialKey(material.Id), material.Id);
            window = await Open(() => FilterPalette(PaletteCommands(), "object sources asset references").Single().Execute());
            await Select(window, audio); await Finish(window, "ObjectSourceLocate");
            await Located(ProjectResourceKind.Audio, audio);
            window = await Open(() => Click(InspectorObjectSources));
            await Select(window, frame); await Finish(window, "ObjectSourceLocate");
            await Located(ProjectResourceKind.Sprite, frame);

            // A stale selection or immediate raw query change cannot navigate an old reviewed choice.
            window = await Open(() => Click(InspectorObjectSources));
            await Select(window, sprite);
            Find<TextBox>(window, "ObjectSourceSearch").Text = "not-a-source";
            Click(Find<Button>(window, "ObjectSourceLocate"));
            await Until(() => !Find<Button>(window, "ObjectSourceLocate").IsEnabled, "Stale query still enabled.");
            if (!window.IsVisible || _resourceDock?.Selected?.RelativePath != frame)
                throw new Exception("Delayed source search navigated stale row.");
            await Select(window, sprite);
            RefreshHierarchy(other.Id);
            await Finish(window, "ObjectSourceLocate");
            if (_selectedEntityId != other.Id || _resourceDock?.Selected?.RelativePath != frame || InspectorObjectSources.IsVisible)
                throw new Exception("Stale selection changed catalog or inspector actions.");
            Unchanged();
            RefreshHierarchy(selectionIds: [actor.Id, other.Id]);
            if (InspectorObjectSources.IsVisible) throw new Exception("Group exposed single-object sources.");
            Unchanged();
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}
