using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the real sticky inspector controls at minimum dock width; runtime, lock and editor visibility are distinct.</summary>
    private async Task VerifyInspectorHeaderAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var project = await _projectService.CreateAsync(root.FullName, "Inspector header");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var a = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Object A" },
            new ForgeTransform2D(-70, 20, 0, 1, 1));
        var b = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Object B", Enabled = false },
            new ForgeTransform2D(80, 20, 0, 1, 1));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [a, b] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        var savedLayout = CapturePanels();
        var manifest = File.ReadAllBytes(project.ProjectFilePath);
        var saved = File.ReadAllBytes(baseline.SceneFilePath);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(entity => entity.Id == id);
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Sticky inspector presentation changed authored data or history.");
        }

        try
        {
            ApplyPanelProfile(savedLayout with { Right = 255, Inspector = true });
            RefreshHierarchy(a.Id);
            await Task.Delay(60);
            if (!InspectorHeaderActions.IsVisible || InspectorHeaderName.Text != a.Name ||
                !InspectorHeaderEnabled.IsEnabled || InspectorHeaderEnabled.IsChecked != true ||
                ObjectEnabledInput.IsChecked != true || !InspectorHeaderVisibility.IsEnabled || !InspectorHeaderLock.IsEnabled ||
                InspectorHeaderActions.Bounds.Width <= 0 || InspectorHeaderEnabled.Bounds.Width <= 0 ||
                InspectorHeaderVisibility.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1 ||
                InspectorHeaderLock.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1)
                throw new Exception("Inspector header selection controls or responsive dock layout.");
            // The sticky label identifies the current object, not a partially typed unpublished rename.
            SelectedObjectNameInput.Text = "Unapplied name";
            if (InspectorHeaderName.Text != a.Name) throw new Exception("Header showed unpublished name.");
            SelectedObjectNameInput.Text = a.Name;
            Click(ObjectEnabledInput); Unchanged(); // no-op direct click must not manufacture history

            Click(InspectorHeaderVisibility);
            if (!_hiddenObjects.Contains(a.Id) || !Entity(a.Id).Enabled ||
                !Equals(InspectorHeaderVisibility.Content, EditorLocalization.Get("RevealObjects")))
                throw new Exception("Inspector visibility confused runtime activity.");
            Click(InspectorHeaderLock);
            if (!_fixedObjects.Contains(a.Id) || InspectorHeaderEnabled.IsEnabled || ObjectEnabledInput.IsEnabled ||
                !Equals(InspectorHeaderLock.Content, EditorLocalization.Get("UnlockObjects")))
                throw new Exception("Inspector activity remained editable on locked object.");
            // A disabled control can be invoked programmatically; both old and new paths must restore the actual state.
            ObjectEnabledInput.IsChecked = false; Click(ObjectEnabledInput);
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (ObjectEnabledInput.IsChecked != true || InspectorHeaderEnabled.IsChecked != true ||
                !Entity(a.Id).Enabled) throw new Exception("Locked inspector activity bypassed or displayed stale state.");
            Unchanged();
            await Task.Delay(100); CaptureTestWindow(this, "inspector-selection-header");
            Click(InspectorHeaderLock); Click(InspectorHeaderVisibility);
            if (_fixedObjects.Contains(a.Id) || _hiddenObjects.Contains(a.Id) || !InspectorHeaderEnabled.IsEnabled ||
                !ObjectEnabledInput.IsEnabled) throw new Exception("Inspector view toggles failed to restore.");
            Unchanged();

            // Authored activity changes exactly once and both entry points follow undo/redo.
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (Entity(a.Id).Enabled || InspectorHeaderEnabled.IsChecked != false || ObjectEnabledInput.IsChecked != false ||
                !UndoMenu.IsEnabled || RedoMenu.IsEnabled || !ReferenceEquals(Entity(b.Id), baseline.Entities[1]))
                throw new Exception("Sticky activity did not affect only the selected object.");
            var disabled = _currentScene!;
            Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(disabled, _currentScene)) throw new Exception("Repeated sticky activity recorded a no-op.");
            MoveHistory(false); Unchanged();
            if (InspectorHeaderEnabled.IsChecked != true || ObjectEnabledInput.IsChecked != true)
                throw new Exception("Activity controls not synchronized after Undo.");
            MoveHistory(true);
            if (!ReferenceEquals(disabled, _currentScene) || InspectorHeaderEnabled.IsChecked != false ||
                ObjectEnabledInput.IsChecked != false) throw new Exception("Activity controls not synchronized after Redo.");
            ObjectEnabledInput.IsChecked = true; Click(ObjectEnabledInput);
            if (!Entity(a.Id).Enabled || InspectorHeaderEnabled.IsChecked != true)
                throw new Exception("Original activity control failed to synchronize.");

            RefreshHierarchy(selectionIds: [a.Id, b.Id]);
            if (InspectorHeaderActions.IsVisible || InspectorHeaderName.Text != EditorLocalization.Format("InspectorHeaderGroupCount", 2))
                throw new Exception("Group selection header incorrect.");
            var groupBefore = _currentScene;
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(groupBefore, _currentScene)) throw new Exception("Hidden single-object header edited group.");
            RefreshHierarchy();
            if (InspectorHeaderActions.IsVisible || !string.IsNullOrEmpty(InspectorHeaderName.Text))
                throw new Exception("Empty selection exposed stale header state.");
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Inspector activity wrote files before explicit save.");
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}
