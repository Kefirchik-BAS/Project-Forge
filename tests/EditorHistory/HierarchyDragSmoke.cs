using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Drive real tree handles with captured pointer events; only an explicit valid drop authors parent changes.</summary>
    private async Task VerifyHierarchyDragAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy drag");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Make(string name, double x) => ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = name }, new ForgeTransform2D(x, x / 2, 15, 1, 2));
        var parent = Make("Parent", 10);
        var child = Make("Child", 20) with { ParentId = parent.Id };
        var other = Make("Other", 30);
        var locked = Make("Locked", 40);
        var target = Make("Target", 50);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [parent, child, other, locked, target] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        var initialTree = HierarchyTreeToggle.IsChecked;
        byte[] manifest = File.ReadAllBytes(project.ProjectFilePath), saved = File.ReadAllBytes(baseline.SceneFilePath);
        var group = new[] { parent.Id, child.Id, other.Id };
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Unconfirmed hierarchy drag changed scene/history/files.");
        }
        async Task Layout()
        {
            for (int i = 0; i < 250; i++)
            {
                // A virtualized ListBox can retain nonzero old row Bounds until the next hit-test layout.
                // Wait for actual visible target containers, not just the previous visual tree's sizes.
                await Task.Delay(20);
                var rows = SceneHierarchyList.GetVisualDescendants().OfType<Grid>()
                    .Where(row => row.Name == "HierarchyDragRow" && row.Bounds.Width > 0).ToArray();
                if (rows.Length == 5 && rows.All(row =>
                    row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), SceneHierarchyList) is Point point &&
                    SceneHierarchyList.InputHitTest(point) is Visual hit &&
                    hit.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault()?.Content is ForgeSceneEntity entity &&
                    Equals(row.Tag, entity.Id))) return;
            }
            throw new Exception("Hierarchy drag rows did not become hittable after layout.");
        }
        TextBlock Handle(Guid id) => SceneHierarchyList.GetVisualDescendants().OfType<TextBlock>()
            .Single(item => item.Name == "HierarchyDragHandle" && item.Tag is Guid tag && tag == id);
        Grid Row(Guid id) => SceneHierarchyList.GetVisualDescendants().OfType<Grid>()
            .Single(item => item.Name == "HierarchyDragRow" && item.Tag is Guid tag && tag == id);
        Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), this)
            ?? throw new Exception("Hierarchy drag target has no window position.");
        Pointer Press(TextBlock handle, uint id)
        {
            var pointer = new Pointer(unchecked((int)id), PointerType.Mouse, true);
            handle.RaiseEvent(new PointerPressedEventArgs(handle, pointer, this, Center(handle), 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            return pointer;
        }
        void Move(TextBlock handle, Pointer pointer, Point position) => handle.RaiseEvent(new PointerEventArgs(
            InputElement.PointerMovedEvent, handle, pointer, this, position, 2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
        void Release(TextBlock handle, Pointer pointer, Point position) => handle.RaiseEvent(new PointerReleasedEventArgs(
            handle, pointer, this, position, 3,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));

        try
        {
            HierarchyTreeToggle.IsChecked = true;
            RefreshHierarchy(selectionIds: group);
            await Layout();
            var handle = Handle(parent.Id);
            var p = Press(handle, 301);
            Release(handle, p, Center(handle));
            if (_hierarchyDrag is not null || !SelectedIds().ToHashSet().SetEquals(group)) throw new Exception("Handle click altered selection.");
            Unchanged();

            // Descendant/self and locked targets must never become valid drop destinations.
            p = Press(handle, 302); Move(handle, p, Center(Row(child.Id)));
            if (_hierarchyDrag is not { Dragging: true, Highlight: null }) throw new Exception("Cycle preview offered.");
            Release(handle, p, Center(Row(child.Id))); Unchanged();
            _fixedObjects.Add(locked.Id);
            p = Press(handle, 303); Move(handle, p, Center(Row(locked.Id)));
            if (_hierarchyDrag is not { Dragging: true, Highlight: null }) throw new Exception("Locked destination offered.");
            Release(handle, p, Center(Row(locked.Id))); Unchanged();
            _fixedObjects.Remove(locked.Id);

            // A locked descendant is protected even if it is not part of the selected roots.
            RefreshHierarchy(selectionIds: [parent.Id, other.Id]); await Layout();
            handle = Handle(parent.Id); _fixedObjects.Add(child.Id);
            p = Press(handle, 304);
            if (_hierarchyDrag is not null) throw new Exception("Locked descendant drag allowed.");
            Release(handle, p, Center(handle)); _fixedObjects.Remove(child.Id); Unchanged();
            RefreshHierarchy(selectionIds: group); await Layout(); handle = Handle(parent.Id);

            // Escape/capture loss and an outside drop clear the preview without authoring.
            p = Press(handle, 305); Move(handle, p, Center(Row(target.Id)));
            if (_hierarchyDrag?.Highlight != Row(target.Id)) throw new Exception("Valid target not highlighted.");
            if (!SelectedIds().ToHashSet().SetEquals(group)) throw new Exception("Preview altered selection.");
            Unchanged();
            SceneHierarchyList.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            if (_hierarchyDrag is not null || Row(target.Id).Background is not null) throw new Exception("Escape retained drag preview.");
            Unchanged();
            p = Press(handle, 306); Move(handle, p, Center(Row(target.Id))); p.Capture(null);
            if (_hierarchyDrag is not null || Row(target.Id).Background is not null) throw new Exception("Capture loss retained drag preview.");
            Unchanged();
            p = Press(handle, 307); Move(handle, p, Center(Row(target.Id))); Release(handle, p, new Point(-10, -10)); Unchanged();

            // Confirmed drop changes only selected top roots; nested child, other record fields, layer order stay exact.
            p = Press(handle, 308); Move(handle, p, Center(Row(target.Id)));
            if (_hierarchyDrag?.Highlight != Row(target.Id)) throw new Exception("Drop target preview unavailable.");
            await Task.Delay(100); CaptureTestWindow(this, "hierarchy-drag-preview");
            Release(handle, p, Center(Row(target.Id)));
            var grouped = _currentScene!;
            if (_hierarchyDrag is not null || ReferenceEquals(grouped, baseline) || !UndoMenu.IsEnabled || RedoMenu.IsEnabled ||
                !grouped.Entities.Select(e => e.Id).SequenceEqual(baseline.Entities.Select(e => e.Id)) ||
                !SelectedIds().ToHashSet().SetEquals(group))
                throw new Exception("Hierarchy drop failed or changed layer order/selection.");
            foreach (var old in baseline.Entities)
            {
                var expected = old.Id == parent.Id || old.Id == other.Id ? old with { ParentId = target.Id } : old;
                if (grouped.Entities.Single(e => e.Id == old.Id) != expected)
                    throw new Exception("Hierarchy drop altered existing UUID, pose, component or nested link.");
            }
            MoveHistory(false); Unchanged();
            MoveHistory(true);
            if (!ReferenceEquals(grouped, _currentScene) || !SelectedIds().ToHashSet().SetEquals(group))
                throw new Exception("Hierarchy drop did not redo exact authored links.");
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved)) throw new Exception("Hierarchy drag wrote before save.");
        }
        finally { CancelHierarchyDrag(); HierarchyTreeToggle.IsChecked = initialTree; }
    }
}
