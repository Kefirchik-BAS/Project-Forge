using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.Gameplay;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Check the actual preset dialog, custom editing and isolated preview without a native backend.</summary>
    private async Task VerifyReadyParticlePresetsAsync()
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        if(ParticleEmitterPresets.All.Count!=14||ParticleEmitterPresets.All.Any(p=>!p.Settings.IsValid)||
            ParticleEmitterPresets.All.Select(p=>p.Id).Distinct().Count()!=14||
            ParticleEmitterPresets.All.Select(p=>p.Settings).Distinct().Count()!=14)
            throw new Exception("Invalid or duplicated particle preset.");
        var original=ParticleEmitterSettings.Default with{Rate=17,Shape=ParticleShape.Circle,EndSize=9,EndRgb=0xE2B8A0};
        var dialog=new ParticleEmitterWindow(original);
        var task=dialog.ShowDialog<ParticleEmitterSettings?>(this);
        await Until(()=>dialog.IsVisible,"Preset dialog unavailable.");
        var select=Find<ComboBox>(dialog,"ParticlePresetSelect");
        var chosen=ParticleEmitterPresets.All.Single(p=>p.Id=="impact");
        int chosenIndex=Array.IndexOf(ParticleEmitterPresets.All.ToArray(),chosen)+1;
        var rate=Find<TextBox>(dialog,"ParticleRate");var end=Find<TextBox>(dialog,"ParticleEndColor");
        var preview=Find<ParticleCanvas>(dialog,"ParticlePresetPreview");
        // Browsing, filtering and previewing an independent preset must not modify even invalid pending input.
        rate.Text="pending";
        Window? shelf=null;
        async Task<Window> OpenShelf()
        {
            Click(Find<Button>(dialog,"ParticlePresetBrowse"));
            await Until(()=>(shelf=dialog.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ParticlePresetShelf")) is not null,
                "Particle shelf did not open.");
            return shelf!;
        }
        try
        {
            var window=await OpenShelf();
            var search=Find<TextBox>(window,"ParticlePresetSearch");
            var mode=Find<ComboBox>(window,"ParticlePresetMode");var shapeFilter=Find<ComboBox>(window,"ParticlePresetShapeFilter");
            var rows=Find<ListBox>(window,"ParticlePresetRows");var use=Find<Button>(window,"ParticlePresetUse");
            mode.SelectedIndex=2;shapeFilter.SelectedIndex=(int)ParticleShape.Circle+1;
            search.Text="dust";
            await Until(()=>rows.Items.Count==1&&use.IsEnabled&&
                Equals(Find<TextBlock>(window,"ParticlePresetCandidateTitle").Tag,"dust")&&
                Find<ParticleCanvas>(window,"ParticlePresetCandidatePreview").Count>0,"Dust burst and shape filters did not yield a real preview.");
            var bookmark=Find<Button>(window,"ParticlePresetFavorite");
            var favorites=Find<CheckBox>(window,"ParticlePresetFavoritesOnly");
            bool wasFavorite=ReadyMediaBookmarks.Particle.Contains("dust");
            if(!wasFavorite)Click(bookmark);
            favorites.IsChecked=true;
            await Until(()=>rows.Items.Count==1&&use.IsEnabled,"Bookmarked particle was not retained.");
            await Task.Delay(100);CaptureTestWindow(window,"studio-particle-preset-shelf");
            mode.SelectedIndex=1;Click(use);
            await Until(()=>window.IsVisible&&rows.Items.Count==0&&!use.IsEnabled,"Excluded burst preset accepted a stale selection.");
            if(!wasFavorite&&ReadyMediaBookmarks.Particle.Contains("dust"))ReadyMediaBookmarks.Particle.Toggle("dust");
            Click(Find<Button>(window,"ParticlePresetShelfCancel"));
            await Until(()=>!window.IsVisible,"Particle shelf did not close.");
            if(rate.Text!="pending"||end.Text!="#E2B8A0"||select.SelectedIndex!=0)
                throw new Exception("Cancelled particle shelf changed pending emitter fields.");
            window=await OpenShelf();
            Find<TextBox>(window,"ParticlePresetSearch").Text="dust";
            await Until(()=>Find<Button>(window,"ParticlePresetUse").IsEnabled&&
                Equals(Find<TextBlock>(window,"ParticlePresetCandidateTitle").Tag,"dust"),"Dust preset unavailable after reopening.");
            Click(Find<Button>(window,"ParticlePresetUse"));
            int dustIndex=Array.IndexOf(ParticleEmitterPresets.All.ToArray(),ParticleEmitterPresets.All.Single(p=>p.Id=="dust"))+1;
            await Until(()=>!window.IsVisible&&select.SelectedIndex==dustIndex&&rate.Text=="0"&&
                end.Text=="#B19C86","Explicit shelf use did not populate normal editable fields.");
        }
        finally{if(shelf?.IsVisible==true)shelf.Close(null);}
        select.SelectedIndex=chosenIndex;
        await Until(()=>preview.Count>0&&rate.Text=="0"&&end.Text=="#F5A45C"&&select.SelectedIndex==chosenIndex,"Burst preset or live preview missing.");
        rate.Text="18";
        await Until(()=>select.SelectedIndex==0,"Manual edit retained a misleading preset label.");
        Click(Find<Button>(dialog,"ParticlePresetRestore"));
        if(rate.Text!="17"||end.Text!="#E2B8A0"||Find<ComboBox>(dialog,"ParticleShapeInput").SelectedIndex!=(int)original.Shape)
            throw new Exception("Original particle parameters were not restored.");
        select.SelectedIndex=chosenIndex;
        await Until(()=>preview.Count>0,"Restored preset has no visible preview.");
        var focus=Find<Button>(dialog,"StudioParticleFocus");var inspector=Find<ScrollViewer>(dialog,"StudioParticleInspector");
        Click(focus);if(inspector.IsVisible)throw new Exception("Particle canvas focus did not hide inspector.");
        Click(focus);if(!inspector.IsVisible)throw new Exception("Particle canvas focus did not restore inspector.");
        await Task.Delay(80);CaptureTestWindow(dialog,"studio-particle-emitter");
        Click(Find<Button>(dialog,"ParticleApply"));
        if(await task!=chosen.Settings)throw new Exception("Preset did not return exact ordinary particle settings.");
        dialog=new ParticleEmitterWindow(original);task=dialog.ShowDialog<ParticleEmitterSettings?>(this);
        await Until(()=>dialog.IsVisible,"Particle cancel dialog unavailable.");
        Find<ComboBox>(dialog,"ParticlePresetSelect").SelectedIndex=2;
        Click(Find<Button>(dialog,"ParticleCancel"));
        if(await task is not null)throw new Exception("Cancelled particle preset returned a value.");
    }

    /// <summary>Exercise the exact draft comparison, favorite and real profile filters without starting Box2D.</summary>
    private async Task VerifyReadyBodyPresetShelfAsync()
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        if(BodyMotionPresets.All.Count!=18||BodyMotionPresets.All.Select(p=>p.Id).Distinct().Count()!=18)
            throw new Exception("Duplicate body profiles.");
        foreach(var p in BodyMotionPresets.All)
        {
            var entity=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Body fixture"};
            var shape=new SceneBox2D(20,20,Dynamic:true,Density:p.Density,Friction:p.Friction,Bounce:p.Bounce,Gravity:p.Gravity,
                LinearDamping:p.LinearDamping,AngularDamping:p.AngularDamping,FixedRotation:p.FixedRotation,Platformer:p.Platformer,JumpSpeed:p.JumpSpeed);
            _=SceneBox2D.Write(entity,shape);
        }
        var selected=BodyMotionPresets.All.Single(p=>p.Id=="spring-ball");
        string[] current=["pending","0.2","0","1","0","0","Нет","Нет","6","0","0","0"];
        var picker=new BodyMotionPresetWindow("Текущее тело",current);var result=picker.ShowDialog<BodyMotionPresets.Entry?>(this);
        await Until(()=>picker.IsVisible,"Body profile shelf unavailable.");
        var search=Find<TextBox>(picker,"BodyProfileSearch");var filter=Find<ComboBox>(picker,"BodyProfileFilter");
        var list=Find<ListBox>(picker,"BodyProfileList");var apply=Find<Button>(picker,"BodyProfileChoose");
        filter.SelectedIndex=6;search.Text=selected.Id;
        await Until(()=>list.ItemCount==1&&Equals(list.SelectedItem,selected)&&apply.IsEnabled&&
            Find<TextBlock>(picker,"BodyProfileDetails").Text!.Contains("pending →"),"Exact draft comparison and bounce filter unavailable.");
        bool wasFavorite=ReadyMediaBookmarks.Body.Contains(selected.Id);
        if(!wasFavorite)Click(Find<Button>(picker,"BodyProfileFavorite"));
        Find<CheckBox>(picker,"BodyProfileFavoritesOnly").IsChecked=true;
        await Until(()=>list.ItemCount==1&&Equals(list.SelectedItem,selected),"Body favorite did not preserve selected profile.");
        await Task.Delay(80);CaptureTestWindow(picker,"studio-body-preset-shelf");
        filter.SelectedIndex=5;Click(apply);
        await Until(()=>picker.IsVisible&&list.ItemCount==0&&!apply.IsEnabled,"Stale body preset was accepted.");
        if(!wasFavorite&&ReadyMediaBookmarks.Body.Contains(selected.Id))ReadyMediaBookmarks.Body.Toggle(selected.Id);
        Click(Find<Button>(picker,"BodyProfileCancel"));
        if(await result is not null)throw new Exception("Body shelf cancel returned a profile.");
        picker=new BodyMotionPresetWindow("Текущее тело",current);result=picker.ShowDialog<BodyMotionPresets.Entry?>(this);
        await Until(()=>picker.IsVisible,"Body shelf did not reopen.");
        Find<TextBox>(picker,"BodyProfileSearch").Text=selected.Id;
        await Until(()=>Equals(Find<ListBox>(picker,"BodyProfileList").SelectedItem,selected),"Body preset not matched.");
        Click(Find<Button>(picker,"BodyProfileChoose"));
        if(await result!=selected)throw new Exception("Body shelf returned an unexpected profile.");
    }

    /// <summary>Real native fixed-step particles, software F5 preparation, exact selected samples and actual Skia canvas pixels.</summary>
    private static void BenchmarkParticleSnapshotF5()
    {
        const int frames = 40, trials = 5;
        foreach (var (name, emitterCount, nearCount, life) in new[]
        {
            ("small", 1, 1, 16), ("dense-all-visible", 4, 4, 240),
            ("dense-mixed", 4, 1, 240), ("dense-offscreen", 4, 0, 240)
        })
        {
            string directory = Path.Combine(Path.GetTempPath(), "forge-particle-view-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites"));
            try
            {
                using var sprite = new SkiaSharp.SKBitmap(16, 16);
                sprite.Erase(new SkiaSharp.SKColor(70, 120, 160));
                using var data = sprite.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                string asset = GeneratedSpriteFile.Create(directory, "particle-workload", data);
                int nextId = 0;
                ForgeSceneEntity Object(string title, double x, double y, bool image)
                {
                    var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity
                    { Id = new Guid(++nextId, 0, 0, new byte[8]), Name = title, Enabled = true },
                        new ForgeTransform2D(x, y, 0, .35, .35));
                    return image ? ForgeSceneSprite2D.Write(entity, asset) : entity;
                }
                var actor = Object("Camera actor", 0, 0, true);
                var objects = new List<ForgeSceneEntity> { actor };
                for (int n = 0; n < 64; n++) objects.Add(Object("Room prop", -350 + n % 16 * 45, -140 + n / 16 * 90, true));
                for (int n = 0; n < emitterCount; n++)
                {
                    double x = n < nearCount ? -120 + n * 70 : 4000 + n * 70;
                    objects.Add(SceneParticleEmitter.Write(Object("Emitter", x, -60 + n * 35, false),
                        new ParticleEmitterSettings(120, life, 30, 0, 360, 0, 12, 0xFFA000 - n * 0x102000,
                            3, 0x4080FF, (ParticleShape)(n % 3))));
                }
                using var world = EngineRuntimeService.StartScene(directory, objects.ToArray(), actor, 120, "WASD");
                world.SetPaused(true);
                for (int i = 0; i < 64; i++) world.Step();
                int total = emitterCount == 1 ? 32 : ParticleSimulation.ParticleLimit;
                int expectedVisible = emitterCount == 1 ? 32 : nearCount * ParticleSimulation.PerEmitterLimit;
                if (world.ParticleCount != total) throw new Exception("Actual simulation did not fill expected particle count.");
                var preview = new RuntimePreviewWindow(directory, world, new SceneCamera(actor.Id, 1));
                preview.Show();
                try
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    preview.SetPlaybackState(false);
                    world.SetPreviewFocus(true);
                    preview.Render(world.CaptureSnapshot());
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    var marker = preview.GetVisualDescendants().OfType<Border>().Single(c => Equals(c.Tag, actor.Id));
                    var canvas = (Canvas)marker.Parent!;
                    if (canvas.Bounds.Width < 100 || canvas.Bounds.Height < 100 || preview.IsNativeRendererVisible)
                        throw new Exception("Actual software viewport not prepared.");
                    ulong hash = 14695981039346656037UL;
                    void Add(byte[] bytes) { foreach (byte value in bytes) hash = unchecked((hash ^ value) * 1099511628211UL); }
                    ParticleSnapshot[] Legacy(ParticleSnapshot[] full, Rect bounds, int capacity) => full.Where(p => bounds.Intersects(
                        new Rect(p.X - p.Size / 2.0, p.Y - p.Size / 2.0, p.Size, p.Size))).Take(capacity).ToArray();
                    void CheckFrame(bool raster)
                    {
                        var c = preview.CameraCenter; double zoom = preview.CameraZoom;
                        var visible = new Rect(c.X - canvas.Bounds.Width / (2 * zoom), c.Y - canvas.Bounds.Height / (2 * zoom),
                            canvas.Bounds.Width / zoom, canvas.Bounds.Height / zoom);
                        var full = world.CaptureParticles(); var savedFull = full.ToArray();
                        var selected = preview.ParticleViewForTest(visible, ParticleSimulation.ParticleLimit);
                        var expected = Legacy(full, visible, ParticleSimulation.ParticleLimit);
                        var layer = canvas.Children.OfType<ParticleCanvas>().SingleOrDefault();
                        if (full.Length != total || expected.Length != expectedVisible || !selected.SequenceEqual(expected) ||
                            (layer?.Count ?? 0) != expectedVisible || layer is not null && canvas.Children.IndexOf(layer) <= canvas.Children.IndexOf(marker))
                            throw new Exception("Software selection count, immutable order or painter order changed.");
                        var entire = new Rect(-1000, -1000, 7000, 2000);
                        foreach (int reserved in new[] { 0, 4094, 4095, 4096, 4200 })
                        {
                            var actual = preview.NativeParticleViewForTest(entire, reserved);
                            if (!actual.SequenceEqual(Legacy(full, entire, Math.Clamp(4096 - reserved, 0, ParticleSimulation.ParticleLimit))))
                                throw new Exception("Native command reservation or actual selected order changed.");
                        }
                        // Selecting the distant region after the visible one must never overwrite either published snapshot.
                        var far = new Rect(3500, -500, 1400, 1000);
                        if (!preview.ParticleViewForTest(far, ParticleSimulation.ParticleLimit).SequenceEqual(Legacy(full, far, ParticleSimulation.ParticleLimit)) ||
                            !selected.SequenceEqual(expected) || !full.SequenceEqual(savedFull) || !world.CaptureParticles().SequenceEqual(full))
                            throw new Exception("Particle scratch escaped or advanced simulation.");
                        foreach (var particle in selected)
                        {
                            Add(particle.Emitter.ToByteArray()); Add(BitConverter.GetBytes(particle.X)); Add(BitConverter.GetBytes(particle.Y));
                            Add(BitConverter.GetBytes(particle.Size)); Add(BitConverter.GetBytes(particle.Rgba)); Add(BitConverter.GetBytes((int)particle.Shape));
                        }
                        if (!raster) return;
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
                        bitmap.Render(canvas);
                        using var stream = new MemoryStream();
                        bitmap.Save(stream, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                        using var pixels = SkiaSharp.SKBitmap.Decode(stream.ToArray());
                        if (pixels is null || pixels.Width < 100 || pixels.Height < 100 || pixels.Pixels.Distinct().Take(3).Count() < 3)
                            throw new Exception("Actual Skia world canvas did not render.");
                        Add(pixels.Bytes);
                    }
                    (double Update, double View, long Alloc) Run(bool check)
                    {
                        long update = 0, view = 0, allocated = 0;
                        var origin = preview.CameraCenter;
                        for (int f = 0; f < frames; f++)
                        {
                            world.SetMovementKey(3, f < frames / 2); world.SetMovementKey(1, f >= frames / 2);
                            long a = System.Diagnostics.Stopwatch.GetTimestamp();
                            world.Step(); var snapshot = world.CaptureSnapshot();
                            long b = System.Diagnostics.Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
                            preview.Render(snapshot, 1.0 / 60, frameTick: true, frameTimestamp: b);
                            long end = System.Diagnostics.Stopwatch.GetTimestamp();
                            allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                            update += b - a; view += end - b;
                            if (check)
                            {
                                if (f == frames / 2 - 1 && Math.Abs(preview.CameraCenter.X - origin.X) < 20)
                                    throw new Exception("Actual camera did not move.");
                                CheckFrame(f == 0 || f == frames / 2 - 1 || f == frames - 1);
                            }
                        }
                        world.SetMovementKey(3, false); world.SetMovementKey(1, false);
                        double scale = 1000.0 / System.Diagnostics.Stopwatch.Frequency / frames;
                        return (update * scale, view * scale, allocated / frames);
                    }
                    var initialCamera = preview.CameraCenter;
                    Run(true);
                    if (Math.Abs(preview.CameraCenter.X - initialCamera.X) > .001) throw new Exception("Camera did not return.");
                    for (int n = 0; n < 3; n++) { Run(false); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                    var samples = new (double Update, double View, long Alloc)[trials];
                    for (int n = 0; n < trials; n++) { samples[n] = Run(false); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                    Console.WriteLine(FormattableString.Invariant($"{name}: {objects.Count} ECS entities, particles {total}/{expectedVisible} visible, {canvas.Bounds.Width:F0}x{canvas.Bounds.Height:F0}, checksum {hash:X16}; update+snapshot {samples.Select(x => x.Update).Order().ElementAt(trials / 2):F3} ms; software view {samples.Select(x => x.View).Order().ElementAt(trials / 2):F3} ms; view alloc {samples.Select(x => x.Alloc).Order().ElementAt(trials / 2)} B/frame"));
                    // Time the actual same selection routine separately, using the current real simulation
                    // and a repeated camera-query sequence; do not time the native ticks or UI controls here.
                    const int queries = 1000;
                    var views = Enumerable.Range(0, 40).Select(i => new Rect(-canvas.Bounds.Width / 2 + i * 2 - 40,
                        -canvas.Bounds.Height / 2, canvas.Bounds.Width, canvas.Bounds.Height)).ToArray();
                    (double Ms, long Alloc) SelectParticles()
                    {
                        int sum = 0;
                        long before = GC.GetAllocatedBytesForCurrentThread(), start = System.Diagnostics.Stopwatch.GetTimestamp();
                        for (int q = 0; q < queries; q++) sum += preview.ParticleViewForTest(views[q % views.Length], ParticleSimulation.ParticleLimit).Length;
                        long end = System.Diagnostics.Stopwatch.GetTimestamp(), allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                        if (sum != expectedVisible * queries) throw new Exception("Repeated real particle selection count changed.");
                        return ((end - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / queries, allocated / queries);
                    }
                    for (int n = 0; n < 3; n++) _ = SelectParticles();
                    var selection = Enumerable.Range(0, trials).Select(_ => SelectParticles()).ToArray();
                    Console.WriteLine(FormattableString.Invariant($"{name}: selection-only {selection.Select(x => x.Ms).Order().ElementAt(trials / 2):F6} ms/query; selection alloc {selection.Select(x => x.Alloc).Order().ElementAt(trials / 2)} B/query"));
                }
                finally { preview.Close(); }
            }
            finally { Directory.Delete(directory, true); }
        }
        Console.WriteLine("Actual F5 particle selection, previous immutable snapshot, native reserved command order and Skia pixels PASS");
    }

    /// <summary>Actual inspector dialog, validation, history, prefab, native fixed ticks, pause and renderer snapshot.</summary>
    private async Task<Guid> VerifyParticleAuthoringAsync(ForgeProjectManifest project)
    {
        var scene = _currentScene!;
        var source = ForgeSceneTransform2D.Write(CreateSceneEntity("Фонтан частиц"), new ForgeTransform2D(0, -50, 0, 1, 1));
        var settings = new ParticleEmitterSettings(60, 90, 60, -90, 0, 0, 8, 0xFFAA00, 2, 0x0011FF, ParticleShape.Circle);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Append(source).ToArray() };
        RefreshHierarchy(source.Id);
        ForgeSceneEntity Current() => _currentScene!.Entities.Single(e => e.Id == source.Id);
        if (!EditParticleEmitter.IsEnabled || RemoveParticleEmitter.IsEnabled) throw new Exception("Initial particle inspector");
        EditParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(80);
        var dialog = OwnedWindows.OfType<ParticleEmitterWindow>().Single();
        try
        {
            TextBox Field(string name) => dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == name);
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "ParticleApply");
            Field("ParticleRate").Text = "121";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!dialog.IsVisible || SceneParticleEmitter.Read(Current()).HasValue)
                throw new Exception("Invalid particle form applied");
            Field("ParticleRate").Text = "60";
            Field("ParticleLife").Text = "90";
            Field("ParticleSpeed").Text = "60";
            Field("ParticleDirection").Text = "-90";
            Field("ParticleSpread").Text = "0";
            Field("ParticleGravity").Text = "0";
            Field("ParticleSize").Text = "8";
            Field("ParticleColor").Text = "#FFAA00";
            Field("ParticleEndSize").Text = "65";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!dialog.IsVisible || SceneParticleEmitter.Read(Current()).HasValue)
                throw new Exception("Invalid end size applied");
            Field("ParticleEndSize").Text = "2";
            Field("ParticleEndColor").Text = "#0011FF";
            var shape = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ParticleShapeInput");
            if (shape.SelectedIndex != 0 || shape.Items.Count != 3) throw new Exception("Particle shape picker defaults");
            shape.SelectedIndex = 1;
            await Task.Delay(60); // Let textbox change notifications clear the previous validation message.
            if (dialog.GetVisualDescendants().OfType<TextBlock>().Any(b => b.Text == EditorLocalization.Get("ParticleInvalid")))
                throw new Exception("Corrected particle form retained stale validation message");
            CaptureTestWindow(dialog, "particle-emitter-authoring");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
        }
        finally { if (dialog.IsVisible) dialog.Close(null); }
        if (SceneParticleEmitter.Read(Current()) != settings || !RemoveParticleEmitter.IsEnabled)
            throw new Exception("Actual particle form did not apply");
        MoveHistory(false);
        if (SceneParticleEmitter.Read(Current()).HasValue) throw new Exception("Particle undo");
        MoveHistory(true);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Particle redo");
        _fixedObjects.Add(source.Id);
        RemoveParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        _fixedObjects.Remove(source.Id);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Protected emitter removed");
        RemoveParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (SceneParticleEmitter.Read(Current()).HasValue) throw new Exception("Remove emitter");
        MoveHistory(false);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Emitter removal undo");
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!;
        if (SceneParticleEmitter.Read(reloaded) != settings ||
            reloaded.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 4) throw new Exception("Particle component round trip");
        var prefab = await _projectService.CreatePrefabAsync(project, "ParticlePrefab", Current());
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (SceneParticleEmitter.Read(instance) != settings || instance.Id == source.Id)
            throw new Exception("Particle prefab identity");
        try { SceneParticleEmitter.Write(Current(), settings with { Spread = 361 }); throw new Exception("Invalid spread accepted"); }
        catch (InvalidDataException) { }
        var invalid = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { SchemaVersion = 5 } : c).ToArray() };
        try { SceneParticleEmitter.Read(invalid); throw new Exception("Invalid particle schema accepted"); } catch (InvalidDataException) { }
        var legacyEvolution = settings with { Shape = ParticleShape.Square };
        var oldEvolution = SceneParticleEmitter.Write(Current(), legacyEvolution);
        if (oldEvolution.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 3 || SceneParticleEmitter.Read(oldEvolution) != legacyEvolution)
            throw new Exception("Legacy appearance v3");
        var originalShape = legacyEvolution with { EndSize = 0, EndRgb = -1 };
        var shapeOnlySettings = originalShape with { Shape = ParticleShape.Diamond };
        var shapeOnly = SceneParticleEmitter.Write(Current(), shapeOnlySettings);
        if (shapeOnly.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 4 ||
            SceneParticleEmitter.Read(shapeOnly) != shapeOnlySettings)
            throw new Exception("Shape-only v4 component round trip");
        var wrongShape = shapeOnly with { Components = shapeOnly.Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { Data = new Dictionary<string, object?>(c.Data) { ["shape"] = 3 } } : c).ToArray() };
        try { SceneParticleEmitter.Read(wrongShape); throw new Exception("Invalid v4 shape accepted"); } catch (InvalidDataException) { }
        var old = SceneParticleEmitter.Write(Current(), originalShape);
        if (old.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 1 ||
            SceneParticleEmitter.Read(old) != originalShape)
            throw new Exception("Legacy constant appearance v1");
        var damaged = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { Data = c.Data.Where(pair => pair.Key != "end_size").ToDictionary(pair => pair.Key, pair => pair.Value) } : c).ToArray() };
        try { SceneParticleEmitter.Read(damaged); throw new Exception("Missing v4 endpoint accepted"); } catch (InvalidDataException) { }
        var burstOnly = SceneParticleEmitter.Write(Current(), originalShape with { Rate = 0 });
        if (burstOnly.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 2 ||
            SceneParticleEmitter.Read(burstOnly)?.Rate != 0)
            throw new Exception("Burst-only v2 emitter round trip");
        var oldZero = burstOnly with { Components = burstOnly.Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { SchemaVersion = 1 } : c).ToArray() };
        try { SceneParticleEmitter.Read(oldZero); throw new Exception("v1 zero rate accepted"); } catch (InvalidDataException) { }
        try
        {
            SceneParticleEmitter.ValidateScene(Enumerable.Range(0, ParticleSimulation.EmitterLimit + 1)
                .Select(_ => Current() with { Id = Guid.NewGuid() }));
            throw new Exception("Excessive particle emitters accepted");
        }
        catch (InvalidDataException) { }

        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var world = EngineRuntimeService.StartScene(directory, [Current()], null, 100, "WASD"))
        {
            if (world.ParticleCount != 0 || world.ShouldDrawRuntimeSprite(world.CaptureSnapshot().Single()))
                throw new Exception("Emitter should not spawn before tick or show placeholder");
            world.Update(1.0 / 60);
            var first = world.CaptureParticles().Single();
            if (first.Emitter != source.Id || first.X != 0 || first.Y != -50 || first.Size != 8 || first.Rgba != 0xFFAA00FF || first.Shape != ParticleShape.Circle) throw new Exception("Native source pose");
            world.SetPaused(true);
            // The native ABI rejects ordinary frame updates while paused; the preview uses explicit Step.
            try { world.Update(1.0 / 30); throw new Exception("Paused native frame update accepted"); }
            catch (InvalidOperationException) { }
            if (!world.CaptureParticles().SequenceEqual([first])) throw new Exception("Particles advanced while paused");
            world.Step();
            if (world.ParticleCount != 2 || Math.Abs(world.CaptureParticles()[0].Y + 51) > 1e-6)
                throw new Exception("Paused fixed step did not advance particles");
            world.SetPaused(false);
            world.Update(5.0 / 60);
            if (world.ParticleCount != 7) throw new Exception("Catch-up particle fixed steps");
            var aged = world.CaptureParticles()[0];
            if (aged.Rgba == first.Rgba || aged.Rgba >> 8 == first.Rgba >> 8)
                throw new Exception("Live appearance did not evolve");
            var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
            try
            {
                preview.Show();
                await Task.Delay(100);
                preview.Render(world.CaptureSnapshot());
                if (preview.GetVisualDescendants().OfType<ParticleCanvas>().Single().Count != 7)
                    throw new Exception("Actual Avalonia particle layer");
                var unchanged = world.CaptureParticles();
                preview.Render(world.CaptureSnapshot());
                if (!world.CaptureParticles().SequenceEqual(unchanged)) throw new Exception("Rendering advanced effects");
                await Task.Delay(120); // Allow the newly created visual layer to complete layout before capture.
                CaptureTestWindow(preview, "particle-fountain-preview");
            }
            finally { preview.Close(); }
        }
        using (var disabled = EngineRuntimeService.StartScene(directory, [Current() with { Enabled = false }], null, 100, "WASD"))
        {
            disabled.Update(5.0 / 60);
            if (disabled.ParticleCount != 0) throw new Exception("Disabled emitter spawned effects");
        }
        Console.WriteLine("Particle emitter: real RU inspector, strict component, undo/redo, protected selection, prefab, native pose, pause/step, actual Avalonia layer PASS");
        return source.Id;
    }
}

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Inspect the actual software selection for exact order and immutable-frame regression tests.</summary>
    internal ParticleSnapshot[] ParticleViewForTest(Rect visible, int capacity) => ParticlesForView(visible, capacity);

    /// <summary>Inspect the same reserved command selection used by the native renderer, without a GPU.</summary>
    internal ParticleSnapshot[] NativeParticleViewForTest(Rect visible, int reserved) => NativeParticlesForView(visible, reserved);
}
