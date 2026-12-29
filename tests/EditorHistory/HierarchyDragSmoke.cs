using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Compare actual hierarchy drag press eligibility and original parent picker projection on a deep forest.</summary>
    private async Task VerifyHierarchyParentChoicesLinearAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Hierarchy parent choices");
        await ShowProjectAsync(project);
        var baseline=_currentScene!;
        var initialLayout=CapturePanels();var initialMode=_leftRailMode;
        var initialTree=HierarchyTreeToggle.IsChecked;double initialHeight=SceneHierarchyList.Height;
        byte[] saved=File.ReadAllBytes(baseline.SceneFilePath);
        bool measure=Environment.GetEnvironmentVariable("FORGE_MEASURE_HIERARCHY_PARENT_CHOICES")=="1";
        try
        {
            ApplyPanelProfile(initialLayout with{Hierarchy=true,Inspector=true,Output=false,ResourceTab=false,
                SwapSides=false,OutputAcrossWidth=false,Left=285});
            if(_leftRailMode!=LeftRailMode.All&&!SetLeftRailMode(LeftRailMode.All))
                throw new Exception("Parent choices fixture rail unavailable");
            await Task.Delay(60);
            SceneHierarchyList.Height=Math.Clamp(Math.Floor(ForgeLeftScroll.Viewport.Height-8),DefaultHierarchyHeight,320);
            HierarchyTreeToggle.IsChecked=true;
            foreach(var (count,chain) in new[]{(64,16),(1024,128)})
            {
                var ids=Enumerable.Range(0,count).Select(_=>Guid.NewGuid()).ToArray();
                var entities=Enumerable.Range(0,count).Select(i=>ForgeSceneTransform2D.Write(new ForgeSceneEntity
                {
                    Id=ids[i],Name=$"Branch {i/chain:D2} / {i%chain:D3}",ParentId=i%chain==0?null:ids[i-1],
                    Enabled=i%5!=0
                },new ForgeTransform2D(i%32*16,i/32*12,0,1,1))).ToArray();
                var scene=baseline with{Entities=entities};
                _currentScene=scene;ResetHistory();_collapsedHierarchyParents.Clear();
                Guid source=ids[count-chain],nested=ids[count-chain+1];
                _fixedObjects.Clear();_fixedObjects.Add(ids[0]);_hiddenObjects.Clear();_hiddenObjects.Add(ids[1]);
                RefreshHierarchy(selectionIds:[source,nested]);
                await Task.Delay(80);
                SceneHierarchyList.BringIntoView();
                if(SceneHierarchyList.TranslatePoint(new Point(0,0),LeftRailContent) is Point top&&ForgeLeftScroll.Viewport.Height>0)
                    ForgeLeftScroll.Offset=new Vector(0,Math.Clamp(top.Y-4,0,Math.Max(0,ForgeLeftScroll.Extent.Height-ForgeLeftScroll.Viewport.Height)));
                if(HierarchyListScroll() is { } inner)inner.Offset=default;
                TextBlock? handle=null;
                for(int attempt=0;attempt<80&&handle is null;attempt++)
                {
                    await Task.Delay(20);
                    handle=SceneHierarchyList.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(c=>
                        c.Name=="HierarchyDragHandle"&&Equals(c.Tag,source)&&c.IsEffectivelyVisible&&c.Bounds.Width>0&&c.Bounds.Height>0&&
                        c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),this) is Point p&&
                        this.InputHitTest(p) is Visual hit&&hit.GetSelfAndVisualAncestors().Any(v=>ReferenceEquals(v,c)));
                }
                if(handle is null)throw new Exception("Actual source hierarchy handle not visible/hittable");
                var selection=SelectedIds();var visible=SceneHierarchyList.Items.OfType<ForgeSceneEntity>().ToArray();
                var offset=HierarchyListScroll()?.Offset;var outer=ForgeLeftScroll.Offset;
                string Pixels()
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();UpdateLayout();
                    using var raster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(
                        (int)Math.Ceiling(SceneHierarchyList.Bounds.Width),(int)Math.Ceiling(SceneHierarchyList.Bounds.Height)));
                    raster.Render(SceneHierarchyList);using var stream=new MemoryStream();raster.Save(stream,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                    using var bitmap=SkiaSharp.SKBitmap.Decode(stream.ToArray())??throw new Exception("Hierarchy raster missing");
                    if(bitmap.Pixels.Distinct().Take(2).Count()<2)throw new Exception("Hierarchy raster blank");
                    return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bitmap.Bytes));
                }
                string? expectedPixels=null;Guid[]? expectedEligible=null;
                SceneHierarchyRow[]? expectedNested=null;
                var moved=SceneHierarchy2D.MoveRoots(entities,selection.ToHashSet()).ToHashSet();
                var nestedRoots=new HashSet<Guid>{source,ids[count-chain+chain/2]};
                foreach(bool old in new[]{true,false,false,true})
                {
                    SceneHierarchy2D.PreviousParentChoicesForSmoke=old;
                    var nestedRows=SceneHierarchy2D.ParentChoices(entities,nestedRoots,_fixedObjects);
                    if(expectedNested is null)expectedNested=nestedRows;
                    else if(!nestedRows.SequenceEqual(expectedNested))throw new Exception("Nested-root nearest-depth eligibility changed");
                    var expected=SceneHierarchy2D.ParentChoices(entities,moved,_fixedObjects).Select(row=>row.Entity.Id).ToArray();
                    expectedEligible??=expected;
                    if(!expected.SequenceEqual(expectedEligible)||expected.Contains(source)||expected.Contains(nested)||expected.Contains(ids[0]))
                        throw new Exception("Parent picker UUID/order/lock changed");
                    long bytes=0,ticks=0;
                    for(int i=0;i<6;i++)
                    {
                        var pointer=new Pointer(452+i,PointerType.Mouse,true);
                        var point=handle.TranslatePoint(new Point(handle.Bounds.Width/2,handle.Bounds.Height/2),this)
                            ??throw new Exception("Hierarchy drag point absent");
                        var press=new PointerPressedEventArgs(handle,pointer,this,point,1,
                            new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1);
                        long before=GC.GetAllocatedBytesForCurrentThread(),tick=System.Diagnostics.Stopwatch.GetTimestamp();
                        handle.RaiseEvent(press);
                        ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-tick;bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                        if(_hierarchyDrag is not { } drag||pointer.Captured!=handle||!drag.Eligible.SetEquals(expected)||
                            !drag.Selection.SequenceEqual(selection)||!drag.Moving.SequenceEqual(selection))
                            throw new Exception("Actual drag eligibility/selection changed");
                        CancelHierarchyDrag();
                        if(pointer.Captured is not null||_hierarchyDrag is not null)
                            throw new Exception("Hierarchy press cancellation leaked capture");
                    }
                    string pixels=Pixels();expectedPixels??=pixels;
                    if(pixels!=expectedPixels||!ReferenceEquals(scene,_currentScene)||!SelectedIds().SequenceEqual(selection)||
                        !SceneHierarchyList.Items.OfType<ForgeSceneEntity>().SequenceEqual(visible)||UndoMenu.IsEnabled||
                        HierarchyListScroll()?.Offset!=offset||ForgeLeftScroll.Offset!=outer||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved))
                        throw new Exception("Hierarchy press changed raster/scroll/selection/history/source");
                    if(measure)Console.WriteLine($"HIERARCHY_PARENT_PRESS {count}/{chain} {(old?"A":"B")} bytes={bytes/6} ms={ticks*1000.0/System.Diagnostics.Stopwatch.Frequency/6:F3} eligible={expected.Length} pixels={pixels}");
                    if(measure)
                    {
                        long before=GC.GetAllocatedBytesForCurrentThread(),tick=System.Diagnostics.Stopwatch.GetTimestamp();
                        SceneHierarchyRow[] rows=[];
                        for(int i=0;i<8;i++)rows=SceneHierarchy2D.ParentChoices(entities,moved,_fixedObjects);
                        long used=(GC.GetAllocatedBytesForCurrentThread()-before)/8;
                        double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-tick)*1000.0/System.Diagnostics.Stopwatch.Frequency/8;
                        if(!rows.Select(row=>row.Entity.Id).SequenceEqual(expected))throw new Exception("Measured parent rows differ");
                        Console.WriteLine($"HIERARCHY_PARENT_CHOICES {count}/{chain} {(old?"A":"B")} bytes={used} ms={ms:F3}");
                    }
                }
                if(count>=128)
                {
                    foreach(var malformed in new[]{
                        entities.Select((e,i)=>i==0?e with{ParentId=Guid.NewGuid()}:e).ToArray(),
                        entities.Select((e,i)=>i==0?e with{ParentId=ids[1]}:e).ToArray(),
                        entities.Select((e,i)=>i==1?e with{Id=ids[0]}:e).ToArray(),
                        entities.Select((e,i)=>i==chain?e with{ParentId=ids[chain-1]}:e).ToArray()})
                    {
                        string Error(bool old)
                        {
                            SceneHierarchy2D.PreviousParentChoicesForSmoke=old;
                            try{_=SceneHierarchy2D.ParentChoices(malformed,moved,_fixedObjects);}
                            catch(Exception error)when(error is InvalidDataException or ArgumentException)
                            {return error.GetType().Name+":"+error.Message;}
                            throw new Exception("Malformed parent choices accepted");
                        }
                        if(Error(true)!=Error(false))throw new Exception("Malformed parent diagnostic changed");
                    }
                    // Exact parent update and depth rejection use normal source operation, without UI mutation.
                    Guid destination=expectedEligible!.First();
                    SceneHierarchy2D.PreviousParentChoicesForSmoke=true;
                    var previous=SceneHierarchy2D.Reparent(entities,selection.ToHashSet(),destination,_fixedObjects);
                    SceneHierarchy2D.PreviousParentChoicesForSmoke=false;
                    var current=SceneHierarchy2D.Reparent(entities,selection.ToHashSet(),destination,_fixedObjects);
                    if(!current.SequenceEqual(previous)||!ReferenceEquals(scene,_currentScene))
                        throw new Exception("Parent choice changed confirmed reparent result");
                }
            }
        }
        finally
        {
            SceneHierarchy2D.PreviousParentChoicesForSmoke=false;CancelHierarchyDrag();_fixedObjects.Clear();_hiddenObjects.Clear();
            _currentScene=baseline;ResetHistory();HierarchyTreeToggle.IsChecked=initialTree;SceneHierarchyList.Height=initialHeight;
            ApplyPanelProfile(initialLayout);if(_leftRailMode!=initialMode)SetLeftRailMode(initialMode);RefreshHierarchy();
        }
    }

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
