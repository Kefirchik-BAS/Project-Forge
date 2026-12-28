using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Preserve the previous path grammar on this OS, including both separators and UTF-8 limits.</summary>
    private static void VerifySpritePathGrammar()
    {
        static bool OriginalSpritePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var normalized = path.Replace('\\', '/');
            if (!normalized.StartsWith("Assets/Sprites/", StringComparison.Ordinal) ||
                normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(':') ||
                normalized.Split('/').Any(s => s is "" or "." or "..")) return false;
            var extension = Path.GetExtension(normalized);
            return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
        }
        static bool OriginalFramePath(string? path) =>
            path is not null && !path.Contains('\\') && !path.Contains('\0') &&
            path.Split('/').Length == 3 && System.Text.Encoding.UTF8.GetByteCount(path) <= 512 &&
            OriginalSpritePath(path);
        static void Check(string? path)
        {
            if (ForgeSceneSprite2D.IsValidAssetPath(path) != OriginalSpritePath(path) ||
                SceneSpriteAnimation.IsFramePath(path) != OriginalFramePath(path))
                throw new Exception("Sprite path grammar changed.");
        }
        foreach (var prefix in new[] { "Assets/Sprites/", "Assets\\Sprites\\", "/Assets/Sprites/", "assets/Sprites/", "" })
            foreach (var segment in new[] { "", ".", "..", "a", "x:y", " x", "x ", "猫", "\0", "a/b", "a\\b" })
                foreach (var suffix in new[] { "", ".png", ".JPG", ".JpEg", ".png.", ".png ", "/x.png", "\\x.png", "/../x.png" })
                    Check(prefix + segment + suffix);
        foreach (int length in new[] { 494, 495, 496, 497, 498, 499, 500, 512 })
        {
            Check("Assets/Sprites/" + new string('a', length) + ".png");
            Check("Assets/Sprites/" + new string('猫', length / 3) + ".png");
        }
        Check(null); Check(""); Check(" \t");
    }

    /// <summary>Exact eviction order, byte/entry limits, and current/previous frame protection under multiple removals.</summary>
    private static void VerifyTintEvictionOrder()
    {
        using var pixel = new WriteableBitmap(new PixelSize(1, 1), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var large = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using (var cache = new SpriteTintCache(1024, 4))
        {
            var first = cache.Get(pixel, 1); var second = cache.Get(pixel, 2);
            cache.BeginFrame(retainPrevious: true);
            var third = cache.Get(pixel, 3); var fourth = cache.Get(pixel, 4);
            if (first is null || second is null || third is null || fourth is null || cache.Get(pixel, 5) is not null)
                throw new Exception("Tint cache failed to protect attached prior and current frames.");
            cache.EndFrame();
            var fifth = cache.Get(pixel, 5);
            // Oldest eligible dictionary entry (first) is evicted, while the other eligible
            // entry and current-frame derivatives retain their exact identities.
            if (fifth is null || cache.Count != 4 || !ReferenceEquals(second, cache.Get(pixel, 2)) ||
                !ReferenceEquals(third, cache.Get(pixel, 3)) || !ReferenceEquals(fourth, cache.Get(pixel, 4)) ||
                cache.Get(pixel, 1) is not null)
                throw new Exception("Tint single eviction order or current-frame protection changed.");
        }
        using (var cache = new SpriteTintCache(20, 8))
        {
            var first = cache.Get(pixel, 1);
            for (int color = 2; color <= 5; color++)
                if (cache.Get(pixel, color) is null) throw new Exception("Tint byte budget rejected a fitting entry.");
            cache.BeginFrame();
            if (!ReferenceEquals(first, cache.Get(pixel, 1)) || cache.Get(large, 0x204080) is null || cache.Count != 2 ||
                !ReferenceEquals(first, cache.Get(pixel, 1)) || cache.Get(pixel, 2) is not null)
                throw new Exception("Tint multiple eviction or byte-budget protection changed.");
            cache.RemoveSource(large);
            if (cache.Count != 1 || !ReferenceEquals(first, cache.Get(pixel, 1)))
                throw new Exception("Tint source invalidation changed unrelated entry.");
        }
        Console.WriteLine("Tint eviction: exact eligible order, byte/entry budgets, current/attached prior protection and source invalidation PASS");
    }

    /// <summary>Real timer-driven graph tint churn in native F5, exact snapshots/visuals/pixels, steady cache and small controls.</summary>
    private static void BenchmarkTintCacheF5()
    {
        VerifyTintEvictionOrder();
        const int frames = 40, trials = 5, rgbStart = 0x102030, increment = 0x101;
        foreach (var (name, changing, stable) in new[]
        {
            ("small-churn", 8, 8), ("dense-churn", 120, 120), ("dense-hit", 0, 240)
        })
        {
            string directory = Path.Combine(Path.GetTempPath(), "forge-tint-f5-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites"));
            try
            {
                using var sprite = new SKBitmap(8, 8);
                sprite.Erase(SKColors.White);
                for (int x = 0; x < 8; x++) sprite.SetPixel(x, 0, SKColors.Transparent);
                using var data = sprite.Encode(SKEncodedImageFormat.Png, 100);
                string asset = GeneratedSpriteFile.Create(directory, "tint-workload", data);
                string path = Path.Combine(directory, asset); byte[] originalAsset = File.ReadAllBytes(path);
                var actor = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                    { Id = new Guid(1, 0, 0, new byte[8]), Name = "Actor", Enabled = true },
                    new ForgeTransform2D(0, 0, 0, .35, .35)), asset);
                var objects = new List<ForgeSceneEntity> { actor };
                int count = changing + stable, columns = count == 16 ? 4 : 24, rows = count / columns;
                for (int n = 0; n < count; n++)
                {
                    var transform = new ForgeTransform2D((n % columns - (columns - 1) / 2.0) * 34,
                        (n / columns - (rows - 1) / 2.0) * 35, n % 5 * 9, .28, .28);
                    var entity = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                    { Id = new Guid(n + 2, 0, 0, new byte[8]), Name = "Colored prop " + n, Enabled = true }, transform), asset);
                    if (n % 3 == 0) entity = SceneSpriteRegion.Write(entity, new TileSourceRect(n % 2 * 4, 0, 4, 8));
                    int color = n < changing ? 0x010000 + n : 0xF00000 + (n - changing) * 0x102;
                    objects.Add(new SceneSpritePresentation(n % 4 == 0 ? 75 : 100, 100, 100, RenderLayer: n % 3,
                        MirrorFlags: n % 4, TintRgb: color).Write(entity));
                }
                CompiledGraph? graph = null;
                Dictionary<Guid,int>? nodeOrder = null;
                if (changing != 0)
                {
                    var eligible = objects.Select(e => e.Id).ToHashSet();
                    var draft = SceneGraphDraft.Create("Tint workload", [], sceneEntities: eligible);
                    var variable = draft.AddVariable("RGB", rgbStart);
                    var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 200);
                    draft.SetProperties(timer, "", null, 1, repeat: true);
                    Guid previous = timer;
                    for (int n = 0; n < changing; n++)
                    {
                        var add = draft.AddNode(GraphNodeTypes.AddInt, (n % 10) * 180 + 200, (n / 10) * 120 + 200);
                        draft.SetProperties(add, "", variable, increment);
                        var tint = draft.AddNode(GraphNodeTypes.SetTint, (n % 10) * 180 + 250, (n / 10) * 120 + 225);
                        draft.SetProperties(tint, "", objects[n + 1].Id, 0, operandVariable: variable);
                        draft.Connect(previous, "out", add); draft.Connect(add, "out", tint); previous = tint;
                    }
                    draft.Connect(previous, "out", draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id);
                    graph = GraphCompiler.Compile(draft.Document, sceneEntities: eligible);
                    nodeOrder = draft.Document.Nodes.Select((node, index) => (node.Id, index)).ToDictionary(x => x.Id, x => x.index);
                }
                using var world = EngineRuntimeService.StartScene(directory, objects.ToArray(), actor, 120, "WASD", graph: graph);
                world.SetPaused(true);
                var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
                preview.Show();
                try
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    preview.SetPlaybackState(false); world.SetPreviewFocus(true);
                    var initial = world.CaptureSnapshot(); var savedInitial = initial.ToArray();
                    preview.Render(initial); Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    var actorMarker = preview.GetVisualDescendants().OfType<Border>().Single(c => Equals(c.Tag, actor.Id));
                    var canvas = (Canvas)actorMarker.Parent!;
                    if (canvas.Bounds.Width < 100 || canvas.Bounds.Height < 100 || preview.IsNativeRendererVisible)
                        throw new Exception("Actual software viewport not prepared.");
                    var markers = canvas.Children.OfType<Border>().Where(c => c.Tag is Guid).ToDictionary(c => (Guid)c.Tag!);
                    if (markers.Count != objects.Count || markers.Values.Any(c => c.Child is not Image { Source: not null }))
                        throw new Exception("Tint fixture must retain all visible sprite images.");
                    var images = markers.ToDictionary(p => p.Key, p => (Image)p.Value.Child!);
                    Bitmap ImageBitmap(Image image) => image.Source switch
                    {
                        Bitmap bitmap => bitmap,
                        CroppedBitmap { Source: Bitmap bitmap } => bitmap,
                        _ => throw new Exception("Tint derivative bitmap missing.")
                    };
                    var previousImages = images.ToDictionary(p => p.Key, p => ImageBitmap(p.Value));
                    int tick = 0;
                    ulong hash = 14695981039346656037UL;
                    void Add(byte[] bytes) { foreach (byte value in bytes) hash = unchecked((hash ^ value) * 1099511628211UL); }
                    void CheckFrame(IReadOnlyList<RuntimeEntitySnapshot> snapshot, bool raster)
                    {
                        if (world.InspectLogic()?.Error is not null || !initial.SequenceEqual(savedInitial))
                            throw new Exception("Graph error or previously published snapshot changed.");
                        for (int n = 0; n < count; n++)
                        {
                            var row = snapshot[n + 1];
                            int expected = n < changing ? rgbStart + increment * ((tick - 1) * changing + n + 1) : 0xF00000 + (n - changing) * 0x102;
                            if (row.Id != objects[n + 1].Id || row.Presentation?.TintRgb != expected || row.Transform != savedInitial[n + 1].Transform)
                                throw new Exception("Real timer-driven tint or static snapshot changed unexpectedly.");
                            var image = images[row.Id]; var bitmap = ImageBitmap(image);
                            if (!ReferenceEquals(markers[row.Id].Child, image) ||
                                (n < changing ? ReferenceEquals(previousImages[row.Id], bitmap) : !ReferenceEquals(previousImages[row.Id], bitmap)))
                                throw new Exception("Tint cache hit/miss or retained image identity changed.");
                            previousImages[row.Id] = bitmap;
                            Add(row.Id.ToByteArray()); Add(BitConverter.GetBytes(expected));
                            if (raster && (n == 0 || n == changing - 1 || n == count - 1))
                            {
                                using var png = new MemoryStream(); bitmap.Save(png, new PngBitmapEncoderOptions());
                                using var pixels = SKBitmap.Decode(png.ToArray());
                                if (pixels.GetPixel(4, 4) != new SKColor((byte)(expected >> 16), (byte)(expected >> 8), (byte)expected))
                                    throw new Exception("Actual tint raster pixel changed.");
                            }
                        }
                        var actualOrder = canvas.Children.OfType<Border>().Where(c => c.Tag is Guid).ToArray();
                        if (!actualOrder.Select(c => (Guid)c.Tag!).SequenceEqual(world.DrawOrder(snapshot).Select(row => row.Id)) ||
                            actualOrder.Any(c => !ReferenceEquals(markers[(Guid)c.Tag!], c)))
                            throw new Exception("Actual F5 painter order or retained marker changed.");
                        if (!raster) return;
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        using var bitmapCanvas = new RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
                        bitmapCanvas.Render(canvas); using var stream = new MemoryStream();
                        bitmapCanvas.Save(stream, new PngBitmapEncoderOptions()); using var output = SKBitmap.Decode(stream.ToArray());
                        if (output is null || output.Pixels.Distinct().Take(5).Count() < 5) throw new Exception("Actual Skia canvas raster missing.");
                        Add(output.Bytes);
                    }
                    (double Update, double View, long UpdateAlloc, long Alloc) Run(bool check)
                    {
                        long update = 0, view = 0, allocated = 0, updateAllocated = 0;
                        for (int f = 0; f < frames; f++)
                        {
                            world.SetMovementKey(3, f < frames / 2); world.SetMovementKey(1, f >= frames / 2);
                            long beforeUpdate = GC.GetAllocatedBytesForCurrentThread(), a = System.Diagnostics.Stopwatch.GetTimestamp();
                            world.Step(); tick++; var snapshot = world.CaptureSnapshot();
                            long b = System.Diagnostics.Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
                            updateAllocated += before - beforeUpdate;
                            preview.Render(snapshot, 1.0 / 60, frameTick: true, frameTimestamp: b);
                            long end = System.Diagnostics.Stopwatch.GetTimestamp();
                            allocated += GC.GetAllocatedBytesForCurrentThread() - before; update += b - a; view += end - b;
                            if (check) CheckFrame(snapshot, f == 0 || f == frames / 2 || f == frames - 1);
                        }
                        world.SetMovementKey(3, false); world.SetMovementKey(1, false);
                        double scale = 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
                        return (update * scale, view * scale, updateAllocated / frames, allocated / frames);
                    }
                    Run(true);
                    for (int n = 0; n < 3; n++) { Run(false); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                    var samples = new (double Update, double View, long UpdateAlloc, long Alloc)[trials];
                    for (int n = 0; n < trials; n++) { samples[n] = Run(false); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                    if (!initial.SequenceEqual(savedInitial) || world.InspectLogic()?.Error is not null || !originalAsset.SequenceEqual(File.ReadAllBytes(path)))
                        throw new Exception("Previous snapshot or authored asset changed during tint workload.");
                    Console.WriteLine(FormattableString.Invariant($"{name}: {objects.Count} visible entities, {changing} real graph tints/tick, {canvas.Bounds.Width:F0}x{canvas.Bounds.Height:F0}, checksum {hash:X16}; update+snapshot {samples.Select(x => x.Update).Order().ElementAt(trials / 2):F3} ms; update alloc {samples.Select(x => x.UpdateAlloc).Order().ElementAt(trials / 2)} B/frame; software view {samples.Select(x => x.View).Order().ElementAt(trials / 2):F3} ms; view alloc {samples.Select(x => x.Alloc).Order().ElementAt(trials / 2)} B/frame"));
                    if (graph is not null)
                    {
                        const int events = 200;
                        var verifier = graph.Instantiate(); verifier.Start();
                        GraphDispatchResult Fire(GraphInstance instance) => instance.FireTimer(instance.AdvanceTimerTick().Single(), GraphCompiler.MaxNodes);
                        var first = Fire(verifier); var savedTrace = first.Trace.ToArray(); var savedCommands = first.Commands.ToArray();
                        var second = Fire(verifier);
                        if (first.Trace.Length != changing * 2 + 2 || first.Commands.Length != changing ||
                            !first.Trace.SequenceEqual(savedTrace) || !first.Commands.SequenceEqual(savedCommands) ||
                            ReferenceEquals(first.Trace, second.Trace) || ReferenceEquals(first.Commands, second.Commands) ||
                            !first.Trace.SequenceEqual(second.Trace)) throw new Exception("Graph dispatch trace/commands or previous result changed.");
                        ulong traceHash = 14695981039346656037UL;
                        void Mix(uint item) => traceHash = unchecked((traceHash ^ item) * 1099511628211UL);
                        foreach (var result in new[] { first, second })
                        {
                            foreach (var node in result.Trace) Mix((uint)nodeOrder![node]);
                            foreach (var command in result.Commands) { Mix((uint)command.Kind); Mix((uint)command.Value); Mix((uint)command.EntityId!.Value.GetHashCode()); }
                        }
                        (double Ms, long Alloc) DispatchRun()
                        {
                            var instance = graph.Instantiate(); instance.Start();
                            long bytes = GC.GetAllocatedBytesForCurrentThread(), begin = System.Diagnostics.Stopwatch.GetTimestamp();
                            int traces = 0;
                            for (int n = 0; n < events; n++) traces += Fire(instance).Trace.Length;
                            long finish = System.Diagnostics.Stopwatch.GetTimestamp(), allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                            if (traces != events * first.Trace.Length) throw new Exception("Measured dispatch trace length changed.");
                            return ((finish - begin) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / events, allocated / events);
                        }
                        for (int n = 0; n < 3; n++) _ = DispatchRun();
                        var graphSamples = Enumerable.Range(0, trials).Select(_ => DispatchRun()).ToArray();
                        Console.WriteLine(FormattableString.Invariant($"{name}: graph-only {first.Trace.Length} trace nodes, checksum {traceHash:X16}; dispatch {graphSamples.Select(x => x.Ms).Order().ElementAt(trials / 2):F6} ms/event; dispatch alloc {graphSamples.Select(x => x.Alloc).Order().ElementAt(trials / 2)} B/event"));
                    }
                }
                finally { preview.Close(); }
            }
            finally { Directory.Delete(directory, true); }
        }
        Console.WriteLine("Actual native F5 graph tint: exact live colors, previous snapshot, retained markers/images and Skia pixels PASS");
    }

    /// <summary>Managed diagnostic payload uses the exact v1.15 layouts and recomputes only cube vertices.</summary>
    private static void VerifyGpuMeshDemo()
    {
        if (System.Runtime.InteropServices.Marshal.SizeOf<ForgeCamera3D>() != 56 ||
            System.Runtime.InteropServices.Marshal.SizeOf<ForgeMeshVertex3D>() != 16)
            throw new Exception("GPU mesh interop layout");
        var demo = new GpuMeshDemo();
        var original=demo.Vertices.ToArray();
        if (demo.Camera.Size!=56 || demo.Camera.UpY!=1 || demo.Vertices.Length!=192 ||
            demo.Indices.Length!=288 || demo.Indices.Any(i=>i>=demo.Vertices.Length) ||
            demo.Vertices.Any(v=>(v.Rgba&255)!=255)) throw new Exception("GPU demo mesh data");
        demo.Update(1);
        if (demo.Vertices.Take(48).Select(v=>(v.X,v.Y,v.Z)).SequenceEqual(original.Take(48).Select(v=>(v.X,v.Y,v.Z))) ||
            !demo.Vertices.Skip(48).SequenceEqual(original.Skip(48)) ||
            !demo.Vertices.Select(v=>v.Rgba).SequenceEqual(original.Select(v=>v.Rgba)))
            throw new Exception("GPU demo mesh rotation or stationary floor");
        demo.Update(0);
        if (!demo.Vertices.SequenceEqual(original)) throw new Exception("GPU demo transform accumulation");
    }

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

    /// <summary>Real library modal and tools retain a precise atlas cell without modifying source files or other cells.</summary>
    private async Task VerifyRegionAuthoringAsync(ForgeProjectManifest project, Guid animationId)
    {
        const string asset = SpriteRegionTestAsset;
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var path = Path.Combine(directory, asset);
        byte[] source = File.ReadAllBytes(path);
        var left = new TileSourceRect(0, 0, 8, 16);
        var right = new TileSourceRect(8, 0, 8, 16);
        var baseline = _currentScene!;
        var oldStep = _gridStep;
        var oldCollider = StampColliderInput.IsChecked;
        _gridStep = 64;
        Point At(double x, double y) => ScreenCenter(new ForgeTransform2D(x, y, 0, 1, 1));
        ForgeSceneEntity[] Added() => _currentScene!.Entities.Skip(baseline.Entities.Length).ToArray();
        void UndoToBaseline()
        {
            CancelSpritePlacement();
            for (int i = 0; i < 16 && !ReferenceEquals(_currentScene, baseline); i++) MoveHistory(false);
            if (!ReferenceEquals(_currentScene, baseline)) throw new Exception("Atlas tools could not undo to baseline");
        }

        RefreshSpriteAssets(asset);
        if (!SelectLibraryRegionButton.IsEnabled || ClearLibraryRegionButton.IsEnabled ||
            PreviousLibraryRegionButton.IsEnabled || NextLibraryRegionButton.IsEnabled)
            throw new Exception("Initial library region controls");
        SelectLibraryRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(80);
        var dialog = OwnedWindows.OfType<TileAtlasWindow>().Single();
        try
        {
            dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "TileAtlasRows").Text = "1";
            await Task.Delay(60);
            var view = dialog.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "TileAtlasPreview");
            double side = Math.Min(view.Bounds.Width, view.Bounds.Height);
            var pos = view.TranslatePoint(new Point((view.Bounds.Width - side) / 2 + side * .75,
                view.Bounds.Height / 2), dialog) ?? throw new Exception("Library atlas preview geometry");
            var pointer = new Pointer(54, PointerType.Mouse, true);
            view.RaiseEvent(new PointerPressedEventArgs(view, pointer, dialog, pos, 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            dialog.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "TileAtlasSelectRegion")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
        }
        finally { if (dialog.IsVisible) dialog.Close(null); }
        if (_assetRegion != right || SpriteAssetPreview.Source is not CroppedBitmap ||
            !ClearLibraryRegionButton.IsEnabled || !NextLibraryRegionButton.IsEnabled ||
            !ReferenceEquals(baseline, _currentScene)) throw new Exception("Library modal crop selection");
        CaptureTestWindow(this, "sprite-library-atlas-region");
        // Search and explicit refresh retain a valid selected region, but another asset must not inherit it.
        SpriteAssetSearch.Text = "sprite-region-only";
        await Task.Delay(50);
        if (_assetRegion != right) throw new Exception("Library filter lost valid crop");
        OnRefreshSpriteAssetsClick(this, new RoutedEventArgs());
        if (_assetRegion != right) throw new Exception("Library refresh lost valid crop");
        SpriteAssetSearch.Text = "";
        await Task.Delay(50);

        // A free placement (and repeat) uses the region in both ghost and committed object.
        var p = At(704, 640);
        var q = At(768, 640);
        OnPlaceSpriteClick(this, new RoutedEventArgs());
        UpdatePlacementGhost(p, false);
        if (_ghostEntity is null || SceneSpriteRegion.Read(_ghostEntity) != right ||
            _ghost?.Child is not Image { Source: CroppedBitmap })
            throw new Exception("Regional placement ghost");
        if (!TryPlaceSprite(p, false, true) || _placementRegion != right ||
            !TryPlaceSprite(q, false) || Added().Length != 2 || Added().Any(e => SceneSpriteRegion.Read(e) != right))
            throw new Exception("Regional placement and repeat");
        UndoToBaseline();

        // A stamp and freehand brush share geometry but distinguish two cells of the same original atlas.
        StampColliderInput.IsChecked = true;
        OnStampSpriteClick(this, new RoutedEventArgs());
        TryPlaceSprite(p, true);
        TryPlaceSprite(q, true);
        var stamped = Added();
        if (stamped.Length != 2 || stamped.Any(e => SceneSpriteRegion.Read(e) != right ||
            SceneBox2D.Read(e) is not { Width: 64, Height: 128 } ||
            ForgeSceneTransform2D.Read(e).ScaleX != .5))
            throw new Exception("Regional stamp geometry or collider");
        PreviousLibraryRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_assetRegion != left) throw new Exception("Previous atlas cell");
        OnPaintSpriteClick(this, new RoutedEventArgs());
        if (!BeginBrushStroke(p)) throw new Exception("Regional brush start");
        await FinishBrushStrokeAsync(q);
        var painted = Added().Skip(2).ToArray();
        if (painted.Length != 2 || painted.Any(e => SceneSpriteRegion.Read(e) != left) ||
            _placementRegion != left || _assetRegion != left)
            throw new Exception("Regional brush confused two source cells or lost repeat");
        var paintedScene = _currentScene!;
        if (!BeginBrushStroke(p)) throw new Exception("Regional repeat start");
        await FinishBrushStrokeAsync(q);
        if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Exact regional duplicates changed scene");
        NextLibraryRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_assetRegion != right || _placementRegion != right || !_brushMode ||
            !ReferenceEquals(paintedScene, _currentScene))
            throw new Exception("Atlas next did not switch active brush independently");
        NextLibraryRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_assetRegion != left || _placementRegion != left) throw new Exception("Atlas brush did not wrap");
        ClearLibraryRegionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_assetRegion.HasValue || _placementAsset is not null || SpriteAssetPreview.Source is CroppedBitmap)
            throw new Exception("Whole asset brush reset");
        StampColliderInput.IsChecked = true;
        OnPaintSpriteClick(this, new RoutedEventArgs());
        if (!BeginBrushStroke(p)) throw new Exception("Whole-image brush start");
        await FinishBrushStrokeAsync(p);
        var whole = Added()[^1];
        if (Added().Length != 5 || SceneSpriteRegion.Read(whole).HasValue)
            throw new Exception("Whole atlas confused with regional grid sprites");
        var all = _currentScene!;
        var geometry = GridSpriteGeometry.Fit(8, 16, _gridStep);
        var cells = new[] { (11, 10), (12, 10) };
        if (!GridErasePolicy.Select(all, asset, _gridStep, geometry, cells, new HashSet<Guid>(), left)
            .SetEquals(painted.Select(e => e.Id)))
            throw new Exception("Region-specific erase policy");
        // Actual eraser protects a fixed object and leaves other regions/whole atlas at the same origin.
        SetLibraryRegion(left);
        _fixedObjects.Add(painted[1].Id);
        try
        {
            OnEraseSpriteClick(this, new RoutedEventArgs());
            if (!BeginBrushStroke(p)) throw new Exception("Regional eraser start");
            await FinishBrushStrokeAsync(q);
            if (Added().Length != 4 || Added().Any(e => e.Id == painted[0].Id) ||
                !Added().Any(e => e.Id == painted[1].Id) ||
                !stamped.All(e => Added().Any(a => a.Id == e.Id)) || !Added().Any(e => e.Id == whole.Id) ||
                !_eraseMode || _placementRegion != left)
                throw new Exception("Regional eraser touched a different source or protected object");
            var erased = _currentScene!;
            MoveHistory(false);
            if (!ReferenceEquals(all, _currentScene)) throw new Exception("Regional erase undo");
            MoveHistory(true);
            if (!ReferenceEquals(erased, _currentScene)) throw new Exception("Regional erase redo");
        }
        finally { _fixedObjects.Remove(painted[1].Id); }
        UndoToBaseline();

        // Eyedropper samples the initial animation frame region instead of the whole underlying atlas.
        var animation = baseline.Entities.Single(e => e.Id == animationId);
        OnPickSpriteClick(this, new RoutedEventArgs());
        PickSceneSprite(ScreenCenter(ForgeSceneTransform2D.Read(animation)));
        if (_assetRegion != SceneSpriteRegion.Displayed(animation) || _placementRegion != _assetRegion ||
            _placementAsset != AnimationAtlasTestAsset || !_brushMode || !ReferenceEquals(baseline, _currentScene))
            throw new Exception("Regional eyedropper from animation");
        CancelSpritePlacement();
        RefreshSpriteAssets(asset);
        if (_assetRegion.HasValue || SpriteAssetPreview.Source is CroppedBitmap)
            throw new Exception("Different library asset inherited a region");
        // Group assignment records the exact region on every selected entity and preserves animation data.
        var selected = baseline.Entities.Where(e => e.Id == animationId || ForgeSceneSprite2D.ReadAssetPath(e) == asset)
            .Select(e => e.Id).ToArray();
        if (selected.Length != 2) throw new Exception("Regional group fixture");
        RefreshHierarchy(selectionIds: selected);
        SetLibraryRegion(right);
        OnAssignSpriteClick(this, new RoutedEventArgs());
        if (_currentScene!.Entities.Where(e => selected.Contains(e.Id)).Any(e =>
            SceneSpriteRegion.Read(e) != right || ForgeSceneSprite2D.ReadAssetPath(e) != asset) ||
            !SceneAnimationLibrary.AllVisualFrames(_currentScene.Entities.Single(e => e.Id == animationId))
                .SequenceEqual(SceneAnimationLibrary.AllVisualFrames(animation)))
            throw new Exception("Regional group assignment or animation preservation");
        UndoToBaseline();
        if (!source.SequenceEqual(File.ReadAllBytes(path)) ||
            Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "sprite-region-only-*.png").Any())
            throw new Exception("Atlas authoring created or modified asset files");
        _gridStep = oldStep;
        StampColliderInput.IsChecked = oldCollider;
        RefreshSpriteAssets();
        RefreshHierarchy(animationId);
        Console.WriteLine("Atlas region authoring: real library modal, search/refresh, placement/repeat, stamped and brushed geometry, row-major switching, exact whole/region eraser and protection, undo/redo, animated eyedropper and group apply PASS");
    }

    /// <summary>Editor reflection of uneven atlas pixels is visual-only, with exact v4 fields and reversible history.</summary>
    private async Task VerifySpriteMirrorAuthoringAsync(ForgeProjectManifest project)
    {
        var baseline = _currentScene!;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string path = Path.Combine(directory, SpriteRegionTestAsset);
        byte[] source = File.ReadAllBytes(path);
        var pose = new ForgeTransform2D(210, -30, 25, 1, 1);
        var entity = SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            CreateSceneEntity("Отражение"), pose), SpriteRegionTestAsset), new TileSourceRect(8, 0, 8, 16));
        var appearance = new SceneSpritePresentation(100, 100, 100, 2, 5);
        entity = appearance.Write(entity);
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(entity).ToArray() };
        var initial = _currentScene;
        RefreshHierarchy(entity.Id);
        if (SpriteMirrorXInput.IsChecked != false || SpriteMirrorYInput.IsChecked != false)
            throw new Exception("Legacy sprite reflection defaults");
        SpriteMirrorXInput.IsChecked = true; SpriteMirrorYInput.IsChecked = true;
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var changed = _currentScene!;
        var authored = changed.Entities.Single(e => e.Id == entity.Id);
        var reflected = appearance with { MirrorFlags = 3 };
        if (SceneSpritePresentation.Read(authored) != reflected ||
            authored.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 4 ||
            ForgeSceneTransform2D.Read(authored) != pose || SceneSpriteRegion.Read(authored) != SceneSpriteRegion.Read(entity) ||
            !source.SequenceEqual(File.ReadAllBytes(path)))
            throw new Exception("Mirror changed sprite region or world pose");
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(authored))!;
        if (SceneSpritePresentation.Read(reloaded) != reflected) throw new Exception("Reflection v4 round trip");
        var malformed = authored with { Components = authored.Components.Select(c => c.TypeId == SceneSpritePresentation.TypeId ?
            c with { Data = new(c.Data) { ["mirror_flags"] = 4 } } : c).ToArray() };
        try { _ = SceneSpritePresentation.Read(malformed); throw new Exception("Bad mirror accepted"); }
        catch (InvalidDataException) { }
        var image = CreateSceneMarkerContent(authored) as Image ?? throw new Exception("Reflection editor image");
        if (image.RenderTransform is not ScaleTransform { ScaleX: -1, ScaleY: -1 }) throw new Exception("Local reflection transform");
        image.Margin = new Thickness(0);
        var wrapper = new Border { Width = 32, Height = 64, Child = image };
        wrapper.Measure(new Size(32,64)); wrapper.Arrange(new Rect(0,0,32,64));
        using (var raster = new RenderTargetBitmap(new PixelSize(32,64)))
        {
            raster.Render(wrapper);
            using var png = new MemoryStream(); raster.Save(png, new PngBitmapEncoderOptions());
            using var pixels = SKBitmap.Decode(png.ToArray());
            if (pixels.GetPixel(16, 8) != SKColors.Lime || pixels.GetPixel(16, 48).Alpha != 0)
                throw new Exception("Mirror did not reflect the cropped alpha and colour pixels");
        }
        var prefab = await _projectService.CreatePrefabAsync(project, "MirrorPrefab", authored);
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (instance.Id == entity.Id || SceneSpritePresentation.Read(instance) != reflected)
            throw new Exception("Reflection prefab");
        _fixedObjects.Add(entity.Id);
        SpriteMirrorXInput.IsChecked = false;
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        _fixedObjects.Remove(entity.Id);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Protected reflection changed");
        RefreshHierarchy(entity.Id);
        MoveHistory(false);
        if (!ReferenceEquals(initial, _currentScene)) throw new Exception("Reflection undo");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Reflection redo");
        MoveHistory(false); MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Reflection fixture history");
        using var world = EngineRuntimeService.StartScene(directory, [authored], null, 100, "WASD");
        var snapshot = world.CaptureSnapshot().Single();
        if (snapshot.Transform != pose || snapshot.Presentation != reflected || snapshot.Region != SceneSpriteRegion.Read(entity))
            throw new Exception("Native snapshot reflection");
        Console.WriteLine("2D sprite reflection: legacy/v4 persistence, cropped raster pixels, real inspector, history, prefab and native snapshot PASS");
    }

    /// <summary>Checks authored tint, strict compatibility, actual atlas pixels, cache pressure and live rendering.</summary>
    private async Task VerifySpriteTintAsync(ForgeProjectManifest project)
    {
        VerifyTintEvictionOrder();
        var baseline = _currentScene!;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string path = Path.Combine(directory, SpriteRegionTestAsset);
        byte[] source = File.ReadAllBytes(path);
        var pose = new ForgeTransform2D(210, -30, 25, 1, 1);
        var region = new TileSourceRect(8, 0, 8, 16);
        var appearance = new SceneSpritePresentation(100, 100, 100, 2, 5, 3);
        var entity = appearance.Write(SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            CreateSceneEntity("Цвет спрайта"), pose), SpriteRegionTestAsset), region));
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(entity).ToArray() };
        var initial = _currentScene;
        RefreshHierarchy(entity.Id);
        if (SpriteTintInput.Text != "FFFFFF" || !SpriteTintInput.IsEnabled)
            throw new Exception("Legacy tint default");
        SpriteTintInput.Text = "#80A040";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var changed = _currentScene!;
        var authored = changed.Entities.Single(e => e.Id == entity.Id);
        var tinted = appearance with { TintRgb = 0x80A040 };
        if (SceneSpritePresentation.Read(authored) != tinted || tinted.Rgba != 0x80A040FF ||
            (tinted with { OpacityPercent = 50 }).Rgba != 0x80A04080 ||
            authored.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 5 ||
            SceneSpritePresentation.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(authored))!) != tinted ||
            ForgeSceneTransform2D.Read(authored) != pose || SceneSpriteRegion.Read(authored) != region)
            throw new Exception("Tint v5 compatibility or RGB packing");
        foreach (object malformed in new object[] { -1, 0x1000000, "80A040", 1.5 })
        {
            var invalid = authored with { Components = authored.Components.Select(c => c.TypeId == SceneSpritePresentation.TypeId ?
                c with { Data = new(c.Data) { ["tint_rgb"] = malformed } } : c).ToArray() };
            try { _ = SceneSpritePresentation.Read(invalid); throw new Exception("Invalid tint accepted"); }
            catch (InvalidDataException) { }
        }
        SpriteTintInput.Text = "G00000";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Invalid tint inspector edit");
        RefreshHierarchy(entity.Id);
        var sprite = CreateSceneMarkerContent(authored) as Image ?? throw new Exception("Tinted editor image");
        CheckPixels(sprite.Source!, sprite.RenderTransform, "editor");
        var prefab = await _projectService.CreatePrefabAsync(project, "TintPrefab", authored);
        if (SceneSpritePresentation.Read(await _projectService.InstantiatePrefabAsync(project, prefab)) != tinted)
            throw new Exception("Tint prefab did not preserve material");
        SpriteTintInput.Text = "FFFFFF";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var neutral = _currentScene!.Entities.Single(e => e.Id == entity.Id);
        if (SceneSpritePresentation.Read(neutral) != appearance ||
            neutral.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 4)
            throw new Exception("Neutral tint did not restore legacy encoding");
        MoveHistory(false);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Tint neutral undo");
        MoveHistory(false);
        if (!ReferenceEquals(initial, _currentScene)) throw new Exception("Tint undo");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Tint redo");
        MoveHistory(false); MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Tint fixture history");

        // One small cache slot: white is free, a live derivative cannot be evicted until the next frame.
        using (var original = new Bitmap(path))
        using (var cache = new SpriteTintCache(1024, 1))
        {
            if (!ReferenceEquals(original, cache.Get(original, 0xFFFFFF)) || cache.Count != 0)
                throw new Exception("White tint allocated a derivative");
            var first = cache.Get(original, 0x80A040);
            if (first is null || !ReferenceEquals(first, cache.Get(original, 0x80A040)) ||
                cache.Get(original, 0x010203) is not null || cache.Count != 1)
                throw new Exception("Tint cache reused or evicted current-frame resources incorrectly");
            cache.BeginFrame(retainPrevious: true);
            if (cache.Get(original, 0x010203) is not null || cache.Count != 1)
                throw new Exception("Still-attached previous tint was evicted");
            cache.EndFrame();
            cache.BeginFrame(retainPrevious: true);
            if (cache.Get(original, 0x010203) is null || cache.Count != 1)
                throw new Exception("Tint cache did not reclaim detached-frame resources");
            cache.RemoveSource(original);
            if (cache.Count != 0) throw new Exception("Tint source invalidation");
        }
        // A semitransparent premultiplied pixel preserves alpha and channel ordering exactly.
        using (var alphaSource = new WriteableBitmap(new PixelSize(1,1), new Vector(96,96),
            Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
        using (var alphaCache = new SpriteTintCache())
        {
            byte[] original = [40,80,120,128];
            using (var buffer = alphaSource.Lock()) System.Runtime.InteropServices.Marshal.Copy(original, 0, buffer.Address, 4);
            var result = alphaCache.Get(alphaSource, 0xFF8040) as WriteableBitmap
                ?? throw new Exception("Premultiplied tint unavailable");
            byte[] actual = new byte[4];
            using (var buffer = result.Lock()) System.Runtime.InteropServices.Marshal.Copy(buffer.Address, actual, 0, 4);
            if (!actual.SequenceEqual(new byte[] { 10,40,120,128 })) throw new Exception("Tint modified alpha or premultiplied channels");
            using (var buffer = alphaSource.Lock()) System.Runtime.InteropServices.Marshal.Copy(buffer.Address, actual, 0, 4);
            if (!actual.SequenceEqual(original)) throw new Exception("Tint mutated source pixels");
        }
        using var world = EngineRuntimeService.StartScene(directory, [authored], null, 100, "WASD");
        var snapshot = world.CaptureSnapshot().Single();
        if (snapshot.Presentation != tinted || snapshot.Region != region || snapshot.Transform != pose)
            throw new Exception("Tint snapshot changed region or pose");
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
        try
        {
            preview.Show(); await Task.Delay(150);
            preview.Render(world.CaptureSnapshot()); await Task.Delay(50);
            var image = preview.GetVisualDescendants().OfType<Border>().Single(b => Equals(b.Tag, entity.Id)).Child as Image
                ?? throw new Exception("Tinted F5 image");
            CheckPixels(image.Source!, image.RenderTransform, "F5");
            var firstSource = ((CroppedBitmap)image.Source!).Source;
            preview.Render(world.CaptureSnapshot());
            image = preview.GetVisualDescendants().OfType<Border>().Single(b => Equals(b.Tag, entity.Id)).Child as Image
                ?? throw new Exception("Tinted F5 repeat image");
            if (!ReferenceEquals(firstSource, ((CroppedBitmap)image.Source!).Source))
                throw new Exception("F5 tint recreated the atlas each frame");
        }
        finally { preview.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(path))) throw new Exception("Tint changed source asset");
        Console.WriteLine("2D tint: v5 and legacy, real inspector/history/prefab, atlas pixels and alpha, bounded cache and F5 PASS");

        static void CheckPixels(IImage source, ITransform? mirror, string surface)
        {
            var image = new Image { Source = source, Stretch = Stretch.Fill, RenderTransform = mirror,
                RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative) };
            var wrapper = new Border { Width = 32, Height = 64, Child = image };
            wrapper.Measure(new Size(32,64)); wrapper.Arrange(new Rect(0,0,32,64));
            using var raster = new RenderTargetBitmap(new PixelSize(32,64));
            raster.Render(wrapper);
            using var png = new MemoryStream(); raster.Save(png, new PngBitmapEncoderOptions());
            using var pixels = SKBitmap.Decode(png.ToArray());
            if (pixels.GetPixel(16, 8) != new SKColor(0, 160, 0) || pixels.GetPixel(16, 48).Alpha != 0)
                throw new Exception($"Tinted mirrored atlas colour/alpha mismatch: {surface}");
        }
    }

    /// <summary>Author and rasterize an additive cropped sprite over an opaque backdrop.</summary>
    private async Task VerifySpriteBlendAsync(ForgeProjectManifest project)
    {
        var baseline = _currentScene!;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        byte[] source = File.ReadAllBytes(Path.Combine(directory, SpriteRegionTestAsset));
        var pose = new ForgeTransform2D(210, -30, 0, 1, 1);
        var region = new TileSourceRect(8, 0, 8, 16);
        var appearance = new SceneSpritePresentation(50, 100, 100, 2, 5, 0, 0x80A040);
        var entity = appearance.Write(SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            CreateSceneEntity("Свечение"), pose), SpriteRegionTestAsset), region));
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(entity).ToArray() };
        var initial = _currentScene;
        RefreshHierarchy(entity.Id);
        if (SpriteBlendInput.SelectedIndex != 0 || !SpriteBlendInput.IsEnabled) throw new Exception("Legacy blend default");
        SpriteBlendInput.SelectedIndex = 1;
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var changed = _currentScene!;
        var authored = changed.Entities.Single(e => e.Id == entity.Id);
        var additive = appearance with { BlendMode = 1 };
        if (SceneSpritePresentation.Read(authored) != additive ||
            authored.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 6 ||
            SceneSpritePresentation.Read(JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(authored))!) != additive ||
            ForgeSceneTransform2D.Read(authored) != pose || SceneSpriteRegion.Read(authored) != region)
            throw new Exception("Blend v6 changed tint, pose or crop");
        foreach (object malformed in new object[] { -1, 2, "1", 1.5 })
        {
            var invalid = authored with { Components = authored.Components.Select(c => c.TypeId == SceneSpritePresentation.TypeId ?
                c with { Data = new(c.Data) { ["blend_mode"] = malformed } } : c).ToArray() };
            try { _ = SceneSpritePresentation.Read(invalid); throw new Exception("Invalid blend accepted"); }
            catch (InvalidDataException) { }
        }
        var image = CreateSceneMarkerContent(authored) as Image ?? throw new Exception("Blend editor image");
        if (RenderOptions.GetBitmapBlendingMode(image) != BitmapBlendingMode.Plus || image.Opacity != .5)
            throw new Exception("Blend editor mode or alpha");
        image.Width = 32; image.Height = 64; image.Margin = new Thickness(0);
        var wrapper = new Border { Width = 32, Height = 64, Background = new SolidColorBrush(Color.FromRgb(100,50,10)), Child = image };
        wrapper.Measure(new Size(32,64)); wrapper.Arrange(new Rect(0,0,32,64));
        using (var raster = new RenderTargetBitmap(new PixelSize(32,64)))
        {
            raster.Render(wrapper);
            using var png = new MemoryStream(); raster.Save(png, new PngBitmapEncoderOptions());
            using var pixels = SKBitmap.Decode(png.ToArray());
            if (pixels.GetPixel(16, 8) != new SKColor(100,50,10) ||
                pixels.GetPixel(16,48) is not { Red: 100, Green: >= 129 and <= 131, Blue: 10, Alpha: 255 })
                throw new Exception($"Additive pixels preserve backdrop: {pixels.GetPixel(16,8)}, {pixels.GetPixel(16,48)}");
        }
        var prefab = await _projectService.CreatePrefabAsync(project, "BlendPrefab", authored);
        if (SceneSpritePresentation.Read(await _projectService.InstantiatePrefabAsync(project, prefab)) != additive)
            throw new Exception("Blend prefab");
        SpriteBlendInput.SelectedIndex = 0;
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var neutral = _currentScene!.Entities.Single(e => e.Id == entity.Id);
        if (SceneSpritePresentation.Read(neutral) != appearance ||
            neutral.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 5)
            throw new Exception("Normal did not restore v5");
        MoveHistory(false);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Blend undo");
        MoveHistory(false);
        if (!ReferenceEquals(initial, _currentScene)) throw new Exception("Blend initial");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Blend redo");
        MoveHistory(false); MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Blend history cleanup");
        using var world = EngineRuntimeService.StartScene(directory, [authored], null, 100, "WASD");
        if (world.CaptureSnapshot().Single().Presentation != additive) throw new Exception("Blend runtime snapshot");
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
        try
        {
            preview.Show(); await Task.Delay(150);
            preview.Render(world.CaptureSnapshot());
            var border = preview.GetVisualDescendants().OfType<Border>().Single(b => Equals(b.Tag, entity.Id));
            if (border.Child is not Image runtimeImage || RenderOptions.GetBitmapBlendingMode(runtimeImage) != BitmapBlendingMode.Plus ||
                border.Opacity != .5) throw new Exception("Blend F5 mode/opacity");
        }
        finally { preview.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, SpriteRegionTestAsset)))) throw new Exception("Blend changed atlas");
        Console.WriteLine("2D blend: v6/v5, real inspector/history/prefab, additive raster and F5 PASS");
    }

    /// <summary>Visual Logic can change the reflection without editing saved pixels, transform, opacity or collision.</summary>
    private async Task VerifySpriteMirrorGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф отражения");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/mirror.png";
        string path = Path.Combine(directory, asset);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var image = new SKBitmap(2, 1))
        {
            image.SetPixel(0, 0, SKColors.Red); image.SetPixel(1, 0, SKColors.Lime);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100); using var file = File.Create(path); png.SaveTo(file);
        }
        byte[] source = File.ReadAllBytes(path);
        var pose = new ForgeTransform2D(0, 0, 0, 1, 1);
        var presentation = new SceneSpritePresentation(70, 100, 100, 0, 0, 2);
        var sprite = presentation.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Робот", Enabled=true }, pose), asset));
        scene = scene with { Entities = [sprite] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Отражение", [], sceneEntities: ProjectService.GraphEntities(scene));
        var variable = draft.AddVariable("Режим", 0);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var initial = draft.AddNode(GraphNodeTypes.SetMirror, 240, 40);
        draft.SetProperties(initial, "", sprite.Id, 1);
        draft.Connect(start, "out", initial); draft.Connect(initial, "out", message);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 260);
        draft.SetProperties(timer, "", null, 1, repeat:true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 200, 260);
        draft.SetProperties(add, "", variable, 1);
        var flip = draft.AddNode(GraphNodeTypes.SetMirror, 400, 260);
        draft.SetProperties(flip, "", sprite.Id, 0, operandVariable:variable);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", flip); draft.Connect(flip, "out", end);
        var authored = draft.Document;
        try { draft.SetProperties(initial, "", sprite.Id, 4); throw new Exception("Invalid graph reflection accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphMirrorInvalid")) { }
        if (!ReferenceEquals(authored, draft.Document)) throw new Exception("Bad reflection mutated the graph");
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, authored, null);
        var graphSource = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        byte[] savedScene = File.ReadAllBytes(scene.SceneFilePath);
        var dialog = new GraphEditorWindow(project, scene, graphSource);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = flip.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            ComboBox Operand() => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="MirrorOperandInput");
            TextBox Mode() => dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="MirrorModeInput");
            if (Operand().SelectedIndex != 1 || Mode().IsEnabled) throw new Exception("Reflection graph inspector variable");
            Operand().SelectedIndex = 0; Mode().Text = "3";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 0 || Mode().Text != "3") throw new Exception("Reflection graph inspector constant");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 1 || Mode().IsEnabled) throw new Exception("Reflection inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Копия отражения");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        if (copied is null || copy.Entities.Single().Id == sprite.Id ||
            copied.Document.Nodes.Where(n=>n.NodeTypeId == GraphNodeTypes.SetMirror)
                .Any(n=>SceneGraphDraft.ReadId(n,"entity_id") != copy.Entities.Single().Id))
            throw new Exception("Reflection graph copy remap");
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph:graph.Compiled))
        {
            world.SetPaused(true);
            var view = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
            try
            {
                view.Show(); await Task.Delay(100);
                void Check(int mode)
                {
                    var snapshot = world.CaptureSnapshot().Single();
                    if (snapshot.Presentation != (presentation with { MirrorFlags = mode }) || snapshot.Transform != pose ||
                        world.InspectLogic()?.Error is not null) throw new Exception("Runtime reflection leaked to pose or appearance");
                    view.Render([snapshot]);
                    var image = view.GetVisualDescendants().OfType<Image>().Single(i=>i.Source is Bitmap);
                    if (image.RenderTransform is not ScaleTransform mirror ||
                        mirror.ScaleX != ((mode&1)!=0?-1:1) || mirror.ScaleY != ((mode&2)!=0?-1:1))
                        throw new Exception("Managed runtime reflection");
                }
                Check(1);
                foreach (int mode in new[]{1,2,3,3}) { world.Step(); Check(mode); }
            }
            finally { view.Close(); }
        }
        using (var fresh = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default))
            if (fresh.CaptureSnapshot().Single().Presentation != presentation) throw new Exception("Graph reflection leaked into authoring");
        if (!source.SequenceEqual(File.ReadAllBytes(path)) || !savedScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Graph reflection modified source data");
        Console.WriteLine("2D reflection graph: mode/variable, inspector undo, copy remap, live Avalonia image and source isolation PASS");
    }

    /// <summary>Exercises the real RGB node UI, scene copy, variable execution and visible runtime color.</summary>
    private async Task VerifySpriteTintGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф цвета");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/tint-white.png";
        string path = Path.Combine(directory, asset);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var bitmap = new SKBitmap(8,8))
        {
            bitmap.Erase(SKColors.White);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png,100); using var file = File.Create(path); png.SaveTo(file);
        }
        byte[] source = File.ReadAllBytes(path);
        var pose = new ForgeTransform2D(0,0,15,1,1);
        var material = new SceneSpritePresentation(60, 90, 100, 2, 5, 1, 0xABCDEF);
        var sprite = material.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Цветной объект", Enabled=true }, pose), asset));
        scene = scene with { Entities = [sprite] };
        await _projectService.SaveSceneAsync(project, scene);
        byte[] sceneBytes = File.ReadAllBytes(scene.SceneFilePath);
        var draft = SceneGraphDraft.Create("Цвет", [], sceneEntities: ProjectService.GraphEntities(scene));
        var variable = draft.AddVariable("RGB", 0);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var initial = draft.AddNode(GraphNodeTypes.SetTint, 240, 40);
        if (SceneGraphDraft.ReadValue(draft.Find(initial)!, "rgb") != "16777215")
            throw new Exception("New graph tint default");
        draft.SetProperties(initial, "", sprite.Id, 0xA04080);
        draft.Connect(start, "out", initial); draft.Connect(initial, "out", message);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 260); draft.SetProperties(timer, "", null, 1, repeat:true);
        var set = draft.AddNode(GraphNodeTypes.SetInt, 200,260); draft.SetProperties(set, "", variable, 0x2040FF);
        var color = draft.AddNode(GraphNodeTypes.SetTint, 400,260); draft.SetProperties(color, "", sprite.Id, 0, operandVariable:variable);
        draft.Connect(timer, "out", set); draft.Connect(set, "out", color); draft.Connect(color, "out", end);
        var authored = draft.Document;
        try { draft.SetProperties(initial, "", sprite.Id, 0x1000000); throw new Exception("Invalid graph tint accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphTintInvalid")) { }
        if (!ReferenceEquals(authored, draft.Document)) throw new Exception("Invalid tint edited draft");
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, authored, null);
        var graphSource = await ProjectService.ReadSceneGraphSourceAsync(project, scene);

        var dialog = new GraphEditorWindow(project, scene, graphSource);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var category = dialog.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "GraphPaletteCategory");
            var paletteSearch = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "GraphPaletteSearch");
            category.SelectedIndex = 4; paletteSearch.Text = "set_tint"; await Task.Delay(50);
            var palette = dialog.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "GraphPaletteType");
            // The broad suffix now intentionally finds both sprite color and light tint. Stable full IDs distinguish them.
            if (palette.Items.Count != 2 || !palette.Items.Cast<object>().Select(item=>item.ToString()).ToHashSet().SetEquals(
                new[]{EditorLocalization.Get("GraphSetTint"),EditorLocalization.Get("GraphSetLightTint")}))
                throw new Exception("Tint palette/search must distinguish sprite and light");
            paletteSearch.Text = GraphNodeTypes.SetLightTint; await Task.Delay(50);
            if (palette.Items.Count != 1 || palette.SelectedItem?.ToString() != EditorLocalization.Get("GraphSetLightTint"))
                throw new Exception("Light tint exact identifier search");
            paletteSearch.Text = GraphNodeTypes.SetTint; await Task.Delay(50);
            if (palette.Items.Count != 1 || palette.SelectedItem?.ToString() != EditorLocalization.Get("GraphSetTint"))
                throw new Exception("Sprite tint exact identifier search");
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = color.ToString("D"); await Task.Delay(80);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(80);
            ComboBox Operand() => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TintOperandInput");
            TextBox Rgb() => dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="TintRgbInput");
            if (Operand().SelectedIndex != 1 || Rgb().IsEnabled) throw new Exception("Tint graph inspector variable");
            Operand().SelectedIndex = 0; Rgb().Text = "#12ab34";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 0 || Rgb().Text != "12AB34") throw new Exception("Tint graph hex constant");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 1 || Rgb().IsEnabled) throw new Exception("Tint graph inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }

        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Копия цвета");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        if (copied is null || copy.Entities.Single().Id == sprite.Id || copied.Document.Nodes
            .Where(n=>n.NodeTypeId == GraphNodeTypes.SetTint).Any(n=>SceneGraphDraft.ReadId(n,"entity_id") != copy.Entities.Single().Id))
            throw new Exception("Tint graph copy remap");
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph:graph.Compiled))
        {
            world.SetPaused(true);
            var view = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
            try
            {
                view.Show(); await Task.Delay(100);
                void Check(int rgb)
                {
                    var snapshot = world.CaptureSnapshot().Single();
                    if (snapshot.Presentation != (material with { TintRgb=rgb }) || snapshot.Transform != pose ||
                        world.InspectLogic()?.Error is not null) throw new Exception("Runtime tint changed unrelated state");
                    view.Render([snapshot]);
                    var marker = view.GetVisualDescendants().OfType<Border>().Single(b=>Equals(b.Tag,sprite.Id));
                    var image = marker.Child as Image ?? throw new Exception("Runtime tint image");
                    if (Math.Abs(marker.Opacity-.6)>.001 || image.RenderTransform is not ScaleTransform{ScaleX:-1,ScaleY:1} ||
                        image.Source is not Bitmap bitmap) throw new Exception("Runtime tint alpha or mirror");
                    using var png = new MemoryStream(); bitmap.Save(png, new PngBitmapEncoderOptions());
                    using var pixels = SKBitmap.Decode(png.ToArray());
                    if (pixels.GetPixel(4,4) != new SKColor((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb))
                        throw new Exception("Runtime graph tint raster");
                }
                Check(0xA04080);
                world.Step(); Check(0x2040FF);
            }
            finally { view.Close(); }
        }
        using (var fresh = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default))
            if (fresh.CaptureSnapshot().Single().Presentation != material) throw new Exception("Tint graph leaked to authoring");
        if (!source.SequenceEqual(File.ReadAllBytes(path)) || !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Tint graph modified source files");
        Console.WriteLine("2D tint graph: palette, HEX/variable, inspector undo, copy remap, live pixels, runtime-local RGB PASS");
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
        animated = (SceneSpritePresentation.Default with { MirrorFlags = 1, TintRgb = 0x607080, BlendMode = 1 }).Write(animated);
        entities[0] = (SceneSpritePresentation.Default with { TintRgb = 0x804020 }).Write(entities[0]);
        animated = SceneParticleEmitter.Write(animated, ProjectForge.Gameplay.ParticleEmitterSettings.Default with
            { Rate = 60, Shape = ProjectForge.Gameplay.ParticleShape.Circle });
        entities[0] = SceneParticleEmitter.Write(entities[0], ProjectForge.Gameplay.ParticleEmitterSettings.Default with
            { Rate = 60, Shape = ProjectForge.Gameplay.ParticleShape.Diamond });
        animated = SceneLighting2D.Write(animated, new PointLight2D(180, 90, 0xFFD49A, 25));
        using var world=EngineRuntimeService.StartScene(directory,entities.Append(animated).ToArray(),animated,100,"WASD",ambientLight:35);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.Show();await Task.Delay(150);
            preview.ToggleNativePreview();await Task.Delay(800);preview.Render(world.CaptureSnapshot());
            if(!preview.IsNativeRendererVisible||!world.RendererActive||preview.SubmittedSprites!=4||preview.UploadedImageCount!=1||preview.NativeLightHandle==0||
                world.TileMap.Cells.Count!=0 || !preview.HasSubmittedTint(0x607080FF, 5) || !preview.HasSubmittedTint(0x804020FF, 0))
                throw new Exception("GPU sprite atlas batch, tint or shared source upload");
            var first=world.CaptureSnapshot().Single(e=>e.Id==animated.Id).Region;
            var firstLight=preview.NativeLightHandle;
            preview.Render(world.CaptureSnapshot());
            if(preview.NativeLightHandle!=firstLight) throw new Exception("GPU static light texture re-upload");
            world.SetPreviewFocus(true); world.SetMovementKey(3,true);
            world.Update(1.0/60);var next=world.CaptureSnapshot();
            world.SetMovementKey(3,false);
            preview.Render(next);
            if(next.Single(e=>e.Id==animated.Id).Region==first||preview.SubmittedSprites!=6||preview.UploadedImageCount!=1 || world.ParticleCount != 2 ||
                preview.NativeLightHandle==0 || preview.NativeLightHandle==firstLight)
                throw new Exception("GPU same-atlas animation did not advance or re-uploaded source");
            ulong circle=preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Circle);
            ulong diamond=preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Diamond);
            if(circle==0||diamond==0||circle==diamond) throw new Exception("GPU particle shape masks missing");
            preview.Render(next);
            if(preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Circle)!=circle ||
                preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Diamond)!=diamond)
                throw new Exception("GPU particle masks re-uploaded");
            preview.ToggleNativePreview();await Task.Delay(100);
            if(preview.IsNativeRendererVisible)
                throw new Exception("GPU preview remained visible after switching to Avalonia");
            // Hiding the native host preserves its device and textures for a quick return.
            if(preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Circle)!=circle ||
                preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Diamond)!=diamond)
                throw new Exception("GPU masks changed while native preview was hidden");
            if(preview.GetVisualDescendants().OfType<Image>().Count(i=>i.Source is CroppedBitmap)!=3 ||
                !preview.GetVisualDescendants().OfType<Image>().Any(i=>i.RenderTransform is ScaleTransform { ScaleX: -1, ScaleY: 1 }))
                throw new Exception("GPU static atlas fallback to Avalonia");
            if(!preview.GetVisualDescendants().OfType<Image>().Any(i => RenderOptions.GetBitmapBlendingMode(i) == BitmapBlendingMode.Plus))
                throw new Exception("GPU additive fallback to Avalonia");
            if(preview.GetVisualDescendants().OfType<ParticleCanvas>().Single().Count != 2)
                throw new Exception("GPU particles missing from Avalonia fallback");
            if(!preview.GetVisualDescendants().OfType<Image>().Any(i=>Equals(i.Tag,"forge.light-overlay")))
                throw new Exception("GPU lighting missing from Avalonia fallback");
        }
        finally{preview.Close();File.Delete(path);}
        if(preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Circle)!=0 ||
            preview.NativeParticleMaskHandle(ProjectForge.Gameplay.ParticleShape.Diamond)!=0 || world.RendererActive)
            throw new Exception("GPU particle masks or renderer survived preview closure");
    }

}
