using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual compact group inspector and exact component presence/absence filters.</summary>
    private async Task VerifyStudioGroupDashboardAsync(DirectoryInfo root)
    {
        await VerifyGroupSpriteSizeAsync(root);
        await VerifyGroupBoundsLayoutAsync(root);
        await VerifyPrefabCatalogAsync(root,true);
        await VerifyGroupDrawOrderAsync(root);
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await VerifyReadySpriteBookmarkFilterAsync(root);
        var project=await _projectService.CreateAsync(root.FullName,"Группа объектов");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x,bool enabled=true)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(x,0,0,1,1));
        var a=SceneBox2D.Write(Object("Стена", -100),new SceneBox2D(44,40));
        var b=SceneBox2D.Write(Object("Ящик", 0),new SceneBox2D(36,36));
        var c=ForgeSceneSprite2D.Write(Object("Декор",100,false),
            PrototypeShapeAsset.Create(Path.GetDirectoryName(project.ProjectFilePath)!,PrototypeShape.Circle));
        await _projectService.SaveSceneAsync(project,scene with{Entities=[a,b,c]});
        await ShowProjectAsync(project);
        var baseline=_currentScene!;
        var saved=File.ReadAllBytes(baseline.SceneFilePath);
        var layout=CapturePanels();
        var ids=new[]{a.Id,b.Id,c.Id};
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||
                !saved.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath)))
                throw new Exception("Group component filter modified authored state or history.");
        }
        try
        {
            ApplyPanelProfile(layout with{Right=255,Inspector=true});
            GroupTransformExpander.IsExpanded=true;
            GroupAppearanceExpander.IsExpanded=GroupPhysicsExpander.IsExpanded=GroupLogicExpander.IsExpanded=false;
            RefreshHierarchy(selectionIds:ids);
            InspectorScrollViewer.Offset=new Vector(0,0);
            await Task.Delay(150);
            var choices=GroupComponentPicker.ItemsSource!.Cast<GroupCoverageChoice>().ToArray();
            var collider=choices.Single(row=>row.TypeId==SceneBox2D.TypeId);
            GroupComponentPicker.SelectedItem=collider;
            await Task.Delay(80);
            if(!GroupEditDashboard.IsEffectivelyVisible||!GroupTransformButton.IsEffectivelyVisible||
                GroupAppearanceButton.IsEffectivelyVisible||InspectorSearchBar.IsVisible||StudioInspectorFilterToggle.IsVisible||
                collider.Count!=2||collider.Total!=3||!GroupCoverageHas.IsEnabled||!GroupCoverageMissing.IsEnabled||
                !GroupComponentQueryButton.IsEnabled||!GroupRuntimePanel.IsEffectivelyVisible)
                { CaptureEditorView("studio-group-dashboard-failed");
                throw new Exception($"Group inspector lost compact categories or coverage: dashboard={GroupEditDashboard.IsEffectivelyVisible}, transform={GroupTransformButton.IsEffectivelyVisible}, appearance={GroupAppearanceButton.IsEffectivelyVisible}, search={InspectorSearchBar.IsVisible}, toggle={StudioInspectorFilterToggle.IsVisible}, collider={collider.Count}/{collider.Total}, has={GroupCoverageHas.IsEnabled}, missing={GroupCoverageMissing.IsEnabled}, query={GroupComponentQueryButton.IsEnabled}, runtime={GroupRuntimePanel.IsEffectivelyVisible}, canSelect={CanUseSceneSelectionSets()}, selected={SelectedIds().Length}"); }
            bool Reachable(Button button)=>button.IsEffectivelyVisible&&button.IsEnabled&&button.Bounds.Width>20&&button.Bounds.Height>10&&
                button.TranslatePoint(new Point(button.Bounds.Width/2,button.Bounds.Height/2),this) is Point point&&
                this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(button);
            for(int i=0;i<80&&(!Reachable(GroupCoverageHas)||!Reachable(GroupCoverageMissing)||!Reachable(GroupVariationButton));i++)await Task.Delay(25);
            if(!Reachable(GroupCoverageHas)||!Reachable(GroupCoverageMissing)||!Reachable(GroupVariationButton)||
                GroupRenameButton.Bounds.Right>GroupVariationButton.Bounds.Left+1)
                throw new Exception("Group filters or variation tools are not reachable at narrow inspector width.");
            CaptureEditorView("studio-group-dashboard");
            // The context toolbar exposes actual editing actions without depending on an expanded inspector.
            ApplyPanelProfile(layout with{Right=255,Inspector=false});
            await Task.Delay(150);
            if(!Reachable(StudioSelectionActions)||!Equals(StudioSelectionActions.Content,EditorLocalization.Format("StudioSelectionGroup",3)+" ▾"))
                throw new Exception("Viewport actions disappeared when the inspector was collapsed.");
            Click(StudioSelectionActions);await Task.Delay(100);
            var selectionMenu=StudioSelectionActions.ContextMenu??throw new Exception("Viewport menu was not opened.");
            var categories=selectionMenu.Items.OfType<MenuItem>().ToArray();
            MenuItem GroupAction(string key)=>categories.SelectMany(item=>item.Items.OfType<MenuItem>()).Single(item=>Equals(item.Tag,key));
            var rename=GroupAction("GroupRenameTitle");_ = GroupAction("GroupColliderTitle");
            if(!selectionMenu.IsOpen)throw new Exception("Viewport menu was not visible.");
            selectionMenu.Close();
            CaptureEditorView("studio-group-dashboard-viewport-actions");
            RefreshHierarchy(c.Id);await Task.Delay(80);
            // Even a retained item cannot act on a different group or open a stale dialog.
            rename.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(80);
            if(_confirming||OwnedWindows.Any(w=>w.IsVisible&&w.IsDialog))throw new Exception("Stale viewport action opened a dialog.");
            var singleMenu=CreateViewportSelectionMenu()??throw new Exception("Single selection has no viewport menu.");
            if(!Equals(StudioSelectionActions.Content,EditorLocalization.Get("StudioSelectionObject")+" ▾")||
                !singleMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Tag,"InspectorObjectScriptsLabel")))
                throw new Exception("Viewport selection did not switch to object actions.");
            _fixedObjects.Add(a.Id);RefreshHierarchy(selectionIds:ids);
            var protectedMenu=CreateViewportSelectionMenu()??throw new Exception("Protected selection lost its safe context menu.");
            var protectedCommands=protectedMenu.Items.OfType<MenuItem>().SelectMany(item=>item.Items.OfType<MenuItem>()).ToArray();
            if(protectedCommands.Any(item=>Equals(item.Tag,"GroupTransformTitle"))||!protectedCommands.Any(item=>Equals(item.Tag,"ComponentQueryTitle")))
                throw new Exception("Viewport context failed to distinguish protected group edits and read-only search.");
            _fixedObjects.Remove(a.Id);
            RefreshHierarchy(selectionIds:[]);await Task.Delay(80);
            if(StudioSelectionActions.IsVisible||CreateViewportSelectionMenu() is not null)
                throw new Exception("Viewport menu retained actions with no selection.");
            if(!Reachable(StudioCreateActions))throw new Exception("Creation tools are unreachable with an empty selection.");
            Click(StudioCreateActions);await Task.Delay(100);
            var creation=StudioCreateActions.ContextMenu??throw new Exception("Viewport creation menu is unavailable.");
            var creationTags=creation.Items.OfType<MenuItem>().Select(item=>item.Tag).OfType<string>().ToHashSet();
            if(!creation.IsOpen||!creationTags.Contains("StudioCreateEmpty")||!creationTags.Contains("PrototypeGalleryTitle")||!creationTags.Contains("PrefabCatalog"))
                throw new Exception("Viewport creation menu lost the existing asset and object tools.");
            creation.Close();CaptureEditorView("studio-group-dashboard-viewport-create");
            ApplyPanelProfile(layout with{Right=255,Inspector=true});
            RefreshHierarchy(selectionIds:ids);GroupComponentPicker.SelectedItem=GroupComponentPicker.ItemsSource!.Cast<GroupCoverageChoice>().Single(row=>row.TypeId==SceneBox2D.TypeId);
            await Task.Delay(150);Unchanged();
            Click(GroupVariationButton);
            for(int i=0;i<100&&!OwnedWindows.OfType<GroupVariationWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var variation=OwnedWindows.OfType<GroupVariationWindow>().Single(w=>w.IsVisible);
            T Field<T>(string name) where T:Control=>variation.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            Click(Field<Button>("GroupVariationDecor"));
            for(int i=0;i<50&&!Field<Button>("GroupVariationApply").IsEnabled;i++)await Task.Delay(25);
            if(!Field<Button>("GroupVariationApply").IsEnabled||Field<ListBox>("GroupVariationRows").Items.OfType<GroupVariationRow>().Count()!=3)
                throw new Exception("Group variation did not expose a reviewed plan.");
            await Task.Delay(100);CaptureTestWindow(variation,"studio-group-dashboard-variation");
            Click(Field<Button>("GroupVariationCancel"));
            for(int i=0;i<100&&(variation.IsVisible||_confirming||!IsEnabled);i++)await Task.Delay(25);
            if(variation.IsVisible||_confirming||!IsEnabled)throw new Exception("Variation review did not cancel.");
            Unchanged();
            // The component query's spatial bounds use authored centers, including exact boundary points.
            var rectangle=new SceneQueryArea(SceneQueryAreaKind.Rectangle,-100,-10,0,10);
            var circle=new SceneQueryArea(SceneQueryAreaKind.Circle,0,0,50,0);
            if(!rectangle.Contains(a)||!rectangle.Contains(b)||rectangle.Contains(c)||!circle.Contains(b)||circle.Contains(a)||
                circle.Contains(c)||new SceneQueryArea(SceneQueryAreaKind.Circle,0,0,-1,0).IsValid)
                throw new Exception("Spatial component query boundaries changed.");
            Click(GroupComponentQueryButton);
            for(int i=0;i<100&&!OwnedWindows.OfType<SceneComponentQueryWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var query=OwnedWindows.OfType<SceneComponentQueryWindow>().Single(w=>w.IsVisible);
            T QueryField<T>(string name) where T:Control=>query.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            var recipe=QueryField<ComboBox>("ComponentQueryPresets");
            var recipeUse=QueryField<Button>("ComponentQueryPresetUse");
            recipe.SelectedIndex=Array.FindIndex(SceneComponentQueryPreset.All(),p=>p.Key=="SpriteNoCollider");
            Click(recipeUse);
            if(!QueryField<ListBox>("ComponentQueryResults").Items.OfType<ForgeSceneEntity>().Select(e=>e.Id).SequenceEqual(new[]{c.Id})||
                !QueryField<Button>("ComponentQueryApply").IsEnabled)throw new Exception("Ready query did not locate the exact sprite without collider.");
            await Task.Delay(100);CaptureTestWindow(query,"studio-group-dashboard-component-query-presets");
            recipe.SelectedIndex=Array.FindIndex(SceneComponentQueryPreset.All(),p=>p.Key=="ColliderNoSprite");Click(recipeUse);
            if(!QueryField<ListBox>("ComponentQueryResults").Items.OfType<ForgeSceneEntity>().Select(e=>e.Id).SequenceEqual(new[]{a.Id,b.Id}))
                throw new Exception("Ready query did not replace previous component requirements.");
            recipe.SelectedIndex=0;Click(recipeUse);
            QueryField<Expander>("ComponentQueryAreaSection").IsExpanded=true;
            QueryField<ComboBox>("ComponentQueryAreaMode").SelectedIndex=2;
            QueryField<TextBox>("ComponentQueryAreaValue2").Text="-1";
            if(QueryField<Button>("ComponentQueryApply").IsEnabled)
                throw new Exception("Invalid radius enabled selection.");
            QueryField<TextBox>("ComponentQueryAreaValue2").Text="50";
            if(!QueryField<Button>("ComponentQueryApply").IsEnabled||
                !QueryField<ListBox>("ComponentQueryResults").Items.OfType<ForgeSceneEntity>().Select(e=>e.Id).SequenceEqual(new[]{b.Id}))
                throw new Exception("Circle query did not show the exact middle object.");
            await Task.Delay(100);CaptureTestWindow(query,"studio-group-dashboard-spatial-query");
            Click(QueryField<Button>("ComponentQueryApply"));
            for(int i=0;i<100&&(query.IsVisible||_confirming||!IsEnabled);i++)await Task.Delay(25);
            if(!SelectedIds().SequenceEqual(new[]{b.Id}))throw new Exception("Spatial query applied a different UUID.");
            Unchanged();RefreshHierarchy(selectionIds:ids);
            GroupComponentPicker.SelectedItem=GroupComponentPicker.ItemsSource!.Cast<GroupCoverageChoice>().Single(row=>row.TypeId==SceneBox2D.TypeId);
            GroupAppearanceExpander.IsExpanded=true;
            await Task.Delay(80);
            if(!GroupAppearanceButton.IsEffectivelyVisible||GroupAppearanceButton.Bounds.Width<=30||
                GroupMaterialsButton.Bounds.Width<=30||GroupAppearanceButton.Bounds.Right>GroupMaterialsButton.Bounds.Left+1)
                throw new Exception("Appearance group did not fit into the narrow inspector.");
            CaptureEditorView("studio-group-dashboard-appearance");
            string clipDir=Path.GetDirectoryName(project.ProjectFilePath)!;
            var animated=new SceneSpriteAnimation([PrototypeShapeAsset.Create(clipDir,PrototypeShape.Circle),
                PrototypeShapeAsset.Create(clipDir,PrototypeShape.Square)],12,true).Write(a);
            var playback=new GroupAnimationPlaybackWindow([animated,c],new HashSet<Guid>(),clipDir);
            var playbackClosed=playback.ShowDialog<Dictionary<Guid,ForgeSceneEntity>?>(this);
            T PlaybackField<T>(string name) where T:Control=>playback.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Click(PlaybackField<Button>("GroupPlaybackReversePreset"));
                Click(PlaybackField<Button>("GroupPlaybackHalfSpeed"));
                string Duration(double value)=>value.ToString("0.###",System.Globalization.CultureInfo.CurrentCulture);
                await Task.Delay(100);
                if(PlaybackField<TextBlock>("GroupPlaybackBeforeInfo").Text!=EditorLocalization.Format("GroupPlaybackPreviewFrame",1,2,Duration(2.0/12))||
                    PlaybackField<TextBlock>("GroupPlaybackAfterInfo").Text!=EditorLocalization.Format("GroupPlaybackPreviewFrame",2,2,Duration(2.0/6))||
                    !PlaybackField<Button>("GroupPlaybackApply").IsEnabled)
                    throw new Exception("Animation comparison did not show the original clip and exact slowed reverse.");
                CaptureTestWindow(playback,"studio-group-dashboard-animation-playback");
                Click(PlaybackField<Button>("GroupPlaybackCancel"));
                if(await playbackClosed is not null)throw new Exception("Animation preview cancellation returned edits.");
            }
            finally{if(playback.IsVisible)playback.Close();await playbackClosed;}
            Unchanged();
            var dynamicBox=SceneBox2D.Write(b,SceneBox2D.Read(b)!.Value with{Dynamic=true});
            var physics=new GroupPhysicsWindow([a,dynamicBox,c]);
            var physicsClosed=physics.ShowDialog<Dictionary<Guid,ForgeSceneEntity>?>(this);
            T PhysicsField<T>(string name) where T:Control=>physics.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                PhysicsField<ComboBox>("GroupPhysicsLayer").SelectedIndex=2;
                PhysicsField<TextBox>("GroupPhysicsFriction").Text="0.8";
                await Task.Delay(100);
                var list=PhysicsField<ListBox>("GroupPhysicsReviewRows");
                var review=list.Items.OfType<GroupPhysicsWindow.ReviewRow>().ToArray();
                if(review.Length!=3||review.Count(row=>row.Changed)!=2||!review.Single(row=>row.Id==c.Id).Missing||
                    review.Single(row=>row.Id==a.Id).Details.Contains("0.8")||!review.Single(row=>row.Id==b.Id).Details.Contains("0.8"))
                    throw new Exception("Physics review did not distinguish dynamic body, static collider and missing component.");
                PhysicsField<TextBox>("GroupPhysicsFriction").Text="11";
                await Task.Delay(100);
                if(list.Items.OfType<GroupPhysicsWindow.ReviewRow>().Any(row=>row.Changed))
                    throw new Exception("Invalid physics inputs exposed a partial plan.");
                PhysicsField<TextBox>("GroupPhysicsFriction").Text="0.8";
                await Task.Delay(100);CaptureTestWindow(physics,"studio-group-dashboard-physics-preview");
                Click(PhysicsField<Button>("GroupPhysicsCancel"));
                if(await physicsClosed is not null)throw new Exception("Physics preview cancellation returned edits.");
            }
            finally{if(physics.IsVisible)physics.Close();await physicsClosed;}
            Unchanged();
            var poses=new[]{a,b,c}.Select(entity=>new GroupTransformTarget(entity.Id,entity.Name,ForgeSceneTransform2D.Read(entity))).ToArray();
            var transform=new GroupTransformWindow(poses);
            var transformClosed=transform.ShowDialog<Dictionary<Guid,ForgeTransform2D>?>(this);
            T PoseField<T>(string name) where T:Control=>transform.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Click(PoseField<Button>("GroupPoseAlignX"));
                var list=PoseField<ListBox>("GroupTransformPreviewRows");
                if(list.Items.OfType<GroupPoseReviewPanel.Row>().Count(row=>row.Changed)!=2||
                    list.Items.OfType<GroupPoseReviewPanel.Row>().Any(row=>row.After?.PositionX!=0))
                    throw new Exception("Group transform review is not the exact alignment.");
                PoseField<TextBox>("GroupTransformPositionX").Text="10001";
                await Task.Delay(100);
                if(list.Items.OfType<GroupPoseReviewPanel.Row>().Any(row=>row.After is not null))
                    throw new Exception("Invalid group input exposes a partial plan.");
                Click(PoseField<Button>("GroupPoseAlignX"));
                await Task.Delay(100);CaptureTestWindow(transform,"studio-group-dashboard-transform-preview");
                Click(PoseField<Button>("GroupTransformCancel"));
                if(await transformClosed is not null)throw new Exception("Group transform cancellation returned changes.");
            }
            finally{if(transform.IsVisible)transform.Close();await transformClosed;}
            Unchanged();
            var pivot=new GroupPivotWindow(poses);
            var pivotClosed=pivot.ShowDialog<Dictionary<Guid,ForgeTransform2D>?>(this);
            T PivotField<T>(string name) where T:Control=>pivot.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Click(PivotField<Button>("GroupPoseTurnRight"));
                var list=PivotField<ListBox>("GroupPivotPreviewRows");
                var rows=list.Items.OfType<GroupPoseReviewPanel.Row>().ToArray();
                if(rows.Length!=3||rows.Any(row=>!row.Changed||row.After?.RotationDegrees!=90)||
                    rows.Single(row=>row.Id==a.Id).After?.PositionY!=-100||rows.Single(row=>row.Id==c.Id).After?.PositionY!=100)
                    throw new Exception("Pivot preview did not use the exact authored group center.");
                PivotField<TextBox>("GroupPivotPreviewSearch").Text=c.Id.ToString("D");
                await Task.Delay(100);
                if(!list.Items.OfType<GroupPoseReviewPanel.Row>().Select(row=>row.Id).SequenceEqual(new[]{c.Id}))
                    throw new Exception("Pivot review search did not preserve the exact UUID.");
                PivotField<TextBox>("GroupPivotPreviewSearch").Text="";
                await Task.Delay(100);CaptureTestWindow(pivot,"studio-group-dashboard-pivot-preview");
                Click(PivotField<Button>("GroupPivotCancel"));
                if(await pivotClosed is not null)throw new Exception("Pivot review cancellation returned changes.");
            }
            finally{if(pivot.IsVisible)pivot.Close();await pivotClosed;}
            Unchanged();
            Click(GroupAppearanceButton);
            for(int i=0;i<100&&!OwnedWindows.OfType<GroupAppearanceWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var appearance=OwnedWindows.OfType<GroupAppearanceWindow>().Single(w=>w.IsVisible);
            T AppearanceField<T>(string name) where T:Control=>appearance.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            Click(AppearanceField<Button>("GroupAppearancePresetDecor"));
            var appearanceRows=AppearanceField<ListBox>("GroupAppearanceRows");
            var reviewed=appearanceRows.Items.OfType<GroupAppearanceWindow.AppearanceReviewRow>().ToArray();
            if(reviewed.Length!=3||reviewed.Any(row=>!row.Changed||row.After?.OpacityPercent!=60||row.Error is not null)||
                !AppearanceField<Button>("GroupAppearanceApply").IsEnabled)
                throw new Exception("Group appearance preset did not preview the exact three objects.");
            appearanceRows.SelectedItem=reviewed.Single(row=>row.Id==c.Id);
            await Task.Delay(100);CaptureTestWindow(appearance,"studio-group-dashboard-appearance-preview");
            Click(AppearanceField<Button>("GroupAppearanceCancel"));
            for(int i=0;i<100&&(appearance.IsVisible||_confirming||!IsEnabled);i++)await Task.Delay(25);
            if(appearance.IsVisible||_confirming||!IsEnabled)throw new Exception("Appearance review did not cancel.");
            Unchanged();
            var mat=new ForgeMaterial{Id=Guid.NewGuid(),Name="Янтарь",Tint="#FFC060",Opacity=70,Physics=new ForgeMaterialPhysics(2,.3,.2)};
            var other=mat with{Id=Guid.NewGuid(),Name="Янтарь"};
            var materials=new GroupMaterialsWindow([a,b,c],[mat,other]);
            var materialsClosed=materials.ShowDialog<Dictionary<Guid,ForgeSceneEntity>?>(this);
            T MaterialField<T>(string name) where T:Control=>materials.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                MaterialField<TextBox>("GroupMaterialsSearch").Text=mat.Id.ToString("D");
                var list=MaterialField<ListBox>("GroupMaterialsList");
                for(int i=0;i<60&&list.Items.Count!=1;i++)await Task.Delay(25);
                if(list.Items.Count!=1)throw new Exception($"Material search did not preserve the exact UUID: {list.Items.Count}, {MaterialField<TextBox>("GroupMaterialsSearch").Text}, {string.Join(" | ",list.Items)}");
                list.SelectedIndex=0;
                await Task.Delay(100);
                if(MaterialField<TextBlock>("GroupMaterialsReviewSummary").Text!=EditorLocalization.Format("GroupMaterialsReviewCount",3,0,0,3,3)||
                    MaterialField<ListBox>("GroupMaterialsReview").Items.Count!=3||
                    !MaterialField<Button>("GroupMaterialsAssign").IsEnabled||MaterialField<Button>("GroupMaterialsPhysics").IsEnabled)
                    throw new Exception("Material review did not describe the exact group and skip static physics.");
                await Task.Delay(100);CaptureTestWindow(materials,"studio-group-dashboard-material-review");
                Click(MaterialField<Button>("GroupMaterialsCancel"));
                if(await materialsClosed is not null)throw new Exception("Material review cancellation returned changes.");
            }
            finally{if(materials.IsVisible)materials.Close();await materialsClosed;}
            Unchanged();
            Click(GroupCoverageHas);
            if(!SelectedIds().ToHashSet().SetEquals(new[]{a.Id,b.Id}))throw new Exception("Group has filter included a different object.");
            Unchanged();
            RefreshHierarchy(selectionIds:ids);
            GroupComponentPicker.SelectedItem=GroupComponentPicker.ItemsSource!.Cast<GroupCoverageChoice>().Single(row=>row.TypeId==SceneBox2D.TypeId);
            Click(GroupCoverageMissing);
            if(!SelectedIds().SequenceEqual(new[]{c.Id})||GroupEditDashboard.IsVisible||!InspectorHeaderActions.IsVisible)
                throw new Exception("Group absence filter did not reveal the single exact object.");
            Unchanged();
            _fixedObjects.Add(a.Id);RefreshHierarchy(selectionIds:ids);
            GroupComponentPicker.SelectedItem=GroupComponentPicker.ItemsSource!.Cast<GroupCoverageChoice>().Single(row=>row.TypeId==SceneBox2D.TypeId);
            if(!GroupCoverageLocked.IsVisible||GroupTransformButton.IsEnabled||!GroupCoverageMissing.IsEnabled)
                throw new Exception("A protected group did not distinguish read-only filtering from editing.");
            Click(GroupCoverageMissing);
            if(!SelectedIds().SequenceEqual(new[]{c.Id}))throw new Exception("Read-only filter could not narrow a protected group.");
            Unchanged();
            await VerifyStudioTileToolDockAsync(Path.GetDirectoryName(project.ProjectFilePath)!);
            await VerifyStudioStampLibraryManagementAsync(Path.GetDirectoryName(project.ProjectFilePath)!);
            await VerifyStudioReadySettingsCatalogsAsync(baseline,a,b.Id,c.Id);
            await VerifyStudioResourceReviewAsync(Path.GetDirectoryName(project.ProjectFilePath)!,a);
            await VerifyStudioAnimationSourceCatalogsAsync(Path.GetDirectoryName(project.ProjectFilePath)!);
            await VerifyStudioColliderOverviewAsync(a);
            await VerifyStudioSelectionReviewsAsync(baseline,a);
            await VerifyStudioObjectLayersAsync(a);
            await VerifyStudioPrefabReviewsAsync(baseline,a);
            await VerifyStudioGameAuthoringAsync(baseline,root);
            await VerifyStudioProjectMaintenanceAsync(_currentProject!,baseline,a,root);
            await VerifyStudioRecoveryAsync(_currentProject!,baseline,root);
            await VerifyStudioGraphReviewWindowsAsync(_currentProject!,baseline);
            await VerifyStudioCodeNavigationAsync();
            await VerifyStudioMechanicPreviewsAsync(baseline);
            await VerifyStudioMechanicExamplesAsync(baseline);
            await VerifyStudioEconomyPuzzleExamplesAsync(baseline);
            await VerifyStudioCraftDialogueExamplesAsync(baseline,root);
            await VerifyStudioRecipeSearchAsync(baseline);
            await VerifyStudioMotionSoundChoicesAsync(baseline);
            await VerifyStudioGroupEffectRemovalAsync(baseline);
            await VerifyStudioGroupFormationAsync(baseline,a.Id,b.Id,c.Id);Unchanged();
            await VerifyStudioGroupColliderRemovalAsync(baseline,a.Id,b.Id,c.Id);Unchanged();
            await VerifyStudioGroupAnimationRemovalAsync(baseline,Path.GetDirectoryName(project.ProjectFilePath)!);Unchanged();
        }
        finally
        {
            _fixedObjects.Remove(a.Id);
            ApplyPanelProfile(layout);
            RefreshHierarchy(a.Id);
        }
        await VerifyStudioGroupBindingRemovalAsync(root);
        await VerifyStudioRoomLayoutAsync(root);
        await VerifyStudioSpriteBatchLayoutAsync(root);
        await VerifyStudioSceneOverviewAsync(root);
        await VerifyStudioAnimationGraphProtectionAsync(root);
    }

    /// <summary>Refuse broken authored animation links from the real inspector and keep the timeline draft editable.</summary>
    private async Task VerifyStudioAnimationGraphProtectionAsync(DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
        var project=await _projectService.CreateAsync(root.FullName,"Связи анимации");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string frame=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle),second=PrototypeShapeAsset.Create(directory,PrototypeShape.Square);
        Guid clipId=Guid.NewGuid(),freeId=Guid.NewGuid(),markerId=Guid.NewGuid();
        var marker=new AnimationFrameMarker(markerId,"Контакт");
        var clip=new SceneSpriteAnimation([frame,second],12,false,Markers:[marker,null]);
        var library=new SceneAnimationLibrary(clipId,[new(clipId,"Действие",clip),new(freeId,"Свободная",new([frame],10,true))]);
        var actor=library.Write(ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Персонаж"},frame));
        scene=scene with{Entities=[actor]};await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Animation links",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene),
            animationMarkers:ProjectService.GraphAnimationMarkers(scene));
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid completion=draft.AddNode(GraphNodeTypes.AnimationCompleted,40,220);
        draft.SetProperties(completion,"",actor.Id,0,animationClipId:clipId);draft.Connect(completion,"out",end);
        Guid mark=draft.AddNode(GraphNodeTypes.AnimationMarker,40,400);
        draft.SetProperties(mark,"",actor.Id,0,animationMarkerId:markerId);draft.Connect(mark,"out",end);
        await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var graph=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Animation graph unavailable.");
        await ShowProjectAsync(project);RefreshHierarchy(actor.Id);
        var baseline=_currentScene!;byte[] bytes=File.ReadAllBytes(baseline.SceneFilePath);
        SceneAnimationLibrary Current()=>SceneAnimationLibrary.Read(_currentScene!.Entities.Single(e=>e.Id==actor.Id))!;
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(bytes))
                throw new Exception("Refused animation edit changed scene or history.");
        }
        AnimationFrameList.SelectedIndex=0;Click(RemoveAnimationFrame);
        await Until(()=>!_confirming&&StatusText.Text?.Contains(marker.Name)==true,"Referenced marker removal was not refused.");
        Unchanged();
        Click(ClearAnimation);
        await Until(()=>!_confirming&&StatusText.Text?.Contains("Действие")==true||
            !_confirming&&StatusText.Text?.Contains(marker.Name)==true,"Referenced clip removal was not refused.");
        Unchanged();
        AnimationLoop.IsChecked=true;Click(ApplyAnimation);
        await Until(()=>!_confirming&&StatusText.Text==EditorLocalization.Format("AnimationEditLinkedCompletion","Действие"),
            "Looping a completion event was not refused.");
        Unchanged();
        AnimationLoop.IsChecked=false;
        AnimationFrameList.SelectedIndex=0;Click(EditAnimationTimeline);
        await Until(()=>OwnedWindows.OfType<AnimationPreviewWindow>().Any(w=>w.IsVisible),"Timeline did not open.");
        var timeline=OwnedWindows.OfType<AnimationPreviewWindow>().Single(w=>w.IsVisible);
        try
        {
            var rate=Field<NumericUpDown>(timeline,"AnimationTimelineFps");
            var apply=Field<Button>(timeline,"AnimationTimelineApply");
            var issue=Field<TextBlock>(timeline,"AnimationTimelineApplyIssue");
            rate.Value=15;Click(Field<Button>(timeline,"AnimationTimelineRemoveMarker"));Click(apply);
            await Until(()=>issue.IsVisible&&issue.Text?.Contains(marker.Name)==true&&apply.IsEnabled,
                "Timeline closed or lost the draft after refusing marker removal.");
            if(!timeline.IsVisible||rate.Value!=15||Field<Button>(timeline,"AnimationTimelineRemoveMarker").IsEnabled)
                throw new Exception("Timeline refusal changed local draft.");
            Unchanged();await Task.Delay(100);CaptureTestWindow(timeline,"studio-group-dashboard-animation-link-refusal");
            Click(Field<Button>(timeline,"AnimationTimelineUndo"));
            if(rate.Value!=15||issue.IsVisible||!Field<Button>(timeline,"AnimationTimelineRemoveMarker").IsEnabled)
                throw new Exception("Timeline Undo did not restore the linked marker while keeping speed.");
            Click(apply);await Until(()=>!timeline.IsVisible&&!ReferenceEquals(baseline,_currentScene),"Corrected timeline did not apply.");
        }
        finally{if(timeline.IsVisible)timeline.Close(null);}
        if(Current().Find(clipId)?.Clip.FramesPerSecond!=15||Current().Find(clipId)?.Clip.MarkerAt(0)?.Id!=markerId||
            !UndoMenu.IsEnabled||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest||
            !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(bytes))
            throw new Exception("Corrected timeline lost graph identity or wrote files.");
        MoveHistory(false);Unchanged();
        // Another clip of the same object is not protected merely because the object has logic.
        AnimationClipList.SelectedIndex=1;Click(ClearAnimation);
        await Until(()=>!_confirming&&Current().Clips.Length==1,"Unreferenced clip could not be removed.");
        if(Current().DefaultId!=clipId||Current().Default.Clip.MarkerAt(0)?.Id!=markerId||!UndoMenu.IsEnabled)
            throw new Exception("Removing the free clip changed the referenced one.");
        MoveHistory(false);Unchanged();
    }

    /// <summary>Navigate to a free world point or exact object from the actual scene map without touching scene history.</summary>
    private async Task VerifyStudioSceneOverviewAsync(DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task Until(Func<bool> done,string error){for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
        var project=await _projectService.CreateAsync(root.FullName,"Карта сцены");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Стена"},new ForgeTransform2D(200,-100,0,1,1)),new SceneBox2D(32,32));
        var b=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Стена",Enabled=false},new ForgeTransform2D(-220,120,0,1,1));
        var c=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Декор"},new ForgeTransform2D(0,200,0,1,1)),new SceneBox2D(32,32,IsTrigger:true));
        var asset=PrototypeShapeAsset.Create(Path.GetDirectoryName(project.ProjectFilePath)!,PrototypeShape.TerrainBrick);
        var tileMap=new SceneTileMap(32,[new TileCell(-4,2,asset,true),new TileCell(17,0,asset,false,1)]);
        await _projectService.SaveSceneAsync(project,tileMap.Write(scene with{Entities=[a,b,c]}));await ShowProjectAsync(project);
        _hiddenObjects.Add(b.Id);_fixedObjects.Add(b.Id);
        _cameraZoom=1.25;_cameraOffset=new Point(50,-30);RefreshHierarchy(a.Id);
        var before=_currentScene!;byte[] saved=File.ReadAllBytes(before.SceneFilePath);
        var commands=PaletteCommands().ToArray();
        if(FilterPalette(commands,"room layout connected").Single().Category!="PaletteCategoryScene"||
            FilterPalette(commands,"map overview navigate").Single().Category!="PaletteCategoryScene"||
            FilterPalette(commands,"sprite tools brush").Single().Category!="PaletteCategoryScene")
            throw new Exception("New scene tools not discoverable from command search.");
        OnPaletteClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="CommandPaletteWindow"),"Categorized palette missing.");
        var palette=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="CommandPaletteWindow");
        try
        {
            var category=Field<ComboBox>(palette,"CommandPaletteCategory");var search=Field<TextBox>(palette,"CommandPaletteSearch");
            var list=Field<ListBox>(palette,"CommandPaletteResults");
            category.SelectedIndex=2;
            await Until(()=>list.Items.OfType<PaletteEntry>().Any()&&list.Items.OfType<PaletteEntry>().All(x=>x.Category=="PaletteCategoryScene"),"Scene category not exact.");
            search.Text="map overview navigate";
            await Until(()=>list.Items.OfType<PaletteEntry>().Count()==1&&list.Items.OfType<PaletteEntry>().First().Label==EditorLocalization.Get("SceneOverviewTitle"),"Categorized scene map search missing.");
            if(Field<TextBlock>(palette,"CommandPaletteSelectedHelp").Text!=EditorLocalization.Get("PaletteGuideSceneOverviewTitle")||
                Field<TextBlock>(palette,"CommandPaletteSelectionState").Text!=EditorLocalization.Get("PaletteAvailable"))
                throw new Exception("Palette did not explain exact map action.");
            await Until(()=>list.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text==EditorLocalization.Get("SceneOverviewTitle")),"Map command row did not render.");
            await Task.Delay(150);
            CaptureTestWindow(palette,"studio-group-dashboard-command-categories");
            category.SelectedIndex=3;Click(Field<Button>(palette,"CommandPaletteOpen"));
            await Until(()=>list.ItemCount==0&&!Field<Button>(palette,"CommandPaletteOpen").IsEnabled,"Category change retained stale command.");
            if(!palette.IsVisible)throw new Exception("Stale category executed a command.");
            if(Field<TextBlock>(palette,"CommandPaletteSelectionState").Text!="")
                throw new Exception("Empty palette kept the previous command details.");
            category.SelectedIndex=5;search.Text="массовое переименование";
            await Until(()=>list.ItemCount==0&&!Field<Button>(palette,"CommandPaletteOpen").IsEnabled,"Unavailable group command was offered by default.");
            Field<CheckBox>(palette,"CommandPaletteShowUnavailable").IsChecked=true;
            await Until(()=>list.Items.OfType<PaletteEntry>().SingleOrDefault() is {Key:"GroupRenameTitle",Available:false}&&
                Field<TextBlock>(palette,"CommandPaletteSelectionState").Text==EditorLocalization.Get("PaletteNeedsGroup"),"Unavailable group command was not discoverable with a precise requirement.");
            if(Field<TextBlock>(palette,"CommandPaletteSelectedHelp").Text!=EditorLocalization.Get("PaletteGuideGroupRenameTitle"))
                throw new Exception("Unavailable command lost its description.");
            Click(Field<Button>(palette,"CommandPaletteOpen"));
            if(!palette.IsVisible||Field<Button>(palette,"CommandPaletteOpen").IsEnabled)
                throw new Exception("Disabled palette command could execute.");
            await Until(()=>list.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text==EditorLocalization.Get("GroupRenameTitle")),"Unavailable command row did not render.");
            await Task.Delay(150);
            CaptureTestWindow(palette,"studio-group-dashboard-command-guide");
            palette.Close();await Until(()=>!palette.IsVisible&&IsEnabled,"Palette did not close.");
        }
        finally{if(palette.IsVisible)palette.Close();}
        if(!ReferenceEquals(before,_currentScene)||_cameraOffset!=new Point(50,-30)||HasChanges)throw new Exception("Palette filtering modified scene.");
        var review=SceneOverviewPlan.Build(before,_hiddenObjects,_fixedObjects,new Rect(-200,-150,400,300));
        if(review.Points.Length!=3||review.Tiles.Length!=2||review.Tiles.Sum(r=>r.Count)!=2||review.Tiles.Sum(r=>r.Solid)!=1||
            !review.Points.Any(p=>p.Id==b.Id&&p.Hidden&&p.Locked&&!p.Enabled)||
            !review.Tiles.Any(r=>r.Bounds==new Rect(-144,48,32,32)))throw new Exception("Scene map lost object identity, state or negative tile region.");
        var projection=SceneOverviewProjection.Fit(review.World,new Size(600,400));var requested=new Point(125,40);
        var roundTrip=projection.ToWorld(projection.ToMap(requested));
        if(roundTrip is not {} projectedPoint||Math.Abs(projectedPoint.X-requested.X)>1e-8||Math.Abs(projectedPoint.Y-requested.Y)>1e-8)
            throw new Exception("Scene map coordinate projection did not round-trip.");
        async Task<SceneOverviewWindow> Open()
        {
            Click(SceneOverviewButton);
            await Until(()=>OwnedWindows.OfType<SceneOverviewWindow>().Any(w=>w.IsVisible),"Scene map window missing.");
            return OwnedWindows.OfType<SceneOverviewWindow>().Single(w=>w.IsVisible);
        }
        var dialog=await Open();
        try
        {
            var map=Field<SceneOverviewMap>(dialog,"SceneOverviewMap");
            await Until(()=>map.Bounds.Width>100&&map.Bounds.Height>100,"Scene map not laid out.");
            map.Choose(map.Projection.ToMap(requested));await Task.Delay(30);
            if(!Field<Button>(dialog,"SceneOverviewMove").IsEnabled||Field<Button>(dialog,"SceneOverviewSelect").IsEnabled||
                _cameraOffset!=new Point(50,-30)||!ReferenceEquals(before,_currentScene))
                throw new Exception("Free map destination mutated the viewport before approval.");
            CaptureTestWindow(dialog,"studio-group-dashboard-scene-overview");
            Click(Field<Button>(dialog,"SceneOverviewMove"));
            await Until(()=>!_confirming&&!dialog.IsVisible,"Map camera action did not finish.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        if(Math.Abs(_cameraOffset.X+requested.X*_cameraZoom)>1e-8||Math.Abs(_cameraOffset.Y+requested.Y*_cameraZoom)>1e-8||
            _cameraZoom!=1.25||_selectedEntityId!=a.Id||!ReferenceEquals(before,_currentScene)||HasChanges)
            throw new Exception("Map free navigation changed selection, zoom or history.");
        dialog=await Open();
        try
        {
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=2;
            Field<TextBox>(dialog,"SceneOverviewSearch").Text=b.Id.ToString("D");
            var list=Field<ListBox>(dialog,"SceneOverviewObjects");
            await Until(()=>list.Items.OfType<SceneOverviewPoint>().Select(p=>p.Id).SequenceEqual(new[]{b.Id}),"Map exact UUID search or hidden filter failed.");
            list.SelectedIndex=0;await Task.Delay(30);
            if(!Field<Button>(dialog,"SceneOverviewSelect").IsEnabled)throw new Exception("Map exact object selection not available.");
            CaptureTestWindow(dialog,"studio-group-dashboard-scene-overview-hidden");
            Click(Field<Button>(dialog,"SceneOverviewSelect"));
            await Until(()=>!_confirming&&!dialog.IsVisible,"Map exact selection did not finish.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        if(_selectedEntityId!=b.Id||_cameraOffset!=new Point(275,-150)||_cameraZoom!=1.25||!_hiddenObjects.Contains(b.Id)||!_fixedObjects.Contains(b.Id)||
            !ReferenceEquals(before,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||HasChanges||UndoMenu.IsEnabled)
            throw new Exception("Map navigation changed object protection, zoom, source or scene history.");
        dialog=await Open();
        try
        {
            Field<TextBox>(dialog,"SceneOverviewSearch").Text="Нет такого объекта";Click(Field<Button>(dialog,"SceneOverviewMove"));
            if(!dialog.IsVisible)throw new Exception("Stale filtered map destination closed the window.");
            await Until(()=>!Field<Button>(dialog,"SceneOverviewMove").IsEnabled&&!Field<Button>(dialog,"SceneOverviewSelect").IsEnabled,"Map retained a filtered-out target.");
            Click(Field<Button>(dialog,"SceneOverviewCancel"));
            await Until(()=>!_confirming&&!dialog.IsVisible,"Map cancel did not finish.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        if(_cameraOffset!=new Point(275,-150)||_selectedEntityId!=b.Id||HasChanges)throw new Exception("Map cancel changed navigation.");
        dialog=await Open();
        try
        {
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=1;
            Field<CheckBox>(dialog,"SceneOverviewRegionMode").IsChecked=true;
            var map=Field<SceneOverviewMap>(dialog,"SceneOverviewMap");
            await Until(()=>map.RegionMode&&map.Bounds.Width>100,"Region mode not ready.");
            var area=new Rect(-10,-120,250,350);
            map.ChooseRegion(map.Projection.ToMap(area.TopLeft),map.Projection.ToMap(area.BottomRight));
            var select=Field<Button>(dialog,"SceneOverviewSelect");
            await Until(()=>select.IsEnabled&&Equals(select.Content,EditorLocalization.Format("SceneOverviewSelectRegion",2)),"Region did not select exact shown object origins.");
            var regionList=Field<ListBox>(dialog,"SceneOverviewObjects");
            await Until(()=>regionList.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==a.Name&&x.IsEffectivelyVisible)&&
                regionList.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==c.Name&&x.IsEffectivelyVisible),
                "Filtered scene map objects not visible.");
            CaptureTestWindow(dialog,"studio-group-dashboard-scene-overview-region");
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=2;Click(select);
            await Until(()=>!select.IsEnabled&&dialog.IsVisible,"Region retained stale group after filter change.");
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=1;
            await Until(()=>select.IsEnabled,"Region did not restore filtered selection.");
            Click(select);await Until(()=>!_confirming&&!dialog.IsVisible,"Region navigation did not finish.");
            if(!SelectedIds().ToHashSet().SetEquals(new[]{a.Id,c.Id})||
                Math.Abs(_cameraOffset.X+area.Center.X*_cameraZoom)>1e-8||Math.Abs(_cameraOffset.Y+area.Center.Y*_cameraZoom)>1e-8||
                _cameraZoom!=1.25||!ReferenceEquals(before,_currentScene)||!_hiddenObjects.Contains(b.Id)||!_fixedObjects.Contains(b.Id)||HasChanges)
                throw new Exception("Region selection changed scene, protections or camera zoom.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        var selectedBefore=SelectedIds().ToHashSet();
        // Fitting the reviewed region changes only working-view scale and centre.
        var fitArea=new Rect(-10,-120,250,350);
        double expectedZoom=Math.Clamp(Math.Min(Math.Max(1,SceneCanvas.Bounds.Width-48)/fitArea.Width,
            Math.Max(1,SceneCanvas.Bounds.Height-48)/fitArea.Height),.01,4);
        dialog=await Open();
        try
        {
            Field<CheckBox>(dialog,"SceneOverviewRegionMode").IsChecked=true;
            var map=Field<SceneOverviewMap>(dialog,"SceneOverviewMap");
            await Until(()=>map.RegionMode&&map.Bounds.Width>100,"Region fit not ready.");
            map.ChooseRegion(map.Projection.ToMap(fitArea.TopLeft),map.Projection.ToMap(fitArea.BottomRight));
            var fit=Field<Button>(dialog,"SceneOverviewFit");
            await Until(()=>Equals(fit.Content,EditorLocalization.Get("SceneOverviewFitRegion")),"Fit command not context-aware.");
            Click(fit);await Until(()=>!_confirming&&!dialog.IsVisible,"Fit region did not finish.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        if(Math.Abs(_cameraZoom-expectedZoom)>1e-8||Math.Abs(_cameraOffset.X+fitArea.Center.X*_cameraZoom)>1e-8||
            Math.Abs(_cameraOffset.Y+fitArea.Center.Y*_cameraZoom)>1e-8||!SelectedIds().ToHashSet().SetEquals(selectedBefore)||HasChanges)
            throw new Exception("Fit region changed exact selection or history; wrong working-view geometry.");
        string? storedRoot=_viewportBookmarksTestRoot;
        _viewportBookmarksTestRoot=Path.Combine(root.FullName,"MapNavigationBookmarks");
        try
        {
            var store=CurrentBookmarkStore(project.ProjectId);var bookmark=new ViewportBookmark(Guid.NewGuid(),before.SceneId,"Площадь",350,-125,.75);
            var viewSnapshot=store.Add(store.Read(),bookmark);
            viewSnapshot=store.Add(viewSnapshot,bookmark with{Id=Guid.NewGuid(),SceneId=Guid.NewGuid(),Name="Другая сцена"});
            dialog=await Open();
            try
            {
                Field<Expander>(dialog,"SceneOverviewExactNavigation").IsExpanded=true;
                var x=Field<TextBox>(dialog,"SceneOverviewExactX");var y=Field<TextBox>(dialog,"SceneOverviewExactY");
                var go=Field<Button>(dialog,"SceneOverviewExactGo");x.Text="NaN";
                await Until(()=>!go.IsEnabled,"Map allowed non-finite exact coordinates.");
                x.Text="-925,5";y.Text="713.25";
                await Until(()=>go.IsEnabled&&Field<TextBlock>(dialog,"SceneOverviewExactStatus").Text==EditorLocalization.Get("SceneOverviewExactOutside"),"Exact map navigation failed to review outside point.");
                if(!Field<ComboBox>(dialog,"SceneOverviewBookmarks").Items.OfType<ViewportBookmark>().SequenceEqual(new[]{bookmark}))
                    throw new Exception("Map bookmark catalog included a different scene.");
                CaptureTestWindow(dialog,"studio-group-dashboard-map-exact");
                Click(go);await Until(()=>!_confirming&&!dialog.IsVisible,"Exact map navigation did not finish.");
            }
            finally{if(dialog.IsVisible)dialog.Close(null);}
            if(_cameraOffset!=new Point(925.5*_cameraZoom,-713.25*_cameraZoom)||Math.Abs(_cameraZoom-expectedZoom)>1e-8||
                !SelectedIds().ToHashSet().SetEquals(selectedBefore)||HasChanges)throw new Exception("Exact map coordinates unexpectedly changed scale or group.");
            dialog=await Open();
            try
            {
                Field<Expander>(dialog,"SceneOverviewExactNavigation").IsExpanded=true;
                var list=Field<ComboBox>(dialog,"SceneOverviewBookmarks");list.SelectedIndex=0;
                var go=Field<Button>(dialog,"SceneOverviewBookmarkGo");
                await Until(()=>go.IsEnabled,"Map bookmark recall not available.");Click(go);
                await Until(()=>!_confirming&&!dialog.IsVisible,"Map bookmark recall did not finish.");
            }
            finally{if(dialog.IsVisible)dialog.Close(null);}
            if(_cameraZoom!=.75||_cameraOffset!=new Point(-262.5,93.75)||!SelectedIds().ToHashSet().SetEquals(selectedBefore)||
                !ReferenceEquals(before,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||HasChanges||
                store.Read().Digest!=viewSnapshot.Digest)throw new Exception("Map bookmark recall changed source scene, group or saved views.");
        }
        finally{_viewportBookmarksTestRoot=storedRoot;}
        dialog=await Open();
        try
        {
            var role=Field<ComboBox>(dialog,"SceneOverviewRole");
            var list=Field<ListBox>(dialog,"SceneOverviewObjects");
            var selectFound=Field<Button>(dialog,"SceneOverviewSelectFound");
            role.SelectedIndex=Array.IndexOf(Enum.GetValues<SceneOverviewRole>(),SceneOverviewRole.Trigger);
            await Until(()=>list.Items.OfType<SceneOverviewPoint>().Select(p=>p.Id).SequenceEqual(new[]{c.Id})&&selectFound.IsEnabled,"Map trigger filter was not exact.");
            await Task.Delay(100);CaptureTestWindow(dialog,"studio-group-dashboard-map-trigger-filter");
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=2;Click(selectFound);
            await Until(()=>!selectFound.IsEnabled&&dialog.IsVisible,"Map role selection executed stale result.");
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=1;role.SelectedIndex=0;
            Field<ComboBox>(dialog,"SceneOverviewFilter").SelectedIndex=4;
            await Until(()=>list.Items.OfType<SceneOverviewPoint>().Select(p=>p.Id).SequenceEqual(new[]{a.Id,c.Id})&&selectFound.IsEnabled,"Map collider filter lost exact authored roles.");
            await Task.Delay(100);CaptureTestWindow(dialog,"studio-group-dashboard-map-role-filter");
            Click(selectFound);await Until(()=>!_confirming&&!dialog.IsVisible,"Map filtered group selection did not finish.");
            if(!SelectedIds().ToHashSet().SetEquals(new[]{a.Id,c.Id})||_cameraZoom!=.75||_cameraOffset!=new Point(-75,-37.5)||
                !ReferenceEquals(before,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||HasChanges||
                !_hiddenObjects.Contains(b.Id)||!_fixedObjects.Contains(b.Id))
                throw new Exception("Map batch role selection modified scene or protections.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}

    }

    /// <summary>Review real sprite thumbnails, ordered basket and exact colliders in the actual resource creation workflow.</summary>
    private async Task VerifyStudioSpriteBatchLayoutAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task Until(Func<bool> done,string error){for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
        var project=await _projectService.CreateAsync(root.FullName,"Размещение спрайтов");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string square=PrototypeShapeAsset.Create(directory,PrototypeShape.Square),circle=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle),
            diamond=PrototypeShapeAsset.Create(directory,PrototypeShape.Diamond);
        var assets=new[]{square,diamond,circle};
        byte[][] sourceBytes=assets.Select(path=>File.ReadAllBytes(Path.Combine(directory,path.Replace('/',Path.DirectorySeparatorChar)))).ToArray();
        var existing=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Декор"},new ForgeTransform2D(-300,0,0,1,1));
        await _projectService.SaveSceneAsync(project,scene with{Entities=[existing]});await ShowProjectAsync(project);
        var before=_currentScene!;byte[] saved=File.ReadAllBytes(before.SceneFilePath);
        OnFloatingResourceBrowserClick(this,new RoutedEventArgs());
        await Until(()=>_floatingResourceBrowser is {IsVisible:true},"Sprite batch resource browser unavailable.");
        var browser=_floatingResourceBrowser!;
        Task? operation=null;SpriteBatchLayoutWindow? dialog=null;SpriteBatchRow[] reviewed=[];
        try
        {
            await browser.Browser.LocateAsync(ProjectResourceKind.Sprite,square);
            await Until(()=>browser.Browser.Selected?.RelativePath==square,"Sprite batch exact source missing after catalog load.");
            var entry=browser.Browser.Selected!;
            var thin=new SpriteBatchAsset(entry,"fixture",new PixelSize(8192,1));
            try
            {
                _=SpriteBatchLayout.Build(before,new SpriteBatchRequest([entry],1,0,0,0,true),[thin]);
                throw new Exception("Invalid thin sprite collider was accepted.");
            }
            catch(InvalidDataException){}
            operation=browser.Browser.CreateSpriteBatch!(entry);
            await Until(()=>browser.OwnedWindows.OfType<SpriteBatchLayoutWindow>().Any(w=>w.IsVisible),"Sprite batch dialog missing.");
            dialog=browser.OwnedWindows.OfType<SpriteBatchLayoutWindow>().Single(w=>w.IsVisible);
            var search=Field<TextBox>(dialog,"BatchSpriteSearch");
            var addAll=Field<Button>(dialog,"BatchSpriteAddAll");
            search.Text=Path.GetFileName(circle);await Task.Delay(50);Click(addAll);
            search.Text=Path.GetFileName(diamond);await Task.Delay(50);Click(addAll);
            var basket=Field<ListBox>(dialog,"BatchSpriteBasket");
            var diamondEntry=basket.Items.OfType<ProjectResourceEntry>().Single(e=>e.RelativePath==diamond);
            basket.SelectedItems!.Clear();basket.SelectedItems.Add(diamondEntry);Click(Field<Button>(dialog,"BatchSpriteUp"));
            if(!basket.Items.OfType<ProjectResourceEntry>().Select(e=>e.RelativePath).SequenceEqual(assets))
                throw new Exception("Sprite batch move changed exact ordered basket.");
            search.Text="Нет такого файла";await Task.Delay(35);
            if(!basket.Items.OfType<ProjectResourceEntry>().Select(e=>e.RelativePath).SequenceEqual(assets))
                throw new Exception("Sprite batch filtering lost chosen paths.");
            Field<TextBox>(dialog,"BatchSpriteColumns").Text="2";Field<TextBox>(dialog,"BatchSpriteGap").Text="12";
            Field<TextBox>(dialog,"BatchSpriteX").Text="0";Field<TextBox>(dialog,"BatchSpriteY").Text="0";
            Field<CheckBox>(dialog,"BatchSpriteCollider").IsChecked=true;
            var apply=Field<Button>(dialog,"BatchSpriteApply");
            Click(Field<Button>(dialog,"BatchSpriteReview"));
            await Until(()=>apply.IsEnabled,"Sprite batch reviewed plan unavailable.");
            var rows=Field<ListBox>(dialog,"BatchSpriteRows");reviewed=rows.Items.OfType<SpriteBatchRow>().ToArray();
            var preview=Field<Image>(dialog,"BatchSpriteSelectionImage");
            basket.SelectedItems!.Clear();
            basket.SelectedItems.Add(basket.Items.OfType<ProjectResourceEntry>().Single(e=>e.RelativePath==square));
            basket.SelectedItems.Add(basket.Items.OfType<ProjectResourceEntry>().Single(e=>e.RelativePath==circle));
            await Until(()=>preview.Source is not null&&Equals(preview.Tag,circle),"Latest sprite preview lost rapid selection.");
            if(!apply.IsEnabled||!rows.Items.OfType<SpriteBatchRow>().SequenceEqual(reviewed))
                throw new Exception("Browsing a reviewed sprite changed its exact plan.");
            basket.SelectedItems.Clear();basket.SelectedItems.Add(diamondEntry);
            await Until(()=>preview.Source is not null&&Equals(preview.Tag,diamond),"Basket sprite preview did not restore exact selection.");
            var canvas=Field<Canvas>(dialog,"BatchSpriteScheme");rows.SelectedIndex=1;
            var markers=canvas.Children.OfType<Border>().ToArray();
            if(!reviewed.Select(r=>r.Asset.Entry.RelativePath).SequenceEqual(assets)||markers.Length!=3||markers[1].BorderThickness!=new Thickness(2)||
                markers.Any(m=>m.Child is not Grid g||g.Children.OfType<Image>().Single().Source is not Avalonia.Media.Imaging.Bitmap image||
                    image.PixelSize.Width>128||image.PixelSize.Height>128))
                throw new Exception("Sprite batch preview lost real image, exact order or selection.");
            CaptureTestWindow(dialog,"studio-group-dashboard-sprite-batch-layout");
            var resourceAssets=reviewed.Select(r=>r.Asset).ToArray();
            var orderedEntries=resourceAssets.Select(r=>r.Entry).ToArray();
            var rowPlan=SpriteBatchLayout.Build(before,new SpriteBatchRequest(orderedEntries,2,12,0,0,true,SpriteBatchMode.Row),resourceAssets);
            var columnPlan=SpriteBatchLayout.Build(before,new SpriteBatchRequest(orderedEntries,2,12,0,0,true,SpriteBatchMode.Column),resourceAssets);
            var arcPlan=SpriteBatchLayout.Build(before,new SpriteBatchRequest(orderedEntries,2,12,0,0,true,SpriteBatchMode.Arc),resourceAssets);
            if(rowPlan.Rows.Any(r=>r.Transform.PositionY!=0)||columnPlan.Rows.Any(r=>r.Transform.PositionX!=0)||
                rowPlan.Rows[0].Transform.PositionX>=0||columnPlan.Rows[0].Transform.PositionY>=0||
                arcPlan.EffectiveRadius is not double arcRadius||arcRadius<=0||Math.Abs(arcPlan.Rows[0].Transform.PositionY+arcRadius)>1e-8||
                Math.Abs(arcPlan.Rows[1].Transform.PositionX-arcRadius)>1e-8||Math.Abs(arcPlan.Rows[2].Transform.PositionY-arcRadius)>1e-8)
                throw new Exception("Batch row, column or arc formation did not preserve order and centre.");
            var mode=Field<ComboBox>(dialog,"BatchSpriteMode");mode.SelectedIndex=(int)SpriteBatchMode.Ring;
            await Until(()=>!apply.IsEnabled,"Changing formation retained a stale reviewed plan.");
            Field<TextBox>(dialog,"BatchSpriteRadius").Text="1";await Task.Delay(40);Click(Field<Button>(dialog,"BatchSpriteReview"));
            await Until(()=>Field<SelectableTextBlock>(dialog,"BatchSpriteReport").Text==EditorLocalization.Get("BatchSpriteRadiusOverlap"),
                "Overlapping batch radius did not report its exact blocker.");
            if(apply.IsEnabled)throw new Exception("Overlapping batch ring could be applied.");
            Field<TextBox>(dialog,"BatchSpriteRadius").Text="0";
            var repeat=Field<TextBox>(dialog,"BatchSpriteRepeat");repeat.Text="11";
            await Until(()=>Field<SelectableTextBlock>(dialog,"BatchSpriteReport").Text==EditorLocalization.Get("BatchSpriteRepeatLimit"),"Repeat size limit missing.");
            if(Field<Button>(dialog,"BatchSpriteReview").IsEnabled||apply.IsEnabled)throw new Exception("Oversized repeated sprite set available.");
            repeat.Text="2";
            Field<TextBox>(dialog,"BatchSpriteStartDegrees").Text="-90";await Task.Delay(40);
            Click(Field<Button>(dialog,"BatchSpriteReview"));
            await Until(()=>apply.IsEnabled,"Automatic batch ring did not review.");
            reviewed=rows.Items.OfType<SpriteBatchRow>().ToArray();rows.SelectedIndex=1;
            double ringRadius=-reviewed[0].Transform.PositionY;
            if(ringRadius<=0||reviewed.Any(r=>Math.Abs(Math.Sqrt(r.Transform.PositionX*r.Transform.PositionX+r.Transform.PositionY*r.Transform.PositionY)-ringRadius)>1e-8)||
                !reviewed.Select(r=>r.Asset.Entry.RelativePath).SequenceEqual(assets.Concat(assets)))
                throw new Exception("Repeated ring lost automatic radius, exact order or centre.");
            var repeatedMarkers=canvas.Children.OfType<Border>().Select(b=>((Grid)b.Child!).Children.OfType<Image>().Single().Source).ToArray();
            if(repeatedMarkers.Length!=6||Enumerable.Range(0,3).Any(i=>!ReferenceEquals(repeatedMarkers[i],repeatedMarkers[i+3]))||
                reviewed.Select(r=>r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=6)
                throw new Exception("Repeat did not reuse unique thumbnails or distinct object names.");
            var friendly=new[]{PrototypeShape.Square,PrototypeShape.Diamond,PrototypeShape.Circle}.Select(shape=>EditorLocalization.Get(PrototypeShapeAsset.NameKey(shape))).ToArray();
            if(!reviewed.Take(3).Select(r=>r.Name).SequenceEqual(friendly)||
                !reviewed.Skip(3).Select(r=>r.Name).SequenceEqual(friendly.Select(name=>name+" (2)"))||
                SpriteBatchLayout.NameStem(reviewed[0].Asset with{Digest=new string('0',64)})!=Path.GetFileNameWithoutExtension(square))
                throw new Exception("Friendly prototype names must be distinct, localized and verified by original bytes.");
            CaptureTestWindow(dialog,"studio-group-dashboard-sprite-batch-ring");

            Click(apply);await operation;
        }
        finally
        {
            if(dialog?.IsVisible==true)dialog.Close(null);
            if(operation is not null)await operation;
            if(browser.IsVisible)browser.Close();
        }
        var after=_currentScene!;
        if(reviewed.Length!=6||after.Entities.Length!=7||!ReferenceEquals(after.Entities[0],before.Entities[0])||
            !after.Entities.Skip(1).Select(ForgeSceneSprite2D.ReadAssetPath).SequenceEqual(assets.Concat(assets))||
            !after.Entities.Skip(1).Select(ForgeSceneTransform2D.Read).SequenceEqual(reviewed.Select(r=>r.Transform))||
            !after.Entities.Skip(1).Select(SceneBox2D.Read).SequenceEqual(reviewed.Select(r=>(SceneBox2D?)new SceneBox2D(r.Marker.Width,r.Marker.Height)))||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!UndoMenu.IsEnabled||!HasChanges)
            throw new Exception("Sprite batch changed existing objects, reviewed data or history.");
        for(int i=0;i<assets.Length;i++)if(!File.ReadAllBytes(Path.Combine(directory,assets[i].Replace('/',Path.DirectorySeparatorChar))).SequenceEqual(sourceBytes[i]))
            throw new Exception("Sprite batch modified source sprites.");
        MoveHistory(false);if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges)throw new Exception("Sprite batch was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Sprite batch redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!_currentScene!.Entities.Skip(1).Select(ForgeSceneSprite2D.ReadAssetPath).SequenceEqual(assets.Concat(assets))||
            !_currentScene.Entities.Skip(1).Select(SceneBox2D.Read).SequenceEqual(reviewed.Select(r=>(SceneBox2D?)new SceneBox2D(r.Marker.Width,r.Marker.Height))))
            throw new Exception("Sprite batch exact sprite and collider data changed after reopening.");
        // The viewport uses the same source and tool state even with the resource rail closed.
        RefreshSpriteAssets(square,false); await Task.Delay(80);
        if(!PlaceSpriteButton.IsEnabled||!CanOpenViewportAuthoringTools())throw new Exception("Viewport sprite source not available.");
        var stable=_currentScene;byte[] stableBytes=File.ReadAllBytes(stable!.SceneFilePath);
        MenuItem Command(ContextMenu menu,string key)=>menu.Items.OfType<MenuItem>().Single(x=>Equals(x.Tag,key));
        void Invoke(MenuItem item)=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Click(StudioSpriteTools);await Task.Delay(80);
        var tools=StudioSpriteTools.ContextMenu??throw new Exception("Viewport sprite tools menu missing.");
        if(!tools.IsOpen||!Command(tools,"PlaceSprite").IsEnabled||!Command(tools,"StudioSpriteStamp").IsEnabled||
            !Command(tools,"StudioSpriteSource").Header!.ToString()!.Contains(Path.GetFileName(square)))throw new Exception("Viewport tools lost exact source or actions.");
        CaptureEditorView("studio-group-dashboard-viewport-sprite-tools");
        var stale=Command(tools,"PaintSprite");tools.Close();RefreshSpriteAssets(diamond,false);Invoke(stale);
        if(_placementAsset is not null)throw new Exception("A stale menu armed a different sprite.");
        Click(StudioSpriteTools);tools=StudioSpriteTools.ContextMenu!;StampColliderInput.IsChecked=false;
        Invoke(Command(tools,"StudioSpriteCollider"));tools.Close();
        if(StampColliderInput.IsChecked!=true)throw new Exception("Viewport collider selection not synchronized.");
        Click(StudioSpriteTools);tools=StudioSpriteTools.ContextMenu!;
        var shape=Command(tools,"StudioSpriteStamp").Items.OfType<MenuItem>().Single(x=>Equals(x.Tag,"StampShapeLine"));Invoke(shape);tools.Close();
        await Task.Delay(80);
        if(!_stampMode||_stampShape!=SceneStampShape.Line||!_stampCollider||_placementAsset!=diamond||!StudioCancelPlacement.IsVisible)
            throw new Exception("Viewport stamp did not arm exact selected sprite, shape and collider.");
        Click(StudioCancelPlacement);await Task.Delay(40);
        if(_placementAsset is not null||_stampMode||StudioCancelPlacement.IsVisible||!ReferenceEquals(stable,_currentScene)||
            !File.ReadAllBytes(stable.SceneFilePath).SequenceEqual(stableBytes)||HasChanges)
            throw new Exception("Viewport cancel changed source, scene or save state.");
        RefreshSpriteAssets(null,false);Click(StudioSpriteTools);tools=StudioSpriteTools.ContextMenu!;
        if(Command(tools,"PlaceSprite").IsEnabled||!Command(tools,"PickSprite").IsEnabled)
            throw new Exception("Viewport source-free tools were not correctly gated.");
        Invoke(Command(tools,"StudioSpriteChoose"));tools.Close();
        await Until(()=>_floatingResourceBrowser is {IsVisible:true},"Viewport sprite picker did not open resources.");
        var picker=_floatingResourceBrowser!;
        if(picker.Browser.State.Kind!=ProjectResourceKind.Sprite)throw new Exception("Viewport sprite picker opened the wrong resource category.");
        picker.Close();await Task.Delay(40);
        Click(StudioSpriteTools);tools=StudioSpriteTools.ContextMenu!;
        Invoke(Command(tools,"PickSprite"));tools.Close();await Task.Delay(40);
        if(!_spritePickerMode||!StudioCancelPlacement.IsVisible)throw new Exception("Viewport picker not armed.");
        Click(StudioCancelPlacement);
        if(_spritePickerMode||HasChanges||!ReferenceEquals(stable,_currentScene))throw new Exception("Viewport picker cancel changed scene.");
        Click(StudioCreateActions);var create=StudioCreateActions.ContextMenu!;
        if(!Command(create,"BatchSpriteTitle").IsEnabled)throw new Exception("Direct sprite placement missing from creation menu.");
        _spriteBatchTemplatesTestRoot=Path.Combine(root.FullName,"sprite-templates-"+Guid.NewGuid().ToString("N"));
        Invoke(Command(create,"BatchSpriteTitle"));create.Close();
        await Until(()=>OwnedWindows.OfType<SpriteBatchLayoutWindow>().Any(w=>w.IsVisible),"Direct source-free sprite placement missing.");
        var direct=OwnedWindows.OfType<SpriteBatchLayoutWindow>().Single(w=>w.IsVisible);
        try
        {
            if(Field<ListBox>(direct,"BatchSpriteBasket").ItemCount!=0||Field<Button>(direct,"BatchSpriteReview").IsEnabled)
                throw new Exception("Direct sprite placement guessed an initial source.");
            Field<TextBox>(direct,"BatchSpriteSearch").Text=Path.GetFileName(square);
            await Until(()=>Field<ListBox>(direct,"BatchSpriteAvailable").ItemCount==1,"Direct sprite catalog search failed.");
            var available=Field<ListBox>(direct,"BatchSpriteAvailable");
            available.SelectedIndex=0;
            var spritePreview=Field<Image>(direct,"BatchSpriteSelectionImage");
            await Until(()=>spritePreview.Source is not null&&Equals(spritePreview.Tag,square),"Exact selected sprite preview failed.");
            if(Field<TextBlock>(direct,"BatchSpriteSelectionTitle").Text!=EditorLocalization.Get(PrototypeShapeAsset.NameKey(PrototypeShape.Square))||
                Field<Button>(direct,"BatchSpriteApply").IsEnabled||Field<ListBox>(direct,"BatchSpriteBasket").ItemCount!=0)
                throw new Exception("Visual source preview lost the verified readable name or modified the basket.");
            CaptureTestWindow(direct,"studio-group-dashboard-sprite-selection");
            Click(Field<Button>(direct,"BatchSpriteAddAll"));
            Field<TextBox>(direct,"BatchSpriteRepeat").Text="4";
            Field<ComboBox>(direct,"BatchSpriteMode").SelectedIndex=(int)SpriteBatchMode.Row;
            await Until(()=>Field<Button>(direct,"BatchSpriteReview").IsEnabled,"Direct repeated placement not reviewable.");
            Click(Field<Button>(direct,"BatchSpriteReview"));
            await Until(()=>Field<Button>(direct,"BatchSpriteApply").IsEnabled,"Direct repeated placement review failed.");
            if(Field<ListBox>(direct,"BatchSpriteRows").Items.OfType<SpriteBatchRow>().Count(r=>r.Asset.Entry.RelativePath==square)!=4)
                throw new Exception("Direct review lost repeated source identity.");
            CaptureTestWindow(direct,"studio-group-dashboard-sprite-repeat-direct");
            var centerX=Field<TextBox>(direct,"BatchSpriteX");var centerY=Field<TextBox>(direct,"BatchSpriteY");
            async Task<SpriteBatchTemplatesWindow> OpenSets()
            {
                await Until(()=>Field<Button>(direct,"BatchSpriteMySets").IsEnabled,"Saved-set action not ready.");
                Click(Field<Button>(direct,"BatchSpriteMySets"));
                await Until(()=>direct.OwnedWindows.OfType<SpriteBatchTemplatesWindow>().Any(w=>w.IsVisible),"Saved sprite-set window did not open.");
                return direct.OwnedWindows.OfType<SpriteBatchTemplatesWindow>().Single(w=>w.IsVisible);
            }
            var sets=await OpenSets();
            try
            {
                Field<TextBox>(sets,"SpriteBatchTemplateName").Text="Ряд квадратов";
                await Until(()=>Field<Button>(sets,"SpriteBatchTemplateSave").IsEnabled,"Reviewed sprite set not saveable.");
                Click(Field<Button>(sets,"SpriteBatchTemplateSave"));
                var savedList=Field<ListBox>(sets,"SpriteBatchTemplateList");
                await Until(()=>savedList.SelectedItem is SpriteBatchTemplate,"Saved sprite set not selected.");
                var savedTemplate=(SpriteBatchTemplate)savedList.SelectedItem!;
                if(!savedTemplate.Paths.SequenceEqual(new[]{square})||savedTemplate.Mode!=SpriteBatchMode.Row||savedTemplate.Repeat!=4||
                    savedTemplate.Resolve(Array.Empty<ProjectResourceEntry>()) is not null)
                    throw new Exception("Saved sprite arrangement lost exact path, count, shape or missing asset guard.");
                Field<TextBox>(sets,"SpriteBatchTemplateName").Text="ряд квадратов";
                await Until(()=>!Field<Button>(sets,"SpriteBatchTemplateSave").IsEnabled,"Duplicate set name could overwrite.");
                await Until(()=>savedList.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==savedTemplate.Name&&x.IsEffectivelyVisible)&&
                    Field<ListBox>(sets,"SpriteBatchTemplatePaths").GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==square&&x.IsEffectivelyVisible),
                    "Saved sprite arrangement name or path not rendered.");
                await Task.Delay(150);
                CaptureTestWindow(sets,"studio-group-dashboard-sprite-set");
                Click(Field<Button>(sets,"SpriteBatchTemplateClose"));
                await Until(()=>!sets.IsVisible,"Saved-set dialog did not close.");
            }
            finally{if(sets.IsVisible)sets.Close(null);}
            if(!Field<Button>(direct,"BatchSpriteApply").IsEnabled)
                throw new Exception("Saving an editor preset invalidated the reviewed placement.");
            Click(Field<Button>(direct,"BatchSpriteClear"));
            centerX.Text="137";centerY.Text="-88";
            Field<TextBox>(direct,"BatchSpriteRepeat").Text="1";Field<ComboBox>(direct,"BatchSpriteMode").SelectedIndex=(int)SpriteBatchMode.Grid;
            sets=await OpenSets();
            try
            {
                var savedList=Field<ListBox>(sets,"SpriteBatchTemplateList");
                savedList.SelectedIndex=0;
                await Until(()=>Field<Button>(sets,"SpriteBatchTemplateUse").IsEnabled,"Saved set could not be restored.");
                Click(Field<Button>(sets,"SpriteBatchTemplateUse"));
                await Until(()=>!sets.IsVisible&&Field<ListBox>(direct,"BatchSpriteBasket").ItemCount==1,"Saved set did not restore the basket.");
            }
            finally{if(sets.IsVisible)sets.Close(null);}
            if(centerX.Text!="137"||centerY.Text!="-88"||Field<TextBox>(direct,"BatchSpriteRepeat").Text!="4"||
                Field<ComboBox>(direct,"BatchSpriteMode").SelectedIndex!=(int)SpriteBatchMode.Row||Field<Button>(direct,"BatchSpriteApply").IsEnabled||
                Field<ListBox>(direct,"BatchSpriteBasket").Items.OfType<ProjectResourceEntry>().Single().RelativePath!=square)
                throw new Exception("Restored template changed centre, lost ordered paths or reused old approval.");
            await Until(()=>Field<Button>(direct,"BatchSpriteReview").IsEnabled,"Restored set review button disabled.");
            Click(Field<Button>(direct,"BatchSpriteReview"));
            try{await Until(()=>Field<Button>(direct,"BatchSpriteApply").IsEnabled,"Restored set not reviewable at new centre.");}
            catch(Exception error){throw new Exception("Restored set review: "+Field<SelectableTextBlock>(direct,"BatchSpriteReport").Text,error);}
            var restored=Field<ListBox>(direct,"BatchSpriteRows").Items.OfType<SpriteBatchRow>().ToArray();
            if(restored.Length!=4||restored.Any(r=>r.Asset.Entry.RelativePath!=square||r.Transform.PositionY!=-88)||
                Math.Abs(restored.Average(r=>r.Transform.PositionX)-137)>1e-8)
                throw new Exception("Restored set did not preserve exact formation at new centre.");
            sets=await OpenSets();
            try
            {
                Field<ListBox>(sets,"SpriteBatchTemplateList").SelectedIndex=0;
                await Until(()=>Field<Button>(sets,"SpriteBatchTemplateRemove").IsEnabled,"Saved set not removable.");
                Click(Field<Button>(sets,"SpriteBatchTemplateRemove"));
                await Until(()=>Field<ListBox>(sets,"SpriteBatchTemplateList").ItemCount==0,"Saved set removal failed.");
                Click(Field<Button>(sets,"SpriteBatchTemplateClose"));
                await Until(()=>!sets.IsVisible,"Saved set removal dialog stuck.");
            }
            finally{if(sets.IsVisible)sets.Close(null);}
            if(!Field<Button>(direct,"BatchSpriteApply").IsEnabled||Field<ListBox>(direct,"BatchSpriteRows").Items.OfType<SpriteBatchRow>().Count()!=4)
                throw new Exception("Removing saved set affected current placement.");
            Click(Field<Button>(direct,"BatchSpriteCancel"));
            await Until(()=>!_confirming&&!direct.IsVisible,"Direct placement cancel did not return.");
        }
        finally{if(direct.IsVisible)direct.Close(null);_spriteBatchTemplatesTestRoot=null;}
        if(!ReferenceEquals(stable,_currentScene)||!File.ReadAllBytes(stable.SceneFilePath).SequenceEqual(stableBytes)||HasChanges)
            throw new Exception("Direct sprite preview changed scene or source before confirmation.");
        RefreshHierarchy();await Task.Delay(45);
        if(!InspectorEmptyActions.IsEffectivelyVisible||!InspectorEmptyCreate.IsEffectivelyVisible||InspectorMaterialRow.IsVisible)
            throw new Exception("Empty inspector shows stale material or lacks authoring actions.");
        CaptureEditorView("studio-group-dashboard-empty-inspector");
        Click(InspectorEmptyCreate);
        var emptyMenu=InspectorEmptyCreate.ContextMenu??throw new Exception("Empty inspector creation menu missing.");
        if(!Command(emptyMenu,"BatchSpriteTitle").IsEnabled||!Command(emptyMenu,"RoomLayoutTitle").IsEnabled)
            throw new Exception("Empty inspector lacks reviewed creation workflows.");
        emptyMenu.Close();
        Click(InspectorEmptyMap);
        await Until(()=>OwnedWindows.OfType<SceneOverviewWindow>().Any(w=>w.IsVisible),"Empty inspector map action missing.");
        var mapDialog=OwnedWindows.OfType<SceneOverviewWindow>().Single(w=>w.IsVisible);
        Click(Field<Button>(mapDialog,"SceneOverviewCancel"));await Until(()=>!_confirming&&!mapDialog.IsVisible,"Empty inspector map cancel failed.");
        RefreshHierarchy(stable.Entities[1].Id);
        if(InspectorEmptyActions.IsVisible||!InspectorMaterialRow.IsVisible)throw new Exception("Object selection did not restore real inspector.");
        InspectorSearch.Text="zz-no-inspector-section";
        await Until(()=>_lastInspectorQuery=="zz-no-inspector-section","Inspector filter not ready.");
        Click(AddParameter);
        var componentMenu=InspectorScrollViewer.ContextMenu??throw new Exception("Component menu missing.");
        var catalogue=componentMenu.Items.OfType<MenuItem>().Single(i=>i.Name=="InspectorComponentCatalog");
        Invoke(catalogue);
        await Until(()=>OwnedWindows.OfType<InspectorComponentCatalogWindow>().Any(w=>w.IsVisible),"Component catalog did not open.");
        var components=OwnedWindows.OfType<InspectorComponentCatalogWindow>().Single(w=>w.IsVisible);
        try
        {
            var query=Field<TextBox>(components,"ComponentCatalogSearch");var actions=Field<ListBox>(components,"ComponentCatalogRows");
            var open=Field<Button>(components,"ComponentCatalogOpen");
            var componentState=Field<ComboBox>(components,"ComponentCatalogState");
            componentState.SelectedIndex=1;
            await Until(()=>actions.Items.OfType<InspectorComponentChoice>().Any(x=>x.Key=="HeadingTransform")&&
                actions.Items.OfType<InspectorComponentChoice>().All(x=>x.State is InspectorComponentState.Core or InspectorComponentState.Configured),
                "Configured component catalogue lost core sections or included missing components.");
            actions.SelectedItem=actions.Items.OfType<InspectorComponentChoice>().Single(x=>x.Key=="HeadingTransform");
            await Until(()=>Field<TextBlock>(components,"ComponentCatalogActualState").Text==EditorLocalization.Get("InspectorComponentStateCore")&&open.IsEnabled,
                "Core section status not exact.");
            componentState.SelectedIndex=2;
            query.Text="zz-no-component";await Until(()=>actions.ItemCount==0&&!open.IsEnabled,"No-result component search accepted an old row.");
            query.Text="интенсивность радиус";
            await Until(()=>actions.Items.OfType<InspectorComponentChoice>().Any(i=>i.Key=="LightHeading"),"Component search did not match actual help text.");
            actions.SelectedItem=actions.Items.OfType<InspectorComponentChoice>().Single(i=>i.Key=="LightHeading");
            await Until(()=>open.IsEnabled&&Field<TextBlock>(components,"ComponentCatalogDescription").Text==EditorLocalization.Get("HelpLightHeading"),"Component purpose preview missing.");
            if(Field<TextBlock>(components,"ComponentCatalogActualState").Text!=EditorLocalization.Get("InspectorComponentStateNotConfigured"))
                throw new Exception("Missing light was presented as an authored component.");
            var favorite=Field<Button>(components,"ComponentCatalogFavorite");var favoritesOnly=Field<CheckBox>(components,"ComponentCatalogFavoritesOnly");
            bool wasFavorite=_openedParameters.IsFavorite("LightHeading");
            if(!wasFavorite){Click(favorite);await Until(()=>_openedParameters.IsFavorite("LightHeading"),"Catalog did not share inspector favorites.");}
            favoritesOnly.IsChecked=true;
            await Until(()=>actions.Items.OfType<InspectorComponentChoice>().Any(x=>x.Key=="LightHeading")&&
                actions.Items.OfType<InspectorComponentChoice>().All(x=>_openedParameters.IsFavorite(x.Key)),"Catalog favorites did not filter exact section keys.");
            actions.SelectedItem=actions.Items.OfType<InspectorComponentChoice>().Single(x=>x.Key=="LightHeading");
            await Until(()=>actions.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text is not null&&x.Text.Contains(EditorLocalization.Get("LightHeading"),StringComparison.Ordinal)),"Favorite component row did not render.");
            await Task.Delay(150);
            CaptureTestWindow(components,"studio-group-dashboard-component-catalog");
            if(!wasFavorite)
            {
                Click(favorite);await Until(()=>!_openedParameters.IsFavorite("LightHeading")&&actions.Items.OfType<InspectorComponentChoice>().All(x=>x.Key!="LightHeading"),
                    "Removing favorite did not refresh the catalog.");
            }
            favoritesOnly.IsChecked=false;
            await Until(()=>actions.Items.OfType<InspectorComponentChoice>().Any(x=>x.Key=="LightHeading"),"Normal component results not restored.");
            actions.SelectedItem=actions.Items.OfType<InspectorComponentChoice>().Single(x=>x.Key=="LightHeading");
            Click(open);await Until(()=>!components.IsVisible,"Component catalog choice did not finish.");
        }
        finally{if(components.IsVisible)components.Close(null);}
        var lightCard=InspectorScrollViewer.GetLogicalDescendants().OfType<Border>().Single(b=>b.Child is Expander{Tag:"LightHeading"});
        await Until(()=>lightCard.IsVisible&&string.IsNullOrEmpty(InspectorSearch.Text),"Component catalog did not reveal the exact section beyond the unrelated inspector filter.");
        if(!ReferenceEquals(stable,_currentScene)||SceneLighting2D.Read(stable.Entities[1]) is not null||HasChanges)
            throw new Exception("Opening component settings changed scene data.");
        await Until(()=>InspectorScrollViewer.ContextMenu?.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,EditorLocalization.Get("InspectorResetReveals")))==true,
            "Component section opened but the refreshed reset command did not arrive.");
        var reset=InspectorScrollViewer.ContextMenu!.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,EditorLocalization.Get("InspectorResetReveals")));
        Invoke(reset);await Until(()=>!lightCard.IsVisible,"Component test reset did not close the revealed section.");

    }

    /// <summary>Create an adjustable room from the actual scene menu and keep the exact walls through Undo/Redo and reopen.</summary>
    private async Task VerifyStudioRoomLayoutAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task Until(Func<bool> done,string error){for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
        var request=new RoomLayoutRequest(0,0,320,240,24,RoomOpening.Bottom,64,30,PrototypeShape.TerrainBrick);
        var plan=RoomLayoutPlan.Review(request,0);
        if(!plan.CanApply||plan.Walls.Length!=5||!plan.Walls.Where(w=>w.Side=="RoomLayoutBottom").Select(w=>w.Bounds).SequenceEqual(
            new[]{new Rect(-184,120,182,24),new Rect(62,120,122,24)}))
            throw new Exception("Room perimeter lost precise doorway width or offset.");
        for(int i=0;i<plan.Walls.Length;i++)for(int j=i+1;j<plan.Walls.Length;j++)
        {
            var a=plan.Walls[i].Bounds;var b=plan.Walls[j].Bounds;
            if(Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left)&&Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top))
                throw new Exception("Room wall interiors overlap.");
        }
        var multi=request with{AdditionalOpenings=[new(RoomOpening.Top,80,-20),new(RoomOpening.Right,48,20)],FloorMaterial=PrototypeShape.TerrainWood};
        var expanded=RoomLayoutPlan.Review(multi,1);
        if(!expanded.CanApply||expanded.Walls.Length!=7||expanded.Floors.Length!=1||expanded.Floors[0].Bounds!=new Rect(-160,-120,320,240)||
            !expanded.Walls.Where(w=>w.Side=="RoomLayoutTop").Select(w=>w.Bounds).SequenceEqual(new[]{new Rect(-184,-144,124,24),new Rect(20,-144,164,24)})||
            !expanded.Walls.Where(w=>w.Side=="RoomLayoutRight").Select(w=>w.Bounds).SequenceEqual(new[]{new Rect(160,-120,24,116),new Rect(160,44,24,76)})||
            RoomLayoutPlan.Review(multi with{AdditionalOpenings=[new(RoomOpening.Bottom,30,0)]},0).CanApply)
            throw new Exception("Room multiple-door plan lost exact geometry, floor bounds or duplicate-side protection.");
        var large=RoomLayoutPlan.Review(multi with{Width=4096,Height=4096},0);
        if(!large.CanApply||large.Walls.Any(w=>w.Bounds.Width>640||w.Bounds.Height>640)||
            large.Floors.Length!=49||large.Floors.Any(f=>f.Bounds.Width>640||f.Bounds.Height>640)||
            Math.Abs(large.Floors.Sum(f=>f.Bounds.Width*f.Bounds.Height)-4096d*4096d)>0.001||
            RoomLayoutPlan.Review(request with{DoorWidth=300},0).CanApply||RoomLayoutPlan.Review(request,2047).CanApply)
            throw new Exception("Room segmentation, opening or scene limit was not enforced.");
        var gridRequest=new RoomLayoutRequest(0,0,240,160,20,RoomOpening.Top,64,-130,PrototypeShape.TerrainBrick,
            [new(RoomOpening.Bottom,64,130)],PrototypeShape.TerrainWood,2,2,64);
        var gridPlan=RoomLayoutPlan.Review(gridRequest,0);
        if(!gridPlan.CanApply||gridPlan.Walls.Length!=13||gridPlan.Floors.Length!=1||
            gridPlan.Floors[0].Bounds!=new Rect(-250,-170,500,340)||
            !gridPlan.Walls.Where(w=>w.Side=="RoomLayoutPartitionVertical").Select(w=>w.Bounds).SequenceEqual(
                new[]{new Rect(-10,-170,20,48),new Rect(-10,-58,20,116),new Rect(-10,122,20,48)})||
            !gridPlan.Walls.Where(w=>w.Side=="RoomLayoutPartitionHorizontal").Select(w=>w.Bounds).SequenceEqual(
                new[]{new Rect(-250,-10,88,20),new Rect(-98,-10,88,20),new Rect(10,-10,88,20),new Rect(162,-10,88,20)})||
            RoomLayoutPlan.Review(gridRequest with{DoorOffset=0},0).CanApply||
            RoomLayoutPlan.Review(gridRequest with{InnerDoorWidth=160},0).CanApply||
            RoomLayoutPlan.Review(gridRequest with{Columns=5},0).CanApply)
            throw new Exception("Connected room plan lost exact internal passages, floor or invalid geometry guard.");
        for(int i=0;i<gridPlan.Walls.Length;i++)for(int j=i+1;j<gridPlan.Walls.Length;j++)
        {
            var a=gridPlan.Walls[i].Bounds;var b=gridPlan.Walls[j].Bounds;
            if(Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left)&&Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top))
                throw new Exception("Room grid wall interiors overlap.");
        }
        var maskedRequest=gridRequest with{RoomMask=0b0111,AdditionalOpenings=[new(RoomOpening.Bottom,64,-130)]};
        var maskedPlan=RoomLayoutPlan.Review(maskedRequest,0);
        static bool Overlap(Rect a,Rect b)=>Math.Min(a.Right,b.Right)>Math.Max(a.Left,b.Left)+1e-8&&Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top)+1e-8;
        if(!maskedPlan.CanApply||maskedPlan.Request.RoomCount!=3||maskedPlan.Walls.Any(w=>w.Bounds.Contains(new Point(130,90)))||
            maskedPlan.Floors.Any(f=>f.Bounds.Contains(new Point(130,90)))||
            maskedPlan.Walls.Any(w=>w.Bounds.Contains(new Point(0,-90))||w.Bounds.Contains(new Point(-130,0)))||
            maskedPlan.Floors.Count(f=>f.Bounds.Contains(new Point(0,-90)))!=1||
            maskedPlan.Floors.Count(f=>f.Bounds.Contains(new Point(-130,0)))!=1||
            RoomLayoutPlan.Review(gridRequest with{RoomMask=0b0111},0).Error!="RoomLayoutMaskOuterConflict"||
            RoomLayoutPlan.Review(maskedRequest with{RoomMask=0b1001},0).Error!="RoomLayoutMaskDisconnected"||
            RoomLayoutPlan.Review(maskedRequest with{RoomMask=0},0).CanApply)
            throw new Exception("Masked room plan lost connected passages, holes, floor or validity guards.");
        for(int i=0;i<maskedPlan.Walls.Length;i++)for(int j=i+1;j<maskedPlan.Walls.Length;j++)
            if(Overlap(maskedPlan.Walls[i].Bounds,maskedPlan.Walls[j].Bounds))throw new Exception("Masked room walls overlap.");
        for(int i=0;i<maskedPlan.Floors.Length;i++)for(int j=i+1;j<maskedPlan.Floors.Length;j++)
            if(Overlap(maskedPlan.Floors[i].Bounds,maskedPlan.Floors[j].Bounds))throw new Exception("Masked room floors overlap.");
        if(Math.Abs(maskedPlan.Floors.Sum(f=>f.Bounds.Width*f.Bounds.Height)-(3d*240*160+20d*160+20d*240))>1e-4)
            throw new Exception("Masked room floor did not include shared door passages.");
        foreach(var kind in Enum.GetValues<RoomLayoutPresetKind>())
        {
            var preset=RoomLayoutPlan.Preset(kind);var first=preset.Openings[0];
            var presetPlan=RoomLayoutPlan.Review(new(0,0,preset.Width,preset.Height,preset.Thickness,first.Side,first.Width,first.Offset,
                PrototypeShape.TerrainBrick,preset.Openings.Skip(1).ToArray(),null,preset.Columns,preset.Rows,preset.InnerDoorWidth,preset.RoomMask),0);
            if(!presetPlan.CanApply||preset.RoomMask is null&&presetPlan.Walls.Length!=(kind==RoomLayoutPresetKind.Grid?13:4+preset.Openings.Length))throw new Exception("Invalid ready room layout: "+kind);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Комната");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var existing=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Декор"},new ForgeTransform2D(0,0,0,1,1)),new SceneBox2D(40,20,OffsetX:170,OffsetY:-50));
        await _projectService.SaveSceneAsync(project,scene with{Entities=[existing]});await ShowProjectAsync(project);
        var before=_currentScene!;byte[] saved=File.ReadAllBytes(before.SceneFilePath);
        var menu=CreateViewportCreationMenu()??throw new Exception("Room creation menu unavailable.");
        var item=menu.Items.OfType<MenuItem>().Single(m=>Equals(m.Tag,"RoomLayoutTitle"));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<RoomLayoutWindow>().Any(w=>w.IsVisible),"Room creation window unavailable.");
        var dialog=OwnedWindows.OfType<RoomLayoutWindow>().Single(w=>w.IsVisible);
        try
        {
            Field<TextBox>(dialog,"RoomLayoutX").Text="0";Field<TextBox>(dialog,"RoomLayoutY").Text="0";
            Field<ComboBox>(dialog,"RoomLayoutFloorMaterial").SelectedIndex=1;
            var presetPicker=Field<ComboBox>(dialog,"RoomLayoutPreset");presetPicker.SelectedIndex=(int)RoomLayoutPresetKind.Corridor;
            Click(Field<Button>(dialog,"RoomLayoutUsePreset"));
            if(Field<TextBox>(dialog,"RoomLayoutWidth").Text!="480"||Field<TextBox>(dialog,"RoomLayoutHeight").Text!="96"||
                Field<CheckBox>(dialog,"RoomLayoutLeftEnabled").IsChecked!=true||Field<CheckBox>(dialog,"RoomLayoutRightEnabled").IsChecked!=true||
                Field<CheckBox>(dialog,"RoomLayoutBottomEnabled").IsChecked==true||Field<ComboBox>(dialog,"RoomLayoutFloorMaterial").SelectedIndex!=1||
                Field<TextBox>(dialog,"RoomLayoutX").Text!="0")throw new Exception("Room preset overwrote materials/centre or wrong openings.");
            presetPicker.SelectedIndex=(int)RoomLayoutPresetKind.Room;Click(Field<Button>(dialog,"RoomLayoutUsePreset"));
            Field<TextBox>(dialog,"RoomLayoutBottomOffset").Text="30";
            Field<CheckBox>(dialog,"RoomLayoutTopEnabled").IsChecked=true;
            Field<TextBox>(dialog,"RoomLayoutTopWidth").Text="80";Field<TextBox>(dialog,"RoomLayoutTopOffset").Text="-20";
            Field<CheckBox>(dialog,"RoomLayoutRightEnabled").IsChecked=true;
            Field<TextBox>(dialog,"RoomLayoutRightWidth").Text="48";Field<TextBox>(dialog,"RoomLayoutRightOffset").Text="20";
            Field<ComboBox>(dialog,"RoomLayoutFloorMaterial").SelectedIndex=1;await Task.Delay(60);
            var apply=Field<Button>(dialog,"RoomLayoutApply");
            if(!apply.IsEnabled||!Field<ListBox>(dialog,"RoomLayoutWalls").Items.OfType<RoomWall>().SequenceEqual(expanded.Walls)||
                !Field<ListBox>(dialog,"RoomLayoutWalls").Items.OfType<RoomFloor>().SequenceEqual(expanded.Floors)||
                Field<Image>(dialog,"RoomLayoutWallMaterialPreview").Source is null||Field<Image>(dialog,"RoomLayoutFloorMaterialPreview").Source is null||
                !(Field<TextBlock>(dialog,"RoomLayoutReport").Text??"").Contains(EditorLocalization.Format("RoomLayoutExisting",1,0))||Field<TextBlock>(dialog,"RoomLayoutCollisionReport").Text!=EditorLocalization.Format("RoomLayoutColliderSummary",1,1))
                throw new Exception("Room creation preview differs from exact geometry.");
            await Task.Delay(100);CaptureTestWindow(dialog,"studio-group-dashboard-room-layout");
            var showMaterials=Field<CheckBox>(dialog,"RoomLayoutShowMaterials");showMaterials.IsChecked=false;
            await Task.Delay(80);CaptureTestWindow(dialog,"studio-group-dashboard-room-collider-diagram");
            if(!apply.IsEnabled||!Field<ListBox>(dialog,"RoomLayoutWalls").Items.OfType<RoomWall>().SequenceEqual(expanded.Walls))
                throw new Exception("Changing the room visual preview altered the exact geometry.");
            showMaterials.IsChecked=true;
            Click(apply);await Until(()=>!_confirming&&!ReferenceEquals(before,_currentScene),"Room creation did not apply.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        var after=_currentScene!;
        if(after.Entities.Length!=9||!ReferenceEquals(after.Entities[1],before.Entities[0])||!after.Entities.Skip(2).Select(ForgeSceneTransform2D.Read).SequenceEqual(expanded.Walls.Select(w=>w.Pose))||
            after.Entities.Skip(2).Any(e=>SceneBox2D.Read(e)!=new SceneBox2D(64,64)||ForgeSceneSprite2D.ReadAssetPath(e) is null)||
            ForgeSceneTransform2D.Read(after.Entities[0])!=expanded.Floors[0].Pose||SceneBox2D.Read(after.Entities[0]) is not null||
            ForgeSceneSprite2D.ReadAssetPath(after.Entities[0]) is not string floorAsset||floorAsset==ForgeSceneSprite2D.ReadAssetPath(after.Entities[2])||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!UndoMenu.IsEnabled||!HasChanges)
            throw new Exception("Room creation changed existing objects, exact transforms, colliders or history.");
        MoveHistory(false);if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges)throw new Exception("Room creation was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Room redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!_currentScene!.Entities.Skip(2).Select(ForgeSceneTransform2D.Read).SequenceEqual(expanded.Walls.Select(w=>w.Pose))||
            _currentScene.Entities[1].Id!=existing.Id||ForgeSceneTransform2D.Read(_currentScene.Entities[0])!=expanded.Floors[0].Pose||
            SceneBox2D.Read(_currentScene.Entities[0]) is not null)
            throw new Exception("Room geometry changed after reopening.");
        var original=_currentScene!;
        var placement=RoomLayoutPlan.Review(gridRequest with{X=1000},original.Entities.Length);
        var gridMenu=CreateViewportCreationMenu()??throw new Exception("Room grid menu missing.");
        gridMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Tag,"RoomLayoutTitle")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<RoomLayoutWindow>().Any(w=>w.IsVisible),"Room grid window missing.");
        var gridDialog=OwnedWindows.OfType<RoomLayoutWindow>().Single(w=>w.IsVisible);
        try
        {
            Field<TextBox>(gridDialog,"RoomLayoutX").Text="1000";Field<TextBox>(gridDialog,"RoomLayoutY").Text="0";
            Field<ComboBox>(gridDialog,"RoomLayoutFloorMaterial").SelectedIndex=1;
            Field<ComboBox>(gridDialog,"RoomLayoutPreset").SelectedIndex=(int)RoomLayoutPresetKind.Grid;
            Click(Field<Button>(gridDialog,"RoomLayoutUsePreset"));
            var apply=Field<Button>(gridDialog,"RoomLayoutApply");
            if(!apply.IsEnabled||Field<ComboBox>(gridDialog,"RoomLayoutColumns").SelectedIndex!=1||
                Field<ComboBox>(gridDialog,"RoomLayoutRows").SelectedIndex!=1||Field<Expander>(gridDialog,"RoomLayoutGridOptions").IsExpanded!=true||
                !Field<ListBox>(gridDialog,"RoomLayoutWalls").Items.OfType<RoomWall>().SequenceEqual(placement.Walls)||
                !Field<ListBox>(gridDialog,"RoomLayoutWalls").Items.OfType<RoomFloor>().SequenceEqual(placement.Floors))
                throw new Exception("Room grid preset not reflected in exact plan and controls.");
            var report=Field<TextBlock>(gridDialog,"RoomLayoutReport");
            Field<TextBox>(gridDialog,"RoomLayoutTopOffset").Text="0";Click(apply);
            if(!gridDialog.IsVisible)throw new Exception("Stale room grid approval closed the window.");
            await Until(()=>!apply.IsEnabled&&report.Text==EditorLocalization.Get("RoomLayoutOuterPartitionConflict"),"Exterior doorway across partition was not rejected.");
            Field<TextBox>(gridDialog,"RoomLayoutTopOffset").Text="-130";
            Field<TextBox>(gridDialog,"RoomLayoutInnerDoorWidth").Text="160";
            await Until(()=>!apply.IsEnabled&&report.Text==EditorLocalization.Get("RoomLayoutInnerOpeningInvalid"),"Excessive internal doorway was not rejected.");
            Field<TextBox>(gridDialog,"RoomLayoutInnerDoorWidth").Text="64";
            await Until(()=>apply.IsEnabled,"Valid room grid review did not recover.");
            if(!ReferenceEquals(original,_currentScene)||HasChanges)throw new Exception("Valid review mutated the existing project.");
            CaptureTestWindow(gridDialog,"studio-group-dashboard-room-grid");
            Click(apply);await Until(()=>!_confirming&&!ReferenceEquals(original,_currentScene),"Room grid not applied.");
        }
        finally{if(gridDialog.IsVisible)gridDialog.Close(null);}
        var built=_currentScene!;
        if(built.Entities.Length!=original.Entities.Length+14||
            !built.Entities.Skip(1).Take(original.Entities.Length).SequenceEqual(original.Entities)||
            ForgeSceneTransform2D.Read(built.Entities[0])!=placement.Floors[0].Pose||SceneBox2D.Read(built.Entities[0]) is not null||
            !built.Entities.Skip(1+original.Entities.Length).Select(ForgeSceneTransform2D.Read).SequenceEqual(placement.Walls.Select(w=>w.Pose))||
            built.Entities.Skip(1+original.Entities.Length).Any(e=>SceneBox2D.Read(e)!=new SceneBox2D(64,64)))
            throw new Exception("Room grid changed prior objects, floors or physical wall geometry.");
        MoveHistory(false);if(!ReferenceEquals(original,_currentScene)||HasChanges)throw new Exception("Room grid not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(built,_currentScene)||!await SaveCurrentAsync())throw new Exception("Room grid redo/save failed.");
        var maskedPlacement=RoomLayoutPlan.Review(maskedRequest with{X=-1000},built.Entities.Length);
        string? roomTemplateRoot=_roomLayoutTemplatesTestRoot;
        _roomLayoutTemplatesTestRoot=Path.Combine(root.FullName,"RoomPlans");
        var maskMenu=CreateViewportCreationMenu()??throw new Exception("Masked room menu missing.");
        maskMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Tag,"RoomLayoutTitle")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<RoomLayoutWindow>().Any(w=>w.IsVisible),"Masked room window missing.");
        var maskedDialog=OwnedWindows.OfType<RoomLayoutWindow>().Single(w=>w.IsVisible);
        try
        {
            Field<TextBox>(maskedDialog,"RoomLayoutX").Text="-1000";Field<TextBox>(maskedDialog,"RoomLayoutY").Text="0";
            Field<ComboBox>(maskedDialog,"RoomLayoutFloorMaterial").SelectedIndex=1;
            Field<ComboBox>(maskedDialog,"RoomLayoutPreset").SelectedIndex=(int)RoomLayoutPresetKind.LShape;
            Click(Field<Button>(maskedDialog,"RoomLayoutUsePreset"));
            Field<TextBox>(maskedDialog,"RoomLayoutTopOffset").Text="-130";
            var apply=Field<Button>(maskedDialog,"RoomLayoutApply");var report=Field<TextBlock>(maskedDialog,"RoomLayoutReport");
            await Until(()=>apply.IsEnabled,"L-shaped room preset unavailable.");
            if(Field<CheckBox>(maskedDialog,"RoomLayoutCell1_1").IsChecked==true)throw new Exception("L-shaped preset did not leave its hole.");
            Field<CheckBox>(maskedDialog,"RoomLayoutCell0_0").IsChecked=false;
            await Until(()=>!apply.IsEnabled&&report.Text==EditorLocalization.Get("RoomLayoutMaskDisconnected"),"Disconnected room selection accepted.");
            Field<CheckBox>(maskedDialog,"RoomLayoutCell0_0").IsChecked=true;
            Field<TextBox>(maskedDialog,"RoomLayoutBottomOffset").Text="130";
            await Until(()=>!apply.IsEnabled&&report.Text==EditorLocalization.Get("RoomLayoutMaskOuterConflict"),"Exterior opening into a missing room accepted.");
            Field<TextBox>(maskedDialog,"RoomLayoutBottomOffset").Text="-130";
            await Until(()=>apply.IsEnabled,"Masked room review did not recover.");
            if(!Field<ListBox>(maskedDialog,"RoomLayoutWalls").Items.OfType<RoomWall>().SequenceEqual(maskedPlacement.Walls)||
                !Field<ListBox>(maskedDialog,"RoomLayoutWalls").Items.OfType<RoomFloor>().SequenceEqual(maskedPlacement.Floors)||
                !ReferenceEquals(built,_currentScene)||HasChanges)throw new Exception("Masked room preview differs from exact geometry.");
            CaptureTestWindow(maskedDialog,"studio-group-dashboard-room-mask");
            Field<Expander>(maskedDialog,"RoomLayoutSavedExpander").IsExpanded=true;
            var savedName=Field<TextBox>(maskedDialog,"RoomLayoutSavedName");savedName.Text="Галерея";
            var savePlan=Field<Button>(maskedDialog,"RoomLayoutSavedSave");
            await Until(()=>savePlan.IsEnabled,"Valid custom room plan could not be saved.");
            Click(savePlan);
            var store=CurrentRoomLayoutTemplates(_currentProject!.ProjectId);
            var savedPlan=store.Read().Items.Single();
            if(savedPlan.Name!="Галерея"||savedPlan.Request.X!=0||savedPlan.Request.Y!=0||
                savedPlan.Request.RoomMask!=maskedRequest.RoomMask||savedPlan.Request.FloorMaterial!=maskedRequest.FloorMaterial||
                !ReferenceEquals(built,_currentScene)||HasChanges)throw new Exception("Saved layout changed the scene, lost mask/material or retained placement coordinates.");
            savedName.Text="галерея";await Until(()=>!savePlan.IsEnabled,"Duplicate case-insensitive custom plan accepted.");
            var savedPicker=Field<ComboBox>(maskedDialog,"RoomLayoutSavedPlans");
            await Until(()=>savedPicker.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text=="Галерея"&&x.IsEffectivelyVisible)&&
                Field<TextBlock>(maskedDialog,"RoomLayoutSavedNameHint").IsVisible,
                "Saved room plan name or duplicate explanation not visible.");
            CaptureTestWindow(maskedDialog,"studio-group-dashboard-room-template");
            Click(apply);await Until(()=>!_confirming&&!ReferenceEquals(built,_currentScene),"Masked room not applied.");
        }
        finally{if(maskedDialog.IsVisible)maskedDialog.Close(null);}
        var maskedBuilt=_currentScene!;
        int floorCount=maskedPlacement.Floors.Length;
        if(!maskedBuilt.Entities.Take(floorCount).Select(ForgeSceneTransform2D.Read).SequenceEqual(maskedPlacement.Floors.Select(f=>f.Pose))||
            maskedBuilt.Entities.Take(floorCount).Any(e=>SceneBox2D.Read(e) is not null)||
            !maskedBuilt.Entities.Skip(floorCount).Take(built.Entities.Length).SequenceEqual(built.Entities)||
            !maskedBuilt.Entities.Skip(floorCount+built.Entities.Length).Select(ForgeSceneTransform2D.Read).SequenceEqual(maskedPlacement.Walls.Select(w=>w.Pose))||
            maskedBuilt.Entities.Skip(floorCount+built.Entities.Length).Any(e=>SceneBox2D.Read(e)!=new SceneBox2D(64,64)))
            throw new Exception("Masked room application changed earlier objects or geometry.");
        MoveHistory(false);if(!ReferenceEquals(built,_currentScene)||HasChanges)throw new Exception("Masked room not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(maskedBuilt,_currentScene)||!await SaveCurrentAsync())throw new Exception("Masked room redo/save failed.");
        try
        {
            var stored=CurrentRoomLayoutTemplates(_currentProject!.ProjectId);var expected=stored.Read();
            var reuseMenu=CreateViewportCreationMenu()??throw new Exception("Reusable room menu missing.");
            reuseMenu.Items.OfType<MenuItem>().Single(m=>Equals(m.Tag,"RoomLayoutTitle")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<RoomLayoutWindow>().Any(w=>w.IsVisible),"Reusable room window missing.");
            var reuse=OwnedWindows.OfType<RoomLayoutWindow>().Single(w=>w.IsVisible);
            try
            {
                Field<Expander>(reuse,"RoomLayoutSavedExpander").IsExpanded=true;
                Field<TextBox>(reuse,"RoomLayoutX").Text="750";Field<TextBox>(reuse,"RoomLayoutY").Text="-500";
                var list=Field<ComboBox>(reuse,"RoomLayoutSavedPlans");list.SelectedIndex=0;
                var loadPlan=Field<Button>(reuse,"RoomLayoutSavedUse");
                await Until(()=>loadPlan.IsEnabled,"Saved plan was not restored after closing its window.");
                Click(loadPlan);
                var actual=RoomLayoutPlan.Review(maskedRequest with{X=750,Y=-500},maskedBuilt.Entities.Length);
                var parts=Field<ListBox>(reuse,"RoomLayoutWalls").Items;
                await Until(()=>Field<Button>(reuse,"RoomLayoutApply").IsEnabled&&parts.OfType<RoomWall>().SequenceEqual(actual.Walls)&&parts.OfType<RoomFloor>().SequenceEqual(actual.Floors),
                    "Custom plan reload changed the planned geometry or new placement centre.");
                if(stored.Read().Digest!=expected.Digest||!ReferenceEquals(maskedBuilt,_currentScene)||HasChanges)throw new Exception("Plan loading modified saved preferences or scene.");
                Click(Field<Button>(reuse,"RoomLayoutSavedRemove"));
                if(stored.Read().Items.Count!=0||!Field<Button>(reuse,"RoomLayoutApply").IsEnabled)
                    throw new Exception("Deleting a saved plan changed the current draft or retained storage.");
                Click(Field<Button>(reuse,"RoomLayoutCancel"));
                await Until(()=>!_confirming&&!reuse.IsVisible,"Reusable layout cancellation did not finish.");
            }
            finally{if(reuse.IsVisible)reuse.Close(null);}
            if(!ReferenceEquals(maskedBuilt,_currentScene)||HasChanges)throw new Exception("Saved room plan cancellation changed source scene.");
        }
        finally{_roomLayoutTemplatesTestRoot=roomTemplateRoot;}

    }

    /// <summary>Exact C# group detachment through the real inspector, including graph safeguards and source preservation.</summary>
    private async Task VerifyStudioGroupBindingRemovalAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Снятие C# привязок");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string code=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"Scripts","Actor.cs");
        File.WriteAllText(code,"using ProjectForge.GameSdk; namespace Game; public sealed class Actor : GameBehaviour {}");
        byte[] sourceBytes=File.ReadAllBytes(code);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        if(!SceneCSharpBehaviour.TryParseParameters("Speed=42\nMode=3",out var values))throw new Exception("Invalid C# removal fixture.");
        var first=SceneLighting2D.Write(SceneCSharpBehaviour.Write(Object("Декор",0),new SceneCSharpBehaviour("Game.Actor",values)),PointLight2D.Default);
        var second=SceneCSharpBehaviour.Write(Object("Декор",60),new SceneCSharpBehaviour("Game.Other",GraphBridge:true));
        var third=Object("Без скрипта",120);
        await _projectService.SaveSceneAsync(project,scene with{Entities=[first,second,third]});
        await ShowProjectAsync(project);
        var before=_currentScene!;var targets=before.Entities;var ids=targets.Select(e=>e.Id).ToArray();
        byte[] beforeScene=File.ReadAllBytes(before.SceneFilePath);var empty=new HashSet<Guid>();
        var graph=GroupComponentRemovalGuard.From(null);
        var review=GroupBindingRemovalPlan.Review(before,targets,empty,empty,graph);
        if(!review.CanApply||review.Rows.Count(r=>r.Remove)!=2||review.Rows[0].Parameters!="Mode=3, Speed=42"||
            !review.Rows[1].Bridge||!ReferenceEquals(review.Scene.Entities[2],targets[2]))
            throw new Exception("Group C# removal review lost exact authored information.");
        foreach(var guard in new[]{GroupComponentRemovalGuard.Unknown,new GroupComponentRemovalGuard(true,"preview",new HashSet<Guid>{second.Id})})
        {
            var blocked=GroupBindingRemovalPlan.Review(before,targets,empty,empty,guard);
            if(blocked.CanApply||!ReferenceEquals(blocked.Scene,before))throw new Exception("Group C# removal bypassed graph protection.");
        }
        var locked=GroupBindingRemovalPlan.Review(before,targets,new HashSet<Guid>{first.Id},empty,graph);
        if(locked.CanApply||!ReferenceEquals(locked.Scene,before))throw new Exception("Group C# removal modified a locked object.");
        GroupLogicExpander.IsExpanded=true;RefreshHierarchy(selectionIds:ids);
        await Until(()=>GroupBindingRemoveButton.IsVisible&&GroupBindingRemoveButton.IsEnabled,"Group C# removal action unavailable.");
        Click(GroupBindingRemoveButton);
        await Until(()=>OwnedWindows.OfType<GroupBindingRemovalWindow>().Any(w=>w.IsVisible),"Group C# removal dialog missing.");
        var dialog=OwnedWindows.OfType<GroupBindingRemovalWindow>().Single(w=>w.IsVisible);
        try
        {
            Field<TextBox>(dialog,"GroupBindingRemoveSearch").Text=first.Id.ToString("D");await Task.Delay(65);
            var row=Field<ListBox>(dialog,"GroupBindingRemoveRows").Items.OfType<GroupBindingRemovalRow>().Single();
            var detail=Field<SelectableTextBlock>(dialog,"GroupBindingRemoveDetails").Text??"";
            if(row.Id!=first.Id||!detail.Contains("Speed=42",StringComparison.Ordinal)||
                !Field<Button>(dialog,"GroupBindingRemoveApply").IsEnabled)
                throw new Exception("C# binding removal filtering lost exact params or full scope.");
            CaptureTestWindow(dialog,"studio-group-dashboard-csharp-removal");
            Click(Field<Button>(dialog,"GroupBindingRemoveApply"));
            await Until(()=>!_confirming&&!ReferenceEquals(before,_currentScene),"Group C# removal did not apply.");
        }
        finally{if(dialog.IsVisible)dialog.Close(false);}
        var after=_currentScene!;
        if(after.Entities.Any(e=>SceneCSharpBehaviour.Read(e) is not null)||!ReferenceEquals(after.Entities[2],targets[2])||
            !after.Entities[0].Components.SequenceEqual(targets[0].Components.Where(c=>c.TypeId!=SceneCSharpBehaviour.TypeId))||
            !File.ReadAllBytes(code).SequenceEqual(sourceBytes)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(beforeScene)||
            !UndoMenu.IsEnabled||!HasChanges)
            throw new Exception("Group C# removal changed source, other components or failed to detach.");
        MoveHistory(false);
        if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges)throw new Exception("Group C# removal was not one Undo.");
        MoveHistory(true);
        if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Group C# removal redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(_currentScene!.Entities.Any(e=>SceneCSharpBehaviour.Read(e) is not null)||!File.ReadAllBytes(code).SequenceEqual(sourceBytes))
            throw new Exception("Group C# removal detached different references after reopening.");
    }

    /// <summary>Remove complete animation sets or freeze their actual initial frames, preserving collider/static data.</summary>
    private async Task VerifyStudioGroupAnimationRemovalAsync(ForgeSceneManifest scene,string root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        string circle=PrototypeShapeAsset.Create(root,PrototypeShape.Circle),square=PrototypeShapeAsset.Create(root,PrototypeShape.Square),diamond=PrototypeShapeAsset.Create(root,PrototypeShape.Diamond);
        var crop=new TileSourceRect(16,8,32,32);
        Guid clipId=Guid.NewGuid(),markerId=Guid.NewGuid();
        var firstClip=new SceneSpriteAnimation([square,diamond],12,true,Reverse:true,Regions:[null,crop],
            Markers:[null,new AnimationFrameMarker(markerId,"Начало")]);
        var first=new SceneAnimationLibrary(clipId,[new(clipId,"Основная",firstClip)]).Write(
            SceneBox2D.Write(ForgeSceneSprite2D.Write(Object("Декор",0),circle),new SceneBox2D(30,40)));
        var second=new SceneSpriteAnimation([square],8,true).Write(ForgeSceneSprite2D.Write(Object("Декор",60),circle));
        var third=ForgeSceneSprite2D.Write(Object("Статика",120),circle);
        var fixture=scene with{Entities=[first,second,third]};var selected=fixture.Entities;var empty=new HashSet<Guid>();
        var guard=GroupComponentRemovalGuard.From(null);
        Task<GroupAnimationRemovalReview> Inspect(GroupAnimationRemovalMode mode,CancellationToken token)=>
            GroupAnimationRemovalPlan.InspectAsync(root,fixture,selected,mode,empty,empty,guard,token);
        var keep=await Inspect(GroupAnimationRemovalMode.KeepBase,CancellationToken.None);
        if(!keep.CanApply||keep.Rows[0].ResultPath!=circle||ForgeSceneSprite2D.ReadAssetPath(keep.Scene.Entities[0])!=circle)
            throw new Exception("Animation removal did not retain the exact static sprite.");
        var freeze=await Inspect(GroupAnimationRemovalMode.FreezeInitial,CancellationToken.None);
        if(!freeze.CanApply||freeze.Rows[0].ResultPath!=diamond||freeze.Rows[0].ResultRegion!=crop||
            ForgeSceneSprite2D.ReadAssetPath(freeze.Scene.Entities[0])!=diamond||SceneSpriteRegion.Read(freeze.Scene.Entities[0])!=crop||
            SceneBox2D.Read(freeze.Scene.Entities[0])!=SceneBox2D.Read(first)||freeze.Scene.Entities.Any(e=>SceneAnimationLibrary.Read(e) is not null)||
            !ReferenceEquals(freeze.Scene.Entities[2],third)||SceneAnimationLibrary.Read(first) is null)
            throw new Exception("Freeze removal lost reverse initial frame, crop, other components or original data.");
        var denied=await GroupAnimationRemovalPlan.InspectAsync(root,fixture,selected,GroupAnimationRemovalMode.FreezeInitial,empty,empty,
            new GroupComponentRemovalGuard(true,"preview",new HashSet<Guid>{first.Id}),CancellationToken.None);
        if(denied.CanApply||denied.Rows[0].Blocked!="GroupAnimationRemoveReferenced"||!ReferenceEquals(fixture,denied.Scene))
            throw new Exception("Animation removal bypassed graph protection.");
        foreach(Guid referenced in new[]{clipId,markerId})
        {
            var protectedClip=await GroupAnimationRemovalPlan.InspectAsync(root,fixture,selected,GroupAnimationRemovalMode.KeepBase,empty,empty,
                new GroupComponentRemovalGuard(true,"preview",new HashSet<Guid>{referenced}),CancellationToken.None);
            if(protectedClip.CanApply||protectedClip.Rows[0].Blocked!="GroupAnimationRemoveReferenced")
                throw new Exception("Animation removal bypassed clip or marker reference.");
        }
        var dialog=new GroupAnimationRemovalWindow(root,Inspect);var closed=dialog.ShowDialog<GroupAnimationRemovalReview?>(this);
        GroupAnimationRemovalReview? result=null;
        try{
            var apply=Field<Button>(dialog,"GroupAnimationRemoveApply");
            for(int i=0;i<120&&!apply.IsEnabled;i++)await Task.Delay(25);
            if(!apply.IsEnabled)throw new Exception("Initial animation removal review unavailable.");
            Field<ComboBox>(dialog,"GroupAnimationRemoveMode").SelectedIndex=1;await Task.Delay(60);
            if(apply.IsEnabled)throw new Exception("Stale animation removal review accepted different mode.");
            Click(Field<Button>(dialog,"GroupAnimationRemoveReview"));
            for(int i=0;i<120&&!apply.IsEnabled;i++)await Task.Delay(25);
            if(!apply.IsEnabled)throw new Exception("Freeze removal review unavailable.");
            Field<TextBox>(dialog,"GroupAnimationRemoveSearch").Text=first.Id.ToString("D");await Task.Delay(60);
            var row=Field<ListBox>(dialog,"GroupAnimationRemoveRows").Items.OfType<GroupAnimationRemovalRow>().Single();
            var preview=Field<Image>(dialog,"GroupAnimationRemoveImage");
            for(int i=0;i<120&&preview.Source is null;i++)await Task.Delay(25);
            if(row.Id!=first.Id||row.ResultPath!=diamond||preview.Source is null||!apply.IsEnabled)
                throw new Exception("Animation removal preview lost exact cropped image.");
            CaptureTestWindow(dialog,"studio-group-dashboard-animation-removal");
            Click(apply);result=await closed;
        }finally{if(dialog.IsVisible)dialog.Close();await closed;}
        if(result is not {CanApply:true}||!result.Rows.SequenceEqual(freeze.Rows)||!ReferenceEquals(fixture.Entities[0],first))
            throw new Exception("Animation removal approved a different plan or mutated input.");
    }


    /// <summary>Arrange three exact scene origins in different formations, apply the arc through the inspector and undo.</summary>
    private async Task VerifyStudioGroupFormationAsync(ForgeSceneManifest scene,Guid firstId,Guid secondId,Guid thirdId)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        if(!ReferenceEquals(scene,_currentScene))throw new Exception("Formation fixture changed.");
        var ids=new[]{firstId,secondId,thirdId};var selected=ids.Select(id=>scene.Entities.Single(e=>e.Id==id)).ToArray();
        var targets=GroupVariationPlan.Prepare(scene,selected,new HashSet<Guid>());
        var request=new GroupFormationRequest(GroupFormationKind.Line,GroupFormationOrder.Scene,GroupFormationFacing.Preserve,0,0,100,64,2,100,90,180);
        var line=GroupFormationPlan.Review(targets,request);
        if(!line.CanApply||line.Rows[0].After?.PositionX!=0||line.Rows[0].After?.PositionY!=-100||line.Rows[2].After?.PositionY!=100)
            throw new Exception("Rotated line formation lost its center.");
        var grid=GroupFormationPlan.Review(targets,request with{Kind=GroupFormationKind.Grid,Angle=0,StepX=64});
        if(!grid.CanApply||grid.Rows[0].After?.PositionX!=-32||grid.Rows[0].After?.PositionY!=-32||
            grid.Rows[1].After?.PositionX!=32||grid.Rows[2].After?.PositionY!=32)
            throw new Exception("Grid formation did not preserve exact spacing.");
        var blocked=GroupFormationPlan.Review(GroupVariationPlan.Prepare(scene,selected,new HashSet<Guid>{firstId}),request);
        if(blocked.CanApply||blocked.Changes.Count!=0)throw new Exception("Protected formation applied a partial arrangement.");
        byte[] bytes=File.ReadAllBytes(scene.SceneFilePath);_fixedObjects.Remove(firstId);RefreshHierarchy(selectionIds:ids);GroupTransformExpander.IsExpanded=true;
        for(int i=0;i<80&&(!GroupFormationButton.IsVisible||!GroupFormationButton.IsEnabled);i++)await Task.Delay(25);
        Click(GroupFormationButton);for(int i=0;i<120&&!OwnedWindows.OfType<GroupFormationWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
        var dialog=OwnedWindows.OfType<GroupFormationWindow>().Single(w=>w.IsVisible);
        try{
            Field<ComboBox>(dialog,"GroupFormationKind").SelectedIndex=(int)GroupFormationKind.Arc;
            Field<TextBox>(dialog,"GroupFormationX").Text="0";Field<TextBox>(dialog,"GroupFormationY").Text="0";
            Field<TextBox>(dialog,"GroupFormationRadius").Text="100";Field<TextBox>(dialog,"GroupFormationSweep").Text="180";
            Field<ComboBox>(dialog,"GroupFormationFacing").SelectedIndex=(int)GroupFormationFacing.Outward;await Task.Delay(80);
            var apply=Field<Button>(dialog,"GroupFormationApply");var search=Field<TextBox>(dialog,"GroupFormationSearch");
            var list=Field<ListBox>(dialog,"GroupFormationRows");search.Text=secondId.ToString("D");await Task.Delay(60);
            if(!apply.IsEnabled||list.Items.OfType<GroupFormationRow>().Single().Id!=secondId)
                throw new Exception("Formation UUID search lost exact review.");
            search.Text="";await Task.Delay(60);CaptureTestWindow(dialog,"studio-group-dashboard-formation");
            Click(apply);for(int i=0;i<120&&(dialog.IsVisible||_confirming||!IsEnabled);i++)await Task.Delay(25);
            if(dialog.IsVisible||ReferenceEquals(scene,_currentScene)||!UndoMenu.IsEnabled||!HasChanges||
                !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(bytes))throw new Exception("Formation was not a single unsaved edit.");
            var next=_currentScene!;var poses=ids.Select(id=>ForgeSceneTransform2D.Read(next.Entities.Single(e=>e.Id==id))).ToArray();
            if(poses[0].PositionX!=100||poses[0].PositionY!=0||poses[0].RotationDegrees!=0||
                poses[1].PositionX!=0||poses[1].PositionY!=100||poses[1].RotationDegrees!=90||
                poses[2].PositionX!=-100||poses[2].PositionY!=0||poses[2].RotationDegrees!=180||
                !SelectedIds().ToHashSet().SetEquals(ids)||
                next.Entities.Any(e=>!e.Components.Where(c=>c.TypeId!="forge.transform2d").SequenceEqual(scene.Entities.Single(old=>old.Id==e.Id).Components.Where(c=>c.TypeId!="forge.transform2d"))))
                throw new Exception("Arc formation changed exact positions, selection or unrelated components.");
            MoveHistory(false);if(!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled||HasChanges)throw new Exception("Formation undo was not exact.");
            MoveHistory(true);if(!ReferenceEquals(next,_currentScene))throw new Exception("Formation redo changed snapshot.");
            MoveHistory(false);
        }finally{if(dialog.IsVisible)dialog.Close();}
    }

    /// <summary>Apply exact group collider removal through the inspector, preserve unrelated components and undo once.</summary>
    private async Task VerifyStudioGroupColliderRemovalAsync(ForgeSceneManifest scene,Guid firstId,Guid secondId,Guid thirdId)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        if(!ReferenceEquals(scene,_currentScene))throw new Exception("Collider removal fixture changed.");
        var ids=new[]{firstId,secondId,thirdId};var selected=ids.Select(id=>scene.Entities.Single(e=>e.Id==id)).ToArray();
        var empty=new HashSet<Guid>();var guard=GroupComponentRemovalGuard.From(null);
        var graphBlocked=GroupColliderRemovalPlan.Review(scene,selected,empty,empty,new GroupComponentRemovalGuard(true,"preview",new HashSet<Guid>{firstId}));
        if(graphBlocked.CanApply||!ReferenceEquals(graphBlocked.Scene,scene)||graphBlocked.Rows[0].Blocked!="GroupColliderRemoveReferenced")
            throw new Exception("Graph-addressed collider was not protected.");
        var playerScene=new ScenePlayer(firstId,60).Write(scene);
        var playerBlocked=GroupColliderRemovalPlan.Review(playerScene,selected,empty,empty,guard);
        if(playerBlocked.CanApply||playerBlocked.Rows[0].Blocked!="GroupColliderRemovePlayer")throw new Exception("Player collider was not protected.");
        var owner=SceneDistanceJoint2D.Write(SceneBox2D.Write(selected[0],new SceneBox2D(44,40,Dynamic:true)),new SceneDistanceJoint2D(secondId));
        var jointScene=scene with{Entities=[owner,selected[1],selected[2]]};
        var joints=GroupColliderRemovalPlan.Review(jointScene,jointScene.Entities,empty,empty,guard);
        if(joints.CanApply||joints.Rows[0].Blocked!="GroupColliderRemoveJoint"||joints.Rows[1].Blocked!="GroupColliderRemoveJoint"||
            !ReferenceEquals(joints.Scene,jointScene))throw new Exception("Collider removal could retire an authored joint.");
        var unknown=GroupColliderRemovalPlan.Review(scene,selected,empty,empty,GroupComponentRemovalGuard.Unknown);
        if(unknown.CanApply||unknown.Rows[0].Blocked!="GroupColliderRemoveGraphUnavailable")
            throw new Exception("Unverified graph did not protect collider removal.");
        byte[] bytes=File.ReadAllBytes(scene.SceneFilePath);
        _fixedObjects.Remove(firstId);RefreshHierarchy(selectionIds:ids);GroupPhysicsExpander.IsExpanded=true;
        for(int i=0;i<80&&(!GroupColliderRemoveButton.IsVisible||!GroupColliderRemoveButton.IsEnabled);i++)await Task.Delay(25);
        if(!GroupColliderRemoveButton.IsEnabled)throw new Exception("Group collider removal action unavailable.");
        Click(GroupColliderRemoveButton);
        for(int i=0;i<120&&!OwnedWindows.OfType<GroupColliderRemovalWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
        var dialog=OwnedWindows.OfType<GroupColliderRemovalWindow>().Single(w=>w.IsVisible);
        try{
            var list=Field<ListBox>(dialog,"GroupColliderRemoveRows");var search=Field<TextBox>(dialog,"GroupColliderRemoveSearch");
            var apply=Field<Button>(dialog,"GroupColliderRemoveApply");
            search.Text=secondId.ToString("D");await Task.Delay(80);
            if(list.Items.Count!=1||list.Items.OfType<GroupColliderRemovalRow>().Single().Id!=secondId||!apply.IsEnabled)
                throw new Exception("Collider removal UUID filter lost exact target or full-scope application.");
            search.Text="";Field<ComboBox>(dialog,"GroupColliderRemoveFilter").SelectedIndex=1;await Task.Delay(80);
            if(list.Items.Count!=2)throw new Exception("Collider removal eligible filter incorrect.");
            CaptureTestWindow(dialog,"studio-group-dashboard-collider-removal");
            Click(apply);
            for(int i=0;i<120&&(dialog.IsVisible||_confirming||!IsEnabled);i++)await Task.Delay(25);
            if(dialog.IsVisible||ReferenceEquals(scene,_currentScene)||!UndoMenu.IsEnabled||!HasChanges||
                _currentScene!.Entities.Any(e=>SceneBox2D.Read(e).HasValue)||!ReferenceEquals(_currentScene.Entities.Single(e=>e.Id==thirdId),selected[2])||
                !SelectedIds().ToHashSet().SetEquals(ids)||!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(bytes))
                throw new Exception("Explicit removal did not preserve unrelated objects, group, history or saved bytes.");
            var removed=_currentScene;MoveHistory(false);
            if(!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled||HasChanges)throw new Exception("One undo did not restore collider group.");
            MoveHistory(true);if(!ReferenceEquals(removed,_currentScene))throw new Exception("Collider removal redo changed snapshot.");
            MoveHistory(false);
        }finally{if(dialog.IsVisible)dialog.Close();}
    }

    /// <summary>Exercise exact C# source and binding reviews plus dependency filtering without publishing anything.</summary>
    private async Task VerifyStudioCodeNavigationAsync()
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        var dependency=new DependencySearchWindow(new DependencySearchSnapshot([
            new(DependencyResourceKind.Sprite,new AssetAuditEntry("Art/Shape.png",AssetAuditStatus.Used,["Room · Object"])),
            new(DependencyResourceKind.Audio,new AssetAuditEntry("Audio/Click.wav",AssetAuditStatus.MissingOrUnsafe,["Room · Sound"],"Missing file"))
        ],[]));var dc=dependency.ShowDialog(this);
        try{
            Field<TextBox>(dependency,"DependencySearchText").Text="Click.wav";await Task.Delay(80);
            if(Field<ListBox>(dependency,"DependencyRows").Items.Count!=1||
                Field<TextBox>(dependency,"DependencyDetail").Text?.Contains("Room · Sound",StringComparison.Ordinal)!=true)
                throw new Exception("Dependency search did not expose exact reference.");
            CaptureTestWindow(dependency,"studio-group-dashboard-dependency-search");
        }finally{dependency.Close();await dc;}
        Guid current=Guid.NewGuid(),saved=Guid.NewGuid(),entity=Guid.NewGuid();
        var rows=new[]{
            new CSharpBindingUsage(current,"Зал","Current.forgeScene",null,true,entity,"Таймер",true,new SceneCSharpBehaviour("Timer")),
            new CSharpBindingUsage(saved,"Зал","Saved.forgeScene",null,false,Guid.NewGuid(),"Таймер",false,new SceneCSharpBehaviour("Timer"))
        };
        var uses=new CSharpBindingUsageWindow("Timer",rows,true);var uc=uses.ShowDialog<CSharpBindingUsage?>(this);
        try{
            var list=Field<ListBox>(uses,"BoundUsageRows");var go=Field<Button>(uses,"BoundUsageGo");
            Field<TextBox>(uses,"BoundUsageSearch").Text=saved.ToString("D");await Task.Delay(80);
            if(list.Items.OfType<CSharpBindingUsage>().Single()!=rows[1])throw new Exception("C# usage scene identity missing.");
            list.SelectedIndex=0;await Task.Delay(80);
            if(go.IsEnabled||Field<SelectableTextBlock>(uses,"BoundUsageDetail").Text?.Contains(saved.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("Dirty external scene navigation was not protected.");
            Field<TextBox>(uses,"BoundUsageSearch").Text="";Field<ComboBox>(uses,"BoundUsageScope").SelectedIndex=1;await Task.Delay(80);
            if(list.Items.OfType<CSharpBindingUsage>().Single()!=rows[0]||go.IsEnabled)throw new Exception("C# usage filter redirected implicit selection.");
            list.SelectedIndex=0;await Task.Delay(80);CaptureTestWindow(uses,"studio-group-dashboard-csharp-bindings");
            Click(go);if(await uc!=rows[0])throw new Exception("C# usage selected incorrect object.");
        }finally{if(uses.IsVisible)uses.Close(null);await uc;}
        var search=new CSharpProjectSearchWindow(()=>[new("A.cs","// A\n// needle here"),new("B.cs","// B\n// needle there")],"needle",false);
        var sc=search.ShowDialog<CSharpProjectMatch?>(this);
        try{
            Click(Field<Button>(search,"CodeProjectSearchRun"));await Task.Delay(80);
            var results=Field<ListBox>(search,"CodeProjectMatches");var open=Field<Button>(search,"CodeProjectOpen");
            Field<ComboBox>(search,"CodeProjectFileFilter").SelectedIndex=2;await Task.Delay(80);
            if(results.Items.OfType<CSharpProjectMatch>().Single().Source.Name!="B.cs"||open.IsEnabled)throw new Exception("C# file filter selected unintended match.");
            results.SelectedIndex=0;await Task.Delay(80);
            var preview=Field<TextBox>(search,"CodeProjectContext");
            if(preview.Text?.Contains("needle there",StringComparison.Ordinal)!=true||!open.IsEnabled)throw new Exception("C# context did not show exact acquired source.");
            CaptureTestWindow(search,"studio-group-dashboard-csharp-search");
            Field<TextBox>(search,"CodeProjectQuery").Text="changed";await Task.Delay(80);
            if(open.IsEnabled||!string.IsNullOrEmpty(preview.Text))throw new Exception("C# stale search remained navigable.");
        }finally{if(search.IsVisible)search.Close(null);await sc;}
        var drafts=new CSharpDraftsWindow([new("A.cs","// one","// changed",false),new("B.cs","// saved","// draft",true)]);
        var rc=drafts.ShowDialog<CSharpDraftReview?>(this);
        try{
            var list=Field<ListBox>(drafts,"CodeDraftsList");
            Field<TextBox>(drafts,"CodeDraftSearch").Text="B.cs";await Task.Delay(80);
            if(list.Items.OfType<CSharpDraftReview>().Single().Name!="B.cs"||Field<Button>(drafts,"CodeDraftResume").IsEnabled)
                throw new Exception("C# draft filter remapped prior selection.");
            list.SelectedIndex=0;await Task.Delay(80);
            if(Field<TextBox>(drafts,"CodeDraftPending").Text!="// draft"||Field<TextBox>(drafts,"CodeDraftOriginal").Text!="// saved")
                throw new Exception("C# draft comparison did not show exact buffers.");
            CaptureTestWindow(drafts,"studio-group-dashboard-csharp-drafts");
        }finally{if(drafts.IsVisible)drafts.Close(null);await rc;}
    }


    /// <summary>Review explicit bulk effect removal with protected graph objects and UUID filters; never mutate source.</summary>
    private async Task VerifyStudioGroupEffectRemovalAsync(ForgeSceneManifest scene)
    {
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        var first=SceneShadow2D.Write(SceneParticleEmitter.Write(SceneLighting2D.Write(Object("Свет",0),PointLight2D.Default),
            ProjectForge.Gameplay.ParticleEmitterSettings.Default),ShadowBox2D.Default);
        var second=SceneBox2D.Write(SceneLighting2D.Write(Object("Свет",40),PointLight2D.Default),new SceneBox2D(20,20));
        var third=Object("Без эффекта",80);
        var fixture=scene with{Entities=[first,second,third]};var selected=fixture.Entities;
        var empty=new HashSet<Guid>();
        var request=new GroupEffectEditRequest(GroupEffectMode.Remove,PointLight2D.Default,GroupEffectMode.Remove,
            ProjectForge.Gameplay.ParticleEmitterSettings.Default,GroupEffectMode.Remove,ShadowBox2D.Default,false);
        var denied=GroupEffectEditPlan.Review(fixture,selected,request,empty,empty);
        if(denied.CanApply||!ReferenceEquals(fixture,denied.Scene)||denied.Rows[0].Blocked!="GroupEffectRemoveGraphUnavailable")
            throw new Exception("Unverified graph did not block effect removal.");
        var graphGuard=new GroupComponentRemovalGuard(true,"test",new HashSet<Guid>{second.Id});
        var guarded=GroupEffectEditPlan.Review(fixture,selected,request,empty,empty,graphGuard);
        if(guarded.CanApply||!ReferenceEquals(fixture,guarded.Scene)||guarded.Rows[1].Blocked!="GroupEffectRemoveReferenced")
            throw new Exception("Graph-addressed effect target was not protected.");
        var guard=GroupComponentRemovalGuard.From(null);
        var dialog=new GroupEffectEditWindow(fixture,selected,empty,empty,guard);
        var closed=dialog.ShowDialog<GroupEffectEditReview?>(this);
        GroupEffectEditReview? result=null;
        try{
            Field<ComboBox>(dialog,"GroupEffectEditLightMode").SelectedIndex=(int)GroupEffectMode.Remove;
            Field<ComboBox>(dialog,"GroupEffectEditParticleMode").SelectedIndex=(int)GroupEffectMode.Remove;
            Field<ComboBox>(dialog,"GroupEffectEditShadowMode").SelectedIndex=(int)GroupEffectMode.Remove;
            var rows=Field<ListBox>(dialog,"GroupEffectEditRows");var search=Field<TextBox>(dialog,"GroupEffectEditSearch");
            var apply=Field<Button>(dialog,"GroupEffectEditApply");
            search.Text=second.Id.ToString("D");await Task.Delay(60);
            if(rows.Items.Count!=1||rows.Items.OfType<GroupEffectEditRow>().Single().Id!=second.Id||
                !apply.IsEnabled||!Equals(apply.Content,EditorLocalization.Get("GroupEffectRemoveApply")))
                throw new Exception("Effect removal review lost exact filtered identity.");
            search.Text="";Field<ComboBox>(dialog,"GroupEffectEditFilter").SelectedIndex=1;await Task.Delay(60);
            if(rows.Items.Count!=2)throw new Exception("Effect removal changed filter incorrect.");
            CaptureTestWindow(dialog,"studio-group-dashboard-effect-removal");
            Click(apply);result=await closed;
        }finally{if(dialog.IsVisible)dialog.Close();await closed;}
        if(result is not {CanApply:true,RemovesEffects:true}||result.Scene.Entities.Any(e=>SceneLighting2D.Read(e).HasValue||
            SceneParticleEmitter.Read(e).HasValue||SceneShadow2D.Read(e).HasValue)||SceneBox2D.Read(result.Scene.Entities[1])!=SceneBox2D.Read(second)||
            !ReferenceEquals(result.Scene.Entities[2],third)||SceneLighting2D.Read(first) is null)
            throw new Exception("Group effect removal lost other data or changed original.");
    }

    /// <summary>Review contact sound and decorative motion with duplicate names, exact identities and bounded input.</summary>
    private async Task VerifyStudioMotionSoundChoicesAsync(ForgeSceneManifest scene)
    {
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        var decorA=ForgeSceneSprite2D.Write(Object("Декор",40),"Assets/Sprites/decor.png");
        var decorB=ForgeSceneSprite2D.Write(Object("Декор",80),"Assets/Sprites/decor.png");
        var bodyA=SceneBox2D.Write(Object("Ящик",120),new SceneBox2D(20,20,Dynamic:true));
        var bodyB=SceneBox2D.Write(Object("Ящик",160),new SceneBox2D(20,20,Dynamic:true));
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Камень",Sound=new ForgeMaterialSound("Assets/Audio/contact.wav",80)};
        var floor=SceneMaterials.Assign(SceneBox2D.Write(Object("Пол",200),new SceneBox2D(80,20)),material);
        var fixture=scene with{Entities=[decorA,decorB,bodyA,bodyB,floor]};
        var draft=SceneGraphDraft.Create("Движение и звук",ProjectService.GraphTriggers(fixture),sceneEntities:ProjectService.GraphEntities(fixture));
        var document=draft.Document;
        var motion=new DecorativeMotionRecipePanel(fixture,document){IsVisible=true};
        var dialog=new Window{Title=EditorLocalization.Get("GraphDecorMotionTarget"),Width=720,Height=690,Content=new ScrollViewer{Content=motion}};
        var closed=dialog.ShowDialog(this);
        try{
            var search=Field<TextBox>(dialog,"DecorMotionTargetSearch");var target=Field<ComboBox>(dialog,"DecorMotionTarget");
            search.Text=decorA.Id.ToString("D");await Task.Delay(60);
            if(target.Items.Count!=1)throw new Exception("Decorative target UUID filter failed.");
            target.SelectedIndex=0;
            Field<TextBox>(dialog,"DecorMotionPeriod").Text="31";await Task.Delay(60);
            if(motion.Read() is not null||motion.Error()!="DecorMotionPeriodRange")throw new Exception("Odd cycle period was not explained.");
            Field<TextBox>(dialog,"DecorMotionPeriod").Text="120";
            Field<TextBox>(dialog,"DecorMotionAmplitude").Text="60";
            Field<ComboBox>(dialog,"DecorMotionDirection").SelectedIndex=1;await Task.Delay(60);
            if(motion.Read()?.Target!=decorA.Id||Field<TextBlock>(dialog,"DecorMotionPathPreview").Text!=EditorLocalization.Format("DecorMotionPathPreview",60,-60,120))
                throw new Exception("Decorative path preview disagrees with exact cycle.");
            CaptureTestWindow(dialog,"studio-group-dashboard-motion-recipe");
        }finally{if(dialog.IsVisible)dialog.Close();await closed;}
        var sound=new ContactSoundRecipePanel(fixture,[material],document){IsVisible=true};
        dialog=new Window{Title=EditorLocalization.Get("GraphContactSoundFirstLabel"),Width=740,Height=650,Content=new ScrollViewer{Content=sound}};
        closed=dialog.ShowDialog(this);
        try{
            var first=Field<ComboBox>(dialog,"GraphContactSoundFirst");var search=Field<TextBox>(dialog,"GraphContactSoundFirstSearch");
            var second=Field<ComboBox>(dialog,"GraphContactSoundSecond");
            search.Text=bodyA.Id.ToString("D");await Task.Delay(60);first.SelectedIndex=0;
            second.SelectedItem=second.Items.OfType<ContactSoundRecipeSettings.Body>().Single(item=>item.Id==floor.Id);await Task.Delay(80);
            if(sound.Read()?.DynamicBody!=bodyA.Id||sound.Read()?.SoundTarget!=floor.Id)throw new Exception("Contact material was not selected exactly.");
            search.Text=bodyB.Id.ToString("D");await Task.Delay(80);
            if(sound.Read()?.DynamicBody!=bodyA.Id||sound.Read()?.SoundTarget!=floor.Id)
                throw new Exception("Contact search discarded a previously selected pair.");
            CaptureTestWindow(dialog,"studio-group-dashboard-contact-recipe");
            first.SelectedIndex=1;await Task.Delay(80);
            if(sound.Read()?.DynamicBody==bodyA.Id)throw new Exception("New explicit contact body did not replace old selection.");
        }finally{if(dialog.IsVisible)dialog.Close();await closed;}
        if(!ReferenceEquals(document,draft.Document))throw new Exception("Recipe previews modified the graph.");
    }

    /// <summary>Filter duplicate-name objects by exact UUID across searches, preserving explicitly selected authoring choices.</summary>
    private async Task VerifyStudioRecipeSearchAsync(ForgeSceneManifest scene)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(16,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var first=ForgeSceneSprite2D.Write(Zone("Кристалл",60),"Assets/Sprites/crystal.png");
        var second=ForgeSceneSprite2D.Write(Zone("Кристалл",100),"Assets/Sprites/crystal.png");
        var other=ForgeSceneSprite2D.Write(Zone("Монета",140),"Assets/Sprites/coin.png");
        var exitA=Zone("Выход",180);var exitB=Zone("Выход",220);
        var fixture=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,first,second,other,exitA,exitB]});
        var draft=SceneGraphDraft.Create("Поиск рецептов",ProjectService.GraphTriggers(fixture),sceneEntities:ProjectService.GraphEntities(fixture));
        var document=draft.Document;
        var panel=new CollectionObjectiveRecipePanel(fixture,document){IsVisible=true};
        var dialog=new Window{Title=EditorLocalization.Get("GraphCollectionObjectiveHelp"),Width=720,Height=820,
            Content=new ScrollViewer{Content=panel}};
        var closed=dialog.ShowDialog(this);
        try{
            var search=Field<TextBox>(dialog,"CollectionObjectiveGroupSearch");var items=Field<ListBox>(dialog,"CollectionObjectiveGroupItems");
            var all=Field<Button>(dialog,"CollectionObjectiveGroupSelectAll");
            search.Text=first.Id.ToString("D");await Task.Delay(60);
            if(items.Items.Count!=1||!all.IsEnabled)throw new Exception("Exact pickup search lost match.");
            Click(all);search.Text=second.Id.ToString("D");await Task.Delay(60);Click(all);
            search.Text="Нет такого предмета";await Task.Delay(60);
            var count=Field<TextBlock>(dialog,"CollectionObjectiveGroupSearchCount");
            if(items.Items.Count!=0||all.IsEnabled||count.Text?.Contains(EditorLocalization.Format("RecipeGroupSelected",2,0,0,3),StringComparison.Ordinal)!=true)
                throw new Exception("Filtered selection lost hidden identities or count.");
            var route=Field<ComboBox>(dialog,"CollectionObjectiveExit");var routeSearch=Field<TextBox>(dialog,"CollectionObjectiveExitSearch");
            routeSearch.Text=exitA.Id.ToString("D");await Task.Delay(60);route.SelectedIndex=0;await Task.Delay(60);
            if(panel.Read()?.Exit!=exitA.Id||panel.Read()?.Group.Entities.ToHashSet().SetEquals([first.Id,second.Id])!=true)
                throw new Exception("Recipe choice failed to retain both explicit objects.");
            var threshold=Field<TextBox>(dialog,"CollectionObjectiveThreshold");threshold.Text="3";await Task.Delay(60);
            if(panel.Read() is not null||Field<TextBlock>(dialog,"CollectionObjectivePreview").Text!=EditorLocalization.Format("RecipeAchievableLimit",2))
                throw new Exception("Invalid achievable threshold did not explain exact limit.");
            threshold.Text="2";await Task.Delay(60);
            routeSearch.Text=exitB.Id.ToString("D");await Task.Delay(60);
            if(route.Items.Count!=2||panel.Read()?.Exit!=exitA.Id)throw new Exception("Choice search silently replaced the current UUID.");
            route.SelectedIndex=1;await Task.Delay(100);
            if(route.Items.Count!=1||panel.Read()?.Exit!=exitB.Id)throw new Exception("Explicit new choice was not retained.");
            search.Text="";await Task.Delay(60);CaptureTestWindow(dialog,"studio-group-dashboard-recipe-search");
            Click(Field<Button>(dialog,"CollectionObjectiveGroupClear"));await Task.Delay(60);
            if(panel.Read() is not null||items.SelectedItems!.Count!=0)throw new Exception("Clear did not remove all exact identities.");
        }finally{if(dialog.IsVisible)dialog.Close();await closed;}
        if(!ReferenceEquals(document,draft.Document))throw new Exception("Recipe search changed graph.");
    }

    /// <summary>Exercise exact recipe examples and dialogue playback without changing any saved scenes or draft graphs.</summary>
    private async Task VerifyStudioCraftDialogueExamplesAsync(ForgeSceneManifest scene,DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(16,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var craft=Zone("Верстак",60);var storage=Zone("Хранилище",120);
        var fixture=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,craft,storage]});
        SceneGraphDraft Draft()=>SceneGraphDraft.Create("Пример",ProjectService.GraphTriggers(fixture),sceneEntities:ProjectService.GraphEntities(fixture));
        var cd=Draft();cd.AttachCrafting(fixture,craft,new("Craft.Wood",3,"Craft.Fiber",2,"Craft.Kits",1,"Создано","E",null));
        var sd=Draft();sd.AttachStorageTransfer(fixture,storage,new("Carry.Stock","Stored.Stock",2,10,5,"E",null,"Q",null));
        var beforeCraft=cd.Document;var beforeStorage=sd.Document;
        var crafting=new CraftingEditWindow(cd.CraftingEdits(fixture).Single(),craft);var cc=crafting.ShowDialog<CraftingSettings?>(this);
        try{
            Field<TextBox>(crafting,"CraftPreviewFirst").Text="3";Field<TextBox>(crafting,"CraftPreviewSecond").Text="2";
            Field<TextBox>(crafting,"CraftPreviewOutput").Text=int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);await Task.Delay(60);
            var result=Field<TextBlock>(crafting,"CraftPreviewResult");var apply=Field<Button>(crafting,"CraftEditApply");
            if(result.Text!=EditorLocalization.Get("ScriptQuestRewardFull")||apply.IsEnabled)throw new Exception("Craft preview lost overflow guard.");
            Field<TextBox>(crafting,"CraftPreviewOutput").Text="0";await Task.Delay(60);
            if(result.Text?.Contains(EditorLocalization.Format("RecipeQuestValue","Craft.Kits",0,1),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Craft preview lost atomic output.");
            CaptureTestWindow(crafting,"studio-group-dashboard-craft-example");
        }finally{if(crafting.IsVisible)crafting.Close(null);await cc;}
        var transfer=new StorageTransferEditWindow(sd.StorageTransferEdits(fixture).Single(),storage);var sc=transfer.ShowDialog<StorageTransferSettings?>(this);
        try{
            Field<TextBox>(transfer,"StoragePreviewCarry").Text="4";Field<TextBox>(transfer,"StoragePreviewStored").Text="4";await Task.Delay(60);
            var result=Field<TextBlock>(transfer,"StoragePreviewResult");var apply=Field<Button>(transfer,"StorageEditApply");
            if(result.Text?.Contains(EditorLocalization.Format("ScriptStorageStoredFull",5,2),StringComparison.Ordinal)!=true||apply.IsEnabled)throw new Exception("Storage preview ignored capacity.");
            Click(Field<Button>(transfer,"StoragePreviewWithdraw"));await Task.Delay(60);
            if(result.Text?.Contains(EditorLocalization.Format("RecipeQuestValue","Carry.Stock",4,6),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Storage preview missed reverse transfer.");
            CaptureTestWindow(transfer,"studio-group-dashboard-storage-example");
        }finally{if(transfer.IsVisible)transfer.Close(null);await sc;}
        if(!ReferenceEquals(beforeCraft,cd.Document)||!ReferenceEquals(beforeStorage,sd.Document))throw new Exception("Economy preview edited graph.");
        var copy=new DialogueLabCopy("Проводник","Куда идём?","Лес","Порт","Тропа в лесу","Огни порта","Лес найден!","Порт найден!") with{Proximity=true};
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Studio dialogue example",Path.GetFullPath("samples/2D-Demo"),dialogueLab:true,dialogueCopy:copy);
        var level=await _projectService.LoadMainSceneAsync(project);
        var graph=await ProjectService.ReadSceneGraphSourceAsync(project,level)??throw new Exception("Studio dialogue fixture missing graph.");
        var dd=new SceneGraphDraft(graph.Document,ProjectService.GraphTriggers(level),sceneEntities:ProjectService.GraphEntities(level),
            sceneButtons:ProjectService.GraphButtons(level),hudElements:ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level),
            dynamicBodies:ProjectService.GraphDynamicBodies(level),solidBodies:ProjectService.GraphSolidBodies(level));
        var shape=dd.DialogueText()??throw new Exception("Studio dialogue fixture missing exact shape.");var original=dd.Document;
        var textDialog=new DialogueExistingTextWindow(shape);var tc=textDialog.ShowDialog<DialogueGraphText?>(this);
        try{
            Click(Field<Button>(textDialog,"DialogueTextPreviewEnter"));await Task.Delay(60);Click(Field<Button>(textDialog,"DialogueTextPreviewRight"));await Task.Delay(60);
            var result=Field<TextBlock>(textDialog,"DialogueTextPreviewCaption");var apply=Field<Button>(textDialog,"DialogueExistingApply");
            if(result.Text!="Огни порта"||apply.IsEnabled)throw new Exception("Dialogue preview lost exact right branch.");
            CaptureTestWindow(textDialog,"studio-group-dashboard-dialogue-text-example");
            Click(Field<Button>(textDialog,"DialogueTextPreviewNext"));await Task.Delay(60);
            if(result.Text!="Порт найден!"||apply.IsEnabled)throw new Exception("Dialogue preview lost exact ending.");
        }finally{if(textDialog.IsVisible)textDialog.Close(null);await tc;}
        var explicitKey=new DialogueInteractionWindow(level,shape);var ic=explicitKey.ShowDialog<DialogueInteractionSettings?>(this);
        try{
            var apply=Field<Button>(explicitKey,"DialogueInteractionApply");bool initialApply=apply.IsEnabled;
            Click(Field<Button>(explicitKey,"DialogueInteractionPreviewEnter"));await Task.Delay(60);
            var result=Field<TextBlock>(explicitKey,"DialogueInteractionPreviewCaption");
            if(result.Text!=Field<TextBox>(explicitKey,"DialogueInteractionPrompt").Text)throw new Exception("Explicit dialogue preview skipped waiting prompt.");
            Click(Field<Button>(explicitKey,"DialogueInteractionPreviewPress"));await Task.Delay(60);
            if(result.Text?.Contains("Куда идём?",StringComparison.Ordinal)!=true||apply.IsEnabled!=initialApply)
                throw new Exception("Explicit dialogue preview ignored interaction.");
            CaptureTestWindow(explicitKey,"studio-group-dashboard-dialogue-input-example");
        }finally{if(explicitKey.IsVisible)explicitKey.Close(null);await ic;}
        if(!ReferenceEquals(original,dd.Document))throw new Exception("Dialogue preview edited graph.");
    }

    /// <summary>Exercise read-only economy, gate, switch and countdown examples against exact recognized recipes.</summary>
    private async Task VerifyStudioEconomyPuzzleExamplesAsync(ForgeSceneManifest scene)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(16,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var quest=Zone("Обмен",60);var objective=Zone("Цель",120);var portal=Zone("Выход",180);
        var first=ForgeSceneSprite2D.Write(Zone("Ключ",220),"Assets/Sprites/key.png");
        var second=ForgeSceneSprite2D.Write(Zone("Ключ",260),"Assets/Sprites/key.png");
        var station=Zone("Переключатель",300);var lamp=ForgeSceneSprite2D.Write(Object("Индикатор",340),"Assets/Sprites/lamp.png");
        var exit=Zone("Ворота",380);var timer=Zone("Таймер",420);
        var fixture=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,quest,objective,portal,first,second,station,lamp,exit,timer]});
        var target=fixture with{SceneId=Guid.NewGuid(),Name="Архив"};
        SceneGraphDraft Draft()=>SceneGraphDraft.Create("Примеры",ProjectService.GraphTriggers(fixture),[target.SceneId],ProjectService.GraphEntities(fixture));
        var qd=Draft();qd.AttachQuestTurnIn(fixture,quest,new("Items.Stock",3,"Quest.Done","Готово","E",null,QuestTurnInAction.Stay,RewardKey:"Gold.Count",RewardAmount:2));
        var od=Draft();od.AttachObjectiveGate(objective,new("Items.Stock",3,"Нужны предметы.",ObjectiveGateAction.Win));
        var cd=Draft();cd.AttachPersistentCollectible(first,new("Keys.Stock",1,"Ключи"));cd.AttachPersistentCollectible(second,new("Keys.Stock",1,"Ключи"));
        cd.AttachLockedPortal(fixture,portal,new("Keys.Stock",2,"Нужны ключи.","E",null,target.SceneId));
        var sd=Draft();sd.InsertSwitchPuzzle(fixture,new(station.Id,lamp.Id,exit.Id,new("Switch.State","Включён","Выключен","E",null),"Включите питание.",ObjectiveGateAction.Win,null));
        var td=Draft();td.AttachTimedActivation(fixture,timer,new("Timer.Remaining",2,"Таймер запущен","Время вышло","E",null));
        var books=new[]{qd,od,cd,sd,td};var originals=books.Select(d=>d.Document).ToArray();
        var delivery=new QuestTurnInEditWindow(qd.QuestTurnInEdits(fixture).Single(),quest,[]);var qc=delivery.ShowDialog<QuestTurnInEditValues?>(this);
        try{
            Field<TextBox>(delivery,"QuestPreviewStock").Text="3";Field<TextBox>(delivery,"QuestPreviewReward").Text=int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await Task.Delay(60);var result=Field<TextBlock>(delivery,"QuestPreviewResult");var apply=Field<Button>(delivery,"QuestEditApply");
            if(result.Text!=EditorLocalization.Get("ScriptQuestRewardFull")||apply.IsEnabled)throw new Exception("Quest sample ignored reward overflow.");
            Field<TextBox>(delivery,"QuestPreviewReward").Text="5";await Task.Delay(60);
            if(result.Text?.Contains(EditorLocalization.Format("RecipeQuestValue","Gold.Count",5,7),StringComparison.Ordinal)!=true||apply.IsEnabled)throw new Exception("Quest sample lost transactional reward.");
            CaptureTestWindow(delivery,"studio-group-dashboard-quest-example");
            Field<CheckBox>(delivery,"QuestPreviewCompleted").IsChecked=true;await Task.Delay(60);
            if(result.Text!=EditorLocalization.Get("ScriptQuestAlready"))throw new Exception("Quest sample ignored prior completion.");
        }finally{if(delivery.IsVisible)delivery.Close(null);await qc;}
        var gate=new ObjectiveGateEditWindow(od.ObjectiveGateEdits(fixture).Single(),fixture,[],[]);var oc=gate.ShowDialog<ObjectiveGateEditValues?>(this);
        try{
            Field<TextBox>(gate,"ObjectivePreviewValue").Text="3";await Task.Delay(60);
            if(Field<TextBlock>(gate,"ObjectivePreviewResult").Text?.Contains(EditorLocalization.Get("ScriptObjectiveWin"),StringComparison.Ordinal)!=true||
                Field<Button>(gate,"ObjectiveEditApply").IsEnabled)throw new Exception("Gate sample missed exact threshold.");
            CaptureTestWindow(gate,"studio-group-dashboard-objective-example");
        }finally{if(gate.IsVisible)gate.Close(null);await oc;}
        var collection=new CollectionPortalEditWindow(cd.CollectionPortalEdits(fixture).Single(),fixture);var cc=collection.ShowDialog<CollectionPortalEditValues?>(this);
        try{
            Field<TextBox>(collection,"CollectionPortalPreviewStock").Text="2";await Task.Delay(60);
            if(Field<TextBlock>(collection,"CollectionPortalPreviewResult").Text?.Contains(target.SceneId.ToString("D"),StringComparison.Ordinal)!=true||
                Field<Button>(collection,"CollectionPortalApply").IsEnabled)throw new Exception("Finite portal example lost exact destination.");
            CaptureTestWindow(collection,"studio-group-dashboard-collection-portal-example");
        }finally{if(collection.IsVisible)collection.Close(null);await cc;}
        var puzzle=new SwitchPuzzleEditWindow(sd.SwitchPuzzleEdits(fixture).Single(),fixture,[]);var sc=puzzle.ShowDialog<SwitchPuzzleEditValues?>(this);
        try{
            Click(Field<Button>(puzzle,"SwitchPuzzlePreviewToggle"));await Task.Delay(60);
            var result=Field<TextBlock>(puzzle,"SwitchPuzzlePreviewState");
            if(result.Text?.Contains("Switch.State = 1",StringComparison.Ordinal)!=true||Field<Button>(puzzle,"SwitchPuzzleEditApply").IsEnabled)
                throw new Exception("Puzzle sample missed binary toggle.");
            CaptureTestWindow(puzzle,"studio-group-dashboard-switch-example");
            Click(Field<Button>(puzzle,"SwitchPuzzlePreviewToggle"));await Task.Delay(60);
            if(result.Text?.Contains("Switch.State = 0",StringComparison.Ordinal)!=true)throw new Exception("Puzzle sample did not turn off.");
        }finally{if(puzzle.IsVisible)puzzle.Close(null);await sc;}
        var timed=new TimedActivationEditWindow(td.TimedActivationEdits(fixture).Single(),timer,fixture,null);var tc=timed.ShowDialog<TimedActivationEditValues?>(this);
        try{
            var begin=Field<Button>(timed,"TimedPreviewStart");var tick=Field<Button>(timed,"TimedPreviewTick");var state=Field<TextBlock>(timed,"TimedPreviewResult");
            Click(begin);await Task.Delay(60);
            if(begin.IsEnabled||!tick.IsEnabled||Field<Button>(timed,"TimedEditApply").IsEnabled)throw new Exception("Countdown sample allowed renewal or altered draft.");
            Click(tick);await Task.Delay(60);CaptureTestWindow(timed,"studio-group-dashboard-timer-example");
            Click(tick);await Task.Delay(60);
            if(tick.IsEnabled||!begin.IsEnabled||state.Text?.Contains("Время вышло",StringComparison.Ordinal)!=true)throw new Exception("Countdown sample did not terminate exactly.");
        }finally{if(timed.IsVisible)timed.Close(null);await tc;}
        if(books.Where((d,i)=>!ReferenceEquals(d.Document,originals[i])).Any())throw new Exception("Economy/puzzle preview mutated graph.");
    }

    /// <summary>Exercise live read-only examples of recognized collectible, HUD, dialogue and proximity mechanics.</summary>
    private async Task VerifyStudioMechanicExamplesAsync(ForgeSceneManifest scene)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(16,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var sample=ForgeSceneSprite2D.Write(Zone("Кристалл",60),"Assets/Sprites/crystal.png");
        var loose=ForgeSceneSprite2D.Write(Zone("Кристалл",100),"Assets/Sprites/crystal.png");
        var portal=Zone("Выход",160);var progress=Zone("Зарядка",220);var dialogueZone=Zone("Диалог",280);
        var fixture=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,sample,loose,portal,progress,dialogueZone]});
        var hud=new ProjectForge.GameUI.HudText{Id=Guid.NewGuid(),Text="Цель",Anchor=ProjectForge.GameUI.HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=18,Color="#E1D291"};
        var layout=SceneHud.Read(fixture);fixture=SceneHud.Write(fixture,layout with{Texts=[hud]});
        var next=Guid.NewGuid();
        var draft=SceneGraphDraft.Create("Примеры механик",ProjectService.GraphTriggers(fixture),[next],ProjectService.GraphEntities(fixture),
            hudElements:ProjectService.GraphHudElements(fixture),hudTexts:ProjectService.GraphHudTexts(fixture));
        draft.AttachPersistentCollectible(sample,new("Items.Stock",2,"Кристаллы",5));
        draft.AttachPersistentCollectible(loose,new("Items.Stock",2,"Кристаллы"));
        draft.InsertMissionHudRecipe(fixture,new("Quest.Done",1,hud.Id,"Соберите кристаллы","Отнесите кристаллы","Готово","Items.Stock",3));
        draft.AttachLockedPortal(fixture,portal,new("Items.Stock",3,"Нужны кристаллы","E",null,next));
        draft.AttachProgressZone(fixture,progress,new("Charge.Value",5,2,60,"Заряжается","Заряжено"));
        var before=draft.Document;
        var pickup=new CollectibleEditWindow(fixture,draft.CollectibleEdits(fixture));var pc=pickup.ShowDialog<CollectibleEditValues?>(this);
        try{
            Field<TextBox>(pickup,"CollectibleEditSearch").Text=sample.Id.ToString("D");await Task.Delay(60);
            Click(Field<Button>(pickup,"CollectibleEditAll"));Field<TextBox>(pickup,"CollectibleEditPreviewStock").Text="4";await Task.Delay(60);
            var outcome=Field<TextBlock>(pickup,"CollectibleEditSimulation");var apply=Field<Button>(pickup,"CollectibleEditApply");
            if(outcome.Text?.Contains(EditorLocalization.Format("RecipeStockDenied",4),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Collectible simulation admitted overcapacity reward or changed authored values.");
            Field<TextBox>(pickup,"CollectibleEditSearch").Text=loose.Id.ToString("D");await Task.Delay(60);
            Click(Field<Button>(pickup,"CollectibleEditAll"));Field<TextBox>(pickup,"CollectibleEditPreviewStock").Text=int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);await Task.Delay(60);
            if(outcome.Text?.Contains(EditorLocalization.Format("RecipeStockOverflow",int.MaxValue),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Collectible simulation misrepresented atomic overflow.");
            Field<TextBox>(pickup,"CollectibleEditPreviewStock").Text="1";await Task.Delay(60);
            CaptureTestWindow(pickup,"studio-group-dashboard-collectible-preview");
        }finally{if(pickup.IsVisible)pickup.Close(null);await pc;}
        var mission=new MissionHudEditWindow(draft.MissionHudEdits(fixture).Single(),hud);var mc=mission.ShowDialog<MissionHudEditValues?>(this);
        try{
            Field<TextBox>(mission,"MissionEditPreviewProgress").Text="3";await Task.Delay(60);
            var state=Field<TextBlock>(mission,"MissionEditSimulated");var apply=Field<Button>(mission,"MissionEditApply");
            if(state.Text!="Отнесите кристаллы"||apply.IsEnabled)throw new Exception("Mission preview missed progress state.");
            Field<TextBox>(mission,"MissionEditPreviewReady").Text="1";await Task.Delay(60);
            if(state.Text!="Готово"||apply.IsEnabled)throw new Exception("Mission preview missed ready precedence.");
            CaptureTestWindow(mission,"studio-group-dashboard-mission-preview");
        }finally{if(mission.IsVisible)mission.Close(null);await mc;}
        var dialogue=new DialogueProximityWindow(fixture,before,new("Куда идти?","В сад","К башне","Сад","Башня","Пока","До встречи"));
        var dc=dialogue.ShowDialog<DialogueProximitySettings?>(this);
        try{
            Field<TextBox>(dialogue,"DialogueProximitySearch").Text=dialogueZone.Id.ToString("D");
            await Task.Delay(60);Click(Field<Button>(dialogue,"DialoguePreviewEnter"));
            var state=Field<TextBlock>(dialogue,"DialoguePreviewState");
            if(state.Text?.Contains("Куда идти?",StringComparison.Ordinal)!=true)throw new Exception("Dialogue preview did not display authored opening.");
            CaptureTestWindow(dialogue,"studio-group-dashboard-dialogue-proximity-preview");
            Click(Field<Button>(dialogue,"DialoguePreviewLeave"));
            if(state.Text!=Field<TextBox>(dialogue,"DialogueProximityPrompt").Text)throw new Exception("Dialogue outside preview lost exact caption.");
        }finally{if(dialogue.IsVisible)dialogue.Close(null);await dc;}
        var target=new PortalRepairWindow.Destination(next,"Сад","Garden.forgeScene",100,DateTime.UtcNow);
        var locked=new LockedPortalEditWindow(draft.LockedPortalEdits(fixture).Single(),portal,[target]);var lc=locked.ShowDialog<LockedPortalSettings?>(this);
        try{
            Field<TextBox>(locked,"LockedPortalPreviewStock").Text="3";await Task.Delay(60);
            var state=Field<TextBlock>(locked,"LockedPortalPreviewResult");var apply=Field<Button>(locked,"LockedPortalEditApply");
            if(state.Text?.Contains(next.ToString("D"),StringComparison.Ordinal)!=true||apply.IsEnabled)throw new Exception("Portal preview missed exact destination.");
            CaptureTestWindow(locked,"studio-group-dashboard-locked-portal-preview");
            Field<CheckBox>(locked,"LockedPortalPreviewNear").IsChecked=false;await Task.Delay(60);
            if(state.Text!=EditorLocalization.Get("RecipePortalOutside")||apply.IsEnabled)throw new Exception("Portal preview ignored proximity.");
        }finally{if(locked.IsVisible)locked.Close(null);await lc;}
        var accumulation=new ProgressZoneEditWindow(draft.ProgressZoneEdits(fixture).Single(),progress);var ac=accumulation.ShowDialog<ProgressZoneEditValues?>(this);
        try{
            var input=Field<TextBox>(accumulation,"ProgressEditPreviewStock");input.Text="4";await Task.Delay(60);
            var state=Field<TextBlock>(accumulation,"ProgressEditSimulation");var step=Field<Button>(accumulation,"ProgressEditPreviewStep");var apply=Field<Button>(accumulation,"ProgressEditApply");
            if(state.Text?.Contains(EditorLocalization.Format("RecipeProgressValue",4,5),StringComparison.Ordinal)!=true||apply.IsEnabled)throw new Exception("Progress preview overshot cap.");
            CaptureTestWindow(accumulation,"studio-group-dashboard-progress-zone-preview");
            Click(step);await Task.Delay(60);
            if(input.Text!="5"||step.IsEnabled||apply.IsEnabled)throw new Exception("Preview tick changed settings or did not stop at cap.");
        }finally{if(accumulation.IsVisible)accumulation.Close(null);await ac;}
        if(!ReferenceEquals(before,draft.Document))throw new Exception("Mechanic examples changed the authored document.");
    }

    /// <summary>Exercise preview-only recipe controls and exact targets without changing authored values.</summary>
    private async Task VerifyStudioMechanicPreviewsAsync(ForgeSceneManifest scene)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(16,30,IsTrigger:true));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var npc=Zone("Собеседник",60);var portal=Zone("Развилка",120);var gate=Zone("Условие",180);
        var fixture=new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,npc,portal,gate]});
        var first=fixture with{SceneId=Guid.NewGuid(),Name="Сад"};var second=fixture with{SceneId=Guid.NewGuid(),Name="Башня"};
        var draft=SceneGraphDraft.Create("Предпросмотр",ProjectService.GraphTriggers(fixture),[first.SceneId,second.SceneId],ProjectService.GraphEntities(fixture));
        draft.AttachBranchConversation(fixture,npc,new("Dialogue.Choice","Куда идти?","Выбран сад","Выбрана башня","1",null,"2",null));
        draft.AttachChoicePortal(portal,new("Dialogue.Choice",first.SceneId,second.SceneId,"Сначала сделайте выбор."));
        draft.AttachCompositeGate(gate,new("Quest.A",2,"Quest.B",3,"Нужны предметы.",ObjectiveGateAction.Win));
        var before=draft.Document;
        var shape=draft.BranchConversationEdits(fixture).Single();
        var branch=new BranchConversationEditWindow(shape,npc);var bc=branch.ShowDialog<BranchConversationEdit?>(this);
        try{
            Click(Field<Button>(branch,"BranchEditPreviewSecond"));await Task.Delay(60);
            if(Field<TextBlock>(branch,"BranchEditPlayerResponse").Text!="Выбрана башня"||Field<Button>(branch,"BranchEditApply").IsEnabled)
                throw new Exception("Dialogue simulation affected authored values.");
            CaptureTestWindow(branch,"studio-group-dashboard-branch-preview");
        }finally{if(branch.IsVisible)branch.Close(null);await bc;}
        var pshape=draft.ChoicePortalEdits(fixture).Single();
        var routes=new[]{new PortalRepairWindow.Destination(first.SceneId,"Сад","Garden.forgeScene",100,DateTime.UtcNow),
            new PortalRepairWindow.Destination(second.SceneId,"Башня","Tower.forgeScene",100,DateTime.UtcNow)};
        var choice=new ChoicePortalEditWindow(pshape,portal,routes);var pc=choice.ShowDialog<ChoicePortalSettings?>(this);
        try{
            Click(Field<Button>(choice,"ChoicePortalPreviewSecond"));await Task.Delay(60);
            if(Field<TextBlock>(choice,"ChoicePortalPreviewRoute").Text?.Contains(second.SceneId.ToString("D"),StringComparison.Ordinal)!=true||
                Field<Button>(choice,"ChoicePortalEditApply").IsEnabled)throw new Exception("Portal simulation did not preserve route.");
            Field<TextBox>(choice,"ChoicePortalEditFirstSearch").Text=second.SceneId.ToString("D");await Task.Delay(60);
            if((Field<ComboBox>(choice,"ChoicePortalEditFirst").SelectedItem as PortalRepairWindow.Destination)!=routes[0]||
                Field<Button>(choice,"ChoicePortalEditApply").IsEnabled)throw new Exception("Portal lookup changed selection.");
            CaptureTestWindow(choice,"studio-group-dashboard-choice-portal-preview");
        }finally{if(choice.IsVisible)choice.Close(null);await pc;}
        var cshape=draft.CompositeGateEdits(fixture).Single();
        var composite=new CompositeGateEditWindow(cshape,gate,[first,second]);var cc=composite.ShowDialog<CompositeGateEditValues?>(this);
        try{
            var output=Field<TextBlock>(composite,"CompositeEditSimulated");var apply=Field<Button>(composite,"CompositeEditApply");
            Field<CheckBox>(composite,"CompositeEditPreviewFirstMet").IsChecked=true;await Task.Delay(60);
            if(output.Text?.Contains(EditorLocalization.Get("RecipePreviewBlocked"),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Composite AND simulation opened gate with one condition.");
            Field<CheckBox>(composite,"CompositeEditPreviewSecondMet").IsChecked=true;await Task.Delay(60);
            if(output.Text?.Contains(EditorLocalization.Get("RecipePreviewPass"),StringComparison.Ordinal)!=true||apply.IsEnabled)
                throw new Exception("Composite AND simulation failed to show success without editing.");
            CaptureTestWindow(composite,"studio-group-dashboard-composite-gate-preview");
        }finally{if(composite.IsVisible)composite.Close(null);await cc;}
        if(!ReferenceEquals(before,draft.Document))throw new Exception("Recipe preview mutated graph.");
    }


    /// <summary>Review recovery without changing the saved scene; only explicit publication creates external files.</summary>
    private async Task VerifyStudioRecoveryAsync(ForgeProjectManifest project,ForgeSceneManifest scene,DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        var source=Path.Combine(root.FullName,ProjectService.SuggestRecoveryFileName());
        var output=Path.Combine(root.FullName,"RecoveryStudio-"+Guid.NewGuid().ToString("N")+".forgeScene");
        var copy=new RecoveryCopyWindow("",path=>ProjectService.SaveSceneRecoveryCopyAsync(project,scene,null,path));
        var cc=copy.ShowDialog(this);
        try{
            var save=Field<Button>(copy,"RecoveryCopySave");var path=Field<TextBox>(copy,"RecoveryCopyPath");
            if(save.IsEnabled)throw new Exception("Recovery allowed an empty destination.");
            path.Text=source;await Task.Delay(80);
            if(!save.IsEnabled||File.Exists(source))throw new Exception("Recovery copy published before confirmation.");
            CaptureTestWindow(copy,"studio-group-dashboard-recovery-copy");
            Click(save);for(int i=0;i<200&&copy.WrittenPath is null;i++)await Task.Delay(25);
            if(copy.WrittenPath!=source||!File.Exists(source)||!Field<Button>(copy,"RecoveryCopyPathAction").IsVisible)
                throw new Exception("Recovery copy did not publish the exact destination.");
            CaptureTestWindow(copy,"studio-group-dashboard-recovery-copy-done");
            copy.Close();
        }finally{if(copy.IsVisible)copy.Close();await cc;}
        var extract=new RecoveryExtractWindow(project,()=>true);var ec=extract.ShowDialog(this);
        try{
            var inspect=Field<Button>(extract,"RecoveryExtractInspect");var save=Field<Button>(extract,"RecoveryExtractSave");
            var input=Field<TextBox>(extract,"RecoveryExtractSource");var destination=Field<TextBox>(extract,"RecoveryExtractOutput");
            var ack=Field<CheckBox>(extract,"RecoveryExtractAcknowledge");
            if(inspect.IsEnabled||save.IsEnabled)throw new Exception("Recovery extraction enabled before source selection.");
            input.Text=source;await Task.Delay(80);Click(inspect);
            for(int i=0;i<200&&!ack.IsEnabled;i++)await Task.Delay(25);
            if(!ack.IsEnabled||save.IsEnabled)throw new Exception("Recovery inspection skipped acknowledgment.");
            destination.Text="";ack.IsChecked=true;await Task.Delay(80);
            if(save.IsEnabled)throw new Exception("Recovery extraction accepted an empty destination.");
            destination.Text=output;await Task.Delay(80);
            if(!save.IsEnabled||File.Exists(output))throw new Exception("Recovery destination review was not read-only.");
            CaptureTestWindow(extract,"studio-group-dashboard-recovery-extract");
            input.Text=source+".changed";await Task.Delay(80);
            if(save.IsEnabled||ack.IsChecked==true||File.Exists(output))throw new Exception("Changed recovery source retained authorization.");
            input.Text=source;await Task.Delay(80);Click(inspect);
            for(int i=0;i<200&&!ack.IsEnabled;i++)await Task.Delay(25);
            destination.Text=output;ack.IsChecked=true;await Task.Delay(80);Click(save);
            for(int i=0;i<200&&extract.WrittenPath is null;i++)await Task.Delay(25);
            if(extract.WrittenPath!=output||!File.Exists(output)||save.IsEnabled)throw new Exception("Recovery extraction did not publish the exact reviewed output.");
            CaptureTestWindow(extract,"studio-group-dashboard-recovery-extract-done");extract.Close();
        }finally{if(extract.IsVisible)extract.Close();await ec;}
    }


    /// <summary>Open a temporary graph editor and review its analysis windows without publishing authored changes.</summary>
    private async Task VerifyStudioGraphReviewWindowsAsync(ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        var graph=new GraphEditorWindow(project,scene,null);
        var closed=graph.ShowDialog<bool>(this);
        try{await Task.Delay(100);await graph.VerifyStudioGraphReviewAsync((w,name)=>CaptureTestWindow(w,name));}
        finally{if(graph.IsVisible)graph.Close(false);await closed;}
    }

    /// <summary>Exercise filtered scene and issue catalogs without mutating project files.</summary>
    private async Task VerifyStudioProjectMaintenanceAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneEntity source,DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        var live=scene with{SceneId=Guid.NewGuid(),Name="Другой зал",SceneFilePath=Path.Combine(root.FullName,"Other.forgeScene")};
        var stored=scene with{SceneId=Guid.NewGuid(),Name="Старый зал",SceneFilePath=Path.Combine(root.FullName,"Archived.forgeScene")};
        var archive=new SceneArchiveWindow(_projectService,project,scene,[scene,live],[stored]);var ac=archive.ShowDialog<bool>(this);
        try {
            var list=Field<ListBox>(archive,"LiveScenes");var q=Field<TextBox>(archive,"ArchiveLiveSearch");
            q.Text=scene.SceneId.ToString("D");await Task.Delay(80);list.SelectedIndex=0;await Task.Delay(80);
            if(list.Items.Count!=1||Field<Button>(archive,"ArchiveScene").IsEnabled)throw new Exception("Protected active scene could be archived after search.");
            q.Text=live.SceneId.ToString("D");await Task.Delay(80);
            if(list.SelectedItem is not null||Field<Button>(archive,"ArchiveScene").IsEnabled)throw new Exception("Archive filter remapped selection.");
            list.SelectedIndex=0;Field<TextBox>(archive,"ArchiveStoredSearch").Text=stored.SceneId.ToString("D");await Task.Delay(80);
            Field<ListBox>(archive,"ArchivedScenes").SelectedIndex=0;await Task.Delay(80);
            if(!Field<Button>(archive,"ArchiveScene").IsEnabled||!Field<Button>(archive,"RestoreScene").IsEnabled)throw new Exception("Filtered archive choices not usable.");
            CaptureTestWindow(archive,"studio-group-dashboard-archive");archive.Close(false);if(await ac)throw new Exception("Archive review changed scene.");
        } finally{if(archive.IsVisible)archive.Close(false);await ac;}
        var date=new DateTime(2026,12,31,20,0,0,DateTimeKind.Utc);
        var options=new[]{new PortalRepairWindow.Destination(scene.SceneId,"Зал","Main.forgeScene",100,date),new PortalRepairWindow.Destination(live.SceneId,"Зал","Other.forgeScene",150,date)};
        var repair=new PortalRepairWindow(source,Guid.NewGuid(),options);var rc=repair.ShowDialog<PortalRepairWindow.Destination?>(this);
        try{
            var rows=Field<ListBox>(repair,"PortalRepairRows");rows.SelectedItem=options[0];await Task.Delay(80);
            Field<TextBox>(repair,"PortalRepairSearch").Text=live.SceneId.ToString("D");await Task.Delay(80);
            if(rows.Items.OfType<PortalRepairWindow.Destination>().Single()!=options[1]||Field<Button>(repair,"PortalRepairApply").IsEnabled)throw new Exception("Portal search retained hidden destination.");
            rows.SelectedItem=options[1];await Task.Delay(80);
            if((Field<ComboBox>(repair,"PortalRepairDestination").SelectedItem as PortalRepairWindow.Destination)!=options[1]||Field<TextBlock>(repair,"PortalRepairAfter").Text?.Contains(live.SceneId.ToString("D"),StringComparison.Ordinal)!=true)throw new Exception("Wrong portal UUID.");
            CaptureTestWindow(repair,"studio-group-dashboard-portal-repair");Click(Field<Button>(repair,"PortalRepairApply"));if(await rc!=options[1])throw new Exception("Wrong destination accepted.");
        } finally{if(repair.IsVisible)repair.Close(null);await rc;}
        var target=new ProjectInspectionTarget(scene.SceneId,source.Id,source.Name,SceneFile:"Main.forgeScene");
        var other=new ProjectInspectionTarget(live.SceneId,Guid.NewGuid(),source.Name,SceneFile:"Other.forgeScene",Active:false);
        var result=new ProjectInspection([new ProjectSceneInspection("Main.forgeScene",scene.SceneId,true,scene.Entities.Length,1,1,0,0)],[new ProjectInspectionIssue("PI_PORTAL_TARGET","Scenes/Main.forgeScene","InspectPortalTarget",target),new ProjectInspectionIssue("PI_PORTAL_TARGET","Scenes/Other.forgeScene","InspectPortalTarget",other)],2,0);
        var inspection=new ProjectInspectionWindow(_=>Task.FromResult(result),repairablePortals:new HashSet<Guid>{source.Id});var ic=inspection.ShowDialog<ProjectInspectionTarget?>(this);
        try{
            var search=Field<TextBox>(inspection,"InspectionSearch");for(int i=0;i<100&&!search.IsEnabled;i++)await Task.Delay(25);
            search.Text=target.ItemId.ToString("D");await Task.Delay(80);var rows=Field<ListBox>(inspection,"InspectionIssueRows");rows.SelectedItem=rows.Items.OfType<ProjectInspectionIssue>().Single();await Task.Delay(80);
            if(Field<SelectableTextBlock>(inspection,"InspectionIssueDetail").Text?.Contains(target.SceneId.ToString("D"),StringComparison.Ordinal)!=true||!Field<Button>(inspection,"InspectionReveal").IsEnabled||!Field<Button>(inspection,"InspectionRepair").IsEnabled)throw new Exception("Inspection UUID search lost exact target.");
            CaptureTestWindow(inspection,"studio-group-dashboard-project-inspection");Click(Field<Button>(inspection,"InspectionReveal"));if(await ic!=target)throw new Exception("Inspection chose wrong target.");
        } finally{if(inspection.IsVisible)inspection.Close(null);await ic;}
    }

    /// <summary>Exercise the actual game-authoring previews, view-only input/issue filters and exact export result paths.</summary>
    private async Task VerifyStudioGameAuthoringAsync(ForgeSceneManifest scene,DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        var briefing=new GameBriefingWindow(scene);
        var briefingClosed=briefing.ShowDialog<SceneGameBriefing?>(this);
        try
        {
            Field<TextBox>(briefing,"GameBriefingObjective").Text="Найти выход";
            Field<TextBox>(briefing,"GameBriefingInstructions").Text="Открыть дверь\nПройти в следующий зал";
            await Task.Delay(80);
            if(!Field<Button>(briefing,"GameBriefingApply").IsEnabled||
                Field<TextBlock>(briefing,"GameBriefingPreview").Text?.Contains("Найти выход",StringComparison.Ordinal)!=true)
                throw new Exception("Briefing preview omitted authored content.");
            CaptureTestWindow(briefing,"studio-group-dashboard-game-briefing");
            Field<TextBox>(briefing,"GameBriefingInstructions").Text="1\n2\n3\n4\n5";await Task.Delay(80);
            if(Field<Button>(briefing,"GameBriefingApply").IsEnabled)throw new Exception("Invalid briefing line count accepted.");
            Click(Field<Button>(briefing,"GameBriefingClear"));await Task.Delay(80);
            if(Field<TextBox>(briefing,"GameBriefingObjective").Text!=""||Field<TextBox>(briefing,"GameBriefingInstructions").Text!="")
                throw new Exception("Briefing clear did not clear exact draft.");
            Click(Field<Button>(briefing,"GameBriefingCancel"));if(await briefingClosed is not null)throw new Exception("Briefing cancel returned a change.");
        }
        finally{if(briefing.IsVisible)briefing.Close(null);await briefingClosed;}
        var endings=new GameEndingWindow(scene);var endingClosed=endings.ShowDialog<SceneGameEnding?>(this);
        try
        {
            Field<TextBox>(endings,"GameEndingWin").Text="Всё готово!";
            Field<TextBox>(endings,"GameEndingLose").Text="Попробуйте ещё раз.";
            await Task.Delay(80);
            if(Field<TextBlock>(endings,"GameEndingWinPreview").Text!="Всё готово!"||
                Field<TextBlock>(endings,"GameEndingLosePreview").Text!="Попробуйте ещё раз.")
                throw new Exception("Ending cards do not show exact values.");
            CaptureTestWindow(endings,"studio-group-dashboard-game-endings");
            Click(Field<Button>(endings,"GameEndingClearLose"));await Task.Delay(80);
            if(Field<TextBlock>(endings,"GameEndingLosePreview").Text!=EditorLocalization.Get("GameAuthorDefaultMessage"))
                throw new Exception("Default ending preview unavailable.");
            Click(Field<Button>(endings,"GameEndingApply"));
            if(await endingClosed is not {Win:"Всё готово!",Lose:""})throw new Exception("Ending clear changed another caption.");
        }
        finally{if(endings.IsVisible)endings.Close(null);await endingClosed;}
        var draft=SceneGraphDraft.Create("Control labels",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene));
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid Entry(string type,string key)
        {
            var entry=draft.AddNode(type,10,160);draft.SetProperties(entry,key,null,0);
            var message=draft.AddNode(GraphNodeTypes.Message,280,160);draft.SetProperties(message,"Message",null,0);
            draft.Connect(entry,"out",message);draft.Connect(message,"out",end);return entry;
        }
        Guid press=Entry(GraphNodeTypes.KeyDown,"E"),release=Entry(GraphNodeTypes.KeyUp,"R");
        var labels=new GameInputLabelsWindow(scene,draft.Document);var labelsClosed=labels.ShowDialog<GameInputLabel[]?>(this);
        try
        {
            var bindings=GameInputLabels.Bindings(draft.Document);
            var pressField=Field<TextBox>(labels,"GameInputLabel"+Array.FindIndex(bindings,x=>x.EntryId==press));
            var releaseField=Field<TextBox>(labels,"GameInputLabel"+Array.FindIndex(bindings,x=>x.EntryId==release));
            pressField.Text="Взаимодействие";releaseField.Text="Сброс";await Task.Delay(80);
            Field<ComboBox>(labels,"GameInputLabelsFilter").SelectedIndex=2;
            Field<TextBox>(labels,"GameInputLabelsSearch").Text=release.ToString("D");await Task.Delay(80);
            if(!Field<Button>(labels,"GameInputLabelsApply").IsEnabled||
                Field<TextBlock>(labels,"GameInputLabelsPreview").Text?.Contains("E — Взаимодействие",StringComparison.Ordinal)!=true||
                Field<TextBlock>(labels,"GameInputLabelsPreview").Text?.Contains("R — Сброс",StringComparison.Ordinal)!=true)
                throw new Exception("Filtered input labels lost hidden changes.");
            CaptureTestWindow(labels,"studio-group-dashboard-game-inputs");
            Click(Field<Button>(labels,"GameInputLabelsApply"));var result=await labelsClosed;
            if(result is null||result.Length!=2||result.Single(x=>x.EntryId==press).Text!="Взаимодействие"||
                result.Single(x=>x.EntryId==release).Text!="Сброс")throw new Exception("Input filter altered exact bindings.");
        }
        finally{if(labels.IsVisible)labels.Close(null);await labelsClosed;}
        var choices=new[]{new GameExportSceneChoice(scene.SceneId,scene.Name,"scene.forgeScene",true,true)};
        const string sprite="Assets/Sprites/Missing.png";
        var blocked=new GameExportReadiness(choices,1,0,0,[
            new GameExportIssue("EXPORT_ASSET_MISSING",sprite,"InspectSpriteMissing",true,SpritePath:sprite),
            new GameExportIssue("EXPORT_WINDOWS_PACKAGE","Engine/","ExportRequiresWindows",false)],3){HasProjectIssues=true,HasInspectionIssues=true};
        var ready=new GameExportReadiness(choices,1,0,0,[],0);
        int scans=0;
        var export=new GameExportReadinessWindow(_=>Task.FromResult(Interlocked.Increment(ref scans)==1?blocked:ready),false);
        var exportClosed=export.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            var refresh=Field<Button>(export,"ExportReadinessRefresh");
            for(int i=0;i<100&&!refresh.IsEnabled;i++)await Task.Delay(25);
            var report=Field<TextBox>(export,"ExportReadinessReport");string full=report.Text??"";
            var rows=Field<ListBox>(export,"ExportReadinessIssueRows");
            Field<ComboBox>(export,"ExportReadinessIssueFilter").SelectedIndex=4;
            Field<TextBox>(export,"ExportReadinessIssueSearch").Text="Missing.png";await Task.Delay(80);
            rows.SelectedItem=rows.Items.OfType<GameExportIssue>().Single();await Task.Delay(80);
            if(Field<Button>(export,"ExportReadinessContinue").IsEnabled||!Field<Button>(export,"ExportReadinessSpriteUses").IsEnabled||
                report.Text!=full||Field<SelectableTextBlock>(export,"ExportReadinessIssueDetail").Text?.Contains(sprite,StringComparison.Ordinal)!=true)
                throw new Exception("Export filter changed full report or selected wrong typed issue.");
            CaptureTestWindow(export,"studio-group-dashboard-game-export-blocked");
            Click(refresh);for(int i=0;i<100&&!refresh.IsEnabled;i++)await Task.Delay(25);
            if(!Field<Button>(export,"ExportReadinessContinue").IsEnabled||Field<Button>(export,"ExportReadinessSpriteUses").IsEnabled||
                rows.Items.Count!=0)throw new Exception("Refreshed export did not clear old issue targets.");
            CaptureTestWindow(export,"studio-group-dashboard-game-export-ready");
            Click(Field<Button>(export,"ExportReadinessContinue"));
            if(await exportClosed is not {Entry:var entry}||entry!=scene.SceneId)throw new Exception("Export chose wrong scene.");
        }
        finally{if(export.IsVisible)export.Close(null);await exportClosed;}
        string folder=Directory.CreateDirectory(Path.Combine(root.FullName,"StudioExportPreview")).FullName;
        string exe=Path.Combine(folder,"Game.exe");string? copied=null;
        var success=new GameExportSuccessWindow(GameExportCompletionReceipt.Capture(folder,exe,true),false,
            copyPath:path=>{copied=path;return Task.FromResult(true);});
        var successClosed=success.ShowDialog(this);
        try
        {
            await Task.Delay(80);
            if(Field<TextBox>(success,"GameExportPublishedFolder").Text!=folder||Field<TextBox>(success,"GameExportPublishedPath").Text!=exe||
                Field<Button>(success,"GameExportLaunch").IsEnabled||copied is not null)throw new Exception("Export result did not preserve safe exact paths.");
            CaptureTestWindow(success,"studio-group-dashboard-game-export-success");
            Click(Field<Button>(success,"GameExportCopyFolder"));await Task.Delay(80);
            if(copied!=folder)throw new Exception("Copy folder did not use exact receipt path.");
            Click(Field<Button>(success,"GameExportCopyPath"));await Task.Delay(80);
            if(copied!=exe)throw new Exception("Copy executable did not use exact receipt path.");
            Click(Field<Button>(success,"GameExportSuccessClose"));await successClosed;
        }
        finally{if(success.IsVisible)success.Close();await successClosed;}
    }

    /// <summary>Review filtered prefab revisions, complete batch scope, explicit reset marks and exact branch identities.</summary>
    private async Task VerifyStudioPrefabReviewsAsync(ForgeSceneManifest scene,ForgeSceneEntity source)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        var entries=new[]{
            new PrefabBackupEntry("revision-one.bak",100,new DateTime(2026,12,31,20,0,0,DateTimeKind.Utc)),
            new PrefabBackupEntry("revision-two.bak",200,new DateTime(2026,12,31,19,0,0,DateTimeKind.Utc)),
            new PrefabBackupEntry("revision-three.bak",300,new DateTime(2026,12,31,18,0,0,DateTimeKind.Utc))};
        var backup=new PrefabBackupPickerWindow("Шаблон.forgePrefab",entries);
        var backupClosed=backup.ShowDialog<PrefabBackupEntry?>(this);
        try
        {
            var list=Field<ListBox>(backup,"PrefabBackupList");var compare=Field<Button>(backup,"PrefabBackupCompare");
            await Task.Delay(80);if(compare.IsEnabled)throw new Exception("Backup had a default selection.");
            list.SelectedItem=entries[1];await Task.Delay(80);if(!compare.IsEnabled)throw new Exception("Backup compare disabled.");
            Field<TextBox>(backup,"PrefabBackupSearch").Text="revision-three";await Task.Delay(80);
            if(compare.IsEnabled||list.Items.OfType<PrefabBackupEntry>().Single()!=entries[2])
                throw new Exception("Backup filter changed selection identity.");
            list.SelectedItem=entries[2];await Task.Delay(80);CaptureTestWindow(backup,"studio-group-dashboard-prefab-backup");
            Click(compare);if(await backupClosed!=entries[2])throw new Exception("Backup exact selection failed.");
        }
        finally{if(backup.IsVisible)backup.Close(null);await backupClosed;}
        var a=source with{Name="Станция",PrefabInstance=new ForgePrefabInstance{PrefabId=Guid.NewGuid()}};
        var b=a with{Id=Guid.NewGuid(),Name="Контейнер"};
        var changed=a with{Name="Станция 2"};
        var rows=new[]{
            new PrefabBatchRefreshRow(a,new PrefabRefreshResult(changed,"Станция",1,0)),
            new PrefabBatchRefreshRow(b,new PrefabRefreshResult(b,"Контейнер",0,1))};
        var plan=new PrefabBatchRefreshPlan(scene,[changed,b],rows,new Dictionary<Guid,string>());
        var batch=new PrefabBatchRefreshWindow(plan,0,0);
        var batchClosed=batch.ShowDialog<bool>(this);
        try
        {
            var list=Field<ListBox>(batch,"PrefabBatchRows");
            var filter=Field<ComboBox>(batch,"PrefabBatchFilter");var search=Field<TextBox>(batch,"PrefabBatchSearch");
            filter.SelectedIndex=2;await Task.Delay(80);
            if(list.Items.OfType<PrefabBatchRefreshRow>().Single().Before.Id!=b.Id||!Field<Button>(batch,"PrefabBatchApply").IsEnabled)
                throw new Exception("Prefab batch filter altered confirmation scope.");
            filter.SelectedIndex=0;search.Text=a.Id.ToString("D");await Task.Delay(80);
            if(list.Items.OfType<PrefabBatchRefreshRow>().Single().Before.Id!=a.Id||
                Field<SelectableTextBlock>(batch,"PrefabBatchDetails").Text?.Contains("Станция 2",StringComparison.Ordinal)!=true)
                throw new Exception("Prefab batch did not expose actual proposed values.");
            CaptureTestWindow(batch,"studio-group-dashboard-prefab-batch");
            Click(Field<Button>(batch,"PrefabBatchCancel"));if(await batchClosed)throw new Exception("Batch cancel applied plan.");
        }
        finally{if(batch.IsVisible)batch.Close(false);await batchClosed;}
        var root=source with{Id=Guid.NewGuid(),Name="Корень",ParentId=null,PrefabInstance=null};
        var removed=root with{Id=Guid.NewGuid(),Name="Старый узел",ParentId=root.Id};
        var added=removed with{Id=Guid.NewGuid(),Name="Новый узел"};
        var prefab=new ForgePrefabManifest{PrefabId=a.PrefabInstance!.PrefabId,Name="Шаблон",Root=root,SchemaVersion=2,Children=[removed],RootIndex=0};
        var overridePlan=new PrefabOverrideResetPlan(a,prefab,new string('a',64),[
            new PrefabLocalGroup("physics",[],[],[SceneBox2D.TypeId]),
            new PrefabLocalGroup("visual",["forge.sprite2d"],[],[])]);
        var reset=new PrefabOverrideResetWindow(overridePlan);
        var resetClosed=reset.ShowDialog<string[]?>(this);
        try
        {
            var physics=Field<CheckBox>(reset,"PrefabReset_physics");
            var apply=Field<Button>(reset,"PrefabResetApply");
            await Task.Delay(80);if(apply.IsEnabled)throw new Exception("Override reset marked default groups.");
            physics.IsChecked=true;await Task.Delay(80);
            Field<TextBox>(reset,"PrefabResetSearch").Text="forge.sprite2d";await Task.Delay(80);
            if(physics.IsChecked!=true||!apply.IsEnabled||Field<CheckBox>(reset,"PrefabReset_visual").IsChecked==true)
                throw new Exception("Override search changed explicit reset marks.");
            Field<TextBox>(reset,"PrefabResetSearch").Text="";await Task.Delay(80);
            CaptureTestWindow(reset,"studio-group-dashboard-prefab-overrides");
            Click(apply);var selected=await resetClosed;
            if(selected is null||!selected.SequenceEqual(new[]{"physics"}))throw new Exception("Override scope was not exact.");
        }
        finally{if(reset.IsVisible)reset.Close(null);await resetClosed;}
        var next=prefab with{Root=root with{Name="Корень 2"},Children=[added]};
        var comparison=new PrefabSourceReplaceWindow(new PrefabReplacementPlan(Guid.NewGuid(),"fixture","Шаблон.forgePrefab",prefab,next,[],[],true));
        var comparisonClosed=comparison.ShowDialog<bool>(this);
        try
        {
            var filter=Field<ComboBox>(comparison,"PrefabReviewMemberFilter");
            var search=Field<TextBox>(comparison,"PrefabReviewMemberSearch");
            var list=Field<ListBox>(comparison,"PrefabReviewMembers");
            filter.SelectedIndex=3;search.Text=removed.Id.ToString("D");await Task.Delay(80);
            list.SelectedItem=list.Items.OfType<PrefabReviewMember>().Single();await Task.Delay(80);
            if(list.SelectedItem is not PrefabReviewMember {Id:var id,State:PrefabReviewState.Removed}||id!=removed.Id||
                Field<TextBlock>(comparison,"ReplacePrefabBeforeDetails").Text?.Contains(removed.Id.ToString("D"),StringComparison.Ordinal)!=true||
                Field<TextBlock>(comparison,"ReplacePrefabAfterDetails").Text!=EditorLocalization.Get("PrefabReviewMemberMissing"))
                throw new Exception("Prefab review paired removed UUID incorrectly.");
            filter.SelectedIndex=2;search.Text=added.Id.ToString("D");await Task.Delay(80);
            list.SelectedItem=list.Items.OfType<PrefabReviewMember>().Single();await Task.Delay(80);
            if(Field<TextBlock>(comparison,"ReplacePrefabAfterDetails").Text?.Contains(added.Id.ToString("D"),StringComparison.Ordinal)!=true||
                Field<TextBlock>(comparison,"ReplacePrefabBeforeDetails").Text!=EditorLocalization.Get("PrefabReviewMemberMissing"))
                throw new Exception("Prefab review paired added UUID incorrectly.");
            search.Text="";filter.SelectedIndex=0;await Task.Delay(80);
            Click(Field<Button>(comparison,"PrefabReviewWhole"));await Task.Delay(80);
            if(list.SelectedItem is not null||Field<TextBlock>(comparison,"ReplacePrefabAfterDetails").Text?.Contains(added.Id.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("Whole prefab preview did not restore stored layer order.");
            CaptureTestWindow(comparison,"studio-group-dashboard-prefab-compare");
            Click(Field<Button>(comparison,"ReplacePrefabCancel"));if(await comparisonClosed)throw new Exception("Comparison cancel changed source.");
        }
        finally{if(comparison.IsVisible)comparison.Close(false);await comparisonClosed;}
    }

    /// <summary>Review exact layer dimensions and the preserved custom mask, then return an independent draft.</summary>
    private async Task VerifyStudioObjectLayersAsync(ForgeSceneEntity source)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        static bool MaskEquals(MaskSurface surface,string expected)=>surface.ReadCells.SequenceEqual(expected.AsSpan());
        string mask=new string(Enumerable.Range(0,1024).Select(i=>i/32 is >=8 and <24&&i%32 is >=4 and <28&&
            !(i/32 is >=12 and <20&&i%32 is >=12 and <20)?'1':'0').ToArray());
        var original=SceneBox2D.Write(source,new SceneBox2D(44,40,Mask:mask,Layer:3,CollidesWith:5,Dynamic:true,Friction:.7));
        var window=new ObjectLayerEditorWindow(original,null);
        var closed=window.ShowDialog<(ForgeSceneEntity Entity,SceneBox2D? Box)?>(this);
        try
        {
            var layers=Field<ComboBox>(window,"ObjectLayerPicker");
            var save=Field<Button>(window,"ObjectLayerSave");
            layers.SelectedIndex=layers.ItemCount-1;await Task.Delay(100);
            Field<TextBox>(window,"ObjectLayerValue0").Text="13";
            Field<TextBox>(window,"ObjectLayerValue1").Text="-7";
            Field<TextBox>(window,"ObjectLayerValue2").Text="22,5";
            Field<TextBox>(window,"ObjectLayerValue3").Text="44.25";
            await Task.Delay(100);
            var view=Field<Canvas>(window,"ObjectLayerCanvas");
            var surface=view.Children.OfType<MaskSurface>().Single();
            if(!save.IsEnabled||!MaskEquals(surface,mask)||view.Bounds.Width<220||view.Bounds.Height<200)
                throw new Exception("Object layer view lost the original mask or exact geometry.");
            Click(Field<Button>(window,"ObjectLayerFit"));await Task.Delay(100);
            CaptureTestWindow(window,"studio-group-dashboard-object-layers");
            Field<TextBox>(window,"ObjectLayerValue2").Text="0";
            await Task.Delay(80);if(save.IsEnabled)throw new Exception("Invalid collider dimensions retained save.");
            Field<TextBox>(window,"ObjectLayerValue2").Text="22.5";
            layers.SelectedIndex=0;await Task.Delay(80);
            Field<TextBox>(window,"ObjectLayerValue0").Text="12.25";
            Field<TextBox>(window,"ObjectLayerValue1").Text="-5";
            Field<TextBox>(window,"ObjectLayerValue2").Text=".125";
            Field<TextBox>(window,"ObjectLayerValue3").Text="2";
            await Task.Delay(80);if(!save.IsEnabled)throw new Exception("Valid exact pose did not enable save.");
            Click(save);var result=await closed;
            if(result is not {} edit||edit.Box is not {} editedBox||editedBox.Width!=22.5||editedBox.Height!=44.25||
                editedBox.OffsetX!=13||editedBox.OffsetY!=-7||editedBox.Mask!=mask||editedBox.Layer!=3||
                editedBox.CollidesWith!=5||!editedBox.Dynamic||editedBox.Friction!=.7||
                ForgeSceneTransform2D.Read(edit.Entity) is not {PositionX:12.25,PositionY:-5,ScaleX:.125,ScaleY:2}||
                SceneBox2D.Read(original)?.Width!=44)
                throw new Exception("Object layer edit changed untouched physics settings or rounded an exact number.");
        }
        finally{if(window.IsVisible)window.Close(null);await closed;}
    }

    /// <summary>Exercise view-only selection searches and exact added/removed review without mutating a scene.</summary>
    private async Task VerifyStudioSelectionReviewsAsync(ForgeSceneManifest scene,ForgeSceneEntity source)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        var entities=Enumerable.Range(0,270).Select(i=>source with{Id=Guid.NewGuid(),Name="Объект "+i,Enabled=i!=269}).ToArray();
        var sample=scene with{Entities=entities};
        var similar=new SceneSimilarSelectionWindow(sample,entities[0],[entities[269].Id],[entities[268].Id]);
        var similarClosed=similar.ShowDialog<SimilarSceneChoice?>(this);
        try
        {
            var criterion=Field<ComboBox>(similar,"SimilarSceneCriterion");
            criterion.SelectedItem=criterion.Items.OfType<SimilarSceneCriterion>().Single(item=>item.Kind==SimilarSceneKind.Component&&item.Value==SceneBox2D.TypeId);
            var rows=Field<ListBox>(similar,"SimilarSceneRows");
            await Task.Delay(100);
            if(rows.Items.Count!=SceneSimilarSelectionWindow.MaximumRows)throw new Exception("Similar scene catalog exceeded its bounded display.");
            Field<TextBox>(similar,"SimilarSceneSearch").Text=entities[269].Id.ToString("D");
            Field<ComboBox>(similar,"SimilarSceneViewFilter").SelectedIndex=3;await Task.Delay(100);
            if(rows.Items.OfType<SimilarSceneRow>().Single().Id!=entities[269].Id||
                !Field<Button>(similar,"SimilarSceneApply").IsEnabled)
                throw new Exception("Similar scene search failed beyond the initial visible sample.");
            CaptureTestWindow(similar,"studio-group-dashboard-similar-filter");
            Field<CheckBox>(similar,"SimilarSceneExcludeProtected").IsChecked=true;await Task.Delay(80);
            if(rows.Items.Count!=0||!Field<Button>(similar,"SimilarSceneApply").IsEnabled)
                throw new Exception("Similar filter changed the full eligible reviewed selection.");
            Click(Field<Button>(similar,"SimilarSceneApply"));
            var selection=await similarClosed;
            if(selection is null||selection.Ids.Length!=268||selection.Ids.Contains(entities[269].Id)||selection.Ids.Contains(entities[268].Id))
                throw new Exception("Similar filter altered accepted UUIDs or ignored protection.");
        }
        finally{if(similar.IsVisible)similar.Close(null);await similarClosed;}
        var current=new[]{entities[0].Id,entities[1].Id};
        var first=new SceneSelectionSet(Guid.NewGuid(),sample.SceneId,"Первый набор",new[]{entities[1].Id,entities[2].Id}.Order().ToArray());
        var second=new SceneSelectionSet(Guid.NewGuid(),sample.SceneId,"Второй набор",[entities[3].Id]);
        var combine=new SelectionSetCombineWindow(sample,current,[first,second],new HashSet<Guid>(),new HashSet<Guid>());
        var combineClosed=combine.ShowDialog<SelectionSetCombineChoice?>(this);
        try
        {
            var sets=combine.GetLogicalDescendants().OfType<CheckBox>().Where(x=>x.Name=="SelectionCombineSet").ToArray();
            sets.Single(box=>Equals(box.Tag,first.Id)).IsChecked=true;
            var search=Field<TextBox>(combine,"SelectionCombineSetSearch");
            search.Text=second.Id.ToString("D");
            var mode=Field<ComboBox>(combine,"SelectionCombineMode");
            mode.SelectedIndex=(int)SelectionSetCombineMode.Replace;
            var filter=Field<ComboBox>(combine,"SelectionCombineResultFilter");filter.SelectedIndex=3;await Task.Delay(100);
            var rows=Field<ListBox>(combine,"SelectionCombineRows");
            if(sets.Single(box=>Equals(box.Tag,first.Id)).IsVisible||sets.Single(box=>Equals(box.Tag,first.Id)).IsChecked!=true||
                rows.Items.OfType<ForgeSceneEntity>().Single().Id!=entities[0].Id||
                !Field<Button>(combine,"SelectionCombineApply").IsEnabled)
                throw new Exception("Set search or removal view changed checked sets or exact plan.");
            CaptureTestWindow(combine,"studio-group-dashboard-selection-removed");
            filter.SelectedIndex=1;await Task.Delay(80);
            if(rows.Items.OfType<ForgeSceneEntity>().Single().Id!=entities[2].Id)throw new Exception("Added view returned an incorrect UUID.");
            Click(Field<Button>(combine,"SelectionCombineApply"));
            var choice=await combineClosed;
            if(choice is null||!choice.Sets.SequenceEqual(new[]{first.Id})||
                !choice.Result.SequenceEqual(new[]{entities[1].Id,entities[2].Id}))
                throw new Exception("Selection preview filters changed the applied complete UUID set.");
        }
        finally{if(combine.IsVisible)combine.Close(null);await combineClosed;}
    }

    /// <summary>Review newly proposed collider geometry and filter authored mechanics without editing the scene.</summary>
    private async Task VerifyStudioColliderOverviewAsync(ForgeSceneEntity entity)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        Guid newId=Guid.NewGuid(),blockedId=Guid.NewGuid();
        var collider=new GroupColliderWindow(3,(request,token)=>Task.FromResult(new GroupColliderReview(request,[
            new(entity.Id,"Стена",null,true,null),
            new(newId,"Новый",new SceneBox2D(request.Width,request.Height,Layer:request.Layer),false,null),
            new(blockedId,"Закреплён",null,false,"GroupColliderProtected")])));
        var closed=collider.ShowDialog<GroupColliderReview?>(this);
        try
        {
            Field<ComboBox>(collider,"GroupColliderMode").SelectedIndex=1;
            Field<TextBox>(collider,"GroupColliderWidth").Text="100";Field<TextBox>(collider,"GroupColliderHeight").Text="40";
            Click(Field<Button>(collider,"GroupColliderReview"));await Task.Delay(100);
            var list=Field<ListBox>(collider,"GroupColliderRows");var filter=Field<ComboBox>(collider,"GroupColliderFilter");
            filter.SelectedIndex=1;await Task.Delay(100);
            if(list.Items.OfType<GroupColliderRow>().Single().Id!=newId||list.Bounds.Height<55||!list.IsEffectivelyVisible||Field<Button>(collider,"GroupColliderApply").IsEnabled)
                throw new Exception("New collider filter bypassed a protected target.");
            CaptureTestWindow(collider,"studio-group-dashboard-collider-new");
            filter.SelectedIndex=3;await Task.Delay(100);
            if(list.Items.OfType<GroupColliderRow>().Single().Id!=blockedId)throw new Exception("Collider blocker filter lost the exact target.");
            Field<TextBox>(collider,"GroupColliderWidth").Text="0";
            await Task.Delay(100);
            if(list.ItemCount!=0||Field<Button>(collider,"GroupColliderApply").IsEnabled)throw new Exception("Invalid collider input preserved a stale plan.");
            Click(Field<Button>(collider,"GroupColliderCancel"));if(await closed is not null)throw new Exception("Collider review applied without confirmation.");
        }
        finally{if(collider.IsVisible)collider.Close(null);await closed;}
        var rootA=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Корень A"},new ForgeTransform2D(-30,20,0,1,1));
        var rootB=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Корень B"},new ForgeTransform2D(30,40,0,1,1));
        var child=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Потомок",ParentId=rootB.Id};
        var groupPlan=HierarchyGroupingPlan.Prepare([rootA,rootB,child],new HashSet<Guid>{rootA.Id,rootB.Id},new HashSet<Guid>(),out var error)
            ??throw new Exception("Hierarchy fixture failed: "+error);
        var group=new HierarchyGroupingWindow(groupPlan);var grouped=group.ShowDialog<string?>(this);
        try
        {
            Field<TextBox>(group,"HierarchyGroupName").Text="Новая группа";
            Field<TextBox>(group,"HierarchyGroupSearch").Text=rootB.Id.ToString("D");await Task.Delay(100);
            if(Field<ListBox>(group,"HierarchyGroupRoots").Items.OfType<ForgeSceneEntity>().Single().Id!=rootB.Id||
                !Field<SelectableTextBlock>(group,"HierarchyGroupPathPreview").Text!.Contains("Новая группа / Корень B")||
                !Field<Button>(group,"HierarchyGroupApply").IsEnabled)
                throw new Exception("Hierarchy group preview did not preserve the full plan or exact root.");
            CaptureTestWindow(group,"studio-group-dashboard-hierarchy-group");
            Field<TextBox>(group,"HierarchyGroupName").Text="";await Task.Delay(100);
            if(Field<Button>(group,"HierarchyGroupApply").IsEnabled)throw new Exception("Invalid group name retained confirmation.");
            Click(Field<Button>(group,"HierarchyGroupCancel"));if(await grouped is not null)throw new Exception("Group preview changed hierarchy without confirmation.");
        }
        finally{if(group.IsVisible)group.Close(null);await grouped;}
        var overview=new MechanicOverviewWindow(entity,[
            new("Коллайдер","Ширина 44","Solid"),
            new("Свет","Радиус 100","Light"),
            new("Состояние","Без настройки")],new HashSet<string>{"Solid","Light"},"Solid",true);
        var overviewClosed=overview.ShowDialog<string?>(this);
        try
        {
            Field<CheckBox>(overview,"MechanicOverviewAvailableOnly").IsChecked=true;
            Field<TextBox>(overview,"MechanicOverviewSearch").Text="Радиус";await Task.Delay(100);
            var link=overview.GetLogicalDescendants().OfType<Button>().Single(b=>b.Name=="MechanicOverviewNavigate"&&Equals(b.Tag,"Light"));
            if(!link.IsEffectivelyVisible||link.IsEnabled)throw new Exception("Overview filter bypassed dirty draft consent.");
            CaptureTestWindow(overview,"studio-group-dashboard-mechanic-overview");
            Field<CheckBox>(overview,"MechanicOverviewDiscardDraft").IsChecked=true;await Task.Delay(100);
            if(!link.IsEnabled)throw new Exception("Explicit consent did not enable the reviewed action.");
            Click(link);if(await overviewClosed!="Light")throw new Exception("Mechanic overview navigated to the wrong action.");
        }
        finally{if(overview.IsVisible)overview.Close(null);await overviewClosed;}
    }


    /// <summary>Exercise animation source searches and exact read-only clip preview before any copy can be accepted.</summary>
    private async Task VerifyStudioAnimationSourceCatalogsAsync(string directory)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        string frame=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle),second=PrototypeShapeAsset.Create(directory,PrototypeShape.Square);
        var idle=new NamedSpriteClip(Guid.NewGuid(),"Простой",new SceneSpriteAnimation([frame],8,true));
        var run=new NamedSpriteClip(Guid.NewGuid(),"Движение",new SceneSpriteAnimation([frame,second],12,true));
        var library=new SceneAnimationLibrary(idle.Id,[idle,run],run.Id);
        ForgeSceneEntity Sprite(string name)=>ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},frame);
        var source=library.Write(Sprite("Герой"));var other=library.Write(Sprite("Герой"));var target=Sprite("Цель");
        var a=new AnimationReuseScene("world-a.json",Guid.NewGuid(),"Мир");
        var b=new AnimationReuseScene("world-b.json",Guid.NewGuid(),"Мир");
        var one=new AnimationReuseSource(source.Id,source.Name,2);var two=new AnimationReuseSource(other.Id,other.Name,2);
        GroupAnimationCopyFrame ReadFrame(string path)
        {
            byte[] data=File.ReadAllBytes(Path.Combine(directory,path));
            using var stream=new MemoryStream(data,writable:false);
            using var image=new Avalonia.Media.Imaging.Bitmap(stream);
            return new(path,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)),image.PixelSize);
        }
        var assets=new[]{ReadFrame(frame),ReadFrame(second)};
        var reuse=new AnimationReuseWindow([a,b],target,
            row=>Task.FromResult(new AnimationReuseSources(row,"revision",[one,two])),
            (listed,picked,token)=>Task.FromResult(new AnimationReuseReview(listed.Scene,listed.Revision,picked,library,assets)),directory);
        var reused=reuse.ShowDialog<AnimationReuseReview?>(this);
        try
        {
            var scenes=Field<ListBox>(reuse,"AnimationReuseScenes");var objects=Field<ListBox>(reuse,"AnimationReuseObjects");
            var apply=Field<Button>(reuse,"AnimationReuseApply");
            Field<TextBox>(reuse,"AnimationReuseSceneSearch").Text=b.Id.ToString("D");await Task.Delay(100);
            if(scenes.Items.OfType<AnimationReuseScene>().Single()!=b||scenes.SelectedItem is not null)
                throw new Exception("Animation scene search selected an unintended source.");
            scenes.SelectedItem=b;await Task.Delay(100);
            Field<TextBox>(reuse,"AnimationReuseObjectSearch").Text=one.Id.ToString("D");await Task.Delay(100);
            if(objects.Items.OfType<AnimationReuseSource>().Single()!=one||objects.SelectedItem is not null)
                throw new Exception("Animation object search implicitly selected a duplicate name.");
            objects.SelectedItem=one;Click(Field<Button>(reuse,"AnimationReuseReview"));
            for(int i=0;i<100&&!apply.IsEnabled;i++)await Task.Delay(25);
            if(!apply.IsEnabled)throw new Exception("Exact animation review unavailable.");
            Field<TextBox>(reuse,"AnimationReuseObjectSearch").Text="Герой";await Task.Delay(100);
            if(!apply.IsEnabled||(objects.SelectedItem as AnimationReuseSource)!=one)
                throw new Exception("Unchanged animation source lost completed review.");
            CaptureTestWindow(reuse,"studio-group-dashboard-animation-source-reuse");
            Field<TextBox>(reuse,"AnimationReuseObjectSearch").Text=two.Id.ToString("D");await Task.Delay(100);
            if(apply.IsEnabled||objects.SelectedItem is not null)
                throw new Exception("Different animation source reused old approval.");
            Click(Field<Button>(reuse,"AnimationReuseCancel"));if(await reused is not null)throw new Exception("Animation reuse applied without confirmation.");
        }
        finally{if(reuse.IsVisible)reuse.Close(null);await reused;}
        ForgeSceneEntity[] selected=[source,other,target];
        var copy=new GroupAnimationCopyWindow(selected,(request,token)=>GroupAnimationCopyPlan.InspectAsync(directory,selected,request,
            new HashSet<Guid>(),new HashSet<Guid>(),token),directory);
        var copied=copy.ShowDialog<GroupAnimationCopyReview?>(this);
        try
        {
            Field<TextBox>(copy,"GroupAnimationSourceSearch").Text=source.Id.ToString("D");await Task.Delay(100);
            var choices=Field<ComboBox>(copy,"GroupAnimationSource");
            if(choices.Items.Count!=1||!choices.SelectedItem!.ToString()!.Contains(source.Id.ToString("D")))
                throw new Exception("Group animation source search chose wrong duplicate name.");
            Click(Field<Button>(copy,"GroupAnimationReview"));
            var preview=Field<Button>(copy,"GroupAnimationPreview");
            for(int i=0;i<250&&!preview.IsEnabled;i++)await Task.Delay(25);
            if(!preview.IsEnabled)throw new Exception("Reviewed group animation cannot be previewed.");
            await Task.Delay(150);
            if(Field<ComboBox>(copy,"GroupAnimationPreviewClip").SelectedItem is null)throw new Exception("Reviewed preview clip selection was lost.");
            CaptureTestWindow(copy,"studio-group-dashboard-animation-source-copy");
            Click(preview);
            for(int i=0;i<100&&!copy.OwnedWindows.OfType<AnimationPreviewWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var sample=copy.OwnedWindows.OfType<AnimationPreviewWindow>().Single(w=>w.IsVisible);
            await Task.Delay(100);CaptureTestWindow(sample,"studio-group-dashboard-animation-source-preview");sample.Close();
            for(int i=0;i<100&&(sample.IsVisible||!copy.IsEnabled);i++)await Task.Delay(25);
            Field<TextBox>(copy,"GroupAnimationSourceSearch").Text=other.Id.ToString("D");await Task.Delay(100);
            if(preview.IsEnabled||Field<Button>(copy,"GroupAnimationApply").IsEnabled)
                throw new Exception("Changed animation source retained preview or copy approval.");
            Click(Field<Button>(copy,"GroupAnimationCancel"));if(await copied is not null)throw new Exception("Animation copy unexpectedly applied.");
        }
        finally{if(copy.IsVisible)copy.Close(null);await copied;}
    }

    /// <summary>Review authored resource roles, assignment blockers and precise destination paths without modifying any files.</summary>
    private async Task VerifyStudioResourceReviewAsync(string directory,ForgeSceneEntity entity)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        string asset=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle);
        string other=PrototypeShapeAsset.Create(directory,PrototypeShape.Square);
        var baseSource=new ObjectResourceSource(ProjectResourceKind.Sprite,asset,"Круг","ObjectSourceBase");
        var frameSource=new ObjectResourceSource(ProjectResourceKind.Sprite,other,"Квадрат","ObjectSourceAnimation");
        var audioSource=new ObjectResourceSource(ProjectResourceKind.Audio,"Assets/Audio/missing.wav","Звук","ObjectSourceSound");
        var sources=new ObjectResourceSourcesWindow(entity,[baseSource,frameSource,audioSource],source=>source!=audioSource);
        var sourcesClosed=sources.ShowDialog<ObjectResourceSource?>(this);
        try
        {
            var list=Field<ListBox>(sources,"ObjectSourceRows");var filter=Field<ComboBox>(sources,"ObjectSourceRoleFilter");
            filter.SelectedIndex=3;await Task.Delay(100);
            if(list.Items.OfType<ObjectResourceSource>().Single()!=audioSource||Field<Button>(sources,"ObjectSourceLocate").IsEnabled)
                throw new Exception("Resource role filter authorized a missing asset.");
            filter.SelectedIndex=2;await Task.Delay(100);CaptureTestWindow(sources,"studio-group-dashboard-resource-role");
            Click(Field<Button>(sources,"ObjectSourceLocate"));
            if(await sourcesClosed!=frameSource)throw new Exception("Resource role selection changed exact source.");
        }
        finally{if(sources.IsVisible)sources.Close(null);await sourcesClosed;}
        var entry=new ProjectResourceEntry(ProjectResourceKind.Sprite,"Круг",asset);
        byte[] bytes=File.ReadAllBytes(Path.Combine(directory,asset));
        using var stream=new MemoryStream(bytes,writable:false);
        using var bitmap=new Avalonia.Media.Imaging.Bitmap(stream);
        var review=new ResourceAssignmentReview(entry,null,bitmap.PixelSize,bytes,null,[
            new(entity.Id,"Стена",other,new TileSourceRect(0,0,bitmap.PixelSize.Width/2,bitmap.PixelSize.Height/2),true,null),
            new(Guid.NewGuid(),"Заблокирован",other,null,false,"SpriteSwapProtected"),
            new(Guid.NewGuid(),"Без изменений",asset,null,false,null)]);
        var assignment=new ResourceAssignmentWindow(review);
        var assigned=assignment.ShowDialog<bool>(this);
        try
        {
            var list=Field<ListBox>(assignment,"ResourceAssignRows");var filter=Field<ComboBox>(assignment,"ResourceAssignFilter");
            filter.SelectedIndex=2;await Task.Delay(100);
            if(list.Items.OfType<ResourceAssignmentRow>().Single().Blocked!="SpriteSwapProtected"||Field<Button>(assignment,"ResourceAssignApply").IsEnabled)
                throw new Exception("Assignment blocker was hidden or incorrectly permitted by filtering.");
            filter.SelectedIndex=1;await Task.Delay(100);
            if(list.Items.OfType<ResourceAssignmentRow>().Single().Id!=entity.Id||Field<Button>(assignment,"ResourceAssignApply").IsEnabled)
                throw new Exception("Changing filters bypassed all-or-none review.");
            CaptureTestWindow(assignment,"studio-group-dashboard-resource-assignment");
            Click(Field<Button>(assignment,"ResourceAssignCancel"));if(await assigned)throw new Exception("Resource assignment unexpectedly applied.");
        }
        finally{if(assignment.IsVisible)assignment.Close(false);await assigned;}
        int inspections=0,applies=0;
        var rename=new ResourceRenameWindow(entry,stem=>{
            inspections++;
            return Task.FromResult(new ResourceRenamePreview(asset,ProjectService.RenameDestination(entry,stem)!,[],[],"fixture"));
        },(stem,preview)=>{applies++;return Task.FromResult(true);});
        var renamed=rename.ShowDialog<string?>(this);
        try
        {
            var name=Field<TextBox>(rename,"ResourceRenameName");var apply=Field<Button>(rename,"ResourceRenameApply");
            name.Text="new-circle";await Task.Delay(100);
            string expected=ProjectService.RenameDestination(entry,name.Text)!;
            if(Field<SelectableTextBlock>(rename,"ResourceRenameDestination").Text!=expected||apply.IsEnabled||inspections!=0)
                throw new Exception("Typed destination was not displayed or incorrectly authorized without inspection.");
            Click(Field<Button>(rename,"ResourceRenameInspect"));
            for(int i=0;i<100&&!apply.IsEnabled;i++)await Task.Delay(25);
            if(!apply.IsEnabled||inspections!=1)throw new Exception("Exact rename review failed.");
            CaptureTestWindow(rename,"studio-group-dashboard-resource-rename");
            name.Text="other-circle";await Task.Delay(100);
            if(apply.IsEnabled||applies!=0)throw new Exception("New name reused previous authorization.");
            Click(Field<Button>(rename,"ResourceRenameCancel"));
            if(await renamed is not null||applies!=0||!bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(directory,asset))))
                throw new Exception("Cancelled resource rename wrote an asset.");
        }
        finally{if(rename.IsVisible)rename.Close(null);await renamed;}
    }

    /// <summary>Check the actual ready-settings catalogs, their exact filters, preview-only inputs and explicit destination selection.</summary>
    private async Task VerifyStudioReadySettingsCatalogsAsync(ForgeSceneManifest scene,ForgeSceneEntity entity,Guid hiddenId,Guid disabledId)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Window dialog,string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        var finder=new SceneObjectFinderWindow(scene,[hiddenId],[entity.Id],null);
        var finderClosed=finder.ShowDialog<SceneObjectChoice?>(this);
        try
        {
            var list=Field<ListBox>(finder,"SceneObjectFindResults");
            var filter=Field<ComboBox>(finder,"SceneObjectFindStateFilter");
            filter.SelectedIndex=2;await Task.Delay(100);
            if(list.Items.OfType<SceneObjectFindRow>().Single().Id!=hiddenId)throw new Exception("Hidden object filter changed identity.");
            filter.SelectedIndex=3;await Task.Delay(100);
            if(list.Items.OfType<SceneObjectFindRow>().Single().Id!=entity.Id)throw new Exception("Locked object filter lost an object.");
            filter.SelectedIndex=4;await Task.Delay(100);
            if(list.Items.OfType<SceneObjectFindRow>().Single().Id!=disabledId)throw new Exception("Runtime-disabled filter lost an object.");
            CaptureTestWindow(finder,"studio-group-dashboard-object-finder");
            Click(Field<Button>(finder,"SceneObjectFindSelect"));
            if(await finderClosed!=new SceneObjectChoice(disabledId,false))throw new Exception("Object review changed the exact selection.");
        }
        finally{if(finder.IsVisible)finder.Close(null);await finderClosed;}
        var body=new BodyMotionPresetWindow(entity.Name);
        var bodyClosed=body.ShowDialog<BodyMotionPresets.Entry?>(this);
        try
        {
            var list=Field<ListBox>(body,"BodyProfileList");
            Field<ComboBox>(body,"BodyProfileFilter").SelectedIndex=2;
            await Task.Delay(100);
            if(!list.Items.OfType<BodyMotionPresets.Entry>().Select(x=>x.Id).ToHashSet().SetEquals(BodyMotionPresets.All.Where(p=>p.Gravity==0).Select(p=>p.Id)))
                throw new Exception("Ready body catalog gravity filter diverged from authored settings.");
            Field<TextBox>(body,"BodyProfileSearch").Text="topdown-player";
            await Task.Delay(100);
            if(list.SelectedItem is not BodyMotionPresets.Entry selected||selected.Id!="topdown-player"||!selected.FixedRotation)
                throw new Exception("Body search did not review the exact profile.");
            CaptureTestWindow(body,"studio-group-dashboard-body-profile");
            Click(Field<Button>(body,"BodyProfileChoose"));
            if(await bodyClosed!=selected)throw new Exception("Body profile changed on confirmation.");
        }
        finally{if(body.IsVisible)body.Close(null);await bodyClosed;}
        var light=new PointLightPresetWindow(30,0);
        var lightClosed=light.ShowDialog<PointLight2D?>(this);
        try
        {
            var list=Field<ListBox>(light,"LightPresetList");
            Field<ComboBox>(light,"LightPresetFilter").SelectedIndex=2;await Task.Delay(100);
            if(!list.Items.OfType<PointLightPresets.Entry>().Select(x=>x.Id).ToHashSet().SetEquals(PointLightPresets.All.Where(p=>p.Settings.ConeDegrees<360).Select(p=>p.Id)))
                throw new Exception("Directional light filter lost a preset.");
            Field<TextBox>(light,"LightPresetSearch").Text="spotlight";await Task.Delay(100);
            var expected=PointLightPresets.All.Single(x=>x.Id=="spotlight");
            if((list.SelectedItem as PointLightPresets.Entry)!=expected)throw new Exception("Light search did not select the original settings.");
            var image=Field<Image>(light,"LightPresetPreview");var before=image.Source;
            Field<Slider>(light,"LightPresetAmbientPreview").Value=10;
            Field<Slider>(light,"LightPresetAnglePreview").Value=60;await Task.Delay(100);
            if(image.Source is null||ReferenceEquals(before,image.Source))throw new Exception("Preview controls did not render updated light.");
            CaptureTestWindow(light,"studio-group-dashboard-light-profile");
            Click(Field<Button>(light,"LightPresetPreviewReset"));await Task.Delay(100);
            if(Field<Slider>(light,"LightPresetAmbientPreview").Value!=30||Field<Slider>(light,"LightPresetAnglePreview").Value!=0)
                throw new Exception("Reset did not restore original light preview.");
            Click(Field<Button>(light,"LightPresetApply"));
            if(await lightClosed!=expected.Settings)throw new Exception("Preview-only angle or ambient changed the selected light.");
        }
        finally{if(light.IsVisible)light.Close(null);await lightClosed;}
        var a=new PortalRepairWindow.Destination(Guid.NewGuid(),"Зал","hall-a.json",42,DateTime.UtcNow);
        var b=new PortalRepairWindow.Destination(Guid.NewGuid(),"Зал","hall-b.json",57,DateTime.UtcNow);
        var portal=new PortalPresetWindow(entity,a.Id,[a,b]);
        var portalClosed=portal.ShowDialog<PortalRepairWindow.Destination?>(this);
        try
        {
            var list=Field<ListBox>(portal,"PortalPresetDestinations");var apply=Field<Button>(portal,"PortalPresetApply");
            if(apply.IsEnabled||list.SelectedItem is not null)throw new Exception("Portal catalog implicitly selected a destination.");
            Field<TextBox>(portal,"PortalPresetSearch").Text=b.Id.ToString("D");await Task.Delay(100);
            if(list.Items.OfType<PortalRepairWindow.Destination>().Single()!=b||apply.IsEnabled)
                throw new Exception("Portal filter automatically chose a new destination.");
            list.SelectedItem=b;await Task.Delay(100);
            if(!apply.IsEnabled||!Field<TextBlock>(portal,"PortalPresetPreview").Text!.Contains(b.Id.ToString("D")))
                throw new Exception("Portal review omitted exact destination identity.");
            CaptureTestWindow(portal,"studio-group-dashboard-portal-profile");
            Click(apply);if(await portalClosed!=b)throw new Exception("Duplicate scene names selected wrong identity.");
        }
        finally{if(portal.IsVisible)portal.Close(null);await portalClosed;}
    }

    /// <summary>Exercise the actual reusable stamp catalog search, layer preview, rename and confirmed deletion without touching placed cells.</summary>
    private async Task VerifyStudioStampLibraryManagementAsync(string directory)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string texture=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle);
        string second=PrototypeShapeAsset.Create(directory,PrototypeShape.Square);
        var original=TileStampStore.Read(directory);
        var one=new TileStampPreset("Один",32,0,false,1,1,[new TileCell(0,0,texture,true)]);
        var full=new TileStampPreset("Строение",32,0,false,2,1,
            [new TileCell(0,0,texture,true,0),new TileCell(1,0,second,false,2)],true);
        var other=new TileStampPreset("Крупный",64,0,false,1,1,[new TileCell(0,0,texture)]);
        var snapshot=TileStampStore.Append(directory,TileStampStore.Append(directory,TileStampStore.Append(directory,original,one),full),other);
        var dialog=new TileStampLibraryWindow(directory,32,null);
        var closed=dialog.ShowDialog<ReviewedTileStamp?>(this);
        T Field<T>(string name) where T:Control=>dialog.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            var list=Field<ListBox>("TileStampLibraryList");var filter=Field<ComboBox>("TileStampLibraryFilter");
            filter.SelectedIndex=1;await Task.Delay(100);
            if(list.Items.OfType<TileStampPreset>().Select(p=>p.Name).ToHashSet().SetEquals(new[]{"Один","Строение"})!=true)
                throw new Exception("Stamp compatibility filter did not use the exact cell size.");
            filter.SelectedIndex=3;await Task.Delay(100);
            if(list.Items.OfType<TileStampPreset>().Single().Name!="Строение"||!Field<ComboBox>("TileStampLibraryLayer").IsEnabled)
                throw new Exception("Composite stamp filter did not expose per-layer preview.");
            Field<ComboBox>("TileStampLibraryLayer").SelectedIndex=3;
            await Task.Delay(100);CaptureTestWindow(dialog,"studio-group-dashboard-stamp-library");
            Field<TextBox>("TileStampLibraryRenameName").Text="Дом";
            Click(Field<Button>("TileStampLibraryRename"));
            await Task.Delay(100);
            var renamed=TileStampStore.Read(directory);
            if(renamed.Presets.Single(p=>p.Name=="Дом").Tiles.SequenceEqual(full.Tiles)!=true||
                renamed.Presets.Any(p=>p.Name=="Строение"))throw new Exception("Stamp rename changed the exact pattern.");
            try{TileStampStore.Remove(directory,snapshot,"Один");throw new Exception("Stale stamp catalog was overwritten.");}
            catch(InvalidDataException){}
            Field<TextBox>("TileStampLibrarySearch").Text="Дом";await Task.Delay(100);
            if(list.Items.OfType<TileStampPreset>().Single().Name!="Дом")throw new Exception("Stamp search did not preserve the renamed entry.");
            Click(Field<Button>("TileStampLibraryRemove"));
            for(int i=0;i<100&&!dialog.OwnedWindows.Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var confirm=dialog.OwnedWindows.Single(w=>w.IsVisible);
            Click(confirm.GetLogicalDescendants().OfType<Button>().Single(b=>b.Name=="TileStampLibraryRemoveCancel"));
            for(int i=0;i<100&&(confirm.IsVisible||!dialog.IsEnabled);i++)await Task.Delay(25);
            await Task.Delay(100);
            if(TileStampStore.Read(directory).Digest!=renamed.Digest)throw new Exception("Cancelling stamp removal wrote the catalog.");
            Click(Field<Button>("TileStampLibraryRemove"));
            for(int i=0;i<100&&!dialog.OwnedWindows.Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var confirm2=dialog.OwnedWindows.Single(w=>w.IsVisible);
            Click(confirm2.GetLogicalDescendants().OfType<Button>().Single(b=>b.Name=="TileStampLibraryRemoveConfirm"));
            for(int i=0;i<100&&(confirm2.IsVisible||!dialog.IsEnabled);i++)await Task.Delay(25);
            await Task.Delay(100);
            var remaining=TileStampStore.Read(directory);
            if(!remaining.Presets.Select(p=>p.Name).ToHashSet().SetEquals(new[]{"Один","Крупный"})||
                !File.Exists(Path.Combine(directory,texture))||!File.Exists(Path.Combine(directory,second)))
                throw new Exception("Removing one stamp altered other catalog entries or source assets.");
            Click(Field<Button>("TileStampLibraryCancel"));
            if(await closed is not null)throw new Exception("Catalog management unexpectedly armed a stamp.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await closed;}
    }

    /// <summary>Exercise the actual TileMap dock and two new stamp dialogs without starting a game or the full mechanics suite.</summary>
    private async Task VerifyStudioTileToolDockAsync(string directory)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string texture=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle);
        var map=new SceneTileMap(32,[new TileCell(0,0,texture,true),new TileCell(1,0,texture)]);
        var dialog=new TileMapEditorWindow(map,directory,[texture],texture){Width=960,Height=690};
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        T Field<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(150);
            var main=Field<Control>("TileMapPrimaryTools");var stampPanel=Field<Control>("TileMapStampTools");
            var scroll=Field<ScrollViewer>("StudioTileInspectorScroll");
            var mode=Field<ComboBox>("TileMapPaintMode");
            bool Reachable(Control control)=>control.IsEffectivelyVisible&&control.IsEnabled&&control.Bounds.Width>20&&control.Bounds.Height>10&&
                control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),dialog) is Point point&&
                dialog.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(control);
            for(int i=0;i<60&&(!Reachable(mode)||!Reachable(Field<ComboBox>("TileMapVisualLayer"))||!Reachable(Field<ComboBox>("TileMapAsset")));i++)await Task.Delay(25);
            CaptureTestWindow(dialog,"studio-group-dashboard-tile-tool-dock");
            if(!main.IsEffectivelyVisible||mode.Bounds.Width<110||!Reachable(mode)||
                !Reachable(Field<ComboBox>("TileMapVisualLayer"))||!Reachable(Field<ComboBox>("TileMapAsset"))||
                !Field<Control>("TileMapBulkTools").IsVisible||Field<Button>("TileStampArray").IsEnabled)
                {
                    string State(Control c)=>$"{c.Name}: {c.Bounds}, visible={c.IsEffectivelyVisible}, enabled={c.IsEnabled}, center={c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),dialog)}, hit={dialog.InputHitTest(c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),dialog)??default)?.GetType().Name}, reachable={Reachable(c)}";
                    throw new Exception($"TileMap primary mode/layer/asset or contextual tools not reachable. {State(mode)}; {State(Field<ComboBox>("TileMapVisualLayer"))}; {State(Field<ComboBox>("TileMapAsset"))}; viewport={scroll.Viewport}; bounds={scroll.Bounds}; bulk={Field<Control>("TileMapBulkTools").IsVisible}; array={Field<Button>("TileStampArray").IsEnabled}");
                }
            scroll.Offset=new Vector(0,Math.Max(0,stampPanel.Bounds.Y-5));await Task.Delay(100);
            if(!Reachable(Field<Button>("TileStampCopyArea"))||!Reachable(Field<Button>("TileStampLibrary")))
                throw new Exception("TileMap quick copy or stamp library is not reachable.");
            Click(Field<Button>("TileStampCopyArea"));
            var surface=Field<Control>("TileMapSurface");var pointer=new Pointer(101,PointerType.Mouse,true);
            Point Position(int x,int y)=>surface.TranslatePoint(new Point((x+.5)*TileMapEditorWindow.PixelCell,
                (y+.5)*TileMapEditorWindow.PixelCell),dialog)??throw new Exception("TileMap surface position.");
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,Position(12,9),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,Position(13,9),2,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
            await Task.Delay(80);
            if(mode.SelectedIndex!=(int)TileMapPaintMode.Stamp||!Field<Button>("TileStampTransform").IsEnabled||
                !Field<Button>("TileStampArray").IsEnabled||!Field<Button>("TileMoveRegion").IsEnabled||
                Field<TextBlock>("TileMapStampInfo").Text?.Contains(EditorLocalization.Format("TileStampSize",2,1,2))!=true)
                throw new Exception("The quick copy did not arm the exact two-cell stamp.");
            if(!Reachable(Field<Button>("TileStampTransform"))||!Reachable(Field<Button>("TileStampArray")))
                throw new Exception("Armed stamp transforms or array are not reachable at narrow width.");
            CaptureTestWindow(dialog,"studio-group-dashboard-tile-stamp-dock");
            Click(Field<Button>("TileStampTransform"));
            for(int i=0;i<100&&!dialog.OwnedWindows.OfType<TileStampTransformWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var transform=dialog.OwnedWindows.OfType<TileStampTransformWindow>().Single(w=>w.IsVisible);
            T TransformField<T>(string name) where T:Control=>transform.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            Click(TransformField<Button>("TileStampTransformClockwise"));
            if(!TransformField<Button>("TileStampTransformApply").IsEnabled||
                TransformField<TextBlock>("TileStampTransformInfo").Text?.Contains(EditorLocalization.Format("TileStampSize",1,2,2))!=true)
                throw new Exception("Stamp turn preview did not rotate the exact pattern.");
            await Task.Delay(80);CaptureTestWindow(transform,"studio-group-dashboard-tile-stamp-transform");
            Click(TransformField<Button>("TileStampTransformApply"));
            for(int i=0;i<100&&(transform.IsVisible||!dialog.IsEnabled);i++)await Task.Delay(25);
            if(transform.IsVisible||!dialog.IsEnabled||Field<Button>("TileMoveRegion").IsEnabled||
                Field<TextBlock>("TileMapStampInfo").Text?.Contains(EditorLocalization.Format("TileStampSize",1,2,2))!=true)
                throw new Exception("The rotated stamp was not armed or retained its old move source.");
            Click(Field<Button>("TileStampArray"));
            for(int i=0;i<100&&!dialog.OwnedWindows.OfType<TileStampArrayWindow>().Any(w=>w.IsVisible);i++)await Task.Delay(25);
            var array=dialog.OwnedWindows.OfType<TileStampArrayWindow>().Single(w=>w.IsVisible);
            T ArrayField<T>(string name) where T:Control=>array.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
            if(!ArrayField<Button>("TileStampArrayApply").IsEnabled||
                ArrayField<ListBox>("TileStampArrayChanges").Items.OfType<TileStampArrayChange>().Count()!=8)
                throw new Exception("Stamp array did not review exactly four disjoint copies.");
            await Task.Delay(100);
            if(!ArrayField<Button>("TileStampArrayApply").IsEnabled||
                ArrayField<ListBox>("TileStampArrayChanges").Items.OfType<TileStampArrayChange>().Count()!=8)
                throw new Exception("Initial stamp array preview was invalidated by queued unchanged input events.");
            CaptureTestWindow(array,"studio-group-dashboard-tile-stamp-array");
            array.Close(null);
            for(int i=0;i<100&&(array.IsVisible||!dialog.IsEnabled);i++)await Task.Delay(25);
            if(array.IsVisible||!dialog.IsEnabled||Field<Button>("TileMapUndo").IsEnabled)
                throw new Exception("Stamp review changed the authored local history.");
            Click(Field<Button>("TileMapSave"));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||!saved.Cells.SequenceEqual(map.Cells))
                throw new Exception("Navigation or stamp review changed original cells.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
    }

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
        a=ForgeSceneSprite2D.Write(a,PrototypeShapeAsset.Create(Path.GetDirectoryName(project.ProjectFilePath)!,PrototypeShape.Circle));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [a, b] });
        scene=await _projectService.LoadMainSceneAsync(project);
        var logic=new SceneGraphDraft(MessageGraph("Событие объекта"),[],sceneEntities:[a.Id,b.Id]);
        var end=logic.Document.Nodes.Single(node=>node.NodeTypeId==GraphNodeTypes.End).Id;
        var firstRule=logic.AddNode(GraphNodeTypes.Timer,30,220);
        var secondRule=logic.AddNode(GraphNodeTypes.Timer,30,410);
        logic.SetProperties(firstRule,"",null,5,repeat:true);
        logic.SetProperties(secondRule,"",null,7,repeat:true);
        logic.SetNodeNote(firstRule,"Проверка A");logic.SetNodeNote(secondRule,"Обновление A");
        logic.Connect(firstRule,"out",end);logic.Connect(secondRule,"out",end);
        var attachedGraph=SceneGraphDraft.WithObjectRuleOwners(logic.Document,
            new[]{new KeyValuePair<Guid,Guid>(firstRule,a.Id),new KeyValuePair<Guid,Guid>(secondRule,a.Id)});
        await ProjectService.SaveSceneGraphAsync(project,scene,attachedGraph,null);
        var graphPath=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] graphBytes=File.ReadAllBytes(graphPath);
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
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(graphPath).SequenceEqual(graphBytes))
                throw new Exception("Sticky inspector presentation changed authored data or history.");
        }

        try
        {
            ApplyPanelProfile(savedLayout with { Right = 255, Inspector = true });
            RefreshHierarchy(a.Id);
            for(int i=0;i<200&&(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="2");i++)await Task.Delay(25);
            var ruleShortcuts=InspectorOwnedRuleShortcuts.Children.OfType<Button>().ToArray();
            if(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="2"||ruleShortcuts.Length!=2||
                !ruleShortcuts.Select(row=>row.Tag).ToHashSet().SetEquals(new object[]{firstRule,secondRule})||
                ruleShortcuts.Any(row=>ToolTip.GetTip(row)?.ToString()?.Contains(((Guid)row.Tag!).ToString("D"),StringComparison.Ordinal)!=true||
                    row.Content is not TextBlock caption||caption.Text!=(Equals(row.Tag,firstRule)?"⚡ Проверка A":"⚡ Обновление A")))
                throw new Exception("Sticky inspector did not show only the exact saved, attached events.");
            await Task.Delay(60);
            if (!InspectorHeaderActions.IsVisible || InspectorHeaderName.Text != a.Name ||
                !InspectorHeaderEnabled.IsEnabled || InspectorHeaderEnabled.IsChecked != true ||
                ObjectEnabledInput.IsChecked != true || !InspectorHeaderVisibility.IsEnabled || !InspectorHeaderLock.IsEnabled ||
                InspectorHeaderActions.Bounds.Width <= 0 || InspectorHeaderEnabled.Bounds.Width <= 0 ||
                InspectorHeaderVisibility.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1 ||
                InspectorHeaderLock.Bounds.Right > InspectorHeaderActions.Bounds.Width + 1 ||
                !InspectorLogicAdd.IsVisible || !InspectorLogicAdd.IsEnabled || InspectorLogicActions.Bounds.Width<=0 ||
                InspectorLogicAdd.Bounds.Right>InspectorLogicActions.Bounds.Width+1)
                throw new Exception("Inspector header selection controls or responsive dock layout.");
            // A native layout/scroll pass may still be queued after ShowProject/RefreshHierarchy,
            // especially under concurrent Windows builds. Wait for the real hit target, not a fixed timing.
            bool CatalogReachable()
            {
                return AddParameter.IsEffectivelyVisible && AddParameter.IsEnabled && !InspectorNoSelectionText.IsVisible &&
                    !InspectorSectionCommands.IsEffectivelyVisible && AddParameter.Bounds.Width>0 && AddParameter.Bounds.Height>0 &&
                    AddParameter.TranslatePoint(new Point(AddParameter.Bounds.Width/2, AddParameter.Bounds.Height/2), this) is Point center &&
                    this.InputHitTest(center) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(AddParameter);
            }
            for(int i=0;i<200&&!CatalogReachable();i++)await Task.Delay(25);
            if(!CatalogReachable())
            {
                var point=AddParameter.TranslatePoint(new Point(AddParameter.Bounds.Width/2,AddParameter.Bounds.Height/2),this);
                var actualHit=point is Point p?this.InputHitTest(p):null;
                throw new Exception($"Sticky component catalog is not actually reachable: visible={AddParameter.IsEffectivelyVisible}, " +
                    $"enabled={AddParameter.IsEnabled}, empty={InspectorNoSelectionText.IsVisible}, tools={InspectorSectionCommands.IsEffectivelyVisible}, " +
                    $"bounds={AddParameter.Bounds}, center={point}, hit={actualHit}.");
            }
            foreach (var field in new[]{TransformXInput,TransformYInput,TransformScaleXInput,TransformScaleYInput,TransformRotationInput})
            {
                if (!field.IsEffectivelyVisible || !field.IsEnabled || field.Bounds.Width < 30 ||
                    field.TranslatePoint(new Point(0,0), StudioTransformFields) is not Point top ||
                    field.TranslatePoint(new Point(field.Bounds.Width,field.Bounds.Height), StudioTransformFields) is not Point bottom ||
                    top.X < -1 || top.Y < -1 || bottom.X > StudioTransformFields.Bounds.Width + 1 ||
                    bottom.Y > StudioTransformFields.Bounds.Height + 1)
                    throw new Exception("Compact transform fields are clipped.");
            }
            InspectorSectionToolsToggle.IsChecked = true;
            await Task.Delay(60);
            if (!InspectorSectionCommands.IsEffectivelyVisible)
                throw new Exception("Inspector section commands cannot be revealed.");
            InspectorSectionToolsToggle.IsChecked = false;
            Click(AddParameter);
            for (int i=0;i<80 && InspectorScrollViewer.ContextMenu is not {IsOpen:true};i++) await Task.Delay(25);
            if (InspectorScrollViewer.ContextMenu is not {IsOpen:true} componentMenu ||
                !componentMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Header,EditorLocalization.Get("LightHeading"))))
                throw new Exception("Component menu did not offer actual unused inspector sections.");
            componentMenu.Close();
            Unchanged();
            var firstShortcut=InspectorOwnedRuleShortcuts.Children.OfType<Button>().Single(row=>Equals(row.Tag,firstRule));
            Click(firstShortcut);
            try
            {
                for(int i=0;i<160&&!OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.GetVisualDescendants().OfType<Grid>()
                    .Any(heading=>heading.Name=="GraphStudioSelectedNode"&&Equals(heading.Tag,firstRule)));i++)await Task.Delay(25);
                if(!OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.GetVisualDescendants().OfType<Grid>()
                    .Any(heading=>heading.Name=="GraphStudioSelectedNode"&&Equals(heading.Tag,firstRule))))
                    throw new Exception("Attached-script shortcut did not focus the exact saved event.");
            }
            finally
            {
                foreach(var graph in OwnedWindows.OfType<GraphEditorWindow>().Where(w=>w.IsVisible).ToArray())graph.Close(false);
                for(int i=0;i<160&&_confirming;i++)await Task.Delay(25);
            }
            Unchanged();
            // The object action uses the ordinary graph session and selects B, not the first row A.
            RefreshHierarchy(b.Id);
            Click(firstShortcut);
            for(int i=0;i<200&&(!InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="0");i++)await Task.Delay(25);
            if(_confirming||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible)||
                !InspectorOwnedRuleBadge.IsVisible||InspectorOwnedRuleCount.Text!="0"||
                InspectorOwnedRuleShortcuts.IsVisible||InspectorOwnedRuleShortcuts.Children.Count!=0)
                throw new Exception("An obsolete script shortcut or count survived a different selected object.");
            if (!InspectorObjectScripts.IsVisible || !InspectorObjectScripts.IsEnabled)
                throw new Exception("Object visual script action missing.");
            try
            {
                Click(InspectorObjectScripts);
                for (int i = 0; i < 160 && !OwnedWindows.OfType<GraphEditorWindow>().Any(w => w.IsVisible &&
                    w.OwnedWindows.Any(d => d.IsVisible && d.Name == "ObjectScriptsWindow")); i++)
                    await Task.Delay(25);
                var graph = OwnedWindows.OfType<GraphEditorWindow>().Single(w => w.IsVisible);
                var scripts = graph.OwnedWindows.Single(w => w.IsVisible && w.Name == "ObjectScriptsWindow");
                var objects = scripts.GetLogicalDescendants().OfType<ListBox>().Single(x => x.Name == "ObjectScriptsObjects");
                if (!(objects.SelectedItem?.ToString() ?? "").Contains(b.Id.ToString("N")[..8], StringComparison.Ordinal))
                    throw new Exception("Object navigator selected a different UUID.");
                scripts.Close(null); graph.Close(false);
                for (int i = 0; i < 160 && _confirming; i++) await Task.Delay(25);
                if (_confirming) throw new Exception("Object graph session did not finish.");
            }
            finally
            {
                foreach (var graph in OwnedWindows.OfType<GraphEditorWindow>().Where(w => w.IsVisible).ToArray())
                {
                    foreach (var dialog in graph.OwnedWindows.Where(w => w.IsVisible).ToArray()) dialog.Close(null);
                    graph.Close(false);
                }
            }
            Unchanged(); RefreshHierarchy(a.Id);
            async Task Until(Func<bool> done,string error)
            {for(int i=0;i<200;i++){if(done())return;await Task.Delay(25);}throw new Exception(error);}
            async Task<ContextMenu> OpenLogicMenu()
            {
                Click(InspectorLogicAdd);
                await Until(()=>InspectorLogicAdd.ContextMenu is {IsOpen:true},"Inspector logic menu did not open.");
                return InspectorLogicAdd.ContextMenu!;
            }
            static MenuItem LogicItem(ContextMenu menu,string name)=>menu.Items.OfType<MenuItem>().Single(i=>i.Name==name);
            var stale=await OpenLogicMenu();var staleItem=LogicItem(stale,"InspectorLogicReadyRules");
            RefreshHierarchy(b.Id);stale.Close();staleItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(50);
            if(_confirming||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible))
                throw new Exception("Stale logic menu opened another object's graph.");
            RefreshHierarchy(a.Id);
            async Task CheckDirect(string itemName,string? childName)
            {
                var menu=await OpenLogicMenu();var item=LogicItem(menu,itemName);menu.Close();
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible&&w.OwnedWindows.Any(d=>d.IsVisible&&d.Name=="ObjectScriptsWindow")),
                    "Inspector direct logic session did not open: "+itemName);
                var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
                var form=graph.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                try
                {
                    if(!(form.GetLogicalDescendants().OfType<ListBox>().Single(x=>x.Name=="ObjectScriptsObjects").SelectedItem?.ToString()??"").Contains(a.Id.ToString("N")[..8],StringComparison.Ordinal))
                        throw new Exception("Inspector menu selected the wrong object.");
                    if(childName is not null)
                    {
                        await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name==childName),"Direct catalogue did not open: "+childName);
                        var nested=form.OwnedWindows.Single(w=>w.IsVisible&&w.Name==childName);
                        if(itemName is "InspectorLogicReadyRules" or "InspectorLogicMechanics")
                        {
                            bool rules=itemName=="InspectorLogicReadyRules";
                            var rows=nested.GetVisualDescendants().OfType<ListBox>().Single(x=>x.Name==(rules?"RuleRecipeList":"MechanicList"));
                            var ownerCard=nested.GetVisualDescendants().OfType<Control>().Single(x=>x.Name=="StudioRecipeOwnerCard");
                            var titleLabel=nested.GetVisualDescendants().OfType<TextBlock>().Single(x=>x.Name=="StudioRecipeTitle");
                            var primary=nested.GetVisualDescendants().OfType<Button>().Single(x=>x.Name==(rules?"RuleRecipeFill":"MechanicCreate"));
                            var divider=nested.GetVisualDescendants().OfType<GridSplitter>().Single(x=>x.Name=="StudioRecipeDivider");
                            string RecipeTitle()=>rows.SelectedItem switch
                            {GraphRuleRecipeCatalog.Recipe recipe=>recipe.Title,GraphMechanicRecipeCatalog.Mechanic mechanic=>mechanic.Title,_=>""};
                            await Until(()=>rows.Items.Count>0&&RecipeTitle().Length>0&&titleLabel.Text==RecipeTitle()&&
                                rows.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Name=="StudioRecipeEventCaption"&&x.IsEffectivelyVisible),
                                "Object recipe Studio did not show a real selection and event caption.");
                            if(!Equals(ownerCard.Tag,a.Id)||ToolTip.GetTip(ownerCard)?.ToString()?.Contains(a.Id.ToString("D"),StringComparison.Ordinal)!=true||
                                !ownerCard.IsEffectivelyVisible||!divider.IsEffectivelyVisible||!primary.Classes.Contains("primary")||
                                !ownerCard.GetVisualDescendants().OfType<Image>().Any(image=>Equals(image.Tag,a.Id)&&image.Source is not null))
                                throw new Exception("Object recipe Studio lost its exact preview, resize grip or primary action.");
                            var search=nested.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name==(rules?"RuleRecipeSearch":"MechanicSearch"));
                            search.Text="__missing_recipe__";
                            await Until(()=>rows.Items.Count==0&&!primary.IsEnabled&&ownerCard.IsEffectivelyVisible,
                                "Empty object recipe search lost the owner or allowed an action.");
                            search.Text="";
                            await Until(()=>rows.Items.Count>0&&RecipeTitle().Length>0&&titleLabel.Text==RecipeTitle(),
                                "Object recipe search did not restore the catalog.");
                            CaptureTestWindow(nested,rules?"studio-rule-visual-catalog":"studio-paired-visual-catalog");
                        }
                        if(itemName=="InspectorLogicReadyScripts")
                        {
                            var source=nested.GetLogicalDescendants().OfType<ComboBox>().Single(x=>x.Name=="ObjectScriptLibrarySource");
                            var purposes=nested.GetLogicalDescendants().OfType<ComboBox>().Single(x=>x.Name=="ObjectScriptLibraryPurpose");
                            var rows=nested.GetLogicalDescendants().OfType<ListBox>().Single(x=>x.Name=="ObjectScriptLibraryList");
                            await Until(()=>rows.Items.Count>0&&purposes.IsVisible,
                                "Direct ready script catalogue did not load.");
                            if(source.IsVisible||source.SelectedIndex!=1||rows.Items.Cast<ProjectObjectScriptLibrary.Entry>().Any(e=>!e.IsBuiltIn)||
                                !rows.Items.Cast<ProjectObjectScriptLibrary.Entry>().Any(e=>e.File=="visibility-toggle"))
                                throw new Exception("Direct ready catalogue offered local scripts or lost purpose filter.");
                            var scriptOwner=nested.GetVisualDescendants().OfType<Control>().Single(x=>x.Name=="StudioScriptOwnerCard");
                            var scriptTitle=nested.GetVisualDescendants().OfType<TextBlock>().Single(x=>x.Name=="StudioScriptSelectedTitle");
                            var scriptGrip=nested.GetVisualDescendants().OfType<GridSplitter>().Single(x=>x.Name=="StudioScriptLibraryDivider");
                            var configure=nested.GetVisualDescendants().OfType<Button>().Single(x=>x.Name=="ObjectScriptLibraryConfirm");
                            await Until(()=>rows.SelectedItem is ProjectObjectScriptLibrary.Entry entry&&scriptTitle.Text==entry.ToString(),
                                "Script library did not display the selected package.");
                            if(!Equals(scriptOwner.Tag,a.Id)||ToolTip.GetTip(scriptOwner)?.ToString()?.Contains(a.Id.ToString("D"),StringComparison.Ordinal)!=true||
                                !scriptOwner.IsEffectivelyVisible||!scriptGrip.IsEffectivelyVisible||!configure.Classes.Contains("primary")||
                                !scriptOwner.GetVisualDescendants().OfType<Image>().Any(image=>Equals(image.Tag,a.Id)&&image.Source is not null))
                                throw new Exception("Ready script Studio lost the exact owner preview, resize grip or primary action.");
                            // Selection changes before Avalonia realizes a virtualized row and applies the new
                            // visibility of the filters and preview. Wait for the actual arranged visuals, not
                            // just Items.Count or a selected title; otherwise a screenshot can show an empty shelf.
                            bool ReadyVisuals()
                            {
                                nested.UpdateLayout();
                                return rows.SelectedItem is ProjectObjectScriptLibrary.Entry entry&&
                                    rows.GetVisualDescendants().OfType<StackPanel>().Any(row=>row.Name=="StudioScriptRow"&&Equals(row.Tag,entry.File)&&
                                        row.IsEffectivelyVisible&&row.Bounds.Height>20&&row.Bounds.Width>40)&&
                                    purposes.IsEffectivelyVisible&&purposes.Bounds.Height>20&&
                                    nested.GetVisualDescendants().OfType<StackPanel>().Any(p=>p.Name=="ObjectScriptLibraryFlow"&&p.IsEffectivelyVisible&&p.Bounds.Height>20)&&
                                    nested.GetVisualDescendants().OfType<StackPanel>().Any(p=>p.Name=="ObjectScriptLibrarySettings"&&p.IsEffectivelyVisible&&p.Bounds.Height>20);
                            }
                            await Until(ReadyVisuals,"Ready script catalogue list, filters and full package preview were not actually arranged.");
                            CaptureTestWindow(nested,"studio-script-ready-catalog");
                        }
                        nested.Close(null);
                    }
                    else
                    {
                        var title=form.GetLogicalDescendants().OfType<TextBox>().Single(x=>x.Name=="RuleTitle");
                        await Until(()=>title.IsFocused,"Create rule shortcut did not focus the editable title.");
                    }
                }
                finally
                {
                    foreach(var nested in form.OwnedWindows.Where(w=>w.IsVisible).ToArray())nested.Close(null);
                    form.Close(null);graph.Close(false);
                }
                await Until(()=>!_confirming,"Inspector direct logic session did not finish.");
                Unchanged();
            }
            await CheckDirect("InspectorLogicCreate",null);
            await CheckDirect("InspectorLogicReadyRules","RuleRecipesWindow");
            await CheckDirect("InspectorLogicMechanics","MechanicRecipesWindow");
            await CheckDirect("InspectorLogicLibrary","ObjectScriptLibraryWindow");
            await CheckDirect("InspectorLogicReadyScripts","ObjectScriptLibraryWindow");
            // The component catalog now opens the same object-scoped graph tools, but never silently loses a numeric draft.
            var mechanicAction=ShowMechanicsAsync();
            MechanicsWindow? catalog=null;
            try
            {
                await Until(()=>(catalog=OwnedWindows.OfType<MechanicsWindow>().FirstOrDefault(w=>w.IsVisible)) is not null,
                    "Object mechanic catalog did not open.");
                T Find<T>(Control parent,string name) where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
                var list=Find<ListBox>(catalog!,"MechanicList");
                var logicButton=Find<Button>(catalog!,"MechanicStudioObjectLogic");
                if(!logicButton.IsEffectivelyVisible||!logicButton.IsEnabled||
                    !Equals(logicButton.Content,"⚡ "+EditorLocalization.Format("StudioMechanicObjectLogicCount",2)))
                    throw new Exception("Exact object logic count is not reachable from the mechanic catalog.");
                var assignedRules=logicButton.ContextMenu!.Items.OfType<MenuItem>().Where(item=>item.Name=="MechanicStudioAttachedRule").ToArray();
                if(assignedRules.Length!=2||!assignedRules.Select(item=>item.Tag).ToHashSet().SetEquals(new object[]{firstRule,secondRule})||
                    assignedRules.Any(item=>!Equals(item.Header,Equals(item.Tag,firstRule)?"⚡ Проверка A":"⚡ Обновление A")||
                        ToolTip.GetTip(item)?.ToString()?.Contains(((Guid)item.Tag!).ToString("D"),StringComparison.Ordinal)!=true))
                    throw new Exception("Mechanic catalog does not show the actual authored event identities.");
                Find<ComboBox>(catalog!,"MechanicCategories").SelectedIndex=0;
                var bodyPreset=MechanicPreset.All.Single(item=>item.Id=="DynamicBody");
                await Until(()=>list.Items.OfType<MechanicPreset>().Contains(bodyPreset),"The dynamic body preset is absent from the complete catalog.");
                list.SelectedItem=bodyPreset;
                var draft=Find<TextBox>(catalog!,"MechanicValue");
                await Until(()=>Equals(list.SelectedItem,bodyPreset)&&draft.IsVisible&&!string.IsNullOrWhiteSpace(draft.Text),
                    "The mechanic draft fixture did not select the collider.");
                string pendingValue=draft.Text=="56"?"57":"56";
                draft.Text=pendingValue;
                async Task<Window> ReviewLogic(string routeName)
                {
                    Click(logicButton);
                    await Until(()=>logicButton.ContextMenu is {IsOpen:true},"Mechanic logic menu did not open.");
                    var menu=logicButton.ContextMenu!;
                    var route=menu.Items.OfType<MenuItem>().Single(item=>item.Name==routeName);
                    menu.Close();route.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    await Until(()=>catalog!.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="MechanicStudioLogicDiscard"),
                        "Leaving a dirty mechanic for logic did not request consent.");
                    return catalog!.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="MechanicStudioLogicDiscard");
                }
                var review=await ReviewLogic("MechanicStudioBrowseLogic");
                Click(Find<Button>(review,"MechanicStudioKeepDraft"));
                await Until(()=>!review.IsVisible&&catalog!.IsVisible&&draft.Text==pendingValue,
                    "Returning from graph navigation did not keep the mechanic draft.");
                review=await ReviewLogic("MechanicStudioReadyMechanics");
                Click(Find<Button>(review,"MechanicStudioDiscardAndOpen"));
                await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(g=>g.IsVisible&&g.OwnedWindows.Any(d=>d.IsVisible&&d.Name=="ObjectScriptsWindow")),
                    "Mechanic catalog did not open the visual object navigator.");
                var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(g=>g.IsVisible);
                var form=graph.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                var selected=form.GetLogicalDescendants().OfType<ListBox>().Single(box=>box.Name=="ObjectScriptsObjects").SelectedItem;
                if(!(selected?.ToString()??"").Contains(a.Id.ToString("N")[..8],StringComparison.Ordinal))
                    throw new Exception("Mechanic catalog redirected to another object's logic.");
                await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow"),
                    "Mechanic catalog did not open its ready visual mechanics.");
                CaptureTestWindow(form.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow"),"studio-mechanic-visual-catalog");
                form.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow").Close(null);
                form.Close(null);graph.Close(false);
            }
            finally
            {
                if(catalog?.IsVisible==true)
                {
                    foreach(var dialog in catalog.OwnedWindows.Where(w=>w.IsVisible).ToArray())dialog.Close(false);
                    catalog.Close();
                }
                foreach(var graph in OwnedWindows.OfType<GraphEditorWindow>().Where(g=>g.IsVisible).ToArray())
                {
                    foreach(var form in graph.OwnedWindows.Where(w=>w.IsVisible).ToArray())
                    {
                        foreach(var nested in form.OwnedWindows.Where(w=>w.IsVisible).ToArray())nested.Close(null);
                        form.Close(null);
                    }
                    graph.Close(false);
                }
                await mechanicAction;
            }
            await Until(()=>!_confirming,"Mechanic logic session did not finish.");
            Unchanged();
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
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || AddParameter.IsVisible || InspectorHeaderName.Text != EditorLocalization.Format("InspectorHeaderGroupCount", 2))
                throw new Exception("Group selection header incorrect.");
            var groupBefore = _currentScene;
            InspectorHeaderEnabled.IsChecked = false; Click(InspectorHeaderEnabled);
            if (!ReferenceEquals(groupBefore, _currentScene)) throw new Exception("Hidden single-object header edited group.");
            RefreshHierarchy();
            if (InspectorHeaderActions.IsVisible || InspectorObjectScripts.IsVisible || InspectorLogicAdd.IsVisible || InspectorLogicActions.IsVisible || AddParameter.IsEffectivelyVisible || !InspectorNoSelectionText.IsVisible || !string.IsNullOrEmpty(InspectorHeaderName.Text))
                throw new Exception("Empty selection exposed stale header state.");
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Inspector activity wrote files before explicit save.");
        }
        finally { ApplyPanelProfile(savedLayout); }
    }
}

