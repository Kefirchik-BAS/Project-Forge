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
        var initialLayout = CapturePanels();
        var initialMode = _leftRailMode;
        double initialHeight = SceneHierarchyList.Height;
        var initialOuterOffset = ForgeLeftScroll.Offset;
        byte[] manifest = File.ReadAllBytes(project.ProjectFilePath), saved = File.ReadAllBytes(baseline.SceneFilePath);
        var group = new[] { parent.Id, child.Id, other.Id };
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Unconfirmed hierarchy drag changed scene/history/files.");
        }
        Grid? RowFromHit(Visual? hit)
        {
            if(hit?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is not { Content: ForgeSceneEntity entity } item)
                return null;
            return item.GetVisualDescendants().OfType<Grid>()
                .FirstOrDefault(row=>row.Name=="HierarchyDragRow"&&Equals(row.Tag,entity.Id));
        }
        Grid? HitRow(Point windowPoint)
        {
            if(this.TranslatePoint(windowPoint,SceneHierarchyList) is not Point point)return null;
            // Both the actual top-level clipped hit test and the product's list-local hit must agree.
            var row=RowFromHit(SceneHierarchyList.InputHitTest(point) as Visual);
            return row is not null&&ReferenceEquals(row,RowFromHit(this.InputHitTest(windowPoint) as Visual))?row:null;
        }
        Point Center(Control control) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), this)
            ?? throw new Exception("Hierarchy drag target has no window position.");
        void ScrollListIntoRail()
        {
            if(SceneHierarchyList.TranslatePoint(new Point(0,0),LeftRailContent) is Point top&&ForgeLeftScroll.Viewport.Height>0)
                ForgeLeftScroll.Offset=new Vector(0,Math.Clamp(top.Y-4,0,Math.Max(0,ForgeLeftScroll.Extent.Height-ForgeLeftScroll.Viewport.Height)));
        }
        async Task<(TextBlock Handle, Point Destination)> Layout(Guid target)
        {
            // This gesture fixture does not test the default 176px rail size (the dedicated rail
            // scenario already does). Native DPI/font metrics can realize fewer rows in that size.
            // Scroll the actual list into view; only the required source and destination must be
            // concurrently visible/hittable, never every unrelated row in a virtualized control.
            SceneHierarchyList.BringIntoView();
            ScrollListIntoRail();
            if(HierarchyListScroll() is { } scroll&&scroll.Offset.Y!=0)scroll.Offset=default;
            Grid? previousSource=null,previousTarget=null;
            Point previousSourcePoint=default,previousTargetPoint=default;
            int stable=0,realized=0;
            bool sourceHit=false,targetHit=false;
            for(int i=0;i<250;i++)
            {
                await Task.Delay(20);
                var rows=SceneHierarchyList.GetVisualDescendants().OfType<Grid>()
                    .Where(row=>row.Name=="HierarchyDragRow"&&row.IsEffectivelyVisible&&row.Bounds.Width>0&&row.Bounds.Height>0).ToArray();
                realized=rows.Length;
                Grid? Find(Guid id)=>rows.FirstOrDefault(row=>Equals(row.Tag,id)&&
                    row.TranslatePoint(new Point(row.Bounds.Width/2,row.Bounds.Height/2),this) is Point at&&ReferenceEquals(HitRow(at),row));
                var source=Find(parent.Id);var destination=Find(target);
                sourceHit=source is not null;targetHit=destination is not null;
                if(source is null||destination is null)
                {
                    stable=0;previousSource=null;previousTarget=null;
                    // A previous click can auto-scroll the outer rail or the inner virtualized list.
                    ScrollListIntoRail();
                    if(HierarchyListScroll() is { } inner&&inner.Offset.Y!=0)inner.Offset=default;
                    continue;
                }
                var handle=source.GetVisualDescendants().OfType<TextBlock>()
                    .FirstOrDefault(item=>item.Name=="HierarchyDragHandle"&&Equals(item.Tag,parent.Id)&&
                        item.IsEffectivelyVisible&&item.Bounds.Width>0&&item.Bounds.Height>0);
                if(handle is null){stable=0;continue;}
                var start=Center(handle);var end=Center(destination);
                if(!ReferenceEquals(HitRow(start),source)||this.InputHitTest(start) is not Visual actual||
                    !actual.GetSelfAndVisualAncestors().Any(visual=>ReferenceEquals(visual,handle)))
                {stable=0;continue;}
                stable=ReferenceEquals(previousSource,source)&&ReferenceEquals(previousTarget,destination)&&
                    previousSourcePoint==start&&previousTargetPoint==end?stable+1:1;
                previousSource=source;previousTarget=destination;previousSourcePoint=start;previousTargetPoint=end;
                if(stable>=3)return(handle,end);
            }
            throw new Exception($"Hierarchy drag source/target did not become stable and hittable for {target:D}; " +
                $"realized={realized}, sourceHit={sourceHit}, targetHit={targetHit}, list={SceneHierarchyList.Bounds.Height:0.##}, " +
                $"rail={ForgeLeftScroll.Viewport.Height:0.##}, outerOffset={ForgeLeftScroll.Offset.Y:0.##}, innerOffset={HierarchyListScroll()?.Offset.Y:0.##}.");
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
            // Give the actual hierarchy list a deliberate gesture-testing height and the outer rail room
            // to display it. This is a local fixture layout only, restored below; no product sizing changes.
            ApplyPanelProfile(initialLayout with{Hierarchy=true,Inspector=true,Output=false,ResourceTab=false,
                SwapSides=false,OutputAcrossWidth=false,Left=285});
            if(_leftRailMode!=LeftRailMode.All&&!SetLeftRailMode(LeftRailMode.All))
                throw new Exception("Hierarchy gesture fixture could not open all sections.");
            for(int i=0;i<250&&ForgeLeftScroll.Viewport.Height<=0;i++)await Task.Delay(20);
            if(ForgeLeftScroll.Viewport.Height<=0)throw new Exception("Hierarchy gesture fixture has no rail viewport.");
            SceneHierarchyList.Height=Math.Clamp(Math.Floor(ForgeLeftScroll.Viewport.Height-8),DefaultHierarchyHeight,320);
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
        finally
        {
            CancelHierarchyDrag();
            HierarchyTreeToggle.IsChecked=initialTree;
            SceneHierarchyList.Height=initialHeight;
            ApplyPanelProfile(initialLayout);
            if(_leftRailMode!=initialMode)SetLeftRailMode(initialMode);
            ForgeLeftScroll.Offset=initialOuterOffset;
        }
    }
}
