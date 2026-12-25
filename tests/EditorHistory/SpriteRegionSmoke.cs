using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    internal const string SpriteRegionTestAsset="Assets/Sprites/sprite-region-only.png";

    /// <summary>Real atlas selection, editor geometry, alpha mask, prefab, F5 and exported static sprite.</summary>
    private async Task<Guid> VerifyStaticSpriteRegionAsync(ForgeProjectManifest project)
    {
        var scene=_currentScene??throw new Exception("Static region scene missing");
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var path=Path.Combine(directory,SpriteRegionTestAsset);
        using(var image=new SKBitmap(16,16,SKColorType.Rgba8888,SKAlphaType.Premul))
        {
            image.Erase(SKColors.Transparent);
            using var canvas=new SKCanvas(image);
            using var paint=new SKPaint{Color=SKColors.Red,IsAntialias=false};
            canvas.DrawRect(0,0,8,16,paint);paint.Color=SKColors.Lime;canvas.DrawRect(8,8,8,8,paint);
            canvas.Flush();using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(path);png.SaveTo(file);
        }
        var original=File.ReadAllBytes(path);
        var entity=ForgeSceneSprite2D.Write(CreateSceneEntity("Область атласа"),SpriteRegionTestAsset);
        entity=ForgeSceneTransform2D.Write(entity,new ForgeTransform2D(0,-150,0,1,1));
        var region=new TileSourceRect(8,0,8,16);
        var cropped=SceneSpriteRegion.Write(entity,region);
        static void Reject(Action action)
        {try{action();throw new Exception("Invalid static sprite region accepted");}catch(InvalidDataException){}}
        Reject(()=>SceneSpriteRegion.Write(entity,new TileSourceRect(-1,0,8,16)));
        Reject(()=>SceneSpriteRegion.Write(ForgeSceneSprite2D.Remove(entity),region));
        var wrong=SceneSpriteRegion.Write(entity,new TileSourceRect(15,0,8,16));
        Reject(()=>SceneSpriteRegion.ValidateAssets(directory,[wrong]));
        var malformed=cropped with{Components=cropped.Components.Select(c=>c.TypeId==SceneSpriteRegion.TypeId?c with{SchemaVersion=99}:c).ToArray()};
        Reject(()=>SceneSpriteRegion.Read(malformed));
        var serialized=JsonSerializer.SerializeToUtf8Bytes(cropped);
        var reloaded=JsonSerializer.Deserialize<ForgeSceneEntity>(serialized)??throw new Exception("Region JSON round trip");
        if(SceneSpriteRegion.Read(reloaded)!=region||ForgeSceneSprite2D.ReadAssetPath(reloaded)!=SpriteRegionTestAsset||
            SceneSpriteRegion.Read(ForgeSceneSprite2D.Write(cropped,SpriteRegionTestAsset)) is not null||
            SceneSpriteRegion.Read(ForgeSceneSprite2D.Remove(cropped)) is not null)
            throw new Exception("Sprite region serialization or replacement identity");
        var animated=new SceneSpriteAnimation([SpriteRegionTestAsset],12,true).Write(cropped);
        if(SceneSpriteRegion.Displayed(animated) is not null||SceneSpriteRegion.Displayed(SceneSpriteAnimation.Remove(animated))!=region)
            throw new Exception("Static region animation precedence");
        using(var image=new Bitmap(path))
        {
            if(SceneSpriteRegion.Pixels(image,region)!=new PixelSize(8,16)||
                SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(image,region))!=new Size(64,128))
                throw new Exception("Static crop geometry");
            var mask=SceneBox2D.FromAlpha(image,64,16,region);
            if(mask!=new string('0',128)+new string('1',128))
                throw new Exception("Static crop alpha collider sampled adjacent atlas cell");
            var control=new Image{Source=SceneSpriteRegion.Image(image,region),Stretch=Stretch.Fill,Width=32,Height=64};
            control.Measure(new Size(32,64));control.Arrange(new Rect(0,0,32,64));
            using var target=new RenderTargetBitmap(new PixelSize(32,64));target.Render(control);
            using var bytes=new MemoryStream();target.Save(bytes,new PngBitmapEncoderOptions());
            using var pixels=SKBitmap.Decode(bytes.ToArray());
            if(pixels.GetPixel(16,8).Alpha!=0||pixels.GetPixel(16,48)!=SKColors.Lime)
                throw new Exception("Static region Avalonia raster sampled adjacent pixels");
        }
        RememberScene();_currentScene=scene with{Entities=scene.Entities.Append(entity).ToArray()};
        RefreshSpriteAssets();RefreshHierarchy(entity.Id);
        if(!SelectSpriteRegionButton.IsEnabled||ClearSpriteRegionButton.IsEnabled) throw new Exception("Initial region inspector");
        var priorSize=MarkerSize(entity,ForgeSceneTransform2D.Read(entity));
        SelectSpriteRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(100);
        var dialog=OwnedWindows.OfType<TileAtlasWindow>().Single();
        try
        {
            var rows=dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileAtlasRows");
            rows.Text="1";await Task.Delay(50);
            var view=dialog.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileAtlasPreview");
            double side=Math.Min(view.Bounds.Width,view.Bounds.Height);
            var pos=view.TranslatePoint(new Point((view.Bounds.Width-side)/2+side*.75,view.Bounds.Height/2),dialog)
                ??throw new Exception("Static atlas preview geometry");
            var pointer=new Pointer(53,PointerType.Mouse,true);
            view.RaiseEvent(new PointerPressedEventArgs(view,pointer,dialog,pos,1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            CaptureTestWindow(dialog,"sprite-static-atlas-region");
            dialog.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="TileAtlasSelectRegion")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
        }
        finally{if(dialog.IsVisible) dialog.Close(null);}
        ForgeSceneEntity Current()=>_currentScene!.Entities.Single(e=>e.Id==entity.Id);
        if(SceneSpriteRegion.Read(Current())!=region||!ClearSpriteRegionButton.IsEnabled||
            MarkerSize(Current(),ForgeSceneTransform2D.Read(Current())).Height<=priorSize.Height||
            CreateSceneMarkerContent(Current()) is not Image{Source:CroppedBitmap}||
            !original.SequenceEqual(File.ReadAllBytes(path))||
            Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"sprite-region-only-*.png").Any())
            throw new Exception("Editor crop selection/size/source isolation");
        _fixedObjects.Add(entity.Id);
        ClearSpriteRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        _fixedObjects.Remove(entity.Id);
        if(SceneSpriteRegion.Read(Current())!=region) throw new Exception("Protected object crop changed");
        ClearSpriteRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(SceneSpriteRegion.Read(Current()) is not null) throw new Exception("Editor crop reset");
        MoveHistory(false);
        if(SceneSpriteRegion.Read(Current())!=region) throw new Exception("Crop undo");
        MoveHistory(true);
        if(SceneSpriteRegion.Read(Current()) is not null) throw new Exception("Crop redo");
        MoveHistory(false);
        if(SceneSpriteRegion.Read(Current())!=region) throw new Exception("Crop restore");
        var prefab=await _projectService.CreatePrefabAsync(project,"RegionPrefab",Current());
        var instance=await _projectService.InstantiatePrefabAsync(project,prefab);
        if(instance.Id==entity.Id||SceneSpriteRegion.Read(instance)!=region||ForgeSceneSprite2D.ReadAssetPath(instance)!=SpriteRegionTestAsset)
            throw new Exception("Prefab region identity");
        var invalid=_currentScene! with{Entities=_currentScene.Entities.Select(e=>e.Id==entity.Id?wrong:e).ToArray()};
        if(!(await _projectService.InspectProjectAsync(project,invalid)).Issues.Any(i=>i.Code=="PI_SPRITE_REGION"&&i.Location.Contains(entity.Id.ToString())))
            throw new Exception("Static sprite region invalid source diagnostics");
        using(var world=EngineRuntimeService.StartScene(directory,[Current()],null,100,"WASD"))
        {
            var snapshot=world.CaptureSnapshot().Single();
            if(snapshot.Region!=region||snapshot.SpriteAssetPath!=SpriteRegionTestAsset)
                throw new Exception("Static region runtime snapshot");
        }
        Console.WriteLine("Static Sprite2D atlas: region serialization, Avalonia pixels, bounds, collider alpha, real modal, undo/redo, prefab, inspection and native ECS snapshot PASS");
        return entity.Id;
    }

    internal const string AnimationAtlasTestAsset="Assets/Sprites/animation-region-only.png";

    /// <summary>Import actual atlas frame references, verify order, clip identity, cursor, preview, masks and runtime snapshot.</summary>
    private async Task<Guid> VerifyAnimationAtlasAsync(ForgeProjectManifest project)
    {
        var scene=_currentScene??throw new Exception("Animation atlas scene missing");
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var path=Path.Combine(directory,AnimationAtlasTestAsset);
        File.Copy(Path.Combine(directory,SpriteRegionTestAsset),path);
        byte[] source=File.ReadAllBytes(path);
        var left=new TileSourceRect(0,0,8,16);var right=new TileSourceRect(8,0,8,16);
        string asset=AnimationAtlasTestAsset;
        var entity=ForgeSceneTransform2D.Write(CreateSceneEntity("Анимация из атласа"),new ForgeTransform2D(100,-150,0,1,1));
        var direct=new SceneSpriteAnimation([asset,asset],60,true,Regions:[left,right]);
        var cursor=new SpriteAnimationCursor(direct);
        if(cursor.CurrentVisual!=new SpriteFrameReference(asset,left)) throw new Exception("Initial atlas frame");
        cursor.Advance(1);
        if(cursor.CurrentVisual!=new SpriteFrameReference(asset,right)) throw new Exception("Same-path atlas frame did not advance");
        cursor.Pause();cursor.Advance(1);
        if(cursor.CurrentRegion!=right) throw new Exception("Regional pause");
        cursor.Restart();
        if(cursor.CurrentRegion!=left) throw new Exception("Regional restart");
        cursor=new SpriteAnimationCursor(direct with{Reverse=true,PingPong=true});
        if(cursor.CurrentRegion!=right) throw new Exception("Reverse atlas region");
        cursor.Advance(1);
        if(cursor.CurrentRegion!=left) throw new Exception("Ping-pong atlas region");
        var authored=direct.Write(entity);
        var component=authored.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId);
        if(component.SchemaVersion!=6||SceneSpriteRegion.Displayed(authored)!=left) throw new Exception("Animation atlas schema or initial display");
        var roundTrip=JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(authored))!;
        if(!SceneAnimationLibrary.AllVisualFrames(roundTrip).SequenceEqual(direct.VisualFrames)) throw new Exception("Animation region serialization");
        var whole=new NamedSpriteClip(Guid.NewGuid(),"Whole",new SceneSpriteAnimation([asset],12,true));
        var library=SceneAnimationLibrary.Read(authored)!;
        var mixed=(library with{Clips=library.Clips.Append(whole).ToArray(),MovingId=whole.Id}).Write(authored);
        var mixedReload=SceneAnimationLibrary.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(mixed))!)!;
        if(mixedReload.MovingId!=whole.Id||mixedReload.Find(whole.Id)!.Clip.HasRegions||
            !mixedReload.Default.Clip.VisualFrames.SequenceEqual(direct.VisualFrames))
            throw new Exception("Mixed whole and atlas clips");
        static void Reject(Action action)
        {try{action();throw new Exception("Invalid animation region accepted");}catch(InvalidDataException){}}
        Reject(()=>(direct with{Regions=[left]}).Write(entity));
        var invalid=(direct with{Regions=[left,new TileSourceRect(15,0,8,16)]}).Write(entity);
        Reject(()=>SceneSpriteRegion.ValidateAssets(directory,[invalid]));
        int loads=0;Bitmap? Load(string p){loads++;return new Bitmap(Path.Combine(directory,p));}
        var union=SceneBox2D.FromAnimationAlpha(direct.VisualFrames,Load,64,16);
        if(loads!=1||union!=new string('1',256)) throw new Exception("Atlas union alpha or shared decode");
        var common=SceneBox2D.FromAnimationAlpha(direct.VisualFrames,Load,64,16,intersection:true);
        if(loads!=2||common!=new string('0',128)+new string('1',128)) throw new Exception("Atlas intersection alpha");
        RememberScene();_currentScene=scene with{Entities=scene.Entities.Append(entity).ToArray()};
        RefreshHierarchy(entity.Id);RefreshSpriteAssets(asset);RefreshAnimationInspector(entity);
        SheetColumns.Text="2";SheetRows.Text="1";
        if(!AddAtlasFrames.IsEnabled) throw new Exception("Direct atlas frame import disabled");
        AddAtlasFrames.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ForgeSceneEntity Current()=>_currentScene!.Entities.Single(e=>e.Id==entity.Id);
        SceneSpriteAnimation Clip()=>SceneAnimationLibrary.Read(Current())!.Default.Clip;
        if(!Clip().VisualFrames.SequenceEqual(direct.VisualFrames)||AnimationFrameList.Items.Count!=2||
            AnimationFrameList.Items[0]?.ToString()==AnimationFrameList.Items[1]?.ToString()||
            !source.SequenceEqual(File.ReadAllBytes(path))||Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"animation-region-only-*.png").Any())
            throw new Exception("Real atlas import, labels, or original file changed");
        AddAnimationFrame.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(Clip().Frames.Length!=3||Clip().Regions?[2] is not null||!Clip().VisualFrames.Take(2).SequenceEqual(direct.VisualFrames))
            throw new Exception("Mixed whole frame append changed atlas frames");
        AnimationFrameList.SelectedIndex=2;
        RemoveAnimationFrame.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Clip().VisualFrames.SequenceEqual(direct.VisualFrames)) throw new Exception("Mixed whole frame removal changed atlas regions");
        AnimationFrameList.SelectedIndex=1;
        MoveAnimationFrameUp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Clip().VisualFrames.SequenceEqual(direct.VisualFrames.Reverse())) throw new Exception("Reorder lost region identity");
        MoveHistory(false);
        if(!Clip().VisualFrames.SequenceEqual(direct.VisualFrames)) throw new Exception("Reorder undo lost region");
        MoveHistory(true);
        if(Clip().InitialRegion!=right) throw new Exception("Reorder redo region");
        MoveHistory(false);
        AnimationFps.Text="60";AnimationLoop.IsChecked=true;
        ApplyAnimation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(Clip().FramesPerSecond!=60||!Clip().VisualFrames.SequenceEqual(direct.VisualFrames)) throw new Exception("Playback options altered frame regions");
        var dialog=new AnimationPreviewWindow(directory,Clip());
        var shown=dialog.ShowDialog(this);
        try
        {
            await Task.Delay(80);
            if(dialog.CurrentRegion!=left) throw new Exception("Atlas preview initial cell");
            dialog.Advance(1);
            if(dialog.CurrentRegion!=right||!dialog.GetVisualDescendants().OfType<Image>().Any(i=>i.Source is CroppedBitmap))
                throw new Exception("Same-path live preview region did not change");
            CaptureTestWindow(dialog,"animation-atlas-preview");
        }
        finally{dialog.Close();}
        await shown;
        using(var world=EngineRuntimeService.StartScene(directory,[Current()],null,100,"WASD"))
        {
            if(world.CaptureSnapshot().Single().Region!=left) throw new Exception("Regional animation initial runtime snapshot");
            world.Update(1.0/60);
            if(world.CaptureSnapshot().Single() is not {Region:var currentRegion,SpriteAssetPath:var currentPath}||
                currentRegion!=right||currentPath!=asset)
                throw new Exception("Regional animation runtime same-source transition");
        }
        var diagnosticScene=_currentScene! with{Entities=_currentScene.Entities.Select(e=>e.Id==entity.Id?invalid:e).ToArray()};
        if(!(await _projectService.InspectProjectAsync(project,diagnosticScene)).Issues.Any(i=>i.Code=="PI_SPRITE_REGION"&&i.Location.Contains(entity.Id.ToString())))
            throw new Exception("Animation region diagnostic missing");
        Console.WriteLine("Animation atlas: v6 mixed clips, row-major direct import, same-path playback, reverse/ping-pong, reorder/history, preview, alpha union/intersection, native snapshot and source diagnostics PASS");
        return entity.Id;
    }

    /// <summary>Actual managed/native entity-only cropped batch; both sprites share one uploaded atlas.</summary>
    private async Task VerifyGpuStaticRegionsAsync(string directory)
    {
        const string asset="Assets/Sprites/gpu-static-regions.png";
        string path=Path.Combine(directory,asset);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using(var image=new SKBitmap(2,1))
        {
            image.SetPixel(0,0,SKColors.Red);image.SetPixel(1,0,SKColors.Lime);
            using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(path);png.SaveTo(file);
        }
        var entities=Enumerable.Range(0,2).Select(i=>SceneSpriteRegion.Write(
            ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Atlas "+i},
                new ForgeTransform2D((i*2-1)*60,0,0,1,1)),asset),new TileSourceRect(i,0,1,1))).ToArray();
        var animated=new SceneSpriteAnimation([asset,asset],60,true,Regions:[new TileSourceRect(0,0,1,1),new TileSourceRect(1,0,1,1)])
            .Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Animated atlas"},new ForgeTransform2D(0,-90,0,1,1)));
        using var world=EngineRuntimeService.StartScene(directory,entities.Append(animated).ToArray(),null,100,"WASD");
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.Show();await Task.Delay(150);
            preview.ToggleNativePreview();await Task.Delay(800);preview.Render(world.CaptureSnapshot());
            if(!preview.IsNativeRendererVisible||!world.RendererActive||preview.SubmittedSprites!=3||preview.UploadedImageCount!=1||
                world.TileMap.Cells.Count!=0) throw new Exception("GPU sprite atlas batch or shared source upload");
            var first=world.CaptureSnapshot().Single(e=>e.Id==animated.Id).Region;
            world.Update(1.0/60);var next=world.CaptureSnapshot();
            preview.Render(next);
            if(next.Single(e=>e.Id==animated.Id).Region==first||preview.SubmittedSprites!=3||preview.UploadedImageCount!=1)
                throw new Exception("GPU same-atlas animation did not advance or re-uploaded source");
            preview.ToggleNativePreview();await Task.Delay(100);
            if(preview.IsNativeRendererVisible||preview.GetVisualDescendants().OfType<Image>().Count(i=>i.Source is CroppedBitmap)!=3)
                throw new Exception("GPU static atlas fallback to Avalonia");
        }
        finally{preview.Close();File.Delete(path);}
    }

}
