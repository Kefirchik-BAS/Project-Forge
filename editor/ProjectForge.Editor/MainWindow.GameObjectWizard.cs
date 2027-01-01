using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Globalization;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    internal enum GameObjectRole { Player, Block, WallHorizontal, WallVertical, Pickup, Finish, Decoration, Dynamic, Trigger, Light, Particles }
    private sealed record GameObjectChoice(GameObjectRole Role,string Caption,PrototypeShape Shape,Size Dimensions,
        string Description,PrototypeObstaclePreset? Obstacle=null,PrototypeGoalPreset? Goal=null,
        PrototypeSpriteGalleryWindow.PlacementKind? Gallery=null)
    {
        public override string ToString()=>Caption;
    }
    private sealed record GameObjectArt(string? Path,string Caption) { public override string ToString()=>Caption; }
    private sealed record GameObjectPlan(GameObjectChoice Choice,string Name,ForgeTransform2D Pose,Size World,double? Speed,string? Asset,string? Digest);

    /// <summary>A player can be authored after the scene has objects or tiles, without replacing an authored player or camera.</summary>
    internal static bool CanAuthorGamePlayer(ForgeSceneManifest scene)=>
        ScenePrimitives3D.Read(scene).Length==0&&!ScenePlayer.HasAuthoredSettings(scene)&&!SceneCamera.HasAuthoredSettings(scene);

    /// <summary>The command palette opens the same authoring dialog as the level workflow.</summary>
    private async void OnGameObjectWizardClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is {} project&&_currentScene is {} scene)await ShowGameObjectWizardAsync(project,scene);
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

        var dialog=new Window{Name="GameObjectWizardWindow",Title=T("GameObjectWizardTitle"),Width=720,Height=590,MinWidth=520,MinHeight=450,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var picker=new ListBox{Name="GameObjectRolePicker",ItemsSource=options,SelectedItem=options.FirstOrDefault(c=>c.Role==preferred)??options[0]};
        var builtInArt=new GameObjectArt(null,T("GameObjectBuiltInArt"));
        var arts=new[]{builtInArt}.Concat(_allSpriteAssets.Select(a=>new GameObjectArt(a.AssetPath,a.AssetPath))).ToArray();
        var artSearch=new TextBox{Name="GameObjectArtSearch",PlaceholderText=T("GameObjectArtSearch"),MaxLength=150};
        var art=new ComboBox{Name="GameObjectArt",ItemsSource=arts,SelectedItem=builtInArt,HorizontalAlignment=HorizontalAlignment.Stretch};
        var name=new TextBox{Name="GameObjectName",MaxLength=128};
        var x=new TextBox{Name="GameObjectX",Text=center.PositionX.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
        var y=new TextBox{Name="GameObjectY",Text=center.PositionY.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
        var width=new TextBox{Name="GameObjectWidth",MaxLength=16};
        var height=new TextBox{Name="GameObjectHeight",MaxLength=16};
        var speed=new TextBox{Name="GameObjectPlayerSpeed",Text=ScenePlayer.DefaultSpeed.ToString(CultureInfo.InvariantCulture),MaxLength=16};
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
        var speedField=Field(T("PlayerSpeedLabel"),speed);
        // The owner is disabled while this modal is open. Check its exact snapshots, not the general non-modal command predicate.
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            !_switching&&!_saving&&!_confirming&&_runtimeService is null&&!_boundPreviewBusy;
        static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        GameObjectPlan? Read()
        {
            if(!Current()||picker.SelectedItem is not GameObjectChoice choice||string.IsNullOrWhiteSpace(name.Text)||
                name.Text.Trim().Length>128||!Number(x,out var px)||!Number(y,out var py)||!Number(width,out var w)||!Number(height,out var h)||
                w<=0||h<=0)return null;
            if(art.SelectedItem is not GameObjectArt selectedArt||selectedArt!=loadedArt||bitmap is null)return null;
            var spriteBasis=SpritePreviewGeometry.BaseSize(bitmap.PixelSize);
            var pose=new ForgeTransform2D(px,py,0,w/spriteBasis.Width,h/spriteBasis.Height);
            if(!InspectorTransformRules.IsValid(pose))return null;
            double? playerSpeed=null;
            if(choice.Role==GameObjectRole.Player)
            {
                if(!CanAuthorGamePlayer(scene)||!Number(speed,out var value)||value is <1 or >10000)return null;
                playerSpeed=value;
            }
            if(choice.Goal.HasValue&&!CanCreatePrototypeGoal(scene))return null;
            return new(choice,name.Text.Trim(),pose,new Size(w,h),playerSpeed,selectedArt.Path,artDigest);
        }
        void Review()
        {
            var plan=Read();apply.IsEnabled=plan is not null;
            if(plan is null){exact.Text=T("GameObjectInvalid");return;}
            var scale=130/Math.Max(plan.World.Width,plan.World.Height);
            image.Width=plan.World.Width*scale;image.Height=plan.World.Height*scale;
            exact.Text=EditorLocalization.Format("GameObjectExact",plan.Pose.PositionX,plan.Pose.PositionY,plan.World.Width,plan.World.Height);
        }
        void Select()
        {
            if(picker.SelectedItem is not GameObjectChoice c)return;
            description.Text=c.Description;
            name.Text=c.Obstacle is {} obstacle?T("PrototypeObstacleName"+obstacle):c.Goal is {} goalName?T("PrototypeGoalName"+goalName):c.Caption;
            width.Text=c.Dimensions.Width.ToString("G",CultureInfo.InvariantCulture);
            height.Text=c.Dimensions.Height.ToString("G",CultureInfo.InvariantCulture);
            speedField.IsVisible=c.Role==GameObjectRole.Player;
            LoadArt();
        }
        void LoadArt()
        {
            image.Source=null;bitmap?.Dispose();bitmap=null;loadedArt=null;artDigest=null;
            if(art.SelectedItem is not GameObjectArt choice||picker.SelectedItem is not GameObjectChoice role){Review();return;}
            try
            {
                if(choice.Path is string path)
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
        artSearch.TextChanged+=(_,_)=>
        {
            var previous=art.SelectedItem as GameObjectArt;
            var filter=artSearch.Text?.Trim()??"";
            var visible=arts.Where(a=>a.Path is null||a.Caption.Contains(filter,StringComparison.OrdinalIgnoreCase)).ToArray();
            filteringArt=true;
            try {art.ItemsSource=visible;art.SelectedItem=previous is not null&&visible.Contains(previous)?previous:builtInArt;}
            finally {filteringArt=false;}
            if(!Equals(loadedArt,art.SelectedItem))LoadArt();
        };
        foreach(var field in new[]{name,x,y,width,height,speed})
            field.TextChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(Read() is {} plan)dialog.Close(plan);else Review();};
        cancel.Click+=(_,_)=>dialog.Close(null);
        var fields=new StackPanel{Spacing=8,Children={description,new Border{Background=Brush.Parse("#151C25"),Height=150,
            Child=new Grid{Children={image}}},Field(T("GameObjectArt"),new StackPanel{Spacing=3,Children={artSearch,art}}),Field(T("GameObjectName"),name),
            Pair(Field("X",x),Field("Y",y)),Pair(Field(T("GameObjectWidth"),width),Field(T("GameObjectHeight"),height)),
            speedField,exact,guidance}};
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
            CreatePrototypeShape(c.Shape,project,scene,plan.Pose,firstPlayer:c.Role==GameObjectRole.Player,obstacle:c.Obstacle,goal:c.Goal,
                galleryKind:c.Gallery,authoringPlayer:c.Role==GameObjectRole.Player,nameOverride:plan.Name,worldOverride:plan.World,playerSpeed:plan.Speed,
                existingAsset:plan.Asset,existingDigest:plan.Digest);
        }
        finally{image.Source=null;bitmap?.Dispose();}
    }
}
