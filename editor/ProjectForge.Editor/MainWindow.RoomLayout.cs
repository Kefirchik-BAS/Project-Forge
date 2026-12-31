using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a room builder at the same snapped viewport centre as normal object placement.</summary>
    private async void OnRoomLayoutClick(object? sender,RoutedEventArgs args)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} pose)return;
        await CreateRoomLayoutAsync(project,scene,pose);
    }

    /// <summary>Commit exactly the reviewed wall geometry; a single reusable visual remains independent of scene history.</summary>
    private async Task CreateRoomLayoutAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeTransform2D centre)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
        RoomLayoutReview? approved;
        _confirming=true;
        try{approved=await new RoomLayoutWindow(centre.PositionX,centre.PositionY,scene.Entities).ShowDialog<RoomLayoutReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("RoomLayoutTitle"),error);return;}
        finally{_confirming=false;}
        if(approved is null||!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
        string? path=null;
        try
        {
            var next=RoomLayoutPlan.Review(approved.Request,scene.Entities.Length);
            if(!next.CanApply||!approved.Walls.SequenceEqual(next.Walls)){SetStatus(EditorLocalization.Get("RoomLayoutChanged"),warning:true);return;}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            path=PrototypeShapeAsset.Create(directory,next.Request.Material);
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
                !IsUsableSpriteAsset(path)||SceneSpriteRegion.Pixels(GetSpriteBitmap(path),null) is not {} pixels||
                pixels!=new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size))
            {SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);return;}
            var entities=next.Walls.Select((wall,i)=>
            {
                string name=EditorLocalization.Format("RoomLayoutObjectName",EditorLocalization.Get(wall.Side),scene.Entities.Length+i+1);
                var entity=ForgeSceneTransform2D.Write(WithLibrarySprite(CreateSceneEntity(name),path,null),wall.Pose);
                return SceneBox2D.Write(entity,new SceneBox2D(RoomLayoutPlan.LocalWallSize,RoomLayoutPlan.LocalWallSize));
            }).ToArray();
            if(entities.Select(e=>e.Id).Distinct().Count()!=entities.Length||
                scene.Entities.Any(e=>entities.Any(created=>created.Id==e.Id)))throw new InvalidDataException(EditorLocalization.Get("RoomLayoutChanged"));
            var all=scene.Entities.Concat(entities).ToArray();
            ProjectService.ValidateLinkedPrefabScene(all);
            RememberScene();_currentScene=scene with{Entities=all};
            RefreshSpriteAssets(path,revealSelection:false);RefreshHierarchy(selectionIds:entities.Select(e=>e.Id).ToArray());
            if(_resourceDock is {} dock)_=dock.RefreshAsync();
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            SetStatus(EditorLocalization.Format("RoomLayoutDone",entities.Length));
        }
        catch(Exception error)
        {
            ReportError(EditorLocalization.Get("RoomLayoutTitle"),error);
            if(path is not null&&ReferenceEquals(scene,_currentScene))SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);
        }
    }
}
