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
    internal enum GameObjectRole { Player, Block, WallHorizontal, WallVertical, OneWayPlatform, MovingPlatform, Pickup, Finish, Decoration, Dynamic, Trigger, Light, Particles }
    private sealed record GameObjectChoice(GameObjectRole Role,string Caption,PrototypeShape Shape,Size Dimensions,
        string Description,PrototypeObstaclePreset? Obstacle=null,PrototypeGoalPreset? Goal=null,
        PrototypeSpriteGalleryWindow.PlacementKind? Gallery=null)
    {
        public override string ToString()=>Caption;
    }
    private sealed record GameObjectArt(string? Path,string Caption,SpriteLibraryImporter.ReviewedSprite? Import=null) { public override string ToString()=>Caption; }
    private sealed record GameObjectPlan(GameObjectChoice Choice,string Name,ForgeTransform2D Pose,Size World,GamePlayerSetup? Player,
        GamePlatformSetup? Platform,string? Asset,string? Digest,SpriteLibraryImporter.ReviewedSprite? Import);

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
        }
        void Gallery(GameObjectRole role,PrototypeShape shape,PrototypeSpriteGalleryWindow.PlacementKind kind,string description)=>
            options.Add(new(role,T("PrototypePlacement"+kind),shape,basis,T(description),Gallery:kind));
        Gallery(GameObjectRole.Decoration,PrototypeShape.Tree,PrototypeSpriteGalleryWindow.PlacementKind.Decoration,"PrototypePlacementHelpDecoration");
        Gallery(GameObjectRole.Dynamic,PrototypeShape.Crate,PrototypeSpriteGalleryWindow.PlacementKind.Dynamic,"PrototypePlacementHelpDynamic");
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
        var image=new Image{Name="GameObjectRolePreview",Stretch=Stretch.Fill,Width=64,Height=64};
        Bitmap? bitmap=null;
        string? artDigest=null;
        GameObjectArt? loadedArt=null;
        var description=new TextBlock{Name="GameObjectRoleDescription",TextWrapping=TextWrapping.Wrap};
        var exact=new TextBlock{Name="GameObjectExactPreview",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFC070")};
        var guidance=new TextBlock{Text=T("GameObjectRoleRequirements"),TextWrapping=TextWrapping.Wrap,FontSize=12};
        var apply=new Button{Name="GameObjectCreate",Content=T("GameObjectCreate"),IsDefault=true};apply.Classes.Add("primary");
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
        // The owner is disabled while this modal is open. Check its exact snapshots, not the general non-modal command predicate.
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            !_switching&&!_saving&&!_confirming&&_runtimeService is null&&!_boundPreviewBusy;
        static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        GameObjectPlan? Read()
        {
            if(!Current()||pickingArt||picker.SelectedItem is not GameObjectChoice choice||string.IsNullOrWhiteSpace(name.Text)||
                name.Text.Trim().Length>128||!Number(x,out var px)||!Number(y,out var py)||!Number(width,out var w)||!Number(height,out var h)||
                w<=0||h<=0)return null;
            if(art.SelectedItem is not GameObjectArt selectedArt||selectedArt!=loadedArt||bitmap is null)return null;
            var spriteBasis=SpritePreviewGeometry.BaseSize(bitmap.PixelSize);
            var pose=new ForgeTransform2D(px,py,0,w/spriteBasis.Width,h/spriteBasis.Height);
            if(!InspectorTransformRules.IsValid(pose))return null;
            GamePlayerSetup? playerSetup=null;GamePlatformSetup? platformSetup=null;
            if(choice.Role==GameObjectRole.Player)
            {
                if(!CanAuthorGamePlayer(scene)||movement.SelectedIndex is not (0 or 1)||!Number(speed,out var value)||
                    !Number(cameraZoom,out var zoom)||!SceneMovementKeys.TryNormalize(keys.Text,out var bindings))return null;
                double jumpSpeed=6;
                if(movement.SelectedIndex==1&&!Number(jump,out jumpSpeed))return null;
                playerSetup=new(movement.SelectedIndex==1,value,jumpSpeed,zoom,bindings);
                if(!playerSetup.IsValid)return null;
            }
            if(choice.Role==GameObjectRole.OneWayPlatform)platformSetup=new(true,0,0,2);
            if(choice.Role==GameObjectRole.MovingPlatform)
            {
                if(!Number(deltaX,out var dx)||!Number(deltaY,out var dy)||!Number(seconds,out var time))return null;
                platformSetup=new(false,dx,dy,time);
            }
            if(platformSetup is {IsValid:false}||platformSetup is {OneWay:false} path&&
                !InspectorTransformRules.IsValid(pose with{PositionX=px+path.DeltaX,PositionY=py+path.DeltaY})||
                choice.Goal.HasValue&&!CanCreatePrototypeGoal(scene))return null;
            return new(choice,name.Text.Trim(),pose,new Size(w,h),playerSetup,platformSetup,selectedArt.Path,artDigest,selectedArt.Import);
        }
        void Review()
        {
            jumpField.IsVisible=movement.SelectedIndex==1;
            if(SceneMovementKeys.TryNormalize(keys.Text,out var bindings))
            {
                controlPreview.Text=movement.SelectedIndex==1?EditorLocalization.Format("GameControlsPlatform",bindings[1],bindings[3],bindings[2])+"\n"+T("JumpHint"):
                    EditorLocalization.Format("GameControlsMovement",bindings[0],bindings[1],bindings[2],bindings[3]);
            }
            else controlPreview.Text=T("MovementKeysError");
            var plan=Read();apply.IsEnabled=plan is not null;
            importNote.Text=pickingArt?T("SpriteImporting"):art.SelectedItem is GameObjectArt {Import:not null}
                ?T("GameObjectImportOnCreate"):string.Empty;
            importNote.IsVisible=!string.IsNullOrEmpty(importNote.Text);
            if(plan is null){exact.Text=T("GameObjectInvalid");return;}
            var scale=130/Math.Max(plan.World.Width,plan.World.Height);
            image.Width=plan.World.Width*scale;image.Height=plan.World.Height*scale;
            exact.Text=EditorLocalization.Format("GameObjectExact",plan.Pose.PositionX,plan.Pose.PositionY,plan.World.Width,plan.World.Height);
            if(plan.Platform is {OneWay:false} route)
                exact.Text+="\n"+EditorLocalization.Format("GameObjectRouteExact",plan.Pose.PositionX+route.DeltaX,plan.Pose.PositionY+route.DeltaY,route.Seconds);
        }
        void Select()
        {
            if(picker.SelectedItem is not GameObjectChoice c)return;
            description.Text=c.Description;
            name.Text=c.Role is GameObjectRole.OneWayPlatform or GameObjectRole.MovingPlatform?c.Caption:
                c.Obstacle is {} obstacle?T("PrototypeObstacleName"+obstacle):c.Goal is {} goalName?T("PrototypeGoalName"+goalName):c.Caption;
            width.Text=c.Dimensions.Width.ToString("G",CultureInfo.InvariantCulture);
            height.Text=c.Dimensions.Height.ToString("G",CultureInfo.InvariantCulture);
            playerFields.IsVisible=c.Role==GameObjectRole.Player;
            platformFields.IsVisible=c.Role==GameObjectRole.MovingPlatform;
            LoadArt();
        }
        void LoadArt()
        {
            image.Source=null;bitmap?.Dispose();bitmap=null;loadedArt=null;artDigest=null;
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
                    using var png=PrototypeShapeAsset.Encode(role.Shape,role.Goal is {} goal?PrototypeGoalTint(goal):0xFFFFFF);
                    using var bytes=new MemoryStream(png.ToArray());bitmap=new Bitmap(bytes);
                }
                loadedArt=choice;image.Source=bitmap;
            }
            catch(Exception error) {Log(error.Message);}
            Review();
        }
        picker.SelectionChanged+=(_,_)=>Select();
        bool filteringArt=false;
        art.SelectionChanged+=(_,_)=>{if(!filteringArt)LoadArt();};
        void FilterArt(GameObjectArt? selected=null)
        {
            var previous=selected??art.SelectedItem as GameObjectArt;
            var filter=artSearch.Text?.Trim()??"";
            var visible=arts.Where(a=>a.Path is null||a.Caption.Contains(filter,StringComparison.OrdinalIgnoreCase)).ToList();
            if(stagedArt is not null)visible.Insert(1,stagedArt);
            filteringArt=true;
            try {art.ItemsSource=visible;art.SelectedItem=previous is not null&&visible.Contains(previous)?previous:builtInArt;}
            finally {filteringArt=false;}
            if(!Equals(loadedArt,art.SelectedItem))LoadArt();
        }
        artSearch.TextChanged+=(_,_)=>FilterArt();
        openArt.Click+=async (_,_)=>{
            if(pickingArt||!Current())return;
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
        foreach(var field in new[]{name,x,y,width,height,speed,keys,jump,cameraZoom,deltaX,deltaY,seconds})
            field.TextChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(Read() is {} plan)dialog.Close(plan);else Review();};
        cancel.Click+=(_,_)=>dialog.Close(null);
        var artRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={art}};
        Grid.SetColumn(openArt,1);artRow.Children.Add(openArt);
        var fields=new StackPanel{Spacing=8,Children={description,playerFields,platformFields,new Border{Background=Brush.Parse("#151C25"),Height=130,
            Child=new Grid{Children={image}}},Field(T("GameObjectArt"),new StackPanel{Spacing=3,Children={artSearch,artRow,importNote}}),Field(T("GameObjectName"),name),
            Pair(Field("X",x),Field("Y",y)),Pair(Field(T("GameObjectWidth"),width),Field(T("GameObjectHeight"),height)),
            exact,guidance}};
        var root=new Grid{Margin=new Thickness(10),ColumnDefinitions=new("225,*"),RowDefinitions=new("*,Auto"),ColumnSpacing=8,RowSpacing=8};
        root.Children.Add(StudioDialog.Section(T("GameObjectRole"),picker));
        var editor=StudioDialog.Section(T("GameObjectSettings"),new ScrollViewer{Content=fields});Grid.SetColumn(editor,1);root.Children.Add(editor);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,1);Grid.SetColumnSpan(footer,2);root.Children.Add(footer);dialog.Content=root;
        try
        {
            Select();
            var plan=await dialog.ShowDialog<GameObjectPlan?>(this);
            if(plan is null||!Current()||!CanCreatePrototypeShape())return;
            var c=plan.Choice;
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
                existingAsset:asset,existingDigest:plan.Digest,playerSetup:plan.Player,platformSetup:plan.Platform);
        }
        finally{image.Source=null;bitmap?.Dispose();}
    }
}
