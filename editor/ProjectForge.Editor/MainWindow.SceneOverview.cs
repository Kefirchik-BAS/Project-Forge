using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a purely navigational map of the active 2D scene without interrupting an authoring gesture.</summary>
    private bool CanOpenSceneOverview()=>CanOpenViewportAuthoringTools()&&_currentScene is {} scene&&
        ScenePrimitives3D.Read(scene).Length==0&&double.IsFinite(_cameraZoom)&&_cameraZoom>0&&
        SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0;

    /// <summary>Review authored objects and tile regions, then apply only the explicitly chosen camera centre and selection.</summary>
    private async void OnSceneOverviewClick(object? sender,RoutedEventArgs args)
    {
        if(!CanOpenSceneOverview()||_currentProject is not {} project||_currentScene is not {} scene)return;
        var viewport=new Rect((-_cameraOffset.X-SceneCanvas.Bounds.Width/2)/_cameraZoom,
            (-_cameraOffset.Y-SceneCanvas.Bounds.Height/2)/_cameraZoom,
            SceneCanvas.Bounds.Width/_cameraZoom,SceneCanvas.Bounds.Height/_cameraZoom);
        SceneOverviewChoice? choice;
        BookmarkScope? bookmarkScope=null;bool bookmarksUnavailable=false;
        try
        {
            var store=CurrentBookmarkStore(project.ProjectId);bookmarkScope=new BookmarkScope(project,scene,store,store.Read());
        }
        catch(Exception error) when(BookmarkInputError(error)){bookmarksUnavailable=true;}
        _confirming=true;
        try
        {
            var snapshot=SceneOverviewPlan.Build(scene,_hiddenObjects,_fixedObjects,viewport);
            var bookmarks=bookmarkScope?.Snapshot.Items.Where(item=>item.SceneId==scene.SceneId).ToArray();
            choice=await new SceneOverviewWindow(snapshot,_selectedEntityId,bookmarks,bookmarksUnavailable).ShowDialog<SceneOverviewChoice?>(this);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("SceneOverviewTitle"),error);return;}
        finally{_confirming=false;}
        if(choice is null)return;
        if(!CanOpenSceneOverview()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            !double.IsFinite(choice.Center.X)||!double.IsFinite(choice.Center.Y)||
            choice.SelectId is {} selected&&!scene.Entities.Any(e=>e.Id==selected)||
            choice.SelectIds is {} group&&(choice.SelectId.HasValue||group.Length is <1 or >256||
                group.Distinct().Count()!=group.Length||group.Any(id=>!scene.Entities.Any(e=>e.Id==id))))
        {SetStatus(EditorLocalization.Get("SceneObjectFindStale"),warning:true);return;}
        if(choice.Bookmark is {} bookmark)
        {
            if(bookmarkScope is not null&&RecallViewportBookmark(bookmarkScope,bookmark,bookmarkScope.Snapshot.Digest))SceneCanvas.Focus();
            return;
        }
        bool limited=false;
        if(choice.FitBounds is {} bounds)
        {
            if(!double.IsFinite(bounds.Width)||!double.IsFinite(bounds.Height)||bounds.Width<=0||bounds.Height<=0||
                bounds.Center!=choice.Center)return;
            double requested=Math.Min(Math.Max(1,SceneCanvas.Bounds.Width-48)/bounds.Width,
                Math.Max(1,SceneCanvas.Bounds.Height-48)/bounds.Height);
            double minimum=SceneTileMap.Read(scene).Cells.Count>0?0.01:0.15;
            limited=requested<minimum;_cameraZoom=Math.Clamp(requested,minimum,4);
        }
        _cameraOffset=new Point(-choice.Center.X*_cameraZoom,-choice.Center.Y*_cameraZoom);
        if(choice.SelectIds is {} ids)RefreshHierarchy(selectionIds:ids);
        else if(choice.SelectId is {} id)RefreshHierarchy(id);
        else RenderScene();
        SceneCanvas.Focus();
        SetStatus(EditorLocalization.Get(limited?"SceneOverviewFitLimited":"SceneOverviewMoved"),warning:limited);
    }
}
