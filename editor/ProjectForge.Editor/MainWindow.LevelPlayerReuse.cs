using System.Globalization;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    // Only entity-local, ordinary authored components. No graph/C# bindings, linked prefab ownership,
    // parents, children, joints, external object references or scene-local IDs are transferred.
    private static bool LevelPlayerComponent(string type)=>(type is "forge.transform2d" or "forge.sprite2d")||
        type==SceneBox2D.TypeId||type==SceneSpriteRegion.TypeId||type==SceneSpriteAnimation.TypeId||type==SceneSpritePresentation.TypeId;

    private sealed record LevelPlayerSource(ForgeSceneManifest Scene,ForgeSceneEntity Entity,ScenePlayer Player,SceneCamera Camera,
        SceneBox2D Body,string Keys,string PreviewPath,TileSourceRect? PreviewRegion,int ClipCount,int Skipped)
    {
        public override string ToString()=>PortalRepairWindow.Destination.Safe(Scene.Name)+" ("+
            Path.GetFileName(Scene.SceneFilePath)+") · "+PortalRepairWindow.Destination.Safe(Entity.Name);
    }
    private sealed record LevelPlayerPlan(LevelPlayerSource Source,string Name,ForgeTransform2D Pose,bool CopyBounds,string PreviewDigest);

    /// <summary>Offer only complete independent 2D actors with an explicit controllable body and follow camera.</summary>
    private static LevelPlayerSource? ReadLevelPlayerSource(ForgeSceneManifest scene)
    {
        if(scene.SourceRevision is null||ScenePrimitives3D.Read(scene).Length!=0||!CanCreatePrototypeGoal(scene))return null;
        var player=ScenePlayer.Read(scene);var camera=SceneCamera.Read(scene);
        if(camera.Target!=player.Id||player.Id is not Guid id||
            scene.Entities.SingleOrDefault(e=>e.Id==id) is not {} entity||entity.ParentId.HasValue||
            scene.Entities.Any(e=>e.ParentId==id)||SceneBox2D.Read(entity) is not {} body)return null;
        var pose=ForgeSceneTransform2D.Read(entity);
        if(!InspectorTransformRules.IsValid(pose)||!camera.Profile.Valid)return null;
        var sprite=ForgeSceneSprite2D.ReadAssetPath(entity);
        if(!ForgeSceneSprite2D.IsValidAssetPath(sprite))return null;
        var library=SceneAnimationLibrary.Read(entity);
        var path=library?.Default.Clip.Initial??sprite!;
        return new(scene,entity,player,camera,body,SceneMovementKeys.Read(scene),path,SceneSpriteRegion.Displayed(entity),
            library?.Clips.Length??0,entity.Components.Count(c=>!LevelPlayerComponent(c.TypeId)));
    }

    /// <summary>Copy the reviewed reusable components and controls as one independent authoring edit, at a new spawn position.</summary>
    private async Task ReuseLevelPlayerAsync(ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        if(!CanCreatePrototypeShape()||!CanAuthorGamePlayer(scene)||!ReferenceEquals(project,_currentProject)||
            !ReferenceEquals(scene,_currentScene)||PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} center)return;
        string T(string key)=>EditorLocalization.Get(key);
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&CanAuthorGamePlayer(scene)&&
            !_switching&&!_saving&&!_confirming&&_runtimeService is null&&!_boundPreviewBusy;
        try
        {
            await ProjectService.VerifyProjectRevisionAsync(project);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            if(!Current()||!CanCreatePrototypeShape())return;
            var sources=catalog.Where(level=>level.SceneId!=scene.SceneId).Select(ReadLevelPlayerSource).OfType<LevelPlayerSource>().ToArray();
            if(sources.Length==0){SetStatus(T("LevelPlayerNoSources"),warning:true);return;}
            var dialog=new Window{Name="LevelPlayerReuseWindow",Title=T("LevelPlayerReuse"),Width=830,Height=590,MinWidth=650,MinHeight=420,
                WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var search=new TextBox{Name="LevelPlayerSearch",PlaceholderText=T("SceneMapSearch"),MaxLength=150};
            var list=new ListBox{Name="LevelPlayerSources"};
            var details=new TextBlock{Name="LevelPlayerDetails",TextWrapping=TextWrapping.Wrap};
            var name=new TextBox{Name="LevelPlayerName",MaxLength=128};
            var x=new TextBox{Name="LevelPlayerX",Text=center.PositionX.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
            var y=new TextBox{Name="LevelPlayerY",Text=center.PositionY.ToString("G",CultureInfo.InvariantCulture),MaxLength=16};
            var bounds=new CheckBox{Name="LevelPlayerBounds",Content=T("LevelPlayerBounds"),IsChecked=false};
            var image=new Image{Name="LevelPlayerPreview",Stretch=Stretch.Uniform,Height=112};
            var status=new TextBlock{Name="LevelPlayerStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFC070")};
            var apply=new Button{Name="LevelPlayerApply",Content=T("LevelPlayerApply"),IsEnabled=false,IsDefault=true};apply.Classes.Add("primary");
            var cancel=new Button{Name="LevelPlayerCancel",Content=T("Cancel"),IsCancel=true};
            Bitmap? bitmap=null;LevelPlayerSource? previewed=null;string? digest=null;
            bool changing=false,dialogClosed=false;
            dialog.Closed+=(_,_)=>dialogClosed=true;
            static Control Field(string title,Control input)=>new StackPanel{Spacing=3,Children={new TextBlock{Text=title,FontSize=12},input}};
            var coords=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6,Children={Field("X",x)}};
            var yField=Field("Y",y);Grid.SetColumn(yField,1);coords.Children.Add(yField);
            var right=new StackPanel{Spacing=8,Children={details,new Border{Background=Brush.Parse("#151C25"),Height=120,Child=image},
                Field(T("GameObjectName"),name),Field(T("LevelPlayerSpawn"),coords),bounds,status}};
            var count=new TextBlock{Opacity=.8};
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
            dialog.Content=StudioAssetCatalog.Build(dialog,T("LevelPlayerReuse"),new TextBlock{Text=T("LevelPlayerHelp"),TextWrapping=TextWrapping.Wrap},
                search,search,list,count,new TextBlock{Text=T("LevelPlayerReview"),FontWeight=FontWeight.SemiBold},right,footer,"LevelPlayer");
            static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
            LevelPlayerPlan? Read()
            {
                if(dialogClosed||!Current()||list.SelectedItem is not LevelPlayerSource source||!ReferenceEquals(source,previewed)||digest is null||
                    string.IsNullOrWhiteSpace(name.Text)||name.Text.Trim().Length>128||!Number(x,out var px)||!Number(y,out var py))return null;
                var pose=ForgeSceneTransform2D.Read(source.Entity) with{PositionX=px,PositionY=py};
                if(!InspectorTransformRules.IsValid(pose))return null;
                return new(source,name.Text.Trim(),pose,bounds.IsChecked==true&&source.Camera.Profile.Limited,digest);
            }
            void Review()
            {
                if(dialogClosed||changing)return;
                var plan=Read();apply.IsEnabled=plan is not null;
                status.Text=plan is null?T("LevelPlayerInvalid"):EditorLocalization.Format("LevelPlayerExact",plan.Pose.PositionX,plan.Pose.PositionY);
            }
            void Select()
            {
                if(dialogClosed||changing)return;
                if(previewed is not null&&ReferenceEquals(previewed,list.SelectedItem)&&bitmap is not null&&digest is not null){Review();return;}
                image.Source=null;bitmap?.Dispose();bitmap=null;previewed=null;digest=null;
                if(list.SelectedItem is not LevelPlayerSource row){details.Text=T("LevelPlayerChoose");Review();return;}
                changing=true;
                try
                {
                    name.Text=row.Entity.Name.Length>128?row.Entity.Name[..128]:row.Entity.Name;
                    bounds.IsChecked=false;bounds.IsEnabled=row.Camera.Profile.Limited;
                    details.Text=EditorLocalization.Format("LevelPlayerDetails",row.Entity.Name,row.Scene.SceneId,
                        T(row.Body.Platformer?"GameObjectPlatformer":"GameObjectTopDown"),row.Player.Speed,row.Body.JumpSpeed,row.Keys,
                        row.Camera.Zoom,row.ClipCount,row.Skipped);
                    if(row.Entity.PrefabInstance is not null)details.Text+="\n"+T("LevelPlayerDetached");
                    if(!IsUsableSpriteAsset(row.PreviewPath)||ReadSpriteEncoded(row.PreviewPath) is not {} bytes)return;
                    bitmap=SpriteImageValidation.DecodeBoundedBitmap(bytes);
                    if(bitmap is null||SceneSpriteRegion.Pixels(bitmap,row.PreviewRegion) is null)return;
                    digest=Convert.ToHexString(SHA256.HashData(bytes));previewed=row;
                    image.Source=SceneSpriteRegion.Image(bitmap,row.PreviewRegion);
                }
                catch(Exception error){Log(error.Message);}
                finally{changing=false;Review();}
            }
            void Filter()
            {
                if(dialogClosed)return;
                var old=list.SelectedItem as LevelPlayerSource;string term=search.Text?.Trim()??"";
                var shown=sources.Where(row=>row.ToString().Contains(term,StringComparison.OrdinalIgnoreCase)||
                    row.Scene.SceneId.ToString("D").Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
                changing=true;list.ItemsSource=shown;list.SelectedItem=old is not null&&shown.Contains(old)?old:null;changing=false;
                count.Text=EditorLocalization.Format("LevelPlayerCount",shown.Length,sources.Length);Select();
            }
            list.SelectionChanged+=(_,_)=>Select();search.TextChanged+=(_,_)=>Filter();
            foreach(var field in new[]{name,x,y})field.TextChanged+=(_,_)=>Review();
            bounds.IsCheckedChanged+=(_,_)=>Review();
            apply.Click+=(_,_)=>{if(Read() is {} plan)dialog.Close(plan);else Review();};
            cancel.Click+=(_,_)=>dialog.Close(null);
            LevelPlayerPlan? chosen;
            try{Filter();chosen=await dialog.ShowDialog<LevelPlayerPlan?>(this);}
            finally{dialogClosed=true;image.Source=null;bitmap?.Dispose();bitmap=null;previewed=null;digest=null;}
            if(chosen is null||!Current()||!CanCreatePrototypeShape())return;
            await ProjectService.VerifyProjectRevisionAsync(project);
            catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            var freshScene=catalog.SingleOrDefault(level=>level.SceneId==chosen.Source.Scene.SceneId);
            var fresh=freshScene is null?null:ReadLevelPlayerSource(freshScene);
            if(!Current()||!CanCreatePrototypeShape()||fresh is null||fresh.Scene.SourceRevision!=chosen.Source.Scene.SourceRevision||
                fresh.Scene.SceneFilePath!=chosen.Source.Scene.SceneFilePath||fresh.Entity.Id!=chosen.Source.Entity.Id||
                fresh.PreviewPath!=chosen.Source.PreviewPath||ReadSpriteEncoded(fresh.PreviewPath) is not {} imageBytes||
                Convert.ToHexString(SHA256.HashData(imageBytes))!=chosen.PreviewDigest)
            {SetStatus(T("LevelPlayerStale"),warning:true);return;}
            // The new object is detached even if the source was a prefab; component data dictionaries are independent.
            var entity=new ForgeSceneEntity{Id=Guid.NewGuid(),Name=chosen.Name,Enabled=true,
                Components=fresh.Entity.Components.Where(c=>LevelPlayerComponent(c.TypeId)).Select(c=>c with
                    {Data=new Dictionary<string,object?>(c.Data)}).ToArray()};
            entity=ForgeSceneTransform2D.Write(entity,chosen.Pose);
            var animations=SceneAnimationLibrary.Read(entity);
            var paths=new[]{ForgeSceneSprite2D.ReadAssetPath(entity)}.Concat(animations?.Clips.SelectMany(c=>c.Clip.Frames)??Array.Empty<string>())
                .Where(p=>p is not null).Distinct(StringComparer.Ordinal).ToArray();
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            if(paths.Length==0||paths.Any(p=>!IsUsableSpriteAsset(p!))||SceneSpriteRegion.InvalidAssets(directory,[entity]).Any()||
                SceneBox2D.Read(entity)!=fresh.Body)
            {SetStatus(T("LevelPlayerAssetsInvalid"),warning:true);return;}
            var next=scene with{Entities=scene.Entities.Append(entity).ToArray()};
            var camera=fresh.Camera.Profile;
            if(!chosen.CopyBounds)camera=camera with{Limited=false,Left=0,Top=0,Right=0,Bottom=0};
            next=new ScenePlayer(entity.Id,fresh.Player.Speed).Write(next);
            next=new SceneCamera(entity.Id,fresh.Camera.Zoom,camera).Write(next);
            next=SceneMovementKeys.Write(next,fresh.Keys);
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            await ProjectService.VerifyProjectRevisionAsync(project);
            var finalSource=await _projectService.LoadSceneAsync(project,Path.GetFileName(fresh.Scene.SceneFilePath));
            if(!Current()||!CanCreatePrototypeShape()||finalSource.SceneId!=fresh.Scene.SceneId||
                finalSource.SourceRevision!=fresh.Scene.SourceRevision||
                ReadSpriteEncoded(fresh.PreviewPath) is not {} finalBytes||
                Convert.ToHexString(SHA256.HashData(finalBytes))!=chosen.PreviewDigest)
            {SetStatus(T("LevelPlayerStale"),warning:true);return;}
            RememberScene();_currentScene=next;RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Format("LevelPlayerCreated",entity.Name,fresh.Scene.Name));
        }
        catch(Exception error){ReportError(T("LevelPlayerReuse"),error);}
    }
}
