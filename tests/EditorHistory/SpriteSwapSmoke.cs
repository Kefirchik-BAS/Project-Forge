using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the shared resource browser's real comparison dialog and one-scene undoable substitution.</summary>
    private async Task VerifySpriteSwapAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Sprite replacement");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string source = "Assets/Sprites/source.png", target = "Assets/Sprites/target.png", small = "Assets/Sprites/small.png";
        void Image(string path, int size, SKColor color)
        {
            using var bitmap = new SKBitmap(size, size);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(source, 16, SKColors.Blue); Image(target, 32, SKColors.Green); Image(small, 4, SKColors.Red);
        ForgeSceneEntity Make(string name, bool enabled = true) => ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = enabled },
                new ForgeTransform2D(10, -5, 15, 2, 1)), source);
        var whole = SceneBox2D.Write(Make("Whole"), new SceneBox2D(24, 18));
        var region = SceneSpriteRegion.Write(Make("Atlas", false), new TileSourceRect(8, 8, 8, 8));
        var locked = Make("Locked"); var hidden = Make("Hidden");
        var animated = new SceneSpriteAnimation([source, target], 8, true).Write(Make("Animated"));
        string prefab = await _projectService.CreatePrefabAsync(project, "Linked source", Make("Linked"));
        var linked = await _projectService.InstantiateLinkedPrefabAsync(project, prefab);
        var unrelated = ForgeSceneSprite2D.Write(Make("Unrelated"), target);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [whole, region, locked, hidden, animated, linked, unrelated] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var before = _currentScene!;
        _fixedObjects.Add(locked.Id); _hiddenObjects.Add(hidden.Id);
        RefreshHierarchy(whole.Id);
        var selection = SelectedIds();
        byte[] sourceBytes = File.ReadAllBytes(Path.Combine(directory, source));
        byte[] targetBytes = File.ReadAllBytes(Path.Combine(directory, target));
        byte[] sceneBytes = File.ReadAllBytes(before.SceneFilePath);
        byte[] manifestBytes = File.ReadAllBytes(project.ProjectFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !SelectedIds().SequenceEqual(selection) ||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifestBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, source)).SequenceEqual(sourceBytes))
                throw new Exception("Unconfirmed replacement modified scene, selection, files or history.");
        }
        OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
        var browser = _floatingResourceBrowser ?? throw new Exception("Resource catalog did not open.");
        var catalogList = Find<ListBox>(browser, "ResourceResults");
        await Until(() => catalogList.Items.OfType<ProjectResourceEntry>().Any(row => row.RelativePath == source), "Source not listed.");
        catalogList.SelectedItem = catalogList.Items.OfType<ProjectResourceEntry>().Single(row => row.RelativePath == source);
        async Task<SpriteSwapWindow> Open()
        {
            Click(Find<Button>(browser, "ResourceSpriteSwap"));
            await Until(() => browser.OwnedWindows.OfType<SpriteSwapWindow>().Any(w => w.IsVisible), "Sprite swap dialog did not open.");
            return browser.OwnedWindows.OfType<SpriteSwapWindow>().Single(w => w.IsVisible);
        }
        async Task Inspect(SpriteSwapWindow dialog, string asset, bool allowed)
        {
            var list = Find<ListBox>(dialog, "SpriteSwapTargets");
            list.SelectedItem = list.Items.OfType<ProjectResourceEntry>().Single(row => row.RelativePath == asset);
            var check = Find<Button>(dialog, "SpriteSwapInspect");
            await Until(() => check.IsEnabled, "Sprite check unavailable.");
            Click(check);
            await Until(() => check.IsEnabled && Find<Button>(dialog, "SpriteSwapApply").IsEnabled == allowed &&
                Find<SelectableTextBlock>(dialog, "SpriteSwapReport").Text!.Contains(asset), "Sprite review did not finish or incorrect eligibility.");
        }
        async Task Finish(SpriteSwapWindow dialog, string button)
        {
            Click(Find<Button>(dialog, button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Sprite swap dialog did not finish.");
        }
        try
        {
            var dialog = await Open();
            await Inspect(dialog, small, false);
            if (!Find<SelectableTextBlock>(dialog, "SpriteSwapReport").Text!.Contains(EditorLocalization.Get("SpriteSwapRegionBlocked")))
                throw new Exception("Atlas incompatibility not explained.");
            await Inspect(dialog, target, true);
            string review = Find<SelectableTextBlock>(dialog, "SpriteSwapReport").Text!;
            foreach (string key in new[] { "SpriteSwapProtected", "SpriteSwapLinked", "SpriteSwapAnimated" })
                if (!review.Contains(EditorLocalization.Get(key))) throw new Exception("Protected object reason missing: " + key);
            await Finish(dialog, "SpriteSwapCancel");
            Unchanged();

            dialog = await Open(); await Inspect(dialog, target, true);
            Image(target, 32, SKColors.Yellow);
            await Finish(dialog, "SpriteSwapApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("SpriteSwapChanged")) != true)
                throw new Exception("Changed replacement bytes were not reported.");
            Unchanged();
            File.WriteAllBytes(Path.Combine(directory, target), targetBytes);

            EditorLocalization.Apply("en");
            dialog = await Open(); await Inspect(dialog, target, true);
            await Task.Delay(100); CaptureTestWindow(dialog, "resource-sprite-swap");
            await Finish(dialog, "SpriteSwapApply");
            var after = _currentScene!;
            if (ReferenceEquals(after, before) || !HasChanges || !UndoMenu.IsEnabled || !SelectedIds().SequenceEqual(selection) ||
                after.Entities.Length != before.Entities.Length ||
                !after.Entities.Select(entity => entity.Id).SequenceEqual(before.Entities.Select(entity => entity.Id)))
                throw new Exception("Sprite replacement did not preserve authoring identity/selection.");
            for (int i = 0; i < before.Entities.Length; i++)
            {
                var old = before.Entities[i]; var next = after.Entities[i];
                if (old.Id == whole.Id || old.Id == region.Id)
                {
                    if (ForgeSceneSprite2D.ReadAssetPath(next) != target || SceneSpriteRegion.Read(next) != SceneSpriteRegion.Read(old) ||
                        ForgeSceneTransform2D.Read(next) != ForgeSceneTransform2D.Read(old) ||
                        SceneBox2D.Read(next) != SceneBox2D.Read(old) || next.Enabled != old.Enabled ||
                        !next.Components.Select(component => component.TypeId).SequenceEqual(old.Components.Select(component => component.TypeId)) ||
                        !next.Components.Where(component => component.TypeId != "forge.sprite2d")
                            .SequenceEqual(old.Components.Where(component => component.TypeId != "forge.sprite2d")))
                        throw new Exception("Sprite replacement altered unrelated data.");
                }
                else if (!ReferenceEquals(old, next)) throw new Exception("Protected/unrelated object changed.");
            }
            if (!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifestBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, source)).SequenceEqual(sourceBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, target)).SequenceEqual(targetBytes))
                throw new Exception("Sprite replacement wrote a file.");
            MoveHistory(false); Unchanged();
            MoveHistory(true);
            if (!ReferenceEquals(after, _currentScene)) throw new Exception("Sprite replacement redo did not restore exact scene.");
            MoveHistory(false);
        }
        finally { CloseFloatingResourceBrowser(); EditorLocalization.Apply("ru"); }
        await VerifyResourceAssignmentAsync(root);
        await VerifySpriteBatchLayoutAsync(root);
        await VerifyAnimationSpriteSwapAsync(root);
    }

    /// <summary>Assign a catalog-selected sprite or material directly to the exact selected objects, with one Undo.</summary>
    private async Task VerifyResourceAssignmentAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var first = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Одинаковое имя", Tint = "#AA3322", Opacity = 70 };
        var chosen = new ForgeMaterial { Id = Guid.NewGuid(), Name = first.Name, Tint = "#2299CC", Opacity = 45,
            Blend = 1, Physics = new ForgeMaterialPhysics(7, 0.1, 0.8) };
        var project = (await _projectService.CreateAsync(root.FullName, "Resource assignment")) with { Materials = [first, chosen] };
        await _projectService.SaveAsync(project);
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string source = "Assets/Sprites/assign-source.png", target = "Assets/Sprites/assign-target.png", small = "Assets/Sprites/assign-small.png";
        void Image(string path, int size, SKColor color)
        {
            using var bitmap = new SKBitmap(size, size);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(source, 16, SKColors.Blue); Image(target, 32, SKColors.Green); Image(small, 4, SKColors.Red);
        ForgeSceneEntity Make(string name) => ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name },
            new ForgeTransform2D(10, -5, 15, 2, 1));
        var appearance = new SceneSpritePresentation(80, 120, 90, 4, 7, 2, 0xFFFFFF, 0);
        var plain = SceneBox2D.Write(appearance.Write(Make("Plain")), new SceneBox2D(24, 18, Dynamic: true));
        var crop = SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(Make("Atlas"), source), new TileSourceRect(8, 8, 8, 8));
        var locked = ForgeSceneSprite2D.Write(Make("Locked"), source);
        var hidden = ForgeSceneSprite2D.Write(Make("Hidden"), source);
        var animated = new SceneSpriteAnimation([source, target], 8, true).Write(ForgeSceneSprite2D.Write(Make("Animated"), source));
        var unrelated = SceneMaterials.Assign(ForgeSceneSprite2D.Write(Make("Unrelated"), source), first);
        string prefab = await _projectService.CreatePrefabAsync(project, "Assignment linked", ForgeSceneSprite2D.Write(Make("Linked"), source));
        var linked = await _projectService.InstantiateLinkedPrefabAsync(project, prefab);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [plain, crop, locked, hidden, animated, unrelated, linked] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        _fixedObjects.Add(locked.Id); _hiddenObjects.Add(hidden.Id);
        RefreshHierarchy();
        byte[] sourceBytes = File.ReadAllBytes(Path.Combine(directory, source));
        byte[] targetBytes = File.ReadAllBytes(Path.Combine(directory, target));
        byte[] sceneBytes = File.ReadAllBytes(baseline.SceneFilePath);
        byte[] manifestBytes = File.ReadAllBytes(project.ProjectFilePath);
        void NoWrites()
        {
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifestBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, source)).SequenceEqual(sourceBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, target)).SequenceEqual(targetBytes))
                throw new Exception("Resource assignment modified a file.");
        }
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || HasChanges || UndoMenu.IsEnabled)
                throw new Exception("Unconfirmed assignment changed the scene/history.");
        }
        async Task Select(ResourceBrowserView view, string path)
        {
            var list = Find<ListBox>(view, "ResourceResults");
            await Until(() => list.Items.OfType<ProjectResourceEntry>().Any(row => row.RelativePath == path), "Resource not listed.");
            list.SelectedItem = list.Items.OfType<ProjectResourceEntry>().Single(row => row.RelativePath == path);
            await Until(() => view.Selected?.RelativePath == path && Find<Button>(view, "ResourceAssignSelection").IsVisible, "Assignment resource selection did not settle.");
        }
        async Task<ResourceAssignmentWindow> Open(ResourceBrowserView view, Window host)
        {
            Click(Find<Button>(view, "ResourceAssignSelection"));
            await Until(() => host.OwnedWindows.OfType<ResourceAssignmentWindow>().Any(w => w.IsVisible), "Assignment review did not open.");
            return host.OwnedWindows.OfType<ResourceAssignmentWindow>().Single(w => w.IsVisible);
        }
        async Task Finish(ResourceAssignmentWindow dialog, string button)
        {
            Click(Find<Button>(dialog, button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Assignment review did not finish.");
        }
        string Report(ResourceAssignmentWindow dialog)
        {
            // The catalog displays one target at a time. Read both the identity and the reason.
            var rows = Find<ListBox>(dialog, "ResourceAssignRows");
            var title = Find<TextBlock>(dialog, "ResourceAssignSelected");
            var details = Find<SelectableTextBlock>(dialog, "ResourceAssignReport");
            int original = rows.SelectedIndex;
            var report = new System.Text.StringBuilder();
            try
            {
                for (int i = 0; i < rows.ItemCount; i++)
                {
                    rows.SelectedIndex = i;
                    report.AppendLine(title.Text).AppendLine(details.Text);
                }
            }
            finally { rows.SelectedIndex = original; }
            return report.ToString();
        }
        try
        {
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            var browser = _floatingResourceBrowser ?? throw new Exception("Floating catalog did not open.");
            var view = browser.Browser;
            await Select(view, target);
            if (Find<Button>(view, "ResourceAssignSelection").IsEnabled)
                throw new Exception("Assignment without an object was enabled.");
            RefreshHierarchy(selectionIds: [plain.Id, crop.Id, locked.Id, hidden.Id, animated.Id, linked.Id]);
            var dialog = await Open(view, browser);
            if (Find<Button>(dialog, "ResourceAssignApply").IsEnabled ||
                !new[] { "SpriteSwapProtected", "SpriteSwapAnimated", "SpriteSwapLinked" }.All(key => Report(dialog).Contains(EditorLocalization.Get(key))))
                throw new Exception("Assignment group protection was not reviewed atomically.");
            await Finish(dialog, "ResourceAssignCancel"); Unchanged(); NoWrites();

            RefreshHierarchy(selectionIds: [plain.Id, crop.Id]);
            var selected = SelectedIds();
            await Select(view, small);
            dialog = await Open(view, browser);
            if (Find<Button>(dialog, "ResourceAssignApply").IsEnabled || !Report(dialog).Contains(EditorLocalization.Get("SpriteSwapRegionBlocked")))
                throw new Exception("Incompatible atlas assignment was not blocked.");
            await Finish(dialog, "ResourceAssignCancel");
            await Select(view, target);
            dialog = await Open(view, browser);
            if (!Find<Button>(dialog, "ResourceAssignApply").IsEnabled ||
                !selected.All(id => Report(dialog).Contains(id.ToString("D"))))
                throw new Exception("Assignment preview did not list exact selected UUIDs.");
            await Task.Delay(100); CaptureTestWindow(dialog, "resource-assign-sprite-review");
            Image(target, 32, SKColors.Yellow);
            await Finish(dialog, "ResourceAssignApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("ResourceAssignChanged")) != true)
                throw new Exception("Changed image bytes were not reported.");
            Unchanged(); File.WriteAllBytes(Path.Combine(directory, target), targetBytes); NoWrites();

            dialog = await Open(view, browser);
            await Finish(dialog, "ResourceAssignApply");
            var spriteAfter = _currentScene!;
            ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
            if (!HasChanges || !UndoMenu.IsEnabled || !SelectedIds().SequenceEqual(selected) ||
                ForgeSceneSprite2D.ReadAssetPath(Entity(plain.Id)) != target ||
                ForgeSceneSprite2D.ReadAssetPath(Entity(crop.Id)) != target ||
                SceneSpriteRegion.Read(Entity(crop.Id)) != SceneSpriteRegion.Read(crop) ||
                SceneBox2D.Read(Entity(plain.Id)) != SceneBox2D.Read(plain) ||
                SceneSpritePresentation.Read(Entity(plain.Id)) != appearance ||
                !ReferenceEquals(Entity(unrelated.Id), baseline.Entities.Single(e => e.Id == unrelated.Id)))
                throw new Exception("Sprite assign did not preserve existing atlas, physics, appearance and unrelated objects.");
            NoWrites();
            dialog = await Open(view, browser);
            if (Find<Button>(dialog, "ResourceAssignApply").IsEnabled || !Report(dialog).Contains(EditorLocalization.Get("ResourceAssignUnchanged")))
                throw new Exception("Sprite assignment no-op was not shown.");
            await Finish(dialog, "ResourceAssignCancel");
            MoveHistory(false); Unchanged(); NoWrites();
            MoveHistory(true); if (!ReferenceEquals(spriteAfter, _currentScene)) throw new Exception("Sprite assignment redo changed its snapshot.");
            MoveHistory(false);

            CloseFloatingResourceBrowser();
            EditorLocalization.Apply("en");
            SetResourceTab(true, focus: false);
            var dock = _resourceDock ?? throw new Exception("Resource dock did not open.");
            RefreshHierarchy(selectionIds: [plain.Id, animated.Id]);
            selected = SelectedIds();
            await Select(dock, ProjectResourceCatalog.MaterialKey(chosen.Id));
            dialog = await Open(dock, this);
            if (!Find<Button>(dialog, "ResourceAssignApply").IsEnabled || !Report(dialog).Contains(chosen.Id.ToString("D")) ||
                Report(dialog).Contains(first.Id.ToString("D")))
                throw new Exception("Duplicate material names did not resolve the selected identity.");
            await Task.Delay(100); CaptureTestWindow(dialog, "resource-assign-material-review-en");
            File.AppendAllText(project.ProjectFilePath, "\n");
            await Finish(dialog, "ResourceAssignApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("ResourceAssignChanged")) != true)
                throw new Exception("Stale material manifest did not block assignment.");
            Unchanged(); File.WriteAllBytes(project.ProjectFilePath, manifestBytes); NoWrites();

            dialog = await Open(dock, this);
            await Finish(dialog, "ResourceAssignApply");
            var materialAfter = _currentScene!;
            var styled = SceneSpritePresentation.Read(Entity(plain.Id))!.Value;
            if (!HasChanges || !UndoMenu.IsEnabled || !SelectedIds().SequenceEqual(selected) ||
                SceneMaterials.Read(Entity(plain.Id)) != chosen.Id || SceneMaterials.Read(Entity(animated.Id)) != chosen.Id ||
                styled.TintRgb != 0x2299CC || styled.OpacityPercent != chosen.Opacity || styled.BlendMode != chosen.Blend ||
                styled.RenderLayer != appearance.RenderLayer || styled.MirrorFlags != appearance.MirrorFlags ||
                styled.ParallaxXPercent != appearance.ParallaxXPercent ||
                SceneBox2D.Read(Entity(plain.Id)) != SceneBox2D.Read(plain) ||
                !Entity(animated.Id).Components.Where(c => c.TypeId != SceneMaterials.TypeId && c.TypeId != SceneSpritePresentation.TypeId)
                    .SequenceEqual(baseline.Entities.Single(e => e.Id == animated.Id).Components.Where(c => c.TypeId != SceneMaterials.TypeId && c.TypeId != SceneSpritePresentation.TypeId)) ||
                !ReferenceEquals(Entity(unrelated.Id), baseline.Entities.Single(e => e.Id == unrelated.Id)))
                throw new Exception("Material assignment changed physics/animation or unrelated presentation.");
            NoWrites();
            dialog = await Open(dock, this);
            if (Find<Button>(dialog, "ResourceAssignApply").IsEnabled || !Report(dialog).Contains(EditorLocalization.Get("ResourceAssignUnchanged")))
                throw new Exception("Material assignment no-op was not shown.");
            await Finish(dialog, "ResourceAssignCancel");
            MoveHistory(false); Unchanged(); MoveHistory(true);
            if (!ReferenceEquals(materialAfter, _currentScene)) throw new Exception("Material assignment redo changed its snapshot.");
            MoveHistory(false);
        }
        finally
        {
            CloseFloatingResourceBrowser();
            if (_resourceDock is not null) SetResourceTab(false);
            EditorLocalization.Apply("ru");
        }
    }


    /// <summary>Actual resource catalog basket, reviewed world grid, stale-file refusal and one atomic group creation.</summary>
    private async Task VerifySpriteBatchLayoutAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Batch sprite layout");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first = "Assets/Sprites/alpha.png", second = "Assets/Sprites/alpha.jpg", third = "Assets/Sprites/wide.png";
        void Image(string path, int width, int height, SKColor color)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(path.EndsWith(".jpg", StringComparison.Ordinal) ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(first, 16, 16, SKColors.Blue);
        Image(second, 8, 24, SKColors.Green);
        Image(third, 32, 16, SKColors.Red);
        var existing = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "alpha" },
            new ForgeTransform2D(0, 0, 0, 1, 1));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [existing] });
        await ShowProjectAsync(project);
        var before = _currentScene!;
        _fixedObjects.Add(existing.Id); RefreshHierarchy(existing.Id);
        _cameraZoom = 1.5; _cameraOffset = new Point(-150, 75);
        RenderScene();
        var originalSelection = SelectedIds();
        byte[] sceneBytes = File.ReadAllBytes(before.SceneFilePath), manifest = File.ReadAllBytes(project.ProjectFilePath);
        var files = new[] { first, second, third }.ToDictionary(path => path, path => File.ReadAllBytes(Path.Combine(directory, path)));
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || HasChanges || UndoMenu.IsEnabled ||
                !SelectedIds().SequenceEqual(originalSelection) || !_fixedObjects.Contains(existing.Id))
                throw new Exception("Unconfirmed batch creation changed the scene, selection or history.");
        }
        void NoWrites()
        {
            if (!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest) ||
                files.Any(pair => !File.ReadAllBytes(Path.Combine(directory, pair.Key)).SequenceEqual(pair.Value)))
                throw new Exception("Batch object creation wrote a file.");
        }
        try
        {
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            var browser = _floatingResourceBrowser ?? throw new Exception("Batch resource browser did not open.");
            var list = Find<ListBox>(browser, "ResourceResults");
            await Until(() => list.Items.OfType<ProjectResourceEntry>().Any(row => row.RelativePath == first), "Batch source missing.");
            list.SelectedItem = list.Items.OfType<ProjectResourceEntry>().Single(row => row.RelativePath == first);
            async Task<SpriteBatchLayoutWindow> Open()
            {
                Click(Find<Button>(browser, "ResourceBatchCreate"));
                await Until(() => browser.OwnedWindows.OfType<SpriteBatchLayoutWindow>().Any(w => w.IsVisible), "Batch creator did not open.");
                var dialog = browser.OwnedWindows.OfType<SpriteBatchLayoutWindow>().Single(w => w.IsVisible);
                var basket = Find<ListBox>(dialog, "BatchSpriteBasket");
                if (!basket.Items.OfType<ProjectResourceEntry>().Select(row => row.RelativePath).SequenceEqual([first]) ||
                    Find<TextBox>(dialog, "BatchSpriteX").Text != "100" || Find<TextBox>(dialog, "BatchSpriteY").Text != "-50")
                    throw new Exception("Batch preselection or camera-centered world origin was wrong.");
                var search = Find<TextBox>(dialog, "BatchSpriteSearch");
                var available = Find<ListBox>(dialog, "BatchSpriteAvailable");
                search.Text = "alpha";
                await Until(() => available.Items.OfType<ProjectResourceEntry>().Select(row => row.RelativePath).SequenceEqual([second]), "Batch alpha search failed.");
                foreach (var row in available.Items.OfType<ProjectResourceEntry>()) available.SelectedItems!.Add(row);
                Click(Find<Button>(dialog, "BatchSpriteAdd"));
                search.Text = "wide";
                await Until(() => available.Items.OfType<ProjectResourceEntry>().Select(row => row.RelativePath).SequenceEqual([third]), "Batch wide search failed.");
                available.SelectedItem = available.Items.OfType<ProjectResourceEntry>().Single();
                Click(Find<Button>(dialog, "BatchSpriteAdd"));
                if (!basket.Items.OfType<ProjectResourceEntry>().Select(row => row.RelativePath).SequenceEqual([first, second, third]))
                    throw new Exception("Basket lost a filtered entry or duplicated a resource.");
                Find<TextBox>(dialog, "BatchSpriteColumns").Text = "2";
                Find<TextBox>(dialog, "BatchSpriteGap").Text = "20";
                return dialog;
            }
            async Task Review(SpriteBatchLayoutWindow dialog, bool enabled, string expected)
            {
                var review = Find<Button>(dialog, "BatchSpriteReview");
                await Until(() => review.IsEnabled, "Grid review not enabled.");
                Click(review);
                await Until(() => review.IsEnabled && Find<Button>(dialog, "BatchSpriteApply").IsEnabled == enabled &&
                    (enabled
                        ? Find<ListBox>(dialog, "BatchSpriteRows").Items.OfType<SpriteBatchRow>().Any(row => row.Asset.Entry.RelativePath == expected)
                        : Find<SelectableTextBlock>(dialog, "BatchSpriteReport").Text!.Contains(expected)), "Grid review did not show expected result.");
            }
            async Task Finish(SpriteBatchLayoutWindow dialog, string button)
            {
                Click(Find<Button>(dialog, button));
                await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Batch creator did not close.");
            }

            var dialog = await Open();
            Find<TextBox>(dialog, "BatchSpriteX").Text = "10000";
            await Review(dialog, false, EditorLocalization.Get("BatchSpriteBounds"));
            Find<TextBox>(dialog, "BatchSpriteX").Text = "100";
            await Review(dialog, true, third);
            var reviewed = Find<ListBox>(dialog, "BatchSpriteRows").Items.OfType<SpriteBatchRow>().ToArray();
            if (!reviewed.Select(row => row.Name).SequenceEqual(["alpha (2)", "alpha (3)", "wide"]) ||
                !reviewed.Select(row => row.Asset.Entry.RelativePath).SequenceEqual([first, second, third]) ||
                !reviewed.Select(row => row.Transform).SequenceEqual([
                    new ForgeTransform2D(26, -124, 0, 1, 1), new ForgeTransform2D(174, -124, 0, 1, 1), new ForgeTransform2D(26, 24, 0, 1, 1)]))
                throw new Exception("Reviewed names or exact grid positions are wrong.");
            await Task.Delay(100); CaptureTestWindow(dialog, "resource-batch-grid-review");
            // Direct click after raw input change must not publish the prior reviewed layout.
            Find<TextBox>(dialog, "BatchSpriteGap").Text = "25";
            Click(Find<Button>(dialog, "BatchSpriteApply"));
            if (!dialog.IsVisible) throw new Exception("Changed grid input confirmed the stale review.");
            await Finish(dialog, "BatchSpriteCancel"); Unchanged(); NoWrites();

            dialog = await Open(); await Review(dialog, true, third);
            Image(third, 32, 16, SKColors.Yellow);
            await Finish(dialog, "BatchSpriteApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("BatchSpriteChanged")) != true)
                throw new Exception("Changed sprite was not reported.");
            Unchanged(); File.WriteAllBytes(Path.Combine(directory, third), files[third]); NoWrites();

            dialog = await Open(); await Review(dialog, true, third);
            await Finish(dialog, "BatchSpriteApply");
            var after = _currentScene!;
            var added = after.Entities.Skip(before.Entities.Length).ToArray();
            if (added.Length != 3 || !ReferenceEquals(after.Entities[0], before.Entities[0]) ||
                after.Entities.Select(e => e.Id).Distinct().Count() != 4 ||
                !added.Select(ForgeSceneSprite2D.ReadAssetPath).SequenceEqual([first, second, third]) ||
                !added.Select(e => e.Name).SequenceEqual(["alpha (2)", "alpha (3)", "wide"]) ||
                !added.Select(e => ForgeSceneTransform2D.Read(e)).SequenceEqual([
                    new ForgeTransform2D(26, -124, 0, 1, 1), new ForgeTransform2D(174, -124, 0, 1, 1), new ForgeTransform2D(26, 24, 0, 1, 1)]) ||
                added.Any(e => e.ParentId is not null || SceneBox2D.Read(e) is not null || e.Components.Length != 2) ||
                !SelectedIds().ToHashSet().SetEquals(added.Select(e => e.Id)) || !HasChanges || !UndoMenu.IsEnabled ||
                !_fixedObjects.Contains(existing.Id))
                throw new Exception("Batch creation did not produce the exact reviewed independent roots in one edit.");
            NoWrites();
            MoveHistory(false); Unchanged(); NoWrites();
            MoveHistory(true);
            if (!ReferenceEquals(after, _currentScene)) throw new Exception("Batch redo did not restore exact UUIDs and positions.");
            MoveHistory(false);
        }
        finally { CloseFloatingResourceBrowser(); EditorLocalization.Apply("ru"); }
    }

}
