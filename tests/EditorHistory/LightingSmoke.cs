using Avalonia;
using Avalonia.Controls;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Compare every RGBA byte with the original uncropped raster, including rotated blockers and off-screen sources.</summary>
    private static void VerifyLightingRasterOptimization()
    {
        var map = new LightMap2D();
        var view = new Rect(-320, -200, 640, 400);
        var random = new Random(2317);
        var lights = Enumerable.Range(0, 16).Select(i => new LightSource2D(
            random.Next(-520, 521), random.Next(-320, 321),
            new PointLight2D(random.Next(16, 300), i == 0 ? 0 : random.Next(1, 101),
                random.Next(0x1000000), i % 3 == 0 ? 0 : random.Next(1, 101)))).ToArray();
        ShadowCaster2D[] blockers =
        [
            new ShadowBox2D(38, 70).ToWorld(new ForgeTransform2D(-20, 15, 27, 1, 1)),
            new ShadowBox2D(100, 30).ToWorld(new ForgeTransform2D(130, -70, -51, 2, 1)),
            new ShadowBox2D(40, 100).ToWorld(new ForgeTransform2D(600, 20, 0, 1, 1))
        ];
        void Check(Rect area, int ambient, LightSource2D[] sources, ShadowCaster2D[] casters)
        {
            var expected = ReferenceLightRaster(area, ambient, sources, casters);
            var actual = map.Get(area, ambient, sources, casters);
            // A completely transparent overlay may be omitted instead of submitting a zero-alpha quad.
            bool transparent = expected is null || expected.All(x => x == 0);
            if (actual is null ? !transparent : expected is null ? actual.Any(x => x != 0) : !actual.SequenceEqual(expected))
                throw new Exception($"Optimized light raster diverged at {ambient}% and {area}");
        }
        foreach (int ambient in new[] { 0, 47, 100 })
        {
            Check(view, ambient, lights, blockers);
            Check(new Rect(-115, -650, 400, 900), ambient, lights.Reverse().ToArray(), blockers);
            Check(new Rect(3000, 3000, 240, 180), ambient, lights, blockers);
        }
        Check(new Rect(1e16, -1e16, 4, 4), 35,
            [new(1e16, -1e16, new PointLight2D(16, 100, 0xFFA020, 50))], []);
        var uniform = map.Get(view, 35, []);
        if (uniform is null || !ReferenceEquals(uniform, map.Get(new Rect(1000, 1000, 400, 600), 35, [])) ||
            !ReferenceEquals(uniform, map.Get(view, 35, [new(5000, 5000, new PointLight2D(16, 100, 0xFFFFFF, 10))], blockers)))
            throw new Exception("Uniform ambient invalidated by moving camera or inactive source");
        try { map.Get(view, 100, [new(5000, 5000, new PointLight2D(1, 0, 0, 0))]); throw new Exception("Invalid offscreen light accepted"); }
        catch (ArgumentOutOfRangeException) { }
        if (Environment.GetEnvironmentVariable("FORGE_BENCH_LIGHT") == "1")
        {
            var small = Enumerable.Range(0, 16).Select(i => new LightSource2D(-280 + (i % 4) * 170,
                -165 + (i / 4) * 105, new PointLight2D(48, 85, 0xFFD19A, 25))).ToArray();
            Rect[] views = Enumerable.Range(0, 100).Select(i => new Rect(-321 + .1 * i, -200, 640, 400)).ToArray();
            foreach (var area in views.Take(3)) Check(area, 35, small, blockers);
            // Warm both implementations before measuring; alternate their order to reduce tiering and scheduling bias.
            for (int warmup = 0; warmup < 3; warmup++)
                foreach (var area in views) { _ = ReferenceLightRaster(area, 35, small, blockers); _ = map.Get(area, 35, small, blockers); }
            double Measure(bool optimized)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (var area in views)
                    _ = optimized ? map.Get(area, 35, small, blockers) : ReferenceLightRaster(area, 35, small, blockers);
                return sw.Elapsed.TotalMilliseconds / views.Length;
            }
            double[] reference = new double[5], optimized = new double[5];
            for (int i = 0; i < reference.Length; i++)
            {
                if (i % 2 == 0) { reference[i] = Measure(false); optimized[i] = Measure(true); }
                else { optimized[i] = Measure(true); reference[i] = Measure(false); }
            }
            Array.Sort(reference); Array.Sort(optimized);
            Console.WriteLine($"CPU mask only, 16 small lights, {views.Length} moving frames (median of 5 warmed runs): old {reference[2]:F3} ms; new {optimized[2]:F3} ms");
        }
        Console.WriteLine("Light raster: exact RGBA, source order, camera, blockers, extreme duplicate samples and uniform cache PASS");
    }

    /// <summary>Uncropped reference raster retained only as a regression oracle for byte-exact optimized output.</summary>
    private static byte[]? ReferenceLightRaster(Rect view, int ambient, LightSource2D[] sources, ShadowCaster2D[] casters)
    {
        if (ambient == 100 && sources.All(s => s.Settings.Intensity == 0 || s.Settings.Tint == 0)) return null;
        byte B(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        var pixels = new byte[LightMap2D.Width * LightMap2D.Height * 4];
        var blockers = sources.Select(source => casters.Select(caster => caster.ForLight(source))
            .Where(item => item.HasValue).Select(item => item!.Value).ToArray()).ToArray();
        for (int y = 0; y < LightMap2D.Height; y++)
        for (int x = 0; x < LightMap2D.Width; x++)
        {
            double wx = view.X + (x + .5) * view.Width / LightMap2D.Width;
            double wy = view.Y + (y + .5) * view.Height / LightMap2D.Height;
            double illumination = 0, tintWeight = 0, red = 0, green = 0, blue = 0;
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i]; var s = source.Settings;
                double dx = wx - source.X, dy = wy - source.Y;
                double fall = 1 - (dx * dx + dy * dy) / ((double)s.Radius * s.Radius);
                if (fall <= 0 || s.Intensity == 0) continue;
                bool shadow = false;
                foreach (var blocker in blockers[i]) if (blocker.Blocks(wx, wy)) { shadow = true; break; }
                if (shadow) continue;
                double strength = fall * fall * s.Intensity / 100;
                illumination += strength;
                double tint = strength * s.Tint / 100;
                tintWeight += tint;
                red += tint * ((s.Rgb >> 16) & 255);
                green += tint * ((s.Rgb >> 8) & 255);
                blue += tint * (s.Rgb & 255);
            }
            double dark = (1 - ambient / 100.0) * (1 - Math.Min(1, illumination));
            double glow = Math.Min(.5, tintWeight * .5), alpha = dark * (1 - glow) + glow;
            int index = (y * LightMap2D.Width + x) * 4;
            if (alpha > 0 && tintWeight > 0)
            {
                double coefficient = glow / (alpha * tintWeight);
                pixels[index] = B(red * coefficient);
                pixels[index + 1] = B(green * coefficient);
                pixels[index + 2] = B(blue * coefficient);
            }
            pixels[index + 3] = B(alpha * 255);
        }
        return pixels;
    }

    /// <summary>Verify strict radial/directional encodings, cone orientation/penumbra/shadow/cache and real native rotation.</summary>
    private static void VerifySpotlightRasterAndRuntime()
    {
        var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Фонарь",Enabled=true},
            new ForgeTransform2D(2,2,0,1,1));
        var radial=new PointLight2D(120,100,0xFFFFFF,0);
        var spot=radial with{ConeDegrees=90};
        var old=SceneLighting2D.Write(entity,radial);
        var authored=SceneLighting2D.Write(entity,spot);
        var component=authored.Components.Single(c=>c.TypeId==SceneLighting2D.TypeId);
        if(old.Components.Single(c=>c.TypeId==SceneLighting2D.TypeId).SchemaVersion!=1||component.SchemaVersion!=2||
            SceneLighting2D.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(authored))!)!=spot||
            SceneLighting2D.Write(authored,radial).Components.Single(c=>c.TypeId==SceneLighting2D.TypeId).SchemaVersion!=1)
            throw new Exception("2D cone serialization or radial migration");
        foreach(object invalid in new object[]{9,360,361,"90"})
        {
            var changed=authored with{Components=authored.Components.Select(c=>c.TypeId==SceneLighting2D.TypeId?
                c with{Data=new(c.Data){["cone_degrees"]=invalid}}:c).ToArray()};
            try{SceneLighting2D.Read(changed);throw new Exception("Invalid v2 angular light accepted");}catch(InvalidDataException){}
        }
        var view=new Rect(-320,-200,640,400);var map=new LightMap2D();
        var source=new LightSource2D(2,2,spot);
        byte Alpha(byte[] p,int dx,int dy)=>p[((50+dy)*LightMap2D.Width+80+dx)*4+3];
        byte[] right=map.Get(view,0,[source])!;
        if(Alpha(right,10,0)>100||Alpha(right,-10,0)!=255||Alpha(right,0,10)!=255||
            Alpha(right,10,9)<=Alpha(right,10,0)||Alpha(right,10,9)>=255||Alpha(right,0,0)!=0||
            !ReferenceEquals(right,map.Get(view,0,[source])))
            throw new Exception("2D cone direction, soft edge, apex or stable cache");
        byte[] down=map.Get(view,0,[source with{RotationDegrees=90}])!;
        if(Alpha(down,0,10)>100||Alpha(down,10,0)!=255||ReferenceEquals(right,down))throw new Exception("2D cone rotation/cache");
        var blocker=new ShadowBox2D(8,24).ToWorld(new ForgeTransform2D(22,2,0,1,1));
        byte[] occluded=map.Get(view,0,[source],[blocker])!;
        if(Alpha(occluded,10,0)!=255||Alpha(occluded,2,0)>100)throw new Exception("2D cone shadow");
        var broad=map.Get(view,0,[source with{Settings=spot with{ConeDegrees=270}}])!;
        if(Alpha(broad,0,10)>100||Alpha(broad,-10,0)!=255)throw new Exception("Wide cone angular sign");
        var spin=new SceneDecorBehaviour("rotate",90,0);
        var circular=spin.Write(SceneLighting2D.Write(entity with{Id=Guid.NewGuid()},radial));
        string directory=Path.Combine(Path.GetTempPath(),"forge-spot-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var world=EngineRuntimeService.StartScene(directory,[spin.Write(authored),circular],null,1,SceneMovementKeys.Default);
            world.SetPaused(true);
            var before=world.CaptureLights(world.CaptureSnapshot());
            if(before.Length!=2||before.Any(s=>s.RotationDegrees!=0))throw new Exception("Initial cone pose");
            for(int i=0;i<60;i++)world.Step();
            var after=world.CaptureLights(world.CaptureSnapshot());
            if(Math.Abs(after.Single(s=>s.Settings.ConeDegrees==90).RotationDegrees-90)>.01||
                after.Single(s=>s.Settings.ConeDegrees==360).RotationDegrees!=0)
                throw new Exception("Spotlight did not follow actual native rotation, or radial rotation invalidated cache");
        }
        finally{Directory.Delete(directory,true);}
        Console.WriteLine("2D spotlight: v1/v2, smooth angular mask and occlusion, wide cone, live native rotation and radial cache PASS");
    }

    private static Task VerifySpotlightRasterAndRuntimeAsync()
    {
        VerifyLightingRasterOptimization();
        VerifySpotlightRasterAndRuntime();
        return Task.CompletedTask;
    }

    /// <summary>Deterministic mask, actual authoring, validation, history, prefab and live world light overlay.</summary>
    private async Task<Guid> VerifyLightingAuthoringAsync(ForgeProjectManifest project)
    {
        VerifyLightingRasterOptimization();
        VerifySpotlightRasterAndRuntime();
        var mask = new LightMap2D();
        var view = new Rect(-320, -200, 640, 400);
        var white = new PointLight2D(120, 100, 0xFFFFFF, 0);
        if (mask.Get(view, 100, []) is not null) throw new Exception("Legacy scene had a lighting overlay");
        byte[] dark = mask.Get(view, 35, [])!;
        if (dark.Length != LightMap2D.Width * LightMap2D.Height * 4 || dark[3] is < 165 or > 167 ||
            dark[0] != 0 || !ReferenceEquals(dark, mask.Get(view, 35, []))) throw new Exception("Ambient intensity/cache");
        var sources = new LightSource2D[] { new(0, 0, white) };
        byte[] lit = mask.Get(view, 35, sources)!;
        int center = (LightMap2D.Height / 2 * LightMap2D.Width + LightMap2D.Width / 2) * 4;
        if (lit[center + 3] > 4 || lit[3] != dark[3] ||
            !ReferenceEquals(lit, mask.Get(view, 35, sources.ToArray())))
            throw new Exception("Smooth light falloff or stable cache");
        byte[] warm = mask.Get(view, 35, [new(0, 0, white with { Rgb = 0xFF8020, Tint = 60 })])!;
        if (warm[center] <= warm[center + 1] || warm[center + 1] <= warm[center + 2] ||
            warm[center + 3] is < 70 or > 83 || ReferenceEquals(warm, lit))
            throw new Exception("Colored light tint");
        if (mask.Get(view, 100, [new(0, 0, white)]) is not null) throw new Exception("Untinted full ambient should skip render pass");

        var baseline = _currentScene!;
        var source = ForgeSceneTransform2D.Write(CreateSceneEntity("Тёплый фонарь"), new ForgeTransform2D(0, -60, 0, 1, 1));
        var settings = new PointLight2D(200, 100, 0xFFB05A, 25);
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(source).ToArray() };
        RefreshHierarchy(source.Id);
        ForgeSceneEntity Current() => _currentScene!.Entities.Single(e => e.Id == source.Id);
        if (!ApplyAmbientLight.IsEnabled || !ApplyPointLight.IsEnabled || RemovePointLight.IsEnabled)
            throw new Exception("Initial light inspector");
        var initial = _currentScene;
        AmbientLightInput.Text = "101";
        OnAmbientLightClick(ApplyAmbientLight, new RoutedEventArgs());
        if (!ReferenceEquals(initial, _currentScene)) throw new Exception("Invalid ambient value accepted");
        AmbientLightInput.Text = "35";
        OnAmbientLightClick(ApplyAmbientLight, new RoutedEventArgs());
        var ambient = _currentScene!;
        if (SceneLighting2D.Ambient(ambient) != 35) throw new Exception("Ambient inspector setting");
        MoveHistory(false);
        if (SceneLighting2D.Ambient(_currentScene) != 100 || AmbientLightInput.Text != "100") throw new Exception("Ambient undo");
        MoveHistory(true);
        if (!ReferenceEquals(ambient, _currentScene) || AmbientLightInput.Text != "35") throw new Exception("Ambient redo");
        LightRadiusInput.Text = "15";
        OnPointLightClick(ApplyPointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Invalid light radius accepted");
        LightRadiusInput.Text = "200"; LightIntensityInput.Text = "100"; LightColorInput.Text = "#FFB05A"; LightTintInput.Text = "25";
        OnPointLightClick(ApplyPointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()) != settings || !RemovePointLight.IsEnabled ||
            !SceneCanvas.Children.OfType<Ellipse>().Any(e => Math.Abs(e.Width - 400 * _cameraZoom) < .001))
            throw new Exception("Light inspector authoring or visible radius");
        MoveHistory(false);
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Point light undo");
        MoveHistory(true);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Point light redo");
        LightConeInput.Text="9";OnPointLightClick(ApplyPointLight,new RoutedEventArgs());
        if(SceneLighting2D.Read(Current())!=settings)throw new Exception("Invalid authored cone accepted");
        LightConeInput.Text="90";OnPointLightClick(ApplyPointLight,new RoutedEventArgs());
        if(SceneLighting2D.Read(Current())!=(settings with{ConeDegrees=90})||
            !SceneCanvas.Children.OfType<Avalonia.Controls.Shapes.Line>().Any(line=>line.Name=="LightConeGuide"&&!line.IsHitTestVisible))
            throw new Exception("2D cone inspector or sector guide");
        MoveHistory(false);
        if(SceneLighting2D.Read(Current())!=settings||LightConeInput.Text!="360")throw new Exception("Cone undo");
        MoveHistory(true);
        if(LightConeInput.Text!="90")throw new Exception("Cone redo");
        LightConeInput.Text="360";OnPointLightClick(ApplyPointLight,new RoutedEventArgs());
        if(SceneLighting2D.Read(Current())!=settings)throw new Exception("Return to radial authoring");
        _fixedObjects.Add(source.Id);
        OnPointLightClick(RemovePointLight, new RoutedEventArgs());
        _fixedObjects.Remove(source.Id);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Protected light removed");
        OnPointLightClick(RemovePointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Light removal");
        MoveHistory(false);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Light removal undo");
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!;
        var prefab = await _projectService.CreatePrefabAsync(project, "PointLightPrefab", Current());
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (SceneLighting2D.Read(reloaded) != settings || SceneLighting2D.Read(instance) != settings || instance.Id == source.Id)
            throw new Exception("Light component serialization or prefab");
        try { SceneLighting2D.Write(Current(), settings with { Radius = 2001 }); throw new Exception("Invalid light write accepted"); }
        catch (InvalidDataException) { }
        try { SceneLighting2D.Ambient(_currentScene! with { Settings = new(_currentScene!.Settings) { [SceneLighting2D.AmbientKey] = "35" } }); throw new Exception("Text ambient accepted"); }
        catch (InvalidDataException) { }
        try { SceneLighting2D.Validate(Enumerable.Range(0, 17).Select(_ => Current() with { Id = Guid.NewGuid() })); throw new Exception("Too many lights accepted"); }
        catch (InvalidDataException) { }
        var invalid = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneLighting2D.TypeId
            ? c with { Data = new(c.Data) { ["radius"] = "200" } } : c).ToArray() };
        try { SceneLighting2D.Read(invalid); throw new Exception("Text radius accepted"); } catch (InvalidDataException) { }

        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world = EngineRuntimeService.StartScene(directory,
            [Current(), instance with { Enabled = false }], Current(), 180, "WASD", ambientLight: 35);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, new SceneCamera(source.Id, 1));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            var snapshot = world.CaptureSnapshot();
            if (world.CaptureLights(snapshot) is not [{ X: 0, Y: -60 }] || world.ShouldDrawRuntimeSprite(snapshot.Single()))
                throw new Exception("Light-only source marker or disabled source");
            preview.Render(snapshot);
            await Task.Delay(40);
            var image = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
            if (image.IsHitTestVisible || image.Source is not WriteableBitmap bitmap ||
                bitmap.PixelSize != new PixelSize(LightMap2D.Width, LightMap2D.Height))
                throw new Exception("Real Avalonia lighting overlay missing");
            world.SetMovementKey(3, true);
            for (int tick = 0; tick < 10; tick++) world.Step();
            world.SetMovementKey(3, false);
            var moved = world.CaptureSnapshot();
            if (world.CaptureLights(moved).Single().X < 25) throw new Exception("Point light did not follow live ECS pose");
            preview.Render(moved);
            await Task.Delay(40);
            var movedImage = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
            if (!ReferenceEquals(image, movedImage) || !ReferenceEquals(bitmap, movedImage.Source))
                throw new Exception("Light visual or bitmap was recreated per frame");
            CaptureTestWindow(preview, "light-mask-preview");
        }
        finally { preview.Close(); }
        Console.WriteLine("2D lighting: ambient/radial RGBA mask, color, cache, real inspector, history, prefab, strict limits, live ECS source and Avalonia pass PASS");
        return source.Id;
    }
}
