using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using System.Globalization;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    internal enum GameObjectRole { Player, Block, WallHorizontal, WallVertical, OneWayPlatform, MovingPlatform, Pickup, Finish, Damage, Heal, Checkpoint, Defeat, Portal, Decoration, Dynamic, Trigger, Light, Particles, IndependentZone, Npc }
    private sealed record GameObjectChoice(GameObjectRole Role,string Caption,PrototypeShape Shape,Size Dimensions,
        string Description,PrototypeObstaclePreset? Obstacle=null,PrototypeGoalPreset? Goal=null,
        PrototypeSpriteGalleryWindow.PlacementKind? Gallery=null)
    {
        public override string ToString()=>Caption;
    }
    private sealed record GameObjectArt(string? Path,string Caption,SpriteLibraryImporter.ReviewedSprite? Import=null) { public override string ToString()=>Caption; }
    private sealed record GameObjectPlan(GameObjectChoice Choice,string Name,ForgeTransform2D Pose,Size World,GamePlayerSetup? Player,
        GamePlatformSetup? Platform,GameTriggerSetup? Trigger,string? Asset,string? Digest,SpriteLibraryImporter.ReviewedSprite? Import,bool ConfigureMechanic=false,SceneDecorBehaviour? Npc=null);

    /// <summary>Actual runtime movement, camera and physical key settings for a newly authored player.</summary>
    private sealed record GamePlayerSetup(bool Platformer,double Speed,double Jump,double Zoom,string Keys)
    {
        internal bool IsValid=>double.IsFinite(Speed)&&Speed is >=1 and <=10000&&double.IsFinite(Jump)&&Jump is >=.1 and <=30&&
            double.IsFinite(Zoom)&&Zoom is >=.15 and <=4&&SceneMovementKeys.TryNormalize(Keys,out var keys)&&keys==Keys;
        internal SceneBox2D Body(Size basis)=>Platformer
            ?new(basis.Width,basis.Height,Dynamic:true,FixedRotation:true,Platformer:true,JumpSpeed:Jump)
            :new(basis.Width,basis.Height);
    }

    /// <summary>Ordinary one-way or moving platform parameters, used by the existing native collider runtime.</summary>
    private sealed record GamePlatformSetup(bool OneWay,double DeltaX,double DeltaY,double Seconds)
    {
        internal bool IsValid=>OneWay?DeltaX==0&&DeltaY==0:double.IsFinite(DeltaX)&&double.IsFinite(DeltaY)&&
            double.IsFinite(Seconds)&&Math.Abs(DeltaX)<=10000&&Math.Abs(DeltaY)<=10000&&SceneBox2D.ValidRoute(DeltaX,DeltaY,Seconds);
        internal SceneBox2D Body(Size basis)=>OneWay?new(basis.Width,basis.Height,OneWay:true):
            new(basis.Width,basis.Height,TravelX:DeltaX,TravelY:DeltaY,TravelSeconds:Seconds);
    }

    /// <summary>Exact reviewed destination identity and scene revision; the display name is never used as a reference.</summary>
    private sealed record GamePortalTarget(Guid Id,string Name,string File,string Revision,bool PlayerReady,bool CameraReady)
    {
        internal static GamePortalTarget? From(ForgeSceneManifest scene)
        {
            if(scene.SourceRevision is not string revision||string.IsNullOrEmpty(revision))return null;
            bool player=CanCreatePrototypeGoal(scene);
            return new(scene.SceneId,PortalRepairWindow.Destination.Safe(scene.Name),Path.GetFileName(scene.SceneFilePath),
                revision,player,player&&SceneCamera.Read(scene).Target==ScenePlayer.Read(scene).Id);
        }
        public override string ToString()=>Name+" ("+File+")";
    }

    /// <summary>Native action roles use the same collider dispatcher as authored inspector triggers.</summary>
    private sealed record GameTriggerSetup(int Action,int Amount,GamePortalTarget? Target,bool PreserveHealth=false)
    {
        internal bool IsValid=>(!PreserveHealth || Action==6) && (Action switch
        {
            2 or 6=>Amount==25&&Target is null,
            4 or 5=>Amount is >=1 and <=100&&Target is null,
            7=>Amount==25&&Target is not null,
            _=>false
        });
        internal SceneBox2D Body(Size basis)=>new(basis.Width,basis.Height,IsTrigger:true,
            TriggerAction:Action,TriggerAmount:Amount,TargetScene:Target?.Id,PreserveCheckpointHealth:PreserveHealth);
    }

    /// <summary>The original neutral art is tinted per role; imported images remain unchanged.</summary>
    private static int GameZoneTint(int action)=>action switch
    {
        2=>0xE76A83,4=>0xF47D62,5=>0x64DFA4,6=>0xF5C45B,7=>0x77B7FF,_=>0xFFFFFF
    };
    private static int GameZoneAction(GameObjectRole role)=>role switch
    {
        GameObjectRole.Damage=>4,GameObjectRole.Heal=>5,GameObjectRole.Checkpoint=>6,
        GameObjectRole.Defeat=>2,GameObjectRole.Portal=>7,_=>0
    };

    /// <summary>A player can be authored after the scene has objects or tiles, without replacing an authored player or camera.</summary>
    internal static bool CanAuthorGamePlayer(ForgeSceneManifest scene)=>
        ScenePrimitives3D.Read(scene).Length==0&&!ScenePlayer.HasAuthoredSettings(scene)&&!SceneCamera.HasAuthoredSettings(scene);

    /// <summary>The command palette opens the same authoring dialog as the level workflow.</summary>
    private async void OnGameObjectWizardClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is {} project&&_currentScene is {} scene)await ShowGameObjectWizardAsync(project,scene);
    }

