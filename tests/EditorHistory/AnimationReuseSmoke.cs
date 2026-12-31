using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Import a complete independently identified animation library from another saved scene through the inspector.</summary>
    private async Task VerifyAnimationReuseAsync(DirectoryInfo root)
    {
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Animation reuse");
        var main = await _projectService.LoadMainSceneAsync(project);
        var sourceScene = await _projectService.CreateSceneAsync(project, "Source animations");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sheet = "Assets/Sprites/reuse-atlas.png";
        string imagePath = Path.Combine(directory, sheet);
        void Image(SKColor color)
        {
            using var bitmap = new SKBitmap(32,16); bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(imagePath, data.ToArray());
        }
        Image(SKColors.Blue); byte[] originalImage = File.ReadAllBytes(imagePath);
        var idle = Guid.NewGuid(); var run = Guid.NewGuid(); var finish = Guid.NewGuid();
        var marker = new AnimationFrameMarker(Guid.NewGuid(), "step");
        var original = new SceneAnimationLibrary(idle,
        [
            new(idle, "Idle", new([sheet], 8, true)),
            new(run, "Run", new([sheet,sheet], 18, true, Regions:[new TileSourceRect(0,0,16,16),new TileSourceRect(16,0,16,16)],
                Holds:[2,4], Markers:[marker,null])),
            new(finish, "Finish", new([sheet], 10, false, Reverse:true), idle)
        ], run);
        var source = original.Write(ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor" }, sheet));
        var otherClipId = Guid.NewGuid();
        var other = new SceneAnimationLibrary(otherClipId, [new(otherClipId, "Other", new([sheet], 1, true))])
            .Write(ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor" }, sheet));
        var target = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Target" },
            new ForgeTransform2D(45, 50, 25, 2, 1)), sheet);
        var unrelated = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Other target" }, sheet);
        await _projectService.SaveSceneAsync(project, sourceScene with { Entities = [source, other] });
        await _projectService.SaveSceneAsync(project, main with { Entities = [target, unrelated] });
        await ShowProjectAsync(project);
        RefreshHierarchy(target.Id);
        var baseline = _currentScene!;
        string sourcePath = sourceScene.SceneFilePath;
        byte[] sourceBytes = File.ReadAllBytes(sourcePath), targetBytes = File.ReadAllBytes(baseline.SceneFilePath);
        SceneAnimationLibrary? Library() => SceneAnimationLibrary.Read(_currentScene!.Entities.Single(e => e.Id == target.Id));
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges || Library() is not null ||
                !File.ReadAllBytes(sourcePath).SequenceEqual(sourceBytes) || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(targetBytes))
                throw new Exception("Animation import changed the source/target without approval.");
        }
        async Task<AnimationReuseWindow> Open()
        {
            var section=this.GetLogicalDescendants().OfType<Expander>().Single(e => e.Tag as string == "HeadingAnimation");
            section.IsExpanded = true;
            RefreshParameterMenu(_currentScene!.Entities.Single(e=>e.Id==target.Id));
            await Until(() => section.GetLogicalParent() is Border { IsVisible:true } &&
                AnimationReuseButton.IsEnabled && AnimationReuseButton.IsEffectivelyVisible,
                "Animation import action unavailable (parent card, enabled state, or actual visibility).");
            Click(AnimationReuseButton);
            await Until(() => OwnedWindows.OfType<AnimationReuseWindow>().Any(w => w.IsVisible), "Animation import dialog unavailable.");
            var dialog = OwnedWindows.OfType<AnimationReuseWindow>().Single(w => w.IsVisible);
            var scenes = Find<ListBox>(dialog,"AnimationReuseScenes");
            scenes.SelectedItem = scenes.Items.OfType<AnimationReuseScene>().Single(s => s.Id == sourceScene.SceneId);
            var objects = Find<ListBox>(dialog,"AnimationReuseObjects");
            await Until(() => objects.Items.OfType<AnimationReuseSource>().Any(e => e.Id == source.Id) &&
                objects.Items.OfType<AnimationReuseSource>().Any(e => e.Id == other.Id), "Saved source objects unavailable.");
            objects.SelectedItem = objects.Items.OfType<AnimationReuseSource>().Single(e => e.Id == source.Id);
            return dialog;
        }
        async Task Review(AnimationReuseWindow dialog)
        {
            var review = Find<Button>(dialog, "AnimationReuseReview");
            await Until(() => review.IsEnabled, "Animation review unavailable.");
            Click(review);
            await Until(() => Find<Button>(dialog, "AnimationReuseApply").IsEnabled &&
                Find<ListBox>(dialog,"AnimationReuseDetails").Items.OfType<string>().Any(row => row.Contains("Finish") && row.Contains("→ Idle")),
                "Reviewed set unavailable.");
        }
        async Task Finish(AnimationReuseWindow dialog, string button)
        {
            Click(Find<Button>(dialog,button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Animation reuse did not finish.");
        }
        _fixedObjects.Add(target.Id); RefreshHierarchy(target.Id);
        if (AnimationReuseButton.IsEnabled) throw new Exception("Animation reuse ignored lock.");
        _fixedObjects.Remove(target.Id); RefreshHierarchy(target.Id);
        var window = await Open(); await Review(window);
        var sourceList = Find<ListBox>(window,"AnimationReuseObjects");
        sourceList.SelectedItem = sourceList.Items.OfType<AnimationReuseSource>().Single(e => e.Id == other.Id);
        Click(Find<Button>(window,"AnimationReuseApply"));
        if (!window.IsVisible) throw new Exception("Wrong same-name source accepted.");
        await Finish(window,"AnimationReuseCancel"); Unchanged();

        window = await Open(); await Review(window);
        File.AppendAllText(sourcePath, "\n");
        await Finish(window,"AnimationReuseApply");
        File.WriteAllBytes(sourcePath,sourceBytes); Unchanged();
        window = await Open(); await Review(window);
        Image(SKColors.Green);
        await Finish(window,"AnimationReuseApply");
        File.WriteAllBytes(imagePath,originalImage); Unchanged();

        window = await Open(); await Review(window);
        var clips=Find<ComboBox>(window,"StudioAnimationReuseClip");
        clips.SelectedItem=clips.Items.OfType<NamedSpriteClip>().Single(c=>c.Name=="Run");
        Click(Find<Button>(window,"StudioAnimationReusePreview"));
        await Until(()=>window.OwnedWindows.OfType<AnimationPreviewWindow>().Any(w=>w.IsVisible),"Reviewed reuse preview missing.");
        var preview=window.OwnedWindows.OfType<AnimationPreviewWindow>().Single(w=>w.IsVisible);
        await Until(()=>Find<Image>(preview,"AnimationPreviewImage").Source is not null,"Reviewed reuse image missing.");
        preview.Close();
        await Until(()=>!preview.IsVisible,"Reuse preview did not close.");
        Unchanged();
        await Task.Delay(100); CaptureTestWindow(window,"animation-reuse-reviewed");
        await Finish(window,"AnimationReuseApply");
        var after = _currentScene!;
        var library = Library()!;
        var copiedIdle = library.Clips.Single(c => c.Name == "Idle");
        var copiedRun = library.Clips.Single(c => c.Name == "Run");
        var copiedFinish = library.Clips.Single(c => c.Name == "Finish");
        if (library.Clips.Length != 3 || library.DefaultId != copiedIdle.Id || library.MovingId != copiedRun.Id ||
            copiedFinish.NextId != copiedIdle.Id || library.Clips.Any(c => original.Clips.Any(o => o.Id == c.Id)) ||
            copiedRun.Clip.MarkerAt(0) is not { } newMarker || newMarker.Id == marker.Id || newMarker.Name != marker.Name ||
            !copiedRun.Clip.VisualFrames.SequenceEqual(original.Find(run)!.Clip.VisualFrames) ||
            !copiedRun.Clip.HoldValues().SequenceEqual(new[]{2,4}) ||
            !copiedFinish.Clip.Reverse || copiedFinish.Clip.Loop ||
            AnimationReuseButton.IsEnabled || !HasChanges || !UndoMenu.IsEnabled ||
            !ReferenceEquals(after.Entities.Single(e => e.Id == unrelated.Id),baseline.Entities.Single(e => e.Id == unrelated.Id)) ||
            !File.ReadAllBytes(sourcePath).SequenceEqual(sourceBytes) || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(targetBytes) ||
            !File.ReadAllBytes(imagePath).SequenceEqual(originalImage))
            throw new Exception("Animation reuse lost identities/transitions/timing or modified unrelated data.");
        var actual = after.Entities.Single(e => e.Id == target.Id);
        var beforeEntity = baseline.Entities.Single(e => e.Id == target.Id);
        if (!actual.Components.Where(c => c.TypeId != SceneSpriteAnimation.TypeId).SequenceEqual(beforeEntity.Components))
            throw new Exception("Animation reuse changed target nonanimation component data.");
        MoveHistory(false); Unchanged(); MoveHistory(true);
        if (!ReferenceEquals(after,_currentScene) || !await SaveCurrentAsync()) throw new Exception("Animation reuse redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if (Library()!.DefaultId != copiedIdle.Id || Library()!.MovingId != copiedRun.Id ||
            Library()!.Find(copiedFinish.Id)!.NextId != copiedIdle.Id || Library()!.Find(copiedRun.Id)!.Clip.MarkerAt(0)?.Id != newMarker.Id ||
            !File.ReadAllBytes(sourcePath).SequenceEqual(sourceBytes))
            throw new Exception("Animation reuse identity/links did not round-trip.");
    }
}
