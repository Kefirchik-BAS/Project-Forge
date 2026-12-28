using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
#if FORGE_EDITOR_TEST
    private string? _viewportBookmarksTestRoot;
#endif
    private sealed record BookmarkScope(ForgeProjectManifest Project,ForgeSceneManifest Scene,
        ViewportBookmarkStore Store,ViewportBookmarkSnapshot Snapshot);

    /// <summary>Do not interrupt any active authoring gesture or modal transition.</summary>
    private bool CanUseViewportBookmarks()=>CanUseResources()&&_currentScene is not null&&
        !_isPanning&&_hierarchyDrag is null&&_brushStroke is null&&_dockPointer is null&&
        _eraseOperation is null&&_placementAsset is null&&!_spritePickerMode&&_prefabPlacement is null&&
        _runtimeService is null&&!_boundPreviewBusy&&SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0;

    private bool BookmarkScopeCurrent(BookmarkScope scope)=>ReferenceEquals(scope.Project,_currentProject)&&
        ReferenceEquals(scope.Scene,_currentScene)&&!_switching&&!_saving&&!_confirming;

    private ViewportBookmarkStore CurrentBookmarkStore(Guid projectId)
    {
#if FORGE_EDITOR_TEST
        if(_viewportBookmarksTestRoot is not null)return new(_viewportBookmarksTestRoot,projectId);
#endif
        return ViewportBookmarkStore.ForProject(projectId);
    }

    /// <summary>Read the current scene's inert local preferences, with direct recall from the viewport header.</summary>
    private void OnViewportBookmarksClick(object? sender,RoutedEventArgs e)
    {
        if(!CanUseViewportBookmarks()||_currentProject is not {} project||_currentScene is not {} scene)return;
        try
        {
            var store=CurrentBookmarkStore(project.ProjectId);
            var scope=new BookmarkScope(project,scene,store,store.Read());
            var menu=new ContextMenu();
            var manage=new MenuItem{Name="ViewportBookmarksManage",Header=EditorLocalization.Get("ViewportBookmarksManage")};
            manage.Click+=async(_,_)=>{menu.Close();await ManageViewportBookmarksAsync(scope);};
            menu.Items.Add(manage);
            menu.Items.Add(new Separator());
            var items=scope.Snapshot.Items.Where(item=>item.SceneId==scene.SceneId).ToArray();
            if(items.Length==0)menu.Items.Add(new MenuItem{Header=EditorLocalization.Get("ViewportBookmarkEmpty"),IsEnabled=false});
            foreach(var bookmark in items)
            {
                var item=new MenuItem{Name="ViewportBookmarkRecall",Tag=bookmark.Id,Header=new TextBlock{Text=bookmark.Name}};
                item.Click+=(_,_)=>{menu.Close();RecallViewportBookmark(scope,bookmark,scope.Snapshot.Digest);};
                menu.Items.Add(item);
            }
            menu.Closing+=(_,_)=>Avalonia.Threading.Dispatcher.UIThread.Post(()=>
            {
                if(ReferenceEquals(ViewportBookmarksButton.ContextMenu,menu)&&!menu.IsOpen)
                    ViewportBookmarksButton.ContextMenu=null;
            });
            ViewportBookmarksButton.ContextMenu=menu;
            menu.Open(ViewportBookmarksButton);
        }
        catch(Exception error) when(BookmarkInputError(error)){SetStatus(error.Message);}
    }

    /// <summary>Restore exact world center and scale without changing selection, authored history or game camera.</summary>
    private bool RecallViewportBookmark(BookmarkScope scope,ViewportBookmark bookmark,string? digest)
    {
        if(!CanUseViewportBookmarks()||!BookmarkScopeCurrent(scope)||bookmark.SceneId!=scope.Scene.SceneId)return false;
        try
        {
            var current=scope.Store.Read();
            if(current.Digest!=digest||!current.Items.Contains(bookmark))
                throw new InvalidDataException(EditorLocalization.Get("ViewportBookmarkChanged"));
            double minimum=SceneTileMap.Read(scope.Scene).Cells.Count>0?0.01:0.15;
            if(bookmark.Zoom<minimum)
            {SetStatus(EditorLocalization.Get("ViewportBookmarkZoomInvalid"));return false;}
            _cameraZoom=bookmark.Zoom;
            _cameraOffset=new Point(-bookmark.CenterX*bookmark.Zoom,-bookmark.CenterY*bookmark.Zoom);
            RenderScene();
            SetStatus(EditorLocalization.Format("ViewportBookmarkRecalled",bookmark.Name));
            return true;
        }
        catch(Exception error) when(BookmarkInputError(error)){SetStatus(error.Message);return false;}
    }

    /// <summary>Named save/remove operations affect only the exact current scene's local user preference list.</summary>
    private async Task ManageViewportBookmarksAsync(BookmarkScope scope)
    {
        if(!CanUseViewportBookmarks()||!BookmarkScopeCurrent(scope))return;
        try
        {
            var snapshot=scope.Store.Read();
            if(snapshot.Digest!=scope.Snapshot.Digest)throw new InvalidDataException(EditorLocalization.Get("ViewportBookmarkChanged"));
            // Capture world center, not viewport-size-dependent screen coordinates.
            var current=new ViewportBookmark(Guid.NewGuid(),scope.Scene.SceneId,"", -_cameraOffset.X/_cameraZoom,-_cameraOffset.Y/_cameraZoom,_cameraZoom);
            var dialog=new Window {Name="ViewportBookmarksWindow",Title=EditorLocalization.Get("ViewportBookmarksManage"),
                Width=510,Height=440,MinWidth=440,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var list=new ListBox {Name="ViewportBookmarkList",MinHeight=100};
            var name=new TextBox {Name="ViewportBookmarkName",PlaceholderText=EditorLocalization.Get("ViewportBookmarkName"),MaxLength=ViewportBookmarkStore.MaxName};
            var detail=new TextBlock {Name="ViewportBookmarkDetail",TextWrapping=TextWrapping.Wrap};
            var status=new TextBlock {Name="ViewportBookmarkStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
            Button Make(string key)=>new(){Name=key,Content=EditorLocalization.Get(key)};
            var save=Make("ViewportBookmarkSave");var go=Make("ViewportBookmarkGo");var remove=Make("ViewportBookmarkRemove");var close=Make("Cancel");
            var header=new TextBlock{Text=EditorLocalization.Format("ViewportBookmarkHint",scope.Scene.Name),TextWrapping=TextWrapping.Wrap};
            var saveRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=7};
            saveRow.Children.Add(name);Grid.SetColumn(save,1);saveRow.Children.Add(save);
            var buttons=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var button in new[]{go,remove,close}){button.Margin=new Thickness(0,0,6,0);buttons.Children.Add(button);}
            var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto,Auto,Auto,Auto"),RowSpacing=8};
            body.Children.Add(header);Grid.SetRow(list,1);body.Children.Add(list);
            Grid.SetRow(detail,2);body.Children.Add(detail);Grid.SetRow(saveRow,3);body.Children.Add(saveRow);
            Grid.SetRow(buttons,4);body.Children.Add(buttons);Grid.SetRow(status,5);body.Children.Add(status);
            dialog.Content=body;

            void Refresh()
            {
                bool selected=list.SelectedItem is ViewportBookmark;
                go.IsEnabled=remove.IsEnabled=selected;
                detail.Text=selected&&list.SelectedItem is ViewportBookmark item
                    ?EditorLocalization.Format("ViewportBookmarkPosition",item.CenterX,item.CenterY,item.Zoom*100)
                    :EditorLocalization.Format("ViewportBookmarkCurrent",current.CenterX,current.CenterY,current.Zoom*100);
                save.IsEnabled=snapshot.Items.Count<ViewportBookmarkStore.TotalLimit&&
                    snapshot.Items.Count(b=>b.SceneId==scope.Scene.SceneId)<ViewportBookmarkStore.PerSceneLimit&&
                    ViewportBookmarkStore.ValidName(name.Text) is {} valid&&ViewportBookmarkStore.Valid(current with{Name=valid})&&
                    !snapshot.Items.Any(b=>b.SceneId==scope.Scene.SceneId&&string.Equals(b.Name,valid,StringComparison.OrdinalIgnoreCase));
            }
            void RefreshList(Guid? selected)
            {
                list.ItemsSource=snapshot.Items.Where(b=>b.SceneId==scope.Scene.SceneId).ToArray();
                list.SelectedItem=snapshot.Items.FirstOrDefault(b=>b.SceneId==scope.Scene.SceneId&&b.Id==selected);
                Refresh();
            }
            list.SelectionChanged+=(_,_)=>Refresh();
            name.TextChanged+=(_,_)=>Refresh();
            save.Click+=(_,_) =>
            {
                if(!BookmarkScopeCurrent(scope)||ViewportBookmarkStore.ValidName(name.Text) is not {} valid)return;
                try
                {
                    var item=current with{Id=Guid.NewGuid(),Name=valid};
                    snapshot=scope.Store.Add(snapshot,item);
                    name.Text="";RefreshList(item.Id);status.Text=EditorLocalization.Format("ViewportBookmarkSaved",valid);
                }
                catch(Exception error) when(BookmarkInputError(error)){status.Text=error.Message;}
            };
            remove.Click+=(_,_) =>
            {
                if(!BookmarkScopeCurrent(scope)||list.SelectedItem is not ViewportBookmark item||item.SceneId!=scope.Scene.SceneId)return;
                try{snapshot=scope.Store.Remove(snapshot,item);RefreshList(null);status.Text=EditorLocalization.Format("ViewportBookmarkRemoved",item.Name);}
                catch(Exception error) when(BookmarkInputError(error)){status.Text=error.Message;}
            };
            go.Click+=(_,_)=>{if(list.SelectedItem is ViewportBookmark item)dialog.Close(item);};
            close.Click+=(_,_)=>dialog.Close(null);
            RefreshList(null);
            var result=await dialog.ShowDialog<ViewportBookmark?>(this);
            if(result is not null)RecallViewportBookmark(scope,result,snapshot.Digest);
        }
        catch(Exception error) when(BookmarkInputError(error)){SetStatus(error.Message);}
    }

    private static bool BookmarkInputError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
