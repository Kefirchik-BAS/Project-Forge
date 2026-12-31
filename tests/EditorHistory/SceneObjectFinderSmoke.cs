using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual find-object entry points, exact selection, cancellation and safe viewport framing.</summary>
    private async Task VerifySceneObjectFinderAsync(DirectoryInfo root)
    {
        await VerifyViewportBookmarksAsync(root);
        await VerifySceneSelectionSetsAsync(root);
        await VerifySceneSimilarSelectionAsync(root);
        await VerifySceneLevelMapAsync(root);
        await VerifySceneHistoryReviewAsync(root);
        await VerifySceneControlMapAsync(root);
        await VerifyGameInputLabelsAsync(root);
        VerifyBoundedFinderPaths();
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control owner, string name) where T : Control =>
            owner.GetLogicalDescendants().OfType<T>().Single(item => item.Name == name);
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Scene object finder");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var parentA = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Dock A" };
        var parentB = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Dock B" };
        var a = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), ParentId = parentA.Id, Name = "Crate" },
            new ForgeTransform2D(963, 470, 0, 1, 1));
        var b = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), ParentId = parentB.Id,
            Name = "Crate", Enabled = false }, new ForgeTransform2D(-860, 680, 0, 1, 1));
        const string sprite="Assets/Sprites/finder.png";
        var spritePath=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,sprite);
        Directory.CreateDirectory(Path.GetDirectoryName(spritePath)!);
        using(var input=Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
        using(var output=File.Create(spritePath))input.CopyTo(output);
        a=ForgeSceneSprite2D.Write(a,sprite);
        // A larger fixture exercises full-scene matching beyond the bounded visible result set.
        var filler = Enumerable.Range(0, SceneObjectFinderWindow.MaximumRows + 1)
            .Select(i => new ForgeSceneEntity { Id = Guid.NewGuid(), Name = $"Filler {i:D3}" }).ToArray();
        await _projectService.SaveSceneAsync(project, scene with { Entities = [parentA, parentB, a, b, .. filler] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var before = _currentScene!;
        _hiddenObjects.Add(b.Id); _fixedObjects.Add(b.Id);
        SceneHierarchySearch.Text = "Dock A";
        await Task.Delay(40);
        RefreshHierarchy(parentA.Id, preserveFilter: true);
        var offset = _cameraOffset;
        double zoom = _cameraZoom;
        byte[] manifest = File.ReadAllBytes(project.ProjectFilePath), saved = File.ReadAllBytes(before.SceneFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !_hiddenObjects.Contains(b.Id) || !_fixedObjects.Contains(b.Id) || _currentScene.Entities.Single(e => e.Id == b.Id).Enabled ||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Object finder altered authored scene, protection or files.");
        }
        async Task<SceneObjectFinderWindow> Open(Action entry)
        {
            entry();
            await Until(() => OwnedWindows.OfType<SceneObjectFinderWindow>().Any(w => w.IsVisible), "Object finder unavailable.");
            return OwnedWindows.OfType<SceneObjectFinderWindow>().Single(w => w.IsVisible);
        }
        ListBox Rows(SceneObjectFinderWindow window) => Find<ListBox>(window, "SceneObjectFindResults");
        TextBox Query(SceneObjectFinderWindow window) => Find<TextBox>(window, "SceneObjectFindQuery");
        async Task Match(SceneObjectFinderWindow window, string query, int count)
        {
            Query(window).Text = query;
            await Until(() => Rows(window).ItemCount == count, "Object finder query count.");
        }
        async Task Finish(SceneObjectFinderWindow window, string action)
        {
            Click(Find<Button>(window, action));
            await Until(() => !window.IsVisible && !_confirming && IsEnabled, "Object finder did not close.");
        }

        // Ctrl+F from the actual canvas opens independently of the hierarchy and its filter.
        var window = await Open(() => SceneCanvas.RaiseEvent(new KeyEventArgs
            { RoutedEvent = KeyDownEvent, Key = Key.F, KeyModifiers = KeyModifiers.Control }));
        if (Rows(window).ItemCount != SceneObjectFinderWindow.MaximumRows ||
            !Find<TextBlock>(window, "SceneObjectFindCount").Text!.Contains(before.Entities.Length.ToString()))
            throw new Exception("Object finder limit or total count.");
        await Match(window, "Filler", SceneObjectFinderWindow.MaximumRows);
        await Match(window, "path:Dock B/Crate", 1);
        var hidden = Rows(window).Items.OfType<SceneObjectFindRow>().Single();
        if (hidden.Id != b.Id || hidden.Path != "Dock B/Crate" ||
            !hidden.State.Contains(EditorLocalization.Get("SceneObjectFindHidden")) ||
            !hidden.State.Contains(EditorLocalization.Get("SceneObjectFindLocked")) ||
            !hidden.State.Contains(EditorLocalization.Get("SceneObjectFindDisabled")))
            throw new Exception("Object finder exact path or state.");
        if (_selectedEntityId != parentA.Id || SceneHierarchySearch.Text != "Dock A" || _cameraOffset != offset || _cameraZoom != zoom)
            throw new Exception("Typing in object finder changed selection or viewport.");
        await Finish(window, "SceneObjectFindCancel"); Unchanged();

        // Both identical names are distinguished by full path and UUID; immediate stale clicks cannot select.
        window = await Open(() => Click(SceneObjectFindButton));
        await Match(window, "Crate", 2);
        var matches = Rows(window).Items.OfType<SceneObjectFindRow>().ToArray();
        if (!matches.Select(row => row.Id).ToHashSet().SetEquals([a.Id, b.Id]) ||
            !matches.Select(row => row.Path).ToHashSet().SetEquals(["Dock A/Crate", "Dock B/Crate"]))
            throw new Exception("Duplicate object names not disambiguated.");
        Rows(window).SelectedItem=matches.Single(row=>row.Id==a.Id);
        await Until(()=>Find<Image>(window,"StudioObjectFindPreview").Source is not null&&
            Find<SelectableTextBlock>(window,"StudioObjectFindDetails").Text?.Contains(a.Id.ToString("D"))==true,
            "Object finder exact authored image/identity missing.");
        await Task.Delay(100); CaptureTestWindow(window, "scene-object-finder");
        Query(window).Text = "does-not-exist";
        Click(Find<Button>(window, "SceneObjectFindSelect"));
        await Until(() => Rows(window).ItemCount == 0 && !Find<Button>(window, "SceneObjectFindSelect").IsEnabled, "Empty query still actionable.");
        if (!window.IsVisible || _selectedEntityId != parentA.Id) throw new Exception("Stale finder row accepted.");
        await Match(window, "uuid:" + b.Id.ToString("D"), 1);
        await Finish(window, "SceneObjectFindSelect");
        if (_selectedEntityId != b.Id || SceneHierarchySearch.Text != "" || _cameraOffset != offset || _cameraZoom != zoom)
            throw new Exception("Select-only did not select exact UUID without framing.");
        Unchanged();

        // Edit menu framing navigates to the other duplicate and changes only the viewport.
        window = await Open(() => SceneObjectFindMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        await Match(window, "uuid:" + a.Id.ToString("N"), 1);
        await Finish(window, "SceneObjectFindFrame");
        if (_selectedEntityId != a.Id || (_cameraOffset == offset && _cameraZoom == zoom))
            throw new Exception("Select and frame did not navigate to the exact visible object.");
        Unchanged();

        // A replacement draft while the modal is open must block navigation.
        window = await Open(() => FilterPalette(PaletteCommands(), "find scene object navigate").Single().Execute());
        await Match(window, "uuid:" + b.Id, 1);
        _currentScene = before with { Name = before.Name };
        await Finish(window, "SceneObjectFindFrame");
        try { if (_selectedEntityId != a.Id) throw new Exception("Stale scene finder applied."); }
        finally { _currentScene = before; }
        Unchanged();
        SceneHierarchySearch.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F,
            KeyModifiers = KeyModifiers.Control });
        await Task.Delay(40);
        if (OwnedWindows.OfType<SceneObjectFinderWindow>().Any(w => w.IsVisible))
            throw new Exception("Object finder stole Ctrl+F from a text field.");
    }
    /// <summary>Preserve the exact old path grammar and bounded traversal even for malformed parent references.</summary>
    private static void VerifyBoundedFinderPaths()
    {
        var entries = Enumerable.Range(0, SceneHierarchy2D.MaxDepth + 3).Select(i => new ForgeSceneEntity
        {
            Id = new Guid(i + 1, 0, 0, new byte[8]),
            ParentId = i == 0 ? null : new Guid(i, 0, 0, new byte[8]),
            Name = i % 3 == 0 ? "Корень " + i : i % 3 == 1 ? "" : "Child/" + i
        }).ToList();
        var cyclic = Guid.NewGuid();
        entries.Add(new ForgeSceneEntity { Id = cyclic, ParentId = cyclic, Name = "loop" });
        entries.Add(new ForgeSceneEntity { Id = Guid.NewGuid(), ParentId = Guid.NewGuid(), Name = "missing" });
        entries.Add(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = null! });
        var byId = entries.ToDictionary(entity => entity.Id);
        foreach (var entity in entries)
        {
            var segments = new List<string> { entity.Name };
            Guid? parent = entity.ParentId;
            while (parent.HasValue && segments.Count <= SceneHierarchy2D.MaxDepth && byId.TryGetValue(parent.Value, out var item))
            {
                segments.Add(item.Name); parent = item.ParentId;
            }
            segments.Reverse();
            if (HierarchySearch2D.PathOf(entity, byId) != string.Join("/", segments))
                throw new Exception("Bounded object path grammar changed.");
        }
    }

}
