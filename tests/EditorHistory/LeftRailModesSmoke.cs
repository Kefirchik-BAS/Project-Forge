using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise actual rail modes, expanded hierarchy geometry, resource reveal and exact transient state restoration.</summary>
    private async Task VerifyLeftRailModesAsync(DirectoryInfo root)
    {
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++) { if(done())return; await Task.Delay(20); }
            throw new Exception($"{error} mode={_leftRailMode}, selector={LeftRailModeCombo.SelectedIndex}, " +
                $"viewport={ForgeLeftScroll.Viewport.Height:0.##}, extent={ForgeLeftScroll.Extent.Height:0.##}, " +
                $"list={SceneHierarchyList.Bounds.Height:0.##}/{SceneHierarchyList.Height:0.##}, " +
                $"origin={SceneHierarchyList.TranslatePoint(new Point(0,0),LeftRailContent)?.Y:0.##}, " +
                $"tools={HierarchyOptionalMiddle.IsEffectivelyVisible}, rail={ProjectHierarchyPanel.IsEffectivelyVisible}.");
        }
        var previousLayout=CapturePanels();
        var previousTree=HierarchyTreeToggle.IsChecked;
        var project=await _projectService.CreateAsync(root.FullName,"Left rail modes");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/rail-source.png";
        using(var bitmap=new SKBitmap(32,16))
        {
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image=SKImage.FromBitmap(bitmap);
            using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,asset),data.ToArray());
        }
        var items=Enumerable.Range(1,36).Select(i=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=$"Panel object {i:D2}"}, new ForgeTransform2D(i*15,0,0,1,1))).ToArray();
        items[0]=ForgeSceneSprite2D.Write(items[0],asset);
        items[2]=items[2] with{ParentId=items[0].Id};
        items[3]=items[3] with{ParentId=items[0].Id};
        await _projectService.SaveSceneAsync(project,scene with{Entities=items});
        await ShowProjectAsync(project);
        HierarchyTreeToggle.IsChecked=true;
        RefreshHierarchy(items[0].Id);
        if (_leftRailMode != LeftRailMode.Hierarchy || !WorkspaceTools.IsEffectivelyVisible)
            throw new Exception("Studio did not open with a clean hierarchy and persistent tools visible.");
        await Until(() => MenuBarBorder.Bounds.Height > 0 && Math.Abs(MenuBarBorder.Bounds.Height - ToolbarBorder.Bounds.Height) < 1 &&
            StudioSceneTools.IsEffectivelyVisible && SceneCanvas.Bounds.Height > 0 &&
            SceneHierarchyList.Items.OfType<ForgeSceneEntity>().FirstOrDefault(row => row.Id == items[0].Id) is { } first &&
            SceneHierarchyList.ContainerFromItem(first) is { Bounds.Height: > 0 }, "Compact Studio header or viewport did not settle.");
        if(!Equals(LeftHierarchySection.Header,EditorLocalization.Format("SceneTitle",_currentScene!.Name))||
            StudioPlaybackControls.IsVisible||PauseRuntimeButton.IsEffectivelyVisible||StopRuntimeButton.IsEffectivelyVisible||
            !RunPreviewButton.IsEffectivelyVisible||!WorkspaceGraphTool.IsEffectivelyVisible||!WorkspaceHudTool.IsEffectivelyVisible||
            WorkspaceGraphTool.Bounds.Width<=0||WorkspaceHudTool.Bounds.Width<=0||SceneTitleButton.Bounds.Width<100||
            !StudioCommandSearch.IsEffectivelyVisible||!StudioWorkspace.IsEffectivelyVisible)
            throw new Exception("Primary Studio navigation is hidden or crowded at the reference size.");
        if (!_bottomPanelCollapsed || OutputPanelBorder.IsVisible || LeftRailSectionCommands.IsEffectivelyVisible)
            throw new Exception("Clean Studio must open with the console and broad hierarchy commands collapsed.");
        RefreshHierarchy(items[0].Id);
        await Until(() => InspectorHeaderName.Text == items[0].Name && SceneHierarchyList.SelectedItem is ForgeSceneEntity selected &&
            selected.Id == items[0].Id, "A selected object did not reach the Studio inspector.");
        await Task.Delay(150);
        if(!HierarchyTreeToggle.IsEffectivelyVisible||HierarchyTreeToggle.IsChecked!=true||
            SceneSelectionSetsButton.IsEffectivelyVisible||ChangeHierarchyParentButton.IsEffectivelyVisible||
            !SceneObjectCountText.IsEffectivelyVisible)
            throw new Exception("Clean Studio hierarchy did not keep tree and count while folding secondary commands.");
        // The real row carries its exact authored role, not a guessed object name or a decoded image.
        var roleGlyph=SceneHierarchyList.GetVisualDescendants().OfType<TextBlock>()
            .SingleOrDefault(glyph=>glyph.Name=="HierarchyObjectRole"&&Equals(glyph.Tag,items[0].Id)&&glyph.IsEffectivelyVisible);
        if(roleGlyph is null||roleGlyph.Text!="◫"||roleGlyph.Bounds.Width<=0||
            Avalonia.Automation.AutomationProperties.GetName(roleGlyph)!=EditorLocalization.Get("SimilarSceneSprite")||
            HierarchyStudioRole(items[0],items[0].Id,true).Glyph!="◉"||
            HierarchyStudioRole(items[1],null,true).Glyph!="▤"||
            HierarchyStudioRole(items[1],null,false).Glyph!="▫"||
            HierarchyStudioRole(SceneBox2D.Write(items[0],new SceneBox2D(32,16)),null,false).Glyph!="▣")
            throw new Exception("Hierarchy role icons did not reflect the exact authored component/player/branch.");
        // The compact hierarchy keeps primary controls and both branch actions in their respective rows.
        // Measure the actual visible arrangement, not just the XAML parent declarations.
        static bool FitsRow(Grid row, params Control[] children)
        {
            double right=0;
            foreach(var child in children)
            {
                if(!child.IsEffectivelyVisible||child.Bounds.Width<18||child.Bounds.Height<(child is TextBlock?8:18)||
                    child.TranslatePoint(default,row) is not Point origin||origin.X<right-1||
                    origin.X+child.Bounds.Width>row.Bounds.Width+1||origin.Y< -1||
                    origin.Y+child.Bounds.Height>row.Bounds.Height+1)return false;
                right=origin.X+child.Bounds.Width;
            }
            return true;
        }
        if(!FitsRow(HierarchyPrimaryActions,SceneHierarchySearch,SceneObjectFindButton,HierarchyAddPrimary)||
            !FitsRow(HierarchyTreeStatus,HierarchyTreeToggle,SceneObjectCountText,HierarchyDeletePrimary,HierarchyFocusToolsToggle)||
            !FitsRow(HierarchyCollapseActions,HierarchyCollapseAllButton,HierarchyExpandAllButton)||
            !FitsRow(InspectorLogicActions,InspectorObjectSources,InspectorObjectScripts,InspectorLogicAdd)||
            ToolTip.GetTip(HierarchyFocusToolsToggle) is not string ||
            ToolTip.GetTip(HierarchyCollapseAllButton) is not string || ToolTip.GetTip(HierarchyExpandAllButton) is not string)
            throw new Exception("Compact Studio hierarchy controls clipped or left their assigned rows.");
        // Navigate both directions through the compact links without touching scene data.
        var linkScene = _currentScene;
        if (!StudioChildrenLink.IsEffectivelyVisible || StudioParentLink.IsVisible)
            throw new Exception("Missing direct child navigation");
        StudioChildrenLink.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(() => StudioParentLink.IsEffectivelyVisible && SelectedIds().ToHashSet().SetEquals(new[] { items[2].Id, items[3].Id }),
            "Child navigation lost object identities");
        if (StudioParentCaption.Text != "↑  " + items[0].Name)
            throw new Exception("Common parent name is missing");
        StudioParentLink.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(() => SelectedIds().SequenceEqual(new[] { items[0].Id }) && StudioChildrenLink.IsEffectivelyVisible,
            "Parent navigation did not restore the selection");
        if (!ReferenceEquals(linkScene, _currentScene)) throw new Exception("Navigation changed the document");
        // The four real tools have distinct gesture semantics. Changing tool and cancelling an actual preview
        // must never modify the scene, selection or history; the automatic mode remains the default.
        var toolBaseline=_currentScene!;
        var target=toolBaseline.Entities.Single(entity=>entity.Id==items[0].Id);
        var pose=ForgeSceneTransform2D.Read(target);
        var center=ScreenCenter(pose);
        var handles=Handles(target);
        var selectionBeforeTools=SelectedIds();
        foreach(var modeButton in new[]{StudioSelectTool,StudioMoveTool,StudioRotateTool,StudioScaleTool})
            if(!modeButton.IsEffectivelyVisible||modeButton.Bounds.Width<20)
                throw new Exception("A Studio transform tool is inaccessible.");
        void Activate(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!button.Classes.Contains("primary")||
                new[]{StudioSelectTool,StudioMoveTool,StudioRotateTool,StudioScaleTool}.Count(b=>b.Classes.Contains("primary"))!=1)
                throw new Exception("Studio transform mode is not visibly exclusive.");
        }
        Activate(StudioSelectTool);
        if(ResolveStudioDrag(target,target,center)!=(target,(DragTool?)null)||
            ResolveStudioDrag(target,null,handles.Turn).Tool is not null)
            throw new Exception("Select tool starts a gesture.");
        Activate(StudioRotateTool);
        if(ResolveStudioDrag(target,null,handles.Turn)!=(target,(DragTool?)DragTool.Rotate)||
            ResolveStudioDrag(target,target,center).Tool is not null)
            throw new Exception("Rotate tool did not pick the actual rotation handle or allowed its pivot.");
        var arm=handles.Turn-center;
        BeginTransform(target,handles.Turn,DragTool.Rotate);
        PreviewTransform(center+new Vector(-arm.Y,arm.X),false);
        if(Math.Abs(ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e=>e.Id==target.Id)).RotationDegrees-pose.RotationDegrees-90)>1e-8)
            throw new Exception("Rotate tool did not reach actual transform preview.");
        FinishTransform(true);
        Activate(StudioScaleTool);
        if(ResolveStudioDrag(target,null,handles.Scale)!=(target,(DragTool?)DragTool.Scale))
            throw new Exception("Scale tool did not pick the actual scaling handle.");
        BeginTransform(target,handles.Scale,DragTool.Scale);
        PreviewTransform(center+(handles.Scale-center)*2,false);
        var scaled=ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e=>e.Id==target.Id));
        if(Math.Abs(scaled.ScaleX-pose.ScaleX*2)>1e-8||Math.Abs(scaled.ScaleY-pose.ScaleY*2)>1e-8)
            throw new Exception("Scale tool did not reach actual transform preview.");
        FinishTransform(true);
        Activate(StudioMoveTool);
        if(ResolveStudioDrag(target,target,center)!=(target,(DragTool?)DragTool.Move)||
            ResolveStudioDrag(target,null,handles.Turn).Tool!=DragTool.Rotate||
            !ReferenceEquals(toolBaseline,_currentScene)||!SelectedIds().SequenceEqual(selectionBeforeTools)||UndoMenu.IsEnabled||HasChanges)
            throw new Exception("Tool changes and cancelled previews did not restore the normal Studio state.");
        // RenderTargetBitmap captures synchronously: wait until the restored scene and realized tree row are arranged.
        await Until(()=>SceneCanvas.Children.OfType<Control>().Any(c=>Equals(c.Tag,target.Id)&&c.IsEffectivelyVisible&&c.Bounds.Width>0&&c.Bounds.Height>0)&&
            SceneHierarchyList.SelectedItem is ForgeSceneEntity selectedRow&&selectedRow.Id==target.Id&&
            SceneHierarchyList.ContainerFromItem(selectedRow) is { Bounds.Height: > 0 },"Cancelled transform did not restore visible scene and hierarchy.");
        await Task.Delay(50);
        CaptureTestWindow(this,"studio-reference-layout");

        // Panel settings now show a live diagram of the requested layout, not a second editable scene.
        var workspaceBaseline=CapturePanels();
        var collapsedBeforeSettings=_bottomPanelCollapsed;
        var settings=BuildWorkspaceSettingsDialog();
        var shown=settings.ShowDialog(this);
        try
        {
            await Until(()=>settings.IsVisible&&settings.GetVisualDescendants().OfType<Grid>()
                .Any(grid=>grid.Name=="WorkspaceDraftPreview"&&grid.Bounds.Height>100),"Workspace layout diagram did not settle.");
            T ByName<T>(string name) where T:Control => settings.GetVisualDescendants().OfType<T>().Single(control=>control.Name==name);
            var diagram=ByName<Grid>("WorkspaceDraftPreview");
            Border Cell(string name)=>diagram.Children.OfType<Border>().Single(cell=>cell.Name==name);
            var swapped=ByName<CheckBox>("WorkspaceSwapSides");
            var across=ByName<CheckBox>("WorkspaceOutputAcrossWidth");
            var hierarchy=ByName<CheckBox>("WorkspaceHierarchy");
            var inspector=ByName<CheckBox>("WorkspaceInspector");
            var resources=ByName<CheckBox>("WorkspaceResourceTab");
            swapped.IsChecked=true;across.IsChecked=true;resources.IsChecked=true;
            hierarchy.IsChecked=true;inspector.IsChecked=true;
            if(Grid.GetColumn(Cell("WorkspacePreviewHierarchy"))!=2||Grid.GetColumn(Cell("WorkspacePreviewInspector"))!=0||
                Grid.GetColumnSpan(Cell("WorkspacePreviewBottom"))!=3||Grid.GetRowSpan(Cell("WorkspacePreviewHierarchy"))!=1)
                throw new Exception("Workspace diagram does not reflect swapped/full-width layout.");
            hierarchy.IsChecked=false;
            if(diagram.Children.OfType<Border>().Any(cell=>cell.Name=="WorkspacePreviewHierarchy")||
                diagram.ColumnDefinitions[2].Width.Value!=0)
                throw new Exception("Workspace diagram still reserves a hidden pane.");
            ByName<Button>("WorkspaceResetDraft").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(Grid.GetColumn(Cell("WorkspacePreviewHierarchy"))!=0||Grid.GetColumn(Cell("WorkspacePreviewInspector"))!=2||
                Grid.GetColumnSpan(Cell("WorkspacePreviewBottom"))!=2||resources.IsChecked==true)
                throw new Exception("Workspace reset did not restore the default draft.");
            if(CapturePanels()!=workspaceBaseline||_bottomPanelCollapsed!=collapsedBeforeSettings||
                !ReferenceEquals(toolBaseline,_currentScene)||!SelectedIds().SequenceEqual(selectionBeforeTools)||HasChanges)
                throw new Exception("Workspace diagram changed the real workspace before confirmation.");
            await Until(()=>diagram.Children.OfType<Border>().Count()==4&&diagram.Children.OfType<Border>()
                .All(cell=>cell.IsEffectivelyVisible&&cell.Bounds.Width>15&&cell.Bounds.Height>15&&
                    cell.TranslatePoint(new Point(0,0),diagram) is Point top&&top.X>=0&&top.Y>=0&&
                    top.X+cell.Bounds.Width<=diagram.Bounds.Width+1&&top.Y+cell.Bounds.Height<=diagram.Bounds.Height+1),
                "Workspace reset produced an unmeasured or clipped layout diagram.");
            async Task DragDraft(bool toOpposite,int pointerId)
            {
                var from=Cell("WorkspacePreviewHierarchy");
                var target=Cell(toOpposite?"WorkspacePreviewInspector":"WorkspacePreviewScene");
                Point Center(Border cell)=>cell.TranslatePoint(new Point(cell.Bounds.Width/2,cell.Bounds.Height/2),settings)
                    ??throw new Exception("Workspace diagram pointer coordinates unavailable.");
                var pointer=new Pointer(pointerId,PointerType.Mouse,true);
                from.RaiseEvent(new PointerPressedEventArgs(from,pointer,settings,Center(from),1,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
                from.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent,from,pointer,settings,Center(target),2,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.Other),KeyModifiers.None));
                if(toOpposite&&(target.BorderBrush is not ISolidColorBrush brush||brush.Color!=Color.Parse("#FFC070")))
                    throw new Exception("Workspace preview did not highlight the exact opposite panel.");
                from.RaiseEvent(new PointerReleasedEventArgs(from,pointer,settings,Center(target),3,
                    new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
                await Task.Delay(45);
            }
            await DragDraft(false,191);
            if(swapped.IsChecked==true)throw new Exception("A drop on the scene changed the draft docking.");
            await DragDraft(true,192);
            if(swapped.IsChecked!=true||Grid.GetColumn(Cell("WorkspacePreviewHierarchy"))!=2||
                CapturePanels()!=workspaceBaseline||_bottomPanelCollapsed!=collapsedBeforeSettings||HasChanges)
                throw new Exception("Preview drag did not update only the pending side layout.");
            swapped.IsChecked=false;
            await Until(()=>Cell("WorkspacePreviewHierarchy").Bounds.Width>15&&Grid.GetColumn(Cell("WorkspacePreviewHierarchy"))==0,
                "The draft diagram did not restore its left panel.");
            if(!ByName<Button>("WorkspaceSave").Classes.Contains("primary"))
                throw new Exception("Workspace settings lack the primary apply action.");
            await Task.Delay(50);
            CaptureTestWindow(settings,"studio-workspace-layout");
            ByName<Button>("WorkspaceCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await shown;
        }
        finally {if(settings.IsVisible)settings.Close(); await shown;}
        if(CapturePanels()!=workspaceBaseline||_bottomPanelCollapsed!=collapsedBeforeSettings||HasChanges)
            throw new Exception("Cancelling workspace settings changed the original layout.");
        // Direct footer tabs use the same real dock; no synthetic lists, scene or selection changes.
        var initialScene = _currentScene;
        foreach (var (tab, kind) in new (Button, ProjectResourceKind?)[] {
            (StudioAssetsTab, null), (StudioSpritesTab, ProjectResourceKind.Sprite),
            (StudioObjectsTab, ProjectResourceKind.Prefab), (StudioAudioTab, ProjectResourceKind.Audio) })
        {
            if (!tab.IsEffectivelyVisible) throw new Exception("Studio footer category is inaccessible.");
            tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => OutputPanelBorder.IsEffectivelyVisible && _resourceDock is { } dock &&
                dock.State.Kind == kind && tab.Classes.Contains("active"), "Studio footer did not open its real category.");
        }
        StudioConsoleTab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => OutputPanelBorder.IsEffectivelyVisible && _resourceDock is null &&
            StudioConsoleTab.Classes.Contains("active"), "Studio footer console did not open.");
        BottomPanelToggleButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!_bottomPanelCollapsed || OutputPanelBorder.IsVisible || !ReferenceEquals(initialScene, _currentScene) || HasChanges)
            throw new Exception("Footer navigation or collapse changed scene data.");
        CaptureTestWindow(this,"studio-reference-collapsed");

        if(!WorkspaceTools.Children.Contains(WorkspaceGraphTool)||!WorkspaceTools.Children.Contains(WorkspaceHudTool)||
            WorkspaceTools.Children.Contains(FocusSceneButton)||!FocusSceneButton.IsEffectivelyVisible)
            throw new Exception("Studio tool placement or scene focus action is wrong.");
        HierarchyFocusToolsToggle.IsChecked = true;
        await Until(() => LeftRailSectionCommands.IsEffectivelyVisible&&SceneSelectionSetsButton.IsEffectivelyVisible&&
            ChangeHierarchyParentButton.IsEffectivelyVisible, "Broad hierarchy commands were not accessible.");
        HierarchyFocusToolsToggle.IsChecked = false;
        LeftRailModeCombo.SelectedIndex=0;
        await Until(() => _leftRailMode == LeftRailMode.All && LeftProjectSection.IsEffectivelyVisible, "Full rail unavailable.");
        var baseline=_currentScene!;
        var profiles=_workspaceProfiles.Items.ToArray();
        var layout=CapturePanels() with{Hierarchy=true,Inspector=true,Output=false,ResourceTab=false,SwapSides=false,OutputAcrossWidth=false,Left=285};
        ApplyPanelProfile(layout);
        HierarchyTreeToggle.IsChecked=true;
        RefreshHierarchy(selectionIds:[items[0].Id,items[1].Id]);
        var selection=SelectedIds();
        if(ChangeHierarchyParentButton.Content is not string parentLabel || string.IsNullOrWhiteSpace(parentLabel) ||
            HierarchyTransformButton.Content is not string branchLabel || string.IsNullOrWhiteSpace(branchLabel))
            throw new Exception("Hierarchy command captions missing");
        SceneHierarchySearch.Text="temporary filter";
        SceneHierarchySearch.RaiseEvent(new Avalonia.Input.KeyEventArgs {
            RoutedEvent=Avalonia.Input.InputElement.KeyDownEvent,Key=Avalonia.Input.Key.Escape });
        if(!string.IsNullOrEmpty(SceneHierarchySearch.Text))throw new Exception("Escape did not clear the hierarchy filter");
        SceneHierarchySearch.Text="Panel object";
        await Until(()=>SceneHierarchyList.ItemCount==36 && SelectedIds().SequenceEqual(selection) &&
            SceneHierarchyList.Bounds.Height>=175,"Left rail hierarchy fixture did not settle.");
        // Studio keeps secondary commands optional in the ordinary rail too.
        await Until(()=>HierarchyFocusToolsToggle.IsEffectivelyVisible && !HierarchyOptionalMiddle.IsVisible,
            "Ordinary hierarchy did not start compact.");
        HierarchyFocusToolsToggle.IsChecked=true;
        await Until(()=>HierarchyOptionalTop.IsVisible && HierarchyOptionalMiddle.IsVisible && HierarchyOptionalBottom.IsVisible,
            "Studio hierarchy tools are inaccessible.");
        HierarchyFocusToolsToggle.IsChecked=false;
        await Until(()=>!HierarchyOptionalTop.IsVisible && SceneHierarchyList.ItemCount==36 &&
            SelectedIds().SequenceEqual(selection),"Collapsing tools changed selection.");
        LeftProjectSection.IsExpanded=false;
        LeftSpritesSection.IsExpanded=true;
        // The compact header gives the rail more vertical space. Explicitly expand the other
        // real sections to guarantee a scrollable fixture, and wait for native layout before scrolling.
        LeftScenesSection.IsExpanded = true;
        LeftPrefabsSection.IsExpanded = true;
        LeftFilesSection.IsExpanded = true;
        LeftSettingsSection.IsExpanded = true;
        await Until(() => _leftRailMode == LeftRailMode.All && SceneHierarchyList.Height == DefaultHierarchyHeight &&
            ForgeLeftScroll.Extent.Height - ForgeLeftScroll.Viewport.Height >= 20,
            "Ordinary left rail did not have independently scrollable sections.");
        await Task.Delay(120); // allow selection reveal and asynchronous expander layout to settle
        ForgeLeftScroll.Offset = new Vector(0, Math.Min(120, ForgeLeftScroll.Extent.Height - ForgeLeftScroll.Viewport.Height));
        await Until(() => ForgeLeftScroll.Offset.Y >= 20, "Ordinary left rail could not scroll away from its header.");
        var allOffset = ForgeLeftScroll.Offset;
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||!SelectedIds().SequenceEqual(selection)||HasChanges||UndoMenu.IsEnabled||
                CapturePanels()!=layout||!_workspaceProfiles.Items.SequenceEqual(profiles)||SceneHierarchySearch.Text!="Panel object"||
                HierarchyTreeToggle.IsChecked!=true)
                throw new Exception("Left rail mode changed authored scene, selection, filter, tree or profile.");
        }
        // Native CI windows can have a smaller available client area (monitor work area/DPI).
        // Assert the actual allocated list against the measured available rail, not a headless 900px fixture.
        double? ListOrigin()=>SceneHierarchyList.TranslatePoint(new Point(0,0),LeftRailContent)?.Y;
        bool FocusedGeometry()
        {
            if(_leftRailMode!=LeftRailMode.Hierarchy||!LeftHierarchySection.IsExpanded||
                !SceneHierarchyList.IsEffectivelyVisible||ForgeLeftScroll.Viewport.Height<=0||
                ListOrigin() is not double top||!double.IsFinite(top)||top<=0)return false;
            double available=ForgeLeftScroll.Viewport.Height-top-8;
            double expected=Math.Clamp(Math.Floor(available),DefaultHierarchyHeight,1600);
            // The minimum permits short windows to retain the useful list via the outer scrollbar.
            // A large viewport must allocate its full available height, not merely the old 176px.
            return Math.Abs(SceneHierarchyList.Height-expected)<1&&
                Math.Abs(SceneHierarchyList.Bounds.Height-expected)<2&&
                HierarchyListScroll() is {Viewport.Height:>0}&&
                (available>=DefaultHierarchyHeight||ForgeLeftScroll.Extent.Height>ForgeLeftScroll.Viewport.Height);
        }
        // Visibility can change before the native Expander/ListBox is arranged. In a short viewport
        // both old and new list allocations clamp to 176, so also require stable actual header geometry.
        (double Top,double Viewport,double List)? lastGeometry=null;
        int settled=0;
        bool SettledFocusedGeometry()
        {
            if(!FocusedGeometry()){lastGeometry=null;settled=0;return false;}
            var current=(ListOrigin()!.Value,ForgeLeftScroll.Viewport.Height,SceneHierarchyList.Bounds.Height);
            if(lastGeometry==current)settled++;else{lastGeometry=current;settled=1;}
            return settled>=4;
        }
        try
        {
            LeftRailModeCombo.SelectedIndex=1;
            await Until(()=>SettledFocusedGeometry()&&!LeftProjectSection.IsEffectivelyVisible&&!HierarchyOptionalMiddle.IsEffectivelyVisible,
                "Full hierarchy did not fill measured available list space.");
            double expanded=SceneHierarchyList.Bounds.Height,compactOrigin=ListOrigin()!.Value;
            if(!SceneHierarchySearch.IsEffectivelyVisible || !HierarchyTreeToggle.IsEffectivelyVisible ||
                !HierarchyFocusToolsToggle.IsEffectivelyVisible || SceneHierarchyList.ItemCount!=36)
                throw new Exception("Full hierarchy lost search, tree or list access.");
            Unchanged();
            await Task.Delay(100); CaptureTestWindow(this,"workspace-rail-full-hierarchy");
            lastGeometry=null;settled=0;
            HierarchyFocusToolsToggle.IsChecked=true;
            await Until(()=>HierarchyOptionalMiddle.IsEffectivelyVisible && ListOrigin() is double toolsOrigin&&
                toolsOrigin>compactOrigin+30&&SettledFocusedGeometry()&&
                SceneHierarchyList.Bounds.Height<=expanded+2,
                "Optional hierarchy tools did not reallocate measured list space.");
            // When there is room above the minimum, revealing actual toolbar geometry must shrink the inner list.
            if(expanded>DefaultHierarchyHeight+30&&SceneHierarchyList.Bounds.Height>=expanded-30)
                throw new Exception("Optional tools consumed visible space without shrinking the expanded list.");
            lastGeometry=null;settled=0;
            HierarchyFocusToolsToggle.IsChecked=false;
            await Until(()=>ListOrigin() is double restored&&Math.Abs(restored-compactOrigin)<3&&SettledFocusedGeometry()&&
                Math.Abs(SceneHierarchyList.Bounds.Height-expanded)<3,"Collapsing tools did not restore measured list space.");
            lastGeometry=null;settled=0;
            OnFocusSceneClick(this,new RoutedEventArgs());
            OnFocusSceneClick(this,new RoutedEventArgs());
            await Until(()=>SettledFocusedGeometry()&&Math.Abs(SceneHierarchyList.Bounds.Height-expanded)<3,
                "Temporary F11 lost the rail mode or measured list size.");
            Unchanged();

            LeftRailModeCombo.SelectedIndex=2;
            await Until(()=>_leftRailMode==LeftRailMode.Project && LeftProjectSection.IsEffectivelyVisible &&
                LeftScenesSection.IsEffectivelyVisible && !LeftSpritesSection.IsEffectivelyVisible &&
                !LeftHierarchySection.IsEffectivelyVisible && SceneHierarchyList.Height==DefaultHierarchyHeight,
                "Project/scenes mode did not reveal the correct sections.");
            if(!LeftProjectSection.IsExpanded) throw new Exception("Dedicated project mode hid its first section.");
            Unchanged();
            await Task.Delay(100); CaptureTestWindow(this,"workspace-rail-project");
            // Ordinary metadata navigation reveals the existing specialized asset controls from another mode.
            var entry=ProjectResourceCatalog.Scan(directory).Entries.Single(e=>e.RelativePath==asset);
            await NavigateResourceAsync(_currentProject!,entry);
            await Until(()=>_leftRailMode==LeftRailMode.Assets && LeftSpritesSection.IsEffectivelyVisible &&
                LeftPrefabsSection.IsEffectivelyVisible && !LeftScenesSection.IsEffectivelyVisible &&
                SpriteAssetsList.SelectedItem is SpriteAssetEntry selected && selected.AssetPath==asset,
                "Resource reveal did not select the exact asset in the visible resources rail.");
            Unchanged();
            await Task.Delay(100); CaptureTestWindow(this,"workspace-rail-assets");

            LeftRailModeCombo.SelectedIndex=0;
            await Until(()=>_leftRailMode==LeftRailMode.All && LeftProjectSection.IsEffectivelyVisible &&
                !LeftProjectSection.IsExpanded && LeftSpritesSection.IsExpanded &&
                SceneHierarchyList.Bounds.Height>=175 && SceneHierarchyList.Height==DefaultHierarchyHeight &&
                Math.Abs(ForgeLeftScroll.Offset.Y-allOffset.Y)<3,
                "Returning to ordinary rail lost expansion or scroll state.");
            Unchanged();
            _saving=true;
            try
            {
                LeftRailModeCombo.SelectedIndex=1;
                await Until(()=>_leftRailMode==LeftRailMode.All&&LeftRailModeCombo.SelectedIndex==0,
                    "A busy editor permitted changing the rail mode.");
            }
            finally { _saving=false; }
            Unchanged();

            // A row outside the inner viewport must still be realized and revealed after an ordinary selection refresh.
            // Use exact identities rather than assuming fixed native row heights or list virtualization.
            LeftRailModeCombo.SelectedIndex=1;
            await Until(()=>_leftRailMode==LeftRailMode.Hierarchy&&HierarchyListScroll() is {Viewport.Height:>0},
                "Hierarchy was not visible for offscreen selection.");
            var scroll=HierarchyListScroll()!;
            scroll.Offset=default;
            await Task.Delay(100);
            var far=SceneHierarchyList.Items.OfType<ForgeSceneEntity>().Last();
            RefreshHierarchy(far.Id, preserveFilter:true);
            await Until(()=>SceneHierarchyList.SelectedItem is ForgeSceneEntity exact&&exact.Id==far.Id&&
                SceneHierarchyList.ContainerFromItem(exact) is {Bounds.Height:>0} row&&
                scroll.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().FirstOrDefault() is {} presenter&&
                row.TranslatePoint(default,presenter) is Point top&&
                IsHierarchyRowWithinViewport(top.Y,row.Bounds.Height,presenter.Bounds.Height),
                "Offscreen selected UUID did not scroll into the actual hierarchy viewport.");
            if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled)
                throw new Exception("Hierarchy reveal changed authored data.");
            // A real player assignment changes the visible role immediately, and ordinary Undo restores it.
            TextBlock? FarRole()=>SceneHierarchyList.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(glyph=>glyph.Name=="HierarchyObjectRole"&&Equals(glyph.Tag,far.Id)&&glyph.IsEffectivelyVisible);
            string originalGlyph=HierarchyStudioRole(far,ScenePlayer.Read(baseline).Id,_hierarchyParentIds.Contains(far.Id)).Glyph;
            PlayerSpeed.Text="180";
            OnPlayerClick(AssignPlayer,new RoutedEventArgs());
            await Until(()=>ScenePlayer.Read(_currentScene).Id==far.Id&&FarRole()?.Text=="◉",
                "Assigned player role was not refreshed in the actual hierarchy.");
            OnEditClick(UndoMenu,new RoutedEventArgs());
            await Until(()=>ScenePlayer.Read(_currentScene).Id==ScenePlayer.Read(baseline).Id&&FarRole()?.Text==originalGlyph,
                "Undo did not restore the authored hierarchy role.");
            if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled)
                throw new Exception("Player role Undo did not restore the original scene.");
            RefreshHierarchy(preserveFilter:true,selectionIds:selection);
        }
        finally
        {
            ResetLeftRail();
            HierarchyTreeToggle.IsChecked=previousTree;
            ApplyPanelProfile(previousLayout);
        }
    }
}
