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
    /// <summary>Actual ready-light dialog and one reversible application, with the same mask on a neutral surface.</summary>
    private async Task VerifyReadyLightPresetsAsync(DirectoryInfo root)
    {
        static void Click(Avalonia.Controls.Button button)=>button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        static T Find<T>(Avalonia.Controls.Window window,string name) where T:Avalonia.Controls.Control=>
            window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        if(PointLightPresets.All.Count!=18||PointLightPresets.All.Any(p=>!p.Settings.IsValid)||
            PointLightPresets.All.Select(p=>p.Id).Distinct().Count()!=18||PointLightPresets.All.Select(p=>p.Settings).Distinct().Count()!=18)
            throw new Exception("Invalid ready light catalog.");
        var selected=PointLightPresets.All.Single(p=>p.Id=="flashlight");
        var project=await _projectService.CreateAsync(root.FullName,"Ready light preset");
        await ShowProjectAsync(project);
        var scene=_currentScene??throw new Exception("Missing ready light scene");
        var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Ready light fixture"},new ForgeTransform2D(0,0,45,1,1));
        var currentLight=PointLightPresets.All.Single(p=>p.Id=="night-lamp").Settings;
        entity=SceneLighting2D.Write(entity,currentLight);
        _currentScene=scene with{Entities=[entity]};
        RefreshHierarchy(entity.Id);
        var before=_currentScene;
        await Until(()=>ReadyPointLightButton.IsEnabled,"Ready light inspector unavailable.");
        Click(ReadyPointLightButton);
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="LightPresetWindow"),"Light preset picker missing.");
        var picker=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="LightPresetWindow");
        var list=Find<Avalonia.Controls.ListBox>(picker,"LightPresetList");
        var search=Find<TextBox>(picker,"LightPresetSearch");
        var apply=Find<Button>(picker,"LightPresetApply");
        var previewImage=Find<Image>(picker,"LightPresetPreview");
        search.Text="unavailable preset 012345";
        await Until(()=>list.ItemCount==0&&!apply.IsEnabled&&previewImage.Source is null,"Stale light preview after empty search.");
        search.Text=selected.Id;
        await Until(()=>list.ItemCount==1&&Equals(list.SelectedItem,selected)&&apply.IsEnabled&&previewImage.Source is not null&&
            Find<Avalonia.Controls.TextBlock>(picker,"LightPresetDetails").Text!.Contains("38"),"Exact cone preview missing.");
        if(!apply.Classes.Contains("primary")||
            Find<Image>(picker,"LightPresetCurrentPreview").Source is null||
            !Find<TextBlock>(picker,"LightPresetCurrentDetails").Text!.Contains(currentLight.Radius.ToString()))
            throw new Exception("Light preset current comparison or primary action missing.");
        var favorite=Find<Button>(picker,"LightPresetFavorite");var favoriteOnly=Find<CheckBox>(picker,"LightPresetFavoritesOnly");
        bool wasFavorite=ReadyMediaBookmarks.Light.Contains(selected.Id);
        if(!wasFavorite)Click(favorite);
        favoriteOnly.IsChecked=true;
        await Until(()=>list.ItemCount==1&&Equals(list.SelectedItem,selected),"Favorite light filter lost selected preset.");
        await Task.Delay(80);CaptureTestWindow(picker,"studio-light-preset");
        if(!wasFavorite&&ReadyMediaBookmarks.Light.Contains(selected.Id))ReadyMediaBookmarks.Light.Toggle(selected.Id);
        Click(Find<Avalonia.Controls.Button>(picker,"LightPresetCancel"));
        await Until(()=>!picker.IsVisible,"Light preset cancellation failed.");
        if(!ReferenceEquals(before,_currentScene))throw new Exception("Cancelled ready light changed the scene.");
        Click(ReadyPointLightButton);
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="LightPresetWindow"),"Light preset picker did not reopen.");
        picker=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="LightPresetWindow");
        Find<Avalonia.Controls.ListBox>(picker,"LightPresetList").SelectedItem=selected;
        Click(Find<Avalonia.Controls.Button>(picker,"LightPresetApply"));
        await Until(()=>!picker.IsVisible&&SceneLighting2D.Read(_currentScene!.Entities.Single())==selected.Settings,"Ready light did not apply exact component.");
        if(ForgeSceneTransform2D.Read(_currentScene!.Entities.Single())!=ForgeSceneTransform2D.Read(entity))throw new Exception("Ready light changed object pose.");
        MoveHistory(false);
        if(!ReferenceEquals(before,_currentScene))throw new Exception("Ready light was not one Undo.");
    }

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
        VerifyShadowRayParity();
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
                double angular = 1;
                if (s.ConeDegrees < 360 && (dx * dx + dy * dy) > 0)
                {
                    double angle = source.RotationDegrees % 360 * Math.PI / 180;
                    double half = s.ConeDegrees * Math.PI / 360;
                    double outer = Math.Cos(half), inner = Math.Cos(half * .8);
                    double cosine = (dx * Math.Cos(angle) + dy * Math.Sin(angle)) / Math.Sqrt(dx * dx + dy * dy);
                    if (cosine <= outer) continue;
                    if (cosine < inner)
                    {
                        double t = (cosine - outer) / (inner - outer);
                        angular = t * t * (3 - 2 * t);
                    }
                }
                bool shadow = false;
                foreach (var blocker in blockers[i]) if (ReferenceShadowBlocks(blocker, wx, wy)) { shadow = true; break; }
                if (shadow) continue;
                double strength = fall * fall * s.Intensity / 100;
                if (s.ConeDegrees < 360) strength *= angular;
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

    /// <summary>Original ray predicate, retained independently of the production hot path for exact parity.</summary>
    private static bool ReferenceShadowBlocks(ShadowRayBox2D ray, double worldX, double worldY)
    {
        var box = ray.Box;
        var (x, y) = box.Local(worldX, worldY);
        if (box.Contains(x, y)) return false;
        if (Math.Min(x, ray.SourceX) >= box.HalfWidth || Math.Max(x, ray.SourceX) <= -box.HalfWidth ||
            Math.Min(y, ray.SourceY) >= box.HalfHeight || Math.Max(y, ray.SourceY) <= -box.HalfHeight) return false;
        double enter = 0, exit = 1;
        static bool Clip(double origin, double direction, double half, ref double enter, ref double exit)
        {
            if (Math.Abs(direction) < 1e-12) return Math.Abs(origin) < half;
            double a = (-half - origin) / direction, b = (half - origin) / direction;
            if (a > b) (a, b) = (b, a);
            enter = Math.Max(enter, a); exit = Math.Min(exit, b);
            return enter < exit;
        }
        return Clip(ray.SourceX, x - ray.SourceX, box.HalfWidth, ref enter, ref exit) &&
            Clip(ray.SourceY, y - ray.SourceY, box.HalfHeight, ref enter, ref exit) && enter < exit - 1e-9;
    }

    /// <summary>Exact old/new segment parity on dense signed, rotated, tangent, inside and non-finite projections.</summary>
    private static void VerifyShadowRayParity()
    {
        var random = new Random(5317);
        for (int i = 0; i < 128; i++)
        {
            double angle = (i % 7 == 0 ? 0 : random.Next(-180, 181)) * Math.PI / 180;
            var box = new ShadowCaster2D(random.Next(-500, 501), random.Next(-500, 501),
                random.Next(2, 101), random.Next(2, 101), Math.Cos(angle), Math.Sin(angle));
            double sx = (i % 4 == 0 ? box.HalfWidth : random.Next(-500, 501));
            double sy = (i % 5 == 0 ? -box.HalfHeight : random.Next(-500, 501));
            var ray = new ShadowRayBox2D(box, sx, sy);
            void Check(double x, double y)
            {
                if (ray.Blocks(x, y) != ReferenceShadowBlocks(ray, x, y))
                    throw new Exception("Shadow ray predicate changed.");
            }
            for (int n = 0; n < 128; n++) Check(random.Next(-1000, 1001), random.Next(-1000, 1001));
            foreach (double x in new[] { -box.HalfWidth, box.HalfWidth, 0, sx })
            foreach (double y in new[] { -box.HalfHeight, box.HalfHeight, 0, sy })
                Check(box.X + x * box.Cos - y * box.Sin, box.Y + x * box.Sin + y * box.Cos);
            Check(double.PositiveInfinity, 0); Check(double.NaN, 0);
            Check(double.MaxValue, -double.MaxValue);
        }
        var map = new LightMap2D();
        var blockers = ShadowWorkloadCasters(false);
        var lights = ShadowWorkloadLights(false, true);
        foreach (int ambient in new[] { 0, 35, 100 })
        {
            var view = new Rect(-430 + ambient * .25, -255, 860, 510);
            var expected = ReferenceLightRaster(view, ambient, lights, blockers);
            if (expected is null || !expected.SequenceEqual(map.Get(view, ambient, lights, blockers)!))
                throw new Exception("Dense mixed radial/cone raster changed RGBA bytes.");
        }
        Console.WriteLine("Shadow rays: exact legacy segment predicate and dense radial/cone RGBA PASS");
    }

    /// <summary>Deterministic warehouse-like arrangement of authored rotated walls, or a dense early-hit control.</summary>
    private static ShadowCaster2D[] ShadowWorkloadCasters(bool dense)
    {
        var random = new Random(1221);
        return Enumerable.Range(0, SceneShadow2D.Limit).Select(i =>
        {
            double angle = (dense ? 0 : random.Next(-60, 61)) * Math.PI / 180;
            return dense ? new ShadowCaster2D(10 + (i % 4) * 4, -16 + (i / 4) * 4, 4, 50, 1, 0)
                : new ShadowCaster2D(-350 + (i % 8) * 100, -170 + (i / 8) * 110, 14, 30, Math.Cos(angle), Math.Sin(angle));
        }).ToArray();
    }

    /// <summary>Eight overlapping lamps in a large room; a one-light dense control and mixed cone workload.</summary>
    private static LightSource2D[] ShadowWorkloadLights(bool dense, bool cones = false) => dense
        ? [new(-100, 0, new(400, 85, 0xFFC080, 30))]
        : Enumerable.Range(0, 8).Select(i => new LightSource2D(-300 + (i % 4) * 200,
            -130 + (i / 4) * 270, new(420, 85, 0xFFC080, 30, cones && i % 2 == 0 ? 65 : 360),
            cones && i % 2 == 0 ? i * 60 : 0)).ToArray();

    /// <summary>Opt-in workload for the actual F5 software viewport, using a moving native ECS camera and decoded shared sprites.</summary>
    private static void BenchmarkShadowF5()
    {
        VerifyLightingRasterOptimization();
        const int frames = 40, trials = 5;
        foreach (var (name, dense, cones, shadowCount) in new[]
        {
            ("warehouse", false, false, 32), ("mixed-cones", false, true, 32),
            ("dense-early-hit", true, false, 32), ("two-casters", false, false, 2),
            ("no-casters", false, false, 0)
        })
        {
            string directory = Path.Combine(Path.GetTempPath(), "forge-shadow-f5-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites"));
            try
            {
                using var sprite = new SkiaSharp.SKBitmap(16, 16);
                sprite.Erase(new SkiaSharp.SKColor(75, 120, 144));
                using var data = sprite.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                string asset = GeneratedSpriteFile.Create(directory, "workload", data);
                int nextId = 0;
                ForgeSceneEntity Object(string title, double x, double y, double rotation, double sx = 1, double sy = 1,
                    bool image = true)
                {
                    var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity
                    {
                        Id = new Guid(++nextId, 0, 0, new byte[8]), Name = title, Enabled = true
                    }, new ForgeTransform2D(x, y, rotation, sx, sy));
                    return image ? ForgeSceneSprite2D.Write(entity, asset) : entity;
                }
                var actor = Object("Camera actor", 0, 0, 0, .4, .4);
                var objects = new List<ForgeSceneEntity> { actor };
                for (int n = 0; n < 240; n++)
                    objects.Add(Object("Room prop", -1100 + (n % 20) * 112, -650 + n / 20 * 112,
                        (n % 7) * 13, .55, .55));
                foreach (var box in ShadowWorkloadCasters(dense).Take(shadowCount))
                    objects.Add(SceneShadow2D.Write(Object("Wall", box.X, box.Y,
                        Math.Atan2(box.Sin, box.Cos) * 180 / Math.PI, box.HalfWidth / 32, box.HalfHeight / 32),
                        new ShadowBox2D(64, 64)));
                foreach (var light in ShadowWorkloadLights(dense, cones))
                    objects.Add(SceneLighting2D.Write(Object("Lamp", light.X, light.Y, light.RotationDegrees, image: false), light.Settings));
                using var world = EngineRuntimeService.StartScene(directory, objects.ToArray(), actor, 120,
                    SceneMovementKeys.Default, ambientLight: 35);
                world.SetPaused(true);
                var preview = new RuntimePreviewWindow(directory, world, new SceneCamera(actor.Id, 1));
                preview.Show();
                try
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    // The world advances manually; use the same running-view frame preparation as F5.
                    preview.SetPlaybackState(false);
                    world.SetPreviewFocus(true);
                    preview.Render(world.CaptureSnapshot());
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    // Read the real retentive overlay's pixels, using the exact same camera/view as Render().
                    byte[] CheckOverlay(IReadOnlyList<RuntimeEntitySnapshot> snapshot, bool oracle)
                    {
                        var overlay = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
                        if (overlay.Source is not WriteableBitmap mask || overlay.Width < 100 || overlay.Height < 100 ||
                            preview.IsNativeRendererVisible || !preview.FollowingCamera)
                            throw new Exception("Actual F5 software viewport was not prepared.");
                        byte[] bytes = new byte[LightMap2D.Width * LightMap2D.Height * 4];
                        using (var buffer = mask.Lock())
                            for (int y = 0; y < LightMap2D.Height; y++)
                                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(buffer.Address, y * buffer.RowBytes),
                                    bytes, y * LightMap2D.Width * 4, LightMap2D.Width * 4);
                        if (oracle)
                        {
                            var c = preview.CameraCenter;
                            double z = preview.CameraZoom;
                            var view = new Rect(c.X - overlay.Width / (2 * z), c.Y - overlay.Height / (2 * z),
                                overlay.Width / z, overlay.Height / z);
                            byte[] expected = ReferenceLightRaster(view, 35, world.CaptureLights(snapshot), world.CaptureShadowCasters(snapshot))!;
                            for (int p = 0; p < bytes.Length; p += 4)
                            {
                                int alpha = expected[p + 3];
                                if (bytes[p] != (expected[p + 2] * alpha + 127) / 255 ||
                                    bytes[p + 1] != (expected[p + 1] * alpha + 127) / 255 ||
                                    bytes[p + 2] != (expected[p] * alpha + 127) / 255 || bytes[p + 3] != alpha)
                                    throw new Exception("F5 overlay BGRA changed relative to the legacy ray/raster oracle.");
                            }
                        }
                        return bytes;
                    }
                    ulong hash = 14695981039346656037UL;
                    void AddHash(byte[] bytes) { foreach (byte value in bytes) hash = unchecked((hash ^ value) * 1099511628211UL); }
                    (double Update, double View, long Alloc) Run(bool check)
                    {
                        long update = 0, view = 0, allocated = 0;
                        var origin = preview.CameraCenter;
                        for (int f = 0; f < frames; f++)
                        {
                            world.SetMovementKey(3, f < frames / 2);
                            world.SetMovementKey(1, f >= frames / 2);
                            long a = System.Diagnostics.Stopwatch.GetTimestamp();
                            world.Step();
                            var snapshot = world.CaptureSnapshot();
                            long b = System.Diagnostics.Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
                            preview.Render(snapshot, 1.0 / 60, frameTick: true, frameTimestamp: b);
                            long c = System.Diagnostics.Stopwatch.GetTimestamp();
                            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                            update += b - a; view += c - b;
                            if (check)
                            {
                                if (f == frames / 2 - 1 && Math.Abs(preview.CameraCenter.X - origin.X) < 20)
                                    throw new Exception("Benchmark camera did not move with the actual native actor.");
                                AddHash(CheckOverlay(snapshot, f == 0 || f == frames / 2 || f == frames - 1));
                            }
                        }
                        world.SetMovementKey(3, false); world.SetMovementKey(1, false);
                        double scale = 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
                        return (update * scale, view * scale, allocated / frames);
                    }
                    var start = preview.CameraCenter;
                    Run(true);
                    if (Math.Abs(preview.CameraCenter.X - start.X) > .001)
                        throw new Exception("Camera benchmark movement did not return to the start.");
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    // Render actual Avalonia content through Skia, outside the CPU preparation timings.
                    var image = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
                    using (var raster = new RenderTargetBitmap(new PixelSize((int)image.Width, (int)image.Height)))
                    {
                        raster.Render(image);
                        using var stream = new MemoryStream();
                        raster.Save(stream, new PngBitmapEncoderOptions());
                        using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
                        if (pixels is null || pixels.Width < 100 || pixels.Height < 100 || !pixels.Bytes.Any(b => b != 0))
                            throw new Exception("Software Skia overlay raster missing.");
                        AddHash(pixels.Bytes);
                    }
                    for (int n = 0; n < 3; n++) { Run(false); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                    var samples = new (double Update, double View, long Alloc)[trials];
                    for (int n = 0; n < trials; n++)
                    {
                        samples[n] = Run(false);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    }
                    Console.WriteLine(FormattableString.Invariant($"{name}: {objects.Count} entities, {image.Width:F0}x{image.Height:F0} viewport, {frames} frames, checksum {hash:X16}; update+snapshot {samples.Select(x => x.Update).Order().ElementAt(trials / 2):F3} ms; software view {samples.Select(x => x.View).Order().ElementAt(trials / 2):F3} ms; view alloc {samples.Select(x => x.Alloc).Order().ElementAt(trials / 2)} B/frame"));
                }
                finally { preview.Close(); }
            }
            finally { Directory.Delete(directory, true); }
        }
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