internal sealed partial class GraphEditorWindow
{
    /// <summary>Exercise actual graph tool windows using exact ports and UUIDs without saving a graph.</summary>
    internal async Task VerifyStudioGraphReviewAsync(Action<Window,string> capture)
    {
        static T Field<T>(Window d,string n) where T:Control=>d.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==n);
        async Task<Window> Opened(string name)
        {
            for(int i=0;i<100;i++){
                if(OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name==name) is {} open)return open;
                await Task.Delay(25);
            }
            throw new Exception("Graph review window did not open: "+name);
        }
        var original=_draft.Document;
        try{
            var variable=_draft.AddVariable("Счёт",0);
            var first=_draft.AddNode(GraphNodeTypes.AddInt,350,250);
            var second=_draft.AddNode(GraphNodeTypes.AddInt,350,450);
            _draft.SetProperties(first,"",variable,1);_draft.SetProperties(second,"",variable,2);
            var snapshot=_draft.Document;
            var passport=ShowNodePassportAsync(new PaletteChoice(GraphNodeTypes.BranchIntGe,NodeLabel(GraphNodeTypes.BranchIntGe)));
            var p=await Opened("GraphNodePassport");
            try{
                foreach(var port in GraphNodeTypes.Ports(GraphNodeTypes.BranchIntGe))
                    if(string.IsNullOrWhiteSpace(Field<TextBlock>(p,"GraphPassportPort_"+port.Id).Text))throw new Exception("Compiler port omitted from passport.");
                capture(p,"studio-group-dashboard-graph-passport");
            }finally{p.Close();await passport;}
            var usages=ShowVariableUsesAsync(variable);var v=await Opened("GraphVariableUsesWindow");
            try{
                var refs=Field<ListBox>(v,"GraphUseReferences");var search=Field<TextBox>(v,"GraphUseSearch");
                if(refs.Items.OfType<UsageRow>().Count()!=2)throw new Exception("Graph uses omitted a node.");
                search.Text=first.ToString("D");await Task.Delay(80);
                if(refs.Items.OfType<UsageRow>().Single().Node!=first||Field<Button>(v,"GraphUseGo").IsEnabled)
                    throw new Exception("UUID search selected the wrong reference or selected implicitly.");
                refs.SelectedIndex=0;await Task.Delay(80);
                if(!Field<Button>(v,"GraphUseRedirectOne").IsEnabled||
                    Field<TextBlock>(v,"GraphUseDetail").Text?.Contains(first.ToString("D"),StringComparison.Ordinal)!=true)
                    throw new Exception("Graph uses exact identity detail missing.");
                capture(v,"studio-group-dashboard-graph-variable-uses");
                Field<ComboBox>(v,"GraphUseScope").SelectedIndex=2;await Task.Delay(80);
                if(refs.Items.Count!=0||Field<Button>(v,"GraphUseRedirectMany").IsEnabled)
                    throw new Exception("HUD-only scope exposed graph redirects.");
            }finally{v.Close();await usages;}
            var audit=ShowConnectionAuditAsync();var a=await Opened("GraphConnectionAuditWindow");
            try{
                Field<TextBox>(a,"GraphAuditSearch").Text=second.ToString("D");
                await Task.Delay(80);
                var rows=Field<ListBox>(a,"GraphAuditFindings");
                if(rows.Items.Count==0||rows.Items.OfType<ConnectionAuditRow>().Any(row=>row.Node!=second)||
                    Field<Button>(a,"GraphAuditGo").IsEnabled)throw new Exception("Graph audit UUID search lost exact issue.");
                rows.SelectedIndex=0;await Task.Delay(80);
                if(!Field<Button>(a,"GraphAuditGo").IsEnabled||
                    Field<TextBlock>(a,"GraphAuditDetail").Text?.Contains(second.ToString("D"),StringComparison.Ordinal)!=true)
                    throw new Exception("Graph audit exact detail missing.");
                capture(a,"studio-group-dashboard-graph-connection-audit");
            }finally{a.Close();await audit;}
            if(!ReferenceEquals(snapshot,_draft.Document))throw new Exception("View-only graph reviews mutated authored draft.");
        }finally{
            while(_draft.CanUndo&&!ReferenceEquals(original,_draft.Document))_draft.Undo(false);
            Refresh();
        }
    }
}
