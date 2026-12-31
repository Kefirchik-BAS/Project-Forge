using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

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
            await Select(window,sprite);
            await Until(()=>Find<SelectableTextBlock>(window,"StudioObjectSourcePath").Text==sprite&&
                Find<Button>(window,"ObjectSourceLocate").IsEnabled,"Exact source detail missing.");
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
            if(ResourceReadyLibraryButton.IsEffectivelyVisible)throw new Exception("Materials offered an unrelated built-in gallery.");
            window = await Open(() => FilterPalette(PaletteCommands(), "object sources asset references").Single().Execute());
            await Select(window, audio); await Finish(window, "ObjectSourceLocate");
            await Located(ProjectResourceKind.Audio, audio);

            // The context button opens the corresponding real library without revealing the old left-side tools.
            string[] AudioFiles()=>Directory.GetFiles(Path.Combine(directory,"Assets/Audio"),"*.wav").Order(StringComparer.Ordinal).ToArray();
            var audioFiles=AudioFiles();
            bool ReadyButtonHittable()=>ResourceReadyLibraryButton.IsEffectivelyVisible&&ResourceReadyLibraryButton.IsEnabled&&
                ResourceReadyLibraryButton.Bounds.Width>20&&ResourceReadyLibraryButton.Bounds.Height>16&&
                ResourceReadyLibraryButton.TranslatePoint(new Point(ResourceReadyLibraryButton.Bounds.Width/2,
                    ResourceReadyLibraryButton.Bounds.Height/2),this) is Point point&&this.InputHitTest(point) is Visual hit&&
                hit.GetSelfAndVisualAncestors().Contains(ResourceReadyLibraryButton);
            await Until(ReadyButtonHittable,
                "Audio dock does not expose its built-in library.");
            Click(ResourceReadyLibraryButton);
            await Until(()=>OwnedWindows.OfType<BuiltInSoundWindow>().Any(w=>w.IsVisible),"Ready sound library did not open.");
            var sounds=OwnedWindows.OfType<BuiltInSoundWindow>().Single(w=>w.IsVisible);
            Click(Find<Button>(sounds,"ReadySoundCancel"));
            await Until(()=>!sounds.IsVisible&&!_confirming,"Ready sound library did not close.");
            if(!AudioFiles().SequenceEqual(audioFiles)||_resourceDock?.Selected?.RelativePath!=audio)
                throw new Exception("Cancelling the ready sound library changed files or the source selection.");
            Unchanged();

            Click(ResourceReadyLibraryButton);
            await Until(()=>OwnedWindows.OfType<BuiltInSoundWindow>().Any(w=>w.IsVisible),"Ready sound library did not reopen.");
            sounds=OwnedWindows.OfType<BuiltInSoundWindow>().Single(w=>w.IsVisible);
            Find<TextBox>(sounds,"ReadySoundSearch").Text="ButtonPress";
            await Until(()=>Find<ListBox>(sounds,"ReadySoundList").ItemCount==1&&Find<Button>(sounds,"ReadySoundImport").IsEnabled,
                "Exact ready sound could not be chosen.");
            Click(Find<Button>(sounds,"ReadySoundImport"));
            const string readyAudio="Assets/Audio/clip-forge-buttonpress.wav";
            await Until(()=>!sounds.IsVisible&&!_confirming&&_resourceDock?.Selected?.RelativePath==readyAudio,
                "Ready sound not imported and revealed in the actual dock.");
            if(AudioFiles().Length!=audioFiles.Length+1||
                !File.ReadAllBytes(Path.Combine(directory,readyAudio)).SequenceEqual(BuiltInSoundCatalog.Encode(
                    BuiltInSoundCatalog.Entries.Single(entry=>entry.Id=="ButtonPress"))))
                throw new Exception("Ready sound import did not produce the exact reviewed asset.");
            Unchanged();
            await Until(ReadyButtonHittable,"Ready library action left the visible resource dock after import.");
            CaptureEditorView("studio-resource-ready-audio");
            var more=Find<Button>(_resourceDock!,"ResourceMore");
            bool MoreHittable()=>more.IsEffectivelyVisible&&more.IsEnabled&&
                more.TranslatePoint(new Point(more.Bounds.Width/2,more.Bounds.Height/2),this) is Point point&&
                this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(more);
            await Until(MoreHittable,"Compact sound overflow is not reachable.");
            Click(more);
            await Until(()=>more.ContextMenu?.IsOpen==true,"Compact sound overflow did not open.");
            var audioMenu=more.ContextMenu!;
            if(!audioMenu.Items.OfType<MenuItem>().Select(item=>item.Name).SequenceEqual(
                new[]{"ResourceMoreRename","ResourceMoreCopy"}))
                throw new Exception("Sound overflow offered unrelated sprite operations.");
            audioMenu.Close();
            Unchanged();

            window = await Open(() => Click(InspectorObjectSources));
            await Select(window, frame); await Finish(window, "ObjectSourceLocate");
            await Located(ProjectResourceKind.Sprite, frame);

            string[] SpriteFiles()=>Directory.GetFiles(Path.Combine(directory,"Assets/Sprites"),"*.png").Order(StringComparer.Ordinal).ToArray();
            var spriteFiles=SpriteFiles();
            await Until(ReadyButtonHittable,
                "Sprite dock does not expose its built-in library.");
            Click(ResourceReadyLibraryButton);
            await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Ready sprite gallery did not open.");
            var gallery=OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
            Click(Find<Button>(gallery,"PrototypeGalleryCancel"));
            await Until(()=>!gallery.IsVisible&&IsEnabled,"Ready sprite gallery did not close.");
            if(!SpriteFiles().SequenceEqual(spriteFiles)||_resourceDock?.Selected?.RelativePath!=frame)
                throw new Exception("Cancelling the ready sprite gallery changed files or resource selection.");
            Unchanged();
            Click(ResourceReadyLibraryButton);
            await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Ready sprite gallery did not reopen.");
            gallery=OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
            Find<TextBox>(gallery,"PrototypeGallerySearch").Text="PressurePlate";
            await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").ItemCount==1&&
                Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled,"Exact ready sprite could not be chosen.");
            Click(Find<Button>(gallery,"PrototypeGalleryImport"));
            string? importedPath=null;
            await Until(()=>
            {
                if(gallery.IsVisible||_resourceDock?.Selected is not { Kind:ProjectResourceKind.Sprite } selected||
                   !selected.RelativePath.StartsWith("Assets/Sprites/Prototype-PressurePlate-",StringComparison.Ordinal))return false;
                importedPath=selected.RelativePath;
                return true;
            },"Ready sprite not imported and revealed in the actual dock.");
            using(var expected=PrototypeShapeAsset.Encode(PrototypeShape.PressurePlate))
                if(importedPath is null||SpriteFiles().Length!=spriteFiles.Length+1||
                    !File.ReadAllBytes(Path.Combine(directory,importedPath)).SequenceEqual(expected.ToArray()))
                    throw new Exception("Ready sprite import did not produce the exact reviewed asset.");
            Unchanged();
            await Until(ReadyButtonHittable,"Ready library action left the visible sprite dock after import.");
            CaptureEditorView("studio-resource-ready-sprite");
            more=Find<Button>(_resourceDock!,"ResourceMore");
            var detailScroll=Find<ScrollViewer>(_resourceDock!,"ResourceDetailsScroll");
            var image=_resourceDock!.Preview;
            bool FullThumbnail()=>image.IsEffectivelyVisible&&image.Source is not null&&image.Bounds.Height>=32&&
                image.TranslatePoint(new Point(0,0),detailScroll) is Point top&&
                image.TranslatePoint(new Point(image.Bounds.Width,image.Bounds.Height),detailScroll) is Point bottom&&
                top.Y>=-1&&bottom.Y<=detailScroll.Viewport.Height+1&&bottom.X<=detailScroll.Viewport.Width+1;
            await Until(FullThumbnail,"Compact sprite thumbnail is clipped by secondary actions.");
            CaptureEditorView("studio-resource-compact-preview");
            await Until(MoreHittable,"Compact sprite overflow is not reachable.");
            Click(more);
            await Until(()=>more.ContextMenu?.IsOpen==true,"Compact sprite overflow did not open.");
            var spriteMenu=more.ContextMenu!;
            if(!spriteMenu.Items.OfType<MenuItem>().Select(item=>item.Name).SequenceEqual(
                new[]{"ResourceMoreBatchCreate","ResourceMoreUses","ResourceMoreRename","ResourceMoreCopy","ResourceMoreSpriteSwap"}))
                throw new Exception("Sprite overflow lost existing creation or resource commands.");
            var findUses=spriteMenu.Items.OfType<MenuItem>().Single(item=>item.Name=="ResourceMoreUses");
            if(!findUses.IsEnabled)throw new Exception("Exact sprite usage action unavailable.");
            findUses.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>!spriteMenu.IsOpen,"Secondary action did not dismiss its popup.");
            if(_selectedEntityId!=actor.Id||_resourceDock?.Selected?.RelativePath!=importedPath)
                throw new Exception("Usage review of an unused sprite changed scene or resource selection.");
            Unchanged();

            // A stale selection or immediate raw query change cannot navigate an old reviewed choice.
            window = await Open(() => Click(InspectorObjectSources));
            await Select(window, sprite);
            Find<TextBox>(window, "ObjectSourceSearch").Text = "not-a-source";
            Click(Find<Button>(window, "ObjectSourceLocate"));
            await Until(() => !Find<Button>(window, "ObjectSourceLocate").IsEnabled, "Stale query still enabled.");
            if (!window.IsVisible || _resourceDock?.Selected?.RelativePath != importedPath)
                throw new Exception("Delayed source search navigated stale row.");
            await Select(window, sprite);
            RefreshHierarchy(other.Id);
            await Finish(window, "ObjectSourceLocate");
            if (_selectedEntityId != other.Id || _resourceDock?.Selected?.RelativePath != importedPath || InspectorObjectSources.IsVisible)
                throw new Exception("Stale selection changed catalog or inspector actions.");
            Unchanged();
            RefreshHierarchy(selectionIds: [actor.Id, other.Id]);
            if (InspectorObjectSources.IsVisible) throw new Exception("Group exposed single-object sources.");
            Unchanged();
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}
