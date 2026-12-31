using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
#if FORGE_EDITOR_TEST
    private string? _roomLayoutTemplatesTestRoot;
#endif
    /// <summary>Use local project-scoped editor preferences rather than authored scene resources.</summary>
    private RoomLayoutTemplateStore CurrentRoomLayoutTemplates(Guid projectId)
    {
#if FORGE_EDITOR_TEST
        if(_roomLayoutTemplatesTestRoot is not null)return new(_roomLayoutTemplatesTestRoot,projectId);
#endif
        return RoomLayoutTemplateStore.ForProject(projectId);
    }
    /// <summary>Open a room builder at the same snapped viewport centre as normal object placement.</summary>
    private async void OnRoomLayoutClick(object? sender,RoutedEventArgs args)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} pose)return;
        await CreateRoomLayoutAsync(project,scene,pose);
    }

    /// <summary>Commit exactly the reviewed walls and floor geometry; reusable visuals remain independent of scene history.</summary>
    private async Task CreateRoomLayoutAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeTransform2D centre)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
        RoomLayoutReview? approved;
        RoomLayoutTemplateStore? templateStore=null;
        try{templateStore=CurrentRoomLayoutTemplates(project.ProjectId);}
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
        _confirming=true;
        try{approved=await new RoomLayoutWindow(centre.PositionX,centre.PositionY,scene.Entities,templateStore).ShowDialog<RoomLayoutReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("RoomLayoutTitle"),error);return;}
        finally{_confirming=false;}
        if(approved is null||!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
        string? wallPath=null,floorPath=null;
        try
        {
            var next=RoomLayoutPlan.Review(approved.Request,scene.Entities.Length);
            if(!next.CanApply||!approved.Walls.SequenceEqual(next.Walls)||!approved.Floors.SequenceEqual(next.Floors))
            {SetStatus(EditorLocalization.Get("RoomLayoutChanged"),warning:true);return;}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            wallPath=PrototypeShapeAsset.Create(directory,next.Request.Material);
            if(next.Request.FloorMaterial is {} floorMaterial)
                floorPath=floorMaterial==next.Request.Material?wallPath:PrototypeShapeAsset.Create(directory,floorMaterial);
            bool Valid(string asset)=>IsUsableSpriteAsset(asset)&&SceneSpriteRegion.Pixels(GetSpriteBitmap(asset),null) is {} pixels&&
                pixels==new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size);
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||!Valid(wallPath)||
                (floorPath is {} floorAsset&&!Valid(floorAsset)))
            {SetStatus(EditorLocalization.Get("RoomLayoutResourcesOnly"),warning:true);return;}
            ForgeSceneEntity Sprite(string name,string asset,ForgeTransform2D pose)=>
                ForgeSceneTransform2D.Write(WithLibrarySprite(CreateSceneEntity(name),asset,null),pose);
            var walls=next.Walls.Select((wall,i)=>
            {
                string name=EditorLocalization.Format("RoomLayoutObjectName",EditorLocalization.Get(wall.Side),scene.Entities.Length+i+1);
                var entity=Sprite(name,wallPath,wall.Pose);
                return SceneBox2D.Write(entity,new SceneBox2D(RoomLayoutPlan.LocalWallSize,RoomLayoutPlan.LocalWallSize));
            }).ToArray();
            var floors=floorPath is {} fp?next.Floors.Select((part,i)=>Sprite(
                EditorLocalization.Format("RoomLayoutFloorObjectName",scene.Entities.Length+walls.Length+i+1),fp,part.Pose)).ToArray():[];
            var entities=floors.Concat(walls).ToArray();
            var newIds=entities.Select(e=>e.Id).ToHashSet();
            if(newIds.Count!=entities.Length||scene.Entities.Any(e=>newIds.Contains(e.Id)))throw new InvalidDataException(EditorLocalization.Get("RoomLayoutChanged"));
            // Floor is deliberately placed behind existing scene objects. Their relative order and all components stay unchanged.
            var all=floors.Concat(scene.Entities).Concat(walls).ToArray();
            ProjectService.ValidateLinkedPrefabScene(all);
            RememberScene();_currentScene=scene with{Entities=all};
            RefreshSpriteAssets(wallPath,revealSelection:false);RefreshHierarchy(selectionIds:entities.Select(e=>e.Id).ToArray());
            if(_resourceDock is {} dock)_=dock.RefreshAsync();
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            SetStatus(EditorLocalization.Format("RoomLayoutDoneComplete",walls.Length,floors.Length));
        }
        catch(Exception error)
        {
            ReportError(EditorLocalization.Get("RoomLayoutTitle"),error);
            if((wallPath is not null||floorPath is not null)&&ReferenceEquals(scene,_currentScene))
                SetStatus(EditorLocalization.Get("RoomLayoutResourcesOnly"),warning:true);
        }
    }
}
