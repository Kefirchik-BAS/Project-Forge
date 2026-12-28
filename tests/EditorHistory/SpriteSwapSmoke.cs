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
    }
}