#if FORGE_EDITOR_TEST
    // Inject only an OS picker result in the real-window check; selection, review and publication remain production paths.
    private string? _gameObjectFileForTests;
#endif

    /// <summary>Ask for one local supported image; do not write to the project from the picker.</summary>
    private async Task<string?> PickGameObjectImageAsync(Window dialog)
    {
#if FORGE_EDITOR_TEST
        if(_gameObjectFileForTests is {} testFile)return testFile;
#endif
        var files=await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title=EditorLocalization.Get("GameObjectSelectFile"),AllowMultiple=false,
            FileTypeFilter=[new FilePickerFileType(EditorLocalization.Get("SpriteImageTypes")){Patterns=["*.png","*.jpg","*.jpeg"]}]
        });
        if(files.Count!=1)return null;
        if(!files[0].Path.IsFile)throw new InvalidDataException(EditorLocalization.Get("SpriteImportLocalOnly"));
        return files[0].Path.LocalPath;
    }

    /// <summary>Create one invisible event-only object with exact authored geometry, no generated art or collider.</summary>
    private bool CreateIndependentGameZone(ForgeProjectManifest project,ForgeSceneManifest scene,GameObjectPlan plan)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            plan.Choice.Role!=GameObjectRole.IndependentZone||plan.Pose.ScaleX!=1||plan.Pose.ScaleY!=1||
            !InspectorTransformRules.IsValid(plan.Pose)||string.IsNullOrWhiteSpace(plan.Name)||plan.Name.Length>128)return false;
        try
        {
            var zone=new SceneTriggerZone2D(plan.World.Width,plan.World.Height);
            var entity=SceneTriggerZone2D.Write(ForgeSceneTransform2D.Write(CreateSceneEntity(plan.Name),plan.Pose),zone);
            var next=scene with{Entities=scene.Entities.Append(entity).ToArray()};
            SceneTriggerZone2D.ValidateScene(next.Entities);ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("TriggerZoneUpdated"));
            return true;
        }
        catch(InvalidDataException error){SetStatus(error.Message,warning:true);return false;}
    }

    /// <summary>One authoring entry point creates real compatible objects, not a demonstration scene. Nothing is written before confirmation.</summary>
    private async Task ShowGameObjectWizardAsync(ForgeProjectManifest project,ForgeSceneManifest scene,GameObjectRole? preferred=null)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} center)return;
        string T(string key)=>EditorLocalization.Get(key);
        var basis=SpritePreviewGeometry.BaseSize(new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size));
        var options=new List<GameObjectChoice>();
        if(CanAuthorGamePlayer(scene))
            options.Add(new(GameObjectRole.Player,T("FirstPlayerObjectName"),PrototypeShape.Circle,basis,T("GameObjectRolePlayer")));
        void Obstacle(GameObjectRole role,PrototypeObstaclePreset preset)=>options.Add(new(role,T("PrototypeObstacle"+preset),
            PrototypeShape.Square,PrototypeObstacleDimensions(preset),T("GameObjectRoleObstacle"),Obstacle:preset));
        Obstacle(GameObjectRole.Block,PrototypeObstaclePreset.Block);
        Obstacle(GameObjectRole.WallHorizontal,PrototypeObstaclePreset.Horizontal);
        Obstacle(GameObjectRole.WallVertical,PrototypeObstaclePreset.Vertical);
        options.Add(new(GameObjectRole.OneWayPlatform,T("GameObjectOneWay"),PrototypeShape.Square,
            PrototypeObstacleDimensions(PrototypeObstaclePreset.Horizontal),T("GameObjectOneWayHelp"),Obstacle:PrototypeObstaclePreset.Horizontal));
        options.Add(new(GameObjectRole.MovingPlatform,T("GameObjectMoving"),PrototypeShape.Square,
            PrototypeObstacleDimensions(PrototypeObstaclePreset.Horizontal),T("GameObjectMovingHelp"),Obstacle:PrototypeObstaclePreset.Horizontal));
        if(CanCreatePrototypeGoal(scene))
        {
            void Goal(GameObjectRole role,PrototypeGoalPreset preset)=>options.Add(new(role,T("PrototypeGoal"+preset),
                PrototypeGoalShape(preset),PrototypeGoalDimensions(preset),T(preset==PrototypeGoalPreset.Pickup?"GameObjectRolePickup":"GameObjectRoleFinish"),Goal:preset));
            Goal(GameObjectRole.Pickup,PrototypeGoalPreset.Pickup);
            Goal(GameObjectRole.Finish,PrototypeGoalPreset.Finish);
            void Zone(GameObjectRole role,PrototypeShape shape,Size dimensions)=>options.Add(
                new(role,T("GameObject"+role),shape,dimensions,T("GameObject"+role+"Help")));
            Zone(GameObjectRole.Damage,PrototypeShape.Square,new Size(64,64));
            Zone(GameObjectRole.Heal,PrototypeShape.Diamond,new Size(32,32));
            Zone(GameObjectRole.Checkpoint,PrototypeShape.Ring,new Size(64,64));
            Zone(GameObjectRole.Defeat,PrototypeShape.Square,new Size(64,64));
            Zone(GameObjectRole.Portal,PrototypeShape.Ring,new Size(64,64));
            options.Add(new(GameObjectRole.Npc,T("GameObjectNpc"),PrototypeShape.Circle,basis,T("GameObjectNpcHelp"),Gallery:PrototypeSpriteGalleryWindow.PlacementKind.Decoration));
        }
        void Gallery(GameObjectRole role,PrototypeShape shape,PrototypeSpriteGalleryWindow.PlacementKind kind,string description)=>
            options.Add(new(role,T("PrototypePlacement"+kind),shape,basis,T(description),Gallery:kind));
        Gallery(GameObjectRole.Decoration,PrototypeShape.Tree,PrototypeSpriteGalleryWindow.PlacementKind.Decoration,"PrototypePlacementHelpDecoration");
        Gallery(GameObjectRole.Dynamic,PrototypeShape.Crate,PrototypeSpriteGalleryWindow.PlacementKind.Dynamic,"PrototypePlacementHelpDynamic");
        // An event-only zone needs neither sprite bytes nor a physical collider.
        if(scene.Entities.Count(e=>SceneTriggerZone2D.Read(e).HasValue)<SceneTriggerZone2D.Limit)
            options.Add(new(GameObjectRole.IndependentZone,T("GameObjectIndependentZone"),PrototypeShape.Ring,new Size(64,64),T("GameObjectIndependentZoneHelp")));
        Gallery(GameObjectRole.Trigger,PrototypeShape.Ring,PrototypeSpriteGalleryWindow.PlacementKind.Trigger,"PrototypePlacementHelpTrigger");
        if(scene.Entities.Count(e=>SceneLighting2D.Read(e).HasValue)<SceneLighting2D.Limit)Gallery(GameObjectRole.Light,PrototypeShape.Lamp,PrototypeSpriteGalleryWindow.PlacementKind.Light,"PrototypePlacementHelpLight");
        if(scene.Entities.Count(e=>SceneParticleEmitter.Read(e).HasValue)<ParticleSimulation.EmitterLimit)Gallery(GameObjectRole.Particles,PrototypeShape.Star,PrototypeSpriteGalleryWindow.PlacementKind.Particles,"PrototypePlacementHelpParticles");

        var dialog=new Window{Name="GameObjectWizardWindow",Title=T("GameObjectWizardTitle"),Width=760,Height=700,MinWidth=520,MinHeight=450,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var picker=new ListBox{Name="GameObjectRolePicker",ItemsSource=options,SelectedItem=options.FirstOrDefault(c=>c.Role==preferred)??options[0]};
        var builtInArt=new GameObjectArt(null,T("GameObjectBuiltInArt"));
        var arts=new[]{builtInArt}.Concat(_allSpriteAssets.Select(a=>new GameObjectArt(a.AssetPath,a.AssetPath))).ToArray();
        var artSearch=new TextBox{Name="GameObjectArtSearch",PlaceholderText=T("GameObjectArtSearch"),MaxLength=150};
        var art=new ComboBox{Name="GameObjectArt",ItemsSource=arts,SelectedItem=builtInArt,HorizontalAlignment=HorizontalAlignment.Stretch};
        GameObjectArt? selectedArtDraft=builtInArt;
        var openArt=new Button{Name="GameObjectFile",Content=T("GameObjectSelectFile"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var importNote=new TextBlock{Name="GameObjectImportNote",TextWrapping=TextWrapping.Wrap,FontSize=12};
        GameObjectArt? stagedArt=null;
        bool pickingArt=false;
        var name=new TextBox{Name="GameObjectName",MaxLength=128};
        var x=new TextBox{Name="GameObjectX",Text=center.PositionX.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
        var y=new TextBox{Name="GameObjectY",Text=center.PositionY.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
        var width=new TextBox{Name="GameObjectWidth",MaxLength=16};
        var height=new TextBox{Name="GameObjectHeight",MaxLength=16};
        var speed=new TextBox{Name="GameObjectPlayerSpeed",Text=ScenePlayer.DefaultSpeed.ToString(CultureInfo.InvariantCulture),MaxLength=16};
        var movement=new ComboBox{Name="GameObjectMovementMode",ItemsSource=new[]{T("GameObjectTopDown"),T("GameObjectPlatformer")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var keys=new TextBox{Name="GameObjectMovementKeys",Text=SceneMovementKeys.Read(scene),MaxLength=16};
        var jump=new TextBox{Name="GameObjectJumpSpeed",Text="6",MaxLength=16};
        var cameraZoom=new TextBox{Name="GameObjectCameraZoom",Text="1",MaxLength=16};
        var deltaX=new TextBox{Name="GameObjectTravelX",Text="240",MaxLength=16};
        var deltaY=new TextBox{Name="GameObjectTravelY",Text="0",MaxLength=16};
        var seconds=new TextBox{Name="GameObjectTravelSeconds",Text="2",MaxLength=16};
        var amount=new TextBox{Name="GameObjectTriggerAmount",Text="25",MaxLength=3};
        var destination=new ComboBox{Name="GameObjectPortalDestination",HorizontalAlignment=HorizontalAlignment.Stretch,
            PlaceholderText=T("GameObjectPortalChoose")};
        var portalStatus=new TextBlock{Name="GameObjectPortalStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
        GamePortalTarget[]? destinations=null;
        bool loadingDestinations=false;
        bool dialogClosed=false;
        dialog.Closed+=(_,_)=>dialogClosed=true;
        string? portalFailure=null;
        var image=new Image{Name="GameObjectRolePreview",Stretch=Stretch.Fill,Width=64,Height=64};
        var zonePreview=new Border{Name="GameObjectZonePreview",BorderBrush=Brushes.MediumSpringGreen,BorderThickness=new Thickness(2),
            Background=Brush.Parse("#1945D9A5"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsVisible=false};
        Bitmap? bitmap=null;
        string? artDigest=null;
        GameObjectArt? loadedArt=null;
        var description=new TextBlock{Name="GameObjectRoleDescription",TextWrapping=TextWrapping.Wrap};
        var exact=new TextBlock{Name="GameObjectExactPreview",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFC070")};
        var guidance=new TextBlock{Text=T("GameObjectRoleRequirements"),TextWrapping=TextWrapping.Wrap,FontSize=12};
        var apply=new Button{Name="GameObjectCreate",Content=T("GameObjectCreate"),IsDefault=true};apply.Classes.Add("primary");
        var configure=new Button{Name="GameObjectCreateMechanic",Content=T("GameObjectCreateMechanic")};
        configure.Classes.Add("primary");
        var cancel=new Button{Name="GameObjectCancel",Content=T("Cancel"),IsCancel=true};
        static Control Field(string title,Control input)=>new StackPanel{Spacing=3,Children={new TextBlock{Text=title,FontSize=12},input}};
        static Control Pair(Control a,Control b)
        {
            var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=7,Children={a}};
            Grid.SetColumn(b,1);grid.Children.Add(b);return grid;
        }
        var jumpField=Field(T("GameObjectJumpSpeedLabel"),jump);
        var controlPreview=new TextBlock{Name="GameObjectControlsPreview",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var playerFields=new StackPanel{Spacing=5,Children={Field(T("GameObjectMovement"),movement),
            Pair(Field(T("PlayerSpeedLabel"),speed),Field(T("CameraZoomLabel"),cameraZoom)),
            Field(T("GameObjectKeysLabel"),keys),jumpField,controlPreview}};
        var platformFields=new StackPanel{Spacing=5,Children={Pair(Field(T("GameObjectTravelXLabel"),deltaX),Field(T("GameObjectTravelYLabel"),deltaY)),
            Field(T("GameObjectTravelSecondsLabel"),seconds),new TextBlock{Text=T("GameObjectRouteExplanation"),TextWrapping=TextWrapping.Wrap,FontSize=12}}};
        // Reuse the same authored encounter component as the inspector, not a second NPC implementation.
        TextBox NpcNumber(string id,string value)=>new(){Name=id,Text=value,MaxLength=16};
        var npcPatrol=NpcNumber("GameObjectNpcPatrol","60");var npcDistance=NpcNumber("GameObjectNpcDistance","120");
        var npcApproach=NpcNumber("GameObjectNpcApproach","100");var npcRadius=NpcNumber("GameObjectNpcRadius","180");
        var npcStop=NpcNumber("GameObjectNpcStop","24");
        var npcNavigation=new CheckBox{Name="GameObjectNpcNavigation",Content=new TextBlock{Text=T("DecorEncounterNavigation"),TextWrapping=TextWrapping.Wrap},IsChecked=true};
        ToolTip.SetTip(npcNavigation,T("DecorEncounterNavigationHint"));
        var npcFields=new StackPanel{Spacing=5,Children={Pair(Field(T("GameObjectNpcPatrol"),npcPatrol),Field(T("PresetPatrolDistance"),npcDistance)),
            Pair(Field(T("DecorEncounterApproach"),npcApproach),Field(T("GameObjectNpcRadius"),npcRadius)),Field(T("DecorEncounterStop"),npcStop),npcNavigation}};
        var preserveHealth=new CheckBox{Name="GameObjectCheckpointHealth",Content=new TextBlock{Text=T("CheckpointPreserveHealth"),TextWrapping=TextWrapping.Wrap}};
        ToolTip.SetTip(preserveHealth,T("CheckpointPreserveHealthHelp"));
        var amountField=Field(T("GameObjectTriggerAmountLabel"),amount);
        var portalFields=new StackPanel{Spacing=5,Children={Field(T("GameObjectPortalTarget"),destination),portalStatus}};
        Control? artField=null;
        // The owner is disabled while this modal is open. Check its exact snapshots, not the general non-modal command predicate.
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            !_switching&&!_saving&&!_confirming&&_runtimeService is null&&!_boundPreviewBusy;
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        string? draftError=null;
        GameObjectPlan? Reject(string reason){draftError=reason;return null;}
        string FieldError(string label)=>L("Проверьте поле: ","Check field: ")+label;
        static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        GameObjectPlan? Read()
        {
            draftError=null;
            if(dialogClosed||!Current()||pickingArt||picker.SelectedItem is not GameObjectChoice choice)return null;
            if(string.IsNullOrWhiteSpace(name.Text)||name.Text.Trim().Length>128)return Reject(FieldError(T("GameObjectName")));
            if(!Number(x,out var px)||!InspectorTransformRules.IsValid(InspectorTransformRules.Field.PositionX,px))return Reject(FieldError("X")+" (−10000…10000)");
            if(!Number(y,out var py)||!InspectorTransformRules.IsValid(InspectorTransformRules.Field.PositionY,py))return Reject(FieldError("Y")+" (−10000…10000)");
            if(!Number(width,out var w)||w<=0)return Reject(FieldError(T("GameObjectWidth")));
            if(!Number(height,out var h)||h<=0)return Reject(FieldError(T("GameObjectHeight")));
            if(choice.Role==GameObjectRole.IndependentZone)
            {
                var zone=new SceneTriggerZone2D(w,h);
                var identity=new ForgeTransform2D(px,py,0,1,1);
                if(!zone.IsValid)return Reject(FieldError(T("GameObjectWidth")+" / "+T("GameObjectHeight"))+" (0.1…20000)");
                if(!InspectorTransformRules.IsValid(identity))return null;
                if(scene.Entities.Count(e=>SceneTriggerZone2D.Read(e).HasValue)>=SceneTriggerZone2D.Limit)return Reject(T("TriggerZoneLimit"));
                return new(choice,name.Text.Trim(),identity,new Size(w,h),null,null,null,null,null,null);
            }
            if(art.SelectedItem is not GameObjectArt selectedArt)
                return Reject(selectedArtDraft is {Path:not null} hidden
                    ?L("Выбранный спрайт скрыт поиском: ","Selected sprite is hidden by the search: ")+hidden.Caption+
                        L(". Очистите поиск или явно выберите другой спрайт.",". Clear the search or explicitly choose another sprite.")
                    :L("Выберите изображение объекта.","Choose an object image."));
            if(selectedArt!=loadedArt||bitmap is null)return Reject(L("Изображение не удалось прочитать: ","Could not read the image: ")+selectedArt.Caption);
            var spriteBasis=SpritePreviewGeometry.BaseSize(bitmap.PixelSize);
            var pose=new ForgeTransform2D(px,py,0,w/spriteBasis.Width,h/spriteBasis.Height);
            if(!InspectorTransformRules.IsValid(InspectorTransformRules.Field.ScaleX,pose.ScaleX))return Reject(FieldError(T("GameObjectWidth"))+L(" (не более 10 размеров спрайта)"," (up to 10 times the sprite width)"));
            if(!InspectorTransformRules.IsValid(InspectorTransformRules.Field.ScaleY,pose.ScaleY))return Reject(FieldError(T("GameObjectHeight"))+L(" (не более 10 размеров спрайта)"," (up to 10 times the sprite height)"));
            if(!InspectorTransformRules.IsValid(pose))return null;
            GamePlayerSetup? playerSetup=null;GamePlatformSetup? platformSetup=null;GameTriggerSetup? triggerSetup=null;SceneDecorBehaviour? npcSetup=null;
            if(choice.Role==GameObjectRole.Player)
            {
                if(!CanAuthorGamePlayer(scene)||movement.SelectedIndex is not (0 or 1))return null;
                if(!Number(speed,out var value)||value is <1 or >10000)return Reject(FieldError(T("PlayerSpeedLabel"))+" (1…10000)");
                if(!Number(cameraZoom,out var zoom)||zoom is <.15 or >4)return Reject(FieldError(T("CameraZoomLabel"))+" (0.15…4)");
                if(!SceneMovementKeys.TryNormalize(keys.Text,out var bindings))return Reject(T("MovementKeysError"));
                double jumpSpeed=6;
                if(movement.SelectedIndex==1&&(!Number(jump,out jumpSpeed)||jumpSpeed is <.1 or >30))return Reject(FieldError(T("GameObjectJumpSpeedLabel"))+" (0.1…30)");
                playerSetup=new(movement.SelectedIndex==1,value,jumpSpeed,zoom,bindings);
                if(!playerSetup.IsValid)return null;
            }
            if(choice.Role==GameObjectRole.OneWayPlatform)platformSetup=new(true,0,0,2);
            if(choice.Role==GameObjectRole.MovingPlatform)
            {
                if(!Number(deltaX,out var dx))return Reject(FieldError(T("GameObjectTravelXLabel")));
                if(!Number(deltaY,out var dy))return Reject(FieldError(T("GameObjectTravelYLabel")));
                if(!Number(seconds,out var time)||time is <.1 or >600)return Reject(FieldError(T("GameObjectTravelSecondsLabel"))+" (0.1…600)");
                platformSetup=new(false,dx,dy,time);
            }
            if(choice.Role is GameObjectRole.Damage or GameObjectRole.Heal)
            {
                if(!int.TryParse(amount.Text,NumberStyles.None,CultureInfo.InvariantCulture,out var units)||units is <1 or >100)return Reject(FieldError(T("GameObjectTriggerAmountLabel"))+" (1…100)");
                triggerSetup=new(choice.Role==GameObjectRole.Damage?4:5,units,null);
            }
            if(choice.Role==GameObjectRole.Checkpoint)triggerSetup=new(6,25,null,preserveHealth.IsChecked==true);
            if(choice.Role==GameObjectRole.Defeat)triggerSetup=new(2,25,null);
            if(choice.Role==GameObjectRole.Portal)
            {
                if(loadingDestinations||destinations is null||destination.SelectedItem is not GamePortalTarget target||
                    !destinations.Contains(target)||target.Id==scene.SceneId)return Reject(T("GameObjectPortalChoose"));
                triggerSetup=new(7,25,target);
            }
            if(choice.Role==GameObjectRole.Npc)
            {
                if(!CanCreatePrototypeGoal(scene)||!Number(npcPatrol,out var patrol)||!Number(npcDistance,out var distance)||
                    !Number(npcApproach,out var approach)||!Number(npcRadius,out var radius)||!Number(npcStop,out var stop))return null;
                npcSetup=new SceneDecorBehaviour("encounter",patrol,distance,ApproachSpeed:approach,DetectionRadius:radius,StopDistance:stop,NavigateTiles:npcNavigation.IsChecked==true);
                if(!npcSetup.Value.IsValid)return null;
            }
            if(triggerSetup is not null&&(!triggerSetup.IsValid||!CanCreatePrototypeGoal(scene)))return null;
            if(platformSetup is {IsValid:false}||platformSetup is {OneWay:false} path&&
                !InspectorTransformRules.IsValid(pose with{PositionX=px+path.DeltaX,PositionY=py+path.DeltaY})||
                choice.Goal.HasValue&&!CanCreatePrototypeGoal(scene))return null;
            return new(choice,name.Text.Trim(),pose,new Size(w,h),playerSetup,platformSetup,triggerSetup,selectedArt.Path,artDigest,selectedArt.Import,Npc:npcSetup);
        }
        void Review()
        {
            if(dialogClosed)return;
            jumpField.IsVisible=movement.SelectedIndex==1;
            if(SceneMovementKeys.TryNormalize(keys.Text,out var bindings))
            {
                controlPreview.Text=movement.SelectedIndex==1?EditorLocalization.Format("GameControlsPlatform",bindings[1],bindings[3],bindings[2])+"\n"+T("JumpHint"):
                    EditorLocalization.Format("GameControlsMovement",bindings[0],bindings[1],bindings[2],bindings[3]);
            }
            else controlPreview.Text=T("MovementKeysError");
            portalStatus.Text=loadingDestinations?T("GameObjectPortalLoading"):
                portalFailure??(destination.SelectedItem is GamePortalTarget target
                    ?EditorLocalization.Format("GameObjectPortalReview",target.Id,
                        T(target.PlayerReady?(target.CameraReady?"GameObjectPortalReady":"GameObjectPortalNoCamera"):"GameObjectPortalNoPlayer"))
                    :T(destinations is {Length:0}?"GameObjectPortalNoScenes":"GameObjectPortalChoose"));
            var plan=Read();apply.IsEnabled=plan is not null;
            bool configureAvailable=picker.SelectedItem is GameObjectChoice{Role:GameObjectRole.Trigger or GameObjectRole.IndependentZone};
            configure.IsVisible=configureAvailable;configure.IsEnabled=configureAvailable&&plan is not null;
            configure.IsDefault=configureAvailable;apply.IsDefault=!configureAvailable;
            apply.Content=T(configureAvailable?"GameObjectCreateOnlyTrigger":"GameObjectCreate");
            if(configureAvailable)apply.Classes.Remove("primary");else if(!apply.Classes.Contains("primary"))apply.Classes.Add("primary");
            importNote.Text=pickingArt?T("SpriteImporting"):art.SelectedItem is GameObjectArt {Import:not null}
                ?T("GameObjectImportOnCreate"):string.Empty;
            importNote.IsVisible=!string.IsNullOrEmpty(importNote.Text);
            if(plan is null){exact.Text=draftError??T("GameObjectInvalid");return;}
            var scale=130/Math.Max(plan.World.Width,plan.World.Height);
            image.Width=plan.World.Width*scale;image.Height=plan.World.Height*scale;
            zonePreview.Width=image.Width;zonePreview.Height=image.Height;
            exact.Text=EditorLocalization.Format("GameObjectExact",plan.Pose.PositionX,plan.Pose.PositionY,plan.World.Width,plan.World.Height);
            if(plan.Trigger is {Action:4 or 5} zone)
                exact.Text+="\n"+EditorLocalization.Format("GameObjectTriggerExact",zone.Amount);
            if(plan.Trigger is {Action:6} checkpoint)exact.Text+="\n"+T(checkpoint.PreserveHealth?"CheckpointPreserveHealth":"CheckpointRestoreFullHealth");
            if(plan.Trigger?.Target is {} targetScene)
                exact.Text+="\n"+EditorLocalization.Format("GameObjectPortalExact",targetScene.Name,targetScene.File);
            if(plan.Platform is {OneWay:false} route)
                exact.Text+="\n"+EditorLocalization.Format("GameObjectRouteExact",plan.Pose.PositionX+route.DeltaX,plan.Pose.PositionY+route.DeltaY,route.Seconds);
        }
        async Task LoadDestinationsAsync()
        {
            if(dialogClosed||destinations is not null||loadingDestinations||!Current())return;
            loadingDestinations=true;portalFailure=null;Review();
            try
            {
                await ProjectService.VerifyProjectRevisionAsync(project);
                var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
                if(dialogClosed||!Current())return;
                destinations=catalog.Where(level=>level.SceneId!=scene.SceneId)
                    .Select(GamePortalTarget.From).OfType<GamePortalTarget>().ToArray();
                destination.ItemsSource=destinations;
                destination.SelectedIndex=-1; // Require an explicit selection; never route to the first level silently.
            }
            catch(Exception error)
            {
                Log(error.Message);
                portalFailure=EditorLocalization.Format("GameObjectPortalReadFailed",error.Message);
            }
            finally{loadingDestinations=false;if(!dialogClosed&&Current())Review();}
        }
        // Geometry/name belong to the chosen role. Switching roles previews different defaults without discarding earlier input.
        var roleDrafts=new Dictionary<GameObjectRole,(string Name,string Width,string Height,string Amount)>();
        GameObjectRole? previousRole=null;
        void Select()
        {
            if(dialogClosed||picker.SelectedItem is not GameObjectChoice c)return;
            if(previousRole is {} previous)roleDrafts[previous]=(name.Text??"",width.Text??"",height.Text??"",amount.Text??"");
            previousRole=c.Role;
            description.Text=c.Description;
            var defaults=(Name:c.Role is GameObjectRole.OneWayPlatform or GameObjectRole.MovingPlatform?c.Caption:
                c.Obstacle is {} obstacle?T("PrototypeObstacleName"+obstacle):c.Goal is {} goalName?T("PrototypeGoalName"+goalName):c.Caption,
                Width:c.Dimensions.Width.ToString("G",CultureInfo.InvariantCulture),Height:c.Dimensions.Height.ToString("G",CultureInfo.InvariantCulture),Amount:"25");
            var draft=roleDrafts.GetValueOrDefault(c.Role,defaults);
            name.Text=draft.Name;width.Text=draft.Width;height.Text=draft.Height;amount.Text=draft.Amount;
            playerFields.IsVisible=c.Role==GameObjectRole.Player;
            platformFields.IsVisible=c.Role==GameObjectRole.MovingPlatform;
            preserveHealth.IsVisible=c.Role==GameObjectRole.Checkpoint;
            npcFields.IsVisible=c.Role==GameObjectRole.Npc;
            amountField.IsVisible=c.Role is GameObjectRole.Damage or GameObjectRole.Heal;
            portalFields.IsVisible=c.Role==GameObjectRole.Portal;
            bool independent=c.Role==GameObjectRole.IndependentZone;
            if(artField is not null)artField.IsVisible=!independent;
            image.IsVisible=!independent;zonePreview.IsVisible=independent;
            LoadArt();
            if(c.Role==GameObjectRole.Portal)_=LoadDestinationsAsync();
        }
        void LoadArt()
        {
            if(dialogClosed)return;
            image.Source=null;bitmap?.Dispose();bitmap=null;loadedArt=null;artDigest=null;
            if(picker.SelectedItem is GameObjectChoice{Role:GameObjectRole.IndependentZone}){Review();return;}
            if(art.SelectedItem is not GameObjectArt choice||picker.SelectedItem is not GameObjectChoice role){Review();return;}
            try
            {
                if(choice.Import is {} reviewed)
                {
                    if(!Current()){Review();return;}
                    bitmap=reviewed.CreatePreview();
                    artDigest=reviewed.Digest;
                }
                else if(choice.Path is string path)
                {
                    if(!Current()||!IsUsableSpriteAsset(path)||ReadSpriteEncoded(path) is not {} encoded){Review();return;}
                    bitmap=SpriteImageValidation.DecodeBoundedBitmap(encoded);
                    if(bitmap is null){Review();return;}
                    artDigest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(encoded));
                }
                else
                {
                    using var png=PrototypeShapeAsset.Encode(role.Shape,role.Goal is {} goal?PrototypeGoalTint(goal):GameZoneTint(GameZoneAction(role.Role)));
                    using var bytes=new MemoryStream(png.ToArray());bitmap=new Bitmap(bytes);
                }
                loadedArt=choice;image.Source=bitmap;
            }
            catch(Exception error) {Log(error.Message);}
            Review();
        }
        picker.SelectionChanged+=(_,_)=>Select();
        bool filteringArt=false;
        art.SelectionChanged+=(_,_)=>{
            if(filteringArt)return;
            if(art.SelectedItem is GameObjectArt chosen)selectedArtDraft=chosen;
            LoadArt();
        };
        void FilterArt(GameObjectArt? selected=null)
        {
            if(dialogClosed)return;
            if(selected is not null)selectedArtDraft=selected;
            var filter=artSearch.Text?.Trim()??"";
            var visible=arts.Where(a=>a.Path is null||a.Caption.Contains(filter,StringComparison.OrdinalIgnoreCase)).ToList();
            if(stagedArt is not null)visible.Insert(1,stagedArt);
            filteringArt=true;
            try
            {
                art.ItemsSource=visible;
                art.SelectedItem=selectedArtDraft is not null&&visible.Contains(selectedArtDraft)?selectedArtDraft:null;
            }
            finally {filteringArt=false;}
            if(!Equals(loadedArt,art.SelectedItem))LoadArt();else Review();
        }
        artSearch.TextChanged+=(_,_)=>FilterArt();
        openArt.Click+=async (_,_)=>{
            if(dialogClosed||pickingArt||!Current())return;
            pickingArt=true;openArt.IsEnabled=false;Review();
            string? failure=null;
            try
            {
                var path=await PickGameObjectImageAsync(dialog);
                if(path is null||!dialog.IsVisible||!Current())return;
                var reviewed=await Task.Run(()=>SpriteLibraryImporter.PrepareReviewed(path));
                if(!dialog.IsVisible||!Current())return;
                stagedArt=new GameObjectArt(null,EditorLocalization.Format("GameObjectPendingFile",reviewed.Name),reviewed);
                FilterArt(stagedArt);
            }
            catch(Exception error)
            {
                if(dialog.IsVisible&&Current())
                {
                    Log(error.Message);
                    failure=EditorLocalization.Format("GameObjectFileFailed",error.Message);
                }
            }
            finally
            {
                pickingArt=false;
                if(dialog.IsVisible&&Current())
                {
                    openArt.IsEnabled=true;Review();
                    if(failure is not null){importNote.Text=failure;importNote.IsVisible=true;}
                }
            }
        };
        movement.SelectionChanged+=(_,_)=>Review();
        destination.SelectionChanged+=(_,_)=>Review();
        preserveHealth.IsCheckedChanged+=(_,_)=>Review();
        npcNavigation.IsCheckedChanged+=(_,_)=>Review();
        foreach(var field in new[]{name,x,y,width,height,speed,keys,jump,cameraZoom,deltaX,deltaY,seconds,amount,npcPatrol,npcDistance,npcApproach,npcRadius,npcStop})
            field.TextChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(Read() is {} plan)dialog.Close(plan);else Review();};
        configure.Click+=(_,_)=>{if(Read() is {Choice.Role:GameObjectRole.Trigger or GameObjectRole.IndependentZone} plan)dialog.Close(plan with{ConfigureMechanic=true});else Review();};
        cancel.Click+=(_,_)=>dialog.Close(null);
        var artRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={art}};
        Grid.SetColumn(openArt,1);artRow.Children.Add(openArt);
        artField=Field(T("GameObjectArt"),new StackPanel{Spacing=3,Children={artSearch,artRow,importNote}});
        var fields=new StackPanel{Spacing=8,Children={description,playerFields,platformFields,npcFields,amountField,preserveHealth,portalFields,new Border{Background=Brush.Parse("#151C25"),Height=130,
            Child=new Grid{Children={image,zonePreview}}},artField,Field(T("GameObjectName"),name),
            Pair(Field("X",x),Field("Y",y)),Pair(Field(T("GameObjectWidth"),width),Field(T("GameObjectHeight"),height)),guidance}};
        var root=new Grid{Margin=new Thickness(10),ColumnDefinitions=new("225,*"),RowDefinitions=new("*,Auto,Auto"),ColumnSpacing=8,RowSpacing=8};
        root.Children.Add(StudioDialog.Section(T("GameObjectRole"),picker));
        var editor=StudioDialog.Section(T("GameObjectSettings"),new ScrollViewer{Content=fields});Grid.SetColumn(editor,1);root.Children.Add(editor);
        // The current validation/result is visible beside Create even when the settings above are scrolled.
        var review=new ScrollViewer{MaxHeight=108,Content=exact};Grid.SetRow(review,1);Grid.SetColumnSpan(review,2);root.Children.Add(review);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply,configure}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,2);root.Children.Add(footer);dialog.Content=root;
        try
        {
            Select();
            var plan=await dialog.ShowDialog<GameObjectPlan?>(this);
            dialogClosed=true;
            if(plan is null||!Current()||!CanCreatePrototypeShape())return;
            var c=plan.Choice;
            if(plan.Trigger?.Target is {} reviewedTarget)
            {
                try
                {
                    await ProjectService.VerifyProjectRevisionAsync(project);
                    var currentCatalog=await _projectService.LoadSceneCatalogAsync(project,scene);
                    await ProjectService.VerifyProjectRevisionAsync(project);
                    if(!Current()||!CanCreatePrototypeShape()||
                        currentCatalog.SingleOrDefault(level=>level.SceneId==reviewedTarget.Id) is not {} latest||
                        GamePortalTarget.From(latest)!=reviewedTarget)
                    {SetStatus(T("GameObjectPortalStale"),warning:true);return;}
                }
                catch(Exception error){ReportError(T("GameObjectPortalStale"),error);return;}
            }
            if(c.Role==GameObjectRole.IndependentZone)
            {
                if(CreateIndependentGameZone(project,scene,plan) && plan.ConfigureMechanic)await ShowMechanicsAsync();
                return;
            }
            var asset=plan.Asset;
            if(plan.Import is {} reviewed)
            {
                try
                {
                    // The user approved both the exact image and scene placement. Never reopen an external original.
                    asset=SpriteLibraryImporter.PublishReviewed(Path.GetDirectoryName(project.ProjectFilePath)!,reviewed).AssetPath;
                    if(asset is null)throw new InvalidDataException(T("SpriteImportFailed"));
                }
                catch(Exception error){ReportError(T("SpriteImportFailed"),error);return;}
            }
            CreatePrototypeShape(c.Shape,project,scene,plan.Pose,firstPlayer:c.Role==GameObjectRole.Player,obstacle:c.Obstacle,goal:c.Goal,
                galleryKind:c.Gallery,authoringPlayer:c.Role==GameObjectRole.Player,nameOverride:plan.Name,worldOverride:plan.World,
                existingAsset:asset,existingDigest:plan.Digest,playerSetup:plan.Player,platformSetup:plan.Platform,triggerSetup:plan.Trigger,npcSetup:plan.Npc);
            // Only a successful creation and the explicitly requested next step can open a mechanics editor.
            if(plan.ConfigureMechanic&&ReferenceEquals(project,_currentProject)&&_currentScene is {} created&&
                !ReferenceEquals(scene,created)&&created.Entities.Length==scene.Entities.Length+1&&_selectedEntityId is Guid id&&
                scene.Entities.All(e=>e.Id!=id)&&created.Entities.Any(e=>e.Id==id&&SceneBox2D.Read(e) is {IsTrigger:true,TriggerAction:0}))
                await ShowMechanicsAsync();
        }
        finally{dialogClosed=true;image.Source=null;bitmap?.Dispose();bitmap=null;loadedArt=null;artDigest=null;}
    }
}
