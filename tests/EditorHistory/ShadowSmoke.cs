using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exact cropped alpha, transparent ray, mirrors, rotated world axes, fractional opacity and light-map result.</summary>
    private static void VerifySpriteShadowSilhouette()
    {
        using var atlas=new SkiaSharp.SKBitmap(10,6);
        atlas.Erase(SkiaSharp.SKColors.White); // outside the region is deliberately opaque
        for(int y=1;y<5;y++)for(int x=2;x<8;x++)atlas.SetPixel(x,y,SkiaSharp.SKColors.Transparent);
        for(int x=2;x<5;x++)atlas.SetPixel(x,1,SkiaSharp.SKColors.White);
        using var image=SkiaSharp.SKImage.FromBitmap(atlas);
        using var png=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
        using var stream=new MemoryStream(png.ToArray());using var bitmap=new Bitmap(stream);
        var cache=new SpriteShadowMaskCache();var region=new TileSourceRect(2,1,6,4);
        var mask=cache.Get(bitmap,region,3)??throw new Exception("Sprite alpha region unavailable");
        if(mask.Width!=6||mask.Height!=4||mask.IsEmpty||mask.IsFullOpaque||mask.Alpha(0,0)!=255||mask.Alpha(5,0)!=0||mask.Alpha(2,1)!=0||
            !ReferenceEquals(mask,cache.Get(bitmap,region,3)))throw new Exception("Wrong current-frame alpha or mask cache");
        var size=SpritePreviewGeometry.BaseSize(new PixelSize(region.Width,region.Height));
        if(size.Width!=96||size.Height!=64)throw new Exception("Sprite region aspect differs from draw geometry");
        var guide=new SpriteShadowGuide().Create(bitmap,region,3,SceneSpritePresentation.Default,(u,v)=>new Point(u*96,v*64))!;
        if(guide is null||Math.Abs(guide.Bounds.Width-48)>.001||Math.Abs(guide.Bounds.Height-16)>.001)
            throw new Exception("Shadow editor guide follows the rectangular frame rather than the alpha contour");
        var empty=cache.Get(bitmap,new TileSourceRect(5,2,1,1),3)!;
        if(!empty.IsEmpty||(new ShadowCaster2D(0,0,30,20,1,0,Mask:empty)).ForLight(new(-60,0,new(300,100,0xFFFFFF,0))) is not null)
            throw new Exception("Transparent frame cast an opaque shadow");
        VerifySpriteShadowMath(mask);
    }

    /// <summary>Pure ray/raster fixture, independent of the window and texture backend.</summary>
    private static void VerifySpriteShadowMath(SpriteShadowMask mask)
    {
        var box=new ShadowCaster2D(0,0,30,20,1,0,Mask:mask);
        LightSource2D Lamp(double x,double y)=>new(x,y,new PointLight2D(300,100,0xFFFFFF,0));
        double Transmission(ShadowCaster2D caster,double lx,double ly,double x,double y)=>caster.ForLight(Lamp(lx,ly))?.Transmission(x,y)??1;
        if(Transmission(box,-60,-15,60,-15)!=0||Transmission(box,-60,0,60,0)!=1||
            Transmission(box,-60,-15,-15,-15)!=1)throw new Exception("Silhouette, transparent opening or lit surface failed");
        var mirroredY=box with{MirrorFlags=2};var mirroredX=box with{MirrorFlags=1};
        if(Transmission(mirroredY,-60,-15,60,-15)!=1||Transmission(mirroredY,-60,15,60,15)!=0||
            Transmission(box,-15,-60,-15,60)!=0||Transmission(mirroredX,-15,-60,-15,60)!=1||
            Transmission(mirroredX,15,-60,15,60)!=0)throw new Exception("Sprite shadow reflection disagreed with sprite axes");
        var rotated=box with{X=10,Y=20,Cos=0,Sin=1,HalfHeight=10};
        if(Transmission(rotated,17.5,-40,17.5,80)!=0||Transmission(rotated,10,-40,10,80)!=1)
            throw new Exception("Scaled rotated sprite shadow failed");
        var soft=box with{Quality=3};
        double edge=Transmission(soft,-60,-10.1,60,-10.1);
        if(Transmission(soft,-60,-15,60,-15)!=0||Transmission(soft,-60,0,60,0)!=1||edge is <=0 or >=1)
            throw new Exception("High quality sprite shadow did not feather the silhouette edge");
        var partial=box with{Mask=SpriteShadowMask.FromAlpha(2,2,[128,128,128,128]),Opacity=128};
        double fraction=Transmission(partial,-60,0,60,0);
        if(fraction is <=.73 or >=.77)throw new Exception("Fractional sprite alpha/opacity failed");
        if(!SpriteShadowMask.FromAlpha(2,2,[255,255,255,255]).IsFullOpaque)throw new Exception("Opaque fast path classification failed");
        // Actual light-map sample through the cutout must equal the unobstructed illumination.
        var map=new LightMap2D();var view=new Rect(-100,-50,200,100);var light=Lamp(-60,0);
        var lit=map.Get(view,20,[light])!;var silhouette=map.Get(view,20,[light],[box])!;
        int sample=(50*LightMap2D.Width+128)*4+3;
        if(lit[sample]!=silhouette[sample]||lit.SequenceEqual(silhouette))throw new Exception("Light map ignored sprite alpha hole or caster");
        if(!ReferenceEquals(silhouette,map.Get(view,20,[light],[box])))throw new Exception("Sprite shadow mask cache missed unchanged frame");
    }

    /// <summary>Checks exact shadow geometry, editor history and prefab, live movement and visibility in both preview modes.</summary>
    private async Task<Guid> VerifyShadowAuthoringAsync(ForgeProjectManifest project)
    {
        VerifySpriteShadowSilhouette();
        var visible = new Rect(-320, -200, 640, 400);
        var map = new LightMap2D();
        var light = new LightSource2D(-100, 0, new PointLight2D(300, 100, 0xFFFFFF, 0));
        var settings = new ShadowBox2D(40, 70);
        var caster = settings.ToWorld(ForgeTransform2D.Default);
        int Alpha(byte[] bytes, double x, double y)
        {
            int px = (int)((x - visible.X) / visible.Width * LightMap2D.Width);
            int py = (int)((y - visible.Y) / visible.Height * LightMap2D.Height);
            return bytes[(py * LightMap2D.Width + px) * 4 + 3];
        }
        byte[] lit = map.Get(visible, 20, [light])!;
        byte[] shadow = map.Get(visible, 20, [light], [caster])!;
        if (Alpha(shadow, 100, 0) != 204 || Alpha(lit, 100, 0) >= 204 ||
            Alpha(shadow, 0, 0) != Alpha(lit, 0, 0) || Alpha(shadow, 100, 140) != Alpha(lit, 100, 140) ||
            !ReferenceEquals(shadow, map.Get(visible, 20, [light], [caster])))
            throw new Exception("Shadow surface, occlusion, falloff or cache");
        var second = light with { X = 100 };
        if (Alpha(map.Get(visible, 20, [light, second], [caster])!, 100, 0) > 4)
            throw new Exception("Independent light did not illuminate another light's shadow");
        var self = light with { X = 0 };
        if (!map.Get(visible, 20, [self])!.SequenceEqual(map.Get(visible, 20, [self], [caster])!))
            throw new Exception("Source inside box should not be blocked by that box");
        if (!lit.SequenceEqual(map.Get(visible, 20, [light], [caster with { X = 1000 }])!))
            throw new Exception("Distant caster incorrectly affected light");
        var rotated = new ShadowBox2D(20, 50, 10, 5).ToWorld(new ForgeTransform2D(30, 20, 90, 2, 1));
        if (Math.Abs(rotated.X - 25) > .001 || Math.Abs(rotated.Y - 40) > .001 ||
            rotated.HalfWidth != 20 || rotated.HalfHeight != 25 || Math.Abs(rotated.Sin - 1) > .001 ||
            rotated.ForLight(light with { X = -50, Y = 40 }) is not { } box ||
            !box.Blocks(100, 40) || box.Blocks(100, 100))
            throw new Exception("Scaled rotated offset shadow geometry");
        var tangent = caster.ForLight(light with { Y = -35 })!.Value;
        if (tangent.Blocks(100, -35)) throw new Exception("Tangent-only contact blocked light");
        var softCaster=caster with{Quality=3};
        var softRay=softCaster.ForLight(light)!.Value;
        if(!softRay.Blocks(100,85)||softRay.Transmission(100,85) is <=0 or >=1||
            softRay.Transmission(100,0)!=0||softRay.Transmission(100,100)!=1)
            throw new Exception("Shadow quality feather or exact opaque center");
        var high=map.Get(visible,20,[light],[softCaster])!;
        if(map.PixelWidth!=480||map.PixelHeight!=300||high.Length!=480*300*4||
            !ReferenceEquals(high,map.Get(visible,20,[light],[softCaster]))||
            !shadow.SequenceEqual(map.Get(visible,20,[light],[caster])!)||map.PixelWidth!=160||map.PixelHeight!=100)
            throw new Exception("Shadow quality raster size, cache or legacy restoration");
        var highLight=light with{Settings=light.Settings with{Quality=2}};
        if(map.Get(visible,20,[highLight])!.Length!=320*200*4||map.PixelWidth!=320||map.PixelHeight!=200)
            throw new Exception("Light quality raster size");
        try { map.Get(visible, 20, [light], Enumerable.Repeat(caster, 33).ToArray()); throw new Exception("Invalid shadow budget"); }
        catch (ArgumentOutOfRangeException) { }

        var baseline = _currentScene!;
        var source = SceneBox2D.Write(ForgeSceneTransform2D.Write(CreateSceneEntity("Препятствие света"),
            new ForgeTransform2D(-700, -300, 15, 1, 1)), new SceneBox2D(40, 70, OffsetX: 3, OffsetY: -5));
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(source).ToArray() };
        RefreshHierarchy(source.Id);
        ForgeSceneEntity Current() => _currentScene!.Entities.Single(e => e.Id == source.Id);
        var physics = SceneBox2D.Read(Current());
        if (!ShadowFromCollider.IsEnabled || !ApplyShadowBox.IsEnabled || RemoveShadowBox.IsEnabled)
            throw new Exception("Shadow inspector initial state");
        OnShadowFromColliderClick(ShadowFromCollider, new RoutedEventArgs());
        if (ShadowWidthInput.Text != "40" || ShadowHeightInput.Text != "70" || ShadowOffsetXInput.Text != "3" ||
            ShadowOffsetYInput.Text != "-5" || SceneShadow2D.Read(Current()).HasValue)
            throw new Exception("Copy collider should populate only a draft");
        ShadowWidthInput.Text = "3";
        OnShadowBoxClick(ApplyShadowBox, new RoutedEventArgs());
        if (SceneShadow2D.Read(Current()).HasValue) throw new Exception("Invalid shadow width accepted");
        ShadowWidthInput.Text = "40";
        OnShadowBoxClick(ApplyShadowBox, new RoutedEventArgs());
        var authored = new ShadowBox2D(40, 70, 3, -5);
        if (SceneShadow2D.Read(Current()) != authored || SceneBox2D.Read(Current()) != physics ||
            !SceneCanvas.Children.OfType<Avalonia.Controls.Shapes.Polygon>().Any(p => Equals(p.Tag, "forge.shadow-guide")))
            throw new Exception("Editor shadow box or guide");
        MoveHistory(false);
        if (SceneShadow2D.Read(Current()).HasValue) throw new Exception("Shadow undo");
        MoveHistory(true);
        if (SceneShadow2D.Read(Current()) != authored || !RemoveShadowBox.IsEnabled) throw new Exception("Shadow redo");
        ShadowQualityInput.SelectedIndex=3;
        OnShadowBoxClick(ApplyShadowBox,new RoutedEventArgs());
        var qualityShadow=authored with{Quality=3};
        var shadowComponent=Current().Components.Single(c=>c.TypeId==SceneShadow2D.TypeId);
        if(SceneShadow2D.Read(Current())!=qualityShadow||shadowComponent.SchemaVersion!=2||shadowComponent.Data.Count!=5||
            SceneShadow2D.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!)!=qualityShadow)
            throw new Exception("Shadow quality serialized component");
        var qualityLight=light.Settings with{Quality=3};
        var qualityEntity=SceneLighting2D.Write(Current(),qualityLight);
        var lightComponent=qualityEntity.Components.Single(c=>c.TypeId==SceneLighting2D.TypeId);
        if(lightComponent.SchemaVersion!=3||lightComponent.Data.Count!=6||
            SceneLighting2D.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(qualityEntity))!)!=qualityLight)
            throw new Exception("Light quality serialized component");
        MoveHistory(false);
        if(SceneShadow2D.Read(Current())!=authored||ShadowQualityInput.SelectedIndex!=0)
            throw new Exception("Undo quality returned wrong settings");
        _fixedObjects.Add(source.Id);
        OnShadowBoxClick(RemoveShadowBox, new RoutedEventArgs());
        _fixedObjects.Remove(source.Id);
        if (SceneShadow2D.Read(Current()) != authored) throw new Exception("Protected shadow removed");
        OnShadowBoxClick(RemoveShadowBox, new RoutedEventArgs());
        if (SceneShadow2D.Read(Current()).HasValue) throw new Exception("Shadow removal");
        MoveHistory(false);
        var prefab = await _projectService.CreatePrefabAsync(project, "ShadowCasterPrefab", Current());
        var copied = await _projectService.InstantiatePrefabAsync(project, prefab);
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!;
        if (SceneShadow2D.Read(copied) != authored || SceneShadow2D.Read(reloaded) != authored || copied.Id == source.Id)
            throw new Exception("Shadow prefab or serialized settings lost");
        try { SceneShadow2D.Validate(Enumerable.Range(0, 33).Select(_ => Current() with { Id = Guid.NewGuid() })); throw new Exception("Too many shadow boxes accepted"); }
        catch (InvalidDataException) { }
        var invalid = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneShadow2D.TypeId
            ? c with { Data = new(c.Data) { ["offset_x"] = "0" } } : c).ToArray() };
        try { SceneShadow2D.Read(invalid); throw new Exception("Non-integer shadow offset accepted"); }
        catch (InvalidDataException) { }

        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var actor = SceneShadow2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Moving caster", Enabled = true },
            ForgeTransform2D.Default), settings);
        var lamp = SceneLighting2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Lamp", Enabled = true },
            new ForgeTransform2D(light.X, light.Y, 0, 1, 1)), light.Settings);
        var disabled = actor with { Id = Guid.NewGuid(), Enabled = false };
        var draft = SceneGraphDraft.Create("Shadow visibility", [], sceneEntities: [actor.Id, lamp.Id]);
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        void Binding(string key, bool show, int row)
        {
            var entry = draft.AddNode(GraphNodeTypes.KeyDown, 0, row);
            draft.SetProperties(entry, key, null, 0);
            var change = draft.AddNode(GraphNodeTypes.SetVisible, 300, row);
            draft.SetProperties(change, "", actor.Id, 0, visible: show);
            draft.Connect(entry, "out", change); draft.Connect(change, "out", end);
        }
        Binding("G", false, 220); Binding("F", true, 360);
        using var world = EngineRuntimeService.StartScene(directory, [actor, lamp, disabled], actor, 180, "WASD",
            graph: draft.Compile(), ambientLight: 20);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, new SceneCamera(actor.Id, 1));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true); world.SetPreviewFocus(true);
            void Step(int count)
            {
                for (int tick = 0; tick < count; tick++) world.Step();
                preview.Render(world.CaptureSnapshot());
            }
            byte[] RuntimeMask()
            {
                var snapshot = world.CaptureSnapshot();
                return map.Get(visible, world.AmbientLight, world.CaptureLights(snapshot), world.CaptureShadowCasters(snapshot))!;
            }
            var snapshot = world.CaptureSnapshot();
            // The very same resolver used by software and native F5 consumes the live snapshot's frame/region.
            using(var atlas=new SkiaSharp.SKBitmap(8,4))
            {
                atlas.Erase(SkiaSharp.SKColors.Transparent);
                for(int y=0;y<2;y++)for(int x=0;x<2;x++)atlas.SetPixel(x,y,SkiaSharp.SKColors.White);
                using var png=atlas.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
                string asset=GeneratedSpriteFile.Create(directory,"shadow-alpha-fixture",png);
                var item=snapshot.Single(e=>e.Id==actor.Id) with{SpriteAssetPath=asset,Region=new TileSourceRect(0,0,4,4),
                    Transform=new ForgeTransform2D(0,0,90,2,1),Presentation=SceneSpritePresentation.Default with{MirrorFlags=2}};
                var live=preview.ResolveSpriteShadow(item,settings);
                if(live is not {HalfWidth:64,HalfHeight:32,MirrorFlags:2,Mask:{Width:4,Height:4}}||
                    Math.Abs(live.Value.Sin-1)>1e-8||live.Value.Mask!.Alpha(0,0)!=255||live.Value.Mask.Alpha(3,3)!=0||
                    preview.ResolveSpriteShadow(item with{Region=new TileSourceRect(4,0,4,4)},settings) is not null)
                    throw new Exception("F5 sprite resolver ignored the actual current sprite frame, dimensions, transform or mirror");
            }
            if (world.CaptureShadowCasters(snapshot) is not [{ X: 0, Y: 0 }] ||
                world.ShouldDrawRuntimeSprite(snapshot.Single(e => e.Id == actor.Id)) || Alpha(RuntimeMask(), 100, 0) != 204)
                throw new Exception("Shadow-only editor marker or disabled caster in runtime");
            preview.Render(snapshot);
            await Task.Delay(60);
            var image = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
            if (image.IsHitTestVisible || image.Source is not WriteableBitmap bitmap) throw new Exception("Shadow overlay missing");
            if (!world.SetGraphKey("G", true)) throw new Exception("Hide caster binding");
            Step(1);
            if (world.CaptureShadowCasters(world.CaptureSnapshot()).Length != 0 || Alpha(RuntimeMask(), 100, 0) >= 204)
                throw new Exception("Hidden object still casts shadow");
            if (!world.SetGraphKey("F", true)) throw new Exception("Show caster binding");
            Step(1);
            if (Alpha(RuntimeMask(), 100, 0) != 204) throw new Exception("Re-enabled shadow not restored");
            world.SetMovementKey(2, true); Step(35); world.SetMovementKey(2, false);
            if (world.CaptureShadowCasters(world.CaptureSnapshot()).Single().Y < 90 || Alpha(RuntimeMask(), 100, 0) >= 204 ||
                !ReferenceEquals(bitmap, preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay")).Source))
                throw new Exception("Shadow did not follow live ECS or bitmap was reallocated");
        }
        finally { preview.Close(); }
        Console.WriteLine("2D shadows: oriented local boxes, independent sources, strict bounds, real inspector/history/prefab, visibility and live ECS movement PASS");
        return source.Id;
    }
}
