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
        var expectedIds = baseline.Entities.Select(e => e.Id).ToHashSet();
        Grid? HitRow(Point windowPoint)
        {
            if (this.TranslatePoint(windowPoint, SceneHierarchyList) is not Point point ||
                SceneHierarchyList.InputHitTest(point) is not Visual hit ||
                hit.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is not { Content: ForgeSceneEntity entity } item)
                return null;
            return item.GetVisualDescendants().OfType<Grid>()
                .FirstOrDefault(row => row.Name == "HierarchyDragRow" && Equals(row.Tag, entity.Id));
        }
        Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), this)
            ?? throw new Exception("Hierarchy drag target has no window position.");
        async Task<(TextBlock Handle, Point Destination)> Layout(Guid target)
        {
            // A completed click/capture or selection refresh can recycle native virtualized containers.
            // Reacquire both hit-tested rows before EVERY new gesture, never while pointer capture is active.
            if (HierarchyListScroll() is { } scroll && scroll.Offset.Y != 0) scroll.Offset = default;
            Grid[] previous = [];
            Point[] positions = [];
            int stable = 0;
            for (int i = 0; i < 250; i++)
            {
                await Task.Delay(20);
                var rows = SceneHierarchyList.GetVisualDescendants().OfType<Grid>()
                    .Where(row => row.Name == "HierarchyDragRow" && row.Bounds.Width > 0 && row.Tag is Guid)
                    .OrderBy(row => (Guid)row.Tag!).ToArray();
                if (rows.Length != expectedIds.Count || !rows.Select(row => (Guid)row.Tag!).ToHashSet().SetEquals(expectedIds) ||
                    rows.Any(row => row.TranslatePoint(new Point(row.Bounds.Width/2,row.Bounds.Height/2),this) is not Point point ||
                        !ReferenceEquals(HitRow(point),row)))
                {stable=0;previous=[];positions=[];continue;}
                var currentPositions=rows.Select(Center).ToArray();
                stable=previous.SequenceEqual(rows)&&positions.SequenceEqual(currentPositions)?stable+1:1;
                previous=rows;positions=currentPositions;
                if(stable<3)continue;
                var source=rows.Single(row=>Equals(row.Tag,parent.Id));
                var handle=source.GetVisualDescendants().OfType<TextBlock>()
                    .SingleOrDefault(item=>item.Name=="HierarchyDragHandle"&&Equals(item.Tag,parent.Id));
                if(handle is null||!ReferenceEquals(HitRow(Center(handle)),source))continue;
                return(handle,Center(rows.Single(row=>Equals(row.Tag,target))));
            }
            throw new Exception($"Hierarchy drag rows did not become stable and hittable for {target:D}; visible={previous.Length}, list={SceneHierarchyList.Bounds.Height:0.##}, offset={HierarchyListScroll()?.Offset.Y:0.##}.");
        }
        bool HighlightMatches(Point point,Guid id) => HitRow(point) is { } row && Equals(row.Tag,id) &&
            ReferenceEquals(_hierarchyDrag?.Highlight,row);
        void AssertHit(Point point,Guid id)
        {
            if(HitRow(point) is not { } row||!Equals(row.Tag,id))
                throw new Exception($"Actual drag target changed from {id:D} during the gesture.");
        }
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
            var (handle,destination)=await Layout(parent.Id);
            var pressPoint=Center(handle);
            var p=Press(handle,301);
            Release(handle,p,pressPoint);
            if (_hierarchyDrag is not null || !SelectedIds().ToHashSet().SetEquals(group)) throw new Exception("Handle click altered selection.");
            Unchanged();

            // Descendant/self and locked targets must never become valid drop destinations.
            (handle,destination)=await Layout(child.Id);
            p=Press(handle,302);Move(handle,p,destination);AssertHit(destination,child.Id);
            if (_hierarchyDrag is not { Dragging: true, Highlight: null }) throw new Exception("Cycle preview offered.");
            Release(handle,p,destination);Unchanged();
            _fixedObjects.Add(locked.Id);
            (handle,destination)=await Layout(locked.Id);
            p=Press(handle,303);Move(handle,p,destination);AssertHit(destination,locked.Id);
            if (_hierarchyDrag is not { Dragging: true, Highlight: null }) throw new Exception("Locked target offered.");
            Release(handle,p,destination);Unchanged();
            _fixedObjects.Remove(locked.Id);

            // A locked descendant is protected even if it is not part of the selected roots.
            RefreshHierarchy(selectionIds: [parent.Id, other.Id]);
            (handle,destination)=await Layout(parent.Id);_fixedObjects.Add(child.Id);
            pressPoint=Center(handle);
            p=Press(handle,304);
            if (_hierarchyDrag is not null) throw new Exception("Locked descendant drag allowed.");
            Release(handle,p,pressPoint);_fixedObjects.Remove(child.Id);Unchanged();
            RefreshHierarchy(selectionIds: group);

            // Escape/capture loss and an outside drop clear the preview without authoring.
            (handle,destination)=await Layout(target.Id);
            p=Press(handle,305);Move(handle,p,destination);
            if(!HighlightMatches(destination,target.Id))throw new Exception("Valid target not highlighted.");
            if (!SelectedIds().ToHashSet().SetEquals(group)) throw new Exception("Preview altered selection.");
            Unchanged();
            var highlighted=_hierarchyDrag!.Highlight!;
            SceneHierarchyList.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            if (_hierarchyDrag is not null || highlighted.Background is not null) throw new Exception("Escape retained drag preview.");
            Unchanged();
            (handle,destination)=await Layout(target.Id);
            p=Press(handle,306);Move(handle,p,destination);
            if(!HighlightMatches(destination,target.Id))throw new Exception("Capture-loss target not highlighted.");
            highlighted=_hierarchyDrag!.Highlight!;
            p.Capture(null);
            if (_hierarchyDrag is not null || highlighted.Background is not null) throw new Exception("Capture loss retained drag preview.");
            Unchanged();
            (handle,destination)=await Layout(target.Id);
            p=Press(handle,307);Move(handle,p,destination);
            if(!HighlightMatches(destination,target.Id))throw new Exception("Outside-drop target not highlighted.");
            Release(handle,p,new Point(-10,-10));Unchanged();

            // Confirmed drop changes only selected top roots; nested child, other record fields, layer order stay exact.
            (handle,destination)=await Layout(target.Id);
            p=Press(handle,308);Move(handle,p,destination);
            if(!HighlightMatches(destination,target.Id))throw new Exception("Drop target preview unavailable.");
            await Task.Delay(100);CaptureTestWindow(this,"hierarchy-drag-preview");
            if(!HighlightMatches(destination,target.Id))throw new Exception("Drop target changed before release.");
            Release(handle,p,destination);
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
