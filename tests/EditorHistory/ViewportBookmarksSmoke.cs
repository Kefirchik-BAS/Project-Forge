using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Drive the actual viewport menu, middle-button pan and scene browsing while verifying local persistence.</summary>
    private async Task VerifyViewportBookmarksAsync(DirectoryInfo root)
    {
        var oldTestRoot=_viewportBookmarksTestRoot;
        var priorLayout=CapturePanels();
        _viewportBookmarksTestRoot=Path.Combine(root.FullName,"isolated-view-preferences");
        try
        {
            var project=await _projectService.CreateAsync(root.FullName,"Named views");
            var scene=await _projectService.LoadMainSceneAsync(project);
            var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Market"},
                new ForgeTransform2D(210,-140,0,1,1));
            await _projectService.SaveSceneAsync(project,scene with{Entities=[entity]});
            var second=await _projectService.CreateSceneAsync(project,"Another scene");
            await ShowProjectAsync(project);
            project=_currentProject!;var baseline=_currentScene!;
            RefreshHierarchy(entity.Id);
            byte[] manifest=File.ReadAllBytes(project.ProjectFilePath),saved=File.ReadAllBytes(baseline.SceneFilePath);
            var store=CurrentBookmarkStore(project.ProjectId);
            byte[] otherScene=File.ReadAllBytes(second.SceneFilePath);
            ResetHistory();

            static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            static void Click(Control control,RoutedEvent routed)=>control.RaiseEvent(new RoutedEventArgs(routed));
            async Task Until(Func<bool> done,string error)
            {
                for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
                throw new Exception(error);
            }
            await Until(()=>SceneCanvas.Bounds.Width>200&&SceneCanvas.Bounds.Height>200&&ViewportBookmarksButton.Bounds.Width>20,"Viewport not laid out");
            void Pan(double x,double y)
            {
                var point=SceneCanvas.TranslatePoint(new Point(120,100),this)??throw new Exception("Pan layout");
                var pointer=new Pointer(810,PointerType.Mouse,true);
                SceneCanvas.RaiseEvent(new PointerPressedEventArgs(SceneCanvas,pointer,this,point,1,
                    new PointerPointProperties(RawInputModifiers.MiddleMouseButton,PointerUpdateKind.MiddleButtonPressed),KeyModifiers.None,1));
                var target=point+new Vector(x,y);
                SceneCanvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent,SceneCanvas,pointer,this,target,2,
                    new PointerPointProperties(RawInputModifiers.MiddleMouseButton,PointerUpdateKind.Other),KeyModifiers.None));
                SceneCanvas.RaiseEvent(new PointerReleasedEventArgs(SceneCanvas,pointer,this,target,3,
                    new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.MiddleButtonReleased),KeyModifiers.None,MouseButton.Middle));
                if(_isPanning)throw new Exception("Pan did not end");
            }
            ContextMenu Menu()
            {
                Click(ViewportBookmarksButton,Button.ClickEvent);
                return ViewportBookmarksButton.ContextMenu is {IsOpen:true} menu?menu:throw new Exception("Viewport bookmark popup missing");
            }
            async Task<Window> Manage()
            {
                var menu=Menu();
                Click(menu.Items.OfType<MenuItem>().Single(i=>i.Name=="ViewportBookmarksManage"),MenuItem.ClickEvent);
                await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ViewportBookmarksWindow"),"Bookmark manager not open");
                return OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ViewportBookmarksWindow");
            }
            void Unchanged()
            {
                if(!ReferenceEquals(baseline,_currentScene)||!SelectedIds().SequenceEqual([entity.Id])||UndoMenu.IsEnabled||HasChanges||
                    !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved))
                    throw new Exception("Bookmark edited authored state");
            }
            _cameraZoom=1.75;_cameraOffset=new Point(0,0);RenderScene();
            Pan(-315,210);
            var expectedOffset=_cameraOffset;double expectedZoom=_cameraZoom;
            var manager=await Manage();
            Find<TextBox>(manager,"ViewportBookmarkName").Text="Market_view";
            await Until(()=>Find<Button>(manager,"ViewportBookmarkSave").IsEnabled,"Name not accepted");
            Click(Find<Button>(manager,"ViewportBookmarkSave"),Button.ClickEvent);
            var bookmark=store.Read().Items.Single();
            if(bookmark.SceneId!=baseline.SceneId||bookmark.Name!="Market_view"||bookmark.Zoom!=expectedZoom||
                bookmark.CenterX!=-expectedOffset.X/expectedZoom||bookmark.CenterY!=-expectedOffset.Y/expectedZoom)
                throw new Exception("Incorrect saved view center/zoom");
            Find<TextBox>(manager,"ViewportBookmarkName").Text="MARKET_VIEW";
            await Until(()=>!Find<Button>(manager,"ViewportBookmarkSave").IsEnabled,"Duplicate name offered");
            await Task.Delay(120); CaptureTestWindow(manager,"viewport-bookmarks");
            Click(Find<Button>(manager,"Cancel"),Button.ClickEvent);
            await Until(()=>!manager.IsVisible&&IsEnabled,"Bookmark manager close");
            Unchanged();

            // Change the view and panel dimensions, then recall from the direct visible menu.
            Click(FitSceneButton,Button.ClickEvent);
            ApplyPanelProfile(priorLayout with{Left=350,Right=380,Output=false});
            await Task.Delay(100);
            var popup=Menu();
            Click(popup.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,bookmark.Id)),MenuItem.ClickEvent);
            await Until(()=>_cameraZoom==expectedZoom&&Math.Abs(_cameraOffset.X-expectedOffset.X)<1e-8&&Math.Abs(_cameraOffset.Y-expectedOffset.Y)<1e-8,
                "Exact world center/zoom not restored");
            Unchanged();

            // A second scene never lists or applies the saved view, even when using buttons retained from the old popup.
            ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(c=>c.Id==second.SceneId);
            OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>_currentScene?.SceneId==second.SceneId&&!_switching,"Second scene navigation");
            var otherBefore=_currentScene!; var otherOffset=_cameraOffset;
            popup=Menu();
            if(popup.Items.OfType<MenuItem>().Any(i=>i.Name=="ViewportBookmarkRecall"))throw new Exception("Another scene received saved bookmark");
            popup.Close();
            if(_cameraOffset!=otherOffset||!ReferenceEquals(otherBefore,_currentScene)||HasChanges)throw new Exception("Scene switch view changed");
            var otherProject=Guid.NewGuid();
            if(CurrentBookmarkStore(otherProject).Read().Items.Count!=0)throw new Exception("Another project received bookmark");

            // Reopen the original saved scene, load the exact persisted local file again and recall.
            ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(c=>c.Id==baseline.SceneId);
            OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>_currentScene?.SceneId==baseline.SceneId&&!_switching,"Original scene reopen");
            var reopened=_currentScene!;
            popup=Menu();
            Click(popup.Items.OfType<MenuItem>().Single(i=>Equals(i.Tag,bookmark.Id)),MenuItem.ClickEvent);
            await Until(()=>_cameraZoom==expectedZoom&&Math.Abs(_cameraOffset.X-expectedOffset.X)<1e-8&&Math.Abs(_cameraOffset.Y-expectedOffset.Y)<1e-8,
                "Persisted bookmark failed after reopen");
            manager=await Manage();
            Find<ListBox>(manager,"ViewportBookmarkList").SelectedItem=Find<ListBox>(manager,"ViewportBookmarkList").Items.OfType<ViewportBookmark>().Single();
            Click(Find<Button>(manager,"ViewportBookmarkRemove"),Button.ClickEvent);
            if(store.Read().Items.Count!=0)throw new Exception("Explicit local remove failed");
            Click(Find<Button>(manager,"Cancel"),Button.ClickEvent);
            await Until(()=>!manager.IsVisible,"Manager did not close");
            if(!ReferenceEquals(reopened,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(second.SceneFilePath).SequenceEqual(otherScene)||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Local removal changed project data");
        }
        finally
        {
            ViewportBookmarksButton.ContextMenu?.Close();
            _viewportBookmarksTestRoot=oldTestRoot;
            ApplyPanelProfile(priorLayout);
        }
    }
}
