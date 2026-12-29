using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the ordinary group inspector, source/clip review, protected targets, stale assets and exact history.</summary>
    private async Task VerifyGroupAnimationCopyAsync(DirectoryInfo root)
    {
        await VerifyGroupAnimationSetCopyAsync(root);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        var project = await _projectService.CreateAsync(root.FullName, "Group animation copy");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string frame = "Assets/Sprites/group-clip.png", second = "Assets/Sprites/group-clip-2.png";
        void Image(string path, SKColor color)
        {
            using var bitmap = new SKBitmap(32, 16); bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(frame, SKColors.Blue); Image(second, SKColors.Green);
        byte[] frameBytes = File.ReadAllBytes(Path.Combine(directory, frame));
        byte[] secondBytes = File.ReadAllBytes(Path.Combine(directory, second));
        ForgeSceneEntity Sprite(string name) => ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name }, frame);
        var pulse = new NamedSpriteClip(Guid.NewGuid(), "Pulse", new SceneSpriteAnimation([frame, second], 17, false,
            MotionOnly: true, PingPong: true, Reverse: true,
            Regions: [new TileSourceRect(4, 2, 8, 8), null], Holds: [2,3],
            Markers: [new AnimationFrameMarker(Guid.NewGuid(), "Flash"), null]));
        var idle = new NamedSpriteClip(Guid.NewGuid(), "Idle", new SceneSpriteAnimation([second], 8, true));
        pulse = pulse with { NextId = idle.Id };
        var source = new SceneAnimationLibrary(idle.Id, [pulse, idle], pulse.Id).Write(Sprite("Source"));
        var empty = Sprite("Empty");
        var oldDefault = new NamedSpriteClip(Guid.NewGuid(), "Pulse", new SceneSpriteAnimation([second], 10, true,
            Markers: [new AnimationFrameMarker(Guid.NewGuid(), "Existing")]));
        var oldMoving = new NamedSpriteClip(Guid.NewGuid(), "Walk", new SceneSpriteAnimation([frame], 9, true), oldDefault.Id);
        var existing = new SceneAnimationLibrary(oldDefault.Id, [oldDefault, oldMoving], oldMoving.Id).Write(Sprite("Existing"));
        var plain = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Not sprite" };
        var hidden = Sprite("Hidden"); var locked = Sprite("Locked"); var unrelated = Sprite("Unrelated");
        var fullClips = Enumerable.Range(0, SceneAnimationLibrary.MaxClips).Select(i =>
            new NamedSpriteClip(Guid.NewGuid(), "Full " + i, new SceneSpriteAnimation([second], 12, true))).ToArray();
        var full = new SceneAnimationLibrary(fullClips[0].Id, fullClips).Write(Sprite("Full"));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [source, empty, existing, plain, hidden, locked, unrelated, full] });
        await ShowProjectAsync(project);
        var baseline = _currentScene!;
        _hiddenObjects.Add(hidden.Id); _fixedObjects.Add(locked.Id);
        byte[] sceneBytes = File.ReadAllBytes(baseline.SceneFilePath);
        byte[] projectBytes = File.ReadAllBytes(project.ProjectFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
                throw new Exception("Unconfirmed animation copy changed the scene, history or project files.");
        }
        async Task<GroupAnimationCopyWindow> Open()
        {
            Click(GroupAnimationButton);
            await Until(() => OwnedWindows.OfType<GroupAnimationCopyWindow>().Any(w => w.IsVisible), "Group animation dialog did not open.");
            return OwnedWindows.OfType<GroupAnimationCopyWindow>().Single(w => w.IsVisible);
        }
        async Task Review(GroupAnimationCopyWindow dialog, bool enabled, string expected)
        {
            var review = Find<Button>(dialog, "GroupAnimationReview");
            await Until(() => review.IsEnabled, "Animation review unavailable.");
            Click(review);
            await Until(() => review.IsEnabled && Find<Button>(dialog, "GroupAnimationApply").IsEnabled == enabled &&
                Find<SelectableTextBlock>(dialog, "GroupAnimationReport").Text!.Contains(expected), "Animation review did not show expected result.");
        }
        async Task Finish(GroupAnimationCopyWindow dialog, string button)
        {
            Click(Find<Button>(dialog, button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Animation copy dialog did not close.");
        }
        string Report(GroupAnimationCopyWindow dialog) => Find<SelectableTextBlock>(dialog, "GroupAnimationReport").Text!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        SceneAnimationLibrary Library(Guid id) => SceneAnimationLibrary.Read(Entity(id))!;
        try
        {
            RefreshHierarchy(selectionIds: [source.Id, locked.Id]);
            if (GroupAnimationButton.IsEnabled || GroupAnimationMenu.IsEnabled)
                throw new Exception("Animation transfer ignored locked selection.");
            RefreshHierarchy(selectionIds: [source.Id, hidden.Id, plain.Id, full.Id]);
            var dialog = await Open();
            await Review(dialog, false, EditorLocalization.Get("GroupAnimationProtected"));
            if (!Report(dialog).Contains(EditorLocalization.Get("GroupAnimationSprite")) ||
                !Report(dialog).Contains(EditorLocalization.Get("AnimationLibraryLimit")))
                throw new Exception("Animation transfer blockers not all reported.");
            await Finish(dialog, "GroupAnimationCancel"); Unchanged();

            RefreshHierarchy(selectionIds: [source.Id, empty.Id, existing.Id]);
            dialog = await Open();
            await Review(dialog, true, "Pulse (2)");
            if (!Report(dialog).Contains(empty.Id.ToString("D")) || !Report(dialog).Contains(existing.Id.ToString("D")) ||
                !Report(dialog).Contains(frame) || !Report(dialog).Contains(second) ||
                !Report(dialog).Contains(EditorLocalization.Get("GroupAnimationNewDefault")) ||
                !Report(dialog).Contains(EditorLocalization.Get("GroupAnimationAppend")))
                throw new Exception("Animation review missing exact targets, unique names or frame sources.");
            // A raw clip change must prevent the old reviewed choice from being confirmed.
            Find<ComboBox>(dialog, "GroupAnimationClip").SelectedIndex = 1;
            Click(Find<Button>(dialog, "GroupAnimationApply"));
            if (!dialog.IsVisible) throw new Exception("Stale source clip review accepted.");
            await Finish(dialog, "GroupAnimationCancel"); Unchanged();

            dialog = await Open();
            await Review(dialog, true, "Pulse (2)");
            await Task.Delay(150); CaptureTestWindow(dialog, "group-animation-copy-review");
            Image(frame, SKColors.Red);
            await Finish(dialog, "GroupAnimationApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("GroupAnimationChanged")) != true)
                throw new Exception("Changed animation frame bytes did not invalidate confirmation.");
            Unchanged(); File.WriteAllBytes(Path.Combine(directory, frame), frameBytes);

            dialog = await Open();
            await Review(dialog, true, "Pulse (2)");
            await Finish(dialog, "GroupAnimationApply");
            var changed = _currentScene!;
            var firstCopy = Library(empty.Id).Default;
            var secondCopy = Library(existing.Id).Clips.Single(c => c.Name == "Pulse (2)");
            var restoredExisting = Library(existing.Id);
            var expected = pulse.Clip;
            bool SamePayload(NamedSpriteClip copy) =>
                copy.Clip.FramesPerSecond == expected.FramesPerSecond && copy.Clip.Loop == expected.Loop &&
                copy.Clip.MotionOnly == expected.MotionOnly && copy.Clip.PingPong == expected.PingPong && copy.Clip.Reverse == expected.Reverse &&
                copy.Clip.VisualFrames.SequenceEqual(expected.VisualFrames) && copy.Clip.HoldValues().SequenceEqual(expected.HoldValues()) &&
                copy.Clip.MarkerAt(0)?.Name == expected.MarkerAt(0)?.Name && copy.Clip.MarkerAt(1) is null && copy.NextId is null;
            if (!SamePayload(firstCopy) || !SamePayload(secondCopy) ||
                new[] { firstCopy.Id, secondCopy.Id, pulse.Id }.Distinct().Count() != 3 ||
                new[] { firstCopy.Clip.MarkerAt(0)!.Id, secondCopy.Clip.MarkerAt(0)!.Id, pulse.Clip.MarkerAt(0)!.Id }.Distinct().Count() != 3 ||
                restoredExisting.DefaultId != oldDefault.Id || restoredExisting.MovingId != oldMoving.Id ||
                restoredExisting.Find(oldDefault.Id) is not { } existingDefault || !existingDefault.Clip.SameAuthoredClip(oldDefault.Clip) ||
                restoredExisting.Find(oldMoving.Id)?.NextId != oldDefault.Id ||
                !ReferenceEquals(Entity(source.Id), baseline.Entities.Single(e => e.Id == source.Id)) ||
                !ReferenceEquals(Entity(unrelated.Id), baseline.Entities.Single(e => e.Id == unrelated.Id)) ||
                !Entity(existing.Id).Components.Where(c => c.TypeId != SceneSpriteAnimation.TypeId)
                    .SequenceEqual(baseline.Entities.Single(e => e.Id == existing.Id).Components.Where(c => c.TypeId != SceneSpriteAnimation.TypeId)) ||
                !SelectedIds().ToHashSet().SetEquals([source.Id, empty.Id, existing.Id]) || !HasChanges || !UndoMenu.IsEnabled ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(sceneBytes))
                throw new Exception("Animation copy lost data, overwrote existing clips or changed unrelated state.");
            MoveHistory(false); Unchanged(); MoveHistory(true);
            if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Animation copy redo did not restore exact snapshot.");
            if (!await SaveCurrentAsync()) throw new Exception("Animation copy ordinary save failed.");
            var reopened = await _projectService.LoadMainSceneAsync(project);
            var persisted = SceneAnimationLibrary.Read(reopened.Entities.Single(e => e.Id == existing.Id))!.Find(secondCopy.Id);
            if (persisted is null || !persisted.Clip.SameAuthoredClip(secondCopy.Clip) || persisted.NextId is not null ||
                !File.ReadAllBytes(Path.Combine(directory, frame)).SequenceEqual(frameBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, second)).SequenceEqual(secondBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
                throw new Exception("Animation copy did not persist exact independent clip or wrote resources.");
        }
        finally
        {
            foreach (var dialog in OwnedWindows.OfType<GroupAnimationCopyWindow>().ToArray())
                if (dialog.IsVisible) dialog.Close();
        }
    }
}
