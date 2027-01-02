using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Creation is a new ordinary authoring action; do not interrupt a runtime, another modal or pointer gesture.</summary>
    private bool CanCreatePrototypeShape()=>CanUseSceneSelectionSets()&&!_bindingBusy&&!_importingSprites&&
        _currentScene is {} scene&&ScenePrimitives3D.Read(scene).Length==0&&
        SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0;

    /// <summary>Expose the shortcut in an empty scene without expanding the hierarchy permanently.</summary>
    private void RefreshPrototypeShapeAvailability()
    {
        bool available=_currentScene is {} scene&&scene.Entities.Length==0&&ScenePrimitives3D.Read(scene).Length==0;
        if(PrototypeShapeButton is not null)PrototypeShapeButton.IsVisible=available;
        if(EmptySceneQuickActions is not null)EmptySceneQuickActions.IsVisible=available&&_currentScene is {} emptyViewport&&
            SceneTileMap.Read(emptyViewport).Cells.Count==0;
        if(FirstLevelChecklistButton is not null)FirstLevelChecklistButton.IsVisible=
            _currentScene is {} level&&ScenePrimitives3D.Read(level).Length==0;
        if(SceneEmptyText is not null)SceneEmptyText.Text=EditorLocalization.Get(available?"EmptyScenePrototypeHint":"EmptySceneHint");
        if(EmptySceneFirstPlayerOffer is not null)EmptySceneFirstPlayerOffer.IsVisible=
            available&&_currentScene is {} empty&&FirstPlayerCandidate(empty);
    }

    /// <summary>Direct empty-scene authoring shortcuts, sharing the existing guarded creation/import/catalog paths.</summary>
    private async void OnEmptySceneQuickClick(object? sender, RoutedEventArgs args)
    {
        if(sender is not Button button||!button.IsEffectivelyVisible||!button.IsEnabled||
            !CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            scene.Entities.Length!=0||SceneTileMap.Read(scene).Cells.Count!=0||SpritePlacementHint.IsVisible)return;
        if(sender==EmptySceneAddObject)OnAddObjectClick(sender,args);
        else if(sender==EmptySceneReadySprite)await BrowsePrototypeSpritesAsync(project,scene);
        else if(sender==EmptySceneImportSprite)await ImportSpritesAsync(assign:true);
        else if(sender==EmptySceneRoom)OnRoomLayoutClick(sender,args);
    }

    /// <summary>Only a truly unassigned empty 2D scene is eligible for the explicit first-player bootstrap.</summary>
    private static bool FirstPlayerCandidate(ForgeSceneManifest scene) =>
        scene.Entities.Length==0&&ScenePrimitives3D.Read(scene).Length==0&&
        !ScenePlayer.HasAuthoredSettings(scene)&&!SceneCamera.HasAuthoredSettings(scene);

    /// <summary>Create one ordinary top-down player with follow camera at the same snapped centre as a prototype shape.</summary>
    private void OnCreateFirstPlayerClick(object? sender,RoutedEventArgs args)
    {
        if(!EmptySceneFirstPlayerButton.IsEffectivelyVisible||_currentProject is not {} project||_currentScene is not {} scene)return;
        CreateFirstPlayerAtCenter(project,scene);
    }

    /// <summary>Both explicit first-player shortcuts use exactly the same bootstrap and stale-scene guard.</summary>
    private void CreateFirstPlayerAtCenter(ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||!FirstPlayerCandidate(scene)||
            SceneTileMap.Read(scene).Cells.Count!=0||
            PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} pose)return;
        CreatePrototypeShape(PrototypeShape.Circle,project,scene,pose,firstPlayer:true);
    }

    /// <summary>Choose an original shape from the existing hierarchy; a dismissed menu performs no file or scene action.</summary>
    private void OnPrototypeShapeMenuClick(object? sender,RoutedEventArgs args)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene)return;
        var menu=new ContextMenu();
        foreach(var shape in PrototypeShapeAsset.QuickShapes())
        {
            var item=new MenuItem{Name="PrototypeShape"+shape,Header=EditorLocalization.Get(PrototypeShapeAsset.ActionKey(shape))};
            ToolTip.SetTip(item,EditorLocalization.Get("PrototypeShapeHelp"));
            item.Click+=(_,_)=>{menu.Close();CreatePrototypeShape(shape,project,scene);};
            menu.Items.Add(item);
        }
        var gallery=new MenuItem{Name="PrototypeGalleryQuick",Header=EditorLocalization.Get("PrototypeGalleryTitle")};
        gallery.Click+=async (_,_)=>{menu.Close();await BrowsePrototypeSpritesAsync(project,scene);};
        menu.Items.Add(gallery);
        var room=new MenuItem{Name="RoomLayoutQuick",Header=EditorLocalization.Get("RoomLayoutTitle")};
        room.Click+=(_,args)=>{menu.Close();OnRoomLayoutClick(room,args);};menu.Items.Add(room);
        PrototypeShapeButton.ContextMenu=menu;menu.Open(PrototypeShapeButton);
    }

    /// <summary>The permanent File submenu uses precisely the same creation path.</summary>
    private void OnPrototypeShapeClick(object? sender,RoutedEventArgs args)
    {
        if(sender is MenuItem{Tag:string tag}&&Enum.TryParse<PrototypeShape>(tag,out var shape)&&Enum.IsDefined(shape)&&
            _currentProject is {} project&&_currentScene is {} scene)CreatePrototypeShape(shape,project,scene);
    }

    /// <summary>Capture the same snapped world position as ordinary sprite placement at the user's blank-canvas click.
    /// A closed or stale context menu cannot publish a resource or add an object.</summary>
    private MenuItem? PrototypeHereMenu(ContextMenu menu,Point point,bool snap)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            !new Rect(SceneCanvas.Bounds.Size).Contains(point)||PlacementTransform(point,snap) is not {} pose)return null;
        var heading=new MenuItem{Name="PrototypeShapeHere",Header=EditorLocalization.Get("PrototypeShapeHere")};
        ToolTip.SetTip(heading,EditorLocalization.Get("PrototypeShapeHereHelp"));
        foreach(var shape in PrototypeShapeAsset.QuickShapes())
        {
            var item=new MenuItem{Name="PrototypeShapeHere"+shape,Header=EditorLocalization.Get(PrototypeShapeAsset.ActionKey(shape))};
            ToolTip.SetTip(item,EditorLocalization.Get("PrototypeShapeHereHelp"));
            item.Click+=(_,_) =>
            {
                if(!menu.IsOpen)return;
                menu.Close();CreatePrototypeShape(shape,project,scene,pose);
            };
            heading.Items.Add(item);
        }
        var gallery=new MenuItem{Name="PrototypeGalleryHere",Header=EditorLocalization.Get("PrototypeGalleryTitle")};
        gallery.Click+=async (_,_)=>{if(!menu.IsOpen)return;menu.Close();await BrowsePrototypeSpritesAsync(project,scene,pose);};
        heading.Items.Add(gallery);
        var room=new MenuItem{Name="RoomLayoutHere",Header=EditorLocalization.Get("RoomLayoutTitle")};
        room.Click+=async (_,_)=>{if(!menu.IsOpen)return;menu.Close();await CreateRoomLayoutAsync(project,scene,pose);};
        heading.Items.Add(room);
        return heading;
    }

    /// <summary>Open the same ready-made asset gallery from the File menu and command palette.</summary>
    private async void OnPrototypeGalleryClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is {} project&&_currentScene is {} scene)await BrowsePrototypeSpritesAsync(project,scene);
    }

    /// <summary>Only an explicit gallery confirmation can generate a project PNG; a stale scene cannot be modified.</summary>
    private async Task BrowsePrototypeSpritesAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeTransform2D? fixedPose=null,bool locateImported=false)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
        try
        {
            var choice=await new PrototypeSpriteGalleryWindow().ShowDialog<PrototypeSpriteGalleryWindow.Result?>(this);
            if(choice is null||!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
            if(choice.Batch is {} batch)
            {
                ImportPrototypeSpriteSet(project,scene,batch);return;
            }
            if(choice.Place)
            {
                var placement=fixedPose??PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways);
                if(placement is not {} pose)return;
                if(choice.ScalePercent!=100)pose=pose with{ScaleX=pose.ScaleX*(choice.ScalePercent/100.0),ScaleY=pose.ScaleY*(choice.ScalePercent/100.0)};
                if(!InspectorTransformRules.IsValid(pose)){SetStatus(EditorLocalization.Get("PrototypeGalleryConfigInvalid"),warning:true);return;}
                CreatePrototypeShape(choice.Shape,project,scene,pose,galleryTint:choice.TintRgb,galleryKind:choice.Placement);
                return;
            }
            // Importing alone does not create an object, change a scene or take an Undo snapshot.
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            string path=choice.TerrainAtlas?PrototypeTerrainAsset.CreateAtlas(directory):PrototypeShapeAsset.Create(directory,choice.Shape);
            RefreshSpriteAssets(path,revealSelection:false);
            if(_resourceDock is {} dock)
            {
                if(locateImported)await dock.LocateAsync(ProjectResourceKind.Sprite,path);
                else _=dock.RefreshAsync();
            }
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            SetStatus(EditorLocalization.Format("PrototypeGalleryImported",path));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("PrototypeGalleryTitle"),error);}
    }

    /// <summary>Publish only the reviewed visible set, preserving each independent asset and never editing the scene.</summary>
    private void ImportPrototypeSpriteSet(ForgeProjectManifest project,ForgeSceneManifest scene,PrototypeShape[] shapes)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            shapes.Length<2||shapes.Length>Enum.GetValues<PrototypeShape>().Length||
            shapes.Distinct().Count()!=shapes.Length||shapes.Any(shape=>!Enum.IsDefined(shape)))return;
        int imported=0;string? last=null;
        try
        {
            string root=Path.GetDirectoryName(project.ProjectFilePath)!;
            foreach(var shape in shapes)
            {
                if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))break;
                last=PrototypeShapeAsset.Create(root,shape);imported++;
            }
        }
        catch(Exception error){ReportError(EditorLocalization.Get("PrototypeGalleryTitle"),error);}
        finally
        {
            // Generated assets are deliberately not undone or deleted on a partial failure.
            if(last is not null&&ReferenceEquals(project,_currentProject))
            {
                RefreshSpriteAssets(last,revealSelection:false);
                if(_resourceDock is {} dock)_=dock.RefreshAsync();
                if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            }
            SetStatus(EditorLocalization.Format(imported==shapes.Length?"PrototypeGallerySetImported":"PrototypeGallerySetPartial",imported,shapes.Length),
                warning:imported!=shapes.Length);
        }
    }

    /// <summary>The hierarchy and File menu retain the existing center-of-view placement.</summary>
    private void CreatePrototypeShape(PrototypeShape shape,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        if(PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is {} pose)
            CreatePrototypeShape(shape,project,scene,pose);
    }

    /// <summary>Publish one new original PNG only on explicit creation, then add one ordinary Sprite2D at the reviewed pose.</summary>
    private void CreatePrototypeShape(PrototypeShape shape,ForgeProjectManifest project,ForgeSceneManifest scene,ForgeTransform2D pose,
        bool firstPlayer=false, PrototypeObstaclePreset? obstacle=null, PrototypeGoalPreset? goal=null,int galleryTint=0xFFFFFF,
        PrototypeSpriteGalleryWindow.PlacementKind? galleryKind=null,bool authoringPlayer=false,string? nameOverride=null,
        Size? worldOverride=null,string? existingAsset=null,string? existingDigest=null,GamePlayerSetup? playerSetup=null,GamePlatformSetup? platformSetup=null,GameTriggerSetup? triggerSetup=null,SceneDecorBehaviour? npcSetup=null)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            !Enum.IsDefined(shape)||!InspectorTransformRules.IsValid(pose)||galleryTint is <0 or >0xFFFFFF||
            (galleryTint!=0xFFFFFF&&(firstPlayer||obstacle.HasValue||goal.HasValue))||
            (galleryKind is {} role&&(!Enum.IsDefined(role)||firstPlayer||obstacle.HasValue||goal.HasValue))||
            (authoringPlayer&&!firstPlayer)||
            ((existingAsset is null)!=(existingDigest is null))||
            (existingAsset is not null&&(worldOverride is null||!IsUsableSpriteAsset(existingAsset)))||
            (firstPlayer&&(!(authoringPlayer?CanAuthorGamePlayer(scene):FirstPlayerCandidate(scene)&&SceneTileMap.Read(scene).Cells.Count==0)||
                shape!=PrototypeShape.Circle||obstacle.HasValue||goal.HasValue))||
            (nameOverride is not null&&(string.IsNullOrWhiteSpace(nameOverride)||nameOverride.Length>128))||
            (worldOverride is {} worldSize&&(!double.IsFinite(worldSize.Width)||!double.IsFinite(worldSize.Height)||worldSize.Width<=0||worldSize.Height<=0))||
            (playerSetup is not null&&(!firstPlayer||!playerSetup.IsValid))||
            (platformSetup is not null&&(!obstacle.HasValue||firstPlayer||goal.HasValue||galleryKind.HasValue||!platformSetup.IsValid||
                (!platformSetup.OneWay&&!InspectorTransformRules.IsValid(pose with{PositionX=pose.PositionX+platformSetup.DeltaX,PositionY=pose.PositionY+platformSetup.DeltaY}))))||
            (triggerSetup is not null&&(firstPlayer||obstacle.HasValue||goal.HasValue||galleryKind.HasValue||platformSetup is not null||
                !triggerSetup.IsValid||!CanCreatePrototypeGoal(scene)||triggerSetup.Target?.Id==scene.SceneId))||
            (npcSetup is {} npc&&(!npc.IsValid||npc.Mode!="encounter"||!CanCreatePrototypeGoal(scene)||firstPlayer||obstacle.HasValue||goal.HasValue||
                triggerSetup is not null||platformSetup is not null||galleryKind!=PrototypeSpriteGalleryWindow.PlacementKind.Decoration))||
            (obstacle is {} obstacleKind&&(!Enum.IsDefined(obstacleKind)||shape!=PrototypeShape.Square||goal.HasValue))||
            (goal is {} goalKind&&(!Enum.IsDefined(goalKind)||shape!=PrototypeGoalShape(goalKind)||!CanCreatePrototypeGoal(scene))))return;
        string? path=null;
        try
        {
            // Reject unavailable component capacity before creating a reusable resource.
            if(galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Light&&scene.Entities.Count(e=>SceneLighting2D.Read(e).HasValue)>=SceneLighting2D.Limit)
            {SetStatus(EditorLocalization.Get("LightLimit"),warning:true);return;}
            if(galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Particles&&scene.Entities.Count(e=>SceneParticleEmitter.Read(e).HasValue)>=ParticleSimulation.EmitterLimit)
            {SetStatus(EditorLocalization.Get("ParticleLimit"),warning:true);return;}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            if(existingAsset is not null)
            {
                var encoded=ReadSpriteEncoded(existingAsset);
                if(encoded is null||Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(encoded))!=existingDigest)
                {SetStatus(EditorLocalization.Get("GameObjectAssetStale"),warning:true);return;}
                // Use the reviewed existing file without generating a placeholder or copying bytes.
                path=existingAsset;
                ClearSpriteCache();
            }
            else if(galleryKind.HasValue)
            {
                using var png=PrototypeShapeAsset.Encode(shape);
                path=GeneratedSpriteFile.FindOrCreate(directory,_allSpriteAssets.Select(asset=>asset.AssetPath),"Prototype-"+shape,png);
            }
            else path=PrototypeShapeAsset.Create(directory,shape);
            // The local resource is deliberately independent of scene history; don't delete it if later placement fails.
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
                !IsUsableSpriteAsset(path)||SceneSpriteRegion.Pixels(GetSpriteBitmap(path),null) is not {} pixels)
            {
                SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);return;
            }
            var name=nameOverride??(firstPlayer?EditorLocalization.Get("FirstPlayerObjectName"):
                obstacle is {} preset?EditorLocalization.Format("PrototypeObjectName",
                    EditorLocalization.Get("PrototypeObstacleName"+preset),scene.Entities.Length+1):
                goal is {} goalPreset?EditorLocalization.Format("PrototypeObjectName",
                    EditorLocalization.Get("PrototypeGoalName"+goalPreset),scene.Entities.Length+1):
                EditorLocalization.Format("PrototypeObjectName",EditorLocalization.Get(PrototypeShapeAsset.NameKey(shape)),scene.Entities.Length+1));
            var entity=ForgeSceneTransform2D.Write(WithLibrarySprite(CreateSceneEntity(name),path,null),pose);
            // Gallery color is an ordinary editable presentation component; the reusable PNG always stays neutral.
            if(galleryTint!=0xFFFFFF)entity=(SceneSpritePresentation.Default with{TintRgb=galleryTint}).Write(entity);
            bool galleryCollider=galleryKind is PrototypeSpriteGalleryWindow.PlacementKind.Solid or PrototypeSpriteGalleryWindow.PlacementKind.Dynamic or PrototypeSpriteGalleryWindow.PlacementKind.Trigger;
            if(firstPlayer||obstacle.HasValue||goal.HasValue||galleryCollider||triggerSetup is not null)
            {
                // All explicit playable presets share the same exact rectangle geometry. Preset world
                // dimensions are represented by ordinary object scale, never multiplied into the local box.
                if(existingAsset is null&&pixels!=new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size))
                {SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);return;}
                var size=SpritePreviewGeometry.BaseSize(pixels);
                Size? world=worldOverride??(obstacle is {} exactPreset?PrototypeObstacleDimensions(exactPreset):
                    goal is {} exactGoal?PrototypeGoalDimensions(exactGoal):null);
                if(world is {} dimensions)
                {
                    var scaled=pose with{ScaleX=dimensions.Width/size.Width,ScaleY=dimensions.Height/size.Height};
                    if(!InspectorTransformRules.IsValid(scaled))
                    {SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);return;}
                    entity=ForgeSceneTransform2D.Write(entity,scaled);
                }
                var box=playerSetup is not null?playerSetup.Body(size):platformSetup is not null?platformSetup.Body(size):
                    triggerSetup is not null?triggerSetup.Body(size):goal is {} triggerPreset?new SceneBox2D(size.Width,size.Height,IsTrigger:true,TriggerAction:PrototypeGoalAction(triggerPreset)):
                    new SceneBox2D(size.Width,size.Height,IsTrigger:galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Trigger,
                        Dynamic:galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Dynamic);
                entity=SceneBox2D.Write(entity,box);
                if(SceneBox2D.Read(entity)!=box)throw new InvalidDataException(EditorLocalization.Get("ColliderFitUnavailable"));
                if(existingAsset is null&&goal is {} colorPreset)
                    entity=(SceneSpritePresentation.Default with{TintRgb=PrototypeGoalTint(colorPreset)}).Write(entity);
                if(existingAsset is null&&triggerSetup is {} zone)
                    entity=(SceneSpritePresentation.Default with{TintRgb=GameZoneTint(zone.Action)}).Write(entity);
            }
            if(galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Light)
                entity=SceneLighting2D.Write(entity,PointLight2D.Default);
            if(galleryKind==PrototypeSpriteGalleryWindow.PlacementKind.Particles)
                entity=SceneParticleEmitter.Write(entity,ParticleEmitterSettings.Default);
            if(npcSetup is {} character)entity=character.Write(entity);
            var next=scene with{Entities=scene.Entities.Append(entity).ToArray()};
            if(firstPlayer)
            {
                next=new ScenePlayer(entity.Id,playerSetup?.Speed??ScenePlayer.DefaultSpeed).Write(next);
                next=new SceneCamera(entity.Id,playerSetup?.Zoom??1).Write(next);
                if(playerSetup is not null)next=SceneMovementKeys.Write(next,playerSetup.Keys);
            }
            if(firstPlayer||obstacle.HasValue||goal.HasValue||triggerSetup is not null||npcSetup is not null||(galleryKind.HasValue&&galleryKind.Value!=PrototypeSpriteGalleryWindow.PlacementKind.Decoration))
                ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;
            // Select the reusable resource, but keep the new object and hierarchy controls in view.
            // RefreshSpriteAssets already clears a filename filter when necessary.
            RefreshSpriteAssets(path, revealSelection:false);RefreshHierarchy(entity.Id);
            if(_resourceDock is {} dock)_=dock.RefreshAsync();
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            if(galleryKind is {} chosen&&chosen!=PrototypeSpriteGalleryWindow.PlacementKind.Decoration)
                SetStatus(EditorLocalization.Format("PrototypeGalleryRoleCreated",EditorLocalization.Get("PrototypePlacement"+chosen),path));
            else if(npcSetup is not null)SetStatus(EditorLocalization.Format("GameObjectNpcCreated",name,path));
            else if(triggerSetup is not null)SetStatus(EditorLocalization.Format("GameObjectTriggerCreated",name,path));
            else SetStatus(EditorLocalization.Format(firstPlayer?"FirstPlayerCreated":
                obstacle.HasValue?"PrototypeObstacleCreated":goal.HasValue?"PrototypeGoalCreated":"PrototypeShapeCreated",path));
        }
        catch(Exception error)
        {
            ReportError(EditorLocalization.Get("PrototypeShapeTitle"),error);
            if(path is not null&&ReferenceEquals(scene,_currentScene))
                SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);
        }
    }
}
